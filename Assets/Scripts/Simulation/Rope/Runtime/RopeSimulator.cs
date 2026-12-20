using System.Collections.Generic;
using ArrowPath.Utils;
using Environment.Rope;
using Environment.Seperating_Axis_Theorem;
using Unity.U2D.Physics;
using UnityEngine;

/// <summary>
    /// Main simulator that manages all ropes and their physics simulation
    /// </summary>
    public class RopeSimulator : Singleton<RopeSimulator>
    {


        [Header("Simulation Settings")]
        [SerializeField] private float gravity = 9.81f;
        [SerializeField] [Range(1, 50)] private int numIterations = 10;
        [SerializeField] private bool simulate = true;
        [SerializeField] private float tearLength = 5f;

        [Header("Collision & Rendering")]
        [Tooltip("Also stop box corners from poking through the middle of sticks.")]
        [SerializeField] private bool stickCollisions = true;
        [Tooltip("Draw ropes between the last two physics steps so motion is smooth at any frame rate.")]
        [SerializeField] private bool interpolate = true;

        [Header("Physics Core 2D")]
        [Tooltip("Collide ropes with shapes in the Physics Core 2D default world (ground, walls, props).")]
        [SerializeField] private bool collideWithPhysicsCore = true;
        
        [Header("Colliders")]
        private readonly List<SatCollider> _colliders = new();
        
        // All ropes in the simulation
        private readonly HashSet<Rope> _allRopes = new();
        
        public float Gravity => gravity;
        public int NumIterations => numIterations;
        public bool IsSimulating => simulate;
        public float TearLength => tearLength;
        public bool StickCollisions => stickCollisions;
        public bool CollideWithPhysicsCore => collideWithPhysicsCore;

        // The rope only reads from this world (queries) and pushes its dynamic bodies.
        // It never adds bodies of its own to it.
        public PhysicsWorld PhysicsCoreWorld => PhysicsWorld.defaultWorld;
        public PhysicsQuery.QueryFilter PhysicsCoreFilter => PhysicsQuery.QueryFilter.Everything;

        private void FixedUpdate()
        {
            if (!simulate) return;

            foreach (var rope in _allRopes)
            {
                if (rope != null && rope.gameObject.activeInHierarchy)
                    rope.Simulate();
            }
        }

        private void Update()
        {
            // Physics runs in FixedUpdate, the screen refreshes at its own rate. Drawing
            // the latest physics state directly makes the rope stutter, so draw it
            // between the previous and the latest physics step instead.
            var alpha = 1f;
            if (simulate && interpolate && Time.fixedDeltaTime > 0f)
                alpha = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);

            foreach (var rope in _allRopes)
            {
                if (rope != null && rope.gameObject.activeInHierarchy)
                    rope.UpdateRenderers(alpha);
            }
        }

        public void RegisterRope(Rope rope)
        {
            _allRopes.Add(rope);
        }

        public void UnregisterRope(Rope rope)
        {
            _allRopes.Remove(rope);
        }

        public void AddCollider(SatCollider col)
        {
            if (!_colliders.Contains(col))
                _colliders.Add(col);
        }

        public void RemoveCollider(SatCollider col)
        {
            _colliders.Remove(col);
        }

        public List<SatCollider> GetColliders()
        {
            return new List<SatCollider>(_colliders);
        }

        public void ToggleSimulation()
        {
            simulate = !simulate;
        }

        public void SetSimulation(bool value)
        {
            simulate = value;
        }
    }