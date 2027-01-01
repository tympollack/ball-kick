using System;
using BallKick.SimCore.Trials;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class GameSessionModeTests
{
    [Fact]
    public void ComputeBucketKeyRollsOverAtResetUtcHour()
    {
        var beforeRollover = new DateTime(2026, 12, 31, 4, 59, 0, DateTimeKind.Utc);
        var atRollover = new DateTime(2026, 12, 31, 5, 0, 0, DateTimeKind.Utc);

        Assert.Equal(20261230, DailyEventSelector.ComputeBucketKey(beforeRollover, resetUtcHour: 5));
        Assert.Equal(20261231, DailyEventSelector.ComputeBucketKey(atRollover, resetUtcHour: 5));
        Assert.Equal("2026-12-31", DailyEventSelector.FormatBucketDate(20261231));
    }

    [Fact]
    public void StageSelectionAndSeedAreDeterministicPerBucket()
    {
        int s1 = DailyEventSelector.SelectStageIndex(20261230, 3);
        int s2 = DailyEventSelector.SelectStageIndex(20261230, 3);
        Assert.Equal(s1, s2);
        Assert.InRange(s1, 0, 2);

        int seedA = DailyEventSelector.DeriveEventSeed(20261230, 104729);
        int seedB = DailyEventSelector.DeriveEventSeed(20261230, 104729);
        int seedNextDay = DailyEventSelector.DeriveEventSeed(20261231, 104729);
        Assert.Equal(seedA, seedB);
        Assert.NotEqual(seedA, seedNextDay);
        Assert.True(seedA >= 0);
    }

    [Fact]
    public void ModeTitlesMatchUserFacingNames()
    {
        Assert.Equal("Time Trial", DailyEventSelector.FormatModeTitle(GamePlayMode.TimeTrial));
        Assert.Equal("Daily Event", DailyEventSelector.FormatModeTitle(GamePlayMode.DailyEvent));
        Assert.Equal("Open Play", DailyEventSelector.FormatModeTitle(GamePlayMode.OpenPlay));
    }
}
