using System;
using System.Collections.Generic;
using UnityEngine;

namespace eranboi.Verlet
{
    public sealed partial class VerletWorld
    {
        private struct DistanceConstraint
        {
            public int A;
            public int B;
            public float RestLength;
            public float Stiffness;
            public float TearRatio;
            public int Generation;
            public bool Alive;
        }

        private struct AngleConstraint
        {
            public int A;
            public int Center;
            public int C;
            public float Min;
            public float Max;
            public float Stiffness;
            public int Generation;
            public bool Alive;
        }

        private readonly List<DistanceConstraint> _distances = new List<DistanceConstraint>();
        private readonly Stack<int> _freeDistances = new Stack<int>();
        private readonly List<AngleConstraint> _angles = new List<AngleConstraint>();
        private readonly Stack<int> _freeAngles = new Stack<int>();

        /// <summary>Raised when a constraint breaks because it was stretched past its tear ratio.</summary>
        public event Action<ConstraintId> ConstraintBroken;

        /// <summary>
        /// Keeps two particles at a fixed distance, like a rope segment or a bone.
        /// </summary>
        /// <param name="stiffness">0..1. 1 is rigid, lower is stretchy.</param>
        /// <param name="tearRatio">Breaks when stretched past restLength * tearRatio. 0 never breaks.</param>
        /// <param name="restLength">Defaults to the current distance.</param>
        public ConstraintId AddDistance(ParticleId a, ParticleId b, float stiffness = 1f, float tearRatio = 0f, float? restLength = null)
        {
            var ia = Check(a);
            var ib = Check(b);
            if (ia == ib) throw new ArgumentException("A distance constraint needs two different particles.");

            var data = new DistanceConstraint
            {
                A = ia,
                B = ib,
                RestLength = restLength ?? (_position[ia] - _position[ib]).magnitude,
                Stiffness = Mathf.Clamp01(stiffness),
                TearRatio = Mathf.Max(0f, tearRatio),
                Alive = true
            };

            var index = Allocate(_distances, _freeDistances, ref data, (ref DistanceConstraint d, int g) => d.Generation = g, d => d.Generation);
            return new ConstraintId(ConstraintKind.Distance, index, _distances[index].Generation);
        }

        /// <summary>
        /// Limits how far a chain bends at <paramref name="center"/>. The angle is the turn from
        /// the direction a→center to the direction center→c: 0 is straight, positive turns
        /// counter-clockwise. Use it for spines, tails and legs.
        /// </summary>
        public ConstraintId AddAngle(ParticleId a, ParticleId center, ParticleId c, float minDegrees, float maxDegrees, float stiffness = 1f)
        {
            var data = new AngleConstraint
            {
                A = Check(a),
                Center = Check(center),
                C = Check(c),
                Min = Mathf.Min(minDegrees, maxDegrees) * Mathf.Deg2Rad,
                Max = Mathf.Max(minDegrees, maxDegrees) * Mathf.Deg2Rad,
                Stiffness = Mathf.Clamp01(stiffness),
                Alive = true
            };

            var index = Allocate(_angles, _freeAngles, ref data, (ref AngleConstraint d, int g) => d.Generation = g, d => d.Generation);
            return new ConstraintId(ConstraintKind.Angle, index, _angles[index].Generation);
        }

        public bool IsAlive(ConstraintId id)
        {
            if (!id.IsValid) return false;
            switch (id.Kind)
            {
                case ConstraintKind.Distance:
                    return id.Index < _distances.Count && _distances[id.Index].Alive && _distances[id.Index].Generation == id.Generation;
                case ConstraintKind.Angle:
                    return id.Index < _angles.Count && _angles[id.Index].Alive && _angles[id.Index].Generation == id.Generation;
                default:
                    return false;
            }
        }

        public void RemoveConstraint(ConstraintId id)
        {
            if (!IsAlive(id)) return;

            if (id.Kind == ConstraintKind.Distance)
            {
                var d = _distances[id.Index];
                d.Alive = false;
                _distances[id.Index] = d;
                _freeDistances.Push(id.Index);
            }
            else
            {
                var a = _angles[id.Index];
                a.Alive = false;
                _angles[id.Index] = a;
                _freeAngles.Push(id.Index);
            }
        }

        /// <summary>The two particles of a distance constraint. False if it is gone or not a distance constraint.</summary>
        public bool TryGetEnds(ConstraintId id, out ParticleId a, out ParticleId b)
        {
            a = default;
            b = default;
            if (id.Kind != ConstraintKind.Distance || !IsAlive(id)) return false;

            var d = _distances[id.Index];
            a = new ParticleId(d.A, _generation[d.A]);
            b = new ParticleId(d.B, _generation[d.B]);
            return true;
        }

