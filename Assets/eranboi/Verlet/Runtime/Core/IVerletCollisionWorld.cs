using UnityEngine;

namespace eranboi.Verlet
{
    /// <summary>
    /// A particle that the world wants pushed out of the solid geometry.
    /// </summary>
    public struct CollisionQuery
    {
        /// <summary>Where the particle was at the start of this step. Tells which side it came from.</summary>
        public Vector2 Start;

        /// <summary>Where the particle is now.</summary>
        public Vector2 Position;

        public float Radius;
    }

    /// <summary>
    /// Result of pushing a particle out. <see cref="Position"/> is the corrected center.
    /// </summary>
    public struct CollisionHit
    {
        public Vector2 Position;

        /// <summary>Unit normal pointing out of the surface, toward the particle.</summary>
        public Vector2 Normal;

        /// <summary>Contact point on the surface, in world space.</summary>
        public Vector2 Point;

        public float Friction;
        public float Bounciness;

        /// <summary>
        /// Opaque index the collision world uses to find the surface again in
        /// <see cref="IVerletCollisionWorld.ApplyImpulse"/>. Only valid during this step.
        /// </summary>
        public int Surface;
    }

    /// <summary>
    /// Port for solid geometry the particles collide with. The core engine knows nothing
    /// about Unity's physics; adapters (Physics Core 2D, simple boxes, a tile grid) implement
    /// this. Positions are world space.
    /// </summary>
    public interface IVerletCollisionWorld
    {
        /// <summary>Called once at the start of every step, before any other call.</summary>
        void BeginStep();

        /// <summary>
        /// Cheap broad-phase test: can anything in this world touch the given bounds?
        /// Returning true when unsure is fine. Returning false skips the world for the step.
        /// </summary>
        bool Overlaps(Vector2 min, Vector2 max);

        /// <summary>
        /// Pushes the particle out of everything it touches, using the path from
        /// <see cref="CollisionQuery.Start"/> so fast particles can't skip thin geometry.
        /// Returns false when there is no contact.
        /// </summary>
        bool Collide(in CollisionQuery query, out CollisionHit hit);

        /// <summary>
        /// Momentum the particle lost against <paramref name="surface"/>. Static geometry ignores it.
        /// </summary>
        void ApplyImpulse(int surface, Vector2 impulse, Vector2 point);
    }
}
