using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Avatars
{
    public sealed class AvatarProfile
    {
        public string AvatarId { get; }
        public string DisplayName { get; set; }
        public int LevelInt { get; set; } = 1;
        public long XpInt { get; set; }
        public long KicksInt { get; set; }
        public long PropsBrokenInt { get; set; }
        public long TotalDamageUsdInt { get; set; }
        public int ShellWearIntegrityPct { get; set; } = 100;
        public string AvatarStudioChipUrl { get; set; } = string.Empty;
        public string AvatarStudioProfileUrl { get; set; } = string.Empty;

        public AvatarProfile(string avatarId, string displayName)
        {
            AvatarId = avatarId ?? throw new ArgumentNullException(nameof(avatarId));
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? avatarId : displayName;
        }
    }

    public readonly struct AccountMasteryRollup
    {
        public int AvatarCount { get; }
        public int AccountMasteryLevelInt { get; }
        public long TotalXpInt { get; }
        public long TotalKicksInt { get; }
        public long TotalPropsBrokenInt { get; }
        public long TotalDamageUsdInt { get; }

        public AccountMasteryRollup(
            int avatarCount,
            int accountMasteryLevelInt,
            long totalXpInt,
            long totalKicksInt,
            long totalPropsBrokenInt,
            long totalDamageUsdInt)
        {
            AvatarCount = avatarCount;
            AccountMasteryLevelInt = accountMasteryLevelInt;
            TotalXpInt = totalXpInt;
            TotalKicksInt = totalKicksInt;
            TotalPropsBrokenInt = totalPropsBrokenInt;
            TotalDamageUsdInt = totalDamageUsdInt;
        }
    }

    /// <summary>
    /// Manages multiple avatars per account using whole-number int/long math exclusively.
    /// Keeps per-avatar XP, stats, shell wear, and Avatar Studio WebP URL slots isolated
    /// while computing combined account mastery rollups dynamically.
    /// NOTE: Casual Daily Events policy — zero ranked caps or entry limits are applied.
    /// </summary>
    public sealed class AvatarProfileManager
    {
        private readonly List<AvatarProfile> _avatars = new List<AvatarProfile>();

        public int MaxAvatarsPerAccountInt { get; }
        public int UnlockedSlotsInt { get; private set; }
        public int XpPerLevelBaseInt { get; }
        public int XpPerLevelStepInt { get; }
        public int MaxLevelInt { get; }
        public string ActiveAvatarId { get; private set; } = string.Empty;
        public IReadOnlyList<AvatarProfile> Avatars => _avatars;

        public AvatarProfileManager(
            int starterUnlockedSlotsInt = 2,
            int maxAvatarsPerAccountInt = 6,
            int xpPerLevelBaseInt = 500,
            int xpPerLevelStepInt = 150,
            int maxLevelInt = 125)
        {
            MaxAvatarsPerAccountInt = System.Math.Max(1, maxAvatarsPerAccountInt);
            UnlockedSlotsInt = System.Math.Min(MaxAvatarsPerAccountInt, System.Math.Max(1, starterUnlockedSlotsInt));
            XpPerLevelBaseInt = System.Math.Max(10, xpPerLevelBaseInt);
            XpPerLevelStepInt = System.Math.Max(0, xpPerLevelStepInt);
            MaxLevelInt = System.Math.Max(1, maxLevelInt);
        }

        public bool TryUnlockSlot()
        {
            if (UnlockedSlotsInt >= MaxAvatarsPerAccountInt) return false;
            UnlockedSlotsInt++;
            return true;
        }

        public bool TryCreateAvatar(string avatarId, string displayName, out AvatarProfile? created)
        {
            created = null;
            if (string.IsNullOrWhiteSpace(avatarId)) return false;
            if (_avatars.Count >= UnlockedSlotsInt) return false;
            if (FindById(avatarId) != null) return false;

            created = new AvatarProfile(avatarId, displayName);
            _avatars.Add(created);
            if (string.IsNullOrEmpty(ActiveAvatarId))
            {
                ActiveAvatarId = avatarId;
            }
            return true;
        }

        public bool TrySwitchAvatar(string avatarId)
        {
            if (FindById(avatarId) == null) return false;
            ActiveAvatarId = avatarId;
            return true;
        }

        public bool TryRenameAvatar(string avatarId, string newName)
        {
            AvatarProfile? profile = FindById(avatarId);
            if (profile == null || string.IsNullOrWhiteSpace(newName)) return false;
            profile.DisplayName = newName.Trim();
            return true;
        }

        public AvatarProfile? FindById(string avatarId)
        {
            for (int i = 0; i < _avatars.Count; i++)
            {
                if (string.Equals(_avatars[i].AvatarId, avatarId, StringComparison.Ordinal))
                {
                    return _avatars[i];
                }
            }
            return null;
        }

        public int AddXp(string avatarId, long deltaXpInt)
        {
            AvatarProfile? profile = FindById(avatarId);
            if (profile == null) throw new InvalidOperationException($"Avatar '{avatarId}' not found.");
            if (deltaXpInt > 0)
            {
                profile.XpInt += deltaXpInt;
            }
            profile.LevelInt = ComputeLevelForXp(profile.XpInt);
            return profile.LevelInt;
        }

        public int ComputeLevelForXp(long xpInt)
        {
            long remaining = xpInt < 0 ? 0 : xpInt;
            int level = 1;
            while (level < MaxLevelInt)
            {
                long required = XpPerLevelBaseInt + (long)(level - 1) * XpPerLevelStepInt;
                if (remaining < required) break;
                remaining -= required;
                level++;
            }
            return level;
        }

        public AccountMasteryRollup ComputeAccountRollup()
        {
            int levelSum = 0;
            long xp = 0, kicks = 0, broken = 0, dmg = 0;
            for (int i = 0; i < _avatars.Count; i++)
            {
                AvatarProfile a = _avatars[i];
                levelSum += a.LevelInt;
                xp += a.XpInt;
                kicks += a.KicksInt;
                broken += a.PropsBrokenInt;
                dmg += a.TotalDamageUsdInt;
            }
            return new AccountMasteryRollup(_avatars.Count, levelSum, xp, kicks, broken, dmg);
        }
    }
}
