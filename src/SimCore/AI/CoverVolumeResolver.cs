using System;
using System.Collections.Generic;
using BallKick.SimCore.Math;
using BallKick.SimCore.Simulation;

namespace BallKick.SimCore.AI
{
    /// <summary>
    /// Computes physical line-of-sight (LOS) cover occlusion from intact non-glass
    /// room props so ducking behind a sofa, grill, toolbox, or partition breaks
    /// authority sightlines and drives heat cool-off automatically.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public static class CoverVolumeResolver
    {
        public static bool IsOpaqueCoverProp(PropDefinition prop)
        {
            if (prop == null) return false;
            // Transparent panes / tiny props never conceal a player.
            if (string.Equals(prop.MaterialId, "glass", StringComparison.OrdinalIgnoreCase)) return false;
            float height = prop.HalfExtents.Y * 2f;
            float width = System.Math.Max(prop.HalfExtents.X, prop.HalfExtents.Z) * 2f;
            return height >= 0.65f && width >= 0.55f;
        }

        public static bool IsLineOfSightBlocked(
            SimVec3 observerPos,
            SimVec3 targetPos,
            IReadOnlyList<PropDefinition> props,
            Func<int, bool> isShattered = null)
        {
            if (props == null || props.Count == 0) return false;

            float ax = observerPos.X;
            float az = observerPos.Z;
            float bx = targetPos.X;
            float bz = targetPos.Z;

            for (int i = 0; i < props.Count; i++)
            {
                if (isShattered != null && isShattered(i)) continue;
                var prop = props[i];
                if (!IsOpaqueCoverProp(prop)) continue;

                // Slight margin so hugging a sofa edge still registers reliably.
                float minX = prop.Center.X - prop.HalfExtents.X;
                float maxX = prop.Center.X + prop.HalfExtents.X;
                float minZ = prop.Center.Z - prop.HalfExtents.Z;
                float maxZ = prop.Center.Z + prop.HalfExtents.Z;

                if (SegmentIntersectsAabbXZ(ax, az, bx, bz, minX, maxX, minZ, maxZ))
                {
                    return true;
                }
            }

            return false;
        }

        public static PropDefinition FindNearestCoverProp(
            SimVec3 playerPos,
            IReadOnlyList<PropDefinition> props,
            Func<int, bool> isShattered = null)
        {
            if (props == null) return null;
            PropDefinition best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < props.Count; i++)
            {
                if (isShattered != null && isShattered(i)) continue;
                var prop = props[i];
                if (!IsOpaqueCoverProp(prop)) continue;
                float dx = prop.Center.X - playerPos.X;
                float dz = prop.Center.Z - playerPos.Z;
                float dSq = dx * dx + dz * dz;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = prop;
                }
            }
            return best;
        }

        private static bool SegmentIntersectsAabbXZ(
            float ax, float az,
            float bx, float bz,
            float minX, float maxX,
            float minZ, float maxZ)
        {
            float dx = bx - ax;
            float dz = bz - az;
            float tMin = 0f;
            float tMax = 1f;

            if (!ClipAxis(ax, dx, minX, maxX, ref tMin, ref tMax)) return false;
            if (!ClipAxis(az, dz, minZ, maxZ, ref tMin, ref tMax)) return false;
            return tMax >= tMin;
        }

        private static bool ClipAxis(float origin, float delta, float minB, float maxB, ref float tMin, ref float tMax)
        {
            if (System.Math.Abs(delta) < 1e-6f)
            {
                return origin >= minB && origin <= maxB;
            }
            float inv = 1f / delta;
            float t1 = (minB - origin) * inv;
            float t2 = (maxB - origin) * inv;
            if (t1 > t2)
            {
                float tmp = t1;
                t1 = t2;
                t2 = tmp;
            }
            tMin = System.Math.Max(tMin, t1);
            tMax = System.Math.Min(tMax, t2);
            return tMax >= tMin;
        }
    }
}
