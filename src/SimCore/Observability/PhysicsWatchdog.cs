using System;
using System.Collections.Generic;
using BallKick.SimCore.Ball;
using BallKick.SimCore.Math;

namespace BallKick.SimCore.Observability
{
    public enum PhysicsAnomalyKind : byte
    {
        None = 0,
        NonFinitePosition = 1,
        NonFiniteVelocity = 2,
        NonFiniteSpin = 3,
        RunawayVelocity = 4,
        OutOfBoundsCoordinate = 5
    }

    public readonly struct WatchdogCheckResult
    {
        public bool WasRecovered { get; }
        public PhysicsAnomalyKind Anomaly { get; }
        public BallState SafeState { get; }

        public WatchdogCheckResult(bool wasRecovered, PhysicsAnomalyKind anomaly, BallState safeState)
        {
            WasRecovered = wasRecovered;
            Anomaly = anomaly;
            SafeState = safeState;
        }
    }

    /// <summary>
    /// Guards ball physics integration against NaN/Infinity propagation, runaway velocities,
    /// and extreme coordinate drift. Recovers bad balls safely to fallbackPosition and logs
    /// a structured warning without crashing the simulation. Zero UnityEngine imports.
    /// </summary>
    public sealed class PhysicsWatchdog
    {
        public const float DefaultMaxSpeedMps = 120.0f;
        public const float DefaultMaxAbsCoordMeters = 500.0f;

        public float MaxSpeedMps { get; }
        public float MaxAbsCoordMeters { get; }
        public int RecoveryCount { get; private set; }

        private readonly StructuredClientLogger? _logger;

        public PhysicsWatchdog(
            StructuredClientLogger? logger = null,
            float maxSpeedMps = DefaultMaxSpeedMps,
            float maxAbsCoordMeters = DefaultMaxAbsCoordMeters)
        {
            _logger = logger;
            MaxSpeedMps = maxSpeedMps > 1f ? maxSpeedMps : DefaultMaxSpeedMps;
            MaxAbsCoordMeters = maxAbsCoordMeters > 10f ? maxAbsCoordMeters : DefaultMaxAbsCoordMeters;
        }

        public WatchdogCheckResult ValidateAndRecover(
            BallState candidate,
            SimVec3 fallbackPosition,
            int ballId = 0,
            long timestampUnixMs = 0)
        {
            PhysicsAnomalyKind anomaly = DetectAnomaly(candidate);
            if (anomaly == PhysicsAnomalyKind.None)
            {
                return new WatchdogCheckResult(false, PhysicsAnomalyKind.None, candidate);
            }

            RecoveryCount++;
            SimVec3 safePos = IsFinite(fallbackPosition) ? fallbackPosition : SimVec3.Zero;
            var recovered = new BallState(safePos, SimVec3.Zero, SimVec3.Zero, false, 0f, 0f);

            _logger?.Warn(
                "physics_anomaly_recovered",
                new Dictionary<string, object?>
                {
                    ["anomaly"] = anomaly.ToString(),
                    ["ball_id"] = ballId,
                    ["recovery_count"] = RecoveryCount
                },
                timestampUnixMs);

            return new WatchdogCheckResult(true, anomaly, recovered);
        }

        public PhysicsAnomalyKind DetectAnomaly(BallState state)
        {
            if (!IsFinite(state.Position)) return PhysicsAnomalyKind.NonFinitePosition;
            if (!IsFinite(state.Velocity)) return PhysicsAnomalyKind.NonFiniteVelocity;
            if (!IsFinite(state.Spin)) return PhysicsAnomalyKind.NonFiniteSpin;

            float speedSqr = state.Velocity.SqrMagnitude;
            if (speedSqr > MaxSpeedMps * MaxSpeedMps) return PhysicsAnomalyKind.RunawayVelocity;

            if (System.Math.Abs(state.Position.X) > MaxAbsCoordMeters
                || System.Math.Abs(state.Position.Y) > MaxAbsCoordMeters
                || System.Math.Abs(state.Position.Z) > MaxAbsCoordMeters)
            {
                return PhysicsAnomalyKind.OutOfBoundsCoordinate;
            }

            return PhysicsAnomalyKind.None;
        }

        private static bool IsFinite(SimVec3 v) =>
            !float.IsNaN(v.X) && !float.IsInfinity(v.X)
            && !float.IsNaN(v.Y) && !float.IsInfinity(v.Y)
            && !float.IsNaN(v.Z) && !float.IsInfinity(v.Z);
    }
}
