using BallKick.SimCore.Random;
using BallKick.SimCore.Skins;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class BallSkinsTests
{
    [Fact]
    public void ThreeLayerCompositionKeepsWildPassivesInDailyEventsAndFiltersCalmMode()
    {
        var alien = new SkinPassiveModifiers(armorRatingInt: 40, massBonusPct: 140, bounceRetentionPct: 90, damageBonusPct: 130);
        var active = SkinEffectiveKick.Compose("alien_8ball", alien, skillDamageMultiplierInt: 3, chaosEnabled: true, isCriticalFail: false);
        Assert.Equal(390, active.DamagePct);
        Assert.Equal(140, active.MassPct);

        var calm = SkinEffectiveKick.Compose("alien_8ball", alien, skillDamageMultiplierInt: 2, chaosEnabled: false, isCriticalFail: false);
        Assert.Equal(200, calm.DamagePct);
        Assert.Equal(100, calm.MassPct);

        var crit = SkinEffectiveKick.Compose("alien_8ball", alien, skillDamageMultiplierInt: 4, chaosEnabled: true, isCriticalFail: true, criticalFailDamagePct: 0);
        Assert.True(crit.WasCriticalFail);
        Assert.Equal(0, crit.DamagePct);
    }

    [Fact]
    public void ShellWearClampsInCalmModeBurstsOnceAndResetsPristine()
    {
        var cfg = new MagicEightBallConfig(maxIntegrityInt: 50, damagePerNormalHitInt: 20, damagePerConcreteHitInt: 35, allowBurstInCalmMode: false);
        var wear = new ShellWearTracker(cfg);

        // Calm mode clamps at 1 instead of shattering.
        wear.ApplyHit(isConcrete: true, isSkillKick: false, chaosEnabled: false, out _, out bool calmBurst);
        wear.ApplyHit(isConcrete: true, isSkillKick: false, chaosEnabled: false, out _, out calmBurst);
        Assert.False(calmBurst);
        Assert.Equal(1, wear.CurrentIntegrityInt);

        // Chaos mode bursts cleanly exactly once.
        wear.ApplyHit(isConcrete: false, isSkillKick: false, chaosEnabled: true, out _, out bool burst1);
        Assert.True(burst1);
        Assert.Equal(ShellWearStage.Burst, wear.Stage);
        Assert.False(wear.ApplyHit(isConcrete: false, isSkillKick: false, chaosEnabled: true, out _, out bool burst2));
        Assert.False(burst2);

        wear.Reset();
        Assert.Equal(50, wear.CurrentIntegrityInt);
        Assert.Equal(ShellWearStage.Intact, wear.Stage);
    }

    [Fact]
    public void FortuneRollerIsDeterministicRespectsCooldownAndCalmFilter()
    {
        var cfg = new MagicEightBallConfig(fortuneCooldownMs: 500);
        var r1 = new EightBallFortuneResolver(cfg);
        var r2 = new EightBallFortuneResolver(cfg);
        var rng1 = new DeterministicRng(12345u);
        var rng2 = new DeterministicRng(12345u);

        Assert.True(r1.TryRoll(rng1, chaosEnabled: true, out var f1));
        Assert.True(r2.TryRoll(rng2, chaosEnabled: true, out var f2));
        Assert.Equal(f1.FortuneId, f2.FortuneId);

        // Cooldown blocks back-to-back roll.
        Assert.False(r1.TryRoll(rng1, chaosEnabled: true, out _));
        r1.AdvanceMs(500);

        // Calm mode only returns calmModeAllowed fortunes.
        for (int i = 0; i < 10; i++)
        {
            Assert.True(r1.TryRoll(rng1, chaosEnabled: false, out var calmFort));
            Assert.True(calmFort.CalmModeAllowed);
            r1.AdvanceMs(500);
        }
    }

    [Fact]
    public void CriticalFailFiresOnlyOnLiveSkillKicksWithZeroDoOverAndV2GhostEchoesOnce()
    {
        var fk = new SkillKickFakeoutConfig(true, chancePct: 100, allowInCalmMode: false, "TRY AGAIN LATER", 1100, 10, criticalFailDamagePct: 0, heatSpikeOverrideInt: 0);
        var rng = new DeterministicRng(9u);

        Assert.False(CriticalFailQuirkResolver.Evaluate(fk, isLiveBallSkillKick: false, chaosEnabled: true, rng).Triggered);
        Assert.False(CriticalFailQuirkResolver.Evaluate(fk, isLiveBallSkillKick: true, chaosEnabled: false, rng).Triggered);

        var fail = CriticalFailQuirkResolver.Evaluate(fk, isLiveBallSkillKick: true, chaosEnabled: true, rng);
        Assert.True(fail.Triggered);
        Assert.True(fail.ClearSkillMultiplier);
        Assert.True(fail.SuppressChaosPayload);
        Assert.False(fail.AllowDoOverBounce);
        Assert.Equal(0, fail.CriticalFailDamagePct);

        // V1 plain replacement vs V2 single-echo + phase + expiry.
        var cfg = new MagicEightBallConfig(v2GhostModifierEnabled: false, ghostDurationMs: 1000);
        var ghost = new GhostModifierState();
        var v1 = ShellReplacementSpawner.SpawnReplacement(cfg, "outlook_good", ghost);
        Assert.False(v1.GhostActive);
        Assert.True(v1.EligibleForFinalStraw);

        cfg.V2GhostModifierEnabled = true;
        var v2 = ShellReplacementSpawner.SpawnReplacement(cfg, "outlook_good", ghost);
        Assert.True(v2.GhostActive);
        Assert.True(ghost.TryConsumeFirstBounceEcho(out var echoed));
        Assert.Equal("outlook_good", echoed);
        Assert.False(ghost.TryConsumeFirstBounceEcho(out _)); // echoes once only!
        Assert.True(ghost.TryConsumeObstaclePhase());
        Assert.False(ghost.TryConsumeObstaclePhase());
        ghost.AdvanceMs(1000, out bool expired);
        Assert.True(expired);
        Assert.False(ghost.IsActive);
    }

    [Fact]
    public void SkinTelemetryRingBufferRoundTripsBurstAndCriticalFail()
    {
        var ring = new SkinTelemetryRingBuffer(capacity: 8);
        ring.Record(SkinTelemetryEventKind.FortuneRolled, "magic_eight_ball", 125);
        ring.Record(SkinTelemetryEventKind.CriticalFailQuirk, "magic_eight_ball", 0);
        ring.Record(SkinTelemetryEventKind.ShellBurst, "magic_eight_ball", 1);

        Assert.Equal(3, ring.Count);
        Assert.Equal(SkinTelemetryEventKind.CriticalFailQuirk, ring.GetAt(1).Kind);
        Assert.True(ring.GetAt(1).DramaScore > ring.GetAt(0).DramaScore);
    }
}
