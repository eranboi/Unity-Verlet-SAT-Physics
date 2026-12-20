using System;
using UnityEngine;

namespace eranboi.Verlet.Authoring
{
    /// <summary>
    /// Owns one <see cref="VerletWorld"/> and steps it in FixedUpdate. Renderers read
    /// <see cref="RenderAlpha"/> to draw between the last two steps. Not a singleton:
    /// put one in the scene and give it to the components that need it in the inspector.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class VerletWorldRunner : MonoBehaviour
    {
        [SerializeField] private Vector2 gravity = new Vector2(0f, -9.81f);
        [SerializeField, Range(1, 50)] private int iterations = 10;
        [Tooltip("Velocity kept each step. 1 = no damping.")]
        [SerializeField, Range(0.9f, 1f)] private float damping = 1f;
        [SerializeField] private bool simulate = true;
        [Tooltip("Draw between the last two physics steps so motion is smooth at any frame rate.")]
        [SerializeField] private bool interpolate = true;

        private VerletWorld _world;

        public VerletWorld World => _world ??= CreateWorld();

        /// <summary>0 = previous step, 1 = latest step. Pass it to GetRenderPosition.</summary>
        public float RenderAlpha { get; private set; } = 1f;

        public bool Simulate
        {
            get => simulate;
            set => simulate = value;
        }

        /// <summary>Raised right before each step. Sync moving colliders or apply input here.</summary>
        public event Action BeforeStep;

        /// <summary>Raised right after each step. Read contacts here.</summary>
        public event Action AfterStep;

        private VerletWorld CreateWorld()
        {
            var world = new VerletWorld();
            ApplySettings(world);
            return world;
        }

        private void ApplySettings(VerletWorld world)
        {
            world.Gravity = gravity;
            world.Iterations = iterations;
            world.Damping = damping;
        }

        private void OnValidate()
        {
            if (_world != null) ApplySettings(_world);
        }

        private void FixedUpdate()
        {
            if (!simulate) return;

            BeforeStep?.Invoke();
            World.Step(Time.fixedDeltaTime);
            AfterStep?.Invoke();
        }

        private void Update()
        {
            RenderAlpha = simulate && interpolate && Time.fixedDeltaTime > 0f
                ? Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime)
                : 1f;
        }
    }
}
