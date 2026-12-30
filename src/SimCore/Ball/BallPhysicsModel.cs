using BallKick.SimCore.Commands;
using BallKick.SimCore.Math;

namespace BallKick.SimCore.Ball
{
    public sealed class BallPhysicsConfig
    {
        public float RadiusMeters { get; set; } = 0.18f;
        public float MinLaunchSpeedMps { get; set; } = 5.5f;
        public float MaxLaunchSpeedMps { get; set; } = 21.0f;
        public float ChargeCurveExponent { get; set; } = 1.65f;
        public float GravityMps2 { get; set; } = 18.0f;
        public float AirDrag { get; set; } = 0.16f;
        public float MagnusStrength { get; set; } = 3.2f;
        public float SpinDecay { get; set; } = 0.65f;
        public float RestSpeedThresholdMps { get; set; } = 0.45f;
        public float RestRecallSeconds { get; set; } = 1.35f;
        public float MaxFlightRecallSeconds { get; set; } = 6.5f;
    }

    public readonly struct BallState
    {
        public SimVec3 Position { get; }
        public SimVec3 Velocity { get; }
        public SimVec3 Spin { get; }
        public bool IsInFlight { get; }
        public float FlightSeconds { get; }
        public float RestSeconds { get; }

        public BallState(
            SimVec3 position,
            SimVec3 velocity,
            SimVec3 spin,
            bool isInFlight,
            float flightSeconds,
            float restSeconds)
        {
            Position = position;
            Velocity = velocity;
            Spin = spin;
            IsInFlight = isInFlight;
            FlightSeconds = flightSeconds;
            RestSeconds = restSeconds;
        }
    }

    /// <summary>
    /// Computes non-linear kick launch velocities and Magnus curve/backspin forces.
    /// </summary>
    public static class BallPhysicsModel
    {
        public static float ComputeLaunchSpeed(float charge01, BallPhysicsConfig config)
        {
            float c = SimVec3.Clamp01(charge01);
            float curved = (float)System.Math.Pow(c, config.ChargeCurveExponent);
            return config.MinLaunchSpeedMps + ((config.MaxLaunchSpeedMps - config.MinLaunchSpeedMps) * curved);
        }

        public static SimVec3 ComputeLaunchVelocity(KickCommand command, BallPhysicsConfig config)
        {
            if (command.IsCancelled)
            {
                return SimVec3.Zero;
            }
            float speed = ComputeLaunchSpeed(command.Charge01, config);
            return command.AimDir.Normalized * speed;
        }

        public static SimVec3 ComputeMagnusAcceleration(SimVec3 velocity, SimVec3 spin, BallPhysicsConfig config)
        {
            if (spin.SqrMagnitude < 1e-6f || velocity.SqrMagnitude < 1e-4f)
            {
                return SimVec3.Zero;
            }
            return SimVec3.Cross(spin, velocity) * (config.MagnusStrength * 0.25f);
        }
    }
}
