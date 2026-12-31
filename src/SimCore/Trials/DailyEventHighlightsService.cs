using System;
using System.Collections.Generic;
using System.Linq;

namespace BallKick.SimCore.Trials
{
    public sealed class DailyHighlightEntry
    {
        public string PlayerId { get; }
        public string DisplayName { get; }
        public string StageId { get; }
        public int DamageUsd { get; }
        public int PropsBroken { get; }
        public int BestComboMultiplier { get; }
        public bool IsFinalStraw { get; }
        public int DailyBucketKey { get; }

        public DailyHighlightEntry(
            string playerId,
            string displayName,
            string stageId,
            int damageUsd,
            int propsBroken,
            int bestComboMultiplier,
            bool isFinalStraw,
            int dailyBucketKey)
        {
            PlayerId = playerId ?? "local_player";
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Kicker" : displayName;
            StageId = stageId ?? "den";
            DamageUsd = damageUsd < 0 ? 0 : damageUsd;
            PropsBroken = propsBroken < 0 ? 0 : propsBroken;
            BestComboMultiplier = bestComboMultiplier < 1 ? 1 : bestComboMultiplier;
            IsFinalStraw = isFinalStraw;
            DailyBucketKey = dailyBucketKey;
        }
    }

    /// <summary>
    /// Tracks UTC Daily Event bucket rollover, records clean (non-dirty) shared
    /// highlight receipts, and exposes clean empty-board par fallback with zero
    /// fake/mock rows. Zero UnityEngine dependencies.
    /// </summary>
    public sealed class DailyEventHighlightsService
    {
        public int ActiveBucketKey { get; private set; }
        public int ResetUtcHour { get; }
        public int EmptyBoardParScoreInt { get; }
        public int MaxEntries { get; }
        public bool HasEntries => _entries.Count > 0;
        public bool BeatEmptyBoardPar => _entries.Count > 0 && _entries[0].DamageUsd >= EmptyBoardParScoreInt;

        private readonly List<DailyHighlightEntry> _entries = new List<DailyHighlightEntry>();

        public DailyEventHighlightsService(int initialBucketKey, int resetUtcHour = 0, int emptyBoardParScoreInt = 1200, int maxEntries = 25)
        {
            ActiveBucketKey = initialBucketKey;
            ResetUtcHour = resetUtcHour < 0 ? 0 : (resetUtcHour > 23 ? 23 : resetUtcHour);
            EmptyBoardParScoreInt = emptyBoardParScoreInt < 1 ? 1 : emptyBoardParScoreInt;
            MaxEntries = maxEntries < 1 ? 1 : maxEntries;
        }

        /// <summary>
        /// Checks whether UTC clock crossed into a new daily event bucket.
        /// Clears the previous bucket's highlights automatically on rollover.
        /// </summary>
        public bool CheckRollover(DateTime utcNow)
        {
            int nextBucket = DailyEventSelector.ComputeBucketKey(utcNow, ResetUtcHour);
            if (nextBucket == ActiveBucketKey) return false;
            ActiveBucketKey = nextBucket;
            _entries.Clear();
            return true;
        }

        /// <summary>
        /// Records a run into today's highlights ONLY if it is clean (!isTuningDirty)
        /// and belongs to the active bucket. Returns true if accepted.
        /// </summary>
        public bool RecordRun(DailyHighlightEntry entry, bool isTuningDirty)
        {
            if (entry == null || isTuningDirty || entry.DailyBucketKey != ActiveBucketKey)
            {
                return false;
            }

            _entries.Add(entry);
            SortAndTrim();
            return true;
        }

        /// <summary>
        /// Upserts a live remote peer's best clean Daily Event score for the
        /// current bucket so shared room highlights include other active players.
        /// </summary>
        public bool UpsertPeerBest(DailyHighlightEntry entry, bool isTuningDirty)
        {
            if (entry == null || isTuningDirty || entry.DailyBucketKey != ActiveBucketKey || entry.DamageUsd <= 0)
            {
                return false;
            }

            int idx = _entries.FindIndex(e => string.Equals(e.PlayerId, entry.PlayerId, StringComparison.Ordinal));
            if (idx >= 0)
            {
                if (entry.DamageUsd <= _entries[idx].DamageUsd) return false;
                _entries[idx] = entry;
            }
            else
            {
                _entries.Add(entry);
            }
            SortAndTrim();
            return true;
        }

        private void SortAndTrim()
        {
            _entries.Sort((a, b) =>
            {
                int cmp = b.DamageUsd.CompareTo(a.DamageUsd);
                if (cmp != 0) return cmp;
                return b.PropsBroken.CompareTo(a.PropsBroken);
            });
            if (_entries.Count > MaxEntries)
            {
                _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
            }
        }

        public IReadOnlyList<DailyHighlightEntry> GetHighlights() => _entries.ToArray();

        public string BuildEmptyStateMessage() =>
            $"No clean Daily Event runs yet today ({DailyEventSelector.FormatBucketDate(ActiveBucketKey)}) — Par: ${EmptyBoardParScoreInt:N0}";

        public void Clear() => _entries.Clear();
    }
}
