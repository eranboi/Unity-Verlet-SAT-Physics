using System;

namespace eranboi.Verlet
{
    /// <summary>
    /// Handle to a particle in a <see cref="VerletWorld"/>. Stays safe to hold after the
    /// particle is removed: the world will report it as not alive instead of pointing at
    /// a reused slot.
    /// </summary>
    public readonly struct ParticleId : IEquatable<ParticleId>
    {
        internal readonly int Index;
        internal readonly int Generation;

        internal ParticleId(int index, int generation)
        {
            Index = index;
            Generation = generation;
        }

        /// <summary>False for <c>default</c>. Use <see cref="VerletWorld.IsAlive(ParticleId)"/> to check removal.</summary>
        public bool IsValid => Generation > 0;

        public bool Equals(ParticleId other) => Index == other.Index && Generation == other.Generation;
        public override bool Equals(object obj) => obj is ParticleId other && Equals(other);
        public override int GetHashCode() => (Index * 397) ^ Generation;
        public static bool operator ==(ParticleId a, ParticleId b) => a.Equals(b);
        public static bool operator !=(ParticleId a, ParticleId b) => !a.Equals(b);
        public override string ToString() => $"Particle({Index}:{Generation})";
    }

    public enum ConstraintKind : byte
    {
        Distance,
        Angle
    }

    /// <summary>Handle to a constraint in a <see cref="VerletWorld"/>.</summary>
    public readonly struct ConstraintId : IEquatable<ConstraintId>
    {
        public readonly ConstraintKind Kind;
        internal readonly int Index;
        internal readonly int Generation;

        internal ConstraintId(ConstraintKind kind, int index, int generation)
        {
            Kind = kind;
            Index = index;
            Generation = generation;
        }

        public bool IsValid => Generation > 0;

        public bool Equals(ConstraintId other) =>
            Kind == other.Kind && Index == other.Index && Generation == other.Generation;

        public override bool Equals(object obj) => obj is ConstraintId other && Equals(other);
        public override int GetHashCode() => ((int)Kind * 7919) ^ (Index * 397) ^ Generation;
        public static bool operator ==(ConstraintId a, ConstraintId b) => a.Equals(b);
        public static bool operator !=(ConstraintId a, ConstraintId b) => !a.Equals(b);
        public override string ToString() => $"{Kind}({Index}:{Generation})";
    }
}
