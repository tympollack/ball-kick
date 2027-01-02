using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Avatars
{
    public enum BindingScope : byte
    {
        AccountShared = 0,
        AccountSoulbound = 1,
        AvatarSoulbound = 2
    }

    public enum CosmeticSlotType : byte
    {
        BallSkin = 0,
        Mount = 1,
        WheelieShoe = 2,
        HandRig = 3,
        TitleBadge = 4
    }

    public enum BindingRejectionReason : byte
    {
        None = 0,
        InstanceNotFound = 1,
        SlotMismatch = 2,
        AvatarSoulboundOwnerMismatch = 3,
        AccountSoulboundTransferBlocked = 4,
        AvatarSoulboundTransferBlocked = 5
    }

    public sealed class ClosetInventoryEntry
    {
        public string InstanceId { get; }
        public string ItemId { get; }
        public CosmeticSlotType SlotType { get; }
        public int EditionSerialInt { get; }
        public int BatchSizeInt { get; }
        public BindingScope BindingScope { get; }
        public string BoundToAvatarId { get; }
        public string AcquiredChannel { get; }
        public string ProvenanceHash { get; }
        public bool MovementParityLocked { get; }

        public ClosetInventoryEntry(
            string instanceId,
            string itemId,
            CosmeticSlotType slotType,
            int editionSerialInt,
            int batchSizeInt,
            BindingScope bindingScope,
            string boundToAvatarId,
            string acquiredChannel,
            string provenanceHash,
            bool movementParityLocked = true)
        {
            InstanceId = instanceId ?? throw new ArgumentNullException(nameof(instanceId));
            ItemId = itemId ?? throw new ArgumentNullException(nameof(itemId));
            SlotType = slotType;
            EditionSerialInt = editionSerialInt < 0 ? 0 : editionSerialInt;
            BatchSizeInt = batchSizeInt < 0 ? 0 : batchSizeInt;
            BindingScope = bindingScope;
            BoundToAvatarId = boundToAvatarId ?? string.Empty;
            AcquiredChannel = acquiredChannel ?? string.Empty;
            ProvenanceHash = provenanceHash ?? string.Empty;
            MovementParityLocked = movementParityLocked;
        }
    }

    public sealed class AvatarLoadout
    {
        private readonly Dictionary<CosmeticSlotType, string> _equippedInstanceIds =
            new Dictionary<CosmeticSlotType, string>();

        public string BallSkinId { get; set; } = "default_ball";
        public string MountSkinId { get; set; } = "kick_scooter";
        public string WheelieShoeId { get; set; } = "wheelie_classic_red";
        public string HandRigId { get; set; } = "default_hands";
        public string TitleBadgeId { get; set; } = string.Empty;

        public void SetSlot(CosmeticSlotType slot, string itemId, string instanceId = "")
        {
            switch (slot)
            {
                case CosmeticSlotType.BallSkin: BallSkinId = itemId; break;
                case CosmeticSlotType.Mount: MountSkinId = itemId; break;
                case CosmeticSlotType.WheelieShoe: WheelieShoeId = itemId; break;
                case CosmeticSlotType.HandRig: HandRigId = itemId; break;
                case CosmeticSlotType.TitleBadge: TitleBadgeId = itemId; break;
            }
            if (!string.IsNullOrEmpty(instanceId))
            {
                _equippedInstanceIds[slot] = instanceId;
            }
        }

        public string? GetEquippedInstanceId(CosmeticSlotType slot) =>
            _equippedInstanceIds.TryGetValue(slot, out string? id) ? id : null;
    }

    public readonly struct BindingDecision
    {
        public bool Allowed { get; }
        public BindingRejectionReason Reason { get; }

        public BindingDecision(bool allowed, BindingRejectionReason reason)
        {
            Allowed = allowed;
            Reason = reason;
        }

        public static BindingDecision Allow() => new BindingDecision(true, BindingRejectionReason.None);
        public static BindingDecision Reject(BindingRejectionReason reason) => new BindingDecision(false, reason);
    }

    public static class BindingPolicyEvaluator
    {
        public static BindingDecision CanEquip(ClosetInventoryEntry entry, string targetAvatarId, CosmeticSlotType slot)
        {
            if (entry.SlotType != slot) return BindingDecision.Reject(BindingRejectionReason.SlotMismatch);

            if (entry.BindingScope == BindingScope.AvatarSoulbound
                && !string.Equals(entry.BoundToAvatarId, targetAvatarId, StringComparison.Ordinal))
            {
                return BindingDecision.Reject(BindingRejectionReason.AvatarSoulboundOwnerMismatch);
            }

            return BindingDecision.Allow();
        }

        public static BindingDecision CanTransfer(ClosetInventoryEntry entry)
        {
            switch (entry.BindingScope)
            {
                case BindingScope.AccountSoulbound:
                    return BindingDecision.Reject(BindingRejectionReason.AccountSoulboundTransferBlocked);
                case BindingScope.AvatarSoulbound:
                    return BindingDecision.Reject(BindingRejectionReason.AvatarSoulboundTransferBlocked);
                default:
                    return BindingDecision.Allow();
            }
        }
    }

    /// <summary>
    /// Account-wide shared cosmetic closet with independent per-avatar loadouts and
    /// strict three-tier soulbound policy enforcement. Zero UnityEngine imports.
    /// </summary>
    public sealed class AccountClosetRegistry
    {
        private readonly Dictionary<string, ClosetInventoryEntry> _entries =
            new Dictionary<string, ClosetInventoryEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, AvatarLoadout> _loadouts =
            new Dictionary<string, AvatarLoadout>(StringComparer.Ordinal);

        public IReadOnlyCollection<ClosetInventoryEntry> Entries => _entries.Values;

        public void GrantEntry(ClosetInventoryEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            _entries[entry.InstanceId] = entry;
        }

        public bool TryGetEntry(string instanceId, out ClosetInventoryEntry? entry) =>
            _entries.TryGetValue(instanceId, out entry);

        public AvatarLoadout GetOrCreateLoadout(string avatarId)
        {
            if (string.IsNullOrWhiteSpace(avatarId)) throw new ArgumentException("avatarId is required", nameof(avatarId));
            if (!_loadouts.TryGetValue(avatarId, out AvatarLoadout? loadout))
            {
                loadout = new AvatarLoadout();
                _loadouts[avatarId] = loadout;
            }
            return loadout;
        }

        public BindingDecision TryEquip(string avatarId, CosmeticSlotType slot, string instanceId)
        {
            if (!_entries.TryGetValue(instanceId, out ClosetInventoryEntry? entry))
            {
                return BindingDecision.Reject(BindingRejectionReason.InstanceNotFound);
            }

            BindingDecision decision = BindingPolicyEvaluator.CanEquip(entry, avatarId, slot);
            if (!decision.Allowed) return decision;

            GetOrCreateLoadout(avatarId).SetSlot(slot, entry.ItemId, entry.InstanceId);
            return decision;
        }

        public ClosetInventoryEntry? ResolveEquippedEntry(string avatarId, CosmeticSlotType slot)
        {
            string? instanceId = GetOrCreateLoadout(avatarId).GetEquippedInstanceId(slot);
            if (string.IsNullOrEmpty(instanceId)) return null;
            return _entries.TryGetValue(instanceId, out ClosetInventoryEntry? entry) ? entry : null;
        }

        public BindingDecision TryTransfer(string instanceId)
        {
            if (!_entries.TryGetValue(instanceId, out ClosetInventoryEntry? entry))
            {
                return BindingDecision.Reject(BindingRejectionReason.InstanceNotFound);
            }
            return BindingPolicyEvaluator.CanTransfer(entry);
        }
    }
}
