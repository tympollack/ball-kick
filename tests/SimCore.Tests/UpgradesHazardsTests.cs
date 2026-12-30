using System.Collections.Generic;
using BallKick.SimCore.Hazards;
using BallKick.SimCore.Math;
using BallKick.SimCore.Modifiers;
using BallKick.SimCore.Progression;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class UpgradesHazardsTests
{
    [Fact]
    public void StackingCompatibleModifiersProducesRepeatableParametersAndRespectsCalmMode()
    {
        var p1 = new BallModifierPipeline();
        p1.AddModifier(BallModifierConfig.CreateBallisticDrive());
        p1.AddModifier(BallModifierConfig.CreateExplosiveRelease());

        var eff1 = p1.ComputeEffectiveParams(isSkillCheckOrSkinTriggered: true, suppressChaosPayloadInCalmMode: false);
        var eff2 = p1.ComputeEffectiveParams(isSkillCheckOrSkinTriggered: true, suppressChaosPayloadInCalmMode: false);
        Assert.Equal(eff1.SpeedMultiplierPct, eff2.SpeedMultiplierPct);
        Assert.Equal(eff1.PierceCount, eff2.PierceCount);
        Assert.Equal(eff1.ExplosiveRadiusCm, eff2.ExplosiveRadiusCm);
        Assert.True(eff1.PierceCount >= 3);
        Assert.True(eff1.ExplosiveRadiusCm > 0);

        // Plain stationary kick or calm mode suppression disables payloads cleanly.
        var plain = p1.ComputeEffectiveParams(isSkillCheckOrSkinTriggered: false);
        var calm = p1.ComputeEffectiveParams(isSkillCheckOrSkinTriggered: true, suppressChaosPayloadInCalmMode: true);
        Assert.Equal(EffectiveBallParams.Plain.SpeedMultiplierPct, plain.SpeedMultiplierPct);
        Assert.Equal(0, plain.PierceCount);
        Assert.Equal(0, calm.ExplosiveRadiusCm);
    }

    [Fact]
    public void BallisticDrivePiercesThreeGlassPanesAndArmoredHeavyBoostsKnockback()
    {
        var ballistic = new BallModifierPipeline();
        ballistic.AddModifier(BallModifierConfig.CreateBallisticDrive());
        var vel = ballistic.OnLaunch(new SimVec3(0f, 0f, 15f));
        Assert.True(vel.Z > 19f);

        Assert.True(ballistic.OnImpactEntity(isBrittleProp: true, ref vel, out _));
        Assert.True(ballistic.OnImpactEntity(isBrittleProp: true, ref vel, out _));
        Assert.True(ballistic.OnImpactEntity(isBrittleProp: true, ref vel, out _));
        Assert.False(ballistic.OnImpactEntity(isBrittleProp: true, ref vel, out _)); // 4th stops

        var armored = new BallModifierPipeline();
        armored.AddModifier(BallModifierConfig.CreateArmoredHeavy());
        var aVel = armored.OnLaunch(new SimVec3(0f, 0f, 15f));
        armored.OnImpactEntity(isBrittleProp: false, ref aVel, out float knockback);
        Assert.True(knockback >= 2.0f);
    }

    [Fact]
    public void ExplosiveChainDetonationCapsDepthAndPerFrameBudgetFor25Hazards()
    {
        var hazards = new List<ExplosiveHazardNode>();
        for (int i = 0; i < 25; i++)
        {
            hazards.Add(new ExplosiveHazardNode($"haz_{i}", new SimVec3(i * 0.8f, 0f, 0f), 1.5f));
        }

        var results = BallModifierPipeline.ResolveChainDetonations(
            origin: SimVec3.Zero,
            radiusMeters: 2.0f,
            baseImpulse: 20f,
            hazards: hazards,
            maxChainDepth: 4,
            maxDetonationsPerFrame: 12);

        Assert.True(results.Count > 0 && results.Count <= 12);
        Assert.All(results, r => Assert.InRange(r.ChainDepth, 0, 4));
    }

    [Fact]
    public void FenceBirdFlockScattersWithSilenceBonusAndRespawnsCleanly()
    {
        var flock = new FenceBirdFlock(new[]
        {
            new FenceBird("b1", new SimVec3(-1f, 2.5f, 6f)),
            new FenceBird("b2", new SimVec3(0f, 2.5f, 6f)),
            new FenceBird("b3", new SimVec3(1f, 2.5f, 6f)),
        }, scatterRadiusMeters: 2.5f, respawnCooldownSeconds: 4f);

        Assert.Equal(100, flock.AmbientNoisePct);
        Assert.True(flock.NotifyNoiseOrImpact(new SimVec3(0f, 2.4f, 5.8f), directHit: false, out bool silenced));
        Assert.True(silenced);
        Assert.Equal(1, flock.SilenceBonusCount);
        Assert.Equal(0, flock.AmbientNoisePct);

        // Advance past respawn cooldown.
        for (int i = 0; i < 60 * 5; i++) flock.Step(1f / 60f);
        Assert.Equal(100, flock.AmbientNoisePct);
        Assert.All(flock.Birds, b => Assert.Equal(FenceBirdState.PerchedNoisy, b.State));
    }

    [Fact]
    public void AngryDogGrabsReleasesWithoutSoftLockAndRetreatsOnBonk()
    {
        var dog = new AngryDogAgent("dog_01", new SimVec3(0f, 0f, 3f), grabTimeoutSeconds: 2.0f, retreatDurationSeconds: 2.0f);

        dog.Step(0.1f, new SimVec3(0f, 0.18f, 3.2f), 5f, ballInFlight: true);
        Assert.Equal(AngryDogState.BarkWarn, dog.State);

        dog.Step(0.4f, new SimVec3(0f, 0.18f, 3.2f), 5f, ballInFlight: true);
        Assert.Equal(AngryDogState.Chase, dog.State);

        dog.Step(0.1f, new SimVec3(0f, 0.18f, 3.2f), 0.3f, ballInFlight: false);
        Assert.Equal(AngryDogState.GrabBall, dog.State);
        Assert.True(dog.HasGrabbedBall);

        // Auto-release prevents soft-lock.
        dog.Step(2.1f, new SimVec3(0f, 0.18f, 3.2f), 0f, ballInFlight: false);
        Assert.False(dog.HasGrabbedBall);
        Assert.Equal(AngryDogState.Patrol, dog.State);

        Assert.True(dog.ForceHitByKick(12f));
        Assert.Equal(AngryDogState.DizzyRetreat, dog.State);
    }

    [Fact]
    public void ZombieCrowdHandles30ShamblersWithBowlingPinAttributionAndRecovery()
    {
        var agents = new List<ZombieAgent>();
        for (int i = 0; i < 30; i++)
        {
            agents.Add(new ZombieAgent($"z_{i}", new SimVec3((i % 6) * 0.6f, 0f, 3f + (i / 6) * 0.5f)));
        }

        var crowd = new ZombieCrowdSystem(agents);
        crowd.LureAllToward(new SimVec3(1f, 0f, 2f), lureRadiusMeters: 10f);
        crowd.LaunchZombie(0, new SimVec3(4f, 3f, 2f), causedByKickId: 99);

        for (int i = 0; i < 60 * 3; i++) crowd.Step(1f / 60f, SimVec3.Zero);

        Assert.True(crowd.BowlingPinBonusCount >= 1);
        Assert.All(crowd.Zombies, z => Assert.NotEqual(ZombieState.RagdollLaunched, z.State));
    }

    [Fact]
    public void LoadoutProgressionUnlocksWithinThreeClearsAndSeparatesCosmetics()
    {
        var prog = new LoadoutProgression();
        Assert.True(prog.IsUnlocked("ballistic_drive"));
        Assert.False(prog.IsUnlocked("armored_heavy"));
        Assert.False(prog.EquipModifier("armored_heavy"));

        prog.RecordRoomClear(earnedMedal: true);
        Assert.True(prog.IsUnlocked("skin_electric_cyan"));
        Assert.True(prog.EquipCosmeticSkin("skin_electric_cyan"));

        prog.RecordRoomClear(earnedMedal: false);
        Assert.True(prog.IsUnlocked("armored_heavy"));
        Assert.True(prog.EquipModifier("armored_heavy"));

        var snap = prog.ExportSnapshot();
        var restored = new LoadoutProgression();
        restored.ImportSnapshot(snap);
        Assert.Equal("armored_heavy", restored.EquippedModifierId);
        Assert.Equal("skin_electric_cyan", restored.EquippedCosmeticSkinId);
    }
}
