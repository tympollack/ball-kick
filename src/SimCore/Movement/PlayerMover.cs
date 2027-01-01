using System;
using System.Collections.Generic;
using BallKick.SimCore.Config;
using BallKick.SimCore.Math;
using BallKick.SimCore.Simulation;

namespace BallKick.SimCore.Movement
{
    /// <summary>
    /// Pure-C# free avatar movement controller for repositioning around rooms,
    /// sliding along walls and intact props, and carrying the live kick tee.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class PlayerMover
    {
        public PlayerMoveConfig Config { get; private set; }
        public SimVec3 Position { get; private set; }
        public SimVec3 FacingDirXZ { get; private set; } = SimVec3.Forward;
        public float CurrentSpeedMps { get; private set; }
        public float VerticalVelocityMps { get; private set; }
        public bool IsGrounded { get; private set; } = true;
        public bool IsAirborne => !IsGrounded;
        public bool IsMoving => CurrentSpeedMps > 0.05f;
        public bool IsSprinting { get; private set; }

        public PlayerMover(PlayerMoveConfig config, SimVec3 spawnPosition)
        {
            Config = config;
            Position = new SimVec3(spawnPosition.X, 0f, spawnPosition.Z);
        }

        public void UpdateConfig(PlayerMoveConfig config)
        {
            Config = config;
        }

        public void Reset(SimVec3 spawnTeePosition, SimVec3 facingDirXZ)
        {
            SimVec3 f = new SimVec3(facingDirXZ.X, 0f, facingDirXZ.Z);
            FacingDirXZ = f.SqrMagnitude > 1e-6f ? f.Normalized : SimVec3.Forward;
            Position = new SimVec3(
                spawnTeePosition.X - (FacingDirXZ.X * Config.BallFollowOffsetM),
                0f,
                spawnTeePosition.Z - (FacingDirXZ.Z * Config.BallFollowOffsetM));
            CurrentSpeedMps = 0f;
            VerticalVelocityMps = 0f;
            IsGrounded = true;
            IsSprinting = false;
        }

        public bool TryJump()
        {
            if (!IsGrounded)
            {
                return false;
            }
            IsGrounded = false;
            VerticalVelocityMps = Config.JumpVelocityMps;
            return true;
        }

        public bool IsWithinComboKickRadius(SimVec3 ballPosition, bool ballInFlight)
        {
            if (!ballInFlight) return false;
            SimVec3 chest = new SimVec3(Position.X, Position.Y + 0.9f, Position.Z);
            return SimVec3.Distance(chest, ballPosition) <= Config.ComboKickRadiusM;
        }

        public void Step(
            float moveRight,
            float moveForward,
            bool sprint,
            SimVec3 cameraForward,
            SimVec3 cameraRight,
            RoomBounds bounds,
            IReadOnlyList<PropDefinition> props,
            Func<int, bool> isShattered,
            float dt,
            bool airHangActive = false)
        {
            if (dt <= 0f)
            {
                return;
            }

            float nextY = Position.Y;
            if (!IsGrounded)
            {
                float g = Config.GravityMps2 * (airHangActive ? Config.AirHangGravityScale : 1.0f);
                VerticalVelocityMps -= g * dt;
                if (airHangActive && VerticalVelocityMps < -0.25f)
                {
                    VerticalVelocityMps = -0.25f;
                }
                nextY += VerticalVelocityMps * dt;
                float maxHeadY = System.Math.Max(0.2f, bounds.Max.Y - 1.75f);
                if (nextY > maxHeadY)
                {
                    nextY = maxHeadY;
                    if (VerticalVelocityMps > 0f) VerticalVelocityMps = 0f;
                }
                if (nextY <= 0f)
                {
                    nextY = 0f;
                    VerticalVelocityMps = 0f;
                    IsGrounded = true;
                }
            }

            float inputLenSq = (moveRight * moveRight) + (moveForward * moveForward);
            if (inputLenSq < 1e-4f)
            {
                CurrentSpeedMps = 0f;
                IsSprinting = false;
                Position = new SimVec3(Position.X, nextY, Position.Z);
                return;
            }

            SimVec3 fwdXZ = new SimVec3(cameraForward.X, 0f, cameraForward.Z);
            fwdXZ = fwdXZ.SqrMagnitude > 1e-6f ? fwdXZ.Normalized : SimVec3.Forward;

            SimVec3 rightXZ = new SimVec3(cameraRight.X, 0f, cameraRight.Z);
            rightXZ = rightXZ.SqrMagnitude > 1e-6f ? rightXZ.Normalized : new SimVec3(fwdXZ.Z, 0f, -fwdXZ.X);

            SimVec3 moveDir = (rightXZ * moveRight) + (fwdXZ * moveForward);
            if (moveDir.SqrMagnitude < 1e-6f)
            {
                CurrentSpeedMps = 0f;
                IsSprinting = false;
                Position = new SimVec3(Position.X, nextY, Position.Z);
                return;
            }
            moveDir = moveDir.Normalized;

            IsSprinting = sprint;
            CurrentSpeedMps = sprint ? Config.SprintSpeedMps : Config.WalkSpeedMps;
            FacingDirXZ = moveDir;

            SimVec3 next = new SimVec3(
                Position.X + (moveDir.X * CurrentSpeedMps * dt),
                0f,
                Position.Z + (moveDir.Z * CurrentSpeedMps * dt));

            float pad = Config.PlayerRadiusM + Config.WallMarginM;
            float minX = bounds.Min.X + pad;
            float maxX = bounds.Max.X - pad;
            float minZ = bounds.Min.Z + pad;
            float maxZ = bounds.Max.Z - pad;

            next = new SimVec3(
                SimVec3.ClampFloat(next.X, minX, maxX),
                0f,
                SimVec3.ClampFloat(next.Z, minZ, maxZ));

            // Circle-vs-AABB push-out against intact props (shattered props can be crossed freely).
            if (props != null)
            {
                float r = Config.PlayerRadiusM;
                for (int i = 0; i < props.Count; i++)
                {
                    if (isShattered != null && isShattered(i)) continue;
                    var p = props[i];
                    // Only collide with props whose bottom touches knee-height or lower.
                    if (p.Center.Y - p.HalfExtents.Y > 1.35f) continue;

                    float pMinX = p.Center.X - p.HalfExtents.X;
                    float pMaxX = p.Center.X + p.HalfExtents.X;
                    float pMinZ = p.Center.Z - p.HalfExtents.Z;
                    float pMaxZ = p.Center.Z + p.HalfExtents.Z;

                    float cx = SimVec3.ClampFloat(next.X, pMinX, pMaxX);
                    float cz = SimVec3.ClampFloat(next.Z, pMinZ, pMaxZ);
                    float dx = next.X - cx;
                    float dz = next.Z - cz;
                    float dSq = (dx * dx) + (dz * dz);

                    if (dSq >= r * r) continue;

                    if (dSq > 1e-6f)
                    {
                        float d = (float)System.Math.Sqrt(dSq);
                        float push = r - d;
                        next = new SimVec3(next.X + (dx / d) * push, 0f, next.Z + (dz / d) * push);
                    }
                    else
                    {
                        // Center is inside AABB: push out along nearest edge.
                        float penL = System.Math.Abs(next.X - pMinX);
                        float penR = System.Math.Abs(pMaxX - next.X);
                        float penB = System.Math.Abs(next.Z - pMinZ);
                        float penT = System.Math.Abs(pMaxZ - next.Z);
                        float minPen = System.Math.Min(System.Math.Min(penL, penR), System.Math.Min(penB, penT));
                        if (minPen == penL) next = new SimVec3(pMinX - r, 0f, next.Z);
                        else if (minPen == penR) next = new SimVec3(pMaxX + r, 0f, next.Z);
                        else if (minPen == penB) next = new SimVec3(next.X, 0f, pMinZ - r);
                        else next = new SimVec3(next.X, 0f, pMaxZ + r);
                    }
                }
            }

            // Final clamp to keep inside room walls after prop push-out.
            Position = new SimVec3(
                SimVec3.ClampFloat(next.X, minX, maxX),
                nextY,
                SimVec3.ClampFloat(next.Z, minZ, maxZ));
        }

        public SimVec3 GetKickOrigin(RoomBounds bounds, float ballRadiusMeters, float teeY)
        {
            float pad = ballRadiusMeters + 0.04f;
            float tx = SimVec3.ClampFloat(Position.X + (FacingDirXZ.X * Config.BallFollowOffsetM), bounds.Min.X + pad, bounds.Max.X - pad);
            float tz = SimVec3.ClampFloat(Position.Z + (FacingDirXZ.Z * Config.BallFollowOffsetM), bounds.Min.Z + pad, bounds.Max.Z - pad);
            return new SimVec3(tx, teeY, tz);
        }
    }
}
