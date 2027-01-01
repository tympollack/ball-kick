using System;
using BallKick.SimCore.Hub;
using BallKick.SimCore.Progression;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public sealed class HubApiBridgeTests
    {
        private sealed class ThrowingTransport : IHubApiTransport
        {
            public bool IsLive => true;
            public HubSubmitResult SubmitTrialRun(HubRunSubmission submission) => throw new InvalidOperationException("socket reset");
            public HubSubmitResult SyncPlayerStats(HubStatsSyncPayload payload) => throw new InvalidOperationException("socket reset");
        }

        [Fact]
        public void HubApiService_SubmitsValidRunsAndDeduplicatesIdempotencyKey()
        {
            var transport = new OfflineMockHubApiTransport();
            var service = new HubApiService(transport);

            var run = new HubRunSubmission(
                runId: "run-001",
                userId: "user-abc",
                mode: HubRunModes.DailyEvent,
                stageId: "yard",
                damageUsd: 1850,
                propsBroken: 6,
                bestComboMultiplier: 4,
                smackTierMax: 3,
                durationMs: 42000,
                seed: 231041,
                dailyBucketKey: 20270101);

            Assert.Equal("bk:run:run-001:user-abc", run.IdempotencyKey);

            var r1 = service.SubmitRun(run, maxRoomDamageCeilingUsd: 5000);
            Assert.True(r1.Success);
            Assert.False(r1.IdempotentReplay);
            Assert.Equal(1, transport.AcceptedRuns);

            var r2 = service.SubmitRun(run, maxRoomDamageCeilingUsd: 5000);
            Assert.True(r2.Success);
            Assert.True(r2.IdempotentReplay);
            Assert.Equal(1, transport.AcceptedRuns);
            Assert.Equal(1, transport.ReplayedRuns);

            // Target Practice mode is also accepted cleanly.
            var tpRun = new HubRunSubmission("run-tp", "user-abc", HubRunModes.TargetPractice, "den", damageUsd: 0);
            Assert.True(service.SubmitRun(tpRun).Success);
        }

        [Theory]
        [InlineData(999999999, "daily_event", "den", "DAMAGE_OUT_OF_BOUNDS")]
        [InlineData(-100, "time_trial", "den", "DAMAGE_OUT_OF_BOUNDS")]
        [InlineData(100, "ranked_ladder", "den", "INVALID_MODE")]
        [InlineData(100, "daily_event", "secret_moon", "INVALID_STAGE")]
        public void HubApiService_RejectsTamperedPayloadsWithoutQueueing(
            int damageUsd, string mode, string stageId, string expectedReason)
        {
            var transport = new OfflineMockHubApiTransport { SimulateNetworkDrop = true };
            var service = new HubApiService(transport);

            var bad = new HubRunSubmission("run-bad", "user-abc", mode, stageId, damageUsd);
            var res = service.SubmitRun(bad, maxRoomDamageCeilingUsd: 5000);

            Assert.False(res.Success);
            Assert.False(res.QueuedOffline);
            Assert.Equal(expectedReason, res.RejectedReason);
            Assert.Equal(0, service.TotalQueuedCount);
            Assert.Equal(0, transport.AcceptedRuns);
            Assert.Equal(1, service.RejectedCount);
        }

        [Fact]
        public void HubApiService_EnforcesRoomCeilingAndOfflineRetryQueueFlush()
        {
            var transport = new OfflineMockHubApiTransport();
            var service = new HubApiService(transport);

            // Exceeds room catalog ceiling even though below global 25,000 cap.
            var tooHigh = new HubRunSubmission("run-ceil", "user-abc", HubRunModes.TimeTrial, "den", damageUsd: 9000);
            var rej = service.SubmitRun(tooHigh, maxRoomDamageCeilingUsd: 4000);
            Assert.False(rej.Success);
            Assert.Equal("DAMAGE_EXCEEDS_ROOM_CEILING", rej.RejectedReason);

            // Network drop queues cleanly without throwing.
            transport.SimulateNetworkDrop = true;
            var okRun = new HubRunSubmission("run-q1", "user-abc", HubRunModes.DailyEvent, "yard", damageUsd: 1200);
            var qRes = service.SubmitRun(okRun, maxRoomDamageCeilingUsd: 5000);
            Assert.False(qRes.Success);
            Assert.True(qRes.QueuedOffline);
            Assert.Equal(1, service.QueuedRunCount);

            // Flush replays cleanly when back online.
            transport.SimulateNetworkDrop = false;
            Assert.Equal(1, service.FlushRetryQueue());
            Assert.Equal(0, service.QueuedRunCount);
            Assert.Equal(1, transport.AcceptedRuns);

            // Throwing transport never crashes gameplay.
            var flaky = new HubApiService(new ThrowingTransport());
            var flakyRes = flaky.SubmitRun(okRun);
            Assert.True(flakyRes.QueuedOffline);
            Assert.Equal(1, flaky.QueuedRunCount);
        }

        [Fact]
        public void HubApiService_ValidatesStatsSyncBoundsAndQueueCap()
        {
            var transport = new OfflineMockHubApiTransport { SimulateNetworkDrop = true };
            var service = new HubApiService(transport);

            var badLevel = new HubStatsSyncPayload("user-abc", "Kicker", kickerXp: 0, kickerLevel: KickerSkillProgression.SRankLevel + 1);
            var badRes = service.SyncStats(badLevel);
            Assert.False(badRes.Success);
            Assert.Equal("LEVEL_OUT_OF_BOUNDS", badRes.RejectedReason);

            var resetPayload = new HubStatsSyncPayload("user-abc", "Kicker", kickerXp: 0, kickerLevel: 1, resetXp: true, kicksDelta: 5);
            Assert.True(service.SyncStats(resetPayload).QueuedOffline);

            // Bounded run queue caps at MaxQueuedRuns.
            for (int i = 0; i < HubApiService.MaxQueuedRuns + 5; i++)
            {
                service.SubmitRun(new HubRunSubmission($"run-{i}", "user-abc", HubRunModes.OpenPlay, "den", damageUsd: 100));
            }
            Assert.Equal(HubApiService.MaxQueuedRuns, service.QueuedRunCount);
        }
    }
}
