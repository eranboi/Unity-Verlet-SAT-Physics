using Unity.U2D.Physics;
using UnityEngine;

namespace Environment.Rope
{
    /// <summary>
    /// Collision between the verlet rope and Unity's Physics Core 2D world (Box2D v3).
    ///
    /// The rope is NOT simulated by Physics Core. The verlet solver stays ours; Physics Core
    /// is only used as a fast "what is around me" service:
    /// - CastShapeProxy: did a point's path this step go through something? (no tunneling)
    /// - OverlapGeometry: which shapes does the point touch right now?
    /// - PhysicsShape.ClosestPoint / CastRay: where exactly is the surface, which way is out?
    /// Dynamic bodies get the rope's lost momentum back as an impulse, so the rope can push
    /// logs, rocks and platforms around.
    /// </summary>
    public partial class Rope
    {
        // Tiny gap kept between a point and a surface after a sweep, so the next overlap
        // test starts from just outside instead of exactly on the surface.
        private const float Skin = 0.001f;

        // Used when a point starts the step already inside a shape and we have no path
        // to tell us which way it came in. Any length longer than the biggest shape works.
        private const float DeepExitProbeLength = 100f;

        private bool _physicsCoreThisStep;

        /// <summary>
        /// Called once per step. Skips all Physics Core work when no shape is anywhere near
        /// the rope, which is the common case for most ropes most of the time.
        /// </summary>
        private bool BeginPhysicsCoreStep()
        {
            _physicsCoreThisStep = false;

            var simulator = RopeSimulator.Instance;
            if (simulator == null || !simulator.CollideWithPhysicsCore) return false;
            if (_points.Count == 0) return false;

            var world = simulator.PhysicsCoreWorld;
            if (!world.isValid) return false;

            // Bounds of every point at the start and end of its move this step.
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var point in _points)
            {
                min = Vector2.Min(min, Vector2.Min(point.stepStartPos, point.currentPos));
                max = Vector2.Max(max, Vector2.Max(point.stepStartPos, point.currentPos));
            }

            // Sticks can pull points a little further than where they ended up after integration.
            var margin = pointSize * 4f;
            var bounds = new PhysicsAABB(min - Vector2.one * margin, max + Vector2.one * margin);

            _physicsCoreThisStep = world.TestOverlapAABB(bounds, simulator.PhysicsCoreFilter);
            return _physicsCoreThisStep;
        }

        /// <summary>One collision pass against the Physics Core world. Runs every solver iteration.</summary>
        private void CollideWithPhysicsCore()
        {
            if (!_physicsCoreThisStep) return;

            var simulator = RopeSimulator.Instance;
            var world = simulator.PhysicsCoreWorld;
            var filter = simulator.PhysicsCoreFilter;

            foreach (var point in _points)
            {
                if (point.isFixed) continue;

                var pos = point.currentPos;
                SweepPoint(world, filter, point, ref pos);
                ResolveOverlaps(world, filter, point, ref pos);
                point.currentPos = pos;
            }
        }

        /// <summary>
        /// Continuous collision: cast the point's circle along its path this step
        /// (stepStartPos to pos). If it hits something, stop it at the first surface.
        /// This is what keeps fast points from jumping over thin walls.
        /// </summary>
        private void SweepPoint(PhysicsWorld world, PhysicsQuery.QueryFilter filter, Point point, ref Vector2 pos)
        {
            var start = point.stepStartPos;
            var move = pos - start;

            // Short moves can't skip a surface: the overlap test below catches them.
            if (move.sqrMagnitude < pointSize * pointSize * 0.25f) return;

            var circle = new CircleGeometry { center = start, radius = pointSize };
            using var hits = world.CastShapeProxy(new PhysicsShape.ShapeProxy(circle), move, filter);

            // Closest mode returns the nearest hit first, but skip triggers and invalid
            // results to be safe.
            for (var i = 0; i < hits.Length; i++)
            {
                var hit = hits[i];
                if (!hit.isValid || !hit.shape.isValid || hit.shape.isTrigger) continue;

                // A zero normal means the circle already overlapped at the start; the overlap
                // pass handles that case.
                if (hit.normal == Vector2.zero) continue;

                pos = start + move * hit.fraction + hit.normal * Skin;
                RecordPhysicsCoreContact(point, hit.shape, hit.normal, hit.point);
                return;
            }
        }

        /// <summary>
        /// Pushes the point out of every shape it currently touches.
        /// </summary>
        private void ResolveOverlaps(PhysicsWorld world, PhysicsQuery.QueryFilter filter, Point point, ref Vector2 pos)
        {
            using var overlaps = world.OverlapGeometry(new CircleGeometry { center = pos, radius = pointSize }, filter);

            for (var i = 0; i < overlaps.Length; i++)
            {
                var shape = overlaps[i].shape;
                if (!shape.isValid || shape.isTrigger) continue;

                Vector2 surfacePoint;
                Vector2 normal;

                var closest = shape.ClosestPoint(pos);
                var offset = pos - closest;
                var distance = offset.magnitude;

                if (distance > 1e-5f && !shape.OverlapPoint(pos))
                {
                    // Normal case: the center is outside, only the edge of the circle is in.
                    if (distance >= pointSize) continue;
                    normal = offset / distance;
                    surfacePoint = closest;
                }
                else if (!TryFindExit(shape, point.stepStartPos, pos, out surfacePoint, out normal))
                {
                    continue;
                }

                pos = surfacePoint + normal * pointSize;
                RecordPhysicsCoreContact(point, shape, normal, surfacePoint);
            }
        }

        /// <summary>
        /// The point's center is inside the shape. Find the surface it should go back to:
        /// first the face it came in through (ray from where it started this step), and if it
        /// started inside too (for example a body moved onto it), the side facing away from
        /// the body's center.
        /// </summary>
        private static bool TryFindExit(PhysicsShape shape, Vector2 start, Vector2 pos, out Vector2 surfacePoint, out Vector2 normal)
        {
            var path = pos - start;
            if (path.sqrMagnitude > 1e-10f)
            {
                var entry = shape.CastRay(new PhysicsQuery.CastRayInput { origin = start, translation = path });
                if (entry.isValid && entry.normal != Vector2.zero)
                {
                    surfacePoint = entry.point;
                    normal = entry.normal;
                    return true;
                }
            }

            // Started inside: probe from outside, along the direction from the body's center.
            var away = pos - shape.body.position;
            away = away.sqrMagnitude > 1e-10f ? away.normalized : Vector2.up;
            var probe = shape.CastRay(new PhysicsQuery.CastRayInput
            {
                origin = pos + away * DeepExitProbeLength,
                translation = -away * DeepExitProbeLength
            });

            if (probe.isValid && probe.normal != Vector2.zero)
            {
                surfacePoint = probe.point;
                normal = probe.normal;
                return true;
            }

            surfacePoint = default;
            normal = default;
            return false;
        }

        private static void RecordPhysicsCoreContact(Point point, PhysicsShape shape, Vector2 normal, Vector2 surfacePoint)
        {
            point.hasContact = true;
            point.contactNormal = normal;
            point.contactPoint = surfacePoint;
            point.contactFriction = shape.friction;
            point.contactBounciness = shape.bounciness;
            point.contactTears = false;
            point.contactBody = shape.body;
            point.contactHasBody = true;
        }

        private static void PushPhysicsCoreBody(PhysicsBody body, Vector2 impulse, Vector2 atPoint)
        {
            if (!body.isValid || body.type != PhysicsBody.BodyType.Dynamic) return;
            body.ApplyLinearImpulse(impulse, atPoint);
        }
    }
}
