using System;

namespace BallKick.SimCore.Math
{
    /// <summary>
    /// Engine-agnostic immutable 3D vector used across SimCore.
    /// </summary>
    public readonly struct SimVec3 : IEquatable<SimVec3>
    {
        public float X { get; }
        public float Y { get; }
        public float Z { get; }

        public static readonly SimVec3 Zero = new SimVec3(0f, 0f, 0f);
        public static readonly SimVec3 Up = new SimVec3(0f, 1f, 0f);
        public static readonly SimVec3 Forward = new SimVec3(0f, 0f, 1f);

        public SimVec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public float SqrMagnitude => (X * X) + (Y * Y) + (Z * Z);
        public float Magnitude => (float)System.Math.Sqrt(SqrMagnitude);

        public SimVec3 Normalized
        {
            get
            {
                float mag = Magnitude;
                return mag > 1e-6f ? new SimVec3(X / mag, Y / mag, Z / mag) : Zero;
            }
        }

        public static SimVec3 operator +(SimVec3 a, SimVec3 b) => new SimVec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static SimVec3 operator -(SimVec3 a, SimVec3 b) => new SimVec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static SimVec3 operator -(SimVec3 a) => new SimVec3(-a.X, -a.Y, -a.Z);
        public static SimVec3 operator *(SimVec3 a, float s) => new SimVec3(a.X * s, a.Y * s, a.Z * s);
        public static SimVec3 operator *(float s, SimVec3 a) => a * s;
        public static SimVec3 operator /(SimVec3 a, float s) => new SimVec3(a.X / s, a.Y / s, a.Z / s);

        public static float Dot(SimVec3 a, SimVec3 b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);

        public static SimVec3 Cross(SimVec3 a, SimVec3 b) => new SimVec3(
            (a.Y * b.Z) - (a.Z * b.Y),
            (a.Z * b.X) - (a.X * b.Z),
            (a.X * b.Y) - (a.Y * b.X));

        public static float Distance(SimVec3 a, SimVec3 b) => (a - b).Magnitude;

        public static SimVec3 Clamp(SimVec3 v, SimVec3 min, SimVec3 max) => new SimVec3(
            ClampFloat(v.X, min.X, max.X),
            ClampFloat(v.Y, min.Y, max.Y),
            ClampFloat(v.Z, min.Z, max.Z));

        public static float ClampFloat(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static float Clamp01(float value) => ClampFloat(value, 0f, 1f);

        public bool Equals(SimVec3 other) =>
            X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

        public override bool Equals(object? obj) => obj is SimVec3 other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(X, Y, Z);

        public override string ToString() => $"({X:F3}, {Y:F3}, {Z:F3})";
    }
}
