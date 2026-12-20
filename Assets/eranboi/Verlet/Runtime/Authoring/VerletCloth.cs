using UnityEngine;

namespace eranboi.Verlet.Authoring
{
    /// <summary>A grid of particles hanging down from this transform, linked to their neighbours.</summary>
    public sealed class VerletCloth : VerletShape
    {
        [Header("Cloth")]
        [SerializeField, Min(2)] private int columns = 10;
        [SerializeField, Min(2)] private int rows = 10;
        [SerializeField, Min(0.01f)] private float spacing = 0.5f;
        [Tooltip("Pin every Nth particle of the top row. 0 = nothing pinned.")]
        [SerializeField, Min(0)] private int pinEvery = 4;

        protected override void Build(VerletWorld world)
        {
            var grid = new ParticleId[columns, rows];
            Vector2 origin = transform.position;

            for (var x = 0; x < columns; x++)
            {
                for (var y = 0; y < rows; y++)
                {
                    var pinned = y == 0 && pinEvery > 0 && x % pinEvery == 0;
                    grid[x, y] = AddParticle(world, origin + new Vector2(x * spacing, -y * spacing), pinned);
                }
            }

            for (var y = 0; y < rows; y++)
            {
                for (var x = 0; x < columns - 1; x++) AddLink(world, grid[x, y], grid[x + 1, y]);
            }

            for (var x = 0; x < columns; x++)
            {
                for (var y = 0; y < rows - 1; y++) AddLink(world, grid[x, y], grid[x, y + 1]);
            }
        }
    }
}
