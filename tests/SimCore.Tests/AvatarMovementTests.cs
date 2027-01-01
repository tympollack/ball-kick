using System;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Config;
using BallKick.SimCore.Math;
using BallKick.SimCore.Movement;
using BallKick.SimCore.Simulation;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class AvatarMovementTests
{
    private static readonly RoomBounds TestRoom = new RoomBounds(
        new SimVec3(-3.5f, 0f, -1.5f),
        new SimVec3(3.5f, 3.5f, 7.0f),
        "wood",
        "drywall");

    [Fact]
    public void MovesRelativeToCameraYawAndSprintIsFasterThanWalk()
    {
        var cfg = new PlayerMoveConfig(walkSpeedCmPerSec: 400, sprintSpeedCmPerSec: 650, playerRadiusCm: 35, ballFollowOffsetCm: 55, wallMarginCm: 10);
        var walker = new PlayerMover(cfg, new SimVec3(0f, 0.18f, 0.2f));
        var sprinter = new PlayerMover(cfg, new SimVec3(0f, 0.18f, 0.2f));

        walker.Reset(new SimVec3(0f, 0.18f, 0.2f), SimVec3.Forward);
        sprinter.Reset(new SimVec3(0f, 0.18f, 0.2f), SimVec3.Forward);

        // Camera facing +X (90° yaw), camera right is -Z.
        var camFwd = new SimVec3(1f, 0f, 0f);
        var camRight = new SimVec3(0f, 0f, -1f);

        walker.Step(0f, 1f, sprint: false, camFwd, camRight, TestRoom, Array.Empty<PropDefinition>(), _ => false, 0.5f);
        sprinter.Step(0f, 1f, sprint: true, camFwd, camRight, TestRoom, Array.Empty<PropDefinition>(), _ => false, 0.5f);

        Assert.True(walker.Position.X > 1.9f);
        Assert.True(sprinter.Position.X > walker.Position.X + 1.0f);
        Assert.True(walker.IsMoving);
        Assert.False(walker.IsSprinting);
        Assert.True(sprinter.IsSprinting);
    }

    [Fact]
    public void ClampsInsideRoomBoundsAndCollidesWithIntactPropsOnly()
    {
        var cfg = PlayerMoveConfig.Default;
        var mover = new PlayerMover(cfg, new SimVec3(0f, 0.18f, 0.2f));
        mover.Reset(new SimVec3(0f, 0.18f, 0.2f), SimVec3.Forward);

        var wallProp = new PropDefinition("table", "Table", "glass", new SimVec3(0f, 0.5f, 1.5f), new SimVec3(1.0f, 0.5f, 0.5f), 10000, isBreakable: true);
        var props = new[] { wallProp };

        // Try to walk straight through intact table along +Z.
        for (int i = 0; i < 60; i++)
        {
            mover.Step(0f, 1f, sprint: false, SimVec3.Forward, new SimVec3(1f, 0f, 0f), TestRoom, props, _ => false, 1f / 60f);
        }
        float tableFrontZ = wallProp.Center.Z - wallProp.HalfExtents.Z;
        Assert.True(mover.Position.Z <= tableFrontZ - cfg.PlayerRadiusM + 0.02f, $"Expected player stopped before table, got Z={mover.Position.Z}");

        // Once shattered, player walks right past it and clamps at far wall.
        for (int i = 0; i < 180; i++)
        {
            mover.Step(0f, 1f, sprint: true, SimVec3.Forward, new SimVec3(1f, 0f, 0f), TestRoom, props, _ => true, 1f / 60f);
        }
        float expectedMaxZ = TestRoom.Max.Z - (cfg.PlayerRadiusM + cfg.WallMarginM);
        Assert.InRange(mover.Position.Z, expectedMaxZ - 0.02f, expectedMaxZ + 0.001f);
    }

    [Fact]
    public void DynamicTeeCarriesIdleBallAndRecallsInFlightBallToPlayer()
    {
        var world = SimulationWorld.CreateLivingRoomDemo();
        var newTee = new SimVec3(2.1f, 0.18f, 1.8f);

        // Idle ball follows the player's kick origin.
        world.SetTeePosition(newTee);
        Assert.Equal(2.1f, world.TeePosition.X, 3);
        Assert.Equal(2.1f, world.Ball.Position.X, 3);

        // Launch ball, move tee, confirm in-flight ball isn't teleported until RecallBall().
        world.ApplyKick(new KickCommand(SimVec3.Forward, 0.8f, SimVec3.Zero, 0, 1));
        world.StepTicks(20);
        float flightZ = world.Ball.Position.Z;

        var movedTee = new SimVec3(-1.5f, 0.18f, 3.0f);
        world.SetTeePosition(movedTee);
        Assert.True(world.Ball.IsInFlight);
        Assert.Equal(flightZ, world.Ball.Position.Z, 3);

        world.RecallBall();
        Assert.False(world.Ball.IsInFlight);
        Assert.Equal(-1.5f, world.Ball.Position.X, 3);
        Assert.Equal(3.0f, world.Ball.Position.Z, 3);
    }
}
