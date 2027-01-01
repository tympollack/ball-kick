using System;
using System.Collections.Generic;

namespace BallKick.SimCore.World
{
    public readonly struct PropDeltaRecord
    {
        public string ChunkKey { get; }
        public string PropKey { get; }
        public int DamageUsd { get; }
        public bool IsDestroyed { get; }
        public string SurfaceState { get; }
        public long BrokenAtUnixSec { get; }
        public int RepairDurationSec { get; }

        public PropDeltaRecord(
            string chunkKey,
            string propKey,
            int damageUsd,
            bool isDestroyed,
            string surfaceState,
            long brokenAtUnixSec,
            int repairDurationSec)
        {
            ChunkKey = chunkKey ?? string.Empty;
            PropKey = propKey ?? string.Empty;
            DamageUsd = damageUsd < 0 ? 0 : damageUsd;
            IsDestroyed = isDestroyed;
            SurfaceState = string.IsNullOrWhiteSpace(surfaceState) ? "intact" : surfaceState;
            BrokenAtUnixSec = brokenAtUnixSec;
            RepairDurationSec = repairDurationSec < 1 ? 1 : repairDurationSec;
        }
    }

    /// <summary>
    /// Sparse Matrix delta persistence aligned with ballkick.world_deltas.
    /// Intact world lives implicitly in the chunk seed (0 stored rows for unvisited
    /// or intact chunks). Lazy evaluation restores expired props mathematically on
    /// chunk read: (nowUnixSec - brokenAtUnixSec) >= repairDurationSec.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class WorldDeltaStore
    {
        public const int DefaultRepairDurationSec = 3600; // 1 hour municipal repair cycle.

        private readonly Dictionary<string, Dictionary<string, PropDeltaRecord>> _byChunk =
            new Dictionary<string, Dictionary<string, PropDeltaRecord>>(StringComparer.Ordinal);

        public int DefaultRepairSec { get; }

        public WorldDeltaStore(int defaultRepairSec = DefaultRepairDurationSec)
        {
            DefaultRepairSec = defaultRepairSec < 1 ? 1 : defaultRepairSec;
        }

        public int TotalStoredRows
        {
            get
            {
                int total = 0;
                foreach (var kv in _byChunk) total += kv.Value.Count;
                return total;
            }
        }

        public int StoredChunkCount => _byChunk.Count;

        public void RecordPropDelta(
            string chunkKey,
            string propKey,
            int damageUsd,
            bool isDestroyed,
            string surfaceState,
            long nowUnixSec,
            int? repairDurationSecOverride = null)
        {
            if (string.IsNullOrWhiteSpace(chunkKey) || string.IsNullOrWhiteSpace(propKey))
            {
                return;
            }

            if (!isDestroyed && (string.IsNullOrWhiteSpace(surfaceState) || surfaceState == "intact") && damageUsd <= 0)
            {
                RemoveDelta(chunkKey, propKey);
                return;
            }

            if (!_byChunk.TryGetValue(chunkKey, out var chunkMap))
            {
                chunkMap = new Dictionary<string, PropDeltaRecord>(StringComparer.Ordinal);
                _byChunk[chunkKey] = chunkMap;
            }

            int repairSec = repairDurationSecOverride.HasValue && repairDurationSecOverride.Value >= 1
                ? repairDurationSecOverride.Value
                : DefaultRepairSec;

            chunkMap[propKey] = new PropDeltaRecord(
                chunkKey,
                propKey,
                damageUsd,
                isDestroyed,
                surfaceState,
                nowUnixSec,
                repairSec);
        }

        /// <summary>
        /// Evaluates a chunk lazily: any prop whose repair timer elapsed is restored
        /// automatically and pruned from sparse storage (no background sweep needed).
        /// </summary>
        public IReadOnlyDictionary<string, PropDeltaRecord> ReadChunkDeltas(string chunkKey, long nowUnixSec)
        {
            if (string.IsNullOrWhiteSpace(chunkKey) || !_byChunk.TryGetValue(chunkKey, out var chunkMap))
            {
                return EmptyMap;
            }

            var expiredKeys = new List<string>();
            foreach (var kv in chunkMap)
            {
                if ((nowUnixSec - kv.Value.BrokenAtUnixSec) >= kv.Value.RepairDurationSec)
                {
                    expiredKeys.Add(kv.Key);
                }
            }

            for (int i = 0; i < expiredKeys.Count; i++)
            {
                chunkMap.Remove(expiredKeys[i]);
            }

            if (chunkMap.Count == 0)
            {
                _byChunk.Remove(chunkKey);
                return EmptyMap;
            }

            return chunkMap;
        }

        public bool IsPropDestroyed(string chunkKey, string propKey, long nowUnixSec)
        {
            var deltas = ReadChunkDeltas(chunkKey, nowUnixSec);
            return deltas.TryGetValue(propKey, out var rec) && rec.IsDestroyed;
        }

        public void RemoveDelta(string chunkKey, string propKey)
        {
            if (!_byChunk.TryGetValue(chunkKey, out var chunkMap)) return;
            chunkMap.Remove(propKey);
            if (chunkMap.Count == 0)
            {
                _byChunk.Remove(chunkKey);
            }
        }

        public void Clear() => _byChunk.Clear();

        private static readonly IReadOnlyDictionary<string, PropDeltaRecord> EmptyMap =
            new Dictionary<string, PropDeltaRecord>();
    }
}
