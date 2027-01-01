using System;
using System.Collections.Generic;

namespace BallKick.SimCore.AI
{
    public enum AuthorityState
    {
        Patrol = 0,
        Warn = 1,
        Chase = 2,
        KneeGrabStagger = 3,
        Recover = 4,
        TicketReset = 5,
    }

    public enum ShinGuardLevel
    {
        None = 0,
        CardboardOne = 1,
        DoubleCardboard = 2,
    }

    public enum AuthorityEventKind
    {
        ChaseStarted = 1,
        KneeHit = 2,
        ShinGuardDeflected = 3,
        ShinGuardEquipped = 4,
        CoverEscaped = 5,
        TicketIssued = 6,
        SquadBailout = 7,
    }

    public sealed class AuthorityProfile
    {
        public string AuthorityId { get; }
        public string RoomTier { get; }
        public string DisplayName { get; }
        public int WindupMs { get; }
        public int ChaseSpeedCmPerSec { get; }
        public int ChaseRingRadiusCm { get; }
        public int SkillCheckRangeCm { get; }
        public int StaggerBaseMs { get; }
        public string HassleAction { get; }
        public string CalmModeBehavior { get; }

        public float ChaseSpeedMps => ChaseSpeedCmPerSec / 100f;
        public float ChaseRingRadiusM => ChaseRingRadiusCm / 100f;
        public float SkillCheckRangeM => SkillCheckRangeCm / 100f;

        public AuthorityProfile(
            string authorityId,
            string roomTier,
            string displayName,
            int windupMs,
            int chaseSpeedCmPerSec,
            int chaseRingRadiusCm,
            int skillCheckRangeCm,
            int staggerBaseMs,
            string hassleAction,
            string calmModeBehavior)
        {
            AuthorityId = authorityId;
            RoomTier = roomTier;
            DisplayName = displayName;
            WindupMs = windupMs < 100 ? 100 : windupMs;
            ChaseSpeedCmPerSec = chaseSpeedCmPerSec < 50 ? 50 : chaseSpeedCmPerSec;
            ChaseRingRadiusCm = chaseRingRadiusCm < 100 ? 100 : chaseRingRadiusCm;
            SkillCheckRangeCm = skillCheckRangeCm < 50 ? 50 : skillCheckRangeCm;
            StaggerBaseMs = staggerBaseMs < 500 ? 500 : staggerBaseMs;
            HassleAction = hassleAction ?? "none";
            CalmModeBehavior = string.IsNullOrEmpty(calmModeBehavior) ? "friendly_wave" : calmModeBehavior;
        }

        public static AuthorityProfile ForRoomTheme(string theme)
        {
            switch (theme)
            {
                case "backyard":
                    return new AuthorityProfile("pap_yard", "yard", "Pap", 1500, 340, 1000, 320, 9000, "fence_fetch_detour", "cheerful_toss_back");
                case "garage":
                    return new AuthorityProfile("watch_block", "culdesac", "Neighborhood Watch", 1200, 385, 1050, 320, 9000, "trash_can_blocker", "thumbs_up_patrol");
                case "park":
                    return new AuthorityProfile("ranger_park", "park", "Park Ranger", 1100, 410, 1200, 330, 8500, "deploy_keep_off_cones", "whistle_greeting");
                case "plaza":
                    return new AuthorityProfile("bikecop_plaza", "plaza", "Bike Cop", 1000, 440, 1300, 340, 9500, "impound_heavy_mod", "bell_ding_salute");
                default:
                    return new AuthorityProfile("mom_den", "den", "Mom", 1400, 360, 900, 310, 8500, "swap_foam_ball", "friendly_wave");
            }
        }
    }

    public readonly struct BallKneeReaction
    {
        public string BallType { get; }
        public int StaggerMs { get; }
        public string Popup { get; }
        public bool CracksGuard { get; }

        public BallKneeReaction(string ballType, int staggerMs, string popup, bool cracksGuard)
        {
            BallType = ballType;
            StaggerMs = staggerMs;
            Popup = popup;
            CracksGuard = cracksGuard;
        }

        public static BallKneeReaction Get(string ballType)
        {
            switch (ballType)
            {
                case "beach": return new BallKneeReaction("beach", 1200, "BONK!", false);
                case "bouncy": return new BallKneeReaction("bouncy", 10500, "DOUBLE-BANK KNEE!", false);
                case "heavy":
                case "armored": return new BallKneeReaction("heavy", 11000, "GEAR SCATTER!", true);
                case "explosive": return new BallKneeReaction("explosive", 10000, "CONFETTI PUFF!", true);
                default: return new BallKneeReaction("soccer", 8500, "OOH, MY KNEE!", false);
            }
        }
    }

    public readonly struct AuthorityTelemetryEvent
    {
        public AuthorityEventKind Kind { get; }
        public string AuthorityId { get; }
        public int ValueInt { get; }
        public int DramaScore { get; }

        public AuthorityTelemetryEvent(AuthorityEventKind kind, string authorityId, int valueInt, int dramaScore)
        {
            Kind = kind;
            AuthorityId = authorityId;
            ValueInt = valueInt;
            DramaScore = dramaScore;
        }
    }

    /// <summary>
    /// Pre-allocated cyclic ring buffer for slapstick authority chase & bailout telemetry.
    /// </summary>
    public sealed class AuthorityTelemetryRingBuffer
    {
        private readonly AuthorityTelemetryEvent[] _buffer;
        private int _writeIndex;
        private int _count;

        public int Count => _count;
        public int Capacity => _buffer.Length;

        public AuthorityTelemetryRingBuffer(int capacity = 64)
        {
            _buffer = new AuthorityTelemetryEvent[capacity < 8 ? 8 : capacity];
        }

        public void Record(AuthorityEventKind kind, string authorityId, int valueInt)
        {
            int drama = kind == AuthorityEventKind.SquadBailout ? 45
                : (kind == AuthorityEventKind.KneeHit ? 30
                : (kind == AuthorityEventKind.ShinGuardDeflected ? 20
                : (kind == AuthorityEventKind.ChaseStarted ? 15 : 10)));
            _buffer[_writeIndex] = new AuthorityTelemetryEvent(kind, authorityId, valueInt, drama);
            _writeIndex = (_writeIndex + 1) % _buffer.Length;
            if (_count < _buffer.Length) _count += 1;
        }

        public AuthorityTelemetryEvent GetAt(int oldestOffset)
        {
            int start = (_writeIndex - _count + _buffer.Length) % _buffer.Length;
            return _buffer[(start + oldestOffset) % _buffer.Length];
        }

        public void Clear()
        {
            _writeIndex = 0;
            _count = 0;
        }
    }
}
