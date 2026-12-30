namespace BallKick.SimCore.Clock
{
    /// <summary>
    /// Deterministic fixed-timestep accumulator locked to 1/60s by default.
    /// </summary>
    public sealed class FixedTimestepClock
    {
        public const float DefaultFixedDeltaSeconds = 1f / 60f;
        public const int DefaultMaxStepsPerFrame = 8;

        public float FixedDeltaSeconds { get; }
        public int MaxStepsPerFrame { get; }
        public float Accumulator { get; private set; }
        public long TickCount { get; private set; }
        public float ElapsedSeconds => TickCount * FixedDeltaSeconds;

        public FixedTimestepClock(
            float fixedDeltaSeconds = DefaultFixedDeltaSeconds,
            int maxStepsPerFrame = DefaultMaxStepsPerFrame)
        {
            FixedDeltaSeconds = fixedDeltaSeconds > 0f ? fixedDeltaSeconds : DefaultFixedDeltaSeconds;
            MaxStepsPerFrame = maxStepsPerFrame > 0 ? maxStepsPerFrame : DefaultMaxStepsPerFrame;
        }

        public int Advance(float frameDeltaSeconds)
        {
            if (frameDeltaSeconds <= 0f)
            {
                return 0;
            }

            float clampedDelta = frameDeltaSeconds > FixedDeltaSeconds * MaxStepsPerFrame
                ? FixedDeltaSeconds * MaxStepsPerFrame
                : frameDeltaSeconds;

            Accumulator += clampedDelta;
            int steps = 0;

            while (Accumulator + 1e-6f >= FixedDeltaSeconds && steps < MaxStepsPerFrame)
            {
                Accumulator -= FixedDeltaSeconds;
                if (Accumulator < 0f) Accumulator = 0f;
                TickCount += 1;
                steps += 1;
            }

            return steps;
        }

        public void RecordManualTick()
        {
            TickCount += 1;
        }

        public void Reset()
        {
            Accumulator = 0f;
            TickCount = 0;
        }
    }
}
