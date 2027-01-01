using BallKick.SimCore.KickCharge;
using BallKick.SimCore.Math;
using BallKick.SimCore.Simulation;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class KickChargeSkillCheckTests
{
    private static LiveBallGateConfig AlienGate() => new LiveBallGateConfig(
        enabled: true,
        triggerOnAirborne: true,
        minAirHeightCm: 40,
        triggerOnGroundSpeed: true,
        minGroundSpeedCmPerSec: 250,
        triggerOnRecentBounce: true,
        recentBounceWindowMs: 500,
        requirePriorSetupKick: true);

    [Theory]
    [InlineData(39, 0, -1, true, KickContext.StationaryRegular, LiveBallTriggerReason.None)]
    [InlineData(40, 0, -1, true, KickContext.LiveBallSkillCheck, LiveBallTriggerReason.Airborne)]
    [InlineData(0, 249, -1, true, KickContext.StationaryRegular, LiveBallTriggerReason.None)]
    [InlineData(0, 250, -1, true, KickContext.LiveBallSkillCheck, LiveBallTriggerReason.GroundSpeed)]
    [InlineData(0, 0, 500, true, KickContext.LiveBallSkillCheck, LiveBallTriggerReason.RecentBounce)]
    [InlineData(0, 0, 501, true, KickContext.StationaryRegular, LiveBallTriggerReason.None)]
    [InlineData(80, 400, 100, false, KickContext.StationaryRegular, LiveBallTriggerReason.None)]
    public void LiveBallGateEnforcesExactIntegerBoundaries(
        int heightCm, int speedCm, int bounceMs, bool priorKick,
        KickContext expectedCtx, LiveBallTriggerReason expectedReason)
    {
        var snap = new BallEligibilitySnapshot(heightCm, speedCm, bounceMs, priorKick);
        var actual = LiveBallEligibilityGate.Evaluate(snap, AlienGate(), out var reason);
        Assert.Equal(expectedCtx, actual);
        Assert.Equal(expectedReason, reason);
    }

    [Fact]
    public void StationaryChargeHandlesQuickTapClampWobbleAndDryOutput()
    {
        var cfg = new StationaryChargeConfig(120, 30, 95, 800, "linear_then_firm", "clamp_peak_wobble", 9);
        var sc = new StationaryChargeController(cfg);

        sc.Begin();
        sc.AdvanceMs(90);
        var tap = sc.Release();
        Assert.Equal(30, tap.PowerPct);
        Assert.Equal(0, tap.TierId);
        Assert.Equal(string.Empty, tap.SmackWord);
        Assert.Equal(0, tap.HeatSpikeInt);
        Assert.Equal(ReleasePayloadKind.None, tap.ReleasePayload);

        // Over-hold clamps at maxPowerPct with alternating wobble, never cancelling kick.
        sc.Begin();
        sc.AdvanceMs(1200);
        Assert.Equal(95, sc.PowerPct);
        Assert.NotEqual(0, sc.WobbleOffsetPct);
        var full = sc.Release();
        Assert.False(full.WasCancelled);
        Assert.Equal(95, full.PowerPct);

        // Cancel clears cleanly.
        sc.Begin();
        sc.AdvanceMs(400);
        var cancelled = sc.Cancel();
        Assert.True(cancelled.WasCancelled);
        Assert.False(sc.IsCharging);
    }

    [Fact]
    public void SkillCheckEscalatesHitsSweetSpotStepsDownOnMissAndRespectsCalmModeAndQuirk()
    {
        var cfg = SkillCheckConfig.Default;
        var sm = new LiveBallSkillCheckStateMachine(cfg);

        // Hit tier 2 sweet spot.
        Assert.True(sm.Begin(LiveBallTriggerReason.Airborne, chaosEnabled: true, startTierIndex: 1));
        sm.ForceTier(2);
        var hit = sm.Release(chaosEnabled: true);
        Assert.True(hit.WasSweetSpotHit);
        Assert.Equal(2, hit.TierId);
        Assert.Equal("SMACK!", hit.SmackWord);
        Assert.Equal(ReleasePayloadKind.BallisticDrive, hit.ReleasePayload);
        Assert.True(hit.HeatSpikeInt > 0);

        // Miss at tier 1 steps down to tier 0 plain kick (never eats the kick).
        sm.Begin(LiveBallTriggerReason.GroundSpeed, chaosEnabled: true, startTierIndex: 0);
        sm.AdvanceMs(100); // ~16% on 620ms ring, outside 35..78% sweet spot
        var miss = sm.Release(chaosEnabled: true);
        Assert.True(miss.WasSteppedDown);
        Assert.Equal(0, miss.TierId);
        Assert.Equal(ReleasePayloadKind.None, miss.ReleasePayload);

        // Calm mode suppresses heat & chaos payload cleanly.
        sm.ForceTier(4);
        var calm = sm.Release(chaosEnabled: false);
        Assert.Equal(0, calm.HeatSpikeInt);
        Assert.Equal(ReleasePayloadKind.None, calm.ReleasePayload);

        // Critical-fail quirk strips multiplier and chaos payload.
        sm.ForceTier(4);
        var quirk = sm.Release(chaosEnabled: true, criticalFailQuirk: true);
        Assert.Equal(1, quirk.DamageMultiplierInt);
        Assert.Equal(ReleasePayloadKind.None, quirk.ReleasePayload);

        // Hold interrupt in Chaos Mode resets cleanly to plain kick.
        sm.ForceTier(3);
        var interrupted = sm.InterruptByHold(chaosEnabled: true);
        Assert.True(interrupted.WasInterrupted);
        Assert.Equal(0, interrupted.TierId);
    }

    [Fact]
    public void PerBallHitstopIsolatesFreezeTicksToTargetBallOnly()
    {
        var hs = new BallHitstopCoordinator(maxPauseTicks: 10);
        hs.Trigger(ballInstanceId: 1, ticks: 4);
        // Stacking takes max rather than summing indefinitely.
        hs.Trigger(ballInstanceId: 1, ticks: 2);
        Assert.Equal(4, hs.GetRemainingTicks(1));

        for (int t = 0; t < 4; t++)
        {
            Assert.True(hs.ConsumeFrozenTick(1));
            Assert.False(hs.ConsumeFrozenTick(2)); // Ball 2 advances normally
        }
        Assert.False(hs.ConsumeFrozenTick(1));
    }

    [Fact]
    public void TelemetryRingBufferRecordsStationaryThenTier3WhamWithDramaScore()
    {
        var ring = new KickTelemetryRingBuffer(capacity: 8, DramaWeightsConfig.Default);
        ring.Record(KickTelemetryEventKind.KickStationaryCharged, 10, 0, 65, 0, ReleasePayloadKind.None, LiveBallTriggerReason.None);
        ring.Record(KickTelemetryEventKind.SkillCheckOpened, 25, 1, 0, 0, ReleasePayloadKind.None, LiveBallTriggerReason.Airborne);
        ring.Record(KickTelemetryEventKind.SkillCheckSweetSpot, 60, 3, 94, 7, ReleasePayloadKind.ArmoredHeavy, LiveBallTriggerReason.Airborne);

        Assert.Equal(3, ring.Count);
        var first = ring.GetAt(0);
        var last = ring.GetAt(2);
        Assert.Equal(KickTelemetryEventKind.KickStationaryCharged, first.Kind);
        Assert.Equal(KickTelemetryEventKind.SkillCheckSweetSpot, last.Kind);
        Assert.Equal(3, last.TierId);
        Assert.True(last.DramaScore > first.DramaScore);
    }

    [Fact]
    public void LiveBouncingBallEnablesSkillCheckAndAppliesHitstopInWorld()
    {
        var w = SimulationWorld.CreateLivingRoomDemo();
        Assert.Equal(KickContext.StationaryRegular, LiveBallEligibilityGate.Evaluate(w.GetEligibilitySnapshot(), LiveBallGateConfig.Default, out _));

        w.SpawnLiveBouncingBall(new SimVec3(2f, 2f, 5f));
        var ctx = LiveBallEligibilityGate.Evaluate(w.GetEligibilitySnapshot(), LiveBallGateConfig.Default, out _);
        Assert.Equal(KickContext.LiveBallSkillCheck, ctx);

        w.Hitstop.Trigger(0, 3);
        var frozenPos = w.Ball.Position;
        w.StepTicks(3);
        Assert.Equal(frozenPos.Z, w.Ball.Position.Z, 4);

        w.StepTicks(2);
        Assert.True(w.Ball.Position.Z > frozenPos.Z);
    }

    [Fact]
    public void ActionComboChainAdvancesOnSweetSpotsAndEndsOnCompleteOrMiss()
    {
        var sm = new LiveBallSkillCheckStateMachine(SkillCheckConfig.Default);
        Assert.True(sm.Begin(LiveBallTriggerReason.Airborne, chaosEnabled: true));

        for (int expectedTier = 1; expectedTier <= 4; expectedTier++)
        {
            var tier = sm.CurrentTier;
            Assert.Equal(expectedTier, tier.TierId);
            int targetMs = (tier.RingCycleMs * (tier.SweetSpotStartPct + tier.SweetSpotEndPct)) / 200;
            sm.AdvanceChainMs(targetMs, out bool missedCycle);
            Assert.False(missedCycle);
            bool hit = sm.TryAdvanceChainStep(chaosEnabled: true, out var outcome, out bool completed);
            Assert.True(hit);
            Assert.True(outcome.WasSweetSpotHit);
            Assert.Equal(expectedTier, outcome.TierId);
            Assert.Equal(expectedTier == 4, completed);
            Assert.Equal(expectedTier < 4, sm.IsActive);
        }

        Assert.True(sm.Begin(LiveBallTriggerReason.Airborne, chaosEnabled: true));
        sm.AdvanceChainMs(sm.CurrentTier.RingCycleMs + 10, out bool expired);
        Assert.True(expired);

        Assert.True(sm.Begin(LiveBallTriggerReason.Airborne, chaosEnabled: true));
        sm.AdvanceChainMs(10, out _);
        bool missHit = sm.TryAdvanceChainStep(chaosEnabled: true, out _, out bool missCompleted);
        Assert.False(missHit);
        Assert.False(missCompleted);
        Assert.False(sm.IsActive);

        // Verify Tier 1 sweet spot opens quickly (< 250ms) so air combos engage near jump apex.
        var t1 = SkillCheckConfig.Default.Tiers[0];
        int t1SweetOpenMs = (t1.RingCycleMs * t1.SweetSpotStartPct) / 100;
        Assert.True(t1SweetOpenMs <= 250, $"Expected Tier 1 sweet spot to open <= 250ms, got {t1SweetOpenMs}ms");
    }
}
