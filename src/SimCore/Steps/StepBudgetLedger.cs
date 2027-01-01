using System;
using BallKick.SimCore.Trials;

namespace BallKick.SimCore.Steps
{
    public readonly struct StepLedgerConfig
    {
        public int DailyCreditedCap { get; }
        public int MaxBonusSteps { get; }
        public int DailyRolloverCap { get; }
        public int MaxJumpPerSync { get; }
        public int ResetUtcHour { get; }

        public StepLedgerConfig(
            int dailyCreditedCap = 50000,
            int maxBonusSteps = 20000,
            int dailyRolloverCap = 2500,
            int maxJumpPerSync = 15000,
            int resetUtcHour = 0)
        {
            DailyCreditedCap = dailyCreditedCap < 100 ? 100 : dailyCreditedCap;
            MaxBonusSteps = maxBonusSteps < 0 ? 0 : maxBonusSteps;
            DailyRolloverCap = dailyRolloverCap < 0 ? 0 : dailyRolloverCap;
            MaxJumpPerSync = maxJumpPerSync < 100 ? 100 : maxJumpPerSync;
            ResetUtcHour = resetUtcHour < 0 ? 0 : (resetUtcHour > 23 ? 23 : resetUtcHour);
        }

        public static StepLedgerConfig Default => new StepLedgerConfig(
            dailyCreditedCap: 50000,
            maxBonusSteps: 20000,
            dailyRolloverCap: 2500,
            maxJumpPerSync: 15000,
            resetUtcHour: 0);
    }

    public readonly struct StepLedgerState
    {
        public int DailyBucketKey { get; }
        public int ReportedSteps { get; }
        public int CreditedSteps { get; }
        public int BonusSteps { get; }
        public int SpentSteps { get; }
        public int RolloverSteps { get; }
        public int LifetimeSteps { get; }
        public int Revision { get; }
        public string Source { get; }

        public StepLedgerState(
            int dailyBucketKey,
            int reportedSteps,
            int creditedSteps,
            int bonusSteps,
            int spentSteps,
            int rolloverSteps,
            int lifetimeSteps,
            int revision,
            string source)
        {
            DailyBucketKey = dailyBucketKey;
            ReportedSteps = reportedSteps;
            CreditedSteps = creditedSteps;
            BonusSteps = bonusSteps;
            SpentSteps = spentSteps;
            RolloverSteps = rolloverSteps;
            LifetimeSteps = lifetimeSteps;
            Revision = revision;
            Source = source ?? "pedometer";
        }
    }

