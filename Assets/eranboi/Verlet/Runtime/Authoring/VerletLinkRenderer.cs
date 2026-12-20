using System.Collections.Generic;
using UnityEngine;

namespace eranboi.Verlet.Authoring
{
    /// <summary>
    /// Draws every link of a <see cref="VerletShape"/> as a thin quad, all in one mesh.
    /// One draw call per shape instead of one GameObject per link. Positions are
    /// interpolated between physics steps, so motion is smooth.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class VerletLinkRenderer : MonoBehaviour
    {
        [SerializeField] private VerletShape shape;
        [SerializeField, Min(0.001f)] private float width = 0.1f;
        [SerializeField] private Color color = new Color(0.99f, 0.67f, 0.8f);

        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Color> _colors = new List<Color>();
        private readonly List<int> _triangles = new List<int>();
        private Mesh _mesh;

        private void Awake()
        {
            _mesh = new Mesh { name = "Verlet Links" };
            _mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }

        private void LateUpdate()
        {
            _vertices.Clear();
            _colors.Clear();
            _triangles.Clear();

            if (shape != null && shape.IsBuilt && shape.Runner != null)
            {
                var world = shape.World;
                var alpha = shape.Runner.RenderAlpha;
                var halfWidth = width * 0.5f;

                foreach (var link in shape.Links)
                {
                    if (!world.TryGetEnds(link, out var a, out var b)) continue;

                    var pa = world.GetRenderPosition(a, alpha);
                    var pb = world.GetRenderPosition(b, alpha);
                    var along = pb - pa;
                    if (along.sqrMagnitude < 1e-12f) continue;

                    var side = new Vector2(-along.y, along.x).normalized * halfWidth;
                    var start = _vertices.Count;

                    _vertices.Add(transform.InverseTransformPoint(pa - side));
                    _vertices.Add(transform.InverseTransformPoint(pa + side));
                    _vertices.Add(transform.InverseTransformPoint(pb + side));
                    _vertices.Add(transform.InverseTransformPoint(pb - side));
                    for (var i = 0; i < 4; i++) _colors.Add(color);

                    _triangles.Add(start);
                    _triangles.Add(start + 1);
                    _triangles.Add(start + 2);
                    _triangles.Add(start);
                    _triangles.Add(start + 2);
                    _triangles.Add(start + 3);
                }
            }

            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
        }
    }
}
