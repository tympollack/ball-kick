using System;
using BallKick.SimCore.Config;
using BallKick.SimCore.Math;

namespace BallKick.SimCore.Commands
{
    /// <summary>
    /// Resolution-independent LMB drag-to-kick adapter normalized by viewport height
    /// and projected onto the camera's flattened XZ floor plane.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class NormalizedDragAimBuilder
    {
        public DragAimConfig Config { get; private set; }
        public bool IsDragging { get; private set; }
        public bool WasCancelledThisGesture { get; private set; }

        private float _startX;
        private float _startY;
        private float _currentX;
        private float _currentY;
        private float _viewportHeight;
        private long _nextKickId = 1;

        public NormalizedDragAimBuilder(DragAimConfig config)
        {
            Config = config;
        }

        public void UpdateConfig(DragAimConfig config)
        {
            Config = config;
        }

        public void BeginDrag(float screenX, float screenY, float viewportHeight)
        {
            _startX = screenX;
            _startY = screenY;
            _currentX = screenX;
            _currentY = screenY;
            _viewportHeight = viewportHeight > 1f ? viewportHeight : 1080f;
            IsDragging = true;
            WasCancelledThisGesture = false;
        }

        public void UpdateDrag(float screenX, float screenY)
        {
            if (!IsDragging) return;
            _currentX = screenX;
            _currentY = screenY;
        }

        /// <summary>
        /// Clears active drag state immediately (RMB / Escape mid-drag) with zero phantom kicks.
        /// </summary>
        public void Cancel()
        {
            IsDragging = false;
            WasCancelledThisGesture = true;
            _startX = 0f;
            _startY = 0f;
            _currentX = 0f;
            _currentY = 0f;
        }

        public KickCommand Preview(
            SimVec3 cameraForward,
            SimVec3 cameraRight,
            float lateralSpin,
            long timestampMs,
            long kickId = 0)
        {
            if (!IsDragging)
            {
                return KickCommand.Cancelled(kickId, timestampMs);
            }
            return ComputeFromDelta(
                _currentX - _startX,
                _currentY - _startY,
                _viewportHeight,
                cameraForward,
                cameraRight,
                lateralSpin,
                explicitCancel: false,
                timestampMs,
                kickId);
        }

        public KickCommand Release(
            float screenX,
            float screenY,
            SimVec3 cameraForward,
            SimVec3 cameraRight,
            float lateralSpin,
            long timestampMs,
            long? explicitKickId = null)
        {
            if (!IsDragging)
            {
                return KickCommand.Cancelled(explicitKickId ?? 0, timestampMs);
            }

            float dx = screenX - _startX;
            float dy = screenY - _startY;
            float vh = _viewportHeight;
            IsDragging = false;
            WasCancelledThisGesture = false;
            _startX = 0f;
            _startY = 0f;
            _currentX = 0f;
            _currentY = 0f;

            long id = explicitKickId ?? _nextKickId++;
            return ComputeFromDelta(dx, dy, vh, cameraForward, cameraRight, lateralSpin, explicitCancel: false, timestampMs, id);
        }

        public KickCommand ComputeFromDelta(
            float dragX,
            float dragY,
            float viewportHeight,
            SimVec3 cameraForward,
            SimVec3 cameraRight,
            float lateralSpin,
            bool explicitCancel,
            long timestampMs,
            long kickId = 0)
        {
            if (explicitCancel)
            {
                return KickCommand.Cancelled(kickId, timestampMs);
            }

            float safeVh = viewportHeight > 1f ? viewportHeight : 1080f;
            float rawDist = (float)System.Math.Sqrt((dragX * dragX) + (dragY * dragY));
            float distPct = (rawDist / safeVh) * 100f;

            if (distPct < Config.DragDeadzoneViewportHeightPct || rawDist < 1e-4f)
            {
                return KickCommand.Cancelled(kickId, timestampMs);
            }

            float fullPct = Config.FullPowerDragViewportHeightPct > 0 ? Config.FullPowerDragViewportHeightPct : 28f;
            float charge01 = SimVec3.Clamp01(distPct / fullPct);

            SimVec3 aimXZ = ProjectToCameraFloorXZ(dragX, dragY, cameraForward, cameraRight, Config.DragPolarityInverted);
            float loft = (Config.MinLoftPct / 100f) + ((Config.MaxChargeLoftBonusPct / 100f) * charge01);
            SimVec3 dir = new SimVec3(aimXZ.X, loft, aimXZ.Z).Normalized;
            SimVec3 spin = HoldAimKickBuilder.ComputeDefaultSpin(dir, lateralSpin, charge01);

            return new KickCommand(dir, charge01, spin, timestampMs, kickId, isCancelled: false);
        }

        /// <summary>
        /// Projects a 2D screen drag onto the flattened XZ floor plane relative to the active camera.
        /// When dragPolarityInverted is true (slingshot pull-back), pulling down/left kicks forward/right.
        /// </summary>
        public static SimVec3 ProjectToCameraFloorXZ(
            float dragX,
            float dragY,
            SimVec3 cameraForward,
            SimVec3 cameraRight,
            bool dragPolarityInverted)
        {
            SimVec3 fwdXZ = new SimVec3(cameraForward.X, 0f, cameraForward.Z);
            if (fwdXZ.SqrMagnitude < 1e-6f) fwdXZ = SimVec3.Forward;
            else fwdXZ = fwdXZ.Normalized;

            SimVec3 rightXZ = new SimVec3(cameraRight.X, 0f, cameraRight.Z);
            if (rightXZ.SqrMagnitude < 1e-6f) rightXZ = new SimVec3(fwdXZ.Z, 0f, -fwdXZ.X);
            else rightXZ = rightXZ.Normalized;

            float sign = dragPolarityInverted ? -1f : 1f;
            SimVec3 worldDrag = (rightXZ * (dragX * sign)) + (fwdXZ * (dragY * sign));
            if (worldDrag.SqrMagnitude < 1e-6f)
            {
                return fwdXZ;
            }
            return worldDrag.Normalized;
        }
    }
}
