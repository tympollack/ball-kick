using System;
using System.Collections.Generic;

namespace BallKick.SimCore.KickCharge
{
    public enum KickContext
    {
        StationaryRegular = 0,
        LiveBallSkillCheck = 1,
    }

    public enum LiveBallTriggerReason
    {
        None = 0,
        Airborne = 1,
        GroundSpeed = 2,
        RecentBounce = 3,
    }

    public enum ReleasePayloadKind
    {
        None = 0,
        BallisticDrive = 1,
        ArmoredHeavy = 2,
        ExplosiveRelease = 3,
    }

    public readonly struct StationaryChargeConfig
    {
        public int QuickTapMaxMs { get; }
        public int MinPowerPct { get; }
        public int MaxPowerPct { get; }
        public int FullChargeMs { get; }
        public string ChargeCurveMode { get; }
        public string OverchargePolicy { get; }
        public int PeakWobbleAmplitudePct { get; }

        public StationaryChargeConfig(
            int quickTapMaxMs,
            int minPowerPct,
            int maxPowerPct,
            int fullChargeMs,
            string chargeCurveMode,
            string overchargePolicy,
            int peakWobbleAmplitudePct)
        {
            QuickTapMaxMs = quickTapMaxMs < 0 ? 0 : quickTapMaxMs;
            MinPowerPct = minPowerPct < 1 ? 1 : minPowerPct;
            MaxPowerPct = maxPowerPct < MinPowerPct ? MinPowerPct : maxPowerPct;
            FullChargeMs = fullChargeMs < 50 ? 50 : fullChargeMs;
            ChargeCurveMode = string.IsNullOrEmpty(chargeCurveMode) ? "linear_then_firm" : chargeCurveMode;
            OverchargePolicy = string.IsNullOrEmpty(overchargePolicy) ? "clamp_peak_wobble" : overchargePolicy;
            PeakWobbleAmplitudePct = peakWobbleAmplitudePct < 0 ? 0 : peakWobbleAmplitudePct;
        }

        public static StationaryChargeConfig Default => new StationaryChargeConfig(
            quickTapMaxMs: 140,
            minPowerPct: 22,
            maxPowerPct: 100,
            fullChargeMs: 950,
            chargeCurveMode: "linear_then_firm",
            overchargePolicy: "clamp_peak_wobble",
            peakWobbleAmplitudePct: 8);
    }

    public readonly struct LiveBallGateConfig
    {
        public bool Enabled { get; }
        public bool TriggerOnAirborne { get; }
        public int MinAirHeightCm { get; }
        public bool TriggerOnGroundSpeed { get; }
        public int MinGroundSpeedCmPerSec { get; }
        public bool TriggerOnRecentBounce { get; }
        public int RecentBounceWindowMs { get; }
        public bool RequirePriorSetupKick { get; }

        public LiveBallGateConfig(
            bool enabled,
            bool triggerOnAirborne,
            int minAirHeightCm,
            bool triggerOnGroundSpeed,
            int minGroundSpeedCmPerSec,
            bool triggerOnRecentBounce,
            int recentBounceWindowMs,
            bool requirePriorSetupKick)
        {
            Enabled = enabled;
            TriggerOnAirborne = triggerOnAirborne;
            MinAirHeightCm = minAirHeightCm < 0 ? 0 : minAirHeightCm;
            TriggerOnGroundSpeed = triggerOnGroundSpeed;
            MinGroundSpeedCmPerSec = minGroundSpeedCmPerSec < 0 ? 0 : minGroundSpeedCmPerSec;
            TriggerOnRecentBounce = triggerOnRecentBounce;
            RecentBounceWindowMs = recentBounceWindowMs < 0 ? 0 : recentBounceWindowMs;
            RequirePriorSetupKick = requirePriorSetupKick;
        }

        public static LiveBallGateConfig Default => new LiveBallGateConfig(
            enabled: true,
            triggerOnAirborne: true,
            minAirHeightCm: 28,
            triggerOnGroundSpeed: true,
            minGroundSpeedCmPerSec: 180,
            triggerOnRecentBounce: true,
            recentBounceWindowMs: 650,
            requirePriorSetupKick: true);
    }

