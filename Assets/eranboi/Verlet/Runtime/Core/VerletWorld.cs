using System;
using System.Collections.Generic;
using UnityEngine;

namespace eranboi.Verlet
{
    /// <summary>
    /// A verlet particle simulation. Plain C#: no MonoBehaviour, no GameObjects, no singletons.
    /// Particles are stored in arrays and addressed by <see cref="ParticleId"/> handles.
    /// Ropes, cloth and creature bodies are all just particles joined by constraints.
    /// </summary>
    public sealed partial class VerletWorld
    {
        public Vector2 Gravity = new Vector2(0f, -9.81f);

        /// <summary>Solver passes per step. Each pass solves constraints, then collisions.</summary>
        public int Iterations = 10;

        /// <summary>Velocity kept each step. 1 = no damping, 0.99 = light air drag.</summary>
        public float Damping = 1f;

        private const int InitialCapacity = 64;

        private Vector2[] _position = new Vector2[InitialCapacity];
        private Vector2[] _previous = new Vector2[InitialCapacity];
        private Vector2[] _stepStart = new Vector2[InitialCapacity];
        private Vector2[] _renderFrom = new Vector2[InitialCapacity];
        private float[] _radius = new float[InitialCapacity];
        private float[] _mass = new float[InitialCapacity];
        private bool[] _pinned = new bool[InitialCapacity];
        private bool[] _alive = new bool[InitialCapacity];
        private int[] _generation = new int[InitialCapacity];

        private int _highWater;
        private int _aliveCount;
        private readonly Stack<int> _freeParticles = new Stack<int>();

        public int ParticleCount => _aliveCount;

        public ParticleId AddParticle(Vector2 position, float radius, float mass = 1f)
        {
            int index;
            if (_freeParticles.Count > 0)
            {
                index = _freeParticles.Pop();
            }
            else
            {
                index = _highWater++;
                EnsureParticleCapacity(_highWater);
            }

            _position[index] = position;
            _previous[index] = position;
            _stepStart[index] = position;
            _renderFrom[index] = position;
            _radius[index] = Mathf.Max(0f, radius);
            _mass[index] = mass;
            _pinned[index] = mass <= 0f;
            _alive[index] = true;
            _generation[index]++;
            _contactSurface[index] = -1;
            _aliveCount++;

            return new ParticleId(index, _generation[index]);
        }

        /// <summary>Removes the particle and every constraint attached to it.</summary>
        public void RemoveParticle(ParticleId id)
        {
            if (!IsAlive(id)) return;

            RemoveConstraintsOf(id.Index);
            _alive[id.Index] = false;
            _freeParticles.Push(id.Index);
            _aliveCount--;
        }

        public bool IsAlive(ParticleId id) =>
            id.IsValid && id.Index < _highWater && _alive[id.Index] && _generation[id.Index] == id.Generation;

        public Vector2 GetPosition(ParticleId id) => _position[Check(id)];

        /// <summary>
        /// Moves the particle. With <paramref name="keepVelocity"/> false it arrives at rest
        /// (a teleport); with true it keeps its current velocity.
        /// </summary>
        public void SetPosition(ParticleId id, Vector2 position, bool keepVelocity = false)
        {
            var i = Check(id);
            var velocity = _position[i] - _previous[i];
            _position[i] = position;
            _previous[i] = keepVelocity ? position - velocity : position;
        }

        /// <summary>Velocity in units per second, measured over the last step.</summary>
        public Vector2 GetVelocity(ParticleId id, float deltaTime)
        {
            var i = Check(id);
            return deltaTime > 0f ? (_position[i] - _previous[i]) / deltaTime : Vector2.zero;
        }

        /// <summary>Adds a velocity change (units per second). Use it for jumps, hits and pushes.</summary>
        public void AddVelocity(ParticleId id, Vector2 velocity, float deltaTime)
        {
            var i = Check(id);
            _previous[i] -= velocity * deltaTime;
        }

        public float GetRadius(ParticleId id) => _radius[Check(id)];
        public void SetRadius(ParticleId id, float radius) => _radius[Check(id)] = Mathf.Max(0f, radius);

        public float GetMass(ParticleId id) => _mass[Check(id)];

        /// <summary>A pinned particle never moves on its own: gravity, constraints and collisions leave it alone.</summary>
        public bool IsPinned(ParticleId id) => _pinned[Check(id)];

        public void SetPinned(ParticleId id, bool pinned)
        {
            var i = Check(id);
            _pinned[i] = pinned || _mass[i] <= 0f;
            _previous[i] = _position[i];
        }

        /// <summary>
        /// Position to draw at. <paramref name="alpha"/> is how far rendering is between the
        /// previous step (0) and the latest one (1). Pinned particles draw where they are, so
        /// things dragged with the mouse don't lag.
        /// </summary>
        public Vector2 GetRenderPosition(ParticleId id, float alpha)
        {
            var i = Check(id);
            return _pinned[i] ? _position[i] : Vector2.Lerp(_renderFrom[i], _position[i], alpha);
        }

        /// <summary>Finds the closest live particle whose circle is within <paramref name="maxDistance"/> of the point.</summary>
        public bool TryFindNearestParticle(Vector2 point, float maxDistance, out ParticleId nearest)
        {
            nearest = default;
            var best = float.PositiveInfinity;
            for (var i = 0; i < _highWater; i++)
            {
                if (!_alive[i]) continue;
                var distance = (_position[i] - point).magnitude - _radius[i];
                if (distance > maxDistance || distance >= best) continue;
                best = distance;
                nearest = new ParticleId(i, _generation[i]);
            }

            return nearest.IsValid;
        }

        /// <summary>Copies the handles of every live particle into <paramref name="results"/>.</summary>
        public void GetParticles(List<ParticleId> results)
        {
            results.Clear();
            for (var i = 0; i < _highWater; i++)
            {
                if (_alive[i]) results.Add(new ParticleId(i, _generation[i]));
            }
        }

        private int Check(ParticleId id)
        {
            if (!IsAlive(id))
                throw new ArgumentException($"{id} is not alive in this world.", nameof(id));
            return id.Index;
        }

        private void EnsureParticleCapacity(int required)
        {
            if (required <= _position.Length) return;

            var size = Mathf.Max(required, _position.Length * 2);
            Array.Resize(ref _position, size);
            Array.Resize(ref _previous, size);
            Array.Resize(ref _stepStart, size);
            Array.Resize(ref _renderFrom, size);
            Array.Resize(ref _radius, size);
            Array.Resize(ref _mass, size);
            Array.Resize(ref _pinned, size);
            Array.Resize(ref _alive, size);
            Array.Resize(ref _generation, size);
            ResizeContactArrays(size);
        }
    }
}
