namespace BallKick.SimCore.KickCharge
{
    /// <summary>
    /// Pure integer context router deciding whether a kick input enters a dry
    /// StationaryRegular charge or a live-ball escalating SMACK! skill check.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public static class LiveBallEligibilityGate
    {
        public static KickContext Evaluate(
            BallEligibilitySnapshot snapshot,
            LiveBallGateConfig config,
            out LiveBallTriggerReason reason)
        {
            reason = LiveBallTriggerReason.None;
            if (!config.Enabled)
            {
                return KickContext.StationaryRegular;
            }

            if (config.RequirePriorSetupKick && !snapshot.HasPriorSetupKick)
            {
                return KickContext.StationaryRegular;
            }

            if (config.TriggerOnAirborne && snapshot.HeightCm >= config.MinAirHeightCm)
            {
                reason = LiveBallTriggerReason.Airborne;
                return KickContext.LiveBallSkillCheck;
            }

            if (config.TriggerOnGroundSpeed && snapshot.GroundSpeedCmPerSec >= config.MinGroundSpeedCmPerSec)
            {
                reason = LiveBallTriggerReason.GroundSpeed;
                return KickContext.LiveBallSkillCheck;
            }

            if (config.TriggerOnRecentBounce && snapshot.MsSinceLastBounce >= 0 && snapshot.MsSinceLastBounce <= config.RecentBounceWindowMs)
            {
                reason = LiveBallTriggerReason.RecentBounce;
                return KickContext.LiveBallSkillCheck;
            }

            return KickContext.StationaryRegular;
        }
    }
}
