using eranboi.Verlet.Authoring;
using Unity.U2D.Physics;
using UnityEngine;

namespace eranboi.Verlet.PhysicsCore
{
    /// <summary>
    /// Makes a runner's particles collide with the Physics Core 2D default world: anything
    /// built with Physics Pose / Physics Area components or created from code.
    /// </summary>
    public sealed class PhysicsCoreCollisionSource : MonoBehaviour
    {
        [SerializeField] private VerletWorldRunner runner;

        private PhysicsCoreCollisionWorld _collisionWorld;

        private void OnEnable()
        {
            if (runner == null)
            {
                Debug.LogError($"{name}: PhysicsCoreCollisionSource needs a VerletWorldRunner.", this);
                return;
            }

            _collisionWorld ??= new PhysicsCoreCollisionWorld(PhysicsWorld.defaultWorld, PhysicsQuery.QueryFilter.Everything);
            runner.World.AddCollisionWorld(_collisionWorld);
        }

        private void OnDisable()
        {
            if (runner != null && _collisionWorld != null)
                runner.World.RemoveCollisionWorld(_collisionWorld);
        }
    }
}
