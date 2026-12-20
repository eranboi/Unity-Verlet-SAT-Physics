using UnityEngine;

namespace eranboi.Verlet.Authoring
{
    /// <summary>
    /// A rope or chain along a path of transforms. With a bend limit below 180 degrees it
    /// becomes a stiff chain: a tail, a spine, a creature's neck.
    /// </summary>
    public sealed class VerletRope : VerletShape
    {
        [Header("Rope")]
        [Tooltip("The rope runs through these points in order. Needs at least two.")]
        [SerializeField] private Transform[] path = new Transform[0];
        [SerializeField, Min(0.01f)] private float spacing = 0.25f;
        [SerializeField] private bool pinStart = true;
        [SerializeField] private bool pinEnd;

        [Tooltip("How far the rope may bend at each joint, in degrees. 180 = free rope.")]
        [SerializeField, Range(0f, 180f)] private float bendLimit = 180f;
        [SerializeField, Range(0f, 1f)] private float bendStiffness = 1f;

        protected override void Build(VerletWorld world)
        {
            if (path == null || path.Length < 2) return;

            var previous = default(ParticleId);
            var beforePrevious = default(ParticleId);

            for (var segment = 0; segment < path.Length - 1; segment++)
            {
                if (path[segment] == null || path[segment + 1] == null) continue;

                Vector2 from = path[segment].position;
                Vector2 to = path[segment + 1].position;
                var steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / spacing));

                // The first segment also places its start point; later ones start where the last ended.
                for (var step = segment == 0 ? 0 : 1; step <= steps; step++)
                {
                    var position = Vector2.Lerp(from, to, step / (float)steps);
                    var isFirst = !previous.IsValid;
                    var isLast = segment == path.Length - 2 && step == steps;
                    var particle = AddParticle(world, position, (isFirst && pinStart) || (isLast && pinEnd));

                    if (previous.IsValid) AddLink(world, previous, particle);

                    if (bendLimit < 180f && beforePrevious.IsValid)
                        AddConstraint(world.AddAngle(beforePrevious, previous, particle, -bendLimit, bendLimit, bendStiffness));

                    beforePrevious = previous;
                    previous = particle;
                }
            }
        }
    }
}
