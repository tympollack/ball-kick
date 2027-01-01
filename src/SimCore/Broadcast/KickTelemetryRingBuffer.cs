using System;

namespace BallKick.SimCore.Broadcast
{
    public enum TelemetrySampleEventType : byte
    {
        None = 0,
        Kick = 1,
        Bounce = 2,
        PropBreak = 3,
        HazardBonk = 4,
        Explosion = 5,
        AirCombo = 6,
        AuthorityKnee = 7
    }

    public readonly struct KickTelemetrySample
    {
        public readonly int TickIndex;
        public readonly int TimeMs;
        public readonly int KickId;
        public readonly int BallPosXMm;
        public readonly int BallPosYMm;
        public readonly int BallPosZMm;
        public readonly int BallVelXCmS;
        public readonly int BallVelYCmS;
        public readonly int BallVelZCmS;
        public readonly int DamageDeltaUsdCents;
        public readonly byte BounceIndex;
        public readonly TelemetrySampleEventType EventType;

        public KickTelemetrySample(
            int tickIndex,
            int timeMs,
            int kickId,
            int ballPosXMm,
            int ballPosYMm,
            int ballPosZMm,
            int ballVelXCmS,
            int ballVelYCmS,
            int ballVelZCmS,
            int damageDeltaUsdCents,
            byte bounceIndex,
            TelemetrySampleEventType eventType)
        {
            TickIndex = tickIndex;
            TimeMs = timeMs;
            KickId = kickId;
            BallPosXMm = ballPosXMm;
            BallPosYMm = ballPosYMm;
            BallPosZMm = ballPosZMm;
            BallVelXCmS = ballVelXCmS;
            BallVelYCmS = ballVelYCmS;
            BallVelZCmS = ballVelZCmS;
            DamageDeltaUsdCents = damageDeltaUsdCents;
            BounceIndex = bounceIndex;
            EventType = eventType;
        }
    }

    /// <summary>
    /// Pre-allocated cyclic telemetry ring buffer sized for rolling 15-minute captures at 20Hz
    /// (18,000 samples). Uses flat primitive backing arrays for zero heap allocations on sampling ticks.
    /// </summary>
    public sealed class KickTelemetryRingBuffer
    {
        public const int DefaultSampleRateHz = 20;
        public const int DefaultDurationSeconds = 900;
        public const int DefaultCapacity = DefaultSampleRateHz * DefaultDurationSeconds;

        private readonly int[] _tickIndex;
        private readonly int[] _timeMs;
        private readonly int[] _kickId;
        private readonly int[] _posXMm;
        private readonly int[] _posYMm;
        private readonly int[] _posZMm;
        private readonly int[] _velXCmS;
        private readonly int[] _velYCmS;
        private readonly int[] _velZCmS;
        private readonly int[] _damageDeltaCents;
        private readonly byte[] _bounceIndex;
        private readonly byte[] _eventType;

        private int _writeCursor;
        private int _count;
        private long _totalWritten;

        public int Capacity { get; }
        public int Count => _count;
        public long TotalWritten => _totalWritten;
        public int SampleRateHz { get; }