    /// <summary>
    /// Anti-tamper daily step budget ledger aligned with ballkick.daily_step_ledgers:
    /// - Enforces UTC daily rollover cap and soft single-sync step jump ceiling.
    /// - Clamps balances at >= 0 if Health OS retroactively deducts duplicate steps.
    /// - Merges offline and remote revisions idempotently without double-crediting.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class StepBudgetLedger
    {
        public StepLedgerConfig Config { get; }
        public int DailyBucketKey { get; private set; }
        public int ReportedSteps { get; private set; }
        public int CreditedSteps { get; private set; }
        public int BonusSteps { get; private set; }
        public int SpentSteps { get; private set; }
        public int RolloverSteps { get; private set; }
        public int LifetimeSteps { get; private set; }
        public int Revision { get; private set; }
        public string Source { get; private set; } = "pedometer";
        public bool WasLastSyncClamped { get; private set; }

        public int AvailableSteps => System.Math.Max(0, (CreditedSteps + BonusSteps + RolloverSteps) - SpentSteps);

        public StepBudgetLedger(StepLedgerConfig? config = null, int initialBucketKey = 0)
        {
            Config = config ?? StepLedgerConfig.Default;
            DailyBucketKey = initialBucketKey > 0
                ? initialBucketKey
                : DailyEventSelector.ComputeBucketKey(DateTime.UtcNow, Config.ResetUtcHour);
        }

        public bool CheckRollover(DateTime utcNow)
        {
            int bucket = DailyEventSelector.ComputeBucketKey(utcNow, Config.ResetUtcHour);
            return CheckRollover(bucket);
        }

        public bool CheckRollover(int nextBucketKey)
        {
            if (nextBucketKey <= DailyBucketKey)
            {
                return false;
            }

            int unused = AvailableSteps;
            RolloverSteps = System.Math.Min(Config.DailyRolloverCap, System.Math.Max(0, unused));
            DailyBucketKey = nextBucketKey;
            ReportedSteps = 0;
            CreditedSteps = 0;
            BonusSteps = 0;
            SpentSteps = 0;
            Revision = 0;
            WasLastSyncClamped = false;
            return true;
        }

        public int SyncFromReading(StepReading reading)
        {
            WasLastSyncClamped = false;
            if (!reading.IsAvailable)
            {
                return 0;
            }

            if (reading.DailyBucketKey > DailyBucketKey)
            {
                CheckRollover(reading.DailyBucketKey);
            }
            else if (reading.DailyBucketKey < DailyBucketKey)
            {
                return 0; // Ignore stale readings from earlier days.
            }

            if (reading.Revision <= Revision && reading.Source == Source)
            {
                return 0; // Idempotent replay guard.
            }

            int incoming = System.Math.Max(0, reading.ReportedSteps);
            int targetCredited = System.Math.Min(Config.DailyCreditedCap, incoming);

            if (targetCredited > CreditedSteps)
            {
                int jump = targetCredited - CreditedSteps;
                if (jump > Config.MaxJumpPerSync)
                {
                    targetCredited = CreditedSteps + Config.MaxJumpPerSync;
                    WasLastSyncClamped = true;
                }
            }
            else if (targetCredited < CreditedSteps)
            {
                // Retroactive Health OS duplicate removal clamps downward cleanly; balance never drops below 0.
                WasLastSyncClamped = true;
            }

            int prevCredited = CreditedSteps;
            ReportedSteps = incoming;
            CreditedSteps = targetCredited;
            Revision = System.Math.Max(Revision, reading.Revision);
            Source = reading.Source;

            // Clamp spent steps so AvailableSteps is always >= 0 if Health OS deducts steps.
            int totalPool = CreditedSteps + BonusSteps + RolloverSteps;
            if (SpentSteps > totalPool)
            {
                SpentSteps = totalPool;
            }

            int delta = CreditedSteps - prevCredited;
            if (delta > 0)
            {
                LifetimeSteps += delta;
            }
            return delta;
        }

        public bool TrySpendSteps(int amount, out int remainingSteps)
        {
            remainingSteps = AvailableSteps;
            if (amount <= 0)
            {
                return true;
            }
            if (AvailableSteps < amount)
            {
                return false;
            }

            SpentSteps += amount;
            remainingSteps = AvailableSteps;
            return true;
        }

        public int GrantBonusSteps(int amount)
        {
            if (amount <= 0) return 0;
            int next = System.Math.Min(Config.MaxBonusSteps, BonusSteps + amount);
            int added = next - BonusSteps;
            BonusSteps = next;
            if (added > 0)
            {
                LifetimeSteps += added;
            }
            return added;
        }

        public void MergeRemoteState(StepLedgerState remote)
        {
            if (remote.DailyBucketKey < DailyBucketKey)
            {
                // Still merge strictly monotonic lifetime total.
                LifetimeSteps = System.Math.Max(LifetimeSteps, System.Math.Max(0, remote.LifetimeSteps));
                return;
            }

            if (remote.DailyBucketKey > DailyBucketKey)
            {
                CheckRollover(remote.DailyBucketKey);
            }

            if (remote.Revision > Revision)
            {
                ReportedSteps = System.Math.Max(0, remote.ReportedSteps);
                CreditedSteps = System.Math.Min(Config.DailyCreditedCap, System.Math.Max(0, remote.CreditedSteps));
                BonusSteps = System.Math.Min(Config.MaxBonusSteps, System.Math.Max(BonusSteps, System.Math.Max(0, remote.BonusSteps)));
                RolloverSteps = System.Math.Min(Config.DailyRolloverCap, System.Math.Max(RolloverSteps, System.Math.Max(0, remote.RolloverSteps)));
                SpentSteps = System.Math.Max(SpentSteps, System.Math.Max(0, remote.SpentSteps));
                int totalPool = CreditedSteps + BonusSteps + RolloverSteps;
                if (SpentSteps > totalPool) SpentSteps = totalPool;
                Revision = remote.Revision;
                if (!string.IsNullOrWhiteSpace(remote.Source)) Source = remote.Source;
            }
            else if (remote.Revision == Revision)
            {
                // Idempotent same-revision merge: keep highest valid spent/bonus without inflating credit.
                BonusSteps = System.Math.Min(Config.MaxBonusSteps, System.Math.Max(BonusSteps, System.Math.Max(0, remote.BonusSteps)));
                SpentSteps = System.Math.Min(CreditedSteps + BonusSteps + RolloverSteps, System.Math.Max(SpentSteps, System.Math.Max(0, remote.SpentSteps)));
            }

            LifetimeSteps = System.Math.Max(LifetimeSteps, System.Math.Max(0, remote.LifetimeSteps));
        }

        public StepLedgerState CaptureState() => new StepLedgerState(
            DailyBucketKey,
            ReportedSteps,
            CreditedSteps,
            BonusSteps,
            SpentSteps,
            RolloverSteps,
            LifetimeSteps,
            Revision,
            Source);

        public void LoadState(StepLedgerState state)
        {
            DailyBucketKey = state.DailyBucketKey > 0 ? state.DailyBucketKey : DailyBucketKey;
            ReportedSteps = System.Math.Max(0, state.ReportedSteps);
            CreditedSteps = System.Math.Min(Config.DailyCreditedCap, System.Math.Max(0, state.CreditedSteps));
            BonusSteps = System.Math.Min(Config.MaxBonusSteps, System.Math.Max(0, state.BonusSteps));
            RolloverSteps = System.Math.Min(Config.DailyRolloverCap, System.Math.Max(0, state.RolloverSteps));
            int pool = CreditedSteps + BonusSteps + RolloverSteps;
            SpentSteps = System.Math.Min(pool, System.Math.Max(0, state.SpentSteps));
            LifetimeSteps = System.Math.Max(0, state.LifetimeSteps);
            Revision = System.Math.Max(0, state.Revision);
            Source = string.IsNullOrWhiteSpace(state.Source) ? "pedometer" : state.Source;
            WasLastSyncClamped = false;
        }
    }
}
