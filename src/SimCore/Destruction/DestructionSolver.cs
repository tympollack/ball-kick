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
            int shardsAllocated)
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
        }
    }

    /// <summary>
    /// Tracks pre-allocated per-material debris budgets, one-shot isBroken latches,
    /// and causal domino kick attribution without allocating shards on hot paths.
    /// </summary>
    public sealed class DestructionSolver
    {
        public int MaxActiveDebris { get; }
        public int ActiveDebrisCount { get; private set; }

        private readonly Dictionary<string, int> _materialPoolCaps;
        private readonly Dictionary<string, int> _materialActive = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _brokenLatch = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<(string MaterialId, int Count)> _activeQueue = new Queue<(string, int)>();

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

        /// <summary>
        /// Attempts to shatter a prop instance. Guarded by a one-shot isBroken latch so
        /// duplicate collisions never emit duplicate break events. Always stays under
        /// MaxActiveDebris by recycling oldest debris when needed.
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
            out PropBreakEvent breakEvent)
        {
            if (!_brokenLatch.Add(propInstanceId))
            {
                breakEvent = default;
                return false;
            }

            int matCap = _materialPoolCaps.TryGetValue(materialId, out int cap) ? cap : 20;
            int clampedDesired = desiredShards < 1 ? 1 : (desiredShards > matCap ? matCap : desiredShards);
            int currentMatActive = GetActiveDebrisForMaterial(materialId);

            // Recycle oldest bursts to stay strictly inside the global active-debris cap.
            while ((ActiveDebrisCount + clampedDesired > MaxActiveDebris || currentMatActive + clampedDesired > matCap) && _activeQueue.Count > 0)
            {
                var oldest = _activeQueue.Dequeue();
                ActiveDebrisCount = System.Math.Max(0, ActiveDebrisCount - oldest.Count);
                int prev = GetActiveDebrisForMaterial(oldest.MaterialId);
                _materialActive[oldest.MaterialId] = System.Math.Max(0, prev - oldest.Count);
                currentMatActive = GetActiveDebrisForMaterial(materialId);
            }

            int roomGlobal = System.Math.Max(0, MaxActiveDebris - ActiveDebrisCount);
            int roomMat = System.Math.Max(0, matCap - currentMatActive);
            int allocated = System.Math.Min(clampedDesired, System.Math.Min(roomGlobal, roomMat));

            if (allocated > 0)
            {
                ActiveDebrisCount += allocated;
                _materialActive[materialId] = currentMatActive + allocated;
                _activeQueue.Enqueue((materialId, allocated));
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
                allocated);

            return true;
        }

        public void ReleaseDebris(string materialId, int count)
        {
            if (count <= 0) return;
            ActiveDebrisCount = System.Math.Max(0, ActiveDebrisCount - count);
            int prev = GetActiveDebrisForMaterial(materialId);
            _materialActive[materialId] = System.Math.Max(0, prev - count);
        }

        public void Reset()
        {
            _brokenLatch.Clear();
            _materialActive.Clear();
            _activeQueue.Clear();
            ActiveDebrisCount = 0;
        }
    }
}
