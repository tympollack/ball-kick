using BallKick.SimCore.AI;
using BallKick.SimCore.Math;
using Xunit;

namespace BallKick.SimCore.Tests;

public sealed class AuthorityChaseTests
{
    [Fact]
    public void ChaseFsmProgressesThroughWarnChaseStaggerShinGuardAndRecover()
    {
        var profile = AuthorityProfile.ForRoomTheme("living_room");
        var fsm = new AuthorityChaseFSM(profile, new SimVec3(2.8f, 0f, 5.2f));
        var playerPos = new SimVec3(0f, 0f, 1.0f);

        // NaN / negative / zero dt guards do not corrupt state.
        fsm.Step(float.NaN, playerPos);
        fsm.Step(-1f, playerPos);
        fsm.Step(0f, playerPos);
        Assert.Equal(AuthorityState.Patrol, fsm.State);

        fsm.AddHeat(60, chaosEnabled: true);
        Assert.Equal(AuthorityState.Warn, fsm.State);

        // Advance past windup into Chase.
        for (int i = 0; i < 16; i++) fsm.Step(0.1f, playerPos, chaosEnabled: true);
        Assert.Equal(AuthorityState.Chase, fsm.State);

        // Land unguarded knee shot.
        Assert.True(fsm.TryHitKnees("soccer", kickerPlayerId: "local_player"));
        Assert.Equal(AuthorityState.KneeGrabStagger, fsm.State);
        Assert.Equal("OOH, MY KNEE!", fsm.LastPopup);

        // Advance past stagger -> Recover equips cardboard shin guard!
        for (int i = 0; i < 95; i++) fsm.Step(0.1f, playerPos, chaosEnabled: true);
        Assert.Equal(ShinGuardLevel.CardboardOne, fsm.ShinGuards.GetLevel(fsm.ActiveWindowId, profile.AuthorityId));

        // Recover -> Patrol.
        for (int i = 0; i < 20; i++) fsm.Step(0.1f, playerPos, chaosEnabled: true);
        Assert.Equal(AuthorityState.Patrol, fsm.State);
    }

    [Fact]
    public void CalmModeSuppressesChaseAndRunsPapGentleTossBack()
    {
        var pap = AuthorityProfile.ForRoomTheme("backyard");
        var fsm = new AuthorityChaseFSM(pap, new SimVec3(2f, 0f, 5f));

        fsm.AddHeat(100, chaosEnabled: false);
        Assert.Equal(AuthorityState.Patrol, fsm.State);
        Assert.True(fsm.IsPapCalmTossBack(chaosEnabled: false));
    }

    [Fact]
    public void ShinGuardDeflectsLightShotsCracksOnHeavyAndAwardsSquadBailout()
    {
        var profile = AuthorityProfile.ForRoomTheme("garage");
        var fsm = new AuthorityChaseFSM(profile, new SimVec3(2f, 0f, 5f));
        fsm.TargetPlayerId = "buddy_p2";
        fsm.ShinGuards.EscalateAfterKneeHit(fsm.ActiveWindowId, profile.AuthorityId); // CardboardOne

        fsm.AddHeat(80, chaosEnabled: true);
        for (int i = 0; i < 15; i++) fsm.Step(0.1f, new SimVec3(0f, 0f, 2f), chaosEnabled: true);
        Assert.Equal(AuthorityState.Chase, fsm.State);

        // Soccer ball bounces off cardboard!
        Assert.False(fsm.TryHitKnees("soccer", kickerPlayerId: "local_player"));
        Assert.Equal("CARDBOARD!", fsm.LastPopup);

        // Heavy ball cracks straight through AND triggers squad_bailout for distinct kicker!
        Assert.True(fsm.TryHitKnees("heavy", kickerPlayerId: "local_player"));
        Assert.Equal(AuthorityState.KneeGrabStagger, fsm.State);
        Assert.Equal(ShinGuardLevel.None, fsm.ShinGuards.GetLevel(fsm.ActiveWindowId, profile.AuthorityId));
        Assert.Equal(1, fsm.BailoutsEarned);
    }

    [Fact]
    public void DoubleBankBouncyExtendsStaggerAndCoverDrainsHeatToPatrol()
    {
        var profile = AuthorityProfile.ForRoomTheme("living_room");
        var fsm = new AuthorityChaseFSM(profile, new SimVec3(2f, 0f, 5f));
        fsm.AddHeat(80, chaosEnabled: true);
        for (int i = 0; i < 16; i++) fsm.Step(0.1f, new SimVec3(0f, 0f, 2f), chaosEnabled: true);
        Assert.True(fsm.TryHitKnees("bouncy", doubleBankBonus: true));
        Assert.Equal(12500, fsm.StateTimerMs);

        // Test cover cool-off drain from 100 -> 0.
        var coverFsm = new AuthorityChaseFSM(profile, new SimVec3(2f, 0f, 5f));
        coverFsm.AddHeat(100, chaosEnabled: true);
        coverFsm.IsHiddenBehindCover = true;
        for (int i = 0; i < 40; i++) coverFsm.Step(0.1f, new SimVec3(0f, 0f, 1f), chaosEnabled: true);
        Assert.Equal(0, coverFsm.HeatPct);
        Assert.Equal(AuthorityState.Patrol, coverFsm.State);
    }
}
