using System;
using System.Globalization;

namespace BallKick.SimCore.Scoring
{
    /// <summary>
    /// Pure whole-number display formatters for HUD multipliers, scores, currency,
    /// timers, and ranked eligibility badges (never computes scoring math).
    /// </summary>
    public static class HudFormatter
    {
        public static string FormatMultiplier(float multiplier)
        {
            int whole = (int)System.Math.Max(1, System.Math.Round(multiplier, MidpointRounding.AwayFromZero));
            return $"{whole}x";
        }

        public static string FormatMultiplier(int multiplier)
        {
            int whole = multiplier < 1 ? 1 : multiplier;
            return $"{whole}x";
        }

        public static string FormatCurrencyUsd(int wholeDollars)
        {
            int clamped = wholeDollars < 0 ? 0 : wholeDollars;
            return "$" + clamped.ToString("N0", CultureInfo.InvariantCulture);
        }

        public static string FormatCurrencyUsd(float dollars)
        {
            int whole = (int)System.Math.Max(0, System.Math.Round(dollars, MidpointRounding.AwayFromZero));
            return "$" + whole.ToString("N0", CultureInfo.InvariantCulture);
        }

        public static string FormatScore(int score)
        {
            int clamped = score < 0 ? 0 : score;
            return clamped.ToString("N0", CultureInfo.InvariantCulture);
        }

        public static string FormatSeconds(float seconds)
        {
            int whole = (int)System.Math.Max(0, System.Math.Ceiling(seconds));
            return $"{whole}s";
        }

        public static string FormatSignedDeltaSeconds(float deltaSeconds)
        {
            int whole = (int)System.Math.Round(deltaSeconds, MidpointRounding.AwayFromZero);
            string sign = whole > 0 ? "+" : string.Empty;
            return $"{sign}{whole}s";
        }

        public static string FormatEligibilityBadge(bool isTuningDirty) =>
            isTuningDirty ? "Practice / Tuned (Not Ranked)" : "Ranked Eligible";
    }
}
