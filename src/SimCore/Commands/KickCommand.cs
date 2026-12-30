using BallKick.SimCore.Math;

namespace BallKick.SimCore.Commands
{
    /// <summary>
    /// Unified single-verb kick command produced by touch, mouse, keyboard,
    /// gamepad, or future motion-swing adapters.
    /// </summary>
    public readonly struct KickCommand
    {
        public SimVec3 AimDir { get; }
        public float Charge01 { get; }
        public SimVec3 SpinVec { get; }
        public long TimestampMs { get; }
        public long KickId { get; }
        public bool IsCancelled { get; }

        public KickCommand(
            SimVec3 aimDir,
            float charge01,
            SimVec3 spinVec,
            long timestampMs,
            long kickId,
            bool isCancelled = false)
        {
            AimDir = aimDir.SqrMagnitude > 1e-6f ? aimDir.Normalized : SimVec3.Forward;
            Charge01 = SimVec3.Clamp01(charge01);
            SpinVec = new SimVec3(
                SimVec3.ClampFloat(spinVec.X, -1f, 1f),
                SimVec3.ClampFloat(spinVec.Y, -1f, 1f),
                SimVec3.ClampFloat(spinVec.Z, -1f, 1f));
            TimestampMs = timestampMs < 0 ? 0 : timestampMs;
            KickId = kickId;
            IsCancelled = isCancelled;
        }

        public static KickCommand Cancelled(long kickId, long timestampMs) =>
            new KickCommand(SimVec3.Forward, 0f, SimVec3.Zero, timestampMs, kickId, true);
    }

    public interface IKickInputAdapter
    {
        string AdapterName { get; }
        bool TryDequeueKick(out KickCommand command);
    }

    /// <summary>
    /// Seam for future accelerometer/gyroscope phone-swing kick detection.
    /// </summary>
    public interface IMotionSwingAdapter : IKickInputAdapter
    {
        bool IsSensorAvailable { get; }
        void CalibrateNeutralPose();
    }

    /// <summary>
    /// Default no-op motion adapter for desktop/editor/mock environments.
    /// </summary>
    public sealed class NullMotionSwingAdapter : IMotionSwingAdapter
    {
        public string AdapterName => "null_motion_swing";
        public bool IsSensorAvailable => false;

        public void CalibrateNeutralPose()
        {
        }

        public bool TryDequeueKick(out KickCommand command)
        {
            command = default;
            return false;
        }
    }

    /// <summary>
    /// Tracks a drag/hold gesture with an explicit cancel zone so players can
    /// abort a charged kick cleanly without switching verbs.
    /// </summary>
    public sealed class HoldAimKickBuilder
    {
        public float CancelThreshold { get; }
        public float MaxDragUnits { get; }

        private long _nextKickId = 1;

        public HoldAimKickBuilder(float cancelThreshold = 0.08f, float maxDragUnits = 180f)
        {
            CancelThreshold = SimVec3.Clamp01(cancelThreshold);
            MaxDragUnits = maxDragUnits > 1f ? maxDragUnits : 180f;
        }

        /// <summary>
        /// Computes unified kick spin from lateral side-spin and charge-scaled backspin
        /// around the transverse axis perpendicular to aimDir and Up so centered shots
        /// gain upward Magnus lift without spurious lateral bend.
        /// </summary>
        public static SimVec3 ComputeDefaultSpin(SimVec3 aimDir, float lateralSpin, float charge01)
        {
            SimVec3 dir = aimDir.SqrMagnitude > 1e-6f ? aimDir.Normalized : SimVec3.Forward;
            SimVec3 transverse = SimVec3.Cross(dir, SimVec3.Up);
            if (transverse.SqrMagnitude < 1e-6f)
            {
                transverse = new SimVec3(1f, 0f, 0f);
            }
            else
            {
                transverse = transverse.Normalized;
            }

            // Cross(spin, vel): for dir=(0,0,+1), transverse=Cross(+Z,+Y)=(-1,0,0),
            // so Cross(+transverse, +Z) = (0, +1, 0) (pure upward backspin lift).
            SimVec3 backspin = transverse * (0.15f * SimVec3.Clamp01(charge01));
            float sideY = SimVec3.ClampFloat(lateralSpin, -1f, 1f);
            return new SimVec3(
                SimVec3.ClampFloat(backspin.X, -1f, 1f),
                SimVec3.ClampFloat(sideY + backspin.Y, -1f, 1f),
                SimVec3.ClampFloat(backspin.Z, -1f, 1f));
        }

        /// <summary>
        /// Side-effect-free drag-to-kick conversion shared by aim preview and release
        /// so the rendered arc matches the actual launched shot.
        /// </summary>
        public KickCommand PreviewFromDrag(
            float dragX,
            float dragY,
            float lateralSpin,
            bool explicitCancel,
            long timestampMs,
            long kickId = 0)
        {
            float rawLen = (float)System.Math.Sqrt((dragX * dragX) + (dragY * dragY));
            float charge01 = SimVec3.Clamp01(rawLen / MaxDragUnits);

            if (explicitCancel || charge01 < CancelThreshold)
            {
                return KickCommand.Cancelled(kickId, timestampMs);
            }

            // Convert screen pull-back vector into forward 3D kick direction with mild loft scaled by charge.
            float nx = SimVec3.ClampFloat(dragX / System.Math.Max(rawLen, 1f), -0.85f, 0.85f);
            float nz = 1f;
            float ny = 0.14f + (0.24f * charge01);
            SimVec3 dir = new SimVec3(nx, ny, nz).Normalized;
            SimVec3 spin = ComputeDefaultSpin(dir, lateralSpin, charge01);

            return new KickCommand(dir, charge01, spin, timestampMs, kickId, false);
        }

        public KickCommand BuildFromDrag(
            float dragX,
            float dragY,
            float lateralSpin,
            bool explicitCancel,
            long timestampMs)
        {
            long id = _nextKickId++;
            return PreviewFromDrag(dragX, dragY, lateralSpin, explicitCancel, timestampMs, id);
        }
    }
}
