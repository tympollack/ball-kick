using System.Collections.Generic;
using BallKick.SimCore.Math;
using BallKick.SimCore.Random;
using BallKick.SimCore.Simulation;

namespace BallKick.SimCore.Progression
{
    public readonly struct PracticeTarget
    {
        public int Id { get; }
        public SimVec3 Center { get; }
        public float RadiusMeters { get; }
        public float BullseyeRadiusMeters { get; }

        public PracticeTarget(int id, SimVec3 center, float radiusMeters)
        {
            Id = id;
            Center = center;
            RadiusMeters = radiusMeters < 0.2f ? 0.2f : radiusMeters;
            BullseyeRadiusMeters = RadiusMeters * 0.42f;
        }
    }

    public readonly struct TargetHitResult
    {
        public int TargetId { get; }
        public SimVec3 HitPosition { get; }
        public bool IsBullseye { get; }
        public int XpAwarded { get; }
        public int StreakCount { get; }

        public TargetHitResult(int targetId, SimVec3 hitPosition, bool isBullseye, int xpAwarded, int streakCount)
        {
            TargetId = targetId;
            HitPosition = hitPosition;
            IsBullseye = isBullseye;
            XpAwarded = xpAwarded;
            StreakCount = streakCount;
        }
    }

    /// <summary>
    /// Pure-C# accuracy target practice controller.
    /// Spawns 3 archery bullseye targets inside room bounds, tracks shot accuracy,
    /// streaks, and bullseyes, and awards XP straight into KickerSkillProgression.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class TargetPracticeController
    {
        public const int TargetCount = 3;
        public const int BaseHitXp = 45;
        public const int BullseyeBonusXp = 50;
        public const int StreakStepXp = 10;
        public const int MaxStreakBonusXp = 100;

        private readonly List<PracticeTarget> _targets = new List<PracticeTarget>(TargetCount);
        private int _nextTargetId = 1;
        private int _lastLaunchKickId = -1;
        private int _lastScoredKickId = -1;
        private bool _currentShotScored;

        public IReadOnlyList<PracticeTarget> Targets => _targets;
        public int Hits { get; private set; }
        public int ExtraBounceHits { get; private set; }
        public int Bullseyes { get; private set; }
        public int ShotsTaken { get; private set; }
        public int CurrentStreak { get; private set; }
        public int BestStreak { get; private set; }
        public int TotalPracticeXp { get; private set; }
        public int LastXpAwarded { get; private set; }

        public int HitAccuracyPct => ShotsTaken <= 0 ? 0 : System.Math.Min(100, (Hits * 100) / ShotsTaken);

        public void Reset(RoomBounds bounds, IDeterministicRng rng)
        {
            _targets.Clear();
            _nextTargetId = 1;
            _lastLaunchKickId = -1;
            _lastScoredKickId = -1;
            _currentShotScored = false;
            Hits = 0;
            ExtraBounceHits = 0;
            Bullseyes = 0;
            ShotsTaken = 0;
            CurrentStreak = 0;
            BestStreak = 0;
            TotalPracticeXp = 0;
            LastXpAwarded = 0;

            float width = bounds.Max.X - bounds.Min.X;
            float baseZ = bounds.Max.Z - 0.85f;
            float[] laneFracs = { 0.22f, 0.50f, 0.78f };
            float[] heights = { 1.45f, 1.95f, 1.30f };
            float[] radii = { 0.50f, 0.44f, 0.52f };

            for (int i = 0; i < TargetCount; i++)
            {
                float x = bounds.Min.X + (width * laneFracs[i]);
                float zOff = rng != null ? (rng.NextFloat01() * 1.1f) : 0f;
                var center = ClampTargetCenter(new SimVec3(x, heights[i], baseZ - zOff), bounds, radii[i]);
                _targets.Add(new PracticeTarget(_nextTargetId++, center, radii[i]));
            }
        }

        public void RecordShotLaunched(int kickId)
        {
            if (kickId == _lastLaunchKickId) return;
            if (ShotsTaken > 0 && !_currentShotScored)
            {
                CurrentStreak = 0;
            }
            ShotsTaken++;
            _currentShotScored = false;
            _lastLaunchKickId = kickId;
        }

        public bool TryCheckBallHit(
            SimVec3 ballPos,
            float ballRadiusMeters,
            RoomBounds bounds,
            IDeterministicRng rng,
            out TargetHitResult hit)
        {
            return TryCheckBallHit(ballPos, ballRadiusMeters, bounds, rng, _lastLaunchKickId, out hit);
        }

        public bool TryCheckBallHit(
            SimVec3 ballPos,
            float ballRadiusMeters,
            RoomBounds bounds,
            IDeterministicRng rng,
            int kickId,
            out TargetHitResult hit)
        {
            hit = default;
            for (int i = 0; i < _targets.Count; i++)
            {
                var t = _targets[i];
                float dist = SimVec3.Distance(ballPos, t.Center);
                if (dist > t.RadiusMeters + ballRadiusMeters)
                {
                    continue;
                }

                bool isBullseye = dist <= (t.BullseyeRadiusMeters + (ballRadiusMeters * 0.4f));
                bool countsAsShotHit = kickId > 0 && !_currentShotScored && kickId != _lastScoredKickId;
                int xp;
                if (countsAsShotHit)
                {
                    Hits++;
                    if (isBullseye) Bullseyes++;
                    CurrentStreak++;
                    if (CurrentStreak > BestStreak) BestStreak = CurrentStreak;
                    _currentShotScored = true;
                    _lastScoredKickId = kickId;

                    int streakBonus = (CurrentStreak - 1) * StreakStepXp;
                    if (streakBonus > MaxStreakBonusXp) streakBonus = MaxStreakBonusXp;
                    xp = BaseHitXp + (isBullseye ? BullseyeBonusXp : 0) + streakBonus;
                }
                else
                {
                    // Extra bank-shot or unregistered spawned-ball hit: reward bonus XP without
                    // inflating streak or pushing HitAccuracyPct above 100%.
                    ExtraBounceHits++;
                    xp = BaseHitXp / 2;
                }

                TotalPracticeXp += xp;
                LastXpAwarded = xp;

                hit = new TargetHitResult(t.Id, t.Center, isBullseye, xp, CurrentStreak);
                _targets[i] = SpawnReplacement(bounds, rng, i);
                return true;
            }

            return false;
        }

        private PracticeTarget SpawnReplacement(RoomBounds bounds, IDeterministicRng rng, int laneIndex)
        {
            float width = bounds.Max.X - bounds.Min.X;
            float depth = bounds.Max.Z - bounds.Min.Z;
            float rx = rng != null ? rng.NextFloat01() : ((laneIndex * 0.31f + 0.17f) % 1f);
            float ry = rng != null ? rng.NextFloat01() : 0.45f;
            float rz = rng != null ? rng.NextFloat01() : 0.35f;

            // Keep replacement targets in the mid-to-far half of the room at varied readable heights.
            float radius = 0.40f + ((rng != null ? rng.NextFloat01() : 0.5f) * 0.16f);
            float x = bounds.Min.X + 0.9f + rx * System.Math.Max(1.0f, width - 1.8f);
            float y = bounds.Min.Y + 0.95f + ry * System.Math.Max(0.8f, System.Math.Min(2.4f, bounds.Max.Y - bounds.Min.Y - 1.6f));
            float z = bounds.Min.Z + depth * 0.52f + rz * (depth * 0.38f);
            return new PracticeTarget(_nextTargetId++, ClampTargetCenter(new SimVec3(x, y, z), bounds, radius), radius);
        }

        private static SimVec3 ClampTargetCenter(SimVec3 pos, RoomBounds bounds, float radius)
        {
            float pad = radius + 0.2f;
            return new SimVec3(
                SimVec3.ClampFloat(pos.X, bounds.Min.X + pad, bounds.Max.X - pad),
                SimVec3.ClampFloat(pos.Y, bounds.Min.Y + radius + 0.35f, bounds.Max.Y - pad),
                SimVec3.ClampFloat(pos.Z, bounds.Min.Z + 2.2f, bounds.Max.Z - 0.35f));
        }
    }
}
