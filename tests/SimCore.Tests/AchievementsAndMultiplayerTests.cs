using System.Linq;
using BallKick.SimCore.Achievements;
using BallKick.SimCore.Landscapes;
using BallKick.SimCore.Math;
using BallKick.SimCore.Multiplayer;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public sealed class AchievementsAndMultiplayerTests
    {
        [Fact]
        public void Achievements_DefaultCatalogMatchesCanonicalRules()
        {
            var catalog = BallKickAchievementCatalog.CreateDefault();
            Assert.Equal(12, catalog.Count);
            Assert.All(catalog, def =>
            {
                Assert.StartsWith("ballkick:", def.Id);
                Assert.False(def.AllowClientUnlock);
                Assert.True(def.Points > 0);
            });
        }

        [Fact]
        public void Achievements_UnlocksOnceAndSuppressesDirtyTuningRuns()
        {
            var eval = new AchievementEvaluator();

            // Dirty tuning run emits zero unlocks.
            var dirty = eval.RecordMetric("propsBroken", 5, isCumulativeDelta: true, isTuningDirty: true, utcMs: 100);
            Assert.Empty(dirty);
            Assert.Equal(0, eval.PendingSyncCount);

            // Clean run unlocks first_break once and queues idempotent payload.
            var first = eval.RecordMetric("propsBroken", 1, isCumulativeDelta: true, isTuningDirty: false, utcMs: 200, playerId: "p1");
            Assert.Single(first);
            Assert.Equal("ballkick:first_break", first[0].AchievementId);
            Assert.Equal("p1:ballkick:first_break", first[0].IdempotencyKey);
            Assert.Equal(1, eval.PendingSyncCount);

            // Subsequent breaks do not double-unlock or double-queue.
            var second = eval.RecordMetric("propsBroken", 3, isCumulativeDelta: true, isTuningDirty: false, utcMs: 300, playerId: "p1");
            Assert.Empty(second);
            Assert.Equal(1, eval.PendingSyncCount);

            // Ack clears pending queue.
            eval.AcknowledgeSynced(new[] { "ballkick:first_break" });
            Assert.Equal(0, eval.PendingSyncCount);
            Assert.True(eval.IsUnlocked("ballkick:first_break"));
        }

        [Fact]
        public void Achievements_ThresholdAndStepCumulativeMilestonesWork()
        {
            var eval = new AchievementEvaluator();
            Assert.Empty(eval.RecordMetric("runDamageUsd", 2499, isCumulativeDelta: false, isTuningDirty: false, utcMs: 10));
            var hh = eval.RecordMetric("runDamageUsd", 2500, isCumulativeDelta: false, isTuningDirty: false, utcMs: 20);
            Assert.Single(hh);
            Assert.Equal("ballkick:heavy_hitter", hh[0].AchievementId);

            Assert.Empty(eval.RecordMetric("lifetimeSteps", 999, isCumulativeDelta: true, isTuningDirty: false, utcMs: 30));
            var walk = eval.RecordMetric("lifetimeSteps", 1, isCumulativeDelta: true, isTuningDirty: false, utcMs: 40);
            Assert.Single(walk);
            Assert.Equal("ballkick:step_walker_1k", walk[0].AchievementId);
            Assert.Equal("ballkick:step_runner_10k", eval.FindNextMilestone("phygital_steps")?.Id);
        }

        [Fact]
        public void Multiplayer_TwoClientsSharePresenceAndDeduplicatedStructureDamage()
        {
            var hub = new LoopbackSharedRoomHub();
            var sharedHp = new StructureHealthResolver(baseMaxHpInt: 1000, sceneHpScalePct: 100, wobbleThresholdPct: 25);

            var clientA = new SharedRoomSessionController("alice", "Alice", new RoomPresenceBridge(24), hub.CreateClient());
            var clientB = new SharedRoomSessionController("bob", "Bob", new RoomPresenceBridge(24), hub.CreateClient());

            clientA.JoinRoom("20261231_den");
            clientB.JoinRoom("20261231_den");

            clientA.PublishPresenceIfDue(1000, new SimVec3(1f, 0f, 0f), new SimVec3(1f, 0.5f, 2f), true, 120, "eight_ball", isTuningDirty: false, force: true);
            clientA.PublishSharedDamage(1050, 300, 300, new SimVec3(1f, 0.5f, 2f), "eight_ball", isTuningDirty: false);
            // Dirty damage must NEVER be broadcast.
            clientA.PublishSharedDamage(1060, 500, 800, new SimVec3(1f, 0.5f, 2f), "eight_ball", isTuningDirty: true);

            int applied = clientB.Tick(1100, sharedHp);
            Assert.Equal(300, applied);
            Assert.Equal(700, sharedHp.CurrentHpInt);
            Assert.Single(clientB.RemotePeers);
            var seenAlice = clientB.GetVisibleRemotePeers().Single();
            Assert.Equal("alice", seenAlice.ClientId);
            Assert.True(seenAlice.IsLive);
            Assert.Equal("eight_ball", seenAlice.SkinId);

            // Disconnect downgrades Alice from live to ghost without blocking Bob.
            clientA.LeaveRoom(1200);
            clientB.Tick(1250, sharedHp);
            Assert.False(clientB.RemotePeers.Single().IsLive);
        }

        [Fact]
        public void Multiplayer_SilentPeerTimesOutToGhost()
        {
            var hub = new LoopbackSharedRoomHub();
            var alice = new SharedRoomSessionController("alice", "Alice", new RoomPresenceBridge(24), hub.CreateClient());
            var bob = new SharedRoomSessionController("bob", "Bob", new RoomPresenceBridge(24), hub.CreateClient())
            {
                StalePeerTimeoutMs = 1500
            };

            alice.JoinRoom("w1");
            bob.JoinRoom("w1");
            alice.PublishPresenceIfDue(100, SimVec3.Zero, SimVec3.Zero, false, 0, "classic_soccer", false, force: true);

            bob.Tick(200);
            Assert.True(bob.RemotePeers.Single().IsLive);

            bob.Tick(2000);
            Assert.False(bob.RemotePeers.Single().IsLive);
        }
    }
}
