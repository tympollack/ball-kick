using System;

namespace BallKick.SimCore.Trials
{
    public enum AppScreen
    {
        MainMenu = 0,
        Settings = 1,
        Playing = 2,
        Paused = 3,
    }

    public enum GamePlayMode
    {
        TimeTrial = 0,
        DailyEvent = 1,
        OpenPlay = 2,
        TargetPractice = 3,
    }

    /// <summary>
    /// Pure-C# session mode and deterministic UTC daily event window selector.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public static class DailyEventSelector
    {
        /// <summary>
        /// Computes integer YYYYMMDD bucket key respecting resetUtcHour.
        /// </summary>
        public static int ComputeBucketKey(DateTime utcNow, int resetUtcHour)
        {
            int safeHour = resetUtcHour < 0 ? 0 : (resetUtcHour > 23 ? 23 : resetUtcHour);
            DateTime utc = utcNow.Kind == DateTimeKind.Utc ? utcNow : utcNow.ToUniversalTime();
            DateTime shifted = utc.AddHours(-safeHour);
            return (shifted.Year * 10000) + (shifted.Month * 100) + shifted.Day;
        }

        public static string FormatBucketDate(int bucketKey)
        {
            int year = bucketKey / 10000;
            int month = (bucketKey / 100) % 100;
            int day = bucketKey % 100;
            return $"{year:D4}-{month:D2}-{day:D2}";
        }

        public static int SelectStageIndex(int bucketKey, int stageCount)
        {
            if (stageCount <= 0) return 0;
            int hash = (bucketKey * 2654435761L > 0 ? bucketKey : -bucketKey) % stageCount;
            if (hash < 0) hash += stageCount;
            return hash;
        }

        public static int DeriveEventSeed(int bucketKey, int baseRoomSeed)
        {
            unchecked
            {
                int mixed = baseRoomSeed ^ (bucketKey * 486187739);
                return mixed & 0x7FFFFFFF;
            }
        }

        public static string FormatModeTitle(GamePlayMode mode)
        {
            switch (mode)
            {
                case GamePlayMode.DailyEvent: return "Daily Event";
                case GamePlayMode.OpenPlay: return "Open Play";
                case GamePlayMode.TargetPractice: return "Target Practice";
                default: return "Time Trial";
            }
        }
    }
}
