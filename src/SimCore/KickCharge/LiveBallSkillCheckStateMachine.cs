namespace BallKick.SimCore.KickCharge
{
    public enum SkillCheckState
    {
        Idle = 0,
        Active = 1,
    }

    /// <summary>
    /// Escalating live-ball skill-check state machine (POP! -> SMACK! -> WHAM! -> KA-SMACK!).
    /// Pure integer math: tracks ringProgressPct (0..100), sweet-spot hits, forgiving
    /// step-down misses (never drops the kick), peak clamp vs decay, calm-mode gating,
    /// and authority-bump hold interrupts.
    /// </summary>
    public sealed class LiveBallSkillCheckStateMachine
    {
        public SkillCheckConfig Config { get; private set; }
        public SkillCheckState State { get; private set; } = SkillCheckState.Idle;
        public int ActiveTierIndex { get; private set; } // 0-based into Config.Tiers
        public int RingProgressPct { get; private set; }
        public int CycleElapsedMs { get; private set; }
        public int PeakHoldElapsedMs { get; private set; }
        public int WobbleOffsetPct { get; private set; }
        public LiveBallTriggerReason TriggerReason { get; private set; }

        public bool IsActive => State == SkillCheckState.Active;
        public SkillCheckTierConfig CurrentTier =>
            (Config.Tiers.Count > 0 && ActiveTierIndex >= 0 && ActiveTierIndex < Config.Tiers.Count)
                ? Config.Tiers[ActiveTierIndex]
                : default;

        public LiveBallSkillCheckStateMachine(SkillCheckConfig config)
        {
            Config = config;
        }

        public void UpdateConfig(SkillCheckConfig config)
        {
            Config = config;
        }

        public bool Begin(LiveBallTriggerReason reason, bool chaosEnabled = true, int startTierIndex = 0)
        {
            if (Config.Tiers.Count == 0) return false;
            if (!chaosEnabled && !Config.AllowInCalmMode) return false;

            State = SkillCheckState.Active;
            ActiveTierIndex = ClampIndex(startTierIndex);
            RingProgressPct = 0;
            CycleElapsedMs = 0;
            PeakHoldElapsedMs = 0;
            WobbleOffsetPct = 0;
            TriggerReason = reason;
            return true;
        }

        public void ForceTier(int tierId)
        {
            if (Config.Tiers.Count == 0) return;
            for (int i = 0; i < Config.Tiers.Count; i++)
            {
                if (Config.Tiers[i].TierId == tierId)
                {
                    State = SkillCheckState.Active;
                    ActiveTierIndex = i;
                    RingProgressPct = (Config.Tiers[i].SweetSpotStartPct + Config.Tiers[i].SweetSpotEndPct) / 2;
                    CycleElapsedMs = 0;
                    PeakHoldElapsedMs = 0;
                    return;
                }
            }
        }

        public void AdvanceMs(int deltaMs)
        {
            if (!IsActive || deltaMs <= 0 || Config.Tiers.Count == 0) return;

            var tier = Config.Tiers[ActiveTierIndex];
            CycleElapsedMs += deltaMs;

            bool atPeak = ActiveTierIndex >= Config.Tiers.Count - 1;
            if (atPeak)
            {
                PeakHoldElapsedMs += deltaMs;
                if (Config.PeakHoldDecayStepTiers > 0 && PeakHoldElapsedMs >= Config.PeakHoldSustainMs)
                {
                    ActiveTierIndex = ClampIndex(ActiveTierIndex - Config.PeakHoldDecayStepTiers);
                    PeakHoldElapsedMs = 0;
                    CycleElapsedMs = 0;
                    RingProgressPct = 0;
                    WobbleOffsetPct = 0;
                    return;
                }
                int phase = (PeakHoldElapsedMs / 90) % 2;
                WobbleOffsetPct = phase == 0 ? 8 : -8;
            }
            else
            {
                WobbleOffsetPct = 0;
            }

            if (CycleElapsedMs >= tier.RingCycleMs)
            {
                CycleElapsedMs %= tier.RingCycleMs;
                if (!atPeak)
                {
                    ActiveTierIndex += 1;
                }
            }

            var activeTier = Config.Tiers[ActiveTierIndex];
            RingProgressPct = (CycleElapsedMs * 100) / activeTier.RingCycleMs;
            if (RingProgressPct > 100) RingProgressPct = 100;
        }

        /// <summary>
        /// Advances the timing ring for a chained action-combo skill check.
        /// Unlike free-ramp AdvanceMs, letting the ring run past 100% reports
        /// missedCycle = true so the combo slo-mo ends cleanly on a miss.
        /// </summary>
        public void AdvanceChainMs(int deltaMs, out bool missedCycle)
        {
            missedCycle = false;
            if (!IsActive || deltaMs <= 0 || Config.Tiers.Count == 0) return;

            var tier = Config.Tiers[ActiveTierIndex];
            CycleElapsedMs += deltaMs;
            if (CycleElapsedMs >= tier.RingCycleMs)
            {
                RingProgressPct = 100;
                missedCycle = true;
                return;
            }

            RingProgressPct = (CycleElapsedMs * 100) / tier.RingCycleMs;
            if (RingProgressPct > 100) RingProgressPct = 100;
        }

        /// <summary>
        /// Evaluates a single step inside a successive action-combo skill-check chain.
        /// Returns true if the player hit the sweet spot (advancing to the next tier
        /// or completing the chain at peak tier), or false on a miss (ending the chain).
        /// </summary>
        public bool TryAdvanceChainStep(
            bool chaosEnabled,
            out KickReleaseOutcome stepOutcome,
            out bool chainCompleted,
            bool criticalFailQuirk = false)
        {
            chainCompleted = false;
            if (!IsActive || Config.Tiers.Count == 0)
            {
                stepOutcome = Release(chaosEnabled, criticalFailQuirk);
                return false;
            }

            if (!IsInSweetSpot())
            {
                stepOutcome = Release(chaosEnabled, criticalFailQuirk);
                return false;
            }

            var tier = Config.Tiers[ActiveTierIndex];
            var reason = TriggerReason;
            int dmgMult = criticalFailQuirk ? 1 : tier.DamageMultiplierInt;
            int heat = (!chaosEnabled && Config.SuppressHeatInCalmMode) || criticalFailQuirk ? 0 : tier.HeatSpikeInt;
            int hitstop = tier.HitstopTicks <= Config.MaxHitstopTicks ? tier.HitstopTicks : Config.MaxHitstopTicks;
            var payload = (!chaosEnabled && Config.SuppressChaosPayloadInCalmMode) || criticalFailQuirk ? ReleasePayloadKind.None : tier.ReleasePayload;
            int powerPct = 70 + (tier.TierId * 8);
            if (powerPct > 110) powerPct = 110;

            stepOutcome = new KickReleaseOutcome(
                KickContext.LiveBallSkillCheck,
                powerPct: powerPct,
                tierId: tier.TierId,
                smackWord: tier.SmackWord,
                smackScalePct: tier.SmackScalePct,
                damageMultiplierInt: dmgMult,
                hitstopTicks: hitstop,
                heatSpikeInt: heat,
                releasePayload: payload,
                wasSweetSpotHit: true,
                wasSteppedDown: false,
                triggerReason: reason);

            if (ActiveTierIndex < Config.Tiers.Count - 1)
            {
                ActiveTierIndex += 1;
                CycleElapsedMs = 0;
                PeakHoldElapsedMs = 0;
                RingProgressPct = 0;
                WobbleOffsetPct = 0;
                chainCompleted = false;
                return true;
            }

            Reset();
            chainCompleted = true;
            return true;
        }

        public bool IsInSweetSpot()
        {
            if (!IsActive || Config.Tiers.Count == 0) return false;
            var tier = Config.Tiers[ActiveTierIndex];
            return RingProgressPct >= tier.SweetSpotStartPct && RingProgressPct <= tier.SweetSpotEndPct;
        }

        public KickReleaseOutcome InterruptByHold(bool chaosEnabled)
        {
            var reason = TriggerReason;
            Reset();
            if (chaosEnabled && Config.HoldInterruptResetsToPlain)
            {
                return new KickReleaseOutcome(
                    KickContext.LiveBallSkillCheck,
                    powerPct: 50,
                    tierId: 0,
                    smackWord: string.Empty,
                    smackScalePct: 0,
                    damageMultiplierInt: 1,
                    hitstopTicks: 0,
                    heatSpikeInt: 0,
                    releasePayload: ReleasePayloadKind.None,
                    wasInterrupted: true,
                    triggerReason: reason);
            }

            return new KickReleaseOutcome(
                KickContext.LiveBallSkillCheck,
                powerPct: 50,
                tierId: 0,
                smackWord: string.Empty,
                smackScalePct: 0,
                damageMultiplierInt: 1,
                hitstopTicks: 0,
                heatSpikeInt: 0,
                releasePayload: ReleasePayloadKind.None,
                wasCancelled: true,
                triggerReason: reason);
        }

        public KickReleaseOutcome Release(bool chaosEnabled = true, bool criticalFailQuirk = false)
        {
            if (!IsActive || Config.Tiers.Count == 0)
            {
                Reset();
                return new KickReleaseOutcome(KickContext.StationaryRegular, 22, 0, string.Empty, 0, 1, 0, 0, ReleasePayloadKind.None);
            }

            bool hitSweetSpot = IsInSweetSpot();
            int resolvedIdx = ActiveTierIndex;
            bool steppedDown = false;
            var reason = TriggerReason;

            if (!hitSweetSpot && Config.MissedSweetSpotAction == "step_down_one_tier")
            {
                resolvedIdx -= 1;
                steppedDown = true;
            }

            Reset();

            // Miss at tier 0 (index < 0) drops cleanly to a plain dry kick—never eats the kick.
            if (resolvedIdx < 0)
            {
                return new KickReleaseOutcome(
                    KickContext.LiveBallSkillCheck,
                    powerPct: 68,
                    tierId: 0,
                    smackWord: string.Empty,
                    smackScalePct: 0,
                    damageMultiplierInt: 1,
                    hitstopTicks: 0,
                    heatSpikeInt: 0,
                    releasePayload: ReleasePayloadKind.None,
                    wasSweetSpotHit: false,
                    wasSteppedDown: steppedDown,
                    triggerReason: reason);
            }

            var tier = Config.Tiers[ClampIndex(resolvedIdx)];
            int dmgMult = tier.DamageMultiplierInt;
            int heat = tier.HeatSpikeInt;
            int hitstop = tier.HitstopTicks <= Config.MaxHitstopTicks ? tier.HitstopTicks : Config.MaxHitstopTicks;
            var payload = tier.ReleasePayload;

            if (!chaosEnabled)
            {
                if (Config.SuppressHeatInCalmMode) heat = 0;
                if (Config.SuppressChaosPayloadInCalmMode) payload = ReleasePayloadKind.None;
            }

            // Magic 8-Ball / critical-fail quirk overrides skill multiplier and chaos payload with zero do-over.
            if (criticalFailQuirk)
            {
                dmgMult = 1;
                payload = ReleasePayloadKind.None;
                heat = 0;
            }

            int powerPct = 70 + (tier.TierId * 8);
            if (powerPct > 110) powerPct = 110;

            return new KickReleaseOutcome(
                KickContext.LiveBallSkillCheck,
                powerPct: powerPct,
                tierId: tier.TierId,
                smackWord: tier.SmackWord,
                smackScalePct: tier.SmackScalePct,
                damageMultiplierInt: dmgMult,
                hitstopTicks: hitstop,
                heatSpikeInt: heat,
                releasePayload: payload,
                wasSweetSpotHit: hitSweetSpot,
                wasSteppedDown: steppedDown,
                triggerReason: reason);
        }

        public void Reset()
        {
            State = SkillCheckState.Idle;
            ActiveTierIndex = 0;
            RingProgressPct = 0;
            CycleElapsedMs = 0;
            PeakHoldElapsedMs = 0;
            WobbleOffsetPct = 0;
            TriggerReason = LiveBallTriggerReason.None;
        }

        private int ClampIndex(int idx)
        {
            if (Config.Tiers.Count == 0) return 0;
            if (idx < 0) return 0;
            if (idx >= Config.Tiers.Count) return Config.Tiers.Count - 1;
            return idx;
        }
    }
}
