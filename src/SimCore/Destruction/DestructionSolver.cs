using System;
using System.Collections.Generic;
using BallKick.SimCore.Math;

namespace BallKick.SimCore.Destruction
{
    public readonly struct PropBreakEvent
    {
        public string RunId { get; }
        public string PropInstanceId { get; }
        public string PropId { get; }
        public string Label { get; }
        public string MaterialId { get; }
        public int BaseCostCents { get; }
        public long CausedByKickId { get; }
        public int ChainDepth { get; }
        public SimVec3 Position { get; }
        public float ImpactSpeedMps { get; }
        public int ShardsAllocated { get; }
        public long BurstId { get; }

        public PropBreakEvent(
            string runId,
            string propInstanceId,
            string propId,
            string label,
            string materialId,
            int baseCostCents,
            long causedByKickId,
            int chainDepth,
            SimVec3 position,
            float impactSpeedMps,
            int shardsAllocated,
            long burstId = 0)
        {
            RunId = runId;
            PropInstanceId = propInstanceId;
            PropId = propId;
            Label = label;
            MaterialId = materialId;
            BaseCostCents = baseCostCents;
            CausedByKickId = causedByKickId;
            ChainDepth = chainDepth;
            Position = position;
            ImpactSpeedMps = impactSpeedMps;
            ShardsAllocated = shardsAllocated;
            BurstId = burstId;
        }
    }

    /// <summary>
    /// Tracks pre-allocated per-material debris budgets, one-shot isBroken latches,
    /// exact burst eviction handles, and causal domino kick attribution.
    /// </summary>
    public sealed class DestructionSolver
    {
        private sealed class ActiveBurst
        {
            public long BurstId;
            public string MaterialId = string.Empty;
            public int Remaining;
        }

        public int MaxActiveDebris { get; }
        public int ActiveDebrisCount { get; private set; }

        private readonly Dictionary<string, int> _materialPoolCaps;
        private readonly Dictionary<string, int> _materialActive = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _brokenLatch = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<ActiveBurst> _activeBursts = new List<ActiveBurst>();
        private long _nextBurstId = 1;

        public DestructionSolver(int maxActiveDebris = 120, Dictionary<string, int>? materialPoolCaps = null)
        {
            MaxActiveDebris = maxActiveDebris > 0 ? maxActiveDebris : 120;
            _materialPoolCaps = materialPoolCaps ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["glass"] = 36,
                ["ceramic"] = 28,
                ["porcelain"] = 28,
                ["electronics"] = 24,
                ["wood"] = 24,
                ["metal"] = 20,
                ["plastic"] = 24,
                ["drywall"] = 24,
            };
        }

        public bool IsBroken(string propInstanceId) => _brokenLatch.Contains(propInstanceId);

        public int GetActiveDebrisForMaterial(string materialId)
        {
            return _materialActive.TryGetValue(materialId, out int count) ? count : 0;
        }

        public int GetMaterialPoolCap(string materialId)
        {
            return _materialPoolCaps.TryGetValue(materialId, out int cap) ? cap : 20;
        }

        public bool TryBreak(
            string runId,
            string propInstanceId,
            string propId,
            string label,
            string materialId,
            int baseCostCents,
            long causedByKickId,
            int chainDepth,
            SimVec3 position,
            float impactSpeedMps,
            int desiredShards,
            out PropBreakEvent breakEvent)
        {
            return TryBreak(
                runId, propInstanceId, propId, label, materialId, baseCostCents,
                causedByKickId, chainDepth, position, impactSpeedMps, desiredShards,
                out breakEvent, out _);
        }

