namespace BallKick.SimCore.KickCharge
{
    public enum KickTelemetryEventKind
    {
        KickStationaryCharged = 1,
        SkillCheckOpened = 2,
        SkillCheckSweetSpot = 3,
        SkillCheckMissedStepDown = 4,
        SkillCheckTierReleased = 5,
        SkillCheckInterrupted = 6,
    }

    public readonly struct KickTelemetryEvent
    {
        public KickTelemetryEventKind Kind { get; }
        public int TickInt { get; }
        public int TierId { get; }
        public int PowerPct { get; }
        public int HitstopTicks { get; }
        public ReleasePayloadKind Payload { get; }
        public LiveBallTriggerReason TriggerReason { get; }
        public int DramaScore { get; }

        public KickTelemetryEvent(
            KickTelemetryEventKind kind,
            int tickInt,
            int tierId,
            int powerPct,
            int hitstopTicks,
            ReleasePayloadKind payload,
            LiveBallTriggerReason triggerReason,
            int dramaScore)
        {
            Kind = kind;
            TickInt = tickInt;
            TierId = tierId;
            PowerPct = powerPct;
            HitstopTicks = hitstopTicks;
            Payload = payload;
            TriggerReason = triggerReason;
            DramaScore = dramaScore;
        }
    }

    /// <summary>
    /// Pre-allocated flat cyclic ring buffer capturing kick charge & SMACK! skill-check
    /// telemetry with zero per-tick heap allocations for DramaCast highlight reels.
    /// </summary>
    public sealed class KickTelemetryRingBuffer
    {
        private readonly KickTelemetryEvent[] _buffer;
        private int _writeIndex;
        private int _count;
        public DramaWeightsConfig Weights { get; set; }

        public int Capacity => _buffer.Length;
        public int Count => _count;

        public KickTelemetryRingBuffer(int capacity = 128, DramaWeightsConfig? weights = null)
        {
            _buffer = new KickTelemetryEvent[capacity < 8 ? 8 : capacity];
            Weights = weights ?? DramaWeightsConfig.Default;
        }

        public void Record(
            KickTelemetryEventKind kind,
            int tickInt,
            int tierId,
            int powerPct,
            int hitstopTicks,
            ReleasePayloadKind payload,
            LiveBallTriggerReason triggerReason)
        {
            int drama = ScoreEvent(kind, tierId);
            _buffer[_writeIndex] = new KickTelemetryEvent(kind, tickInt, tierId, powerPct, hitstopTicks, payload, triggerReason, drama);
            _writeIndex = (_writeIndex + 1) % _buffer.Length;
            if (_count < _buffer.Length) _count += 1;
        }

        public KickTelemetryEvent GetAt(int oldestOffset)
        {
            int start = (_writeIndex - _count + _buffer.Length) % _buffer.Length;
            int idx = (start + oldestOffset) % _buffer.Length;
            return _buffer[idx];
        }

        public void Clear()
        {
            _writeIndex = 0;
            _count = 0;
        }

        private int ScoreEvent(KickTelemetryEventKind kind, int tierId)
        {
            switch (kind)
            {
                case KickTelemetryEventKind.SkillCheckOpened: return Weights.SkillCheckOpened;
                case KickTelemetryEventKind.SkillCheckSweetSpot: return Weights.SweetSpotHit + (tierId * Weights.TierMultiplierBonus);
                case KickTelemetryEventKind.SkillCheckMissedStepDown: return Weights.MissedStepDown;
                case KickTelemetryEventKind.SkillCheckTierReleased: return tierId * Weights.TierMultiplierBonus;
                case KickTelemetryEventKind.SkillCheckInterrupted: return Weights.InterruptedNearMiss;
                default: return Weights.StationaryKick;
            }
        }
    }
}
