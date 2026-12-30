using BallKick.SimCore.Ball;
using BallKick.SimCore.Clock;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Materials;
using BallKick.SimCore.Math;
using BallKick.SimCore.Random;
using BallKick.SimCore.Simulation;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class SimCoreTests
{
    [Fact]
    public void SimulationSteps600TicksHeadlessWithZeroErrors()
    {
        var world = SimulationWorld.CreateLivingRoomDemo(seed: 104729);
        world.StartRun();
        world.ApplyKick(new KickCommand(new SimVec3(0.05f, 0.25f, 1f), 0.9f, new SimVec3(0f, 0.4f, 0f), 0, 1));

        world.StepTicks(600);

        Assert.Equal(600, world.Clock.TickCount);
        Assert.True(world.TimeRemainingSeconds < world.RoundDurationSeconds);
        Assert.True(world.GetShatteredCount() >= 1, "Aimed kick should shatter at least one Living Room prop.");
    }

    [Fact]
    public void ReplayingIdenticalKickSequenceProducesIdenticalWorldState()
    {
        var commands = new[]
        {
            new KickCommand(new SimVec3(0.0f, 0.22f, 1f), 0.85f, new SimVec3(0f, 0.3f, 0f), 100, 1),
            new KickCommand(new SimVec3(-0.28f, 0.26f, 1f), 0.95f, new SimVec3(0f, -0.5f, 0f), 1800, 2),
        };

        WorldSnapshot RunSequence()
        {
            var w = SimulationWorld.CreateLivingRoomDemo(seed: 777);
            w.ApplyKick(commands[0]);
            w.StepTicks(120);
            w.ApplyKick(commands[1]);
            w.StepTicks(180);
            return w.CaptureSnapshot();
        }

        var a = RunSequence();
        var b = RunSequence();

        Assert.Equal(a.Tick, b.Tick);
        Assert.Equal(a.TotalCostCents, b.TotalCostCents);
        Assert.Equal(a.ShatteredCount, b.ShatteredCount);
        Assert.Equal(a.PeakComboMultiplier, b.PeakComboMultiplier);
        Assert.Equal(a.Ball.Position, b.Ball.Position);
        Assert.Equal(a.Ball.Velocity, b.Ball.Velocity);
    }

    [Fact]
    public void HoldAimCancelZoneAbortsKickCleanly()
    {
        var builder = new HoldAimKickBuilder(cancelThreshold: 0.1f, maxDragUnits: 200f);
        var abortedShortDrag = builder.BuildFromDrag(5f, 5f, 0f, explicitCancel: false, timestampMs: 10);
        var abortedExplicit = builder.BuildFromDrag(0f, 150f, 0f, explicitCancel: true, timestampMs: 20);
        var validKick = builder.BuildFromDrag(10f, 150f, 0.5f, explicitCancel: false, timestampMs: 30);

        Assert.True(abortedShortDrag.IsCancelled);
        Assert.True(abortedExplicit.IsCancelled);
        Assert.False(validKick.IsCancelled);

        var world = SimulationWorld.CreateLivingRoomDemo();
        Assert.False(world.ApplyKick(abortedShortDrag));
        Assert.Equal(0, world.KicksTaken);
        Assert.Equal(RunState.Ready, world.RunState);
    }

    [Fact]
    public void ChargeCurveIsNonLinearAndMagnusSpinCurvesFlight()
    {
        var cfg = new BallPhysicsConfig();
        float chip = BallPhysicsModel.ComputeLaunchSpeed(0.2f, cfg);
        float mid = BallPhysicsModel.ComputeLaunchSpeed(0.5f, cfg);
        float rocket = BallPhysicsModel.ComputeLaunchSpeed(1.0f, cfg);

        Assert.True(chip < mid && mid < rocket);
        // Non-linear exponent > 1 means mid-charge is below the linear midpoint.
        Assert.True(mid < (cfg.MinLaunchSpeedMps + cfg.MaxLaunchSpeedMps) * 0.5f);

        var rightSpin = BallPhysicsModel.ComputeMagnusAcceleration(new SimVec3(0f, 0f, 10f), new SimVec3(0f, 1f, 0f), cfg);
        var leftSpin = BallPhysicsModel.ComputeMagnusAcceleration(new SimVec3(0f, 0f, 10f), new SimVec3(0f, -1f, 0f), cfg);
        Assert.True(rightSpin.X > 0f);
        Assert.True(leftSpin.X < 0f);
    }

    [Fact]
    public void SurfaceMatrixClampsRestitutionAndRetainsGlassPassThroughSpeed()
    {
        var custom = new SurfaceMaterial("extreme", restitution: 2.5f, rollingFriction: -1f, spinGrip: 5f, shatterSpeedMps: 4f, passThroughOnShatter: true, shatterSpeedRetention: 1.5f);
        Assert.Equal(1.0f, custom.Restitution);
        Assert.Equal(0.0f, custom.RollingFriction);
        Assert.Equal(1.0f, custom.SpinGrip);
        Assert.Equal(1.0f, custom.ShatterSpeedRetention);

        var defaults = SurfaceMaterialMatrix.CreateDefault();
        Assert.True(defaults.All.Count >= 8);
        var glass = defaults.Get("glass");
        Assert.True(glass.PassThroughOnShatter);
        Assert.InRange(glass.ShatterSpeedRetention, 0.7f, 0.95f);

        // Aim a high-speed lofted kick directly into the glass tabletop (y=0.61m) and verify shatter.
        var w = SimulationWorld.CreateLivingRoomDemo();
        w.ApplyKick(new KickCommand(new SimVec3(0f, 0.28f, 1f), 0.95f, SimVec3.Zero, 0, 1));
        w.StepTicks(90);
        var events = w.DrainEvents();
        Assert.Contains(events, e => e.Type == SimEventType.PropShattered && e.PropId == "lr_coffee_table_glass");
    }

    [Fact]
    public void LowCenteredKickPassesUnderGlassCoffeeTableWithoutShattering()
    {
        var w = SimulationWorld.CreateLivingRoomDemo();
        w.ApplyKick(new KickCommand(new SimVec3(0f, 0.0f, 1f), 0.15f, SimVec3.Zero, 0, 1));
        w.StepTicks(90);
        var events = w.DrainEvents();
        Assert.DoesNotContain(events, e => e.Type == SimEventType.PropShattered && e.PropId == "lr_coffee_table_glass");
    }

    [Fact]
    public void RollingKickPreviewMatchesLiveTrajectoryAndDoesNotTruncateEarly()
    {
        var w = SimulationWorld.CreateLivingRoomDemo();
        var cmd = new KickCommand(new SimVec3(0f, 0.05f, 1f), 0.12f, SimVec3.Zero, 0, 1);
        var arc = w.PredictAimArc(cmd, maxPoints: 24, maxBounces: 2);
        Assert.True(arc.Length >= 16, $"Expected rolling arc >= 16 samples, got {arc.Length}");

        w.ApplyKick(cmd);
        for (int i = 0; i < arc.Length; i++)
        {
            var expected = arc[i];
            var actual = w.Ball.Position;
            Assert.True(SimVec3.Distance(expected, actual) < 0.05f, $"Arc drift at sample {i}: expected={expected} actual={actual}");
            w.StepTicks(2);
        }
    }

    [Fact]
    public void CenteredBackspinGivesUpwardLiftWithZeroLateralAcceleration()
    {
        var cfg = new BallPhysicsConfig();
        var aim = new SimVec3(0f, 0.2f, 1f).Normalized;
        var spin = HoldAimKickBuilder.ComputeDefaultSpin(aim, lateralSpin: 0f, charge01: 0.9f);
        var vel = aim * 15f;
        var accel = BallPhysicsModel.ComputeMagnusAcceleration(vel, spin, cfg);

        Assert.True(System.Math.Abs(accel.X) < 1e-4f, $"Expected ~0 lateral accel, got {accel.X}");
        Assert.True(accel.Y > 0f, $"Expected upward backspin lift, got {accel.Y}");
    }

    [Fact]
    public void TimeoutFreezesWorldAndPreventsLateShotScoring()
    {
        var w = SimulationWorld.CreateLivingRoomDemo();
        w.StartRun();
        // Fast-forward to just 1 tick before 45s expiry.
        w.StepTicks((60 * 45) - 1);
        Assert.Equal(RunState.Running, w.RunState);

        w.ApplyKick(new KickCommand(new SimVec3(0f, 0.28f, 1f), 0.95f, SimVec3.Zero, 0, 1));
        w.StepTicks(120);

        Assert.Equal(RunState.Lost, w.RunState);
        Assert.Equal(0, w.GetShatteredCount());
        Assert.Equal(0, w.TotalCostCents);
    }

    [Fact]
    public void AimArcPredictorReturnsInitialFlightAndBounces()
    {
        var w = SimulationWorld.CreateLivingRoomDemo();
        var cmd = new KickCommand(new SimVec3(-0.3f, 0.2f, 1f), 0.9f, SimVec3.Zero, 0, 1);
        var arc = w.PredictAimArc(cmd, maxPoints: 32, maxBounces: 2);
        var cancelledArc = w.PredictAimArc(KickCommand.Cancelled(2, 0));

        Assert.True(arc.Length >= 8);
        Assert.Empty(cancelledArc);
    }

    [Fact]
    public void FixedTimestepClockAndDeterministicRngAreRepeatable()
    {
        var clock = new FixedTimestepClock();
        Assert.Equal(0, clock.Advance(0.001f));
        Assert.Equal(1, clock.Advance(1f / 60f));
        Assert.Equal(1, clock.TickCount);

        var r1 = new DeterministicRng(12345);
        var r2 = new DeterministicRng(12345);
        for (int i = 0; i < 16; i++)
        {
            Assert.Equal(r1.NextUInt32(), r2.NextUInt32());
        }
    }

    [Fact]
    public void ResetRestoresCleanStateAndTimerExpirationLosesRun()
    {
        var w = SimulationWorld.CreateLivingRoomDemo();
        w.StartRun();
        w.StepTicks(60 * 50); // past 45s timer
        Assert.Equal(RunState.Lost, w.RunState);

        w.Reset();
        Assert.Equal(RunState.Ready, w.RunState);
        Assert.Equal(0, w.TotalCostCents);
        Assert.Equal(0, w.GetShatteredCount());
        Assert.Equal(0, w.KicksTaken);
        Assert.Equal(w.RoundDurationSeconds, w.TimeRemainingSeconds);
    }

    [Fact]
    public void BallNeverDeadlocksAndAutoRecallsAfterMaxFlight()
    {
        var w = SimulationWorld.CreateLivingRoomDemo();
        w.ApplyKick(new KickCommand(new SimVec3(0f, 0.05f, 1f), 0.1f, SimVec3.Zero, 0, 1));
        w.StepTicks(60 * 8);
        Assert.False(w.Ball.IsInFlight);
    }

    [Fact]
    public void NullMotionSwingAdapterReportsUnavailableCleanly()
    {
        IMotionSwingAdapter adapter = new NullMotionSwingAdapter();
        Assert.False(adapter.IsSensorAvailable);
        adapter.CalibrateNeutralPose();
        Assert.False(adapter.TryDequeueKick(out _));
    }
}
