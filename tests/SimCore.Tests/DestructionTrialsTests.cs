using System.Collections.Generic;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Destruction;
using BallKick.SimCore.Levels;
using BallKick.SimCore.Math;
using BallKick.SimCore.Scoring;
using BallKick.SimCore.Simulation;
using BallKick.SimCore.Trials;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class DestructionTrialsTests
{
    [Fact]
    public void DestructionSolverBreaks50PropsUnderCapWithExactEventCount()
    {
        var solver = new DestructionSolver(maxActiveDebris: 60);
        int breakEvents = 0;

        for (int i = 0; i < 50; i++)
        {
            string instanceId = $"prop_{i}";
            bool broke = solver.TryBreak(
                runId: "run_1",
                propInstanceId: instanceId,
                propId: "lr_vase_heirloom",
                label: "Vase",
                materialId: i % 2 == 0 ? "glass" : "ceramic",
                baseCostCents: 10000,
                causedByKickId: 1,
                chainDepth: i,
                position: SimVec3.Zero,
                impactSpeedMps: 12f,
                desiredShards: 12,
                out var ev);

            Assert.True(broke);
            Assert.Equal(1, ev.CausedByKickId);
            Assert.Equal(i, ev.ChainDepth);
            Assert.True(solver.ActiveDebrisCount <= solver.MaxActiveDebris);
            breakEvents += 1;

            // Duplicate collision on the same prop must be latched off.
            Assert.False(solver.TryBreak("run_1", instanceId, "lr_vase_heirloom", "Vase", "glass", 10000, 2, 0, SimVec3.Zero, 15f, 8, out _));
        }

        Assert.Equal(50, breakEvents);
        Assert.True(solver.ActiveDebrisCount <= 60);
    }

    [Fact]
    public void LedgerReducerDeduplicatesEnforcesCapAndBuildsExactReceipt()
    {
        var reducer = new DestructionLedgerReducer(maxMultiplier: 5.0f);

        var first = new PropBreakEvent("run_1", "p1", "lr_lamp_ceramic", "Lamp", "ceramic", 10000, 1, 0, SimVec3.Zero, 8f, 6);
        var dup = new PropBreakEvent("run_1", "p1", "lr_lamp_ceramic", "Lamp", "ceramic", 10000, 1, 1, SimVec3.Zero, 8f, 6);
        var deepChain = new PropBreakEvent("run_1", "p2", "lr_tv_flatscreen", "TV", "electronics", 20000, 1, 20, SimVec3.Zero, 14f, 10);

        Assert.True(reducer.RecordBreak(first));
        Assert.False(reducer.RecordBreak(dup));
        Assert.True(reducer.RecordBreak(deepChain));

        var receipt = reducer.BuildReceipt(elapsedMs: 12340, kicksUsed: 1, goldDamageUsd: 800);
        Assert.Equal(2, receipt.ItemizedReceipt.Count);
        Assert.Equal(300, receipt.BaseDamageUsd);        // $100 + $200
        Assert.Equal(1100, receipt.TotalDamageUsd);      // ($100 * 1.0) + ($200 * 5.0 capped)
        Assert.Equal(5.0f, receipt.ItemizedReceipt[1].Multiplier);
        Assert.Equal(21, receipt.MaxChain);
        Assert.Equal("S", receipt.Grade);                // 1100 / 800 >= 1.25

        reducer.Reset();
        Assert.Equal(0, reducer.TotalDamageUsd);
        Assert.Empty(reducer.LineItems);
    }

    [Fact]
    public void TimeTrialControllerTracksMedalsPbDeltasAndModes()
    {
        var par = new TrialParConfig(goldTimeSeconds: 15f, silverTimeSeconds: 25f, bronzeTimeSeconds: 40f, goldDamageUsd: 1500, silverDamageUsd: 900, bronzeDamageUsd: 500);
        var trial = new TimeTrialSessionController("living_room_01", TrialMode.ClearAllTargets, par);

        trial.StartRun();
        trial.CompleteCleared(elapsedSeconds: 20f, totalDamageUsd: 1400);
        Assert.Equal(ParMedal.Silver, trial.Medal);
        Assert.Equal(20f, trial.GetPersonalBestTime("living_room_01", TrialMode.ClearAllTargets));

        trial.Reset();
        Assert.Equal(TrialPhase.Ready, trial.Phase);
        trial.StartRun();
        trial.CompleteCleared(elapsedSeconds: 12f, totalDamageUsd: 1800);
        Assert.Equal(ParMedal.Gold, trial.Medal);
        Assert.Equal(-8f, trial.PersonalBestSplitDeltaSeconds);

        trial.Configure("backyard_01", TrialMode.MaxDamageIn60s, par);
        trial.StartRun();
        trial.CompleteFailed(totalDamageUsd: 1600);
        Assert.Equal(TrialPhase.Cleared, trial.Phase);
        Assert.Equal(ParMedal.Gold, trial.Medal);
        Assert.Equal(1600, trial.GetPersonalBestDamage("backyard_01", TrialMode.MaxDamageIn60s));
    }

    [Fact]
    public void AllThreeVerticalSliceRoomsLoadAndSimulateCleanly()
    {
        var rooms = RoomCatalog.GetVerticalSliceRooms();
        Assert.Equal(3, rooms.Count);

        foreach (var room in rooms)
        {
            var world = new SimulationWorld(room.Seed, room.Bounds, room.TeePosition, room.Props, room.RoundDurationSeconds);
            Assert.True(world.CaptureSnapshot().BreakableTotalCount >= 5, $"Room {room.RoomId} should have >= 5 breakable props.");
            world.ApplyKick(new KickCommand(new SimVec3(0f, 0.25f, 1f), 0.9f, SimVec3.Zero, 0, 1));
            world.StepTicks(180);
            Assert.Equal(180, world.Clock.TickCount);
            world.Reset();
            Assert.Equal(RunState.Ready, world.RunState);
            Assert.Equal(0, world.TotalCostCents);
        }
    }

    [Fact]
    public void BreakableMetalPropsInBackyardAndGarageCanBeShatteredWithSupportedKicks()
    {
        // Backyard mailbox (-2.8, 0.92, 3.2) is reachable; grill remains non-breakable rebound wall.
        var backyard = RoomCatalog.CreateBackyardFence();
        var bw = new SimulationWorld(backyard.Seed, backyard.Bounds, backyard.TeePosition, backyard.Props, backyard.RoundDurationSeconds);
        bw.ApplyKick(new KickCommand(new SimVec3(-2.8f, 0.85f, 3.0f), 0.95f, SimVec3.Zero, 0, 42));
        bw.StepTicks(90);
        var bEvents = bw.DrainEvents();
        Assert.Contains(bEvents, e => e.Type == SimEventType.KickLaunched && e.KickId == 42);
        Assert.Contains(bEvents, e => e.Type == SimEventType.PropShattered && e.PropId == "by_mailbox" && e.KickId == 42);

        // Verify grill stays intact (rebound surface).
        bw.ApplyKick(new KickCommand(new SimVec3(2.2f, 0.55f, 3.6f), 1.0f, SimVec3.Zero, 100, 43));
        bw.StepTicks(90);
        Assert.DoesNotContain(bw.DrainEvents(), e => e.Type == SimEventType.PropShattered && e.PropId == "by_patio_grill");

        // Garage paint cans (-1.3, 0.48, 3.4) and toolbox (2.05, 0.45, 3.95) are both breakable.
        var garage = RoomCatalog.CreateSuburbanGarage();
        var gw = new SimulationWorld(garage.Seed, garage.Bounds, garage.TeePosition, garage.Props, garage.RoundDurationSeconds);
        gw.ApplyKick(new KickCommand(new SimVec3(-1.3f, 0.42f, 3.2f), 0.95f, SimVec3.Zero, 0, 77));
        gw.StepTicks(90);
        Assert.Contains(gw.DrainEvents(), e => e.Type == SimEventType.PropShattered && e.PropId == "gr_paint_can_stack" && e.KickId == 77);

        gw.ApplyKick(new KickCommand(new SimVec3(2.05f, 0.4f, 3.75f), 0.95f, SimVec3.Zero, 100, 78));
        gw.StepTicks(90);
        Assert.Contains(gw.DrainEvents(), e => e.Type == SimEventType.PropShattered && e.PropId == "gr_toolbox_red" && e.KickId == 78);
    }

    [Fact]
    public void OverlappingSameMaterialBurstsEvictExactHandlesAndTrackPartialExpiration()
    {
        var solver = new DestructionSolver(maxActiveDebris: 60);
        Assert.True(solver.TryBreak("r1", "g1", "gr_mason_jar_bolts", "Jar", "glass", 2800, 1, 0, SimVec3.Zero, 10f, 12, out var b1, out var ev1));
        Assert.Empty(ev1);
        Assert.Equal(12, solver.GetActiveDebrisForMaterial("glass"));

        // Partially expire 5 shards from burst 1 before launching two more bursts.
        solver.ReleaseDebris(b1.BurstId, 5);
        Assert.Equal(7, solver.GetActiveDebrisForMaterial("glass"));

        Assert.True(solver.TryBreak("r1", "g2", "gr_windshield_spare", "Windshield", "glass", 48000, 1, 1, SimVec3.Zero, 12f, 18, out var b2, out var ev2));
        Assert.Empty(ev2);
        Assert.Equal(25, solver.GetActiveDebrisForMaterial("glass"));

        // Third glass burst requests 12 -> 25 + 12 = 37 > 36 glass cap -> must evict burst 1 cleanly.
        Assert.True(solver.TryBreak("r1", "g3", "gr_window_bank", "Window", "glass", 26000, 1, 2, SimVec3.Zero, 14f, 12, out var b3, out var ev3));
        Assert.Contains(b1.BurstId, ev3);
        Assert.Equal(30, solver.GetActiveDebrisForMaterial("glass")); // 18 + 12

        // Releasing already-evicted burst 1 must be a safe no-op.
        solver.ReleaseDebris(b1.BurstId, 7);
        Assert.Equal(30, solver.GetActiveDebrisForMaterial("glass"));

        solver.ReleaseDebris(b2.BurstId, 18);
        solver.ReleaseDebris(b3.BurstId, 12);
        Assert.Equal(0, solver.ActiveDebrisCount);
    }
}
