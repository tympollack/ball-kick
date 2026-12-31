using BallKick.SimCore.Random;

namespace BallKick.SimCore.Skins
{
    public readonly struct CriticalFailResult
    {
        public bool Triggered { get; }
        public string HeadlineText { get; }
        public int CinematicDurationMs { get; }
        public int BallHitstopTicks { get; }
        public bool ClearSkillMultiplier { get; }
        public bool SuppressChaosPayload { get; }
        public int CriticalFailDamagePct { get; }
        public int HeatSpikeOverrideInt { get; }
        public bool AllowDoOverBounce => false; // hard contract: zero do-over!

        public CriticalFailResult(
            bool triggered,
            string headlineText,
            int cinematicDurationMs,
            int ballHitstopTicks,
            int criticalFailDamagePct,
            int heatSpikeOverrideInt)
        {
            Triggered = triggered;
            HeadlineText = headlineText ?? string.Empty;
            CinematicDurationMs = cinematicDurationMs;
            BallHitstopTicks = ballHitstopTicks;
            ClearSkillMultiplier = triggered;
            SuppressChaosPayload = triggered;
            CriticalFailDamagePct = criticalFailDamagePct;
            HeatSpikeOverrideInt = heatSpikeOverrideInt;
        }

        public static CriticalFailResult None => new CriticalFailResult(false, string.Empty, 0, 0, 100, 0);
    }

    /// <summary>
    /// Evaluates the Magic 8-Ball's unforgiving TRY AGAIN LATER critical-fail quirk
    /// strictly on eligible live-ball skill kicks with ZERO do-over bounces or retries.
    /// </summary>
    public static class CriticalFailQuirkResolver
    {
        public static CriticalFailResult Evaluate(
            SkillKickFakeoutConfig cfg,
            bool isLiveBallSkillKick,
            bool chaosEnabled,
            IDeterministicRng rng,
            bool forceTrigger = false)
        {
            if (!isLiveBallSkillKick || !cfg.Enabled)
            {
                return CriticalFailResult.None;
            }
            if (!chaosEnabled && !cfg.AllowInCalmMode && !forceTrigger)
            {
                return CriticalFailResult.None;
            }

            if (forceTrigger || (rng != null && rng.RangeInt(0, 100) < cfg.ChancePct))
            {
                return new CriticalFailResult(
                    triggered: true,
                    headlineText: cfg.HeadlineText,
                    cinematicDurationMs: cfg.CinematicDurationMs,
                    ballHitstopTicks: cfg.BallHitstopTicks,
                    criticalFailDamagePct: cfg.CriticalFailDamagePct,
                    heatSpikeOverrideInt: cfg.HeatSpikeOverrideInt);
            }
            return CriticalFailResult.None;
        }
    }

    public sealed class GhostModifierState
    {
        public bool IsActive { get; private set; }
        public int RemainingMs { get; private set; }
        public string EchoFortuneId { get; private set; } = string.Empty;
        public bool EchoFired { get; private set; }
        public bool PhaseAvailable { get; private set; }

        public void Activate(int durationMs, string lastFortuneId, bool echoEnabled, bool phaseEnabled)
        {
            IsActive = durationMs > 0;
            RemainingMs = durationMs > 0 ? durationMs : 0;
            EchoFortuneId = echoEnabled && !string.IsNullOrEmpty(lastFortuneId) ? lastFortuneId : string.Empty;
            EchoFired = false;
            PhaseAvailable = phaseEnabled;
        }

        public void AdvanceMs(int deltaMs, out bool expiredNow)
        {
            expiredNow = false;
            if (!IsActive || deltaMs <= 0) return;
            RemainingMs -= deltaMs;
            if (RemainingMs <= 0)
            {
                RemainingMs = 0;
                IsActive = false;
                PhaseAvailable = false;
                expiredNow = true;
            }
        }

        public bool TryConsumeFirstBounceEcho(out string fortuneId)
        {
            if (IsActive && !EchoFired && !string.IsNullOrEmpty(EchoFortuneId))
            {
                EchoFired = true;
                fortuneId = EchoFortuneId;
                return true;
            }
            fortuneId = string.Empty;
            return false;
        }

        public bool TryConsumeObstaclePhase()
        {
            if (IsActive && PhaseAvailable)
            {
                PhaseAvailable = false;
                return true;
            }
            return false;
        }
    }

    public readonly struct ReplacementBallResult
    {
        public string ReplacementProfile { get; }
        public string SourceShellId { get; }
        public bool GhostActive { get; }
        public bool EligibleForFinalStraw { get; }

        public ReplacementBallResult(string replacementProfile, string sourceShellId, bool ghostActive)
        {
            ReplacementProfile = replacementProfile;
            SourceShellId = sourceShellId;
            GhostActive = ghostActive;
            EligibleForFinalStraw = true;
        }
    }

    public static class ShellReplacementSpawner
    {
        public static ReplacementBallResult SpawnReplacement(
            MagicEightBallConfig cfg,
            string lastRolledFortuneId,
            GhostModifierState ghostState)
        {
            if (cfg.V2GhostModifierEnabled && ghostState != null)
            {
                ghostState.Activate(
                    cfg.GhostDurationMs,
                    lastRolledFortuneId,
                    cfg.EchoLastFortuneOnFirstBounce,
                    cfg.PassThroughOneObstacleEnabled);
                return new ReplacementBallResult(cfg.ReplacementBallProfile, cfg.SkinId, ghostActive: true);
            }

            return new ReplacementBallResult(cfg.ReplacementBallProfile, cfg.SkinId, ghostActive: false);
        }
    }
}
