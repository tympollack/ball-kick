using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Steps
{
    public readonly struct LevelStepBonusTier
    {
        public int MinLevelInt { get; }
        public int MaxLevelInt { get; }
        public int BonusStepsPerDayInt { get; }

        public LevelStepBonusTier(int minLevelInt, int maxLevelInt, int bonusStepsPerDayInt)
        {
            MinLevelInt = minLevelInt;
            MaxLevelInt = maxLevelInt;
            BonusStepsPerDayInt = bonusStepsPerDayInt < 0 ? 0 : bonusStepsPerDayInt;
        }
    }

    public readonly struct DailyStepAllowanceResult
    {
        public long RealStepsTodayInt { get; }
        public long ClampedBonusStepsInt { get; }
        public long ClampedRolloverBonusInt { get; }
        public long AllowedStepsTodayInt { get; }
        public long RemainingStepsInt { get; }
        public bool ZeroStepFreePlayActive => RemainingStepsInt == 0;

        public DailyStepAllowanceResult(
            long realStepsTodayInt,
            long clampedBonusStepsInt,
            long clampedRolloverBonusInt,
            long allowedStepsTodayInt,
            long remainingStepsInt)
        {
            RealStepsTodayInt = realStepsTodayInt;
            ClampedBonusStepsInt = clampedBonusStepsInt;
            ClampedRolloverBonusInt = clampedRolloverBonusInt;
            AllowedStepsTodayInt = allowedStepsTodayInt;
            RemainingStepsInt = remainingStepsInt;
        }
    }

    /// <summary>
    /// Whole-number daily step allowance calculator combining real steps with capped
    /// multi-avatar level bonuses and rollover balance. Never locks stationary kicking,
    /// Room Trials, Calm Backyard Mode, wheelie/mount transit, or Hub return at 0 steps.
    /// </summary>
    public sealed class DailyStepAllowanceCalculator
    {
        public bool Enabled { get; }
        public bool StackAcrossAvatars { get; }
        public long MaxBonusStepsFromLevelsPerDayInt { get; }
        public long MaxDailyRolloverBonusStepsInt { get; }
        public IReadOnlyList<LevelStepBonusTier> Tiers { get; }

        public DailyStepAllowanceCalculator(
            bool enabled,
            bool stackAcrossAvatars,
            long maxBonusStepsFromLevelsPerDayInt,
            long maxDailyRolloverBonusStepsInt,
            IReadOnlyList<LevelStepBonusTier> tiers)
        {
            Enabled = enabled;
            StackAcrossAvatars = stackAcrossAvatars;
            MaxBonusStepsFromLevelsPerDayInt = System.Math.Max(0L, maxBonusStepsFromLevelsPerDayInt);
            MaxDailyRolloverBonusStepsInt = System.Math.Max(0L, maxDailyRolloverBonusStepsInt);
            Tiers = tiers ?? throw new ArgumentNullException(nameof(tiers));
        }

        public long LookupBonusForLevel(int levelInt)
        {
            if (!Enabled || levelInt < 1) return 0L;
            for (int i = 0; i < Tiers.Count; i++)
            {
                LevelStepBonusTier t = Tiers[i];
                if (levelInt >= t.MinLevelInt && levelInt <= t.MaxLevelInt)
                {
                    return t.BonusStepsPerDayInt;
                }
            }
            return 0L;
        }

        public DailyStepAllowanceResult Compute(
            long realStepsTodayInt,
            long spentStepsTodayInt,
            long rolloverBonusInt,
            IReadOnlyList<int> avatarLevels)
        {
            long real = System.Math.Max(0L, realStepsTodayInt);
            long spent = System.Math.Max(0L, spentStepsTodayInt);
            long rawBonus = 0L;

            if (Enabled && avatarLevels != null && avatarLevels.Count > 0)
            {
                if (StackAcrossAvatars)
                {
                    for (int i = 0; i < avatarLevels.Count; i++)
                    {
                        rawBonus += LookupBonusForLevel(avatarLevels[i]);
                    }
                }
                else
                {
                    long best = 0L;
                    for (int i = 0; i < avatarLevels.Count; i++)
                    {
                        long b = LookupBonusForLevel(avatarLevels[i]);
                        if (b > best) best = b;
                    }
                    rawBonus = best;
                }
            }

            long clampedBonus = System.Math.Min(rawBonus, MaxBonusStepsFromLevelsPerDayInt);
            long clampedRollover = System.Math.Min(System.Math.Max(0L, rolloverBonusInt), MaxDailyRolloverBonusStepsInt);
            long allowed = real + clampedBonus + clampedRollover;
            long remaining = System.Math.Max(0L, allowed - spent);

            return new DailyStepAllowanceResult(real, clampedBonus, clampedRollover, allowed, remaining);
        }
    }
}
