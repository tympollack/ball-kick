using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Skins
{
    public enum ShellWearStage
    {
        Intact = 0,
        HairlineCracks = 1,
        SeepingGoo = 2,
        Burst = 3,
    }

    public enum SkinTelemetryEventKind
    {
        FortuneRolled = 1,
        ShellStageChanged = 2,
        ShellBurst = 3,
        CriticalFailQuirk = 4,
        V2GhostEcho = 5,
        V2GhostExpired = 6,
    }

    public readonly struct SkinPassiveModifiers
    {
        public int ArmorRatingInt { get; }
        public int MassBonusPct { get; }
        public int BounceRetentionPct { get; }
        public int DamageBonusPct { get; }

        public SkinPassiveModifiers(int armorRatingInt, int massBonusPct, int bounceRetentionPct, int damageBonusPct)
        {
            ArmorRatingInt = armorRatingInt < 0 ? 0 : armorRatingInt;
            MassBonusPct = massBonusPct < 10 ? 10 : massBonusPct;
            BounceRetentionPct = bounceRetentionPct < 10 ? 10 : bounceRetentionPct;
            DamageBonusPct = damageBonusPct < 10 ? 10 : damageBonusPct;
        }

        public static SkinPassiveModifiers Plain => new SkinPassiveModifiers(0, 100, 100, 100);
        public static SkinPassiveModifiers MagicEightBall => new SkinPassiveModifiers(25, 115, 96, 110);
    }

    public readonly struct SkinFortune
    {
        public string FortuneId { get; }
        public string TriangleText { get; }
        public string Category { get; }
        public string ModifierType { get; }
        public int MagnitudeInt { get; }
        public int DurationMs { get; }
        public int WeightInt { get; }
        public bool CalmModeAllowed { get; }

        public SkinFortune(
            string fortuneId,
            string triangleText,
            string category,
            string modifierType,
            int magnitudeInt,
            int durationMs,
            int weightInt,
            bool calmModeAllowed)
        {
            FortuneId = fortuneId;
            TriangleText = triangleText;
            Category = category;
            ModifierType = modifierType;
            MagnitudeInt = magnitudeInt;
            DurationMs = durationMs;
            WeightInt = weightInt < 0 ? 0 : weightInt;
            CalmModeAllowed = calmModeAllowed;
        }
    }

    public readonly struct SkillKickFakeoutConfig
    {
        public bool Enabled { get; }
        public int ChancePct { get; }
        public bool AllowInCalmMode { get; }
        public string HeadlineText { get; }
        public int CinematicDurationMs { get; }
        public int BallHitstopTicks { get; }
        public int CriticalFailDamagePct { get; }
        public int HeatSpikeOverrideInt { get; }

        public SkillKickFakeoutConfig(
            bool enabled,
            int chancePct,
            bool allowInCalmMode,
            string headlineText,
            int cinematicDurationMs,
            int ballHitstopTicks,
            int criticalFailDamagePct,
            int heatSpikeOverrideInt)
        {
            Enabled = enabled;
            ChancePct = chancePct < 0 ? 0 : (chancePct > 100 ? 100 : chancePct);
            AllowInCalmMode = allowInCalmMode;
            HeadlineText = string.IsNullOrEmpty(headlineText) ? "TRY AGAIN LATER" : headlineText;
            CinematicDurationMs = cinematicDurationMs < 0 ? 0 : cinematicDurationMs;
            BallHitstopTicks = ballHitstopTicks < 0 ? 0 : ballHitstopTicks;
            CriticalFailDamagePct = criticalFailDamagePct < 0 ? 0 : criticalFailDamagePct;
            HeatSpikeOverrideInt = heatSpikeOverrideInt;
        }

        public static SkillKickFakeoutConfig Default => new SkillKickFakeoutConfig(
            enabled: true,
            chancePct: 12,
            allowInCalmMode: false,
            headlineText: "TRY AGAIN LATER",
            cinematicDurationMs: 1100,
            ballHitstopTicks: 10,
            criticalFailDamagePct: 0,
            heatSpikeOverrideInt: 0);
    }

    public sealed class MagicEightBallConfig
    {
        public string SkinId { get; }
        public string ReplacementBallProfile { get; }
        public SkinPassiveModifiers PassiveModifiers { get; }
        public int MaxIntegrityInt { get; }
        public int DamagePerNormalHitInt { get; }
        public int DamagePerConcreteHitInt { get; }
        public int DamagePerSkillKickInt { get; }
        public int HairlineThresholdPct { get; }
        public int SeepingGooThresholdPct { get; }
        public bool AllowBurstInCalmMode { get; }
        public int GooPuddleRadiusCm { get; }
        public int GooPuddleDurationMs { get; }
        public int GooSlipBoostPct { get; }
        public bool V2GhostModifierEnabled { get; set; }
        public int GhostDurationMs { get; }
        public bool EchoLastFortuneOnFirstBounce { get; }
        public bool PassThroughOneObstacleEnabled { get; }
        public int FortuneCooldownMs { get; }
        public IReadOnlyList<SkinFortune> Fortunes { get; }
        public SkillKickFakeoutConfig SkillKickFakeout { get; }

        public MagicEightBallConfig(
            string skinId = "magic_eight_ball",
            string replacementBallProfile = "soccer",
            SkinPassiveModifiers? passiveModifiers = null,
            int maxIntegrityInt = 100,
            int damagePerNormalHitInt = 12,
            int damagePerConcreteHitInt = 28,
            int damagePerSkillKickInt = 22,
            int hairlineThresholdPct = 65,
            int seepingGooThresholdPct = 30,
            bool allowBurstInCalmMode = false,
            int gooPuddleRadiusCm = 110,
            int gooPuddleDurationMs = 6000,
            int gooSlipBoostPct = 130,
            bool v2GhostModifierEnabled = false,
            int ghostDurationMs = 8000,
            bool echoLastFortuneOnFirstBounce = true,
            bool passThroughOneObstacleEnabled = true,
            int fortuneCooldownMs = 900,
            IReadOnlyList<SkinFortune> fortunes = null,
            SkillKickFakeoutConfig? skillKickFakeout = null)
        {
            SkinId = skinId;
            ReplacementBallProfile = replacementBallProfile;
            PassiveModifiers = passiveModifiers ?? SkinPassiveModifiers.MagicEightBall;
            MaxIntegrityInt = maxIntegrityInt < 1 ? 1 : maxIntegrityInt;
            DamagePerNormalHitInt = damagePerNormalHitInt < 0 ? 0 : damagePerNormalHitInt;
            DamagePerConcreteHitInt = damagePerConcreteHitInt < 0 ? 0 : damagePerConcreteHitInt;
            DamagePerSkillKickInt = damagePerSkillKickInt < 0 ? 0 : damagePerSkillKickInt;
            HairlineThresholdPct = hairlineThresholdPct;
            SeepingGooThresholdPct = seepingGooThresholdPct;
            AllowBurstInCalmMode = allowBurstInCalmMode;
            GooPuddleRadiusCm = gooPuddleRadiusCm;
            GooPuddleDurationMs = gooPuddleDurationMs;
            GooSlipBoostPct = gooSlipBoostPct;
            V2GhostModifierEnabled = v2GhostModifierEnabled;
            GhostDurationMs = ghostDurationMs;
            EchoLastFortuneOnFirstBounce = echoLastFortuneOnFirstBounce;
            PassThroughOneObstacleEnabled = passThroughOneObstacleEnabled;
            FortuneCooldownMs = fortuneCooldownMs;
            Fortunes = fortunes ?? DefaultFortunes();
            SkillKickFakeout = skillKickFakeout ?? SkillKickFakeoutConfig.Default;
        }

        public static IReadOnlyList<SkinFortune> DefaultFortunes() => new[]
        {
            new SkinFortune("outlook_good",     "OUTLOOK GOOD",     "boon",  "damage_pct", 125, 4000, 25, true),
            new SkinFortune("signs_point_yes",  "SIGNS POINT YES",  "boon",  "speed_pct",  120, 3500, 25, true),
            new SkinFortune("concentrate_hard", "CONCENTRATE",      "focus", "bounce_pct", 115, 4000, 20, true),
            new SkinFortune("reply_hazy",       "REPLY HAZY",       "chaos", "spin_pct",   140, 3000, 15, false),
            new SkinFortune("dont_count_on_it", "DON'T COUNT ON IT","chaos", "heat_spike",  15, 2000, 15, false),
        };
    }

    /// <summary>
    /// Three-layer kick stat composition: BaseBallProfile + SkinPassiveModifiers + SkillCheckResult.
    /// Wild skin passives stay active during casual Daily Events (no ranked normalization toggle).
    /// Calm mode (chaosEnabled == false) suppresses chaos-only passives cleanly.
    /// </summary>
    public readonly struct SkinEffectiveKick
    {
        public string SkinId { get; }
        public int DamagePct { get; }
        public int MassPct { get; }
        public int BounceRetentionPct { get; }
        public int ArmorRatingInt { get; }
        public bool WasCriticalFail { get; }

        public SkinEffectiveKick(string skinId, int damagePct, int massPct, int bounceRetentionPct, int armorRatingInt, bool wasCriticalFail)
        {
            SkinId = skinId;
            DamagePct = damagePct;
            MassPct = massPct;
            BounceRetentionPct = bounceRetentionPct;
            ArmorRatingInt = armorRatingInt;
            WasCriticalFail = wasCriticalFail;
        }

        public static SkinEffectiveKick Compose(
            string skinId,
            SkinPassiveModifiers passives,
            int skillDamageMultiplierInt,
            bool chaosEnabled,
            bool isCriticalFail,
            int criticalFailDamagePct = 0)
        {
            if (isCriticalFail)
            {
                return new SkinEffectiveKick(skinId, criticalFailDamagePct, 100, 65, 0, true);
            }

            int dmgBonus = chaosEnabled ? passives.DamageBonusPct : 100;
            int massBonus = chaosEnabled ? passives.MassBonusPct : 100;
            int mult = skillDamageMultiplierInt < 1 ? 1 : skillDamageMultiplierInt;
            return new SkinEffectiveKick(
                skinId,
                damagePct: dmgBonus * mult,
                massPct: massBonus,
                bounceRetentionPct: passives.BounceRetentionPct,
                armorRatingInt: passives.ArmorRatingInt,
                wasCriticalFail: false);
        }
    }
}
