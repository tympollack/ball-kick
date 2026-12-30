using System;
using System.Collections.Generic;
using BallKick.SimCore.Math;

namespace BallKick.SimCore.Modifiers
{
    /// <summary>
    /// Whole-number integer ball modifier definition (zero float literals or extra input verbs).
    /// Stacked deterministically by BallModifierPipeline.
    /// </summary>
    public sealed class BallModifierConfig
    {
        public string ModifierId { get; }
        public string Label { get; }
        public int SpeedMultiplierPct { get; }
        public int DragMultiplierPct { get; }
        public int MassMultiplierPct { get; }
        public int KnockbackMultiplierPct { get; }
        public int PierceCount { get; }
        public int PierceSpeedRetentionPct { get; }
        public int ExplosiveRadiusCm { get; }
        public int ExplosiveImpulsePct { get; }
        public int FuseBounces { get; }
        public int MaxChainDepth { get; }
        public string SfxTag { get; }
        public string AssetKey { get; }

        public BallModifierConfig(
            string modifierId,
            string label,
            int speedMultiplierPct = 100,
            int dragMultiplierPct = 100,
            int massMultiplierPct = 100,
            int knockbackMultiplierPct = 100,
            int pierceCount = 0,
            int pierceSpeedRetentionPct = 100,
            int explosiveRadiusCm = 0,
            int explosiveImpulsePct = 0,
            int fuseBounces = 0,
            int maxChainDepth = 0,
            string sfxTag = "sfx_kick_plain",
            string assetKey = "ball.rim.default")
        {
            ModifierId = modifierId;
            Label = label;
            SpeedMultiplierPct = speedMultiplierPct;
            DragMultiplierPct = dragMultiplierPct;
            MassMultiplierPct = massMultiplierPct;
            KnockbackMultiplierPct = knockbackMultiplierPct;
            PierceCount = pierceCount < 0 ? 0 : pierceCount;
            PierceSpeedRetentionPct = pierceSpeedRetentionPct < 0 ? 0 : (pierceSpeedRetentionPct > 100 ? 100 : pierceSpeedRetentionPct);
            ExplosiveRadiusCm = explosiveRadiusCm < 0 ? 0 : explosiveRadiusCm;
            ExplosiveImpulsePct = explosiveImpulsePct < 0 ? 0 : explosiveImpulsePct;
            FuseBounces = fuseBounces < 0 ? 0 : fuseBounces;
            MaxChainDepth = maxChainDepth < 0 ? 0 : maxChainDepth;
            SfxTag = sfxTag;
            AssetKey = assetKey;
        }

        public static BallModifierConfig CreateBallisticDrive() => new BallModifierConfig(
            "ballistic_drive", "Ballistic Drive",
            speedMultiplierPct: 135, dragMultiplierPct: 55, massMultiplierPct: 100,
            knockbackMultiplierPct: 105, pierceCount: 3, pierceSpeedRetentionPct: 88,
            sfxTag: "sfx_kick_ballistic", assetKey: "ball.rim.ballistic");

        public static BallModifierConfig CreateArmoredHeavy() => new BallModifierConfig(
            "armored_heavy", "Armored Heavy",
            speedMultiplierPct: 95, dragMultiplierPct: 105, massMultiplierPct: 240,
            knockbackMultiplierPct: 220, pierceCount: 0, pierceSpeedRetentionPct: 100,
            sfxTag: "sfx_impact_armored_low", assetKey: "ball.rim.armored");

        public static BallModifierConfig CreateExplosiveRelease() => new BallModifierConfig(
            "explosive_release", "Explosive Release",
            speedMultiplierPct: 105, dragMultiplierPct: 100, massMultiplierPct: 120,
            knockbackMultiplierPct: 150, explosiveRadiusCm: 280, explosiveImpulsePct: 180,
            fuseBounces: 2, maxChainDepth: 4,
            sfxTag: "sfx_blast_cartoon_puff", assetKey: "ball.rim.explosive");
    }

