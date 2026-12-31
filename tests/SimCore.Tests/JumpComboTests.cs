using System;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Config;
using BallKick.SimCore.Math;
using BallKick.SimCore.Movement;
using BallKick.SimCore.Simulation;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class JumpComboTests
{
    private static readonly RoomBounds Room = new RoomBounds(new SimVec3(-4f, 0f, -2f), new SimVec3(4f, 4f, 8f), "wood", "drywall");

    [Fact]
    public void TryJumpLiftsOffPreventsDoubleJumpAndLandsCleanly()
    {
        var mover = new PlayerMover(PlayerMoveConfig.Default, new SimVec3(0f, 0.18f, 0.2f));
        mover.Reset(new SimVec3(0f, 0.18f, 0.2f), SimVec3.Forward);

        Assert.True(mover.IsGrounded);
        Assert.True(mover.TryJump());
        Assert.True(mover.IsAirborne);
        Assert.False(mover.TryJump()); // no double jump

        float maxY = 0f;
        for (int i = 0; i < 90; i++)
        {
            mover.Step(0f, 0f, false, SimVec3.Forward, new SimVec3(1f, 0f, 0f), Room, Array.Empty<PropDefinition>(), _ => false, 1f / 60f);
            if (mover.Position.Y > maxY) maxY = mover.Position.Y;
        }

        Assert.True(maxY > 1.0f, $"Expected jump apex > 1.0m, got {maxY}");
        Assert.True(mover.IsGrounded);
        Assert.Equal(0f, mover.Position.Y, 4);
    }

    [Fact]
    public void ComboKickRadiusMatchesConfiguredBoundaryAndRequiresBallInFlight()
    {
        var cfg = new PlayerMoveConfig(420, 660, 34, 58, 12, jumpVelocityCmPerSec: 720, gravityCmPerSec2: 1950, comboKickRadiusCm: 200);
        var mover = new PlayerMover(cfg, new SimVec3(0f, 0.18f, 0.2f));
        mover.Reset(new SimVec3(0f, 0.18f, 0.2f), SimVec3.Forward);
        mover.TryJump();

        var nearBall = new SimVec3(mover.Position.X, mover.Position.Y + 0.9f, mover.Position.Z + 1.9f);
        var farBall = new SimVec3(mover.Position.X, mover.Position.Y + 0.9f, mover.Position.Z + 2.2f);

        Assert.False(mover.IsWithinComboKickRadius(nearBall, ballInFlight: false));
        Assert.True(mover.IsWithinComboKickRadius(nearBall, ballInFlight: true));
        Assert.False(mover.IsWithinComboKickRadius(farBall, ballInFlight: true));
    }

    [Fact]
    public void AerialComboKickLaunchesFromLiveMidAirBallAndBoostsCombo()
    {
        var w = SimulationWorld.CreateLivingRoomDemo();
        w.SpawnLiveBouncingBall(new SimVec3(0.5f, 1.5f, 2.0f));
        w.StepTicks(20);
        SimVec3 midAirPos = w.Ball.Position;
        Assert.True(midAirPos.Z > w.TeePosition.Z + 0.4f);

        Assert.True(w.ApplyAerialComboKick(new KickCommand(new SimVec3(0f, 0.1f, 1f), 0.9f, SimVec3.Zero, 0, 77), bonusMultiplierInt: 2));
        Assert.Equal(2, w.ComboMultiplier);
        Assert.Equal(midAirPos.Z, w.Ball.Position.Z, 3); // launched from mid-air position, not tee!
        Assert.True(w.Ball.Velocity.Magnitude > 18f);
    }
}
