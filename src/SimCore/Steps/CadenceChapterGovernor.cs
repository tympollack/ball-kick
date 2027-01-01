namespace BallKick.SimCore.Steps
{
    public enum CadenceChapterEventKind
    {
        None = 0,
        WarningLowBudget = 1,
        ChapterBoundaryReached = 2,
    }

    public readonly struct CadenceChapterSummary
    {
        public int DailyBucketKey { get; }
        public int StepsSpent { get; }
        public int StepsRemaining { get; }
        public int TotalDamageUsd { get; }
        public int PropsBroken { get; }
        public int UnlockedReceiptsCount { get; }
        public bool OfferFreeReturnToTrials { get; }
        public string Headline { get; }

        public CadenceChapterSummary(
            int dailyBucketKey,
            int stepsSpent,
            int stepsRemaining,
            int totalDamageUsd,
            int propsBroken,
            int unlockedReceiptsCount)
        {
            DailyBucketKey = dailyBucketKey;
            StepsSpent = stepsSpent < 0 ? 0 : stepsSpent;
            StepsRemaining = stepsRemaining < 0 ? 0 : stepsRemaining;
            TotalDamageUsd = totalDamageUsd < 0 ? 0 : totalDamageUsd;
            PropsBroken = propsBroken < 0 ? 0 : propsBroken;
            UnlockedReceiptsCount = unlockedReceiptsCount < 0 ? 0 : unlockedReceiptsCount;
            OfferFreeReturnToTrials = true;
            Headline = "CHAPTER_BOUNDARY_REACHED";
        }
    }

    /// <summary>
    /// Calm-tech @digitalcanopy/cadence chapter governor.
    /// Emits CHAPTER_BOUNDARY_REACHED once per daily bucket when the step budget hits 0,
    /// preserving unlocked receipts and offering a free return to Room/Time Trials with
    /// zero dark-pattern upsells or error banners. Zero UnityEngine dependencies.
    /// </summary>
    public sealed class CadenceChapterGovernor
    {
        public const int DefaultLowBudgetWarningSteps = 250;

        private int _lastWarnedBucketKey = -1;
        private int _lastBoundaryBucketKey = -1;

        public int LowBudgetWarningSteps { get; }
        public bool IsChapterBoundaryReached { get; private set; }
        public CadenceChapterSummary LastSummary { get; private set; }

        public CadenceChapterGovernor(int lowBudgetWarningSteps = DefaultLowBudgetWarningSteps)
        {
            LowBudgetWarningSteps = lowBudgetWarningSteps < 0 ? 0 : lowBudgetWarningSteps;
        }

        public CadenceChapterEventKind Evaluate(
            StepBudgetLedger ledger,
            int totalDamageUsd,
            int propsBroken,
            int unlockedReceiptsCount,
            out CadenceChapterSummary summary)
        {
            summary = default;
            if (ledger == null)
            {
                return CadenceChapterEventKind.None;
            }

            int avail = ledger.AvailableSteps;
            int bucket = ledger.DailyBucketKey;

            if (avail > 0)
            {
                IsChapterBoundaryReached = false;
                if (avail <= LowBudgetWarningSteps && _lastWarnedBucketKey != bucket)
                {
                    _lastWarnedBucketKey = bucket;
                    summary = new CadenceChapterSummary(bucket, ledger.SpentSteps, avail, totalDamageUsd, propsBroken, unlockedReceiptsCount);
                    LastSummary = summary;
                    return CadenceChapterEventKind.WarningLowBudget;
                }
                return CadenceChapterEventKind.None;
            }

            IsChapterBoundaryReached = true;
            summary = new CadenceChapterSummary(bucket, ledger.SpentSteps, 0, totalDamageUsd, propsBroken, unlockedReceiptsCount);
            LastSummary = summary;

            if (_lastBoundaryBucketKey == bucket)
            {
                return CadenceChapterEventKind.None;
            }

            _lastBoundaryBucketKey = bucket;
            return CadenceChapterEventKind.ChapterBoundaryReached;
        }

        public void Reset()
        {
            _lastWarnedBucketKey = -1;
            _lastBoundaryBucketKey = -1;
            IsChapterBoundaryReached = false;
            LastSummary = default;
        }
    }
}
