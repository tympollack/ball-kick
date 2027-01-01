using System;
using System.Collections.Generic;
using BallKick.SimCore.Math;
using BallKick.SimCore.Random;

namespace BallKick.SimCore.World
{
    public readonly struct ChunkCoord : IEquatable<ChunkCoord>
    {
        public int X { get; }
        public int Y { get; }

        public ChunkCoord(int x, int y)
        {
            X = x;
            Y = y;
        }

        public string ChunkKey => $"{X}:{Y}";

        public bool Equals(ChunkCoord other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is ChunkCoord other && Equals(other);
        public override int GetHashCode() => unchecked((X * 397) ^ Y);
        public override string ToString() => ChunkKey;
    }

    public readonly struct ChunkPropLayout
    {
        public string PropKey { get; }
        public string ArchetypeId { get; }
        public SimVec3 WorldPosition { get; }
        public int ReplacementCostUsd { get; }
        public bool IsCoverHedge { get; }

        public ChunkPropLayout(string propKey, string archetypeId, SimVec3 worldPosition, int replacementCostUsd, bool isCoverHedge = false)
        {
            PropKey = propKey ?? string.Empty;
            ArchetypeId = archetypeId ?? string.Empty;
            WorldPosition = worldPosition;
            ReplacementCostUsd = replacementCostUsd;
            IsCoverHedge = isCoverHedge;
        }
    }

    public sealed class SuburbanChunk
    {
        public ChunkCoord Coord { get; }
        public int DerivedSeed { get; }
        public IReadOnlyList<ChunkPropLayout> Props { get; }
        public long LastTouchedTick { get; internal set; }

        public SuburbanChunk(ChunkCoord coord, int derivedSeed, IReadOnlyList<ChunkPropLayout> props, long lastTouchedTick)
        {
            Coord = coord;
            DerivedSeed = derivedSeed;
            Props = props;
            LastTouchedTick = lastTouchedTick;
        }
    }

    /// <summary>
    /// Deterministic seed-generated suburban neighborhood chunk streamer with an
    /// active 3x3 ring (configurable radius) and bounded LRU eviction so walking
    /// across arbitrarily many blocks keeps memory completely flat.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class SuburbanChunkStreamer
    {
        public const float DefaultChunkSizeMeters = 16.0f;
        public const int DefaultRingRadius = 1; // 3x3 active ring = 9 chunks.

        private static readonly string[] BreakableArchetypes =
        {
            "by_mailbox",
            "by_lawn_gnome",
            "by_flamingo_plastic",
            "by_ceramic_planter",
            "by_greenhouse_pane",
            "by_birdbath",
        };

        private static readonly int[] ArchetypeCostsUsd =
        {
            120,
            85,
            45,
            95,
            320,
            210,
        };

        private readonly Dictionary<ChunkCoord, SuburbanChunk> _loaded = new Dictionary<ChunkCoord, SuburbanChunk>();
        private long _touchClock;

        public int WorldSeed { get; }
        public float ChunkSizeMeters { get; }
        public int RingRadius { get; }
        public int MaxActiveChunks => ((RingRadius * 2) + 1) * ((RingRadius * 2) + 1);
        public int ActiveChunkCount => _loaded.Count;
        public ChunkCoord CenterChunk { get; private set; }
        public int TotalEvictions { get; private set; }

        public SuburbanChunkStreamer(
            int worldSeed,
            float chunkSizeMeters = DefaultChunkSizeMeters,
            int ringRadius = DefaultRingRadius)
        {
            WorldSeed = worldSeed;
            ChunkSizeMeters = chunkSizeMeters < 4f ? 4f : chunkSizeMeters;
            RingRadius = ringRadius < 0 ? 0 : (ringRadius > 3 ? 3 : ringRadius);
        }

        public ChunkCoord WorldToChunk(SimVec3 worldPos)
        {
            int cx = (int)System.Math.Floor(worldPos.X / ChunkSizeMeters);
            int cy = (int)System.Math.Floor(worldPos.Z / ChunkSizeMeters);
            return new ChunkCoord(cx, cy);
        }

        public bool IsLoaded(ChunkCoord coord) => _loaded.ContainsKey(coord);

        public SuburbanChunk GetOrLoadChunk(ChunkCoord coord)
        {
            if (_loaded.TryGetValue(coord, out var existing))
            {
                existing.LastTouchedTick = ++_touchClock;
                return existing;
            }

            var created = GenerateChunk(coord, ++_touchClock);
            _loaded[coord] = created;
            return created;
        }

        /// <summary>
        /// Hydrates the active ring around worldPos and evicts any chunk outside
        /// the ring (keeping ActiveChunkCount strictly bounded to MaxActiveChunks).
        /// </summary>
        public void UpdateCenter(SimVec3 worldPos)
        {
            ChunkCoord center = WorldToChunk(worldPos);
            CenterChunk = center;

            for (int dx = -RingRadius; dx <= RingRadius; dx++)
            {
                for (int dy = -RingRadius; dy <= RingRadius; dy++)
                {
                    GetOrLoadChunk(new ChunkCoord(center.X + dx, center.Y + dy));
                }
            }

            var toEvict = new List<ChunkCoord>();
            foreach (var kv in _loaded)
            {
                if (System.Math.Abs(kv.Key.X - center.X) > RingRadius ||
                    System.Math.Abs(kv.Key.Y - center.Y) > RingRadius)
                {
                    toEvict.Add(kv.Key);
                }
            }

            for (int i = 0; i < toEvict.Count; i++)
            {
                if (_loaded.Remove(toEvict[i]))
                {
                    TotalEvictions++;
                }
            }
        }

        public static int DeriveChunkSeed(int worldSeed, int chunkX, int chunkY)
        {
            unchecked
            {
                int h = worldSeed;
                h = (h * 397) ^ (chunkX * 73856093);
                h = (h * 397) ^ (chunkY * 19349663);
                return h & 0x7FFFFFFF;
            }
        }

        public IReadOnlyCollection<SuburbanChunk> GetActiveChunks() => _loaded.Values;

        private SuburbanChunk GenerateChunk(ChunkCoord coord, long touchTick)
        {
            int seed = DeriveChunkSeed(WorldSeed, coord.X, coord.Y);
            var rng = new DeterministicRng(seed);
            float baseX = coord.X * ChunkSizeMeters;
            float baseZ = coord.Y * ChunkSizeMeters;

            var props = new List<ChunkPropLayout>(6);
            int propCount = 4 + (int)(rng.NextFloat01() * 3f); // 4..6 deterministic props per chunk.
            for (int i = 0; i < propCount; i++)
            {
                int idx = (int)(rng.NextFloat01() * BreakableArchetypes.Length);
                if (idx >= BreakableArchetypes.Length) idx = BreakableArchetypes.Length - 1;
                float lx = 1.6f + rng.NextFloat01() * (ChunkSizeMeters - 3.2f);
                float lz = 1.6f + rng.NextFloat01() * (ChunkSizeMeters - 3.2f);
                string propKey = $"{coord.ChunkKey}:p{i}";
                props.Add(new ChunkPropLayout(
                    propKey,
                    BreakableArchetypes[idx],
                    new SimVec3(baseX + lx, 0.45f, baseZ + lz),
                    ArchetypeCostsUsd[idx],
                    isCoverHedge: false));
            }

            // Deterministic hedge cover strip for cooling off the Neighborhood Grumble Meter.
            float hx = 2.5f + rng.NextFloat01() * (ChunkSizeMeters - 5.0f);
            float hz = 2.5f + rng.NextFloat01() * (ChunkSizeMeters - 5.0f);
            props.Add(new ChunkPropLayout(
                $"{coord.ChunkKey}:hedge0",
                "suburban_hedge",
                new SimVec3(baseX + hx, 0.9f, baseZ + hz),
                replacementCostUsd: 0,
                isCoverHedge: true));

            return new SuburbanChunk(coord, seed, props, touchTick);
        }
    }
}