    public readonly struct EffectiveBallParams
    {
        public int SpeedMultiplierPct { get; }
        public int DragMultiplierPct { get; }
        public int MassMultiplierPct { get; }
        public int KnockbackMultiplierPct { get; }
        public int PierceCount { get; }
        public int PierceSpeedRetentionPct { get; }
        public int ExplosiveRadiusCm { get; }
        public int ExplosiveImpulsePct { get; }
        public int FuseBounces { get; }
        public int MaxChainDepth { get; }

        public EffectiveBallParams(
            int speedMultiplierPct,
            int dragMultiplierPct,
            int massMultiplierPct,
            int knockbackMultiplierPct,
            int pierceCount,
            int pierceSpeedRetentionPct,
            int explosiveRadiusCm,
            int explosiveImpulsePct,
            int fuseBounces,
            int maxChainDepth)
        {
            SpeedMultiplierPct = speedMultiplierPct;
            DragMultiplierPct = dragMultiplierPct;
            MassMultiplierPct = massMultiplierPct;
            KnockbackMultiplierPct = knockbackMultiplierPct;
            PierceCount = pierceCount;
            PierceSpeedRetentionPct = pierceSpeedRetentionPct;
            ExplosiveRadiusCm = explosiveRadiusCm;
            ExplosiveImpulsePct = explosiveImpulsePct;
            FuseBounces = fuseBounces;
            MaxChainDepth = maxChainDepth;
        }

        public static EffectiveBallParams Plain => new EffectiveBallParams(100, 100, 100, 100, 0, 100, 0, 0, 0, 0);
    }

    public readonly struct ExplosionTriggerResult
    {
        public string HazardId { get; }
        public int ChainDepth { get; }
        public SimVec3 Position { get; }
        public float ImpulseMagnitude { get; }

        public ExplosionTriggerResult(string hazardId, int chainDepth, SimVec3 position, float impulseMagnitude)
        {
            HazardId = hazardId;
            ChainDepth = chainDepth;
            Position = position;
            ImpulseMagnitude = impulseMagnitude;
        }
    }

    public readonly struct ExplosiveHazardNode
    {
        public string HazardId { get; }
        public SimVec3 Position { get; }
        public float TriggerRadiusMeters { get; }

        public ExplosiveHazardNode(string hazardId, SimVec3 position, float triggerRadiusMeters)
        {
            HazardId = hazardId;
            Position = position;
            TriggerRadiusMeters = triggerRadiusMeters;
        }
    }

    /// <summary>
    /// Deterministic composable modifier pipeline exposing onLaunch, onBounce,
    /// onImpactEntity, and onFuseExpire hooks with zero extra input verbs.
    /// </summary>
    public sealed class BallModifierPipeline
    {
        private readonly List<BallModifierConfig> _active = new List<BallModifierConfig>();
        private int _bouncesSinceLaunch;
        private int _piercesRemaining;
        private bool _fuseDetonated;

        public IReadOnlyList<BallModifierConfig> ActiveModifiers => _active;
        public int PiercesRemaining => _piercesRemaining;
        public bool FuseDetonated => _fuseDetonated;

        public void Clear()
        {
            _active.Clear();
            ResetFlightState();
        }

        public void AddModifier(BallModifierConfig modifier)
        {
            if (modifier == null) return;
            _active.Add(modifier);
        }

        public EffectiveBallParams ComputeEffectiveParams(
            bool isSkillCheckOrSkinTriggered = true,
            bool suppressChaosPayloadInCalmMode = false,
            bool criticalFailSuppressed = false)
        {
            if (!isSkillCheckOrSkinTriggered || suppressChaosPayloadInCalmMode || criticalFailSuppressed || _active.Count == 0)
            {
                return EffectiveBallParams.Plain;
            }

            int speedPct = 100;
            int dragPct = 100;
            int massPct = 100;
            int knockPct = 100;
            int pierce = 0;
            int retainPct = 100;
            int radiusCm = 0;
            int impulsePct = 0;
            int fuse = 0;
            int chain = 0;

            for (int i = 0; i < _active.Count; i++)
            {
                var m = _active[i];
                speedPct = (speedPct * m.SpeedMultiplierPct) / 100;
                dragPct = (dragPct * m.DragMultiplierPct) / 100;
                massPct = (massPct * m.MassMultiplierPct) / 100;
                knockPct = (knockPct * m.KnockbackMultiplierPct) / 100;
                pierce += m.PierceCount;
                retainPct = System.Math.Min(retainPct, m.PierceSpeedRetentionPct);
                radiusCm = System.Math.Max(radiusCm, m.ExplosiveRadiusCm);
                impulsePct = System.Math.Max(impulsePct, m.ExplosiveImpulsePct);
                fuse = fuse == 0 ? m.FuseBounces : (m.FuseBounces > 0 ? System.Math.Min(fuse, m.FuseBounces) : fuse);
                chain = System.Math.Max(chain, m.MaxChainDepth);
            }

            return new EffectiveBallParams(speedPct, dragPct, massPct, knockPct, pierce, retainPct, radiusCm, impulsePct, fuse, chain);
        }

