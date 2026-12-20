using eranboi.Verlet.Authoring;
using UnityEngine;
using UnityEngine.InputSystem;

namespace eranboi.Verlet.Samples
{
    /// <summary>
    /// Debug tool for trying the engine: left mouse drags the nearest particle, right click
    /// pins or unpins it, Space pauses the simulation.
    /// </summary>
    public sealed class VerletPointerDrag : MonoBehaviour
    {
        [SerializeField] private VerletWorldRunner runner;
        [SerializeField] private Camera viewCamera;
        [SerializeField, Min(0f)] private float grabDistance = 0.3f;

        private ParticleId _dragged;
        private bool _draggedWasPinned;
        private Vector2 _pointer;

        private void OnEnable()
        {
            if (runner != null) runner.BeforeStep += MoveDragged;
        }

        private void OnDisable()
        {
            if (runner != null) runner.BeforeStep -= MoveDragged;
            Release();
        }

        private void Update()
        {
            var mouse = Mouse.current;
            if (runner == null || viewCamera == null || mouse == null) return;

            _pointer = viewCamera.ScreenToWorldPoint(mouse.position.ReadValue());
            var world = runner.World;

            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
                runner.Simulate = !runner.Simulate;

            if (mouse.leftButton.wasPressedThisFrame && world.TryFindNearestParticle(_pointer, grabDistance, out var grabbed))
            {
                _dragged = grabbed;
                _draggedWasPinned = world.IsPinned(grabbed);
                world.SetPinned(grabbed, true); // pinned particles follow the pointer exactly
            }

            if (mouse.leftButton.wasReleasedThisFrame) Release();

            if (mouse.rightButton.wasPressedThisFrame && world.TryFindNearestParticle(_pointer, grabDistance, out var toggled))
                world.SetPinned(toggled, !world.IsPinned(toggled));

            // While paused, still move the dragged particle so the scene can be arranged.
            if (!runner.Simulate) MoveDragged();
        }

        private void MoveDragged()
        {
            if (runner != null && runner.World.IsAlive(_dragged))
                runner.World.SetPosition(_dragged, _pointer);
        }

        private void Release()
        {
            if (runner != null && runner.World.IsAlive(_dragged))
                runner.World.SetPinned(_dragged, _draggedWasPinned);
            _dragged = default;
        }
    }
}
