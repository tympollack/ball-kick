using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Progression
{
    public sealed class UnlockRule
    {
        public string Id { get; }
        public string Kind { get; } // "modifier" or "cosmetic"
        public int RequiredClears { get; }
        public int RequiredMedals { get; }

        public UnlockRule(string id, string kind, int requiredClears, int requiredMedals)
        {
            Id = id;
            Kind = kind;
            RequiredClears = requiredClears;
            RequiredMedals = requiredMedals;
        }
    }

    public sealed class PlayerProgressionSnapshot
    {
        public int RoomsCleared { get; set; }
        public int MedalsEarned { get; set; }
        public string EquippedModifierId { get; set; } = string.Empty;
        public string EquippedCosmeticSkinId { get; set; } = "skin_classic_coral";
        public List<string> UnlockedIds { get; set; } = new List<string>();
    }

    /// <summary>
    /// Local-first unlock progression and pre-run loadout picker separating
    /// gameplay modifiers from cosmetic skins (cosmetics never alter hitboxes).
    /// Includes a snapshot export/import seam for SunShade Hub sync.
    /// </summary>
    public sealed class LoadoutProgression
    {
        private readonly List<UnlockRule> _rules;
        private readonly HashSet<string> _unlocked = new HashSet<string>(StringComparer.Ordinal);

        public int RoomsCleared { get; private set; }
        public int MedalsEarned { get; private set; }
        public string EquippedModifierId { get; private set; } = string.Empty;
        public string EquippedCosmeticSkinId { get; private set; } = "skin_classic_coral";

        public LoadoutProgression(IEnumerable<UnlockRule>? rules = null)
        {
            _rules = rules != null ? new List<UnlockRule>(rules) : CreateDefaultRules();
            EvaluateUnlocks();
        }

        public static List<UnlockRule> CreateDefaultRules() => new List<UnlockRule>
        {
            new UnlockRule("ballistic_drive", "modifier", requiredClears: 0, requiredMedals: 0),
            new UnlockRule("armored_heavy", "modifier", requiredClears: 2, requiredMedals: 1),
            new UnlockRule("explosive_release", "modifier", requiredClears: 3, requiredMedals: 2),
            new UnlockRule("skin_classic_coral", "cosmetic", requiredClears: 0, requiredMedals: 0),
            new UnlockRule("skin_electric_cyan", "cosmetic", requiredClears: 1, requiredMedals: 1),
            new UnlockRule("skin_gold_champ", "cosmetic", requiredClears: 3, requiredMedals: 3),
        };

        public bool IsUnlocked(string id) => _unlocked.Contains(id);

        public List<string> RecordRoomClear(bool earnedMedal)
        {
            RoomsCleared += 1;
            if (earnedMedal) MedalsEarned += 1;
            return EvaluateUnlocks();
        }

        public bool EquipModifier(string modifierId)
        {
            if (string.IsNullOrEmpty(modifierId))
            {
                EquippedModifierId = string.Empty;
                return true;
            }
            if (!_unlocked.Contains(modifierId)) return false;
            EquippedModifierId = modifierId;
            return true;
        }

        public bool EquipCosmeticSkin(string skinId)
        {
            if (!_unlocked.Contains(skinId)) return false;
            EquippedCosmeticSkinId = skinId;
            return true;
        }

        public PlayerProgressionSnapshot ExportSnapshot() => new PlayerProgressionSnapshot
        {
            RoomsCleared = RoomsCleared,
            MedalsEarned = MedalsEarned,
            EquippedModifierId = EquippedModifierId,
            EquippedCosmeticSkinId = EquippedCosmeticSkinId,
            UnlockedIds = new List<string>(_unlocked),
        };

        public void ImportSnapshot(PlayerProgressionSnapshot snap)
        {
            if (snap == null) return;
            RoomsCleared = snap.RoomsCleared < 0 ? 0 : snap.RoomsCleared;
            MedalsEarned = snap.MedalsEarned < 0 ? 0 : snap.MedalsEarned;
            _unlocked.Clear();
            foreach (var id in snap.UnlockedIds) _unlocked.Add(id);
            EvaluateUnlocks();
            if (string.IsNullOrEmpty(snap.EquippedModifierId) || _unlocked.Contains(snap.EquippedModifierId))
            {
                EquippedModifierId = snap.EquippedModifierId ?? string.Empty;
            }
            if (!string.IsNullOrEmpty(snap.EquippedCosmeticSkinId) && _unlocked.Contains(snap.EquippedCosmeticSkinId))
            {
                EquippedCosmeticSkinId = snap.EquippedCosmeticSkinId;
            }
        }

        private List<string> EvaluateUnlocks()
        {
            var newlyUnlocked = new List<string>();
            for (int i = 0; i < _rules.Count; i++)
            {
                var r = _rules[i];
                if (RoomsCleared >= r.RequiredClears && MedalsEarned >= r.RequiredMedals)
                {
                    if (_unlocked.Add(r.Id))
                    {
                        newlyUnlocked.Add(r.Id);
                    }
                }
            }
            return newlyUnlocked;
        }
    }
}
