using System;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Config;
using BallKick.SimCore.Math;
using BallKick.SimCore.Scoring;
using BallKick.SimCore.Simulation;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class PlaytestPolishTests
{
    private static DragAimConfig CustomDragConfig(bool inverted = true) => new DragAimConfig(
        fullPowerDragViewportHeightPct: 30,
        dragDeadzoneViewportHeightPct: 4,
        dragPolarityInverted: inverted ? 1 : 0,
        minLoftPct: 12,
        maxChargeLoftBonusPct: 20,
        maxLateralAimPct: 80);

    [Theory]
    [InlineData(1080f, 1440f)]
    [InlineData(1080f, 562f)] // ~0.39x Editor preview scaling of QHD
    [InlineData(1440f, 720f)]
    public void ViewportHeightNormalizationProducesIdenticalChargeAcrossResolutions(float vhA, float vhB)
    {
        var builder = new NormalizedDragAimBuilder(CustomDragConfig(inverted: true));
        float frac = 0.15f; // 15% of viewport height -> 0.50 charge for 30% full-power config

        var cmdA = builder.ComputeFromDelta(0f, -vhA * frac, vhA, SimVec3.Forward, new SimVec3(1f, 0f, 0f), 0f, false, 10, 1);
        var cmdB = builder.ComputeFromDelta(0f, -vhB * frac, vhB, SimVec3.Forward, new SimVec3(1f, 0f, 0f), 0f, false, 10, 2);

        Assert.False(cmdA.IsCancelled);
        Assert.False(cmdB.IsCancelled);
        Assert.Equal(cmdA.Charge01, cmdB.Charge01, 4);
        Assert.Equal(cmdA.AimDir.Z, cmdB.AimDir.Z, 4);
        Assert.Equal(cmdA.AimDir.Y, cmdB.AimDir.Y, 4);
    }

    [Fact]
    public void MicroJitterInsideDeadzoneCancelsAndOverDragClampsSoftlyWithoutInversion()
    {
        var builder = new NormalizedDragAimBuilder(CustomDragConfig(inverted: true));

        // 2% viewport height < 4% deadzone
        var micro = builder.ComputeFromDelta(10f, -20f, 1000f, SimVec3.Forward, new SimVec3(1f, 0f, 0f), 0f, false, 1, 1);
        Assert.True(micro.IsCancelled);

        // 90% viewport height >> 30% full power -> clamps to 1.0f without inverting direction
        var over = builder.ComputeFromDelta(0f, -900f, 1000f, SimVec3.Forward, new SimVec3(1f, 0f, 0f), 0f, false, 2, 2);
        Assert.False(over.IsCancelled);
        Assert.Equal(1.0f, over.Charge01, 4);
        Assert.True(over.AimDir.Z > 0.9f);
    }

    [Theory]
    [InlineData(0f, true, 0f, 1f)]
    [InlineData(90f, true, 1f, 0f)]
    [InlineData(180f, true, 0f, -1f)]
    [InlineData(270f, true, -1f, 0f)]
    [InlineData(0f, false, 0f, -1f)]
    [InlineData(90f, false, -1f, 0f)]
    public void CameraSpaceFloorProjectionRespectsYawAndPolarity(float yawDeg, bool inverted, float expectedX, float expectedZ)
    {
        double rad = yawDeg * System.Math.PI / 180.0;
        var fwd = new SimVec3((float)System.Math.Sin(rad), -0.35f, (float)System.Math.Cos(rad));
        var right = new SimVec3((float)System.Math.Cos(rad), 0f, -(float)System.Math.Sin(rad));

        // Dragging straight down (0, -1) aims forward when inverted=true, backward when inverted=false.
        var proj = NormalizedDragAimBuilder.ProjectToCameraFloorXZ(0f, -1f, fwd, right, inverted);

        Assert.Equal(expectedX, proj.X, 3);
        Assert.Equal(0f, proj.Y, 4);
        Assert.Equal(expectedZ, proj.Z, 3);
    }

    [Fact]
    public void CancelMidDragResetsStateAndAllowsCleanFollowUpKick()
    {
        var builder = new NormalizedDragAimBuilder(CustomDragConfig(inverted: true));
        builder.BeginDrag(500f, 500f, 1000f);
        builder.UpdateDrag(500f, 300f);
        Assert.True(builder.IsDragging);

        builder.Cancel();
        Assert.False(builder.IsDragging);
        Assert.True(builder.WasCancelledThisGesture);

        var phantom = builder.Release(500f, 300f, SimVec3.Forward, new SimVec3(1f, 0f, 0f), 0f, 100);
        Assert.True(phantom.IsCancelled);

        // Next gesture starts fresh.
        builder.BeginDrag(400f, 600f, 1000f);
        Assert.False(builder.WasCancelledThisGesture);
        var valid = builder.Release(400f, 400f, SimVec3.Forward, new SimVec3(1f, 0f, 0f), 0f, 200);
        Assert.False(valid.IsCancelled);
        Assert.True(valid.Charge01 > 0.6f);
    }

    [Fact]
    public void HudFormatterEmitsStrictlyWholeNumberDisplays()
    {
        Assert.Equal("1x", HudFormatter.FormatMultiplier(1.0f));
        Assert.Equal("2x", HudFormatter.FormatMultiplier(1.6f));
        Assert.Equal("5x", HudFormatter.FormatMultiplier(5));
        Assert.Equal("$1,250", HudFormatter.FormatCurrencyUsd(1250));
        Assert.Equal("$1,250", HudFormatter.FormatCurrencyUsd(1249.7f));
        Assert.Equal("45s", HudFormatter.FormatSeconds(44.2f));
        Assert.Equal("0s", HudFormatter.FormatSeconds(0f));
        Assert.Equal("+3s", HudFormatter.FormatSignedDeltaSeconds(2.6f));
        Assert.Equal("-2s", HudFormatter.FormatSignedDeltaSeconds(-2.1f));
        Assert.Equal("Daily Event", HudFormatter.FormatEligibilityBadge(false));
        Assert.Equal("Sandbox / Tuned", HudFormatter.FormatEligibilityBadge(true));
    }

    [Fact]
    public void ConfigRegistryMarksTuningDirtyAndGatesDailyEventGuard()
    {
        var registry = new ConfigRegistry();
        int changedCount = 0;
        registry.Changed += () => changedCount += 1;

        Assert.False(registry.IsTuningDirty);
        Assert.True(registry.IsDailyEventEligible(1200));
        Assert.False(registry.IsDailyEventEligible(registry.DailyEventRules.AntiSpikeMaxDamagePerRun + 1));
        Assert.True(registry.DailyEventRules.AllowUnlimitedDropIns);

        registry.SetBankPhysics(new BankPhysicsTuning(85, 15, 12, 50, 40), markDirty: true);
        Assert.True(registry.IsTuningDirty);
        Assert.False(registry.IsDailyEventEligible(1200));
        Assert.True(changedCount >= 1);

        registry.ResetTuningToDefaults();
        Assert.False(registry.IsTuningDirty);
        Assert.True(registry.IsDailyEventEligible(1200));
    }

    [Fact]
    public void PerimeterBankShotDecaysAndSettlesWithinBoundedTicks()
    {
        var room = new RoomBounds(new SimVec3(-3.5f, 0f, -1.0f), new SimVec3(3.5f, 3.2f, 7.0f), "wood", "drywall");
        var world = new SimulationWorld(42, room, new SimVec3(0f, 0.18f, 0.2f), Array.Empty<PropDefinition>(), roundDurationSeconds: 45f);
        var tuning = new BankPhysicsTuning(wallRestitutionPct: 68, floorFrictionPct: 35, linearDragPctPerSec: 30, angularDragPctPerSec: 75, restSpeedThresholdCmPerSec: 55);
        world.ApplyBankPhysicsTuning(tuning);

        world.ApplyKick(new KickCommand(new SimVec3(0.65f, 0.15f, 0.75f), 1.0f, SimVec3.Zero, 0, 1));
        int bounces = 0;
        for (int t = 0; t < 480; t++)
        {
            world.StepTicks(1);
            var evs = world.DrainEvents();
            for (int i = 0; i < evs.Count; i++)
            {
                if (evs[i].Type == SimEventType.WallBounce) bounces += 1;
                if (evs[i].Type == SimEventType.BallRecalled)
                {
                    Assert.True(bounces >= 2, $"Expected multiple bank-shot wall bounces, got {bounces}");
                    return;
                }
            }
        }

        Assert.Fail($"Expected ball to settle and auto-recall within 480 ticks (bounces={bounces}, speed={world.Ball.Velocity.Magnitude})");
    }
}
