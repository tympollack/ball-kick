using System;
using System.Collections.Generic;
using BallKick.SimCore.Broadcast;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public class CastReelsBroadcastTests
    {
        [Fact]
        public void RingBuffer_Handles10000Ticks_WithNegligibleHeapAllocationAndChronologicalWrap()
        {
            var ring = new KickTelemetryRingBuffer(capacity: 18_000, sampleRateHz: 20);

            // Warm up JIT once.
            ring.RecordQuantized(0, 0, 1, 1.25f, 0.5f, -2.0f, 3.0f, 4.0f, -1.5f, 100, 0, TelemetrySampleEventType.Kick);
            ring.Clear();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10_000; i++)
            {
                ring.RecordQuantized(
                    i,
                    i * 50,
                    i / 40,
                    (i % 20) * 0.5f,
                    1.0f,
                    -(i % 15) * 0.4f,
                    6.0f,
                    2.5f,
                    -3.0f,
                    (i % 10 == 0) ? 500 : 0,
                    (byte)(i % 6),
                    (i % 25 == 0) ? TelemetrySampleEventType.Explosion : TelemetrySampleEventType.Bounce);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(10_000, ring.Count);
            Assert.True(allocated < 1024, $"Expected near-zero allocation on 10,000 ticks, got {allocated} bytes.");

            // Test cyclic wrap-around on a small buffer.
            var small = new KickTelemetryRingBuffer(capacity: 4);
            for (int i = 0; i < 7; i++)
            {
                small.RecordRaw(i, i * 50, 1, i * 10, 0, 0, 0, 0, 0, 100, 0, TelemetrySampleEventType.Kick);
            }
            Assert.Equal(4, small.Count);
            Assert.Equal(3, small.GetChronological(0).TickIndex);
            Assert.Equal(6, small.GetChronological(3).TickIndex);
        }

        [Fact]
        public void ReplayDeltaPacker_RoundTrips60sChaoticClipUnder120Kb_AndOutboxDrainsOnReconnect()
        {
            var ring = new KickTelemetryRingBuffer();
            const int sampleCount = 60 * 20; // 60 seconds @ 20Hz = 1,200 samples
            int expectedDamage = 0;

            for (int i = 0; i < sampleCount; i++)
            {
                int dmg = (i % 12 == 0) ? 12_500 : 0;
                expectedDamage += dmg;
                ring.RecordRaw(
                    tickIndex: i,
                    timeMs: i * 50,
                    kickId: i / 60,
                    posXMm: (i * 120) % 9_000,
                    posYMm: 500 + ((i * 80) % 3_000),
                    posZMm: -((i * 150) % 10_000),
                    velXCmS: 450 - (i % 300),
                    velYCmS: 120 + (i % 200),
                    velZCmS: -600 + (i % 250),
                    damageDeltaUsdCents: dmg,
                    bounceIndex: (byte)(i % 8),
                    eventType: (i % 12 == 0) ? TelemetrySampleEventType.Explosion : TelemetrySampleEventType.Bounce);
            }

            PackedReplayBundle packed = ReplayDeltaPacker.Pack("match-chaotic-01", ring);
            Assert.True(packed.ByteLength < ReplayDeltaPacker.MaxClipBytes, $"Replay too large: {packed.ByteLength} bytes");
            Assert.Equal(sampleCount, packed.SampleCount);
            Assert.Equal(expectedDamage, packed.TotalDamageUsdCents);

            UnpackedReplayClip unpacked = ReplayDeltaPacker.Unpack(packed.CompressedPayload);
            Assert.Equal("match-chaotic-01", unpacked.MatchId);
            Assert.Equal(sampleCount, unpacked.Samples.Count);
            Assert.Equal(expectedDamage, unpacked.TotalDamageUsdCents);
            Assert.Equal(ring.GetChronological(0).BallPosXMm, unpacked.Samples[0].BallPosXMm);
            Assert.Equal(ring.GetChronological(sampleCount - 1).EventType, unpacked.Samples[sampleCount - 1].EventType);

            var outbox = new TelemetryOutbox(maxQueued: 2);
            outbox.Enqueue(packed);
            outbox.Enqueue(packed);
            outbox.Enqueue(packed); // Drops oldest once full.
            Assert.Equal(2, outbox.PendingCount);
            Assert.Equal(1, outbox.DroppedCount);

            bool online = false;
            Assert.Equal(0, outbox.Drain(_ => online));
            Assert.Equal(2, outbox.PendingCount);

            online = true;
            Assert.Equal(2, outbox.Drain(_ => online));
            Assert.Equal(0, outbox.PendingCount);
        }

        [Fact]
        public void DramaDirector_EnforcesDurationBounds_4sCooldown_Top3SlowMo_AndRecapWatermark()
        {
            var samples = new List<KickTelemetrySample>();
            for (int i = 0; i < 120; i++)
            {
                bool isPeak = i == 25 || i == 60 || i == 90;
                samples.Add(new KickTelemetrySample(
                    i,
                    i * 500,
                    i / 10,
                    i * 100,
                    1000,
                    0,
                    500,
                    200,
                    0,
                    isPeak ? 75_000 : 500,
                    isPeak ? (byte)6 : (byte)1,
                    isPeak ? TelemetrySampleEventType.Explosion : TelemetrySampleEventType.Bounce));
            }

            var director = new BallKickDramaDirector();
            DirectorTimeline timeline = director.BuildTimeline("match-42", samples, requestedDurationMs: 90_000);

            Assert.InRange(timeline.TargetDurationMs, BallKickDramaDirector.MinReelDurationMs, BallKickDramaDirector.MaxReelDurationMs);
            Assert.Equal(1080, timeline.AspectWidth);
            Assert.Equal(1920, timeline.AspectHeight);
            Assert.Equal("https://hub.sunshade.icu/recap/match-42", timeline.WatermarkUrl);

            int slowMoCount = 0;
            for (int i = 0; i < timeline.Cuts.Count; i++)
            {
                DirectorCameraCut cut = timeline.Cuts[i];
                Assert.True(cut.OutputEndMs - cut.OutputStartMs >= BallKickDramaDirector.MinCameraCutCooldownMs);
                if (cut.PlaybackRatePct == BallKickDramaDirector.SlowMoRatePct) slowMoCount++;
            }
            Assert.Equal(BallKickDramaDirector.TopPeakSlowMoCount, slowMoCount);
            Assert.Equal(DirectorCameraTrackMode.OutroRecapCard, timeline.Cuts[timeline.Cuts.Count - 1].Mode);
        }

        [Fact]
        public void DramaDirector_Short15sCapture_NeverOverrunsRecordedTimestamps()
        {
            var samples = new List<KickTelemetrySample>();
            const int sampleCount = 15 * 20; // 15s @ 20Hz -> 0..14,950 ms
            for (int i = 0; i < sampleCount; i++)
            {
                bool isPeak = i == 40 || i == 150 || i == 260;
                samples.Add(new KickTelemetrySample(
                    i,
                    i * 50,
                    1,
                    i * 10,
                    500,
                    0,
                    300,
                    0,
                    0,
                    isPeak ? 25_000 : 100,
                    isPeak ? (byte)4 : (byte)1,
                    isPeak ? TelemetrySampleEventType.Explosion : TelemetrySampleEventType.Bounce));
            }

            int minTime = samples[0].TimeMs;
            int maxTime = samples[samples.Count - 1].TimeMs;
            DirectorTimeline timeline = new BallKickDramaDirector().BuildTimeline("short-15s", samples);

            Assert.Equal(BallKickDramaDirector.DefaultTargetDurationMs, timeline.TargetDurationMs);
            for (int i = 0; i < timeline.Cuts.Count; i++)
            {
                DirectorCameraCut cut = timeline.Cuts[i];
                Assert.True(cut.SourceStartMs >= minTime, $"Cut {i} starts before recording: {cut.SourceStartMs} < {minTime}");
                Assert.True(cut.SourceEndMs <= maxTime, $"Cut {i} overruns recording: {cut.SourceEndMs} > {maxTime}");
                Assert.True(cut.SourceEndMs >= cut.SourceStartMs);
            }
        }

        [Fact]
        public void DailyChallengeSeedBridge_ProducesIdenticalLayoutAcrossClients_AndEvaluatesTitles()
        {
            ulong seedA = DailyChallengeSeedBridge.ComputeDailySeed(20270101, "backyard_fence");
            ulong seedB = DailyChallengeSeedBridge.ComputeDailySeed(20270101, "BACKYARD_FENCE ");
            ulong seedNextDay = DailyChallengeSeedBridge.ComputeDailySeed(20270102, "backyard_fence");

            Assert.Equal(seedA, seedB);
            Assert.NotEqual(seedA, seedNextDay);

            MiracleSeedSnapshot snap = DailyChallengeSeedBridge.CreateMiracleSnapshot(
                "backyard_fence", 20270101, seedA, minBankBounces: 5, targetDamageUsdCents: 250_000, isStaging: true);
            Assert.StartsWith("https://ballkick-stag.sunshade.icu/daily?", snap.ChallengeUrl);
            Assert.True(DailyChallengeSeedBridge.TryParseMiracleSeedUrl(snap.ChallengeUrl, out MiracleSeedSnapshot parsed));
            Assert.Equal(seedA, parsed.Seed);
            Assert.Equal("backyard_fence", parsed.RoomId);

            int[] layout1 = DailyChallengeSeedBridge.DerivePropLayoutOrder(seedA, 15);
            int[] layout2 = DailyChallengeSeedBridge.DerivePropLayoutOrder(parsed.Seed, 15);
            Assert.Equal(layout1, layout2);

            IReadOnlyList<string> titles = DailyChallengeSeedBridge.EvaluatePrestigeTitles(
                maxBankBouncesInOneShot: 6, kicksUsed: 1, totalProps: 10, propsBroken: 10, maxExplosionChainDepth: 3, airComboHits: 3);
            Assert.Contains(BallKickPrestigeTitles.RicochetMenace, titles);
            Assert.Contains(BallKickPrestigeTitles.ZeroWaste, titles);
            Assert.Contains(BallKickPrestigeTitles.ChainReactor, titles);
            Assert.Contains(BallKickPrestigeTitles.SniperVolley, titles);
        }

        [Fact]
        public void AudienceChaosDropQueue_CapsBurstOf50Commands_AndKillSwitchHaltsDrops()
        {
            var queue = new AudienceChaosDropQueue(maxDropsPerMinute: 4, cooldownMs: 5_000, maxQueueDepth: 8);
            Assert.Equal("webrtc_pip", queue.CreatorPip.Transport);

            int accepted = 0;
            for (int i = 0; i < 50; i++)
            {
                ChaosDropResult res = queue.TryEnqueue(new ChaosDropCommand(
                    $"cmd-{i}",
                    $"viewer_{i % 5}",
                    ChaosDropType.SpawnRubberDuck,
                    intensityPct: 80,
                    timestampMs: i * 1_000));
                if (res.Accepted) accepted++;
            }

            // 50 commands spanning 0..49s with 5s cooldown & 4/min cap => strictly 4 accepted.
            Assert.Equal(4, accepted);
            Assert.Equal(4, queue.PendingCount);
            Assert.Equal(46, queue.DroppedCount);

            // Kill-switch flushes pending drops and rejects new commands instantly.
            queue.SetKillSwitch(true);
            Assert.Equal(0, queue.PendingCount);
            Assert.False(queue.TryEnqueue(new ChaosDropCommand("cmd-kill", "viewer_1", ChaosDropType.GustWind, 50, 120_000)).Accepted);
        }
    }
}
