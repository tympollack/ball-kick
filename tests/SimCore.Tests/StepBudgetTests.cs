using System;
using BallKick.SimCore.Steps;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public sealed class StepBudgetTests
    {
        [Fact]
        public void StepProviders_SwitchCleanlyEnforceOptInAndFallbackOnDenial()
        {
            const int bucket = 20270101;

            // DevicePedometerProvider defaults to Unknown, handles denial gracefully, zero background tracking.
            var deniedPed = new DevicePedometerProvider(simulateDenied: true);
            Assert.Equal(StepPermissionState.Denied, deniedPed.RequestPermission(allowBackgroundTracking: true));
            Assert.False(deniedPed.BackgroundTrackingEnabled);
            Assert.False(deniedPed.ReadDailySteps(bucket).IsAvailable);

            // HealthOsSyncProvider requires explicit opt-in & grant.
            var health = new HealthOsSyncProvider();
            Assert.Equal(StepPermissionState.NotOptedIn, health.PermissionState);
            Assert.False(health.ReadDailySteps(bucket).IsAvailable);
            Assert.Equal(StepPermissionState.Granted, health.RequestPermission(allowBackgroundTracking: false));
            Assert.False(health.BackgroundTrackingEnabled);
            health.IngestHealthOsTotal(2400, revision: 2);
            var hRead = health.ReadDailySteps(bucket);
            Assert.True(hRead.IsAvailable);
            Assert.Equal(2400, hRead.ReportedSteps);

            // MockStepProvider works identically behind IStepBudgetProvider.
            IStepBudgetProvider mock = new MockStepProvider();
            ((MockStepProvider)mock).SetSteps(1250);
            Assert.Equal(1250, mock.ReadDailySteps(bucket).ReportedSteps);
        }

        [Fact]
        public void StepBudgetLedger_EnforcesRolloverCapJumpLimitNegativeDeductionClampAndMergeIdempotency()
        {
            var cfg = new StepLedgerConfig(
                dailyCreditedCap: 50000,
                maxBonusSteps: 20000,
                dailyRolloverCap: 2500,
                maxJumpPerSync: 5000,
                resetUtcHour: 0);
            var ledger = new StepBudgetLedger(cfg, initialBucketKey: 20270101);

            // Jump limit clamps sudden 20,000-step single sync spike to 5,000.
            int delta1 = ledger.SyncFromReading(new StepReading(20270101, 20000, 1, "pedometer", StepPermissionState.Granted, true));
            Assert.Equal(5000, delta1);
            Assert.True(ledger.WasLastSyncClamped);
            Assert.Equal(5000, ledger.AvailableSteps);

            // Duplicate revision is idempotent (zero delta).
            Assert.Equal(0, ledger.SyncFromReading(new StepReading(20270101, 20000, 1, "pedometer", StepPermissionState.Granted, true)));

            // Spend 4,000 steps leaving 1,000; then retroactive Health OS deduction drops credited to 2,000 -> clamped cleanly >= 0.
            Assert.True(ledger.TrySpendSteps(4000, out int rem));
            Assert.Equal(1000, rem);
            ledger.SyncFromReading(new StepReading(20270101, 2000, 2, "pedometer", StepPermissionState.Granted, true));
            Assert.Equal(0, ledger.AvailableSteps);
            Assert.Equal(2000, ledger.SpentSteps);

            // Offline-to-online merge is idempotent and monotonic on lifetime steps.
            var remote = new StepLedgerState(20270101, 6000, 6000, 500, 1000, 0, 12000, 5, "health_os");
            ledger.MergeRemoteState(remote);
            ledger.MergeRemoteState(remote); // replay
            Assert.Equal(4500, ledger.AvailableSteps); // 6000 + 500 - 2000 (keeps higher spent)
            Assert.Equal(12000, ledger.LifetimeSteps);

            // Next day rollover caps carry-over at DailyRolloverCap (2,500).
            Assert.True(ledger.CheckRollover(20270102));
            Assert.Equal(2500, ledger.RolloverSteps);
            Assert.Equal(2500, ledger.AvailableSteps);
        }

        [Fact]
        public void CadenceGovernor_EmitsChapterBoundaryOncePreservesReceiptsAndOffersFreeTrials()
        {
            var ledger = new StepBudgetLedger(StepLedgerConfig.Default, initialBucketKey: 20270101);
            var gov = new CadenceChapterGovernor(lowBudgetWarningSteps: 250);

            ledger.GrantBonusSteps(300);
            Assert.Equal(CadenceChapterEventKind.None, gov.Evaluate(ledger, 500, 2, 3, out _));

            Assert.True(ledger.TrySpendSteps(150, out _));
            Assert.Equal(CadenceChapterEventKind.WarningLowBudget, gov.Evaluate(ledger, 700, 3, 4, out var warn));
            Assert.Equal(150, warn.StepsRemaining);

            Assert.True(ledger.TrySpendSteps(150, out _));
            Assert.Equal(CadenceChapterEventKind.ChapterBoundaryReached, gov.Evaluate(ledger, 1200, 5, 6, out var boundary));
            Assert.True(gov.IsChapterBoundaryReached);
            Assert.True(boundary.OfferFreeReturnToTrials);
            Assert.Equal(6, boundary.UnlockedReceiptsCount);
            Assert.Equal("CHAPTER_BOUNDARY_REACHED", boundary.Headline);

            // Emits only once per daily bucket.
            Assert.Equal(CadenceChapterEventKind.None, gov.Evaluate(ledger, 1200, 5, 6, out _));

            // Refilling steps clears boundary flag cleanly.
            ledger.GrantBonusSteps(500);
            Assert.Equal(CadenceChapterEventKind.None, gov.Evaluate(ledger, 1200, 5, 6, out _));
            Assert.False(gov.IsChapterBoundaryReached);
        }
    }
}
