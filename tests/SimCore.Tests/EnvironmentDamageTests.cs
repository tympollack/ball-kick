using BallKick.SimCore.Commands;
using BallKick.SimCore.Destruction;
using BallKick.SimCore.Math;
using BallKick.SimCore.Modifiers;
using BallKick.SimCore.Simulation;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class EnvironmentDamageTests
{
    [Fact]
    public void RepeatedHitsClusterAndEscalateThroughBreachHoleWithoutDoubleCharging()
    {
        var sys = new EnvironmentSurfaceDamageSystem(clusterRadiusCm: 85, maxMarksPerRoom: 12, minImpactSpeedCmPerSec: 200);
        var pos = new SimVec3(0f, 1.2f, 7.2f);
        var normal = new SimVec3(0f, 0f, -1f);

        int runningTotal = 0;
        SurfaceHitOutcome last = default;
        for (int i = 0; i < 6; i++)
        {
            Assert.True(sys.ApplyImpact(EnvironmentSurfaceKind.WallBack, "drywall", pos, normal, 16f, 100, 1.0f, "plain", out last));
            runningTotal += last.DeltaCostUsd;
        }

        Assert.Single(sys.Marks);
        Assert.Equal(SurfaceDamageStage.BreachHole, last.NewStage);
        Assert.Equal(sys.GetSpec("drywall").RepairCostUsd, runningTotal);
        Assert.Equal(runningTotal, sys.TotalRepairCostUsd);

        // Extra hit on finished breach charges zero extra USD.
        Assert.True(sys.ApplyImpact(EnvironmentSurfaceKind.WallBack, "drywall", pos, normal, 18f, 100, 1.0f, "plain", out var extra));
        Assert.Equal(0, extra.DeltaCostUsd);
        Assert.Equal(runningTotal, sys.TotalRepairCostUsd);
    }

    [Fact]
    public void ArmoredHitsDamageWallsMoreThanPlainAndBreachFaster()
    {
        var plainSys = new EnvironmentSurfaceDamageSystem();
        var armoredSys = new EnvironmentSurfaceDamageSystem();
        var pos = new SimVec3(1f, 1.4f, 7.2f);
        var normal = new SimVec3(0f, 0f, -1f);

        plainSys.ApplyImpact(EnvironmentSurfaceKind.WallBack, "drywall", pos, normal, 18f, 100, 1.0f, "plain", out _);
        armoredSys.ApplyImpact(EnvironmentSurfaceKind.WallBack, "drywall", pos, normal, 18f, 260, 1.0f, "armored", out var armHit);

        Assert.True(armoredSys.Marks[0].DamageHp > plainSys.Marks[0].DamageHp * 2);
        Assert.Equal(SurfaceDamageStage.BreachHole, armHit.NewStage);
        Assert.Contains("Punch-Through", armHit.BuildLabel());
    }

    [Fact]
    public void ExplosiveWorldShotScorchesNearbyFloorOrWallsAndResetsCleanly()
    {
        var w = SimulationWorld.CreateLivingRoomDemo();
        w.ActiveModifiers.AddModifier(BallModifierConfig.CreateExplosiveRelease());

        w.ApplyKick(new KickCommand(new SimVec3(0f, 0.28f, 1f), 0.9f, SimVec3.Zero, 0, 1));
        w.StepTicks(90);
        var hits = w.DrainSurfaceHits();
        var events = w.DrainEvents();

        Assert.NotEmpty(hits);
        Assert.Contains(events, e => e.Type == SimEventType.EnvironmentDamaged);
        Assert.True(w.EnvironmentDamage.TotalRepairCostUsd > 0);
        Assert.True(w.TotalCostCents > 0);

        w.Reset();
        Assert.Empty(w.EnvironmentDamage.Marks);
        Assert.Equal(0, w.EnvironmentDamage.TotalRepairCostUsd);
    }
}
