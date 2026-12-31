using BallKick.SimCore.Config;
using BallKick.SimCore.Math;
using BallKick.SimCore.Simulation;
using UnityEngine;

namespace BallKick.Game.Client.CameraRig
{
    /// <summary>
    /// Over-the-shoulder 3rd-person follow camera reading strictly whole-number
    /// parameters through ConfigRegistry. Keeps both avatar and opposite/side
    /// bounce walls legible while biasing look-target toward room center during live shots.
    /// </summary>
    public sealed class OverShoulderFollowCamera
    {
        public Vector3 CurrentPosition { get; private set; }
        public Quaternion CurrentRotation { get; private set; }

        private bool _initialized;

        public void SnapToRoom(UnityEngine.Camera cam, CameraFollowConfig cfg, SimVec3 teePos, RoomBounds bounds)
        {
            if (cam == null) return;
            Vector3 desired = ComputeDesiredPosition(cfg, teePos, bounds, Vector3.zero, ballInFlight: false, reduceMotion: true);
            Vector3 look = ComputeLookTarget(cfg, teePos, bounds, new Vector3(teePos.X, teePos.Y, teePos.Z), ballInFlight: false, reduceMotion: true);
            CurrentPosition = desired;
            CurrentRotation = Quaternion.LookRotation((look - desired).normalized, Vector3.up);
            cam.transform.position = CurrentPosition;
            cam.transform.rotation = CurrentRotation;
            cam.fieldOfView = cfg.FovDeg;
            _initialized = true;
        }

        public void UpdateCamera(
            UnityEngine.Camera cam,
            CameraFollowConfig cfg,
            SimVec3 teePos,
            RoomBounds bounds,
            Vector3 ballPos,
            bool ballInFlight,
            float shakeTrauma,
            float fovKick,
            bool reduceMotion,
            float dt)
        {
            if (cam == null) return;
            if (!_initialized)
            {
                SnapToRoom(cam, cfg, teePos, bounds);
            }

            Vector3 desiredPos = ComputeDesiredPosition(cfg, teePos, bounds, ballPos, ballInFlight, reduceMotion);
            Vector3 lookTarget = ComputeLookTarget(cfg, teePos, bounds, ballPos, ballInFlight, reduceMotion);

            float t = Mathf.Clamp01(dt * cfg.SmoothSpeed);
            CurrentPosition = Vector3.Lerp(CurrentPosition, desiredPos, t);

            float shakeAmt = reduceMotion ? 0f : shakeTrauma * shakeTrauma * 0.14f;
            Vector3 shakeOffset = shakeAmt > 0f
                ? new Vector3(Mathf.Sin(Time.unscaledTime * 61f) * shakeAmt, Mathf.Cos(Time.unscaledTime * 73f) * shakeAmt, 0f)
                : Vector3.zero;

            cam.transform.position = CurrentPosition + shakeOffset;

            Quaternion targetRot = Quaternion.LookRotation((lookTarget - cam.transform.position).normalized, Vector3.up);
            CurrentRotation = Quaternion.Slerp(CurrentRotation, targetRot, Mathf.Clamp01(dt * (cfg.SmoothSpeed * 0.85f)));
            cam.transform.rotation = CurrentRotation;

            cam.fieldOfView = cfg.FovDeg + (reduceMotion ? 0f : fovKick);
        }

        private static Vector3 ComputeDesiredPosition(
            CameraFollowConfig cfg,
            SimVec3 teePos,
            RoomBounds bounds,
            Vector3 ballPos,
            bool ballInFlight,
            bool reduceMotion)
        {
            Vector3 basePos = new Vector3(
                teePos.X + cfg.OffsetRightM,
                teePos.Y + cfg.OffsetUpM,
                teePos.Z - cfg.OffsetBackM);

            if (ballInFlight && !reduceMotion)
            {
                basePos.x += Mathf.Clamp(ballPos.x * 0.16f, -0.55f, 0.55f);
                basePos.z += Mathf.Clamp((ballPos.z - teePos.Z) * 0.10f, 0f, 0.55f);
            }

            // Keep inside room walls with slight margin so geometry never clips camera.
            basePos.x = Mathf.Clamp(basePos.x, bounds.Min.X + 0.55f, bounds.Max.X - 0.55f);
            basePos.y = Mathf.Clamp(basePos.y, 0.8f, bounds.Max.Y - 0.35f);
            basePos.z = Mathf.Clamp(basePos.z, bounds.Min.Z - 2.3f, bounds.Max.Z - 1.8f);
            return basePos;
        }

        private static Vector3 ComputeLookTarget(
            CameraFollowConfig cfg,
            SimVec3 teePos,
            RoomBounds bounds,
            Vector3 ballPos,
            bool ballInFlight,
            bool reduceMotion)
        {
            Vector3 roomCenter = new Vector3(
                (bounds.Min.X + bounds.Max.X) * 0.5f,
                cfg.LookHeightM,
                (bounds.Min.Z + bounds.Max.Z) * 0.55f);

            if (ballInFlight && !reduceMotion)
            {
                Vector3 biasedBall = new Vector3(ballPos.x * 0.35f, cfg.LookHeightM, Mathf.Clamp(ballPos.z, bounds.Min.Z + 1.0f, bounds.Max.Z - 0.4f));
                return Vector3.Lerp(roomCenter, biasedBall, 1f - cfg.CenterBias01);
            }

            Vector3 forwardOfPlayer = new Vector3(
                Mathf.Clamp(teePos.X, bounds.Min.X + 0.8f, bounds.Max.X - 0.8f),
                cfg.LookHeightM,
                Mathf.Clamp(teePos.Z + 3.6f, bounds.Min.Z + 1.8f, bounds.Max.Z - 0.25f));
            return Vector3.Lerp(forwardOfPlayer, roomCenter, cfg.CenterBias01);
        }
    }
}
