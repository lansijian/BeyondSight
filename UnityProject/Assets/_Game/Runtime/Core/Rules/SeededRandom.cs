// Deterministic RNG wrapper. Never seed from frame timing (GDD engineering rule).
using System;

namespace BeyondSight.Core.Rules
{
    public sealed class SeededRandom
    {
        private readonly Random _rng;
        public readonly int Seed;

        public SeededRandom(int seed)
        {
            Seed = seed;
            _rng = new Random(seed);
        }

        public int NextInt(int minInclusive, int maxExclusive) => _rng.Next(minInclusive, maxExclusive);
        public double NextDouble() => _rng.NextDouble();

        /// <summary>value * (1 + jitter), jitter in [-range, +range], deterministic.</summary>
        public float Jitter(float value, float range)
        {
            double j = (_rng.NextDouble() * 2.0 - 1.0) * range;
            return value * (float)(1.0 + j);
        }
    }
}
