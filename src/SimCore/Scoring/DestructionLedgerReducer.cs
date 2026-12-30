using System;
using System.Collections.Generic;
using BallKick.SimCore.Destruction;

namespace BallKick.SimCore.Scoring
{
    public readonly struct ReceiptLineItem
    {
        public string PropInstanceId { get; }
        public string PropId { get; }
        public string Label { get; }
        public long CausedByKickId { get; }
        public int ChainDepth { get; }
        public float Multiplier { get; }
        public int BaseDamageUsd { get; }
        public int DamageUsd { get; }

        public ReceiptLineItem(
            string propInstanceId,
            string propId,
            string label,
            long causedByKickId,
            int chainDepth,
            float multiplier,
            int baseDamageUsd,
            int damageUsd)
        {
            PropInstanceId = propInstanceId;
            PropId = propId;
            Label = label;
            CausedByKickId = causedByKickId;
            ChainDepth = chainDepth;
            Multiplier = multiplier;
            BaseDamageUsd = baseDamageUsd;
            DamageUsd = damageUsd;
        }
    }

    public sealed class DestructionReceipt
    {
        public long ElapsedMs { get; }
        public int TotalDamageUsd { get; }
        public int BaseDamageUsd { get; }
        public int MaxChain { get; }
        public int KicksUsed { get; }
        public string Grade { get; }
        public IReadOnlyList<ReceiptLineItem> ItemizedReceipt { get; }

        public DestructionReceipt(
            long elapsedMs,
            int totalDamageUsd,
            int baseDamageUsd,
            int maxChain,
            int kicksUsed,
            string grade,
            IReadOnlyList<ReceiptLineItem> itemizedReceipt)
        {
            ElapsedMs = elapsedMs;
            TotalDamageUsd = totalDamageUsd;
            BaseDamageUsd = baseDamageUsd;
            MaxChain = maxChain;
            KicksUsed = kicksUsed;
            Grade = grade;
            ItemizedReceipt = itemizedReceipt;
        }
    }

    /// <summary>
    /// Pure reducer accumulating PropBreakEvents into itemized collateral-damage receipts.
    /// Deduplicates on (runId, propInstanceId) and caps chain multipliers at MaxMultiplier (5.0x).
    /// </summary>
    public sealed class DestructionLedgerReducer
    {
        public const float DefaultMaxMultiplier = 5.0f;

        public float MaxMultiplier { get; }
        public int BaseDamageUsd { get; private set; }
        public int TotalDamageUsd { get; private set; }
        public int MaxChain { get; private set; }
        public IReadOnlyList<ReceiptLineItem> LineItems => _items;

        private readonly HashSet<string> _seenKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<ReceiptLineItem> _items = new List<ReceiptLineItem>();

        public DestructionLedgerReducer(float maxMultiplier = DefaultMaxMultiplier)
        {
            MaxMultiplier = maxMultiplier >= 1.0f ? maxMultiplier : DefaultMaxMultiplier;
        }

        public bool RecordBreak(PropBreakEvent ev)
        {
            string dedupeKey = $"{ev.RunId}::{ev.PropInstanceId}";
            if (!_seenKeys.Add(dedupeKey))
            {
                return false;
            }

            int chainStep = ev.ChainDepth < 0 ? 0 : ev.ChainDepth;
            float multiplier = 1.0f + (chainStep * 0.5f);
            if (multiplier > MaxMultiplier)
            {
                multiplier = MaxMultiplier;
            }

            int baseUsd = (int)System.Math.Round(ev.BaseCostCents / 100.0);
            int totalUsd = (int)System.Math.Round(baseUsd * multiplier);

            BaseDamageUsd += baseUsd;
            TotalDamageUsd += totalUsd;

            int chainCount = chainStep + 1;
            if (chainCount > MaxChain)
            {
                MaxChain = chainCount;
            }

            _items.Add(new ReceiptLineItem(
                ev.PropInstanceId,
                ev.PropId,
                ev.Label,
                ev.CausedByKickId,
                ev.ChainDepth,
                multiplier,
                baseUsd,
                totalUsd));

            return true;
        }

        public DestructionReceipt BuildReceipt(long elapsedMs, int kicksUsed, int goldDamageUsd = 2000)
        {
            string grade = ComputeGrade(TotalDamageUsd, goldDamageUsd);
            return new DestructionReceipt(
                elapsedMs < 0 ? 0 : elapsedMs,
                TotalDamageUsd,
                BaseDamageUsd,
                MaxChain,
                kicksUsed < 0 ? 0 : kicksUsed,
                grade,
                _items.ToArray());
        }

        public static string ComputeGrade(int totalDamageUsd, int goldDamageUsd)
        {
            int target = goldDamageUsd > 0 ? goldDamageUsd : 1;
            float ratio = totalDamageUsd / (float)target;
            if (ratio >= 1.25f) return "S";
            if (ratio >= 0.90f) return "A";
            if (ratio >= 0.55f) return "B";
            return "C";
        }

        public void Reset()
        {
            _seenKeys.Clear();
            _items.Clear();
            BaseDamageUsd = 0;
            TotalDamageUsd = 0;
            MaxChain = 0;
        }
    }
}
