using System.Collections.Generic;
using UnityEngine;

namespace eranboi.Verlet.Authoring
{
    /// <summary>
    /// Base for components that build a group of particles and links in a world
    /// (rope, cloth, creature body). Builds on enable, removes everything on disable.
    /// Renderers draw any VerletShape without knowing which kind it is.
    /// </summary>
    public abstract class VerletShape : MonoBehaviour
    {
        [SerializeField] protected VerletWorldRunner runner;

        [Header("Particles")]
        [SerializeField, Min(0f)] protected float particleRadius = 0.1f;
        [Tooltip("Mass of one particle. Used to push Physics Core bodies and to split constraint corrections.")]
        [SerializeField, Min(0.0001f)] protected float particleMass = 0.05f;

        [Header("Links")]
        [SerializeField, Range(0f, 1f)] protected float stiffness = 1f;
        [Tooltip("A link breaks when stretched past rest length times this. 0 = never.")]
        [SerializeField, Min(0f)] protected float tearRatio;

        private readonly List<ParticleId> _particles = new List<ParticleId>();
        private readonly List<ConstraintId> _links = new List<ConstraintId>();
        private readonly List<ConstraintId> _otherConstraints = new List<ConstraintId>();

        public VerletWorldRunner Runner => runner;
        public VerletWorld World => runner != null ? runner.World : null;
        public IReadOnlyList<ParticleId> Particles => _particles;

        /// <summary>Distance constraints drawn by renderers. Broken links stay in the list but are not alive.</summary>
        public IReadOnlyList<ConstraintId> Links => _links;

        public bool IsBuilt { get; private set; }

        protected virtual void OnEnable()
        {
            if (runner == null)
            {
                Debug.LogError($"{name}: {GetType().Name} needs a VerletWorldRunner.", this);
                return;
            }

            Build(runner.World);
            IsBuilt = true;
        }

        protected virtual void OnDisable()
        {
            if (!IsBuilt) return;

            var world = runner != null ? runner.World : null;
            if (world != null)
            {
                foreach (var id in _otherConstraints) world.RemoveConstraint(id);
                foreach (var id in _links) world.RemoveConstraint(id);
                foreach (var id in _particles) world.RemoveParticle(id);
            }

            _particles.Clear();
            _links.Clear();
            _otherConstraints.Clear();
            IsBuilt = false;
        }

        /// <summary>Creates the particles and constraints. Use the helpers below so they get cleaned up.</summary>
        protected abstract void Build(VerletWorld world);

        protected ParticleId AddParticle(VerletWorld world, Vector2 position, bool pinned)
        {
            var id = world.AddParticle(position, particleRadius, particleMass);
            if (pinned) world.SetPinned(id, true);
            _particles.Add(id);
            return id;
        }

        protected ConstraintId AddLink(VerletWorld world, ParticleId a, ParticleId b)
        {
            var id = world.AddDistance(a, b, stiffness, tearRatio);
            _links.Add(id);
            return id;
        }

        protected ConstraintId AddConstraint(ConstraintId id)
        {
            _otherConstraints.Add(id);
            return id;
        }
    }
}
