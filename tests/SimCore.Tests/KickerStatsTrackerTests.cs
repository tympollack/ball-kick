using BallKick.SimCore.Math;
using BallKick.SimCore.Progression;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public sealed class KickerStatsTrackerTests
    {
        [Fact]
        public void KickerStatsTracker_AccumulatesRealMetricsAndResetsCleanly()
        {
            var stats = new KickerStatsTracker();
            stats.RecordKick();
            stats.RecordKick(isShank: true);
            stats.RecordAerialCombo();
            stats.RecordPropBroken(damageUsd: 240, combo: 3);
            stats.RecordWindowShattered(damageUsd: 450);
            stats.RecordOutOfBounds();
            stats.RecordAuthoritySubverted();
            stats.RecordAuthorityEscaped();
            stats.RecordTargetHit(isBullseye: true);
            stats.RecordTargetHit(isBullseye: false);
            stats.AddPlayerStep(new SimVec3(0f, 0f, 0f), new SimVec3(0.3f, 0f, 0.4f)); // 0.5m
            stats.AddBallStep(new SimVec3(0f, 1f, 0f), new SimVec3(0f, 1f, 8f)); // 8m
            // Ignore teleport/reset jumps.
            stats.AddPlayerStep(new SimVec3(0f, 0f, 0f), new SimVec3(20f, 0f, 0f));
            stats.AddBallStep(new SimVec3(0f, 0f, 0f), new SimVec3(0f, 0f, 30f));

            Assert.Equal(2, stats.TotalKicks);
            Assert.Equal(1, stats.ShanksCount);
            Assert.Equal(1, stats.AerialCombos);
            Assert.Equal(1, stats.PropsBroken);
            Assert.Equal(1, stats.WindowsShattered);
            Assert.Equal(1, stats.OutOfBoundsCount);
            Assert.Equal(1, stats.AuthoritySubverted);
            Assert.Equal(1, stats.AuthorityEscaped);
            Assert.Equal(2, stats.TargetHits);
            Assert.Equal(1, stats.TargetBullseyes);
            Assert.Equal(3, stats.PeakCombo);
            Assert.Equal(690, stats.TotalDamageUsd);
            Assert.Equal(0.5f, stats.PlayerDistanceMeters, 3);
            Assert.Equal(8f, stats.BallDistanceMeters, 3);
            Assert.Equal(8.5f, stats.TotalDistanceMeters, 3);

            stats.Reset();
            Assert.Equal(0, stats.TotalKicks);
            Assert.Equal(0, stats.AuthoritySubverted);
            Assert.Equal(0f, stats.TotalDistanceMeters, 3);
        }
    }
}
