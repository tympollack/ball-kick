namespace BallKick.SimCore.Random
{
    public interface IDeterministicRng
    {
        uint Seed { get; }
        uint NextUInt32();
        float NextFloat01();
        float Range(float minInclusive, float maxInclusive);
        int RangeInt(int minInclusive, int maxExclusive);
        void Reset(uint seed);
    }

    /// <summary>
    /// Fast cross-platform deterministic PRNG (Mulberry32-style mixer).
    /// </summary>
    public sealed class DeterministicRng : IDeterministicRng
    {
        private uint _state;
        public uint Seed { get; private set; }

        public DeterministicRng(int seed) : this(unchecked((uint)seed))
        {
        }

        public DeterministicRng(uint seed)
        {
            Seed = seed;
            _state = seed;
        }

        public uint NextUInt32()
        {
            unchecked
            {
                _state += 0x6D2B79F5u;
                uint t = _state;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return t ^ (t >> 14);
            }
        }

        public float NextFloat01()
        {
            return (NextUInt32() >> 8) * (1f / 16777216f);
        }

        public float Range(float minInclusive, float maxInclusive)
        {
            return minInclusive + ((maxInclusive - minInclusive) * NextFloat01());
        }

        public int RangeInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                return minInclusive;
            }
            uint span = (uint)(maxExclusive - minInclusive);
            return minInclusive + (int)(NextUInt32() % span);
        }

        public void Reset(uint seed)
        {
            Seed = seed;
            _state = seed;
        }
    }
}
