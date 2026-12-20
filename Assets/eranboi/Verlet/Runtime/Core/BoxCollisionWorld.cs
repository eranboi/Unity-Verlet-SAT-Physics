using System.Collections.Generic;
using UnityEngine;

namespace eranboi.Verlet
{
    /// <summary>A static rotated box. Rotation is in radians, counter-clockwise.</summary>
    public struct VerletBox
    {
        public Vector2 Center;
        public Vector2 HalfSize;
        public float Rotation;
        public float Friction;
        public float Bounciness;
    }

    /// <summary>
    /// Simplest collision world: a list of static rotated boxes. No Unity physics needed.
    /// Used by the tests, for quick prototypes and as the reference the other adapters follow.
    /// </summary>
    public sealed class BoxCollisionWorld : IVerletCollisionWorld
    {
        private readonly List<VerletBox> _boxes = new List<VerletBox>();

        public int Count => _boxes.Count;

        public int Add(VerletBox box)
        {
            _boxes.Add(box);
            return _boxes.Count - 1;
        }

        public void Set(int index, VerletBox box) => _boxes[index] = box;
        public VerletBox Get(int index) => _boxes[index];
        public void Clear() => _boxes.Clear();

        public void BeginStep() { }

        public bool Overlaps(Vector2 min, Vector2 max)
        {
            foreach (var box in _boxes)
            {
                var reach = box.HalfSize.magnitude;
                if (box.Center.x + reach >= min.x && box.Center.x - reach <= max.x &&
                    box.Center.y + reach >= min.y && box.Center.y - reach <= max.y)
                    return true;
            }

            return false;
        }

        public bool Collide(in CollisionQuery query, out CollisionHit hit)
        {
            hit = default;
            var touched = false;
            var position = query.Position;

            for (var i = 0; i < _boxes.Count; i++)
            {
                if (!CollideBox(_boxes[i], query.Start, ref position, query.Radius, out var normal, out var point)) continue;

                touched = true;
                hit.Normal = normal;
                hit.Point = point;
                hit.Friction = _boxes[i].Friction;
                hit.Bounciness = _boxes[i].Bounciness;
                hit.Surface = i;
            }

            hit.Position = position;
            return touched;
        }

        public void ApplyImpulse(int surface, Vector2 impulse, Vector2 point) { }

        /// <summary>
        /// Circle vs rotated box, using the particle's path this step:
        /// - path went into the box (or straight through): back to the face it entered,
        /// - center outside: exact closest-point test with round corners,
        /// - started inside too: shortest way out.
        /// </summary>
        private static bool CollideBox(in VerletBox box, Vector2 start, ref Vector2 position, float radius, out Vector2 normal, out Vector2 point)
        {
            normal = default;
            point = default;

            var reach = box.HalfSize.magnitude + radius + (position - start).magnitude;
            if ((position - box.Center).sqrMagnitude > reach * reach) return false;

            var axisX = new Vector2(Mathf.Cos(box.Rotation), Mathf.Sin(box.Rotation));
            var axisY = new Vector2(-axisX.y, axisX.x);
            var local = ToLocal(position - box.Center, axisX, axisY);
            var localStart = ToLocal(start - box.Center, axisX, axisY);
            var half = box.HalfSize;
            var inflated = half + new Vector2(radius, radius);

            Vector2 newLocal;
            Vector2 localNormal;

            var startOutside = Mathf.Abs(localStart.x) > half.x || Mathf.Abs(localStart.y) > half.y;
            var centerInside = Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y;

            if (startOutside && SegmentEntersBox(localStart, local, half, out var entryNormal))
            {
                localNormal = entryNormal;
                newLocal = local;
                if (localNormal.x != 0f) newLocal.x = localNormal.x * inflated.x;
                else newLocal.y = localNormal.y * inflated.y;
            }
            else if (centerInside)
            {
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
                var closest = new Vector2(Mathf.Clamp(local.x, -half.x, half.x), Mathf.Clamp(local.y, -half.y, half.y));
                var offset = local - closest;
                var distSq = offset.sqrMagnitude;
                if (distSq >= radius * radius) return false;

                var dist = Mathf.Sqrt(distSq);
                if (dist < 1e-6f) return false;
                localNormal = offset / dist;
                newLocal = closest + localNormal * radius;
            }

            normal = axisX * localNormal.x + axisY * localNormal.y;
            position = box.Center + axisX * newLocal.x + axisY * newLocal.y;
            point = position - normal * radius;
            return true;
        }

        private static Vector2 ToLocal(Vector2 d, Vector2 axisX, Vector2 axisY) =>
            new Vector2(Vector2.Dot(d, axisX), Vector2.Dot(d, axisY));

        /// <summary>Slab test in box space. Returns the outward normal of the face the path entered through.</summary>
        internal static bool SegmentEntersBox(Vector2 start, Vector2 end, Vector2 half, out Vector2 entryNormal)
        {
            entryNormal = Vector2.zero;

            var d = end - start;
            var tMin = 0f;
            var tMax = 1f;

            for (var axis = 0; axis < 2; axis++)
            {
                var s = axis == 0 ? start.x : start.y;
                var di = axis == 0 ? d.x : d.y;
                var h = axis == 0 ? half.x : half.y;

                if (Mathf.Abs(di) < 1e-8f)
                {
                    if (s < -h || s > h) return false;
                    continue;
                }

                var t1 = (-h - s) / di;
                var t2 = (h - s) / di;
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

            return entryNormal != Vector2.zero;
        }
    }
}
