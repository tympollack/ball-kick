namespace BallKick.SimCore.Skins
{
    public readonly struct SkinTelemetryEvent
    {
        public SkinTelemetryEventKind Kind { get; }
        public string SkinId { get; }
        public int ValueInt { get; }
        public int DramaScore { get; }

        public SkinTelemetryEvent(SkinTelemetryEventKind kind, string skinId, int valueInt, int dramaScore)
        {
            Kind = kind;
            SkinId = skinId;
            ValueInt = valueInt;
            DramaScore = dramaScore;
        }
    }

    /// <summary>
    /// Pre-allocated cyclic ring buffer for Magic 8-Ball fortunes, bursts,
    /// critical-fail quirks, and V2 ghost echoes.
    /// </summary>
    public sealed class SkinTelemetryRingBuffer
    {
        private readonly SkinTelemetryEvent[] _buffer;
        private int _writeIndex;
        private int _count;

        public int Count => _count;
        public int Capacity => _buffer.Length;

        public SkinTelemetryRingBuffer(int capacity = 64)
        {
            _buffer = new SkinTelemetryEvent[capacity < 8 ? 8 : capacity];
        }

        public void Record(SkinTelemetryEventKind kind, string skinId, int valueInt)
        {
            int drama = kind == SkinTelemetryEventKind.CriticalFailQuirk ? 50
                : (kind == SkinTelemetryEventKind.ShellBurst ? 40
                : (kind == SkinTelemetryEventKind.V2GhostEcho ? 25
                : (kind == SkinTelemetryEventKind.FortuneRolled ? 15 : 10)));
            _buffer[_writeIndex] = new SkinTelemetryEvent(kind, skinId, valueInt, drama);
            _writeIndex = (_writeIndex + 1) % _buffer.Length;
            if (_count < _buffer.Length) _count += 1;
        }

        public SkinTelemetryEvent GetAt(int oldestOffset)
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
