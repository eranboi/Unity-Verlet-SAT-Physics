using System.Collections.Generic;
using Environment.Seperating_Axis_Theorem;
using UnityEngine;

namespace Environment.Rope
{
    public partial class Rope
    {
        /// <summary>
        /// A box collider read once per physics step: center, axes and half size in
        /// world space. Reading the transform once per step instead of once per point
        /// per iteration keeps the solver cheap enough to run collisions every iteration.
        /// </summary>
        private class BoxShape
        {
            public SatBoxCollider collider;
            public Vector2 center;
            public Vector2 axisX;
            public Vector2 axisY;
            public Vector2 half;
            public float boundingRadius;

            public Vector2 ToLocal(Vector2 world)
            {
                var d = world - center;
                return new Vector2(Vector2.Dot(d, axisX), Vector2.Dot(d, axisY));
            }

            public Vector2 ToWorld(Vector2 local)
            {
                return center + axisX * local.x + axisY * local.y;
            }

            public Vector2 DirToWorld(Vector2 localDir)
            {
                return axisX * localDir.x + axisY * localDir.y;
            }

            public void Move(Vector2 delta)
            {
                collider.transform.position += (Vector3)delta;
                center += delta;
            }
        }

        private readonly List<BoxShape> _boxShapes = new();
        private readonly Stack<BoxShape> _boxShapePool = new();

        /// <summary>Reads every box collider once at the start of the step.</summary>
        private void BuildCollisionShapes()
        {
            foreach (var shape in _boxShapes)
            {
                shape.collider = null;
                _boxShapePool.Push(shape);
            }
            _boxShapes.Clear();

            var colliders = RopeSimulator.Instance.GetColliders();
            foreach (var col in colliders)
            {
                if (col == null || !col.isActiveAndEnabled) continue;
                if (col is not SatBoxCollider boxCol) continue;

                var vertices = boxCol.GetWorldVertices();
                var axes = boxCol.GetAxes();

                var shape = _boxShapePool.Count > 0 ? _boxShapePool.Pop() : new BoxShape();
                shape.collider = boxCol;
                // vertices[0] is (+x, +y) and vertices[2] is (-x, -y), so their middle is the center.
                shape.center = (vertices[0] + vertices[2]) * 0.5f;
                shape.axisX = axes[0].normalized;
                shape.axisY = axes[1].normalized;
                var corner = vertices[0] - shape.center;
                shape.half = new Vector2(Mathf.Abs(Vector2.Dot(corner, shape.axisX)),
                                         Mathf.Abs(Vector2.Dot(corner, shape.axisY)));
                // Uses the full diagonal, so tall or rotated boxes are never skipped by mistake.
                shape.boundingRadius = shape.half.magnitude;
                _boxShapes.Add(shape);
            }
        }

        /// <summary>
        /// One collision pass. Called inside every solver iteration, after the stick
        /// constraints, so the last thing each iteration does is put points back outside.
        /// </summary>
        private void HandleCollisions()
        {
            if (_boxShapes.Count == 0) return;

            var stickCollisions = RopeSimulator.Instance.StickCollisions;

            foreach (var shape in _boxShapes)
            {
                if (stickCollisions)
                {
                    foreach (var stick in _sticks)
                    {
                        CollideStickWithBox(stick, shape);
                    }
                }

                // Points last, so the final positions of an iteration are outside the box.
                foreach (var point in _points)
                {
                    CollidePointWithBox(point, shape);
                }
            }
        }

