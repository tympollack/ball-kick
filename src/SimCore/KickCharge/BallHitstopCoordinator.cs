using System.Collections.Generic;
using BallKick.SimCore.Modifiers;

namespace BallKick.SimCore.KickCharge
{
    /// <summary>
    /// Isolates freeze ticks strictly to the target ballInstanceId so every other
    /// active ball, player, hazard, and timer continues ticking normally.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class BallHitstopCoordinator
    {
        private readonly Dictionary<int, int> _remainingTicks = new Dictionary<int, int>();
        public int MaxPauseTicks { get; set; }

        public BallHitstopCoordinator(int maxPauseTicks = 18)
        {
            MaxPauseTicks = maxPauseTicks < 0 ? 0 : maxPauseTicks;
        }

        public void Trigger(int ballInstanceId, int ticks)
        {
            if (ticks <= 0 || MaxPauseTicks <= 0) return;
            int clamped = ticks > MaxPauseTicks ? MaxPauseTicks : ticks;
            // Guard against stacking loops: take max rather than summing indefinitely.
            if (_remainingTicks.TryGetValue(ballInstanceId, out int existing))
            {
                if (clamped > existing) _remainingTicks[ballInstanceId] = clamped;
            }
            else
            {
                _remainingTicks[ballInstanceId] = clamped;
            }
        }

        public int GetRemainingTicks(int ballInstanceId) =>
            _remainingTicks.TryGetValue(ballInstanceId, out int t) ? t : 0;

        /// <summary>
        /// Returns true if the ball is currently frozen (and decrements its counter by 1).
        /// </summary>
        public bool ConsumeFrozenTick(int ballInstanceId)
        {
            if (!_remainingTicks.TryGetValue(ballInstanceId, out int t) || t <= 0)
            {
                return false;
            }
            if (t == 1) _remainingTicks.Remove(ballInstanceId);
            else _remainingTicks[ballInstanceId] = t - 1;
            return true;
        }

        public void Clear() => _remainingTicks.Clear();
    }

    /// <summary>
    /// Maps skill-check ReleasePayloadKind keys into composable BallModifierConfig instances
    /// honoring calm-mode suppression and critical-fail quirk overrides.
    /// </summary>
    public static class KickReleasePayloadDispatcher
    {
        public static BallModifierConfig ResolveModifier(
            ReleasePayloadKind payload,
            bool chaosEnabled = true,
            bool suppressChaosPayloadInCalmMode = true,
            bool criticalFailQuirk = false)
        {
            if (criticalFailQuirk) return null;
            if (!chaosEnabled && suppressChaosPayloadInCalmMode) return null;

            switch (payload)
            {
                case ReleasePayloadKind.BallisticDrive:
                    return BallModifierConfig.CreateBallisticDrive();
                case ReleasePayloadKind.ArmoredHeavy:
                    return BallModifierConfig.CreateArmoredHeavy();
                case ReleasePayloadKind.ExplosiveRelease:
                    return BallModifierConfig.CreateExplosiveRelease();
                default:
                    return null;
            }
        }
    }
}