        public float GetRestLength(ConstraintId id)
        {
            if (id.Kind != ConstraintKind.Distance || !IsAlive(id))
                throw new ArgumentException($"{id} is not a live distance constraint.", nameof(id));
            return _distances[id.Index].RestLength;
        }

        public void SetRestLength(ConstraintId id, float restLength)
        {
            if (id.Kind != ConstraintKind.Distance || !IsAlive(id))
                throw new ArgumentException($"{id} is not a live distance constraint.", nameof(id));
            var d = _distances[id.Index];
            d.RestLength = Mathf.Max(0f, restLength);
            _distances[id.Index] = d;
        }

        private void SolveDistances()
        {
            for (var i = 0; i < _distances.Count; i++)
            {
                var d = _distances[i];
                if (!d.Alive) continue;

                var wa = _pinned[d.A] ? 0f : InverseMass(d.A);
                var wb = _pinned[d.B] ? 0f : InverseMass(d.B);
                var wSum = wa + wb;
                if (wSum <= 0f) continue;

                var delta = _position[d.B] - _position[d.A];
                var length = delta.magnitude;
                if (length < 1e-6f) continue;

                // Positive when stretched. Each end moves by its share of the mass.
                var error = (length - d.RestLength) / length * d.Stiffness;
                var correction = delta * (error / wSum);
                _position[d.A] += correction * wa;
                _position[d.B] -= correction * wb;
            }
        }

        private void SolveAngles()
        {
            for (var i = 0; i < _angles.Count; i++)
            {
                var c = _angles[i];
                if (!c.Alive) continue;

                var wa = _pinned[c.A] ? 0f : InverseMass(c.A);
                var wc = _pinned[c.C] ? 0f : InverseMass(c.C);
                var wSum = wa + wc;
                if (wSum <= 0f) continue;

                var pivot = _position[c.Center];
                var toA = _position[c.A] - pivot;
                var toC = _position[c.C] - pivot;
                var inDir = -toA; // direction a -> center
                if (inDir.sqrMagnitude < 1e-10f || toC.sqrMagnitude < 1e-10f) continue;

                var turn = Mathf.Atan2(inDir.x * toC.y - inDir.y * toC.x, Vector2.Dot(inDir, toC));
                var target = Mathf.Clamp(turn, c.Min, c.Max);
                var change = (target - turn) * c.Stiffness;
                if (Mathf.Abs(change) < 1e-6f) continue;

                // Turning c by +x raises the angle by x; turning a by +x lowers it by x.
                _position[c.C] = pivot + Rotate(toC, change * (wc / wSum));
                _position[c.A] = pivot + Rotate(toA, -change * (wa / wSum));
            }
        }

        private void BreakOverstretched()
        {
            for (var i = 0; i < _distances.Count; i++)
            {
                var d = _distances[i];
                if (!d.Alive || d.TearRatio <= 0f) continue;

                var length = (_position[d.A] - _position[d.B]).magnitude;
                if (length <= d.RestLength * d.TearRatio) continue;

                var id = new ConstraintId(ConstraintKind.Distance, i, d.Generation);
                RemoveConstraint(id);
                ConstraintBroken?.Invoke(id);
            }
        }

        private void RemoveConstraintsOf(int particle)
        {
            for (var i = 0; i < _distances.Count; i++)
            {
                var d = _distances[i];
                if (d.Alive && (d.A == particle || d.B == particle))
                    RemoveConstraint(new ConstraintId(ConstraintKind.Distance, i, d.Generation));
            }

            for (var i = 0; i < _angles.Count; i++)
            {
                var a = _angles[i];
                if (a.Alive && (a.A == particle || a.Center == particle || a.C == particle))
                    RemoveConstraint(new ConstraintId(ConstraintKind.Angle, i, a.Generation));
            }
        }

        private float InverseMass(int i) => _mass[i] > 0f ? 1f / _mass[i] : 0f;

        private static Vector2 Rotate(Vector2 v, float radians)
        {
            var cos = Mathf.Cos(radians);
            var sin = Mathf.Sin(radians);
            return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
        }

        private delegate void GenerationSetter<T>(ref T item, int generation);

        private static int Allocate<T>(List<T> list, Stack<int> free, ref T item, GenerationSetter<T> setGeneration, Func<T, int> getGeneration)
        {
            if (free.Count > 0)
            {
                var index = free.Pop();
                setGeneration(ref item, getGeneration(list[index]) + 1);
                list[index] = item;
                return index;
            }

            setGeneration(ref item, 1);
            list.Add(item);
            return list.Count - 1;
        }
    }
}
