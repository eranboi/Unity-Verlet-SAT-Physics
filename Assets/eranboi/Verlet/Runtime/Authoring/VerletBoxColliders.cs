using UnityEngine;

namespace eranboi.Verlet.Authoring
{
    /// <summary>
    /// Simple solid boxes without Unity physics: each listed transform is a box, sized by its
    /// lossy scale. Boxes are re-read before every step, so they can be moved around.
    /// For a real level use Physics Core 2D shapes instead (PhysicsCoreCollisionSource).
    /// </summary>
    public sealed class VerletBoxColliders : MonoBehaviour
    {
        [SerializeField] private VerletWorldRunner runner;
        [SerializeField] private Transform[] boxes = new Transform[0];
        [SerializeField, Range(0f, 1f)] private float friction;
        [SerializeField, Range(0f, 1f)] private float bounciness;

        private readonly BoxCollisionWorld _collisionWorld = new BoxCollisionWorld();

        private void OnEnable()
        {
            if (runner == null) return;
            Sync();
            runner.World.AddCollisionWorld(_collisionWorld);
            runner.BeforeStep += Sync;
        }

        private void OnDisable()
        {
            if (runner == null) return;
            runner.BeforeStep -= Sync;
            runner.World.RemoveCollisionWorld(_collisionWorld);
        }

        private void Sync()
        {
            _collisionWorld.Clear();
            foreach (var box in boxes)
            {
                if (box == null || !box.gameObject.activeInHierarchy) continue;

                Vector2 scale = box.lossyScale;
                _collisionWorld.Add(new VerletBox
                {
                    Center = box.position,
                    HalfSize = new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)) * 0.5f,
                    Rotation = box.eulerAngles.z * Mathf.Deg2Rad,
                    Friction = friction,
                    Bounciness = bounciness
                });
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.cyan;
            foreach (var box in boxes)
            {
                if (box == null) continue;
                Gizmos.matrix = Matrix4x4.TRS(box.position, box.rotation, Vector3.one);
                Gizmos.DrawWireCube(Vector3.zero, new Vector3(box.lossyScale.x, box.lossyScale.y, 0f));
            }
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
