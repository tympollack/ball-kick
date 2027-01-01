using System.Collections.Generic;
using BallKick.SimCore.Random;

namespace BallKick.SimCore.Skins
{
    /// <summary>
    /// Deterministic seeded Magic 8-Ball fortune roller with cooldown gating,
    /// calm-mode filtering, and LastRolledFortuneId memory for V2 ghost echoes.
    /// </summary>
    public sealed class EightBallFortuneResolver
    {
        public MagicEightBallConfig Config { get; private set; }
        public string LastRolledFortuneId { get; private set; } = string.Empty;
        public string LastTriangleText { get; private set; } = string.Empty;
        public int CooldownRemainingMs { get; private set; }

        public EightBallFortuneResolver(MagicEightBallConfig config)
        {
            Config = config;
        }

        public void Reset()
        {
            LastRolledFortuneId = string.Empty;
            LastTriangleText = string.Empty;
            CooldownRemainingMs = 0;
        }

        public void AdvanceMs(int deltaMs)
        {
            if (deltaMs <= 0 || CooldownRemainingMs <= 0) return;
            CooldownRemainingMs -= deltaMs;
            if (CooldownRemainingMs < 0) CooldownRemainingMs = 0;
        }

        public bool TryRoll(IDeterministicRng rng, bool chaosEnabled, out SkinFortune rolled)
        {
            rolled = default;
            if (CooldownRemainingMs > 0 || Config.Fortunes.Count == 0) return false;

            var eligible = new List<SkinFortune>(Config.Fortunes.Count);
            int totalWeight = 0;
            for (int i = 0; i < Config.Fortunes.Count; i++)
            {
                var f = Config.Fortunes[i];
                if (!chaosEnabled && !f.CalmModeAllowed) continue;
                if (f.WeightInt <= 0) continue;
                eligible.Add(f);
                totalWeight += f.WeightInt;
            }
            if (eligible.Count == 0 || totalWeight <= 0) return false;

            int pick = rng.RangeInt(0, totalWeight);
            int acc = 0;
            rolled = eligible[eligible.Count - 1];
            for (int i = 0; i < eligible.Count; i++)
            {
                acc += eligible[i].WeightInt;
                if (pick < acc)
                {
                    rolled = eligible[i];
                    break;
                }
            }

            LastRolledFortuneId = rolled.FortuneId;
            LastTriangleText = rolled.TriangleText;
            CooldownRemainingMs = Config.FortuneCooldownMs;
            return true;
        }
    }
}
