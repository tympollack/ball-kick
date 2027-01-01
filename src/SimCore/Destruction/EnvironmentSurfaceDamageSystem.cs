using System;
using System.Collections.Generic;
using BallKick.SimCore.Math;

namespace BallKick.SimCore.Destruction
{
    public enum EnvironmentSurfaceKind
    {
        Floor = 0,
        Ceiling = 1,
        WallLeft = 2,
        WallRight = 3,
        WallFront = 4,
        WallBack = 5,
    }

    public enum SurfaceDamageStage
    {
        Scuff = 1,
        Dent = 2,
        Crack = 3,
        BreachHole = 4,
    }

    public readonly struct SurfaceDamageSpec
    {
        public string MaterialId { get; }
        public int MaxHp { get; }
        public int DentThresholdPct { get; }
        public int CrackThresholdPct { get; }
        public int DentCostUsd { get; }
        public int RepairCostUsd { get; }

        public SurfaceDamageSpec(
            string materialId,
            int maxHp,
            int dentThresholdPct,
            int crackThresholdPct,
            int dentCostUsd,
            int repairCostUsd)
        {
            MaterialId = materialId;
            MaxHp = maxHp < 10 ? 10 : maxHp;
            DentThresholdPct = dentThresholdPct;
            CrackThresholdPct = crackThresholdPct;
            DentCostUsd = dentCostUsd < 0 ? 0 : dentCostUsd;
            RepairCostUsd = repairCostUsd < DentCostUsd ? DentCostUsd : repairCostUsd;
        }
    }

    public sealed class SurfaceDamageMark
    {
        public int MarkId { get; }
        public EnvironmentSurfaceKind Surface { get; }
        public string MaterialId { get; }
        public SimVec3 Position { get; }
        public SimVec3 Normal { get; }
        public int DamageHp { get; internal set; }
        public int MaxHp { get; }
        public SurfaceDamageStage Stage { get; internal set; }
        public string SourceTag { get; internal set; }
        public int ChargedUsd { get; internal set; }
        public int RadiusCm { get; internal set; }

        internal SurfaceDamageMark(
            int markId,
            EnvironmentSurfaceKind surface,
            string materialId,
            SimVec3 position,
            SimVec3 normal,
            int damageHp,
            int maxHp,
            SurfaceDamageStage stage,
            string sourceTag,
            int chargedUsd,
            int radiusCm)
        {
            MarkId = markId;
            Surface = surface;
            MaterialId = materialId;
            Position = position;
            Normal = normal;
            DamageHp = damageHp;
            MaxHp = maxHp;
            Stage = stage;
            SourceTag = sourceTag;
            ChargedUsd = chargedUsd;
            RadiusCm = radiusCm;
        }
    }

    public readonly struct SurfaceHitOutcome
    {
        public int MarkId { get; }
        public EnvironmentSurfaceKind Surface { get; }
        public string MaterialId { get; }
        public SimVec3 Position { get; }
        public SimVec3 Normal { get; }
        public SurfaceDamageStage PreviousStage { get; }
        public SurfaceDamageStage NewStage { get; }
        public bool Escalated { get; }
        public int DeltaCostUsd { get; }
        public int RadiusCm { get; }
        public string SourceTag { get; }

        public SurfaceHitOutcome(
            int markId,
            EnvironmentSurfaceKind surface,
            string materialId,
            SimVec3 position,
            SimVec3 normal,
            SurfaceDamageStage previousStage,
            SurfaceDamageStage newStage,
            bool escalated,
            int deltaCostUsd,
            int radiusCm,
            string sourceTag)
        {
            MarkId = markId;
            Surface = surface;
            MaterialId = materialId;
            Position = position;
            Normal = normal;
            PreviousStage = previousStage;
            NewStage = newStage;
            Escalated = escalated;
            DeltaCostUsd = deltaCostUsd;
            RadiusCm = radiusCm;
            SourceTag = sourceTag;
        }

        public string BuildLabel()
        {
            string surfaceName = Surface == EnvironmentSurfaceKind.Floor
                ? "Floor"
                : (Surface == EnvironmentSurfaceKind.Ceiling ? "Ceiling" : "Wall");
            if (SourceTag == "explosive")
            {
                return NewStage == SurfaceDamageStage.BreachHole
                    ? $"{surfaceName} Blast Crater"
                    : $"{surfaceName} Scorch Mark";
            }
            switch (NewStage)
            {
                case SurfaceDamageStage.BreachHole:
                    return SourceTag == "armored" ? $"{surfaceName} Punch-Through!" : $"{surfaceName} Hole";
                case SurfaceDamageStage.Crack:
                    return $"{surfaceName} Crack";
                case SurfaceDamageStage.Dent:
                    return $"{surfaceName} Dent";
                default:
                    return $"{surfaceName} Scuff";
            }
        }
    }