        /// <summary>
        /// Attempts to shatter a prop instance. Guarded by a one-shot isBroken latch.
        /// Recycles oldest matching/global bursts to stay strictly under both caps and
        /// reports the exact evicted burst IDs so renderers deactivate the right shards.
        /// </summary>
        public bool TryBreak(
            string runId,
            string propInstanceId,
            string propId,
            string label,
            string materialId,
            int baseCostCents,
            long causedByKickId,
            int chainDepth,
            SimVec3 position,
            float impactSpeedMps,
            int desiredShards,
            out PropBreakEvent breakEvent,
            out List<long> evictedBurstIds)
        {
            evictedBurstIds = new List<long>();
            if (!_brokenLatch.Add(propInstanceId))
            {
                breakEvent = default;
                return false;
            }

            int matCap = GetMaterialPoolCap(materialId);
            int clampedDesired = desiredShards < 1 ? 1 : (desiredShards > matCap ? matCap : desiredShards);
            int currentMatActive = GetActiveDebrisForMaterial(materialId);

            // First evict oldest bursts of the same material if material cap would be exceeded.
            while (currentMatActive + clampedDesired > matCap)
            {
                int idx = FindOldestBurstIndex(materialId);
                if (idx < 0) break;
                EvictBurstAt(idx, evictedBurstIds);
                currentMatActive = GetActiveDebrisForMaterial(materialId);
            }

            // Then evict oldest global bursts if total active cap would be exceeded.
            while (ActiveDebrisCount + clampedDesired > MaxActiveDebris && _activeBursts.Count > 0)
            {
                EvictBurstAt(0, evictedBurstIds);
            }

            int roomGlobal = System.Math.Max(0, MaxActiveDebris - ActiveDebrisCount);
            int roomMat = System.Math.Max(0, matCap - GetActiveDebrisForMaterial(materialId));
            int allocated = System.Math.Min(clampedDesired, System.Math.Min(roomGlobal, roomMat));
            long burstId = 0;

            if (allocated > 0)
            {
                burstId = _nextBurstId++;
                ActiveDebrisCount += allocated;
                _materialActive[materialId] = GetActiveDebrisForMaterial(materialId) + allocated;
                _activeBursts.Add(new ActiveBurst
                {
                    BurstId = burstId,
                    MaterialId = materialId,
                    Remaining = allocated,
                });
            }

            breakEvent = new PropBreakEvent(
                runId,
                propInstanceId,
                propId,
                label,
                materialId,
                baseCostCents,
                causedByKickId,
                chainDepth < 0 ? 0 : chainDepth,
                position,
                impactSpeedMps,
                allocated,
                burstId);

            return true;
        }

        public void ReleaseDebris(long burstId, int count = 1)
        {
            if (burstId <= 0 || count <= 0) return;

            for (int i = 0; i < _activeBursts.Count; i++)
            {
                var burst = _activeBursts[i];
                if (burst.BurstId != burstId) continue;

                int released = System.Math.Min(count, burst.Remaining);
                burst.Remaining -= released;
                ActiveDebrisCount = System.Math.Max(0, ActiveDebrisCount - released);
                int prev = GetActiveDebrisForMaterial(burst.MaterialId);
                _materialActive[burst.MaterialId] = System.Math.Max(0, prev - released);

                if (burst.Remaining <= 0)
                {
                    _activeBursts.RemoveAt(i);
                }
                return;
            }
        }

        public void Reset()
        {
            _brokenLatch.Clear();
            _materialActive.Clear();
            _activeBursts.Clear();
            ActiveDebrisCount = 0;
        }

        private int FindOldestBurstIndex(string materialId)
        {
            for (int i = 0; i < _activeBursts.Count; i++)
            {
                if (string.Equals(_activeBursts[i].MaterialId, materialId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        private void EvictBurstAt(int index, List<long> evictedBurstIds)
        {
            var burst = _activeBursts[index];
            _activeBursts.RemoveAt(index);
            ActiveDebrisCount = System.Math.Max(0, ActiveDebrisCount - burst.Remaining);
            int prev = GetActiveDebrisForMaterial(burst.MaterialId);
            _materialActive[burst.MaterialId] = System.Math.Max(0, prev - burst.Remaining);
            evictedBurstIds.Add(burst.BurstId);
        }
    }
}
