using System;

namespace BallKick.SimCore.Avatars
{
    /// <summary>
    /// Read-only SunShade Cast Build Kit overlay contract for inspecting prestige cosmetics
    /// (e.g., purple_dragon_mount #001/10) with explicit zero pay-to-win parity badges.
    /// Zero UnityEngine imports.
    /// </summary>
    public sealed class BuildKitSnapshot
    {
        public string AvatarId { get; }
        public string ItemId { get; }
        public int EditionSerialInt { get; }
        public int BatchSizeInt { get; }
        public string EditionLabel => BatchSizeInt > 0 ? $"#{EditionSerialInt:D3}/{BatchSizeInt}" : "Standard";
        public string ProvenanceHash { get; }
        public BindingScope BindingScope { get; }
        public string ParityBadgeText { get; }
        public string CheckoutChannel { get; }
        public bool OpensExternalWebRoute => string.Equals(CheckoutChannel, "web_makerverse_only", StringComparison.Ordinal);
        public int BuyoutShowcaseUsdCentsInt { get; }
        public long BuyoutShowcaseShtPriceInt { get; }

        public BuildKitSnapshot(
            string avatarId,
            string itemId,
            int editionSerialInt,
            int batchSizeInt,
            string provenanceHash,
            BindingScope bindingScope,
            bool movementParityLocked,
            string checkoutChannel,
            int buyoutShowcaseUsdCentsInt,
            long buyoutShowcaseShtPriceInt)
        {
            AvatarId = avatarId ?? string.Empty;
            ItemId = itemId ?? string.Empty;
            EditionSerialInt = editionSerialInt < 0 ? 0 : editionSerialInt;
            BatchSizeInt = batchSizeInt < 0 ? 0 : batchSizeInt;
            ProvenanceHash = provenanceHash ?? string.Empty;
            BindingScope = bindingScope;
            ParityBadgeText = movementParityLocked ? "Cosmetic Only — Same Speed" : "Standard";
            CheckoutChannel = checkoutChannel ?? string.Empty;
            BuyoutShowcaseUsdCentsInt = buyoutShowcaseUsdCentsInt < 0 ? 0 : buyoutShowcaseUsdCentsInt;
            BuyoutShowcaseShtPriceInt = buyoutShowcaseShtPriceInt < 0 ? 0 : buyoutShowcaseShtPriceInt;
        }

        public static BuildKitSnapshot FromInventoryEntry(
            string avatarId,
            ClosetInventoryEntry entry,
            string checkoutChannel,
            int buyoutShowcaseUsdCentsInt,
            long buyoutShowcaseShtPriceInt)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            return new BuildKitSnapshot(
                avatarId,
                entry.ItemId,
                entry.EditionSerialInt,
                entry.BatchSizeInt,
                entry.ProvenanceHash,
                entry.BindingScope,
                entry.MovementParityLocked,
                checkoutChannel,
                buyoutShowcaseUsdCentsInt,
                buyoutShowcaseShtPriceInt);
        }
    }
}
