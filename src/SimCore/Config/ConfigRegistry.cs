using System;

namespace BallKick.SimCore.Config
{
    /// <summary>
    /// Whole-number bank-shot bounce, drag, and rest tuning mirroring data/materials.json.
    /// Zero decimal literals live in JSON config; unit conversion occurs strictly here.
    /// </summary>
    public readonly struct BankPhysicsTuning
    {
        public int WallRestitutionPct { get; }
        public int FloorFrictionPct { get; }
        public int LinearDragPctPerSec { get; }
        public int AngularDragPctPerSec { get; }
        public int RestSpeedThresholdCmPerSec { get; }

        public BankPhysicsTuning(
            int wallRestitutionPct,
            int floorFrictionPct,
            int linearDragPctPerSec,
            int angularDragPctPerSec,
            int restSpeedThresholdCmPerSec)
        {
            WallRestitutionPct = ClampInt(wallRestitutionPct, 10, 99);
            FloorFrictionPct = ClampInt(floorFrictionPct, 1, 95);
            LinearDragPctPerSec = ClampInt(linearDragPctPerSec, 1, 200);
            AngularDragPctPerSec = ClampInt(angularDragPctPerSec, 1, 300);
            RestSpeedThresholdCmPerSec = ClampInt(restSpeedThresholdCmPerSec, 5, 300);
        }

        public float WallRestitution => WallRestitutionPct / 100f;
        public float FloorFriction => FloorFrictionPct / 100f;
        public float LinearDragPerSec => LinearDragPctPerSec / 100f;
        public float AngularDragPerSec => AngularDragPctPerSec / 100f;
        public float RestSpeedThresholdMps => RestSpeedThresholdCmPerSec / 100f;

        public static BankPhysicsTuning Default => new BankPhysicsTuning(
            wallRestitutionPct: 72,
            floorFrictionPct: 22,
            linearDragPctPerSec: 18,
            angularDragPctPerSec: 65,
            restSpeedThresholdCmPerSec: 45);

        private static int ClampInt(int v, int min, int max) => v < min ? min : (v > max ? max : v);
    }

    /// <summary>
    /// Whole-number viewport-height normalized drag configuration mirroring data/kick_charge_and_skill_check.json.
    /// </summary>
    public readonly struct DragAimConfig
    {
        public int FullPowerDragViewportHeightPct { get; }
        public int DragDeadzoneViewportHeightPct { get; }
        public bool DragPolarityInverted { get; }
        public int MinLoftPct { get; }
        public int MaxChargeLoftBonusPct { get; }
        public int MaxLateralAimPct { get; }

        public DragAimConfig(
            int fullPowerDragViewportHeightPct,
            int dragDeadzoneViewportHeightPct,
            int dragPolarityInverted,
            int minLoftPct,
            int maxChargeLoftBonusPct,
            int maxLateralAimPct)
        {
            FullPowerDragViewportHeightPct = fullPowerDragViewportHeightPct < 5 ? 5 : fullPowerDragViewportHeightPct;
            DragDeadzoneViewportHeightPct = dragDeadzoneViewportHeightPct < 0 ? 0 : dragDeadzoneViewportHeightPct;
            DragPolarityInverted = dragPolarityInverted != 0;
            MinLoftPct = minLoftPct;
            MaxChargeLoftBonusPct = maxChargeLoftBonusPct;
            MaxLateralAimPct = maxLateralAimPct < 10 ? 10 : (maxLateralAimPct > 100 ? 100 : maxLateralAimPct);
        }

        public static DragAimConfig Default => new DragAimConfig(
            fullPowerDragViewportHeightPct: 28,
            dragDeadzoneViewportHeightPct: 3,
            dragPolarityInverted: 1,
            minLoftPct: 14,
            maxChargeLoftBonusPct: 24,
            maxLateralAimPct: 85);
    }