        public SimVec3 OnLaunch(
            SimVec3 baseVelocity,
            bool isSkillCheckOrSkinTriggered = true,
            bool suppressChaosPayloadInCalmMode = false,
            bool criticalFailSuppressed = false)
        {
            ResetFlightState();
            var p = ComputeEffectiveParams(isSkillCheckOrSkinTriggered, suppressChaosPayloadInCalmMode, criticalFailSuppressed);
            _piercesRemaining = p.PierceCount;
            return baseVelocity * (p.SpeedMultiplierPct / 100f);
        }

        public bool OnBounce(
            bool isSkillCheckOrSkinTriggered = true,
            bool suppressChaosPayloadInCalmMode = false,
            bool criticalFailSuppressed = false)
        {
            _bouncesSinceLaunch += 1;
            var p = ComputeEffectiveParams(isSkillCheckOrSkinTriggered, suppressChaosPayloadInCalmMode, criticalFailSuppressed);
            if (!_fuseDetonated && p.FuseBounces > 0 && _bouncesSinceLaunch >= p.FuseBounces)
            {
                _fuseDetonated = true;
                return true;
            }
            return false;
        }

        public bool OnImpactEntity(bool isBrittleProp, ref SimVec3 velocity, out float knockbackScalar)
        {
            var p = ComputeEffectiveParams();
            knockbackScalar = p.KnockbackMultiplierPct / 100f;
            if (isBrittleProp && _piercesRemaining > 0)
            {
                _piercesRemaining -= 1;
                velocity *= (p.PierceSpeedRetentionPct / 100f);
                return true; // pierced cleanly
            }
            return false;
        }

        public bool OnFuseExpire(out int radiusCm, out int impulsePct)
        {
            var p = ComputeEffectiveParams();
            if (!_fuseDetonated && p.ExplosiveRadiusCm > 0)
            {
                _fuseDetonated = true;
                radiusCm = p.ExplosiveRadiusCm;
                impulsePct = p.ExplosiveImpulsePct;
                return true;
            }
            radiusCm = 0;
            impulsePct = 0;
            return false;
        }

        public void ResetFlightState()
        {
            _bouncesSinceLaunch = 0;
            _piercesRemaining = 0;
            _fuseDetonated = false;
        }

        /// <summary>
        /// Safely resolves explosive chain reactions (paint cans, propane grills) with
        /// inverse-distance falloff, hard chain-depth cap, and per-frame detonation budget.
        /// </summary>
        public static List<ExplosionTriggerResult> ResolveChainDetonations(
            SimVec3 origin,
            float radiusMeters,
            float baseImpulse,
            IReadOnlyList<ExplosiveHazardNode> hazards,
            int maxChainDepth = 4,
            int maxDetonationsPerFrame = 12)
        {
            var results = new List<ExplosionTriggerResult>();
            if (radiusMeters <= 0f || hazards == null || hazards.Count == 0)
            {
                return results;
            }

            var visited = new HashSet<string>(StringComparer.Ordinal);
            var queue = new Queue<(SimVec3 Center, int Depth)>();
            queue.Enqueue((origin, 0));

            while (queue.Count > 0 && results.Count < maxDetonationsPerFrame)
            {
                var current = queue.Dequeue();
                if (current.Depth > maxChainDepth) continue;

                for (int i = 0; i < hazards.Count && results.Count < maxDetonationsPerFrame; i++)
                {
                    var node = hazards[i];
                    if (visited.Contains(node.HazardId)) continue;

                    float dist = SimVec3.Distance(current.Center, node.Position);
                    float reach = System.Math.Max(radiusMeters, node.TriggerRadiusMeters);
                    if (dist > reach) continue;

                    visited.Add(node.HazardId);
                    // Inverse-distance falloff clamped to [0.25, 1.0].
                    float falloff = SimVec3.ClampFloat(1f - (dist / (reach + 0.001f)), 0.25f, 1.0f);
                    results.Add(new ExplosionTriggerResult(node.HazardId, current.Depth, node.Position, baseImpulse * falloff));

                    if (current.Depth + 1 <= maxChainDepth)
                    {
                        queue.Enqueue((node.Position, current.Depth + 1));
                    }
                }
            }

            return results;
        }
    }
}
