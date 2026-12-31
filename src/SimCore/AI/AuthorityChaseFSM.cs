using BallKick.SimCore.Math;

namespace BallKick.SimCore.AI
{
    /// <summary>
    /// Decoupled pure-C# 4-state+ Benny Hill chase FSM with calm-mode suppression,
    /// chase-ring exit, knee-shot skill-check window, shin-guard adaptation,
    /// line-of-sight cover heat drain, and squad_bailout co-op attribution.
    /// </summary>
    public sealed class AuthorityChaseFSM
    {
        public AuthorityProfile Profile { get; private set; }
        public AuthorityState State { get; private set; } = AuthorityState.Patrol;
        public SimVec3 HomePosition { get; private set; }
        public SimVec3 Position { get; private set; }
        public int HeatPct { get; private set; }
        public int StateTimerMs { get; private set; }
        public bool SkillCheckWindowOpen { get; private set; }
        public int SkillCheckRemainingMs { get; private set; }
        public string TargetPlayerId { get; set; } = "local_player";
        public bool IsHiddenBehindCover { get; set; }
        public string LastPopup { get; private set; } = string.Empty;
        public int TicketsIssued { get; private set; }
        public int BailoutsEarned { get; private set; }
        public string ActiveWindowId { get; set; } = "default_window";
        private float _coverHeatDecayAccum;

        public ShinGuardTracker ShinGuards { get; } = new ShinGuardTracker();
        public AuthorityTelemetryRingBuffer Telemetry { get; } = new AuthorityTelemetryRingBuffer();

        public AuthorityChaseFSM(AuthorityProfile profile, SimVec3 homePosition)
        {
            Profile = profile;
            HomePosition = new SimVec3(homePosition.X, 0f, homePosition.Z);
            Position = HomePosition;
        }

        public void Configure(AuthorityProfile profile, SimVec3 homePosition, string windowId = "default_window")
        {
            Profile = profile;
            HomePosition = new SimVec3(homePosition.X, 0f, homePosition.Z);
            Position = HomePosition;
            ActiveWindowId = windowId;
            State = AuthorityState.Patrol;
            HeatPct = 0;
            StateTimerMs = 0;
            SkillCheckWindowOpen = false;
            SkillCheckRemainingMs = 0;
            IsHiddenBehindCover = false;
            _coverHeatDecayAccum = 0f;
            LastPopup = string.Empty;
        }

        public void AddHeat(int amount, bool chaosEnabled = true)
        {
            if (amount <= 0) return;
            if (!chaosEnabled)
            {
                // Calm mode stays friendly and never triggers aggressive chasing.
                LastPopup = Profile.CalmModeBehavior == "cheerful_toss_back" ? "Here ya go, kid!" : "Nice shot!";
                return;
            }

            HeatPct = System.Math.Min(100, HeatPct + amount);
            if (State == AuthorityState.Patrol && HeatPct >= 35)
            {
                State = AuthorityState.Warn;
                StateTimerMs = Profile.WindupMs;
                LastPopup = "HEY!";
            }
        }

        public void Step(float dt, SimVec3 playerPos, bool chaosEnabled = true)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f) return;
            float clampedDt = dt > 0.2f ? 0.2f : dt;
            int deltaMs = (int)System.Math.Round(clampedDt * 1000f);

            if (!chaosEnabled)
            {
                State = AuthorityState.Patrol;
                HeatPct = 0;
                SkillCheckWindowOpen = false;
                SkillCheckRemainingMs = 0;
                return;
            }

            // Cover cool-off drains heat cleanly and breaks chase (frame-rate independent accumulator).
            if (IsHiddenBehindCover && HeatPct > 0)
            {
                _coverHeatDecayAccum += clampedDt * 32f;
                int drop = (int)_coverHeatDecayAccum;
                if (drop > 0)
                {
                    _coverHeatDecayAccum -= drop;
                    HeatPct = System.Math.Max(0, HeatPct - drop);
                }
                if (HeatPct == 0 && (State == AuthorityState.Warn || State == AuthorityState.Chase))
                {
                    State = AuthorityState.Patrol;
                    SkillCheckWindowOpen = false;
                    SkillCheckRemainingMs = 0;
                    _coverHeatDecayAccum = 0f;
                    LastPopup = "LOST 'EM!";
                    Telemetry.Record(AuthorityEventKind.CoverEscaped, Profile.AuthorityId, 0);
                    return;
                }
            }
            else
            {
                _coverHeatDecayAccum = 0f;
            }