    /// <summary>
    /// Whole-number over-the-shoulder follow camera configuration mirroring data/dev_overlay_config.json.
    /// </summary>
    public readonly struct CameraFollowConfig
    {
        public int OffsetRightCm { get; }
        public int OffsetUpCm { get; }
        public int OffsetBackCm { get; }
        public int CenterBiasPct { get; }
        public int SmoothSpeedPct { get; }
        public int FovDeg { get; }
        public int LookHeightCm { get; }

        public CameraFollowConfig(
            int offsetRightCm,
            int offsetUpCm,
            int offsetBackCm,
            int centerBiasPct,
            int smoothSpeedPct,
            int fovDeg,
            int lookHeightCm)
        {
            OffsetRightCm = offsetRightCm;
            OffsetUpCm = offsetUpCm;
            OffsetBackCm = offsetBackCm;
            CenterBiasPct = centerBiasPct < 0 ? 0 : (centerBiasPct > 100 ? 100 : centerBiasPct);
            SmoothSpeedPct = smoothSpeedPct < 50 ? 50 : smoothSpeedPct;
            FovDeg = fovDeg < 35 ? 35 : (fovDeg > 95 ? 95 : fovDeg);
            LookHeightCm = lookHeightCm;
        }

        public float OffsetRightM => OffsetRightCm / 100f;
        public float OffsetUpM => OffsetUpCm / 100f;
        public float OffsetBackM => OffsetBackCm / 100f;
        public float CenterBias01 => CenterBiasPct / 100f;
        public float SmoothSpeed => SmoothSpeedPct / 100f;
        public float LookHeightM => LookHeightCm / 100f;

        public static CameraFollowConfig Default => new CameraFollowConfig(
            offsetRightCm: 55,
            offsetUpCm: 245,
            offsetBackCm: 315,
            centerBiasPct: 28,
            smoothSpeedPct: 800,
            fovDeg: 60,
            lookHeightCm: 92);
    }

    /// <summary>
    /// Whole-number daily event sanity guardrails mirroring data/leaderboard_config.json.
    /// Ball-Kick uses casual Daily Events with one shared room per window (no ranked ladders).
    /// </summary>
    public readonly struct DailyEventRulesConfig
    {
        public int ResetUtcHour { get; }
        public bool AllowUnlimitedDropIns { get; }
        public int DailyCountedRunsCap { get; }
        public int AntiSpikeMaxDamagePerRun { get; }
        public int EmptyBoardParScoreInt { get; }
        public int MaxVisibleBalls { get; }
        public int SceneHpScalePct { get; }

        public DailyEventRulesConfig(
            int resetUtcHour,
            int allowUnlimitedDropIns,
            int dailyCountedRunsCap,
            int antiSpikeMaxDamagePerRun,
            int emptyBoardParScoreInt,
            int maxVisibleBalls = 24,
            int sceneHpScalePct = 100)
        {
            ResetUtcHour = resetUtcHour < 0 ? 0 : (resetUtcHour > 23 ? 23 : resetUtcHour);
            AllowUnlimitedDropIns = allowUnlimitedDropIns != 0;
            DailyCountedRunsCap = dailyCountedRunsCap < 0 ? 0 : dailyCountedRunsCap;
            AntiSpikeMaxDamagePerRun = antiSpikeMaxDamagePerRun < 100 ? 100 : antiSpikeMaxDamagePerRun;
            EmptyBoardParScoreInt = emptyBoardParScoreInt < 0 ? 0 : emptyBoardParScoreInt;
            MaxVisibleBalls = maxVisibleBalls < 1 ? 1 : maxVisibleBalls;
            SceneHpScalePct = sceneHpScalePct < 10 ? 10 : sceneHpScalePct;
        }

        public static DailyEventRulesConfig Default => new DailyEventRulesConfig(
            resetUtcHour: 0,
            allowUnlimitedDropIns: 1,
            dailyCountedRunsCap: 0,
            antiSpikeMaxDamagePerRun: 25000,
            emptyBoardParScoreInt: 1200,
            maxVisibleBalls: 24,
            sceneHpScalePct: 100);
    }

