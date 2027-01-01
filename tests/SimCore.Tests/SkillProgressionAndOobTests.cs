using BallKick.SimCore.Commands;
using BallKick.SimCore.Levels;
using BallKick.SimCore.Math;
using BallKick.SimCore.Progression;
using BallKick.SimCore.Random;
using BallKick.SimCore.Simulation;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public sealed class SkillProgressionAndOobTests
    {
        [Fact]
        public void SkillProgression_CapsPowerScalesAccuracyAndHitboxToSRank()
        {
            var skill = new KickerSkillProgression();
            Assert.Equal(1, skill.Level);
            Assert.Equal(68, skill.MaxPowerPct);
            Assert.Equal(62, skill.AccuracyPct);
            Assert.Equal(75, skill.HitboxScalePct);
            Assert.False(skill.IsSRank);

            Assert.Equal(100, KickerSkillProgression.ProficientLevel);
            Assert.Equal(125, KickerSkillProgression.SRankLevel);

            skill.SetLevelDirect(KickerSkillProgression.ProficientLevel);
            Assert.Equal(100, skill.MaxPowerPct);
            Assert.Equal(98, skill.AccuracyPct);
            Assert.Equal(100, skill.HitboxScalePct);
            Assert.True(skill.IsPro);
            Assert.False(skill.IsSRank);
            Assert.Equal("P", skill.RankCode);

            skill.SetLevelDirect(KickerSkillProgression.SRankLevel);
            Assert.Equal(110, skill.MaxPowerPct);
            Assert.Equal(100, skill.AccuracyPct);
            Assert.Equal(118, skill.HitboxScalePct);
            Assert.True(skill.IsSRank);
            Assert.Equal("S", skill.RankCode);

            // Reset experience drops cleanly back to Lv 1 / 0 XP.
            skill.Reset();
            Assert.Equal(1, skill.Level);
            Assert.Equal(0, skill.TotalXp);
            Assert.Equal(68, skill.MaxPowerPct);
            Assert.False(skill.IsPro);

            // S-Rank requires substantially more XP than Lv 100 Pro.
            int profXp = KickerSkillProgression.XpRequiredForLevel(KickerSkillProgression.ProficientLevel);
            int sRankXp = KickerSkillProgression.XpRequiredForLevel(KickerSkillProgression.SRankLevel);
            Assert.True(sRankXp > profXp * 5);
        }

        [Fact]
        public void SkillProgression_RookieFullPowerHasShankSpreadWhileSRankIsExact()
        {
            var cmd = new KickCommand(new SimVec3(0f, 0.25f, 1f), 1.0f, SimVec3.Zero, 1, 1);
            var rookie = new KickerSkillProgression();
            var rng = new DeterministicRng(1337);
            float maxObservedYaw = 0f;
            for (int i = 0; i < 40; i++)
            {
                var r = rookie.ApplyToKick(cmd, rng);
                Assert.True(r.AdjustedCommand.Charge01 <= 0.69f);
                if (System.Math.Abs(r.ShankAngleDeg) > maxObservedYaw)
                    maxObservedYaw = System.Math.Abs(r.ShankAngleDeg);
            }
            Assert.True(maxObservedYaw > 8f);

            var legend = new KickerSkillProgression();
            legend.SetLevelDirect(KickerSkillProgression.SRankLevel);
            var sRes = legend.ApplyToKick(cmd, new DeterministicRng(1337));
            Assert.Equal(0f, sRes.ShankAngleDeg);
            Assert.False(sRes.WasShanked);
            Assert.Equal(1.10f, legend.OvercapVelocityMultiplier, 3);
        }

        [Fact]
        public void BackyardFence_SoaringKickTriggers10SecReturnToTee()
        {
            var room = RoomCatalog.CreateBackyardFence();
            var world = new SimulationWorld(room.Seed, room.Bounds, room.TeePosition, room.Props, room.RoundDurationSeconds)
            {
                IsOpenFenceArena = true,
                FenceTopHeightMeters = 2.20f,
                IsEndlessMode = true
            };

            // Aim high and hard over the 2.2m back fence.
            var cmd = new KickCommand(new SimVec3(0f, 0.52f, 1f), 1.0f, SimVec3.Zero, 1, 1);
            Assert.True(world.ApplyKick(cmd));

            bool sawOob = false;
            bool sawReturn = false;
            for (int i = 0; i < 900; i++) // up to 15s at 60 Hz
            {
                world.StepTicks(1);
                foreach (var ev in world.DrainEvents())
                {
                    if (ev.Type == SimEventType.BallOutOfBounds)
                    {
                        sawOob = true;
                        Assert.Contains("FENCE", world.OutOfBoundsReason);
                        Assert.InRange(world.OutOfBoundsReturnRemainingSec, 9.5f, 10.0f);
                    }
                    if (ev.Type == SimEventType.BallReturnedFromOob)
                    {
                        sawReturn = true;
                    }
                }
                if (sawReturn) break;
            }

            Assert.True(sawOob);
            Assert.True(sawReturn);
            Assert.False(world.IsBallOutOfBounds);
        }

        [Fact]
        public void LivingRoomWindow_ShattersThenExitsOutTheWindowWith10SecReturn()
        {
            var room = RoomCatalog.CreateLivingRoom();
            var world = new SimulationWorld(room.Seed, room.Bounds, new SimVec3(0f, 1.9f, 5.2f), System.Array.Empty<PropDefinition>(), 60f)
            {
                HasBreakableWindow = true,
                WindowHalfWidthMeters = 2.15f,
                WindowMinYMeters = 1.45f,
                WindowMaxYMeters = 3.25f,
                IsEndlessMode = true
            };

            // Aim straight through the elevated back-wall picture window.
            var cmd = new KickCommand(new SimVec3(0f, 0.05f, 1f), 1.0f, SimVec3.Zero, 1, 1);
            Assert.True(world.ApplyKick(cmd));

            bool shattered = false;
            bool sawOob = false;
            bool returned = false;
            for (int i = 0; i < 900; i++)
            {
                world.StepTicks(1);
                foreach (var ev in world.DrainEvents())
                {
                    if (ev.Type == SimEventType.WindowShattered) shattered = true;
                    if (ev.Type == SimEventType.BallOutOfBounds)
                    {
                        sawOob = true;
                        Assert.Contains("WINDOW", world.OutOfBoundsReason);
                    }
                    if (ev.Type == SimEventType.BallReturnedFromOob) returned = true;
                }
                if (returned) break;
            }

            Assert.True(shattered);
            Assert.True(world.WindowShattered);
            Assert.True(sawOob);
            Assert.True(returned);
        }

        [Fact]
        public void OutOfBoundsBall_StopsInFlightClearsEligibilityAndReturnsAfterTimeout()
        {
            var room = RoomCatalog.CreateBackyardFence();
            var world = new SimulationWorld(room.Seed, room.Bounds, room.TeePosition, room.Props, roundDurationSeconds: 6f)
            {
                IsOpenFenceArena = true,
                FenceTopHeightMeters = 2.20f,
                IsEndlessMode = false
            };

            Assert.True(world.ApplyKick(new KickCommand(new SimVec3(0f, 0.52f, 1f), 1.0f, SimVec3.Zero, 1, 1)));
            // Advance until ball exits over the fence.
            for (int i = 0; i < 180 && !world.IsBallOutOfBounds; i++) world.StepTicks(1);
            Assert.True(world.IsBallOutOfBounds);
            Assert.False(world.Ball.IsInFlight);
            Assert.Equal(0, world.GetEligibilitySnapshot().HeightCm);
            Assert.False(world.GetEligibilitySnapshot().HasPriorSetupKick);

            // Let timed round expire during retrieval -> ball MUST still return after 10s!
            bool sawLost = false;
            bool sawReturned = false;
            for (int i = 0; i < 900; i++)
            {
                world.StepTicks(1);
                foreach (var ev in world.DrainEvents())
                {
                    if (ev.Type == SimEventType.RunLost) sawLost = true;
                    if (ev.Type == SimEventType.BallReturnedFromOob) sawReturned = true;
                }
                if (sawReturned) break;
            }
            Assert.True(sawLost);
            Assert.True(sawReturned);
            Assert.False(world.IsBallOutOfBounds);
        }
    }
}
