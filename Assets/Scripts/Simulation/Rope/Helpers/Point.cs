using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Environment.Rope
{
    [System.Serializable]
    public class Point
    {
        public Vector2 currentPos;
        public Vector2 prevPos;
        public GameObject gameObject;
        public bool isFixed;

        // Position at the start of the current physics step. Collision tests use the
        // path from here to currentPos, so a fast point can't skip through a thin box
        // and a deep point is pushed back out of the side it came from.
        [System.NonSerialized] public Vector2 stepStartPos;

        // Position at the end of the previous physics step. The renderer draws between
        // this and currentPos so the motion looks smooth between FixedUpdates.
        [System.NonSerialized] public Vector2 renderFromPos;

        // Contact found during this step. Friction and bounce are applied once per step
        // from this, not once per solver iteration. Filled by both the SAT colliders and
        // the Physics Core 2D world, so the response code doesn't care where it came from.
        [System.NonSerialized] public bool hasContact;
        [System.NonSerialized] public Vector2 contactNormal;   // points out of the surface
        [System.NonSerialized] public Vector2 contactPoint;    // on the surface, world space
        [System.NonSerialized] public float contactFriction;
        [System.NonSerialized] public float contactBounciness;
        [System.NonSerialized] public bool contactTears;
        // Set when the surface is a Physics Core 2D body, so the rope can push it back.
        [System.NonSerialized] public bool contactHasBody;
        [System.NonSerialized] public Unity.U2D.Physics.PhysicsBody contactBody;
        
        private readonly HashSet<Stick> _connectedSticks = new();
        private readonly Color _fixedColor = new(1f, 0f, 0.4f);
        private readonly Color _normalColor = new(0.99f, 0.67f, 0.8f);
        private Transform _parent;
        private SpriteRenderer _renderer;

        public Point(Vector2 currentPos, Vector2 prevPos, float size, GameObject pointPrefab, Transform parent)
        {
            this.currentPos = currentPos;
            this.prevPos = prevPos;
            stepStartPos = currentPos;
            renderFromPos = currentPos;
            
            gameObject = Object.Instantiate(pointPrefab, parent, true);
            
            gameObject.transform.position = this.currentPos;
            gameObject.transform.localScale = Vector3.one * size * 2;
            
            _renderer = gameObject.GetComponent<SpriteRenderer>();

            SetFixed(false);
        }

        public void Connect(Stick stick)
        {
            _connectedSticks.Add(stick);
        }

        public void Disconnect(Stick stick)
        {
            _connectedSticks.Remove(stick);
        }

        public bool IsConnectedToAnyStick()
        {
            return _connectedSticks.Count > 0;
        }

        /// <summary>
        /// Position to draw at. alpha is how far we are between the last two physics
        /// steps (0..1). Fixed points are drawn where they are, so dragging them
        /// with the mouse doesn't lag behind the cursor.
        /// </summary>
        public Vector2 GetRenderPos(float alpha)
        {
            if (isFixed) return currentPos;
            return Vector2.Lerp(renderFromPos, currentPos, alpha);
        }

        /// <summary>Snaps the renderer to currentPos (used by the editor tools).</summary>
        public void UpdateRenderer()
        {
            renderFromPos = currentPos;
            if (gameObject != null)
                gameObject.transform.position = currentPos;
        }

        public void UpdateRenderer(float alpha)
        {
            if (gameObject != null)
                gameObject.transform.position = GetRenderPos(alpha);
        }

        public void SetFixed(bool value)
        {
            isFixed = value;
            
            if (_renderer != null)
            {
                _renderer.color = isFixed ? _fixedColor : _normalColor;
            }
        }

        public void Destroy()
        {
            if (gameObject != null)
            {
#if UNITY_EDITOR
                Object.DestroyImmediate(gameObject);
#else
                Object.Destroy(gameObject);
#endif  
            }
        }

        
    }
    
}