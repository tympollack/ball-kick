using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Hub
{
    public static class HubRunModes
    {
        public const string TimeTrial = "time_trial";
        public const string DailyEvent = "daily_event";
        public const string OpenPlay = "open_play";
        public const string TargetPractice = "target_practice";

        public static bool IsValid(string mode) =>
            mode == TimeTrial || mode == DailyEvent || mode == OpenPlay || mode == TargetPractice;
    }

    public readonly struct HubRunSubmission
    {
        public string RunId { get; }
        public string UserId { get; }
        public string IdempotencyKey { get; }
        public string Mode { get; }
        public string StageId { get; }
        public int DamageUsd { get; }
        public int PropsBroken { get; }
        public int WallsBreached { get; }
        public int AerialCombos { get; }
        public int KneeShots { get; }
        public int BestComboMultiplier { get; }
        public int SmackTierMax { get; }
        public int EightBallFortunes { get; }
        public int DurationMs { get; }
        public int Seed { get; }
        public string SkinId { get; }
        public bool IsTuningDirty { get; }
        public bool ChaosEnabled { get; }
        public int? DailyBucketKey { get; }

        public HubRunSubmission(
            string runId,
            string userId,
            string mode,
            string stageId,
            int damageUsd,
            int propsBroken = 0,
            int wallsBreached = 0,
            int aerialCombos = 0,
            int kneeShots = 0,
            int bestComboMultiplier = 1,
            int smackTierMax = 0,
            int eightBallFortunes = 0,
            int durationMs = 0,
            int seed = 0,
            string skinId = "classic_soccer",
            bool isTuningDirty = false,
            bool chaosEnabled = true,
            int? dailyBucketKey = null,
            string idempotencyKeyOverride = null)
        {
            RunId = runId ?? string.Empty;
            UserId = userId ?? string.Empty;
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKeyOverride)
                ? BuildIdempotencyKey(RunId, UserId)
                : idempotencyKeyOverride.Trim();
            Mode = mode ?? string.Empty;
            StageId = stageId ?? string.Empty;
            DamageUsd = damageUsd;
            PropsBroken = propsBroken;
            WallsBreached = wallsBreached;
            AerialCombos = aerialCombos;
            KneeShots = kneeShots;
            BestComboMultiplier = bestComboMultiplier;
            SmackTierMax = smackTierMax;
            EightBallFortunes = eightBallFortunes;
            DurationMs = durationMs;
            Seed = seed;
            SkinId = string.IsNullOrWhiteSpace(skinId) ? "classic_soccer" : skinId;
            IsTuningDirty = isTuningDirty;
            ChaosEnabled = chaosEnabled;
            DailyBucketKey = dailyBucketKey;
        }

        public static string BuildIdempotencyKey(string runId, string userId)
        {
            if (string.IsNullOrWhiteSpace(runId) || string.IsNullOrWhiteSpace(userId))
            {
                return string.Empty;
            }
            return $"bk:run:{runId.Trim()}:{userId.Trim()}";
        }
    }

    public readonly struct HubStatsSyncPayload
    {
        public string UserId { get; }
        public string DisplayName { get; }
        public int KickerXp { get; }
        public int KickerLevel { get; }
        public bool ResetXp { get; }
        public int KicksDelta { get; }
        public int ShanksDelta { get; }
        public int AerialCombosDelta { get; }
        public int PropsBrokenDelta { get; }
        public int WindowsShatteredDelta { get; }
        public int OobDelta { get; }
        public int AuthoritySubvertedDelta { get; }
        public int AuthorityEscapesDelta { get; }
        public int TargetHitsDelta { get; }
        public int TargetBullseyesDelta { get; }
        public int PlayerDistanceMDelta { get; }
        public int BallDistanceMDelta { get; }
        public int DamageUsdDelta { get; }
        public int PeakCombo { get; }

        public HubStatsSyncPayload(
            string userId,
            string displayName,
            int kickerXp,
            int kickerLevel,
            bool resetXp = false,
            int kicksDelta = 0,
            int shanksDelta = 0,
            int aerialCombosDelta = 0,
            int propsBrokenDelta = 0,
            int windowsShatteredDelta = 0,
            int oobDelta = 0,
            int authoritySubvertedDelta = 0,
            int authorityEscapesDelta = 0,
            int targetHitsDelta = 0,
            int targetBullseyesDelta = 0,
            int playerDistanceMDelta = 0,
            int ballDistanceMDelta = 0,
            int damageUsdDelta = 0,
            int peakCombo = 1)
        {
            UserId = userId ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            KickerXp = kickerXp;
            KickerLevel = kickerLevel;
            ResetXp = resetXp;
            KicksDelta = kicksDelta;
            ShanksDelta = shanksDelta;
            AerialCombosDelta = aerialCombosDelta;
            PropsBrokenDelta = propsBrokenDelta;
            WindowsShatteredDelta = windowsShatteredDelta;
            OobDelta = oobDelta;
            AuthoritySubvertedDelta = authoritySubvertedDelta;
            AuthorityEscapesDelta = authorityEscapesDelta;
            TargetHitsDelta = targetHitsDelta;
            TargetBullseyesDelta = targetBullseyesDelta;
            PlayerDistanceMDelta = playerDistanceMDelta;
            BallDistanceMDelta = ballDistanceMDelta;
            DamageUsdDelta = damageUsdDelta;
            PeakCombo = peakCombo;
        }
    }

    public readonly struct HubSubmitResult
    {
        public bool Success { get; }
        public bool QueuedOffline { get; }
        public bool IsTransientFailure { get; }
        public bool IdempotentReplay { get; }
        public string RunId { get; }
        public string RejectedReason { get; }

        public HubSubmitResult(
            bool success,
            bool queuedOffline,
            bool isTransientFailure,
            bool idempotentReplay,
            string runId,
            string rejectedReason)
        {
            Success = success;
            QueuedOffline = queuedOffline;
            IsTransientFailure = isTransientFailure;
            IdempotentReplay = idempotentReplay;
            RunId = runId ?? string.Empty;
            RejectedReason = rejectedReason ?? string.Empty;
        }

        public static HubSubmitResult Ok(string runId, bool idempotentReplay = false) =>
            new HubSubmitResult(true, false, false, idempotentReplay, runId, string.Empty);

        public static HubSubmitResult TransientError(string reason) =>
            new HubSubmitResult(false, false, true, false, string.Empty, reason);

        public static HubSubmitResult Rejected(string reason) =>
            new HubSubmitResult(false, false, false, false, string.Empty, reason);

        public static HubSubmitResult Queued(string runId, string reason) =>
            new HubSubmitResult(false, true, true, false, runId, reason);
    }

    public interface IHubApiTransport
    {
        bool IsLive { get; }
        HubSubmitResult SubmitTrialRun(HubRunSubmission submission);
        HubSubmitResult SyncPlayerStats(HubStatsSyncPayload payload);
    }

    /// <summary>
    /// Deterministic offline mock transport for zero-secret sandbox and tests.
    /// Enforces idempotency deduplication by bk:run:{runId}:{userId} and supports
    /// toggling simulated network drops to exercise retry queuing.
    /// </summary>
    public sealed class OfflineMockHubApiTransport : IHubApiTransport
    {
        private readonly HashSet<string> _seenIdempotencyKeys = new HashSet<string>(StringComparer.Ordinal);

        public bool IsLive => false;
        public bool SimulateNetworkDrop { get; set; }
        public int AcceptedRuns { get; private set; }
        public int AcceptedStatsSyncs { get; private set; }
        public int ReplayedRuns { get; private set; }

        public HubSubmitResult SubmitTrialRun(HubRunSubmission submission)
        {
            if (SimulateNetworkDrop)
            {
                return HubSubmitResult.TransientError("OFFLINE_NETWORK_DROP");
            }

            if (_seenIdempotencyKeys.Contains(submission.IdempotencyKey))
            {
                ReplayedRuns++;
                return HubSubmitResult.Ok(submission.RunId, idempotentReplay: true);
            }

            _seenIdempotencyKeys.Add(submission.IdempotencyKey);
            AcceptedRuns++;
            return HubSubmitResult.Ok(submission.RunId, idempotentReplay: false);
        }

        public HubSubmitResult SyncPlayerStats(HubStatsSyncPayload payload)
        {
            if (SimulateNetworkDrop)
            {
                return HubSubmitResult.TransientError("OFFLINE_NETWORK_DROP");
            }

            AcceptedStatsSyncs++;
            return HubSubmitResult.Ok(payload.UserId, idempotentReplay: false);
        }
    }
}