    /// <summary>
    /// Whole-number free avatar movement configuration mirroring data/dev_overlay_config.json.
    /// </summary>
    public readonly struct PlayerMoveConfig
    {
        public int WalkSpeedCmPerSec { get; }
        public int SprintSpeedCmPerSec { get; }
        public int PlayerRadiusCm { get; }
        public int BallFollowOffsetCm { get; }
        public int WallMarginCm { get; }
        public int JumpVelocityCmPerSec { get; }
        public int GravityCmPerSec2 { get; }
        public int ComboKickRadiusCm { get; }
        public int AirHangGravityPct { get; }
        public int AirComboBonusMultiplierInt { get; }

        public PlayerMoveConfig(
            int walkSpeedCmPerSec,
            int sprintSpeedCmPerSec,
            int playerRadiusCm,
            int ballFollowOffsetCm,
            int wallMarginCm,
            int jumpVelocityCmPerSec = 720,
            int gravityCmPerSec2 = 1950,
            int comboKickRadiusCm = 260,
            int airHangGravityPct = 35,
            int airComboBonusMultiplierInt = 1)
        {
            WalkSpeedCmPerSec = walkSpeedCmPerSec < 50 ? 50 : walkSpeedCmPerSec;
            SprintSpeedCmPerSec = sprintSpeedCmPerSec < WalkSpeedCmPerSec ? WalkSpeedCmPerSec : sprintSpeedCmPerSec;
            PlayerRadiusCm = playerRadiusCm < 15 ? 15 : playerRadiusCm;
            BallFollowOffsetCm = ballFollowOffsetCm < 25 ? 25 : ballFollowOffsetCm;
            WallMarginCm = wallMarginCm < 0 ? 0 : wallMarginCm;
            JumpVelocityCmPerSec = jumpVelocityCmPerSec < 100 ? 100 : jumpVelocityCmPerSec;
            GravityCmPerSec2 = gravityCmPerSec2 < 200 ? 200 : gravityCmPerSec2;
            ComboKickRadiusCm = comboKickRadiusCm < 50 ? 50 : comboKickRadiusCm;
            AirHangGravityPct = airHangGravityPct < 0 ? 0 : (airHangGravityPct > 100 ? 100 : airHangGravityPct);
            AirComboBonusMultiplierInt = airComboBonusMultiplierInt < 0 ? 0 : airComboBonusMultiplierInt;
        }

        public float WalkSpeedMps => WalkSpeedCmPerSec / 100f;
        public float SprintSpeedMps => SprintSpeedCmPerSec / 100f;
        public float PlayerRadiusM => PlayerRadiusCm / 100f;
        public float BallFollowOffsetM => BallFollowOffsetCm / 100f;
        public float WallMarginM => WallMarginCm / 100f;
        public float JumpVelocityMps => JumpVelocityCmPerSec / 100f;
        public float GravityMps2 => GravityCmPerSec2 / 100f;
        public float ComboKickRadiusM => ComboKickRadiusCm / 100f;
        public float AirHangGravityScale => AirHangGravityPct / 100f;

        public static PlayerMoveConfig Default => new PlayerMoveConfig(
            walkSpeedCmPerSec: 420,
            sprintSpeedCmPerSec: 660,
            playerRadiusCm: 34,
            ballFollowOffsetCm: 58,
            wallMarginCm: 12,
            jumpVelocityCmPerSec: 720,
            gravityCmPerSec2: 1950,
            comboKickRadiusCm: 260,
            airHangGravityPct: 35,
            airComboBonusMultiplierInt: 1);
    }

    /// <summary>
    /// Authoritative pure-C# registry holding active integer configs and tracking
    /// whether any live playtest/DevOverlay tuning knob has switched the run to Sandbox / Tuned.
    /// </summary>
    public sealed class ConfigRegistry
    {
        public BankPhysicsTuning BankPhysics { get; private set; }
        public DragAimConfig DragAim { get; private set; }
        public CameraFollowConfig CameraFollow { get; private set; }
        public PlayerMoveConfig PlayerMove { get; private set; }
        public DailyEventRulesConfig DailyEventRules { get; private set; }
        public bool IsTuningDirty { get; private set; }

        public event Action Changed = delegate { };

        public ConfigRegistry()
        {
            BankPhysics = BankPhysicsTuning.Default;
            DragAim = DragAimConfig.Default;
            CameraFollow = CameraFollowConfig.Default;
            PlayerMove = PlayerMoveConfig.Default;
            DailyEventRules = DailyEventRulesConfig.Default;
            IsTuningDirty = false;
        }

        public void SetBankPhysics(BankPhysicsTuning tuning, bool markDirty = true)
        {
            BankPhysics = tuning;
            if (markDirty) IsTuningDirty = true;
            Changed?.Invoke();
        }

        public void SetDragAim(DragAimConfig config, bool markDirty = false)
        {
            DragAim = config;
            if (markDirty) IsTuningDirty = true;
            Changed?.Invoke();
        }

        public void SetCameraFollow(CameraFollowConfig config, bool markDirty = false)
        {
            CameraFollow = config;
            if (markDirty) IsTuningDirty = true;
            Changed?.Invoke();
        }

        public void SetPlayerMove(PlayerMoveConfig config, bool markDirty = false)
        {
            PlayerMove = config;
            if (markDirty) IsTuningDirty = true;
            Changed?.Invoke();
        }

        public void SetDailyEventRules(DailyEventRulesConfig rules)
        {
            DailyEventRules = rules;
            Changed?.Invoke();
        }

        public void MarkTuningDirty()
        {
            if (IsTuningDirty) return;
            IsTuningDirty = true;
            Changed?.Invoke();
        }

        public void ResetTuningToDefaults()
        {
            BankPhysics = BankPhysicsTuning.Default;
            DragAim = DragAimConfig.Default;
            CameraFollow = CameraFollowConfig.Default;
            PlayerMove = PlayerMoveConfig.Default;
            IsTuningDirty = false;
            Changed?.Invoke();
        }

        public bool IsDailyEventEligible(int totalDamageUsd)
        {
            if (IsTuningDirty) return false;
            if (totalDamageUsd < 0) return false;
            if (totalDamageUsd > DailyEventRules.AntiSpikeMaxDamagePerRun) return false;
            return true;
        }
    }
}
