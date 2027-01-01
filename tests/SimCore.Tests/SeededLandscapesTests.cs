using BallKick.SimCore.AI;
using BallKick.SimCore.Config;
using BallKick.SimCore.DevTriggers;
using BallKick.SimCore.Landscapes;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class SeededLandscapesTests
{
    [Fact]
    public void StructureHealthScalesClampsAndAwardsFinalStrawOnce()
    {
        var hp = new StructureHealthResolver(baseMaxHpInt: 100, sceneHpScalePct: 150, wobbleThresholdPct: 30, minChipDamageInt: 5, finalStrawBonusMultiplierInt: 2);
        Assert.Equal(150, hp.MaxHpInt);

        // minChipDamageInt floor
        var chip = hp.ApplyDamage("p1", 1, isStarterBall: false);
        Assert.Equal(5, chip.DamageAppliedInt);
        Assert.Equal(145, chip.RemainingHpInt);

        // Heavy damage leads demolition & triggers wobble threshold (<= 30% -> <= 45)
        var heavy = hp.ApplyDamage("p1", 110, isStarterBall: false);
        Assert.Equal(35, heavy.RemainingHpInt);
        Assert.True(heavy.IsWobbling);

        // Starter-ball finishing blow wins Final Straw bonus once!
        var finish = hp.ApplyDamage("p2", 999, isStarterBall: true);
        Assert.True(finish.IsCollapsed);
        Assert.True(finish.IsFinalStraw);
        Assert.Equal("p2", finish.FinalStrawPlayerId);
        Assert.Equal("p1", finish.DemolitionLeadPlayerId);
        Assert.Equal(2, finish.BonusMultiplierAppliedInt);

        var post = hp.ApplyDamage("p3", 50, isStarterBall: true);
        Assert.False(post.IsFinalStraw);
        Assert.Equal(0, post.DamageAppliedInt);
    }

    [Fact]
    public void LandscapeWindowRotatesStagesDeterministicallyAndResetsShinGuards()
    {
        var guards = new ShinGuardTracker();
        var win = new LandscapeWindowController(warningThresholdSecondsInt: 30, shinGuards: guards);
        string firstWindow = win.WindowId;
        guards.EscalateAfterKneeHit(firstWindow, "mom_den");
        Assert.Equal(ShinGuardLevel.CardboardOne, guards.GetLevel(firstWindow, "mom_den"));

        win.IsPaused = true;
        int tBefore = win.RemainingSecondsInt;
        win.AdvanceMs(5000);
        Assert.Equal(tBefore, win.RemainingSecondsInt);

        win.IsPaused = false;
        win.CloseWindowNow();
        Assert.Equal(ShinGuardLevel.None, guards.GetLevel(firstWindow, "mom_den"));
        Assert.Equal("yard", win.CurrentStage.StageId);
        Assert.Equal(1, win.RotationsCount);
    }

    [Fact]
    public void RoomPresenceBridgeCapsVisibleBallsToMaxAndFallsBackToGhosts()
    {
        var bridge = new RoomPresenceBridge(maxVisibleBalls: 24);
        bridge.JoinSharedRoom("den_104729_0");

        for (int i = 0; i < 40; i++)
        {
            bridge.RecordGhostOrLiveEntry($"p_{i}", isLive: true, isFriend: i == 39, recentDamageInt: i * 10, new GhostCheckpoint(10, i * 10, 50, 200, "soccer", i * 10));
        }

        var visible = bridge.GetVisibleBalls();
        Assert.Equal(24, visible.Count);
        Assert.Equal("p_39", visible[0].PlayerId); // friend prioritized!

        bridge.SimulateDisconnectFallback();
        Assert.Equal(0, bridge.LiveCount);
        Assert.Equal(40, bridge.TotalEntrants); // gracefully stays as ghosts
    }

    [Fact]
    public void RoomTriggerBusExecutesCommandsAndMarksTuningDirty()
    {
        var cfg = new ConfigRegistry();
        var bus = new RoomTriggerBus(cfg);
        int fired = 0;
        bus.Register(RoomTriggerCommand.SetHpToOne, _ => fired += 1);

        Assert.False(cfg.IsTuningDirty);
        Assert.True(bus.Fire(RoomTriggerCommand.SetHpToOne, "test", 1700000000));
        Assert.Equal(1, fired);
        Assert.True(cfg.IsTuningDirty);
        Assert.Single(bus.Log);
    }
}