        public KickTelemetryRingBuffer(
            int capacity = DefaultCapacity,
            int sampleRateHz = DefaultSampleRateHz)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
            }
            if (sampleRateHz <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sampleRateHz), "Sample rate must be positive.");
            }

            Capacity = capacity;
            SampleRateHz = sampleRateHz;

            _tickIndex = new int[capacity];
            _timeMs = new int[capacity];
            _kickId = new int[capacity];
            _posXMm = new int[capacity];
            _posYMm = new int[capacity];
            _posZMm = new int[capacity];
            _velXCmS = new int[capacity];
            _velYCmS = new int[capacity];
            _velZCmS = new int[capacity];
            _damageDeltaCents = new int[capacity];
            _bounceIndex = new byte[capacity];
            _eventType = new byte[capacity];
        }

        /// <summary>
        /// Quantizes float meters / m/s inputs directly into integer backing arrays with zero heap allocation.
        /// </summary>
        public void RecordQuantized(
            int tickIndex,
            int timeMs,
            int kickId,
            float posXMeters,
            float posYMeters,
            float posZMeters,
            float velXMps,
            float velYMps,
            float velZMps,
            int damageDeltaUsdCents,
            byte bounceIndex,
            TelemetrySampleEventType eventType)
        {
            RecordRaw(
                tickIndex,
                timeMs,
                kickId,
                QuantizeMm(posXMeters),
                QuantizeMm(posYMeters),
                QuantizeMm(posZMeters),
                QuantizeCmS(velXMps),
                QuantizeCmS(velYMps),
                QuantizeCmS(velZMps),
                damageDeltaUsdCents,
                bounceIndex,
                eventType);
        }

        /// <summary>
        /// Writes pre-quantized primitive fields directly into the cyclic slot with zero heap allocation.
        /// </summary>
        public void RecordRaw(
            int tickIndex,
            int timeMs,
            int kickId,
            int posXMm,
            int posYMm,
            int posZMm,
            int velXCmS,
            int velYCmS,
            int velZCmS,
            int damageDeltaUsdCents,
            byte bounceIndex,
            TelemetrySampleEventType eventType)
        {
            int idx = _writeCursor;
            _tickIndex[idx] = tickIndex;
            _timeMs[idx] = timeMs;
            _kickId[idx] = kickId;
            _posXMm[idx] = posXMm;
            _posYMm[idx] = posYMm;
            _posZMm[idx] = posZMm;
            _velXCmS[idx] = velXCmS;
            _velYCmS[idx] = velYCmS;
            _velZCmS[idx] = velZCmS;
            _damageDeltaCents[idx] = damageDeltaUsdCents;
            _bounceIndex[idx] = bounceIndex;
            _eventType[idx] = (byte)eventType;

            idx++;
            if (idx == Capacity) idx = 0;
            _writeCursor = idx;
            if (_count < Capacity) _count++;
            _totalWritten++;
        }

        /// <summary>
        /// Reads the sample at logical chronological index [0, Count - 1].
        /// </summary>
        public KickTelemetrySample GetChronological(int logicalIndex)
        {
            if (logicalIndex < 0 || logicalIndex >= _count)
            {
                throw new ArgumentOutOfRangeException(nameof(logicalIndex));
            }

            int start = _count < Capacity ? 0 : _writeCursor;
            int physical = start + logicalIndex;
            if (physical >= Capacity) physical -= Capacity;

            return new KickTelemetrySample(
                _tickIndex[physical],
                _timeMs[physical],
                _kickId[physical],
                _posXMm[physical],
                _posYMm[physical],
                _posZMm[physical],
                _velXCmS[physical],
                _velYCmS[physical],
                _velZCmS[physical],
                _damageDeltaCents[physical],
                _bounceIndex[physical],
                (TelemetrySampleEventType)_eventType[physical]);
        }

        /// <summary>
        /// Copies up to destination.Length most recent samples in chronological order without allocating.
        /// </summary>
        public int CopyRecent(KickTelemetrySample[] destination)
        {
            if (destination == null) throw new ArgumentNullException(nameof(destination));
            int toCopy = _count < destination.Length ? _count : destination.Length;
            int offset = _count - toCopy;
            for (int i = 0; i < toCopy; i++)
            {
                destination[i] = GetChronological(offset + i);
            }
            return toCopy;
        }

        public void Clear()
        {
            _writeCursor = 0;
            _count = 0;
            _totalWritten = 0;
        }

        private static int QuantizeMm(float meters)
        {
            if (float.IsNaN(meters) || float.IsInfinity(meters)) return 0;
            double scaled = meters * 1000.0;
            if (scaled > int.MaxValue) return int.MaxValue;
            if (scaled < int.MinValue) return int.MinValue;
            return (int)System.Math.Round(scaled);
        }

        private static int QuantizeCmS(float mps)
        {
            if (float.IsNaN(mps) || float.IsInfinity(mps)) return 0;
            double scaled = mps * 100.0;
            if (scaled > int.MaxValue) return int.MaxValue;
            if (scaled < int.MinValue) return int.MinValue;
            return (int)System.Math.Round(scaled);
        }
    }
}