    /// <summary>
    /// Tracks progressive environmental wear (scuff -> dent -> crack -> breach hole)
    /// across walls, floors, and ceilings using whole-number HP and repair costs.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class EnvironmentSurfaceDamageSystem
    {
        public int ClusterRadiusCm { get; }
        public int MaxMarksPerRoom { get; }
        public int MinImpactSpeedCmPerSec { get; }

        private readonly Dictionary<string, SurfaceDamageSpec> _specs;
        private readonly List<SurfaceDamageMark> _marks = new List<SurfaceDamageMark>();
        private int _nextMarkId = 1;

        public IReadOnlyList<SurfaceDamageMark> Marks => _marks;
        public int TotalRepairCostUsd { get; private set; }

        public EnvironmentSurfaceDamageSystem(int clusterRadiusCm = 85, int maxMarksPerRoom = 48, int minImpactSpeedCmPerSec = 220)
        {
            ClusterRadiusCm = clusterRadiusCm < 20 ? 20 : clusterRadiusCm;
            MaxMarksPerRoom = maxMarksPerRoom < 4 ? 4 : maxMarksPerRoom;
            MinImpactSpeedCmPerSec = minImpactSpeedCmPerSec < 50 ? 50 : minImpactSpeedCmPerSec;
            _specs = new Dictionary<string, SurfaceDamageSpec>(StringComparer.OrdinalIgnoreCase)
            {
                ["drywall"] = new SurfaceDamageSpec("drywall", 120, 35, 70, 85, 420),
                ["wood"] = new SurfaceDamageSpec("wood", 160, 40, 75, 70, 380),
                ["brick"] = new SurfaceDamageSpec("brick", 260, 45, 80, 110, 650),
                ["turf"] = new SurfaceDamageSpec("turf", 140, 35, 70, 45, 260),
                ["asphalt"] = new SurfaceDamageSpec("asphalt", 240, 45, 80, 90, 520),
                ["chain_link"] = new SurfaceDamageSpec("chain_link", 220, 40, 75, 65, 360),
            };
        }

        public void Reset()
        {
            _marks.Clear();
            TotalRepairCostUsd = 0;
            _nextMarkId = 1;
        }

        public SurfaceDamageSpec GetSpec(string materialId)
        {
            if (!string.IsNullOrEmpty(materialId) && _specs.TryGetValue(materialId, out var spec))
            {
                return spec;
            }
            return _specs["drywall"];
        }

        public bool ApplyImpact(
            EnvironmentSurfaceKind surface,
            string materialId,
            SimVec3 position,
            SimVec3 normal,
            float impactSpeedMps,
            int modifierDamagePct,
            float damageScale,
            string sourceTag,
            out SurfaceHitOutcome outcome)
        {
            outcome = default;
            if (impactSpeedMps * 100f < MinImpactSpeedCmPerSec)
            {
                return false;
            }

            string tag = string.IsNullOrEmpty(sourceTag) ? "plain" : sourceTag;
            var spec = GetSpec(materialId);
            float scale = SimVec3.ClampFloat(damageScale, 0.25f, 2.0f);
            float modMul = (modifierDamagePct < 10 ? 10 : modifierDamagePct) / 100f;

            // Integer HP damage derived from impact speed, modifier archetype, and DamageScale.
            int rawHp = (int)System.Math.Round(impactSpeedMps * 3.1f * modMul * scale);
            if (rawHp < 8) rawHp = 8;

            SurfaceDamageMark target = FindNearbyMark(surface, position);
            bool isNew = target == null;
            SurfaceDamageStage prevStage = isNew ? 0 : target.Stage;

            int newHp = isNew ? System.Math.Min(spec.MaxHp, rawHp) : System.Math.Min(spec.MaxHp, target.DamageHp + rawHp);
            SurfaceDamageStage newStage = ComputeStage(newHp, spec);
            int targetCostUsd = ComputeTargetCostUsd(newStage, spec, tag);
            int radiusCm = ComputeRadiusCm(newStage, tag, modMul);

            int deltaUsd;
            if (isNew)
            {
                if (_marks.Count >= MaxMarksPerRoom)
                {
                    // Recycle oldest non-breach mark first; otherwise oldest mark.
                    int evictIdx = 0;
                    for (int i = 0; i < _marks.Count; i++)
                    {
                        if (_marks[i].Stage != SurfaceDamageStage.BreachHole) { evictIdx = i; break; }
                    }
                    _marks.RemoveAt(evictIdx);
                }

                deltaUsd = targetCostUsd;
                target = new SurfaceDamageMark(
                    _nextMarkId++,
                    surface,
                    spec.MaterialId,
                    position,
                    normal.SqrMagnitude > 1e-6f ? normal.Normalized : SimVec3.Up,
                    newHp,
                    spec.MaxHp,
                    newStage,
                    tag,
                    targetCostUsd,
                    radiusCm);
                _marks.Add(target);
            }
            else
            {
                deltaUsd = targetCostUsd > target.ChargedUsd ? targetCostUsd - target.ChargedUsd : 0;
                target.DamageHp = newHp;
                target.Stage = newStage;
                target.SourceTag = (tag == "explosive" || target.SourceTag == "explosive") ? "explosive" : tag;
                if (radiusCm > target.RadiusCm) target.RadiusCm = radiusCm;
                target.ChargedUsd += deltaUsd;
            }

            TotalRepairCostUsd += deltaUsd;
            bool escalated = isNew || newStage > prevStage || deltaUsd > 0;

            outcome = new SurfaceHitOutcome(
                target.MarkId,
                surface,
                spec.MaterialId,
                target.Position,
                target.Normal,
                prevStage,
                target.Stage,
                escalated,
                deltaUsd,
                target.RadiusCm,
                target.SourceTag);
            return true;
        }

        private SurfaceDamageMark FindNearbyMark(EnvironmentSurfaceKind surface, SimVec3 position)
        {
            float maxDist = ClusterRadiusCm / 100f;
            float maxSq = maxDist * maxDist;
            for (int i = 0; i < _marks.Count; i++)
            {
                var m = _marks[i];
                if (m.Surface != surface) continue;
                float dSq = (m.Position - position).SqrMagnitude;
                if (dSq <= maxSq) return m;
            }
            return null;
        }

        private static SurfaceDamageStage ComputeStage(int hp, SurfaceDamageSpec spec)
        {
            int pct = (hp * 100) / spec.MaxHp;
            if (pct >= 100) return SurfaceDamageStage.BreachHole;
            if (pct >= spec.CrackThresholdPct) return SurfaceDamageStage.Crack;
            if (pct >= spec.DentThresholdPct) return SurfaceDamageStage.Dent;
            return SurfaceDamageStage.Scuff;
        }

        private static int ComputeTargetCostUsd(SurfaceDamageStage stage, SurfaceDamageSpec spec, string sourceTag)
        {
            int baseCost;
            switch (stage)
            {
                case SurfaceDamageStage.BreachHole:
                    baseCost = spec.RepairCostUsd;
                    break;
                case SurfaceDamageStage.Crack:
                    baseCost = (spec.DentCostUsd + spec.RepairCostUsd) / 2;
                    break;
                case SurfaceDamageStage.Dent:
                    baseCost = spec.DentCostUsd;
                    break;
                default:
                    baseCost = System.Math.Max(15, spec.DentCostUsd / 3);
                    break;
            }
            return sourceTag == "explosive" ? (baseCost * 125) / 100 : baseCost;
        }

        private static int ComputeRadiusCm(SurfaceDamageStage stage, string sourceTag, float modMul)
        {
            int baseCm;
            switch (stage)
            {
                case SurfaceDamageStage.BreachHole: baseCm = 62; break;
                case SurfaceDamageStage.Crack: baseCm = 48; break;
                case SurfaceDamageStage.Dent: baseCm = 36; break;
                default: baseCm = 24; break;
            }
            if (sourceTag == "explosive") baseCm = (baseCm * 145) / 100;
            else if (modMul >= 2.0f) baseCm = (baseCm * 125) / 100;
            return baseCm;
        }
    }
}
