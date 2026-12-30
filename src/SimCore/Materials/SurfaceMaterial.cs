using BallKick.SimCore.Math;

namespace BallKick.SimCore.Materials
{
    public readonly struct SurfaceMaterial
    {
        public string Id { get; }
        public float Restitution { get; }
        public float RollingFriction { get; }
        public float SpinGrip { get; }
        public float ShatterSpeedMps { get; }
        public bool PassThroughOnShatter { get; }
        public float ShatterSpeedRetention { get; }

        public SurfaceMaterial(
            string id,
            float restitution,
            float rollingFriction,
            float spinGrip,
            float shatterSpeedMps,
            bool passThroughOnShatter = false,
            float shatterSpeedRetention = 1f)
        {
            Id = id;
            Restitution = SimVec3.Clamp01(restitution);
            RollingFriction = SimVec3.Clamp01(rollingFriction);
            SpinGrip = SimVec3.Clamp01(spinGrip);
            ShatterSpeedMps = shatterSpeedMps < 0f ? 0f : shatterSpeedMps;
            PassThroughOnShatter = passThroughOnShatter;
            ShatterSpeedRetention = SimVec3.Clamp01(shatterSpeedRetention);
        }
    }
}