        /// <summary>
        /// Pushes a point out of a box. Uses the path the point travelled this step
        /// (stepStartPos to currentPos), so:
        /// - a fast point that jumped over a thin box is caught on the side it came from,
        /// - a point deep inside a box goes back out of the face it entered through,
        ///   not out of the opposite face.
        /// </summary>
        private void CollidePointWithBox(Point point, BoxShape box)
        {
            var radius = pointSize;
            var pos = point.currentPos;
            var start = point.stepStartPos;

            // Broad phase: skip boxes that this point can't reach this step.
            var reach = box.boundingRadius + radius + (pos - start).magnitude;
            if ((pos - box.center).sqrMagnitude > reach * reach) return;

            var local = box.ToLocal(pos);
            var localStart = box.ToLocal(start);
            var half = box.half;
            var inflated = half + new Vector2(radius, radius);

            Vector2 newLocal;
            Vector2 localNormal; // points out of the box

            var startOutside = Mathf.Abs(localStart.x) > half.x || Mathf.Abs(localStart.y) > half.y;
            var centerInside = Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y;

            if (startOutside && SegmentEntersBox(localStart, local, half, out var entryNormal))
            {
                // The point's path went into the solid box this step (it is inside now,
                // or it went straight through). Put it back on the face it entered through,
                // keeping its sideways position so it can still slide along the surface.
                localNormal = entryNormal;
                newLocal = local;
                if (localNormal.x != 0f) newLocal.x = localNormal.x * inflated.x;
                else newLocal.y = localNormal.y * inflated.y;
            }
            else if (centerInside)
            {
                // Started inside too (for example the box moved onto the point):
                // take the shortest way out.
                var penX = inflated.x - Mathf.Abs(local.x);
                var penY = inflated.y - Mathf.Abs(local.y);
                newLocal = local;
                if (penX < penY)
                {
                    var sign = local.x >= 0f ? 1f : -1f;
                    localNormal = new Vector2(sign, 0f);
                    newLocal.x = sign * inflated.x;
                }
                else
                {
                    var sign = local.y >= 0f ? 1f : -1f;
                    localNormal = new Vector2(0f, sign);
                    newLocal.y = sign * inflated.y;
                }
            }
            else
            {
                // Center is outside the box: exact circle vs box test with the closest
                // point on the box, which also gives round corners.
                var closest = new Vector2(Mathf.Clamp(local.x, -half.x, half.x),
                                          Mathf.Clamp(local.y, -half.y, half.y));
                var offset = local - closest;
                var distSq = offset.sqrMagnitude;
                if (distSq >= radius * radius) return;

                var dist = Mathf.Sqrt(distSq);
                if (dist < 1e-6f) return;
                localNormal = offset / dist;
                newLocal = closest + localNormal * radius;
            }

            var correction = box.ToWorld(newLocal) - pos;
            var worldNormal = box.DirToWorld(localNormal);

            // Same rules as before for fixed points and movable boxes.
            if (point.isFixed)
            {
                if (!box.collider.IsStatic)
                    box.Move(-correction);
            }
            else if (box.collider.IsStatic)
            {
                point.currentPos += correction;
            }
            else
            {
                point.currentPos += correction * 0.5f;
                box.Move(-correction * 0.5f);
            }

            point.hasContact = true;
            point.contactNormal = worldNormal;
            point.contactPoint = box.ToWorld(newLocal) - worldNormal * radius;
            point.contactFriction = box.collider.friction;
            point.contactBounciness = box.collider.bounciness;
            point.contactTears = box.collider.tearRope;
            point.contactHasBody = false;
        }

        /// <summary>
        /// Stops a box corner from poking through the middle of a stick when the box sits
        /// between two points (for example a rope draped over a corner).
        /// </summary>
        private void CollideStickWithBox(Stick stick, BoxShape box)
        {
            var a = stick.pointA;
            var b = stick.pointB;
            if (a.isFixed && b.isFixed && box.collider.IsStatic) return;

            var radius = stickWidth * 0.5f;
            var pa = a.currentPos;
            var pb = b.currentPos;
            var segment = pb - pa;
            var length = segment.magnitude;
            if (length < 1e-6f) return;

            // Broad phase on the stick's middle.
            var reach = box.boundingRadius + length * 0.5f + radius;
            if (((pa + pb) * 0.5f - box.center).sqrMagnitude > reach * reach) return;

            var dir = segment / length;
            var normal = new Vector2(-dir.y, dir.x);

            // Which side of the stick the box should stay on: the side its center was on at
            // the start of the step, otherwise the side it is mostly on now.
            var startSegment = b.stepStartPos - a.stepStartPos;
            var startNormal = new Vector2(-startSegment.y, startSegment.x);
            var startSide = Vector2.Dot(box.center - a.stepStartPos, startNormal);
            var nowSide = Vector2.Dot(box.center - pa, normal);
            float side;
            if (Mathf.Abs(startSide) > 1e-6f && Vector2.Dot(startNormal, normal) > 0f)
                side = Mathf.Sign(startSide);
            else
                side = nowSide >= 0f ? 1f : -1f;

            // Find the box corner that is furthest across the stick, onto the wrong side.
            var deepest = 0f;
            var deepestU = 0f;
            var found = false;
            for (int i = 0; i < 4; i++)
            {
                var localCorner = new Vector2(i == 0 || i == 3 ? box.half.x : -box.half.x,
                                              i < 2 ? box.half.y : -box.half.y);
                var rel = box.ToWorld(localCorner) - pa;
                var u = Vector2.Dot(rel, dir) / length;
                if (u <= 0f || u >= 1f) continue;

                // How far the corner is past the stick, plus the stick's thickness.
                var across = -side * Vector2.Dot(rel, normal) + radius;
                if (across > deepest)
                {
                    deepest = across;
                    deepestU = u;
                    found = true;
                }
            }

            if (!found) return;

            // A very deep hit means the stick lies across the whole box (both points on
            // opposite sides). Pushing it sideways would look wrong; the point collisions
            // handle the ends instead.
            if (deepest > length * 0.5f) return;

            if (box.collider.tearRope)
            {
                RemoveStick(stick);
                return;
            }

            // Move the stick away from the corner, split between the two points by how
            // close the corner is to each of them.
            var push = -side * normal * deepest;
            var wa = a.isFixed ? 0f : 1f - deepestU;
            var wb = b.isFixed ? 0f : deepestU;
            var weightSum = wa * wa + wb * wb;

            if (!box.collider.IsStatic)
            {
                // Movable box: share the push between the stick and the box.
                if (weightSum <= 0f)
                {
                    box.Move(-push);
                    return;
                }
                box.Move(-push * 0.5f);
                push *= 0.5f;
            }

            if (weightSum <= 0f) return;
            var scale = 1f / weightSum;
            a.currentPos += push * (wa * scale);
            b.currentPos += push * (wb * scale);
        }

