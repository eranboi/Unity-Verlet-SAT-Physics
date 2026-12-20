using System;
using System.Collections.Generic;
using UnityEngine;

namespace eranboi.Verlet
{
    /// <summary>A particle that touched solid geometry during the last step.</summary>
    public struct ParticleContact
    {
        public ParticleId Particle;
        public Vector2 Normal;
        public Vector2 Point;
    }

    public sealed partial class VerletWorld
    {
        private readonly List<IVerletCollisionWorld> _collisionWorlds = new List<IVerletCollisionWorld>();
        private readonly List<IVerletCollisionWorld> _activeWorlds = new List<IVerletCollisionWorld>();
        private readonly List<ParticleContact> _contacts = new List<ParticleContact>();

        // Contact found this step, one per particle. Friction and bounce are applied once per
        // step from these, not once per solver iteration (bounce would flip back and forth).
        private bool[] _hasContact = new bool[InitialCapacity];
        private Vector2[] _contactNormal = new Vector2[InitialCapacity];
        private Vector2[] _contactPoint = new Vector2[InitialCapacity];
        private float[] _contactFriction = new float[InitialCapacity];
        private float[] _contactBounciness = new float[InitialCapacity];
        private int[] _contactWorld = new int[InitialCapacity];
        private int[] _contactSurface = new int[InitialCapacity];

        /// <summary>Every particle that touched solid geometry during the last step.</summary>
        public IReadOnlyList<ParticleContact> Contacts => _contacts;

        public void AddCollisionWorld(IVerletCollisionWorld world)
        {
            if (world != null && !_collisionWorlds.Contains(world)) _collisionWorlds.Add(world);
        }

        public void RemoveCollisionWorld(IVerletCollisionWorld world) => _collisionWorlds.Remove(world);

        /// <summary>
        /// Advances the simulation by one fixed step:
        /// integrate, then <see cref="Iterations"/> passes of (constraints, collisions),
        /// then friction and bounce once, then tearing.
        /// </summary>
        public void Step(float deltaTime)
        {
            if (deltaTime <= 0f || _aliveCount == 0) return;

            BeginStep();
            Integrate(deltaTime);
            FindActiveCollisionWorlds();

            for (var i = 0; i < Iterations; i++)
            {
                SolveDistances();
                SolveAngles();
                if (_activeWorlds.Count > 0) Collide();
            }

            ApplyContactResponse(deltaTime);
            BreakOverstretched();
        }

        private void BeginStep()
        {
            _contacts.Clear();
            for (var i = 0; i < _highWater; i++)
            {
                if (!_alive[i]) continue;
                _stepStart[i] = _position[i];
                _renderFrom[i] = _position[i];
                _hasContact[i] = false;
                _contactSurface[i] = -1;
            }
        }

        private void Integrate(float deltaTime)
        {
            var gravityStep = Gravity * (deltaTime * deltaTime);
            for (var i = 0; i < _highWater; i++)
            {
                if (!_alive[i] || _pinned[i]) continue;

                var velocity = (_position[i] - _previous[i]) * Damping;
                _previous[i] = _position[i];
                _position[i] += velocity + gravityStep;
            }
        }

        private void FindActiveCollisionWorlds()
        {
            _activeWorlds.Clear();
            if (_collisionWorlds.Count == 0) return;

            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            var maxRadius = 0f;
            for (var i = 0; i < _highWater; i++)
            {
                if (!_alive[i]) continue;
                min = Vector2.Min(min, Vector2.Min(_stepStart[i], _position[i]));
                max = Vector2.Max(max, Vector2.Max(_stepStart[i], _position[i]));
                maxRadius = Mathf.Max(maxRadius, _radius[i]);
            }

            // Constraints can pull particles a little past where integration left them.
            var margin = Vector2.one * (maxRadius * 4f);
            foreach (var world in _collisionWorlds)
            {
                world.BeginStep();
                if (world.Overlaps(min - margin, max + margin)) _activeWorlds.Add(world);
            }
        }

        private void Collide()
        {
            for (var i = 0; i < _highWater; i++)
            {
                if (!_alive[i] || _pinned[i]) continue;

                for (var w = 0; w < _activeWorlds.Count; w++)
                {
                    var query = new CollisionQuery { Start = _stepStart[i], Position = _position[i], Radius = _radius[i] };
                    if (!_activeWorlds[w].Collide(in query, out var hit)) continue;

                    _position[i] = hit.Position;
                    _hasContact[i] = true;
                    _contactNormal[i] = hit.Normal;
                    _contactPoint[i] = hit.Point;
                    _contactFriction[i] = hit.Friction;
                    _contactBounciness[i] = hit.Bounciness;
                    _contactWorld[i] = w;
                    _contactSurface[i] = hit.Surface;
                }
            }
        }

        private void ApplyContactResponse(float deltaTime)
        {
            for (var i = 0; i < _highWater; i++)
            {
                if (!_alive[i] || !_hasContact[i]) continue;

                var normal = _contactNormal[i];
                var velocity = _position[i] - _previous[i];
                var normalSpeed = Vector2.Dot(velocity, normal);
                var normalPart = normal * normalSpeed;
                var tangentPart = velocity - normalPart;

                tangentPart *= 1f - Mathf.Clamp01(_contactFriction[i]);
                if (normalSpeed < 0f) normalPart *= -_contactBounciness[i];

                var newVelocity = normalPart + tangentPart;
                _previous[i] = _position[i] - newVelocity;

                // Newton's third law: the momentum this particle lost goes into the surface.
                var lostNormalSpeed = Vector2.Dot(newVelocity, normal) - normalSpeed;
                if (normalSpeed < 0f && _mass[i] > 0f)
                {
                    var impulse = -normal * (_mass[i] * lostNormalSpeed / deltaTime);
                    _activeWorlds[_contactWorld[i]].ApplyImpulse(_contactSurface[i], impulse, _contactPoint[i]);
                }

                _contacts.Add(new ParticleContact
                {
                    Particle = new ParticleId(i, _generation[i]),
                    Normal = normal,
                    Point = _contactPoint[i]
                });
            }
        }

        private void ResizeContactArrays(int size)
        {
            Array.Resize(ref _hasContact, size);
            Array.Resize(ref _contactNormal, size);
            Array.Resize(ref _contactPoint, size);
            Array.Resize(ref _contactFriction, size);
            Array.Resize(ref _contactBounciness, size);
            Array.Resize(ref _contactWorld, size);
            Array.Resize(ref _contactSurface, size);
        }
    }
}