    public readonly struct SkillCheckTierConfig
    {
        public int TierId { get; }
        public string SmackWord { get; }
        public int SmackScalePct { get; }
        public int RingCycleMs { get; }
        public int SweetSpotStartPct { get; }
        public int SweetSpotEndPct { get; }
        public int HitstopTicks { get; }
        public int DamageMultiplierInt { get; }
        public int HeatSpikeInt { get; }
        public ReleasePayloadKind ReleasePayload { get; }

        public SkillCheckTierConfig(
            int tierId,
            string smackWord,
            int smackScalePct,
            int ringCycleMs,
            int sweetSpotStartPct,
            int sweetSpotEndPct,
            int hitstopTicks,
            int damageMultiplierInt,
            int heatSpikeInt,
            ReleasePayloadKind releasePayload)
        {
            TierId = tierId;
            SmackWord = smackWord ?? string.Empty;
            SmackScalePct = smackScalePct < 50 ? 50 : smackScalePct;
            RingCycleMs = ringCycleMs < 100 ? 100 : ringCycleMs;
            SweetSpotStartPct = sweetSpotStartPct < 0 ? 0 : (sweetSpotStartPct > 99 ? 99 : sweetSpotStartPct);
            SweetSpotEndPct = sweetSpotEndPct <= SweetSpotStartPct ? SweetSpotStartPct + 1 : (sweetSpotEndPct > 100 ? 100 : sweetSpotEndPct);
            HitstopTicks = hitstopTicks < 0 ? 0 : hitstopTicks;
            DamageMultiplierInt = damageMultiplierInt < 1 ? 1 : damageMultiplierInt;
            HeatSpikeInt = heatSpikeInt < 0 ? 0 : heatSpikeInt;
            ReleasePayload = releasePayload;
        }
    }

    public sealed class SkillCheckConfig
    {
        public string OverchargePolicy { get; }
        public int PeakHoldSustainMs { get; }
        public int PeakHoldDecayStepTiers { get; }
        public string MissedSweetSpotAction { get; }
        public bool HoldInterruptResetsToPlain { get; }
        public bool AllowInCalmMode { get; }
        public bool SuppressHeatInCalmMode { get; }
        public bool SuppressChaosPayloadInCalmMode { get; }
        public int MaxHitstopTicks { get; }
        public IReadOnlyList<SkillCheckTierConfig> Tiers { get; }

        public SkillCheckConfig(
            string overchargePolicy,
            int peakHoldSustainMs,
            int peakHoldDecayStepTiers,
            string missedSweetSpotAction,
            bool holdInterruptResetsToPlain,
            bool allowInCalmMode,
            bool suppressHeatInCalmMode,
            bool suppressChaosPayloadInCalmMode,
            int maxHitstopTicks,
            IReadOnlyList<SkillCheckTierConfig> tiers)
        {
            OverchargePolicy = string.IsNullOrEmpty(overchargePolicy) ? "clamp_peak_wobble" : overchargePolicy;
            PeakHoldSustainMs = peakHoldSustainMs < 0 ? 0 : peakHoldSustainMs;
            PeakHoldDecayStepTiers = peakHoldDecayStepTiers < 0 ? 0 : peakHoldDecayStepTiers;
            MissedSweetSpotAction = string.IsNullOrEmpty(missedSweetSpotAction) ? "step_down_one_tier" : missedSweetSpotAction;
            HoldInterruptResetsToPlain = holdInterruptResetsToPlain;
            AllowInCalmMode = allowInCalmMode;
            SuppressHeatInCalmMode = suppressHeatInCalmMode;
            SuppressChaosPayloadInCalmMode = suppressChaosPayloadInCalmMode;
            MaxHitstopTicks = maxHitstopTicks < 0 ? 0 : maxHitstopTicks;
            Tiers = tiers ?? Array.Empty<SkillCheckTierConfig>();
        }

