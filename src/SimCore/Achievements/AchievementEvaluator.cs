using System;
using System.Collections.Generic;
using System.Linq;

namespace BallKick.SimCore.Achievements
{
    /// <summary>
    /// Deterministic pure-C# evaluator and offline-first sync queue aligned with
    /// @digitalcanopy/achievements. Dirty DevOverlay runs are suppressed so tuned
    /// sandbox experiments never emit live unlocks.
    /// </summary>
    public sealed class AchievementEvaluator
    {
        private readonly List<AchievementDefinition> _definitions;
        private readonly Dictionary<string, int> _cumulativeMetrics = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _unlockedIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<AchievementUnlockEvent> _pendingSync = new List<AchievementUnlockEvent>();
        private readonly HashSet<string> _queuedIds = new HashSet<string>(StringComparer.Ordinal);

        public IReadOnlyList<AchievementDefinition> Definitions => _definitions;
        public IReadOnlyCollection<string> UnlockedIds => _unlockedIds;
        public int PendingSyncCount => _pendingSync.Count;
        public int TotalPoints => _definitions.Where(d => _unlockedIds.Contains(d.Id)).Sum(d => d.Points);

        public AchievementEvaluator(IEnumerable<AchievementDefinition> definitions = null)
        {
            _definitions = (definitions ?? BallKickAchievementCatalog.CreateDefault()).ToList();
        }

        public int GetMetric(string metric) =>
            _cumulativeMetrics.TryGetValue(metric, out int val) ? val : 0;

        public bool IsUnlocked(string achievementId) => _unlockedIds.Contains(achievementId);

        public void HydrateUnlocked(IEnumerable<string> achievementIds)
        {
            if (achievementIds == null) return;
            foreach (string id in achievementIds)
            {
                if (!string.IsNullOrWhiteSpace(id))
                {
                    _unlockedIds.Add(id);
                }
            }
        }

        /// <summary>
        /// Evaluates a single integer metric observation (threshold or cumulative increment).
        /// Returns newly unlocked events in catalog order.
        /// </summary>
        public IReadOnlyList<AchievementUnlockEvent> RecordMetric(
            string metric,
            int value,
            bool isCumulativeDelta,
            bool isTuningDirty,
            long utcMs,
            string playerId = "local_player")
        {
            if (isTuningDirty || string.IsNullOrWhiteSpace(metric))
            {
                return Array.Empty<AchievementUnlockEvent>();
            }

            int observed = value;
            if (isCumulativeDelta)
            {
                if (value <= 0) return Array.Empty<AchievementUnlockEvent>();
                observed = GetMetric(metric) + value;
                _cumulativeMetrics[metric] = observed;
            }
            else
            {
                int prev = GetMetric(metric);
                if (value > prev) _cumulativeMetrics[metric] = value;
            }

            List<AchievementUnlockEvent> unlocked = null;
            for (int i = 0; i < _definitions.Count; i++)
            {
                var def = _definitions[i];
                if (_unlockedIds.Contains(def.Id)) continue;
                if (!string.Equals(def.Metric, metric, StringComparison.Ordinal)) continue;

                int checkVal = def.CriteriaType == AchievementCriteriaType.Cumulative
                    ? GetMetric(metric)
                    : observed;

                if (Matches(def.Operator, checkVal, def.TargetValue))
                {
                    _unlockedIds.Add(def.Id);
                    string idem = $"{playerId}:{def.Id}";
                    var ev = new AchievementUnlockEvent(
                        def.Id,
                        def.Name,
                        def.Rarity,
                        def.Points,
                        def.Metric,
                        checkVal,
                        idem,
                        utcMs);
                    if (_queuedIds.Add(def.Id))
                    {
                        _pendingSync.Add(ev);
                    }
                    if (unlocked == null) unlocked = new List<AchievementUnlockEvent>();
                    unlocked.Add(ev);
                }
            }

            return unlocked ?? (IReadOnlyList<AchievementUnlockEvent>)Array.Empty<AchievementUnlockEvent>();
        }

        public IReadOnlyList<AchievementUnlockEvent> PeekPendingSync() => _pendingSync.ToArray();

        public void AcknowledgeSynced(IEnumerable<string> syncedAchievementIds)
        {
            if (syncedAchievementIds == null) return;
            var acked = new HashSet<string>(syncedAchievementIds, StringComparer.Ordinal);
            _pendingSync.RemoveAll(e => acked.Contains(e.AchievementId));
            foreach (string id in acked) _queuedIds.Remove(id);
        }

        public AchievementDefinition FindNextMilestone(string trackId)
        {
            return _definitions
                .Where(d => string.Equals(d.TrackId, trackId, StringComparison.Ordinal) && !_unlockedIds.Contains(d.Id))
                .OrderBy(d => d.TargetValue)
                .FirstOrDefault();
        }

        private static bool Matches(AchievementComparison op, int observed, int target)
        {
            switch (op)
            {
                case AchievementComparison.Eq: return observed == target;
                case AchievementComparison.Lte: return observed <= target;
                default: return observed >= target;
            }
        }
    }
}
