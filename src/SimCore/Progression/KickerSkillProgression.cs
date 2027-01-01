using System;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Math;
using BallKick.SimCore.Random;

namespace BallKick.SimCore.Progression
{
    public readonly struct KickSkillResult
    {
        public KickCommand AdjustedCommand { get; }
        public float ShankAngleDeg { get; }
        public bool WasShanked { get; }
        public int AppliedMaxPowerPct { get; }

        public KickSkillResult(KickCommand adjustedCommand, float shankAngleDeg, bool wasShanked, int appliedMaxPowerPct)
        {
            AdjustedCommand = adjustedCommand;
            ShankAngleDeg = shankAngleDeg;
            WasShanked = wasShanked;
            AppliedMaxPowerPct = appliedMaxPowerPct;
        }
    }

    /// <summary>
    /// Character kicking skill progression using whole-number XP &amp; levels:
    /// - Lv 1 ("Wobbly Ankles"): under-developed muscles (68% max power, 62% accuracy, 75% hitbox).
    /// - Lv 100 ("Pro Kicker"): 100% power, 98% accuracy, 100% hitbox.
    /// - Lv 125 ("S-Rank Legend"): 110% power, 100% laser accuracy, 118% hitbox — long-haul prestige grind.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class KickerSkillProgression
    {
        public const int ProficientLevel = 100;
        public const int SRankLevel = 125;

        public int TotalXp { get; private set; }
        public int Level { get; private set; } = 1;

        public bool IsPro => Level >= ProficientLevel;
        public bool IsSRank => Level >= SRankLevel;
        public string RankCode => IsSRank ? "S" : (IsPro ? "P" : (Level >= 80 ? "A" : (Level >= 50 ? "B" : (Level >= 20 ? "C" : "D"))));

        public string Title
        {
            get
            {
                if (Level >= SRankLevel) return "S-Rank Legend";
                if (Level >= ProficientLevel) return "Pro Kicker";
                if (Level >= 80) return "Sharp Striker";
                if (Level >= 50) return "Yard Regular";
                if (Level >= 20) return "Growing Leg";
                return "Wobbly Ankles";
            }
        }

        /// <summary>
        /// Max ball launch power percentage: 68% at Lv 1 -> 100% at Lv 100 (Pro) -> 110% at Lv 125 (S-Rank).
        /// </summary>
        public int MaxPowerPct
        {
            get
            {
                if (Level <= 1) return 68;
                if (Level < ProficientLevel)
                {
                    return 68 + ((Level - 1) * 32) / (ProficientLevel - 1);
                }
                if (Level >= SRankLevel) return 110;
                return 100 + ((Level - ProficientLevel) * 10) / (SRankLevel - ProficientLevel);
            }
        }

        /// <summary>
        /// Ball accuracy percentage: 62% at Lv 1 -> 98% at Lv 100 (Pro) -> 100% at Lv 125 (S-Rank).
        /// </summary>
        public int AccuracyPct
        {
            get
            {
                if (Level <= 1) return 62;
                if (Level < ProficientLevel)
                {
                    return 62 + ((Level - 1) * 36) / (ProficientLevel - 1);
                }
                if (Level >= SRankLevel) return 100;
                return 98 + ((Level - ProficientLevel) * 2) / (SRankLevel - ProficientLevel);
            }
        }

        /// <summary>
        /// Effective target hitbox scale percentage: 75% at Lv 1 -> 100% at Lv 100 (Pro) -> 118% at Lv 125 (S-Rank).
        /// </summary>
        public int HitboxScalePct
        {
            get
            {
                if (Level <= 1) return 75;
                if (Level < ProficientLevel)
                {
                    return 75 + ((Level - 1) * 25) / (ProficientLevel - 1);
                }
                if (Level >= SRankLevel) return 118;
                return 100 + ((Level - ProficientLevel) * 18) / (SRankLevel - ProficientLevel);
            }
        }

        public int CurrentLevelFloorXp => XpRequiredForLevel(Level);
        public int NextLevelXp => Level >= SRankLevel ? XpRequiredForLevel(SRankLevel) : XpRequiredForLevel(Level + 1);

        /// <summary>
        /// Smooth 100-level progression curve to reach Pro (100% proficiency = 98,010 XP),
        /// followed by a steep prestige curve to Lv 125 (S-Rank Legend = 791,760 XP).
        /// </summary>
        public static int XpRequiredForLevel(int level)
        {
            if (level <= 1) return 0;
            if (level <= ProficientLevel)
            {
                int n = level - 1;
                return n * n * 10; // Lv 100 = 98,010 XP
            }
            int over = level - ProficientLevel;
            return XpRequiredForLevel(ProficientLevel) + (over * 4000) + (over * over * 950); // Lv 125 = 791,760 XP
        }

        public bool AddXp(int amount)
        {
            if (amount <= 0) return false;
            int prev = Level;
            TotalXp += amount;
            while (Level < SRankLevel && TotalXp >= XpRequiredForLevel(Level + 1))
            {
                Level++;
            }
            return Level > prev;
        }

        public void SetLevelDirect(int level)
        {
            int clamped = level < 1 ? 1 : (level > SRankLevel ? SRankLevel : level);
            Level = clamped;
            TotalXp = XpRequiredForLevel(clamped);
        }

        public void Reset()
        {
            TotalXp = 0;
            Level = 1;
        }

        /// <summary>
        /// Applies the player's muscle power cap and over-swing shank spread to an
        /// outgoing KickCommand. Brand-new players trying to kick full-force suffer
        /// noticeable yaw/loft wobble; S-Rank veterans fire laser-accurate 110% rockets.
        /// </summary>
        public KickSkillResult ApplyToKick(KickCommand cmd, IDeterministicRng rng)
        {
            if (cmd.IsCancelled)
            {
                return new KickSkillResult(cmd, 0f, false, MaxPowerPct);
            }

            float maxScale = MaxPowerPct / 100f;
            // Scale commanded charge smoothly into [0..maxScale] so Lv 1 maxes out at 0.68.
            float effectiveCharge = cmd.Charge01 * maxScale;

            float inaccuracy = (100 - AccuracyPct) / 100f; // 0.38 at Lv 1 -> 0.00 at Lv 25
            // Over-swing penalty spikes sharply above 70% charge!
            float overswing = cmd.Charge01 > 0.70f
                ? 1.0f + ((cmd.Charge01 - 0.70f) / 0.30f) * 1.45f
                : 0.55f + (cmd.Charge01 * 0.64f);

            float maxSpreadDeg = inaccuracy * 22f * overswing;
            float yawDeg = 0f;
            float pitchDeg = 0f;
            if (maxSpreadDeg > 0.15f && rng != null)
            {
                yawDeg = (rng.NextFloat01() * 2f - 1f) * maxSpreadDeg;
                pitchDeg = (rng.NextFloat01() * 2f - 1f) * (maxSpreadDeg * 0.35f);
            }

            SimVec3 dir = cmd.AimDir;
            if (System.Math.Abs(yawDeg) > 0.01f || System.Math.Abs(pitchDeg) > 0.01f)
            {
                float radYaw = yawDeg * (float)(System.Math.PI / 180.0);
                float cos = (float)System.Math.Cos(radYaw);
                float sin = (float)System.Math.Sin(radYaw);
                float rx = dir.X * cos - dir.Z * sin;
                float rz = dir.X * sin + dir.Z * cos;
                float ry = SimVec3.ClampFloat(dir.Y + (pitchDeg * 0.01f), -0.05f, 0.90f);
                dir = new SimVec3(rx, ry, rz).Normalized;
            }

            var adjusted = new KickCommand(dir, SimVec3.Clamp01(effectiveCharge), cmd.SpinVec, cmd.TimestampMs, cmd.KickId, false);
            // Store > 1.0x boost cleanly when S-Rank unlocked via velocity multiplier caller.
            bool shanked = System.Math.Abs(yawDeg) >= 6.0f;
            return new KickSkillResult(adjusted, yawDeg, shanked, MaxPowerPct);
        }

        /// <summary>
        /// Extra launch speed boost above 100% power (for levels 11..25 / S-Rank up to 1.10x).
        /// </summary>
        public float OvercapVelocityMultiplier => MaxPowerPct > 100 ? MaxPowerPct / 100f : 1.0f;
    }
}
