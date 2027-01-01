using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Landscapes
{
    public readonly struct StructureHitReceipt
    {
        public int DamageAppliedInt { get; }
        public int RemainingHpInt { get; }
        public int MaxHpInt { get; }
        public bool IsWobbling { get; }
        public bool IsCollapsed { get; }
        public bool IsFinalStraw { get; }
        public string DemolitionLeadPlayerId { get; }
        public string FinalStrawPlayerId { get; }
        public int BonusMultiplierAppliedInt { get; }

        public StructureHitReceipt(
            int damageAppliedInt,
            int remainingHpInt,
            int maxHpInt,
            bool isWobbling,
            bool isCollapsed,
            bool isFinalStraw,
            string demolitionLeadPlayerId,
            string finalStrawPlayerId,
            int bonusMultiplierAppliedInt)
        {
            DamageAppliedInt = damageAppliedInt;
            RemainingHpInt = remainingHpInt;
            MaxHpInt = maxHpInt;
            IsWobbling = isWobbling;
            IsCollapsed = isCollapsed;
            IsFinalStraw = isFinalStraw;
            DemolitionLeadPlayerId = demolitionLeadPlayerId ?? string.Empty;
            FinalStrawPlayerId = finalStrawPlayerId ?? string.Empty;
            BonusMultiplierAppliedInt = bonusMultiplierAppliedInt;
        }
    }

    /// <summary>
    /// Whole-number shared structure HP tracker with flexible sceneHpScalePct
    /// crowd scaling, minChipDamageInt floor, wobble threshold, single atomic
    /// Final Straw soft bonus, and DemolitionLead attribution.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class StructureHealthResolver
    {
        public int MaxHpInt { get; private set; }
        public int CurrentHpInt { get; private set; }
        public int WobbleThresholdPct { get; private set; }
        public int MinChipDamageInt { get; }
        public int FinalStrawBonusMultiplierInt { get; }
        public bool IsCollapsed => CurrentHpInt <= 0;
        public bool IsWobbling => !IsCollapsed && RemainingPct <= WobbleThresholdPct;
        public int RemainingPct => MaxHpInt > 0 ? (CurrentHpInt * 100) / MaxHpInt : 0;
        public string FinalStrawWinnerId { get; private set; } = string.Empty;

        private readonly Dictionary<string, int> _damageByPlayer = new Dictionary<string, int>(StringComparer.Ordinal);

        public StructureHealthResolver(
            int baseMaxHpInt,
            int sceneHpScalePct = 100,
            int wobbleThresholdPct = 25,
            int minChipDamageInt = 5,
            int finalStrawBonusMultiplierInt = 2)
        {
            MinChipDamageInt = minChipDamageInt < 1 ? 1 : minChipDamageInt;
            FinalStrawBonusMultiplierInt = finalStrawBonusMultiplierInt < 1 ? 1 : finalStrawBonusMultiplierInt;
            Reset(baseMaxHpInt, sceneHpScalePct, wobbleThresholdPct);
        }

        public void Reset(int baseMaxHpInt, int sceneHpScalePct = 100, int wobbleThresholdPct = 25)
        {
            int scale = sceneHpScalePct < 10 ? 10 : sceneHpScalePct;
            MaxHpInt = System.Math.Max(1, (baseMaxHpInt * scale) / 100);
            CurrentHpInt = MaxHpInt;
            WobbleThresholdPct = wobbleThresholdPct;
            FinalStrawWinnerId = string.Empty;
            _damageByPlayer.Clear();
        }

        public void SetHpDirect(int hp)
        {
            CurrentHpInt = hp < 0 ? 0 : (hp > MaxHpInt ? MaxHpInt : hp);
            if (CurrentHpInt > 0) FinalStrawWinnerId = string.Empty;
        }

        public StructureHitReceipt ApplyDamage(string playerId, int rawDamageInt, bool isStarterBall = false)
        {
            string pid = string.IsNullOrEmpty(playerId) ? "local_player" : playerId;
            if (IsCollapsed)
            {
                return new StructureHitReceipt(0, 0, MaxHpInt, false, true, false, GetDemolitionLead(), FinalStrawWinnerId, 1);
            }

            int clamped = rawDamageInt < MinChipDamageInt ? MinChipDamageInt : rawDamageInt;
            int applied = clamped > CurrentHpInt ? CurrentHpInt : clamped;
            CurrentHpInt -= applied;

            _damageByPlayer.TryGetValue(pid, out int prev);
            _damageByPlayer[pid] = prev + applied;

            bool finalStraw = false;
            int mult = 1;
            if (CurrentHpInt == 0 && string.IsNullOrEmpty(FinalStrawWinnerId))
            {
                finalStraw = true;
                FinalStrawWinnerId = pid;
                mult = isStarterBall ? FinalStrawBonusMultiplierInt : 1;
            }

            return new StructureHitReceipt(
                applied,
                CurrentHpInt,
                MaxHpInt,
                IsWobbling,
                IsCollapsed,
                finalStraw,
                GetDemolitionLead(),
                FinalStrawWinnerId,
                mult);
        }

        public string GetDemolitionLead()
        {
            string bestId = string.Empty;
            int bestDmg = -1;
            foreach (var kv in _damageByPlayer)
            {
                if (kv.Value > bestDmg)
                {
                    bestDmg = kv.Value;
                    bestId = kv.Key;
                }
            }
            return bestId;
        }
    }
}
