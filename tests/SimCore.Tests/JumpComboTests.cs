using System;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Config;
using BallKick.SimCore.Math;
using BallKick.SimCore.Modifiers;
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

    [Fact]
    public void SpawnLiveBouncingBallSupportsMultipleBallsAndTargetsClosest()
    {
        var w = SimulationWorld.CreateLivingRoomDemo();
        Assert.Equal(0, w.ActiveLiveBallCount);

        // First spawn occupies primary Ball slot.
        w.SpawnLiveBouncingBall(new SimVec3(0f, 1.0f, 0.5f), new SimVec3(-1.5f, 0f, 0f));
        // Second and third spawns go into ExtraLiveBalls without overwriting the first.
        w.SpawnLiveBouncingBall(new SimVec3(0f, 1.0f, 0.5f), new SimVec3(0.4f, 0f, 0.1f));
        w.SpawnLiveBouncingBall(new SimVec3(0f, 1.0f, 0.5f), new SimVec3(2.2f, 0f, 0.2f));
        Assert.Equal(3, w.ActiveLiveBallCount);
        Assert.Equal(2, w.ExtraLiveBallCount);

        // Stand next to the second ball (~X=0.4) and select closest.
        var playerPos = new SimVec3(0.45f, 0f, 0.2f);
        Assert.True(w.TrySelectClosestLiveBall(playerPos, maxRadiusMeters: 2.6f, out float dist));
        Assert.True(dist < 0.8f);
        Assert.True(w.Ball.Position.X > 0.0f && w.Ball.Position.X < 1.0f);
        Assert.Equal(3, w.ActiveLiveBallCount); // previous primary kept alive as extra ball!

        // Physics ticks move all active balls independently.
        float primaryZBefore = w.Ball.Position.Z;
        float extra0ZBefore = w.GetExtraLiveBall(0).Position.Z;
        w.StepTicks(10);
        Assert.True(w.Ball.Position.Z > primaryZBefore);
        Assert.True(w.GetExtraLiveBall(0).Position.Z > extra0ZBefore);

        // Extra ball cap evicts oldest cleanly.
        for (int i = 0; i < SimulationWorld.MaxExtraLiveBalls + 3; i++)
        {
            w.SpawnLiveBouncingBall(new SimVec3(0.2f, 2.0f, 1.0f));
        }
        Assert.Equal(SimulationWorld.MaxExtraLiveBalls, w.ExtraLiveBallCount);

        w.Reset();
        Assert.Equal(0, w.ExtraLiveBallCount);
        Assert.Equal(0, w.ActiveLiveBallCount);
    }

    [Fact]
    public void GroundedLiveBallKickStrikesInPlaceAndSwappingPreservesModifiers()
    {
        var w = SimulationWorld.CreateLivingRoomDemo();
        w.SpawnLiveBouncingBall(new SimVec3(0f, 0.5f, 0.5f), new SimVec3(-1.2f, 0.2f, 1.5f));
        w.ActiveModifiers.AddModifier(BallModifierConfig.CreateExplosiveRelease());
        Assert.Single(w.ActiveModifiers.ActiveModifiers);

        // Spawn a second plain ball near the player.
        w.SpawnLiveBouncingBall(new SimVec3(0f, 0.5f, 0.5f), new SimVec3(1.1f, 0.2f, 1.2f));
        Assert.Equal(2, w.ActiveLiveBallCount);

        // Swap to the closer second ball; explosive modifier stays attached to the first ball in ExtraLiveBalls.
        Assert.True(w.TrySelectClosestLiveBall(new SimVec3(1.1f, 0f, 1.2f), maxRadiusMeters: 2.6f, out _));
        Assert.Empty(w.ActiveModifiers.ActiveModifiers);
        Assert.Single(w.GetExtraLiveBallModifiers(0).ActiveModifiers);

        // Grounded ApplyLiveBallKick hits in place without warping to tee or granting aerial combo multiplier.
        SimVec3 livePos = w.Ball.Position;
        Assert.True(w.ApplyLiveBallKick(new KickCommand(new SimVec3(0f, 0.1f, 1f), 0.8f, SimVec3.Zero, 100, 99)));
        Assert.Equal(livePos.X, w.Ball.Position.X, 3);
        Assert.Equal(livePos.Z, w.Ball.Position.Z, 3);
        Assert.Equal(0, w.ComboMultiplier);

        // Swapping back restores the explosive modifier to ActiveModifiers.
        Assert.True(w.TrySelectClosestLiveBall(new SimVec3(-1.2f, 0f, 1.5f), maxRadiusMeters: 2.6f, out _));
        Assert.Single(w.ActiveModifiers.ActiveModifiers);
    }
}