            switch (State)
            {
                case AuthorityState.Patrol:
                    Position = MoveToward(Position, HomePosition, Profile.ChaseSpeedMps * 0.6f * clampedDt);
                    break;

                case AuthorityState.Warn:
                    StateTimerMs -= deltaMs;
                    if (StateTimerMs <= 0)
                    {
                        State = AuthorityState.Chase;
                        LastPopup = "STOP RIGHT THERE!";
                        Telemetry.Record(AuthorityEventKind.ChaseStarted, Profile.AuthorityId, HeatPct);
                    }
                    break;

                case AuthorityState.Chase:
                    float distFromHome = SimVec3.Distance(new SimVec3(playerPos.X, 0f, playerPos.Z), HomePosition);
                    if (distFromHome > Profile.ChaseRingRadiusM || HeatPct <= 0)
                    {
                        State = AuthorityState.Patrol;
                        SkillCheckWindowOpen = false;
                        SkillCheckRemainingMs = 0;
                        LastPopup = "ESCAPED!";
                        Telemetry.Record(AuthorityEventKind.CoverEscaped, Profile.AuthorityId, 0);
                        break;
                    }

                    SimVec3 flatTarget = new SimVec3(playerPos.X, 0f, playerPos.Z);
                    Position = MoveToward(Position, flatTarget, Profile.ChaseSpeedMps * clampedDt);
                    float distToPlayer = SimVec3.Distance(Position, flatTarget);

                    if (!SkillCheckWindowOpen && distToPlayer <= Profile.SkillCheckRangeM)
                    {
                        SkillCheckWindowOpen = true;
                        SkillCheckRemainingMs = 3000;
                        LastPopup = "AIM AT KNEES!";
                    }

                    if (SkillCheckWindowOpen)
                    {
                        SkillCheckRemainingMs -= deltaMs;
                        if (SkillCheckRemainingMs <= 0)
                        {
                            SkillCheckWindowOpen = false;
                            State = AuthorityState.TicketReset;
                            StateTimerMs = 1800;
                            TicketsIssued += 1;
                            LastPopup = "TICKETED!";
                            Telemetry.Record(AuthorityEventKind.TicketIssued, Profile.AuthorityId, TicketsIssued);
                        }
                    }
                    break;

                case AuthorityState.KneeGrabStagger:
                    StateTimerMs -= deltaMs;
                    if (StateTimerMs <= 0)
                    {
                        State = AuthorityState.Recover;
                        StateTimerMs = 1400;
                        var guard = ShinGuards.EscalateAfterKneeHit(ActiveWindowId, Profile.AuthorityId);
                        Telemetry.Record(AuthorityEventKind.ShinGuardEquipped, Profile.AuthorityId, (int)guard);
                        LastPopup = guard == ShinGuardLevel.CardboardOne ? "CARDBOARD ON!" : "DOUBLE SHIN GUARDS!";
                    }
                    break;

                case AuthorityState.Recover:
                case AuthorityState.TicketReset:
                    StateTimerMs -= deltaMs;
                    Position = MoveToward(Position, HomePosition, Profile.ChaseSpeedMps * 0.7f * clampedDt);
                    if (StateTimerMs <= 0)
                    {
                        State = AuthorityState.Patrol;
                        HeatPct = 0;
                        SkillCheckWindowOpen = false;
                    }
                    break;
            }
        }

        public bool TryHitKnees(string ballType, string kickerPlayerId = "local_player", bool doubleBankBonus = false)
        {
            if (State != AuthorityState.Chase && State != AuthorityState.Warn)
            {
                return false;
            }

            var reaction = BallKneeReaction.Get(ballType);
            if (ShinGuards.ResolveKneeImpact(ActiveWindowId, Profile.AuthorityId, reaction.CracksGuard, out _))
            {
                LastPopup = "CARDBOARD!";
                Telemetry.Record(AuthorityEventKind.ShinGuardDeflected, Profile.AuthorityId, 0);
                return false;
            }

            int staggerMs = reaction.StaggerMs + (doubleBankBonus && ballType == "bouncy" ? 2000 : 0);
            State = AuthorityState.KneeGrabStagger;
            StateTimerMs = staggerMs;
            SkillCheckWindowOpen = false;
            SkillCheckRemainingMs = 0;
            LastPopup = reaction.Popup;
            Telemetry.Record(AuthorityEventKind.KneeHit, Profile.AuthorityId, staggerMs);

            if (!string.IsNullOrEmpty(kickerPlayerId) && kickerPlayerId != TargetPlayerId)
            {
                BailoutsEarned += 1;
                LastPopup = "SQUAD BAILOUT!";
                Telemetry.Record(AuthorityEventKind.SquadBailout, Profile.AuthorityId, BailoutsEarned);
            }
            return true;
        }

        public bool IsPapCalmTossBack(bool chaosEnabled) =>
            !chaosEnabled && Profile.CalmModeBehavior == "cheerful_toss_back";

        private static SimVec3 MoveToward(SimVec3 current, SimVec3 target, float maxDelta)
        {
            SimVec3 diff = target - current;
            float dist = diff.Magnitude;
            if (dist <= maxDelta || dist < 1e-5f) return target;
            return current + ((diff / dist) * maxDelta);
        }
    }
}