        public static SkillCheckConfig Default => new SkillCheckConfig(
            overchargePolicy: "clamp_peak_wobble",
            peakHoldSustainMs: 1200,
            peakHoldDecayStepTiers: 0,
            missedSweetSpotAction: "step_down_one_tier",
            holdInterruptResetsToPlain: true,
            allowInCalmMode: true,
            suppressHeatInCalmMode: true,
            suppressChaosPayloadInCalmMode: true,
            maxHitstopTicks: 18,
            tiers: new[]
            {
                // Snappy aerial/live-ball cadence so the first sweet spot lands near jump apex
                // before player and ball drift apart.
                new SkillCheckTierConfig(1, "POP!",      105,  620, 35, 78, 3, 1, 10, ReleasePayloadKind.None),
                new SkillCheckTierConfig(2, "SMACK!",    125,  600, 42, 80, 5, 2, 25, ReleasePayloadKind.BallisticDrive),
                new SkillCheckTierConfig(3, "WHAM!",     150,  560, 48, 82, 7, 3, 45, ReleasePayloadKind.ArmoredHeavy),
                new SkillCheckTierConfig(4, "KA-SMACK!", 180,  540, 52, 82, 9, 4, 70, ReleasePayloadKind.ExplosiveRelease),
            });
    }

    public readonly struct DramaWeightsConfig
    {
        public int StationaryKick { get; }
        public int SkillCheckOpened { get; }
        public int SweetSpotHit { get; }
        public int MissedStepDown { get; }
        public int TierMultiplierBonus { get; }
        public int InterruptedNearMiss { get; }

        public DramaWeightsConfig(
            int stationaryKick,
            int skillCheckOpened,
            int sweetSpotHit,
            int missedStepDown,
            int tierMultiplierBonus,
            int interruptedNearMiss)
        {
            StationaryKick = stationaryKick;
            SkillCheckOpened = skillCheckOpened;
            SweetSpotHit = sweetSpotHit;
            MissedStepDown = missedStepDown;
            TierMultiplierBonus = tierMultiplierBonus;
            InterruptedNearMiss = interruptedNearMiss;
        }

        public static DramaWeightsConfig Default => new DramaWeightsConfig(5, 10, 20, 12, 18, 28);
    }

    public readonly struct BallEligibilitySnapshot
    {
        public int HeightCm { get; }
        public int GroundSpeedCmPerSec { get; }
        public int MsSinceLastBounce { get; }
        public bool HasPriorSetupKick { get; }

        public BallEligibilitySnapshot(int heightCm, int groundSpeedCmPerSec, int msSinceLastBounce, bool hasPriorSetupKick)
        {
            HeightCm = heightCm;
            GroundSpeedCmPerSec = groundSpeedCmPerSec;
            MsSinceLastBounce = msSinceLastBounce;
            HasPriorSetupKick = hasPriorSetupKick;
        }
    }

    public readonly struct KickReleaseOutcome
    {
        public KickContext Context { get; }
        public int PowerPct { get; }
        public int TierId { get; }
        public string SmackWord { get; }
        public int SmackScalePct { get; }
        public int DamageMultiplierInt { get; }
        public int HitstopTicks { get; }
        public int HeatSpikeInt { get; }
        public ReleasePayloadKind ReleasePayload { get; }
        public bool WasSweetSpotHit { get; }
        public bool WasSteppedDown { get; }
        public bool WasInterrupted { get; }
        public bool WasCancelled { get; }
        public LiveBallTriggerReason TriggerReason { get; }

        public KickReleaseOutcome(
            KickContext context,
            int powerPct,
            int tierId,
            string smackWord,
            int smackScalePct,
            int damageMultiplierInt,
            int hitstopTicks,
            int heatSpikeInt,
            ReleasePayloadKind releasePayload,
            bool wasSweetSpotHit = false,
            bool wasSteppedDown = false,
            bool wasInterrupted = false,
            bool wasCancelled = false,
            LiveBallTriggerReason triggerReason = LiveBallTriggerReason.None)
        {
            Context = context;
            PowerPct = powerPct;
            TierId = tierId;
            SmackWord = smackWord ?? string.Empty;
            SmackScalePct = smackScalePct;
            DamageMultiplierInt = damageMultiplierInt < 1 ? 1 : damageMultiplierInt;
            HitstopTicks = hitstopTicks < 0 ? 0 : hitstopTicks;
            HeatSpikeInt = heatSpikeInt < 0 ? 0 : heatSpikeInt;
            ReleasePayload = releasePayload;
            WasSweetSpotHit = wasSweetSpotHit;
            WasSteppedDown = wasSteppedDown;
            WasInterrupted = wasInterrupted;
            WasCancelled = wasCancelled;
            TriggerReason = triggerReason;
        }
    }
}
