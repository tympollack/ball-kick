using BallKick.SimCore.Math;
using BallKick.SimCore.Steps;
using BallKick.SimCore.World;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public sealed class WorldFfaSandboxTests
    {
        [Fact]
        public void ChunkStreamer_IsDeterministicAndKeepsFlat3x3RingAcross20Chunks()
        {
            var s1 = new SuburbanChunkStreamer(worldSeed: 90210, chunkSizeMeters: 16f, ringRadius: 1);
            var s2 = new SuburbanChunkStreamer(worldSeed: 90210, chunkSizeMeters: 16f, ringRadius: 1);

            var c1 = s1.GetOrLoadChunk(new ChunkCoord(3, -2));
            var c2 = s2.GetOrLoadChunk(new ChunkCoord(3, -2));

            Assert.Equal(c1.DerivedSeed, c2.DerivedSeed);
            Assert.Equal(c1.Props.Count, c2.Props.Count);
            for (int i = 0; i < c1.Props.Count; i++)
            {
                Assert.Equal(c1.Props[i].PropKey, c2.Props[i].PropKey);
                Assert.Equal(c1.Props[i].ArchetypeId, c2.Props[i].ArchetypeId);
                Assert.Equal(c1.Props[i].WorldPosition.X, c2.Props[i].WorldPosition.X, 4);
                Assert.Equal(c1.Props[i].WorldPosition.Z, c2.Props[i].WorldPosition.Z, 4);
            }

            // Walk across 20 chunks along +X; active ring must remain strictly 3x3 = 9 chunks.
            for (int cx = 0; cx < 20; cx++)
            {
                s1.UpdateCenter(new SimVec3(cx * 16f + 8f, 0f, 8f));
                Assert.Equal(9, s1.ActiveChunkCount);
            }
            Assert.True(s1.TotalEvictions >= 50);
        }

        [Fact]
        public void WorldDeltaStore_IsSparseAndRestoresExpiredPropsLazily()
        {
            var store = new WorldDeltaStore(defaultRepairSec: 3600);
            Assert.Equal(0, store.TotalStoredRows);
            Assert.Equal(0, store.StoredChunkCount);

            // Reading unvisited chunk writes zero rows.
            Assert.Empty(store.ReadChunkDeltas("5:5", nowUnixSec: 1000));
            Assert.Equal(0, store.TotalStoredRows);

            // Record one broken prop.
            store.RecordPropDelta("5:5", "5:5:p0", damageUsd: 120, isDestroyed: true, surfaceState: "breach_hole", nowUnixSec: 1000);
            Assert.Equal(1, store.TotalStoredRows);
            Assert.True(store.IsPropDestroyed("5:5", "5:5:p0", nowUnixSec: 4599));

            // Once repair timer elapses, lazy evaluation restores the prop and prunes the row.
            Assert.False(store.IsPropDestroyed("5:5", "5:5:p0", nowUnixSec: 4600));
            Assert.Equal(0, store.TotalStoredRows);
            Assert.Equal(0, store.StoredChunkCount);
        }

        [Fact]
        public void WorldFfaRules_ConsumesStepsByDistanceAndKeepsKickAndHomeFreeAtZero()
        {
            var ledger = new StepBudgetLedger(StepLedgerConfig.Default, initialBucketKey: 20270101);
            ledger.GrantBonusSteps(5);
            var rules = new WorldFfaRulesController(cmPerStep: 100); // 1m per step

            var move1 = rules.TryConsumeWalkDistance(ledger, 3.0f);
            Assert.True(move1.Allowed);
            Assert.Equal(3, move1.StepsConsumed);
            Assert.Equal(2, move1.StepsRemaining);

            // Walk 4m with only 2 steps left -> consumes remaining 2 cleanly, activates zero-step fallback.
            var move2 = rules.TryConsumeWalkDistance(ledger, 4.0f);
            Assert.Equal(2, move2.StepsConsumed);
            Assert.Equal(0, move2.StepsRemaining);
            Assert.True(move2.OutOfStepsFallbackActive);
            Assert.True(rules.CanKickForFree);
            Assert.True(rules.CanTeleportHomeRangeForFree);
            Assert.Contains("free", move2.StatusLabel);

            // Subsequent walk at 0 steps is gracefully blocked without throwing or soft-locking.
            var move3 = rules.TryConsumeWalkDistance(ledger, 1.0f);
            Assert.False(move3.Allowed);
            Assert.True(move3.OutOfStepsFallbackActive);
        }

        [Fact]
        public void NeighborhoodGrumble_EscalatesRespectsHardCapAndDecaysToTierZero()
        {
            var grumble = new NeighborhoodGrumbleSystem(calmDecayPerSec: 10f, hedgeDecayMultiplier: 2.5f);
            Assert.Equal(0, grumble.CurrentTierIndex);
            Assert.Equal("Quiet Block", grumble.CurrentTierLabel);

            grumble.AddNoise(95);
            Assert.Equal(4, grumble.CurrentTierIndex);
            Assert.Equal("Block Lockdown", grumble.CurrentTierLabel);

            int spawned = 0;
            for (int i = 0; i < 12; i++)
            {
                if (grumble.TryReserveEntitySpawn()) spawned++;
            }
            Assert.Equal(NeighborhoodGrumbleSystem.HardMaxActiveEntities, spawned);

            // Hide behind hedge -> decays rapidly back to Tier 0 with active entity cap clamped to 0.
            for (int i = 0; i < 6; i++)
            {
                grumble.Step(1.0f, isHiddenBehindHedge: true);
            }
            Assert.Equal(0, grumble.CurrentTierIndex);
            Assert.Equal(0, grumble.MeterPct);
            Assert.Equal(0, grumble.ActiveEntityCount);
        }
    }
}
