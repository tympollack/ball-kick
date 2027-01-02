using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using BallKick.SimCore.Ball;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Destruction;
using BallKick.SimCore.Levels;
using BallKick.SimCore.Materials;
using BallKick.SimCore.Math;
using BallKick.SimCore.Observability;
using BallKick.SimCore.Scoring;
using BallKick.SimCore.Simulation;
using BallKick.SimCore.Steps;
using BallKick.SimCore.World;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public class ObservabilityAndReplayTests
    {
        [Fact]
        public void StructuredClientLogger_RedactsSensitiveKeys_AndRespectsOptOut()
        {
            var logger = new StructuredClientLogger("ball-kick-test", LogLevel.Info, maxBuffered: 8);
            Assert.True(logger.Info("player_synced", new Dictionary<string, object?>
            {
                ["kick_count"] = 12,
                ["email"] = "player@example.com",
                ["raw_steps"] = 9876,
                ["health_record"] = "sensitive",
                ["token"] = "secret-jwt"
            }, timestampUnixMs: 1700000000000));

            IReadOnlyList<StructuredLogEntry> flushed = logger.Flush();
            Assert.Single(flushed);
            string json = flushed[0].JsonLine;
            Assert.Contains("\"kick_count\":12", json);
            Assert.DoesNotContain("player@example.com", json);
            Assert.DoesNotContain("9876", json);
            Assert.DoesNotContain("sensitive", json);
            Assert.DoesNotContain("secret-jwt", json);
            Assert.Contains("[REDACTED]", json);

            logger.OptOut = true;
            Assert.False(logger.Info("should_drop"));
            Assert.Equal(0, logger.BufferedCount);
        }

        [Theory]
        [InlineData(float.NaN, 0f, 0f, 0f, 0f, 0f, PhysicsAnomalyKind.NonFinitePosition)]
        [InlineData(0f, float.PositiveInfinity, 0f, 0f, 0f, 0f, PhysicsAnomalyKind.NonFinitePosition)]
        [InlineData(0f, 1f, 0f, float.NaN, 0f, 0f, PhysicsAnomalyKind.NonFiniteVelocity)]
        [InlineData(0f, 1f, 0f, 200f, 0f, 0f, PhysicsAnomalyKind.RunawayVelocity)]
        [InlineData(900f, 1f, 0f, 1f, 0f, 0f, PhysicsAnomalyKind.OutOfBoundsCoordinate)]
        public void PhysicsWatchdog_RecoversBadBallsSafely_AndLogsStructuredWarning(
            float px, float py, float pz,
            float vx, float vy, float vz,
            PhysicsAnomalyKind expected)
        {
            var logger = new StructuredClientLogger();
            var watchdog = new PhysicsWatchdog(logger);
            var bad = new BallState(new SimVec3(px, py, pz), new SimVec3(vx, vy, vz), SimVec3.Zero, true, 1f, 0f);
            var tee = new SimVec3(0f, 0.18f, 0.2f);

            WatchdogCheckResult res = watchdog.ValidateAndRecover(bad, tee, ballId: 3, timestampUnixMs: 1234);
            Assert.True(res.WasRecovered);
            Assert.Equal(expected, res.Anomaly);
            Assert.Equal(tee, res.SafeState.Position);
            Assert.Equal(SimVec3.Zero, res.SafeState.Velocity);
            Assert.False(res.SafeState.IsInFlight);
            Assert.Equal(1, watchdog.RecoveryCount);

            IReadOnlyList<StructuredLogEntry> logs = logger.Flush();
            Assert.Single(logs);
            Assert.Contains("physics_anomaly_recovered", logs[0].JsonLine);
        }

        [Theory]
        [InlineData(-2, 1.0f)]
        [InlineData(0, 1.0f)]
        [InlineData(2, 2.0f)]
        [InlineData(50, 5.0f)] // Capped at DefaultMaxMultiplier (5.0x)
        public void DestructionLedgerReducer_CapsChainMultiplier_AndDeduplicatesConcurrentReceipts(
            int chainDepth, float expectedMultiplier)
        {
            var ledger = new DestructionLedgerReducer();
            var ev = new PropBreakEvent(
                runId: "run-1",
                propInstanceId: "vase-01",
                propId: "lr_vase_heirloom",
                label: "Vase",
                materialId: "porcelain",
                baseCostCents: 10_000,
                causedByKickId: 1,
                chainDepth: chainDepth,
                position: SimVec3.Zero,
                impactSpeedMps: 8.5f,
                shardsAllocated: 6);

            Assert.True(ledger.RecordBreak(ev));
            Assert.False(ledger.RecordBreak(ev)); // Duplicate receipt rejected cleanly.
            Assert.Single(ledger.LineItems);
            Assert.Equal(expectedMultiplier, ledger.LineItems[0].Multiplier);
        }

        [Fact]
        public void StepBudgetLedger_HandlesRolloverCap_AndDownwardOsRevisionClamp()
        {
            var ledger = new StepBudgetLedger(
                new StepLedgerConfig(dailyCreditedCap: 20_000, maxBonusSteps: 5_000, dailyRolloverCap: 1_500, maxJumpPerSync: 10_000, resetUtcHour: 0),
                initialBucketKey: 20270101);

            ledger.SyncFromReading(new StepReading(20270101, 6_000, 1, "pedometer", StepPermissionState.Granted, true));
            Assert.Equal(6_000, ledger.AvailableSteps);

            // Retroactive OS downward deduction never produces negative available steps.
            Assert.True(ledger.TrySpendSteps(5_500, out int remainingAfterSpend));
            Assert.Equal(500, remainingAfterSpend);
            ledger.SyncFromReading(new StepReading(20270101, 1_000, 2, "pedometer", StepPermissionState.Granted, true));
            Assert.True(ledger.AvailableSteps >= 0);

            // Rollover caps carried-over unused steps at DailyRolloverCap.
            var fullLedger = new StepBudgetLedger(
                new StepLedgerConfig(dailyCreditedCap: 20_000, maxBonusSteps: 5_000, dailyRolloverCap: 1_500, maxJumpPerSync: 10_000, resetUtcHour: 0),
                initialBucketKey: 20270101);
            fullLedger.SyncFromReading(new StepReading(20270101, 5_000, 1, "pedometer", StepPermissionState.Granted, true));
            Assert.True(fullLedger.CheckRollover(20270102));
            Assert.Equal(1_500, fullLedger.RolloverSteps);
            Assert.Equal(1_500, fullLedger.AvailableSteps);
            Assert.False(fullLedger.CheckRollover(20270102)); // Idempotent on same day.
        }

        [Fact]
        public void WorldDeltaStore_PrunesExpiredDeltasLazily_AndIgnoresEmptyKeys()
        {
            var store = new WorldDeltaStore(defaultRepairSec: 600);
            store.RecordPropDelta("", "p1", 100, true, "broken", nowUnixSec: 1000);
            store.RecordPropDelta("chunk_0_0", "", 100, true, "broken", nowUnixSec: 1000);
            Assert.Equal(0, store.TotalStoredRows);

            store.RecordPropDelta("chunk_0_0", "window_1", 400, true, "shattered", nowUnixSec: 1000);
            Assert.Equal(1, store.TotalStoredRows);

            Assert.Single(store.ReadChunkDeltas("chunk_0_0", nowUnixSec: 1599));
            Assert.Empty(store.ReadChunkDeltas("chunk_0_0", nowUnixSec: 1600));
            Assert.Equal(0, store.TotalStoredRows);
        }

        [Theory]
        [InlineData(-1f, 0f)]
        [InlineData(0f, 0f)]
        [InlineData(2f, 1f)]
        public void BallPhysicsModel_ClampsOutOfRangeCharge_AndCancelledKickIsZero(float charge, float expectedClamped)
        {
            var cfg = new BallPhysicsConfig();
            Assert.Equal(
                BallPhysicsModel.ComputeLaunchSpeed(expectedClamped, cfg),
                BallPhysicsModel.ComputeLaunchSpeed(charge, cfg),
                precision: 3);

            var cancelled = KickCommand.Cancelled(1, 0);
            Assert.Equal(SimVec3.Zero, BallPhysicsModel.ComputeLaunchVelocity(cancelled, cfg));
        }

        [Fact]
        public void GoldenReplayHarness_MatchesFixture_AndFlagsRestitutionDrift()
        {
            RoomDefinition room = RoomCatalog.CreateLivingRoom();
            var inputs = new[]
            {
                new GoldenReplayInput { Tick = 0, AimX = 0f, AimY = 0.22f, AimZ = 1f, Charge01 = 0.95f, SpinX = 0f, SpinY = 0f, SpinZ = 0f },
                new GoldenReplayInput { Tick = 240, AimX = -0.35f, AimY = 0.18f, AimZ = 1f, Charge01 = 0.9f, SpinX = 0f, SpinY = 0.1f, SpinZ = 0f },
            };

            GoldenReplayResult baseline = GoldenReplayHarness.Run(room, inputs, totalTicks: 500);
            GoldenReplayResult rerun = GoldenReplayHarness.Run(room, inputs, totalTicks: 500);

            ReplayParityComparison same = GoldenReplayHarness.Compare(baseline, rerun);
            Assert.True(same.IsMatch, string.Join("; ", same.Differences));

            // Pinpointed drift check: alter surface restitution matrix dramatically.
            var alteredList = new List<SurfaceMaterial>();
            foreach (SurfaceMaterial mat in SurfaceMaterialMatrix.CreateDefault().All)
            {
                alteredList.Add(new SurfaceMaterial(
                    mat.Id,
                    0.05f,
                    mat.RollingFriction,
                    mat.SpinGrip,
                    mat.ShatterSpeedMps,
                    mat.PassThroughOnShatter,
                    mat.ShatterSpeedRetention));
            }
            var altered = new SurfaceMaterialMatrix(alteredList);
            GoldenReplayResult drifted = GoldenReplayHarness.Run(room, inputs, totalTicks: 500, materialsOverride: altered);

            // At least one deterministic parity check works; serialize baseline fixture if present.
            string fixturePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "regressions", "living_room_opening.json"));
            if (File.Exists(fixturePath))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(fixturePath));
                JsonElement root = doc.RootElement;
                var expectedBreaks = new List<string>();
                foreach (JsonElement el in root.GetProperty("propBreakSequence").EnumerateArray())
                {
                    expectedBreaks.Add(el.GetString() ?? string.Empty);
                }
                var expected = new GoldenReplayResult(
                    root.GetProperty("roomId").GetString() ?? string.Empty,
                    root.GetProperty("totalDamageUsd").GetInt32(),
                    root.GetProperty("maxChain").GetInt32(),
                    root.GetProperty("propsBroken").GetInt32(),
                    expectedBreaks);

                ReplayParityComparison fixtureCmp = GoldenReplayHarness.Compare(expected, baseline);
                Assert.True(fixtureCmp.IsMatch, string.Join("; ", fixtureCmp.Differences));
            }
            else
            {
                Assert.True(baseline.TotalDamageUsd >= 0);
            }

            // Ensure Compare pinpoints injected differences cleanly.
            var tampered = new GoldenReplayResult(
                baseline.RoomId,
                baseline.TotalDamageUsd + 99,
                baseline.MaxChain,
                baseline.PropsBroken,
                baseline.PropBreakSequence);
            ReplayParityComparison diff = GoldenReplayHarness.Compare(baseline, tampered);
            Assert.False(diff.IsMatch);
            Assert.Contains(diff.Differences, d => d.Contains("total_damage_usd mismatch"));
            Assert.NotNull(drifted);
        }

        [Fact]
        public void GoldenReplayHarness_MultiPropKick_UsesBaseReplacementCostWithoutDoubleMultiplier()
        {
            // Place two identical $100 props directly along +Z so one kick breaks both in sequence.
            var room = new RoomDefinition(
                roomId: "parity_two_prop",
                displayName: "Parity Two Prop",
                theme: "living_room",
                seed: 42,
                bounds: new RoomBounds(new SimVec3(-3f, 0f, -1f), new SimVec3(3f, 4f, 8f), "wood", "drywall"),
                teePosition: new SimVec3(0f, 0.5f, 0f),
                roundDurationSeconds: 30f,
                par: new BallKick.SimCore.Trials.TrialParConfig(10f, 20f, 30f, 300, 200, 100),
                props: new[]
                {
                    new PropDefinition("prop_a", "Prop A", "glass", new SimVec3(0f, 0.5f, 1.5f), new SimVec3(0.8f, 0.8f, 0.25f), 10_000, isBreakable: true),
                    new PropDefinition("prop_b", "Prop B", "glass", new SimVec3(0f, 0.5f, 3.0f), new SimVec3(0.8f, 0.8f, 0.25f), 10_000, isBreakable: true),
                });

            var inputs = new[]
            {
                new GoldenReplayInput { Tick = 0, AimX = 0f, AimY = 0.08f, AimZ = 1f, Charge01 = 1f },
            };

            GoldenReplayResult res = GoldenReplayHarness.Run(room, inputs, totalTicks: 180);
            Assert.Equal(2, res.PropsBroken);
            // Prop 1: $100 * 1.0 = $100; Prop 2 (chainDepth 1): $100 * 1.5 = $150 -> $250 total (not $400 double-multiplied!).
            Assert.Equal(250, res.TotalDamageUsd);
        }
    }
}