        /// <summary>
        /// Slab test: does the path from start to end enter the box (given by its half
        /// size, in box space)? Returns the outward normal of the face it entered through.
        /// </summary>
        private static bool SegmentEntersBox(Vector2 start, Vector2 end, Vector2 half, out Vector2 entryNormal)
        {
            entryNormal = Vector2.zero;

            var d = end - start;
            var tMin = 0f;
            var tMax = 1f;

            for (int axis = 0; axis < 2; axis++)
            {
                var s = start[axis];
                var di = d[axis];
                var h = half[axis];

                if (Mathf.Abs(di) < 1e-8f)
                {
                    if (s < -h || s > h) return false;
                    continue;
                }

                var inv = 1f / di;
                var t1 = (-h - s) * inv;
                var t2 = (h - s) * inv;
                var faceSign = -1f;
                if (t1 > t2)
                {
                    (t1, t2) = (t2, t1);
                    faceSign = 1f;
                }

                if (t1 > tMin)
                {
                    tMin = t1;
                    entryNormal = axis == 0 ? new Vector2(faceSign, 0f) : new Vector2(0f, faceSign);
                }

                tMax = Mathf.Min(tMax, t2);
                if (tMin > tMax) return false;
            }

            // A zero normal means the start was already inside: that is not an entry.
            return entryNormal != Vector2.zero;
        }

        /// <summary>
        /// Friction, bounce and tearing, applied once per step for each point that touched
        /// a collider. Applying bounce in every solver iteration would flip the velocity
        /// back and forth, so it waits until the positions are final.
        /// </summary>
        private void ApplyContactResponse()
        {
            var dt = Time.fixedDeltaTime;

            foreach (var point in _points)
            {
                if (!point.hasContact) continue;

                if (point.contactTears)
                {
                    TearAtPoint(point);
                    _pointsToRemove.Add(point);
                }

                if (point.isFixed) continue;

                // Velocity into the surface before the response, for pushing bodies below.
                var normalSpeedBefore = Vector2.Dot(point.currentPos - point.prevPos, point.contactNormal);

                if (point.contactFriction > 0)
                {
                    ApplyFriction(point, point.contactFriction, point.contactNormal);
                }

                ApplyBounce(point, point.contactBounciness, point.contactNormal);

                // Newton's third law: whatever velocity the rope lost against a Physics Core
                // body goes into that body as an impulse at the contact point.
                if (point.contactHasBody && normalSpeedBefore < 0f && dt > 0f)
                {
                    var normalSpeedAfter = Vector2.Dot(point.currentPos - point.prevPos, point.contactNormal);
                    var deltaVelocity = (normalSpeedAfter - normalSpeedBefore) / dt;
                    var impulse = point.contactNormal * (pointMass * deltaVelocity);
                    PushPhysicsCoreBody(point.contactBody, -impulse, point.contactPoint);
                }
            }
        }

        private void ApplyFriction(Point colA, float friction, Vector2 normal)
        {
            // Find the collision velocity
            var collisionVelocity = colA.currentPos - colA.prevPos;

            // Get the speed in the normal direction
            var normalSpeed = Vector2.Dot(collisionVelocity, normal);
            
            // What part of the velocity is normal to the surface
            var normalVelocity = normal * normalSpeed;
            
            // Get the tangent velocity (parallel to the surface)
            var tangentVelocity = collisionVelocity - normalVelocity;

            // Decrease tangent velocity based on friction
            tangentVelocity *= (1f - Mathf.Clamp01(friction)); // friction 0-1 arası

            // Combine the velocities back together
            Vector2 newVelocity = normalVelocity + tangentVelocity;

            // Update prevPos for Verlet integration
            colA.prevPos = colA.currentPos - newVelocity;
        }

        private void ApplyBounce(Point colA, float bounciness, Vector2 normal)
        {
            var velocity = colA.currentPos - colA.prevPos;
    
            // Get the speed in the normal direction
            var normalSpeed = Vector2.Dot(velocity, normal);

            // Only bounce when moving into the surface. normal points out of the
            // collider, so a negative speed means "into the collider".
            if (normalSpeed >= 0f) return;

            // What part of the velocity is normal to the surface
            var normalVelocity = normalSpeed * normal;
            
            // Get the tangent velocity (parallel to the surface)
            var tangentVelocity = velocity - normalVelocity;
    
            // Apply bounce by inverting normal velocity and scaling by bounciness
            // bounciness = 1: perfect bounce, 0: no bounce
            normalVelocity = -normalVelocity * bounciness;
    
            // Combine the velocities back together
            var newVelocity = normalVelocity + tangentVelocity;
    
            // Update prevPos for Verlet integration
            colA.prevPos = colA.currentPos - newVelocity;
        }

        private void TearAtPoint(Point point)
        {
            foreach (var stick in _sticks)
            {
                if (stick.pointA == point || stick.pointB == point)
                    _sticksToRemove.Add(stick);
            }
        }

    }
}
