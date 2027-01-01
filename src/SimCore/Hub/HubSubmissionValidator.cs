using System;
using System.Collections.Generic;
using BallKick.SimCore.Progression;

namespace BallKick.SimCore.Hub
{
    /// <summary>
    /// Pure whole-number anti-cheat sanity validator aligned with ballkick.submit_trial_run
    /// and ballkick.sync_player_stats constraints in sunshade-db-platform.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public static class HubSubmissionValidator
    {
        public const int MaxDamageUsd = 25000;
        public const int MaxDurationMs = 3600000;
        public const int MaxSmackTier = 4;
        public const int MaxIdempotencyKeyLength = 128;
        public const int MaxComboMultiplier = 100;
        public const int MinDailyBucketKey = 20200101;
        public const int MaxDailyBucketKey = 21991231;

        private static readonly HashSet<string> ValidStageIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "den",
            "yard",
            "culdesac",
            "park",
            "plaza",
        };

        public static bool ValidateRun(
            HubRunSubmission submission,
            int? maxRoomDamageCeilingUsd,
            out string rejectionReason)
        {
            if (string.IsNullOrWhiteSpace(submission.UserId))
            {
                rejectionReason = "INVALID_USER_ID";
                return false;
            }

            if (string.IsNullOrWhiteSpace(submission.IdempotencyKey) ||
                submission.IdempotencyKey.Length > MaxIdempotencyKeyLength)
            {
                rejectionReason = "INVALID_IDEMPOTENCY_KEY";
                return false;
            }

            if (!HubRunModes.IsValid(submission.Mode))
            {
                rejectionReason = "INVALID_MODE";
                return false;
            }

            if (!ValidStageIds.Contains(submission.StageId))
            {
                rejectionReason = "INVALID_STAGE";
                return false;
            }

            if (submission.DamageUsd < 0 || submission.DamageUsd > MaxDamageUsd)
            {
                rejectionReason = "DAMAGE_OUT_OF_BOUNDS";
                return false;
            }

            if (maxRoomDamageCeilingUsd.HasValue && maxRoomDamageCeilingUsd.Value > 0)
            {
                int allowed = maxRoomDamageCeilingUsd.Value;
                if (submission.DamageUsd > allowed)
                {
                    rejectionReason = "DAMAGE_EXCEEDS_ROOM_CEILING";
                    return false;
                }
            }

            if (submission.PropsBroken < 0 || submission.WallsBreached < 0 ||
                submission.AerialCombos < 0 || submission.KneeShots < 0 ||
                submission.EightBallFortunes < 0)
            {
                rejectionReason = "NEGATIVE_COUNTER";
                return false;
            }

            if (submission.BestComboMultiplier < 1 || submission.BestComboMultiplier > MaxComboMultiplier)
            {
                rejectionReason = "COMBO_OUT_OF_BOUNDS";
                return false;
            }

            if (submission.SmackTierMax < 0 || submission.SmackTierMax > MaxSmackTier)
            {
                rejectionReason = "SMACK_TIER_OUT_OF_BOUNDS";
                return false;
            }

            if (submission.DurationMs < 0 || submission.DurationMs > MaxDurationMs)
            {
                rejectionReason = "DURATION_OUT_OF_BOUNDS";
                return false;
            }

            if (submission.DailyBucketKey.HasValue &&
                (submission.DailyBucketKey.Value < MinDailyBucketKey ||
                 submission.DailyBucketKey.Value > MaxDailyBucketKey))
            {
                rejectionReason = "INVALID_BUCKET_KEY";
                return false;
            }

            rejectionReason = string.Empty;
            return true;
        }

        public static bool ValidateStatsSync(HubStatsSyncPayload payload, out string rejectionReason)
        {
            if (string.IsNullOrWhiteSpace(payload.UserId))
            {
                rejectionReason = "INVALID_USER_ID";
                return false;
            }

            if (payload.KickerLevel < 1 || payload.KickerLevel > KickerSkillProgression.SRankLevel)
            {
                rejectionReason = "LEVEL_OUT_OF_BOUNDS";
                return false;
            }

            if (payload.KickerXp < 0)
            {
                rejectionReason = "NEGATIVE_XP";
                return false;
            }

            if (payload.KicksDelta < 0 || payload.ShanksDelta < 0 || payload.AerialCombosDelta < 0 ||
                payload.PropsBrokenDelta < 0 || payload.WindowsShatteredDelta < 0 ||
                payload.OobDelta < 0 || payload.AuthoritySubvertedDelta < 0 ||
                payload.AuthorityEscapesDelta < 0 || payload.TargetHitsDelta < 0 ||
                payload.TargetBullseyesDelta < 0 || payload.PlayerDistanceMDelta < 0 ||
                payload.BallDistanceMDelta < 0 || payload.DamageUsdDelta < 0)
            {
                rejectionReason = "NEGATIVE_COUNTER";
                return false;
            }

            if (payload.PeakCombo < 1 || payload.PeakCombo > MaxComboMultiplier)
            {
                rejectionReason = "COMBO_OUT_OF_BOUNDS";
                return false;
            }

            rejectionReason = string.Empty;
            return true;
        }
    }
}
