namespace BallKick.SimCore.Skins
{
    /// <summary>
    /// Tracks progressive per-run shell wear (Intact -> HairlineCracks -> SeepingGoo -> Burst)
    /// without ever consuming or deleting the player's owned skin.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class ShellWearTracker
    {
        public MagicEightBallConfig Config { get; private set; }
        public int CurrentIntegrityInt { get; private set; }
        public ShellWearStage Stage { get; private set; } = ShellWearStage.Intact;
        public bool BurstFired { get; private set; }

        public int IntegrityPct => (CurrentIntegrityInt * 100) / Config.MaxIntegrityInt;
        public int EffectiveArmorRatingInt => (Config.PassiveModifiers.ArmorRatingInt * IntegrityPct) / 100;

        public ShellWearTracker(MagicEightBallConfig config)
        {
            Config = config;
            Reset();
        }

        public void Reset()
        {
            CurrentIntegrityInt = Config.MaxIntegrityInt;
            Stage = ShellWearStage.Intact;
            BurstFired = false;
        }

        public void SetIntegrity(int value)
        {
            CurrentIntegrityInt = value < 0 ? 0 : (value > Config.MaxIntegrityInt ? Config.MaxIntegrityInt : value);
            Stage = ComputeStage();
            if (CurrentIntegrityInt > 0) BurstFired = false;
        }

        public bool ApplyHit(bool isConcrete, bool isSkillKick, bool chaosEnabled, out bool stageChanged, out bool burstTriggered)
        {
            stageChanged = false;
            burstTriggered = false;
            if (BurstFired) return false;

            int delta = isSkillKick
                ? Config.DamagePerSkillKickInt
                : (isConcrete ? Config.DamagePerConcreteHitInt : Config.DamagePerNormalHitInt);

            int next = CurrentIntegrityInt - delta;
            if (!chaosEnabled && !Config.AllowBurstInCalmMode && next < 1)
            {
                next = 1;
            }
            if (next < 0) next = 0;

            CurrentIntegrityInt = next;
            var newStage = ComputeStage();
            if (newStage != Stage)
            {
                Stage = newStage;
                stageChanged = true;
            }

            if (CurrentIntegrityInt == 0 && !BurstFired)
            {
                BurstFired = true;
                Stage = ShellWearStage.Burst;
                burstTriggered = true;
            }
            return true;
        }

        public bool ForceBurst(out bool stageChanged)
        {
            stageChanged = Stage != ShellWearStage.Burst;
            if (BurstFired) return false;
            CurrentIntegrityInt = 0;
            Stage = ShellWearStage.Burst;
            BurstFired = true;
            return true;
        }

        private ShellWearStage ComputeStage()
        {
            if (CurrentIntegrityInt <= 0) return ShellWearStage.Burst;
            int pct = IntegrityPct;
            if (pct <= Config.SeepingGooThresholdPct) return ShellWearStage.SeepingGoo;
            if (pct <= Config.HairlineThresholdPct) return ShellWearStage.HairlineCracks;
            return ShellWearStage.Intact;
        }
    }
}
