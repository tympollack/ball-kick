namespace BallKick.SimCore.World
{
    public readonly struct GrumbleTierConfig
    {
        public int TierIndex { get; }
        public string Label { get; }
        public int MinMeterPct { get; }
        public int SpawnBudget { get; }

        public GrumbleTierConfig(int tierIndex, string label, int minMeterPct, int spawnBudget)
        {
            TierIndex = tierIndex;
            Label = label ?? string.Empty;
            MinMeterPct = minMeterPct;
            SpawnBudget = spawnBudget < 0 ? 0 : spawnBudget;
        }
    }

    /// <summary>
    /// 5-tier comedic "Neighborhood Noise / Grumble" wanted escalation system.
    /// Decays smoothly back to Tier 0 when the player cools off or hides behind a hedge.
    /// Enforces a hard global entity cap to protect mobile frame rates and prevent
    /// runaway wave spawners. Zero UnityEngine dependencies.
    /// </summary>
    public sealed class NeighborhoodGrumbleSystem
    {
        public const int HardMaxActiveEntities = 6;

        public static readonly GrumbleTierConfig[] DefaultTiers =
        {
            new GrumbleTierConfig(0, "Quiet Block",    0, 0),
            new GrumbleTierConfig(1, "Side-Eye",      20, 1),
            new GrumbleTierConfig(2, "Porch Yelling", 40, 2),
            new GrumbleTierConfig(3, "HOA Alert",     65, 4),
            new GrumbleTierConfig(4, "Block Lockdown",85, 6),
        };

        private float _meterAccum;
        private readonly float _calmDecayPerSec;
        private readonly float _hedgeDecayMultiplier;

        public int MeterPct { get; private set; }
        public int CurrentTierIndex { get; private set; }
        public string CurrentTierLabel => DefaultTiers[CurrentTierIndex].Label;
        public int ActiveEntityCount { get; private set; }
        public int AllowedSpawnBudget => System.Math.Min(HardMaxActiveEntities, DefaultTiers[CurrentTierIndex].SpawnBudget);

        public NeighborhoodGrumbleSystem(float calmDecayPerSec = 6.0f, float hedgeDecayMultiplier = 2.5f)
        {
            _calmDecayPerSec = calmDecayPerSec < 0.5f ? 0.5f : calmDecayPerSec;
            _hedgeDecayMultiplier = hedgeDecayMultiplier < 1f ? 1f : hedgeDecayMultiplier;
        }

        public void AddNoise(int amountPct)
        {
            if (amountPct <= 0) return;
            _meterAccum += amountPct;
            if (_meterAccum > 100f) _meterAccum = 100f;
            SyncState();
        }

        public void Step(float dtSeconds, bool isHiddenBehindHedge)
        {
            if (dtSeconds <= 0f || _meterAccum <= 0f) return;
            float rate = _calmDecayPerSec * (isHiddenBehindHedge ? _hedgeDecayMultiplier : 1.0f);
            _meterAccum -= rate * dtSeconds;
            if (_meterAccum < 0f) _meterAccum = 0f;
            SyncState();
        }

        public bool TryReserveEntitySpawn()
        {
            if (ActiveEntityCount >= HardMaxActiveEntities || ActiveEntityCount >= AllowedSpawnBudget)
            {
                return false;
            }
            ActiveEntityCount++;
            return true;
        }

        public void ReleaseEntity()
        {
            if (ActiveEntityCount > 0) ActiveEntityCount--;
        }

        public void Reset()
        {
            _meterAccum = 0f;
            MeterPct = 0;
            CurrentTierIndex = 0;
            ActiveEntityCount = 0;
        }

        private void SyncState()
        {
            MeterPct = (int)System.Math.Round(_meterAccum);
            if (MeterPct < 0) MeterPct = 0;
            if (MeterPct > 100) MeterPct = 100;

            int tier = 0;
            for (int i = DefaultTiers.Length - 1; i >= 0; i--)
            {
                if (MeterPct >= DefaultTiers[i].MinMeterPct)
                {
                    tier = i;
                    break;
                }
            }
            CurrentTierIndex = tier;

            // Clamp active entities down cleanly as grumble decays (no stuck spawners).
            int cap = AllowedSpawnBudget;
            if (ActiveEntityCount > cap)
            {
                ActiveEntityCount = cap;
            }
        }
    }
}
