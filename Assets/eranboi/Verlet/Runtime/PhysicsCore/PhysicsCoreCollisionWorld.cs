using System.Collections.Generic;
using Unity.U2D.Physics;
using UnityEngine;

namespace eranboi.Verlet.PhysicsCore
{
    /// <summary>
    /// Adapter: lets verlet particles collide with Unity's Physics Core 2D world (Box2D v3).
    /// Physics Core never simulates the particles; it is only asked "what is around here":
    /// - CastShapeProxy: did the particle's path this step go through something? (no tunneling)
    /// - OverlapGeometry: which shapes does the particle touch now?
    /// - PhysicsShape.ClosestPoint / CastRay: where is the surface and which way is out?
    /// Dynamic bodies get the particle's lost momentum back as an impulse.
    /// </summary>
    public sealed class PhysicsCoreCollisionWorld : IVerletCollisionWorld
    {
        // Gap left between a particle and a surface after a sweep, so the overlap test
        // starts from just outside instead of exactly on the surface.
        private const float Skin = 0.001f;

        // Used when a particle starts inside a shape and has no path to tell where it came
        // from. Any length longer than the biggest shape works.
        private const float ExitProbeLength = 100f;

        private readonly List<PhysicsBody> _surfaces = new List<PhysicsBody>();

        public PhysicsWorld World;
        public PhysicsQuery.QueryFilter Filter;

        public PhysicsCoreCollisionWorld(PhysicsWorld world, PhysicsQuery.QueryFilter filter)
        {
            World = world;
            Filter = filter;
        }

        public void BeginStep() => _surfaces.Clear();

        public bool Overlaps(Vector2 min, Vector2 max) =>
            World.isValid && World.TestOverlapAABB(new PhysicsAABB(min, max), Filter);

        public bool Collide(in CollisionQuery query, out CollisionHit hit)
        {
            hit = default;
            var position = query.Position;
            var touched = Sweep(query, ref position, ref hit);
            touched |= ResolveOverlaps(query, ref position, ref hit);
            hit.Position = position;
            return touched;
        }

        public void ApplyImpulse(int surface, Vector2 impulse, Vector2 point)
        {
            if (surface < 0 || surface >= _surfaces.Count) return;

            var body = _surfaces[surface];
            if (body.isValid && body.type == PhysicsBody.BodyType.Dynamic)
                body.ApplyLinearImpulse(impulse, point);
        }

        private bool Sweep(in CollisionQuery query, ref Vector2 position, ref CollisionHit hit)
        {
            var move = position - query.Start;

            // Short moves can't skip a surface; the overlap test catches them.
            if (move.sqrMagnitude < query.Radius * query.Radius * 0.25f) return false;

            var circle = new CircleGeometry { center = query.Start, radius = query.Radius };
            using var hits = World.CastShapeProxy(new PhysicsShape.ShapeProxy(circle), move, Filter);

            for (var i = 0; i < hits.Length; i++)
            {
                var cast = hits[i];
                if (!cast.isValid || !cast.shape.isValid || cast.shape.isTrigger) continue;

                // A zero normal means it already overlapped at the start; the overlap pass handles that.
                if (cast.normal == Vector2.zero) continue;

                position = query.Start + move * cast.fraction + cast.normal * Skin;
                Record(ref hit, cast.shape, cast.normal, cast.point);
                return true;
            }

            return false;
        }

        private bool ResolveOverlaps(in CollisionQuery query, ref Vector2 position, ref CollisionHit hit)
        {
            var touched = false;
            using var overlaps = World.OverlapGeometry(new CircleGeometry { center = position, radius = query.Radius }, Filter);

            for (var i = 0; i < overlaps.Length; i++)
            {
                var shape = overlaps[i].shape;
                if (!shape.isValid || shape.isTrigger) continue;

                Vector2 surfacePoint;
                Vector2 normal;

                var closest = shape.ClosestPoint(position);
                var offset = position - closest;
                var distance = offset.magnitude;

                if (distance > 1e-5f && !shape.OverlapPoint(position))
                {
                    // Center outside, only the edge of the circle is in.
                    if (distance >= query.Radius) continue;
                    normal = offset / distance;
                    surfacePoint = closest;
                }
                else if (!TryFindExit(shape, query.Start, position, out surfacePoint, out normal))
                {
                    continue;
                }

                position = surfacePoint + normal * query.Radius;
                Record(ref hit, shape, normal, surfacePoint);
                touched = true;
            }

            return touched;
        }

        /// <summary>
        /// The particle's center is inside the shape. Go back out of the face it came in
        /// through; if it started inside too (a body moved onto it), out of the side facing
        /// away from the body's center.
        /// </summary>
        private static bool TryFindExit(PhysicsShape shape, Vector2 start, Vector2 position, out Vector2 surfacePoint, out Vector2 normal)
        {
            var path = position - start;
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

            var away = position - shape.body.position;
            away = away.sqrMagnitude > 1e-10f ? away.normalized : Vector2.up;
            var probe = shape.CastRay(new PhysicsQuery.CastRayInput
            {
                origin = position + away * ExitProbeLength,
                translation = -away * ExitProbeLength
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

        private void Record(ref CollisionHit hit, PhysicsShape shape, Vector2 normal, Vector2 point)
        {
            hit.Normal = normal;
            hit.Point = point;
            hit.Friction = shape.friction;
            hit.Bounciness = shape.bounciness;
            hit.Surface = _surfaces.Count;
            _surfaces.Add(shape.body);
        }
    }
}
