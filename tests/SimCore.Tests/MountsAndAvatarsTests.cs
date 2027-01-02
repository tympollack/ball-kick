using System.Collections.Generic;
using BallKick.SimCore.Avatars;
using BallKick.SimCore.Steps;
using BallKick.SimCore.Traversal;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public class MountsAndAvatarsTests
    {
        [Fact]
        public void TraversalModeController_ExactIntegerRemainders_ZeroStepTransit_AndLocks()
        {
            var cfg = new TraversalConfig(
                wheelieCruiseSpeedPct: 140,
                wheelieAllowIndoors: false,
                wheelieAllowInActivePlayZone: true,
                puffCruiseSpeedPct: 170,
                puffMountTriggerHoldMs: 300,
                puffTransitionMs: 200,
                puffAllowIndoors: false,
                puffAllowInActivePlayZone: false,
                puffAllowMountsDuringChase: false,
                chaseMountSpeedPct: 100,
                autoDismountOnKickPress: true,
                cmPerStepConsumedInt: 80,
                drainOnlyInsideActivePlayZone: true);
            var ctrl = new TraversalModeController(cfg);

            // Exact integer cm remainder carry while walking inside active zone.
            TraversalStepResult r1 = ctrl.AdvanceDistance(50, isIndoors: false, inActivePlayZone: true, isChaseActive: false);
            Assert.Equal(0, r1.StepsConsumedInt);
            Assert.Equal(50, r1.RemainderCmInt);

            TraversalStepResult r2 = ctrl.AdvanceDistance(120, isIndoors: false, inActivePlayZone: true, isChaseActive: false);
            Assert.Equal(2, r2.StepsConsumedInt); // (50+120)/80 = 2
            Assert.Equal(10, r2.RemainderCmInt);  // (50+120)%80 = 10

            // Free play context charges 0 steps.
            TraversalStepResult rFree = ctrl.AdvanceDistance(500, isIndoors: false, inActivePlayZone: true, isChaseActive: false, isFreePlayContext: true);
            Assert.Equal(0, rFree.StepsConsumedInt);

            // Wheelie glide charges 0 steps and squeak-stops indoors.
            Assert.True(ctrl.TryToggleWheelie(isIndoors: false, inActivePlayZone: true));
            Assert.Equal(0, ctrl.AdvanceDistance(400, isIndoors: false, inActivePlayZone: true, isChaseActive: false).StepsConsumedInt);
            TraversalStepResult indoorWheelie = ctrl.AdvanceDistance(100, isIndoors: true, inActivePlayZone: false, isChaseActive: false);
            Assert.True(indoorWheelie.EmittedIndoorSqueakStop);
            Assert.Equal(TraversalMode.OnFoot, indoorWheelie.Mode);

            // Purple Dragon speed parity strictly equals starter scooter (ignores speed override).
            Assert.False(ctrl.TrySummonMount(new MountDescriptor("purple_dragon_mount", true, 999), 100, false, false, false)); // Hold too short.
            Assert.True(ctrl.TrySummonMount(new MountDescriptor("purple_dragon_mount", true, 999), 300, false, false, false));
            Assert.Equal(170, ctrl.GetEffectiveSpeedPct(isChaseActive: false));
            Assert.Equal(0, ctrl.AdvanceDistance(1000, isIndoors: false, inActivePlayZone: false, isChaseActive: false).StepsConsumedInt);

            // Instant auto-dismount on kick press with zero extra buttons.
            Assert.True(ctrl.HandleKickPressed());
            Assert.Equal(TraversalMode.OnFoot, ctrl.Mode);

            // Mount dismissed immediately when chase begins while disallowed.
            Assert.True(ctrl.TrySummonMount(new MountDescriptor("kick_scooter", true), 300, false, false, false));
            TraversalStepResult chaseRes = ctrl.AdvanceDistance(0, isIndoors: false, inActivePlayZone: false, isChaseActive: true);
            Assert.True(chaseRes.EmittedPuffDismounted);
            Assert.Equal(TraversalMode.OnFoot, chaseRes.Mode);

            // Crossing into a restricted active play zone dismounts and enforces zone rules.
            Assert.True(ctrl.TrySummonMount(new MountDescriptor("kick_scooter", true), 300, false, false, false));
            TraversalStepResult zoneRes = ctrl.AdvanceDistance(80, isIndoors: false, inActivePlayZone: true, isChaseActive: false);
            Assert.True(zoneRes.EmittedPuffDismounted);
            Assert.Equal(TraversalMode.OnFoot, zoneRes.Mode);
            Assert.Equal(1, zoneRes.StepsConsumedInt);

            // Default parameterless controller initializes TraversalConfig.Default cleanly (no div-by-zero).
            var defaultCtrl = new TraversalModeController();
            Assert.Equal(1, defaultCtrl.AdvanceDistance(75, isIndoors: false, inActivePlayZone: true, isChaseActive: false).StepsConsumedInt);
            Assert.False(defaultCtrl.TrySummonMount(new MountDescriptor("kick_scooter", true), 100, false, false, false));
            Assert.True(defaultCtrl.TrySummonMount(new MountDescriptor("kick_scooter", true), 350, false, false, false));
            Assert.True(defaultCtrl.HandleKickPressed());
        }

        [Fact]
        public void AccountClosetRegistry_EnforcesThreeTierSoulboundPolicy_AndBuildKitSnapshot()
        {
            var closet = new AccountClosetRegistry();
            var shared = new ClosetInventoryEntry("i1", "kick_scooter", CosmeticSlotType.Mount, 0, 0, BindingScope.AccountShared, "", "starter", "h0");
            var acctBound = new ClosetInventoryEntry("i2", "purple_dragon_mount", CosmeticSlotType.Mount, 1, 10, BindingScope.AccountSoulbound, "", "auction", "0xabc123", movementParityLocked: true);
            var avatarBound = new ClosetInventoryEntry("i3", "founder_kicker_badge", CosmeticSlotType.TitleBadge, 0, 0, BindingScope.AvatarSoulbound, "av_a", "milestone", "h2");

            closet.GrantEntry(shared);
            closet.GrantEntry(acctBound);
            closet.GrantEntry(avatarBound);

            // Shared and account_soulbound equip freely across both avatars.
            Assert.True(closet.TryEquip("av_a", CosmeticSlotType.Mount, "i2").Allowed);
            Assert.True(closet.TryEquip("av_b", CosmeticSlotType.Mount, "i1").Allowed);
            Assert.Equal("purple_dragon_mount", closet.GetOrCreateLoadout("av_a").MountSkinId);
            Assert.Equal("kick_scooter", closet.GetOrCreateLoadout("av_b").MountSkinId);

            // Transfers blocked for both soulbound tiers, allowed for account_shared.
            Assert.True(closet.TryTransfer("i1").Allowed);
            Assert.Equal(BindingRejectionReason.AccountSoulboundTransferBlocked, closet.TryTransfer("i2").Reason);
            Assert.Equal(BindingRejectionReason.AvatarSoulboundTransferBlocked, closet.TryTransfer("i3").Reason);

            // Avatar-soulbound equips ONLY on owner avatar.
            Assert.True(closet.TryEquip("av_a", CosmeticSlotType.TitleBadge, "i3").Allowed);
            Assert.Equal(BindingRejectionReason.AvatarSoulboundOwnerMismatch, closet.TryEquip("av_b", CosmeticSlotType.TitleBadge, "i3").Reason);

            // BuildKitSnapshot round-trips #001/10 provenance and parity badge.
            BuildKitSnapshot snap = BuildKitSnapshot.FromInventoryEntry("av_a", acctBound, "web_makerverse_only", 100000, 1000000);
            Assert.Equal("#001/10", snap.EditionLabel);
            Assert.Equal("Cosmetic Only — Same Speed", snap.ParityBadgeText);
            Assert.True(snap.OpensExternalWebRoute);
            Assert.Equal(1000000, snap.BuyoutShowcaseShtPriceInt);

            // Equipping two copies of the same catalog item preserves exact edition identity.
            var dragon2 = new ClosetInventoryEntry("i2b", "purple_dragon_mount", CosmeticSlotType.Mount, 2, 10, BindingScope.AccountSoulbound, "", "auction", "0xdef456", movementParityLocked: true);
            closet.GrantEntry(dragon2);
            Assert.True(closet.TryEquip("av_a", CosmeticSlotType.Mount, "i2b").Allowed);
            Assert.Equal("i2b", closet.GetOrCreateLoadout("av_a").GetEquippedInstanceId(CosmeticSlotType.Mount));
            ClosetInventoryEntry? resolved = closet.ResolveEquippedEntry("av_a", CosmeticSlotType.Mount);
            Assert.NotNull(resolved);
            Assert.Equal(2, resolved!.EditionSerialInt);
            Assert.Equal("0xdef456", resolved.ProvenanceHash);
        }

        [Fact]
        public void AvatarProfileManager_IsolatesStats_AndComputesCombinedAccountRollup()
        {
            var mgr = new AvatarProfileManager(starterUnlockedSlotsInt: 2, maxAvatarsPerAccountInt: 4, xpPerLevelBaseInt: 100, xpPerLevelStepInt: 50);
            Assert.True(mgr.TryCreateAvatar("a1", "Spike", out AvatarProfile? a1));
            Assert.True(mgr.TryCreateAvatar("a2", "Blaze", out AvatarProfile? a2));
            Assert.False(mgr.TryCreateAvatar("a3", "Locked", out _)); // Exceeds starterUnlockedSlotsInt.

            Assert.True(mgr.TryUnlockSlot());
            Assert.True(mgr.TryCreateAvatar("a3", "Nova", out _));

            mgr.AddXp("a1", 300); // Level 3 (100 + 150 = 250 spent, 50 remaining)
            mgr.AddXp("a2", 100); // Level 2
            a1!.KicksInt = 10;
            a1.TotalDamageUsdInt = 5000;
            a2!.KicksInt = 7;
            a2.TotalDamageUsdInt = 2500;

            Assert.True(mgr.TrySwitchAvatar("a2"));
            Assert.Equal("a2", mgr.ActiveAvatarId);

            AccountMasteryRollup rollup = mgr.ComputeAccountRollup();
            Assert.Equal(3, rollup.AvatarCount);
            Assert.Equal(6, rollup.AccountMasteryLevelInt); // 3 + 2 + 1
            Assert.Equal(400, rollup.TotalXpInt);
            Assert.Equal(17, rollup.TotalKicksInt);
            Assert.Equal(7500, rollup.TotalDamageUsdInt);
        }

        [Theory]
        [InlineData(1, 250)]
        [InlineData(5, 250)]
        [InlineData(6, 400)]
        [InlineData(15, 400)]
        [InlineData(30, 550)]
        [InlineData(99, 700)]
        public void DailyStepAllowanceCalculator_RespectsTierBoundariesCaps_AndZeroStepFreePlay(int level, long expectedBonus)
        {
            var tiers = new List<LevelStepBonusTier>
            {
                new LevelStepBonusTier(1, 5, 250),
                new LevelStepBonusTier(6, 15, 400),
                new LevelStepBonusTier(16, 30, 550),
                new LevelStepBonusTier(31, 99, 700),
            };
            var calc = new DailyStepAllowanceCalculator(true, true, 1200, 500, tiers);

            Assert.Equal(expectedBonus, calc.LookupBonusForLevel(level));

            // Multi-avatar bonus stacks then clamps at 1200; rollover clamps at 500.
            DailyStepAllowanceResult res = calc.Compute(realStepsTodayInt: 2000, spentStepsTodayInt: 500, rolloverBonusInt: 999, avatarLevels: new[] { 99, 99 });
            Assert.Equal(1200, res.ClampedBonusStepsInt);
            Assert.Equal(500, res.ClampedRolloverBonusInt);
            Assert.Equal(3700, res.AllowedStepsTodayInt);
            Assert.Equal(3200, res.RemainingStepsInt);
            Assert.False(res.ZeroStepFreePlayActive);

            // Downward revision / overspend clamps at 0 and activates ZeroStepFreePlayActive.
            DailyStepAllowanceResult zero = calc.Compute(realStepsTodayInt: 0, spentStepsTodayInt: 5000, rolloverBonusInt: 0, avatarLevels: new[] { 1 });
            Assert.Equal(0, zero.RemainingStepsInt);
            Assert.True(zero.ZeroStepFreePlayActive);
        }
    }
}
