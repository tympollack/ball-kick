using System;
using BallKick.SimCore.AI;
using BallKick.SimCore.Math;
using BallKick.SimCore.Simulation;
using BallKick.SimCore.Trials;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public sealed class RemainingStoryTasksTests
    {
        [Fact]
        public void DailyHighlights_RollsOverCleanlyAndSuppressesDirtyRuns()
        {
            var svc = new DailyEventHighlightsService(20261231, resetUtcHour: 0, emptyBoardParScoreInt: 1200);
            Assert.False(svc.HasEntries);
            Assert.Contains("$1,200", svc.BuildEmptyStateMessage());

            // Dirty tuning runs are rejected.
            Assert.False(svc.RecordRun(new DailyHighlightEntry("p1", "Alice", "den", 5000, 10, 4, true, 20261231), isTuningDirty: true));
            Assert.False(svc.HasEntries);

            // Clean runs sort descending by damage USD and detect beating par.
            Assert.True(svc.RecordRun(new DailyHighlightEntry("p1", "Alice", "den", 900, 3, 2, false, 20261231), isTuningDirty: false));
            Assert.False(svc.BeatEmptyBoardPar);
            Assert.True(svc.RecordRun(new DailyHighlightEntry("p2", "Bob", "den", 1800, 6, 3, true, 20261231), isTuningDirty: false));
            Assert.True(svc.BeatEmptyBoardPar);
            Assert.Equal("Bob", svc.GetHighlights()[0].DisplayName);

            // Wrong bucket rejected; UTC rollover clears board.
            Assert.False(svc.RecordRun(new DailyHighlightEntry("p3", "Cal", "yard", 3000, 8, 2, false, 20270101), isTuningDirty: false));
            Assert.True(svc.CheckRollover(new DateTime(2027, 1, 1, 0, 5, 0, DateTimeKind.Utc)));
            Assert.Equal(20270101, svc.ActiveBucketKey);
            Assert.False(svc.HasEntries);
        }

        [Fact]
        public void CoverVolumeResolver_BlocksLosBehindIntactOpaquePropOnly()
        {
            var sofa = new PropDefinition("sofa", "Sofa", "fabric", new SimVec3(0f, 0.5f, 0f), new SimVec3(1.2f, 0.55f, 0.5f), 50000, true);
            var glass = new PropDefinition("pane", "Glass", "glass", new SimVec3(0f, 0.8f, 0f), new SimVec3(1.2f, 0.8f, 0.1f), 20000, true);

            var observer = new SimVec3(0f, 0f, -3f);
            var behind = new SimVec3(0f, 0f, 3f);
            var side = new SimVec3(4f, 0f, 3f);

            Assert.True(CoverVolumeResolver.IsLineOfSightBlocked(observer, behind, new[] { sofa }));
            Assert.False(CoverVolumeResolver.IsLineOfSightBlocked(observer, side, new[] { sofa }));
            // Shattered sofa no longer provides cover.
            Assert.False(CoverVolumeResolver.IsLineOfSightBlocked(observer, behind, new[] { sofa }, idx => idx == 0));
            // Glass pane never provides cover.
            Assert.False(CoverVolumeResolver.IsLineOfSightBlocked(observer, behind, new[] { glass }));
        }

        [Fact]
        public void TierGags_TriggerPerRoomAndRespectCalmModeAndTimers()
        {
            var gags = new AuthorityTierGagSystem();
            // Calm mode suppresses gags.
            Assert.False(gags.TryTriggerCatchGag("mom_den", chaosEnabled: false, out _));
            Assert.Equal(AuthorityTierGagKind.None, gags.ActiveGag);

            // Den -> FoamSwap (20% damage)
            Assert.True(gags.TryTriggerCatchGag("mom_den", chaosEnabled: true, out var foam));
            Assert.Equal(AuthorityTierGagKind.FoamSwap, foam.Kind);
            Assert.Equal(20, gags.DamageScalePct);

            // Cooldown prevents instant re-trigger.
            Assert.False(gags.TryTriggerCatchGag("bikecop_plaza", chaosEnabled: true, out _));

            // Advance past duration + cooldown -> clears cleanly.
            gags.Step(12000);
            Assert.Equal(AuthorityTierGagKind.None, gags.ActiveGag);
            Assert.Equal(100, gags.DamageScalePct);

            // Park -> Impound (blocks kicking + recalls ball)
            Assert.True(gags.TryTriggerCatchGag("ranger_park", chaosEnabled: true, out var impound));
            Assert.Equal(AuthorityTierGagKind.Impound, impound.Kind);
            Assert.True(impound.ShouldRecallBall);
            Assert.True(gags.BlocksKicking);
        }

        [Fact]
        public void CoverCoolOff_DecaysEquallyAt60And120Fps()
        {
            var profile = AuthorityProfile.ForRoomTheme("living_room");
            var fsm60 = new AuthorityChaseFSM(profile, SimVec3.Zero);
            var fsm120 = new AuthorityChaseFSM(profile, SimVec3.Zero);
            fsm60.AddHeat(80, chaosEnabled: true);
            fsm120.AddHeat(80, chaosEnabled: true);
            fsm60.IsHiddenBehindCover = true;
            fsm120.IsHiddenBehindCover = true;

            for (int i = 0; i < 120; i++) fsm60.Step(1f / 60f, new SimVec3(2f, 0f, 0f), chaosEnabled: true);
            for (int i = 0; i < 240; i++) fsm120.Step(1f / 120f, new SimVec3(2f, 0f, 0f), chaosEnabled: true);

            // Both decayed for 2 full seconds (~64 heat drained from 80 -> ~16).
            Assert.InRange(fsm60.HeatPct, 14, 18);
            Assert.InRange(fsm120.HeatPct, 14, 18);
        }

        [Fact]
        public void DailyHighlights_UpsertsSharedPeerScoresWithoutDuplicates()
        {
            var svc = new DailyEventHighlightsService(20261231, 0, 1200);
            Assert.True(svc.UpsertPeerBest(new DailyHighlightEntry("peer_1", "Bot #1", "den", 400, 1, 1, false, 20261231), isTuningDirty: false));
            Assert.False(svc.UpsertPeerBest(new DailyHighlightEntry("peer_1", "Bot #1", "den", 250, 1, 1, false, 20261231), isTuningDirty: false));
            Assert.True(svc.UpsertPeerBest(new DailyHighlightEntry("peer_1", "Bot #1", "den", 950, 3, 2, false, 20261231), isTuningDirty: false));
            Assert.False(svc.UpsertPeerBest(new DailyHighlightEntry("peer_2", "DirtyBot", "den", 5000, 9, 5, false, 20261231), isTuningDirty: true));
            Assert.Single(svc.GetHighlights());
            Assert.Equal(950, svc.GetHighlights()[0].DamageUsd);
        }
    }
}
