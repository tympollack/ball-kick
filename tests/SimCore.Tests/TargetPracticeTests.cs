using BallKick.SimCore.Math;
using BallKick.SimCore.Progression;
using BallKick.SimCore.Random;
using BallKick.SimCore.Simulation;
using BallKick.SimCore.Trials;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public sealed class TargetPracticeTests
    {
        [Fact]
        public void TargetPractice_SpawnsTargetsAwardsBullseyeXpAndTracksAccuracy()
        {
            var bounds = new RoomBounds(new SimVec3(-3.8f, 0f, -1.2f), new SimVec3(3.8f, 3.6f, 7.2f));
            var rng = new DeterministicRng(42);
            var tp = new TargetPracticeController();
            tp.Reset(bounds, rng);

            Assert.Equal(TargetPracticeController.TargetCount, tp.Targets.Count);
            Assert.Equal("Target Practice", DailyEventSelector.FormatModeTitle(GamePlayMode.TargetPractice));

            // Shot 1: direct bullseye on target 0.
            tp.RecordShotLaunched(1);
            var t0 = tp.Targets[0];
            Assert.True(tp.TryCheckBallHit(t0.Center, 0.18f, bounds, rng, out var hit1));
            Assert.True(hit1.IsBullseye);
            Assert.Equal(TargetPracticeController.BaseHitXp + TargetPracticeController.BullseyeBonusXp, hit1.XpAwarded);
            Assert.Equal(1, tp.Hits);
            Assert.Equal(1, tp.Bullseyes);
            Assert.Equal(1, tp.CurrentStreak);
            Assert.Equal(100, tp.HitAccuracyPct);
            Assert.NotEqual(t0.Id, tp.Targets[0].Id); // respawned cleanly

            // Shot 2: outer-ring hit on target 1 builds streak bonus.
            tp.RecordShotLaunched(2);
            var t1 = tp.Targets[1];
            var edgePos = new SimVec3(t1.Center.X + t1.RadiusMeters * 0.9f, t1.Center.Y, t1.Center.Z);
            Assert.True(tp.TryCheckBallHit(edgePos, 0.18f, bounds, rng, out var hit2));
            Assert.False(hit2.IsBullseye);
            Assert.Equal(TargetPracticeController.BaseHitXp + TargetPracticeController.StreakStepXp, hit2.XpAwarded);
            Assert.Equal(2, tp.CurrentStreak);
            Assert.Equal(2, tp.BestStreak);

            // Shot 3: miss breaks streak and lowers accuracy pct.
            tp.RecordShotLaunched(3);
            Assert.False(tp.TryCheckBallHit(new SimVec3(0f, 0.18f, -1.0f), 0.18f, bounds, rng, 3, out _));
            tp.RecordShotLaunched(4);
            Assert.Equal(0, tp.CurrentStreak);
            Assert.Equal(2, tp.BestStreak);
            Assert.Equal(50, tp.HitAccuracyPct);

            // Shot 4: first hit counts normally; second bank-shot hit on same kickId awards bonus XP
            // without extending streak or exceeding 100% accuracy.
            var t4a = tp.Targets[0];
            Assert.True(tp.TryCheckBallHit(t4a.Center, 0.18f, bounds, rng, 4, out var hit4a));
            Assert.True(hit4a.IsBullseye);
            Assert.Equal(3, tp.Hits);
            Assert.Equal(1, tp.CurrentStreak);

            var t4b = tp.Targets[1];
            Assert.True(tp.TryCheckBallHit(t4b.Center, 0.18f, bounds, rng, 4, out var hit4b));
            Assert.Equal(TargetPracticeController.BaseHitXp / 2, hit4b.XpAwarded);
            Assert.Equal(3, tp.Hits); // unchanged!
            Assert.Equal(1, tp.ExtraBounceHits);
            Assert.Equal(1, tp.CurrentStreak); // unchanged!
            Assert.InRange(tp.HitAccuracyPct, 0, 100);
        }
    }
}
