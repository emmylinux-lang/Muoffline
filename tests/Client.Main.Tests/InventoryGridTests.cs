using System;
using System.Collections.Generic;
using Client.Main.Core;
using Client.Main.Core.Utilities;

internal static class InventoryGridTests
{
    public static void RunAll(Action<string, Action> run, Action<bool, string> isTrue)
    {
        run("InventoryGrid: slot <-> (col, row) round-trip and bounds", () => TestSlotCoordinateMapping(isTrue));
        run("InventoryGrid: 1x3 sword blocks all 3 vertical cells from 1x1 potions", () => TestMultiCellPlacementCollision(isTrue));
        run("InventoryGrid: move and swap validation (valid, invalid multi-block, OOB)", () => TestMoveAndSwap(isTrue));
        run("InventoryGrid: pickup when bag is nearly full never overwrites slot 12", () => TestPickupNearFull(isTrue));
        run("InventoryGrid: relocate overlapping items preserves every item", () => TestRelocateOverlappingItems(isTrue));
        run("InventoryGrid: extended item durability and jewel group parsing", () => TestExtendedDurabilityAndJewels(isTrue));
    }

    private static (int Width, int Height)? TestSizeResolver(byte group, short number)
    {
        if (group == OfflineItemCodec.GroupSwords && number == OfflineItemCodec.ItemShortSword)
            return (1, 3);
        if (group == 0 && number == 5)
            return (2, 3); // 2x3 weapon for swap/near-full tests
        return (1, 1);
    }

    private static void TestSlotCoordinateMapping(Action<bool, string> isTrue)
    {
        for (int r = 0; r < InventoryGridHelper.Rows; r++)
        {
            for (int c = 0; c < InventoryGridHelper.Columns; c++)
            {
                isTrue(InventoryGridHelper.TryGridToSlot(c, r, InventoryGridHelper.MainOffset, out byte slot), $"GridToSlot failed for ({c},{r})");
                isTrue(InventoryGridHelper.TrySlotToGrid(slot, InventoryGridHelper.MainOffset, out int rc, out int rr), $"SlotToGrid failed for slot {slot}");
                isTrue(rc == c && rr == r, $"Round-trip mismatch: ({c},{r}) -> {slot} -> ({rc},{rr})");
            }
        }

        isTrue(!InventoryGridHelper.TrySlotToGrid(11, InventoryGridHelper.MainOffset, out _, out _), "Equipment slot 11 must not map to main bag");
        isTrue(!InventoryGridHelper.TrySlotToGrid(76, InventoryGridHelper.MainOffset, out _, out _), "Extended slot 76 must not map to main bag");
        isTrue(!InventoryGridHelper.TryGridToSlot(8, 0, InventoryGridHelper.MainOffset, out _), "col=8 must fail");
        isTrue(!InventoryGridHelper.TryGridToSlot(0, 8, InventoryGridHelper.MainOffset, out _), "row=8 must fail");
    }

    private static void TestMultiCellPlacementCollision(Action<bool, string> isTrue)
    {
        // Sword (1x3) at col=1, row=0 -> slot 13 occupies slots 13, 21, 29
        var items = new List<KeyValuePair<byte, (int Width, int Height)>>
        {
            new(13, (1, 3))
        };

        isTrue(!InventoryGridHelper.CanPlaceItem(items, 12, 8, 13, 1, 1), "Slot 13 (top of sword) must be occupied");
        isTrue(!InventoryGridHelper.CanPlaceItem(items, 12, 8, 21, 1, 1), "Slot 21 (middle of sword) must be occupied");
        isTrue(!InventoryGridHelper.CanPlaceItem(items, 12, 8, 29, 1, 1), "Slot 29 (bottom of sword) must be occupied");
        isTrue(InventoryGridHelper.CanPlaceItem(items, 12, 8, 37, 1, 1), "Slot 37 (below sword) must be free");
        isTrue(InventoryGridHelper.CanPlaceItem(items, 12, 8, 12, 1, 1), "Slot 12 (left of sword) must be free");
        isTrue(InventoryGridHelper.CanPlaceItem(items, 12, 8, 14, 1, 1), "Slot 14 (right of sword) must be free");

        // Sword (1x3) cannot start at row 6 (would overflow row 8)
        isTrue(!InventoryGridHelper.CanPlaceItem(items, 12, 8, (byte)(12 + 6 * 8), 1, 3), "1x3 sword at row 6 must fail bounds check");
        isTrue(InventoryGridHelper.CanPlaceItem(items, 12, 8, (byte)(12 + 5 * 8), 1, 3), "1x3 sword at row 5 must fit");
    }

    private static void TestMoveAndSwap(Action<bool, string> isTrue)
    {
        // Sword 1x3 at (0,0)=12, Potion 1x1 at (1,0)=13, Potion 1x1 at (2,0)=14, Potion 1x1 at (2,1)=22
        var items = new List<KeyValuePair<byte, (int Width, int Height)>>
        {
            new(12, (1, 3)),
            new(13, (1, 1)),
            new(14, (1, 1)),
            new(22, (1, 1))
        };

        // Move sword to empty (4,0)=16 -> Move
        var movePlan = InventoryGridHelper.PlanMoveOrSwap(items, 12, 16, 12, 8);
        isTrue(movePlan.Kind == InventoryMoveKind.Move && movePlan.TargetSlot == 16, "Move to empty slot must succeed");

        // Swap sword 1x3 at (0,0)=12 with single potion 1x1 at (1,0)=13 -> Swap!
        var swapPlan = InventoryGridHelper.PlanMoveOrSwap(items, 12, 13, 12, 8);
        isTrue(swapPlan.Kind == InventoryMoveKind.Swap && swapPlan.SwapItemSlot == 13 && swapPlan.SwapItemDestSlot == 12,
            "1x3 sword swapped with single 1x1 potion must succeed");

        // Swap sword 1x3 at (0,0)=12 with (2,0)=14 (blocked by BOTH 14 and 22) -> Invalid
        var blockedPlan = InventoryGridHelper.PlanMoveOrSwap(items, 12, 14, 12, 8);
        isTrue(blockedPlan.Kind == InventoryMoveKind.Invalid, "Swap colliding with 2 items must fail");

        // Out-of-bounds move for 1x3 sword to bottom row -> Invalid
        var oobPlan = InventoryGridHelper.PlanMoveOrSwap(items, 12, 12 + 6 * 8, 12, 8);
        isTrue(oobPlan.Kind == InventoryMoveKind.Invalid, "1x3 sword move out-of-bounds must fail");

        // Same slot -> SameSlot
        var samePlan = InventoryGridHelper.PlanMoveOrSwap(items, 12, 12, 12, 8);
        isTrue(samePlan.Kind == InventoryMoveKind.SameSlot, "Move to same slot must be SameSlot");
    }

    private static void TestPickupNearFull(Action<bool, string> isTrue)
    {
        // Fill rows 0..7 leaving only two isolated 1x1 holes at (7,7)=75 and (0,7)=68
        var list = new List<OfflineItemData>();
        for (int r = 0; r < 8; r++)
        {
            for (int c = 0; c < 8; c++)
            {
                if ((c == 0 && r == 7) || (c == 7 && r == 7))
                    continue;
                InventoryGridHelper.TryGridToSlot(c, r, 12, out byte slot);
                list.Add(OfflineItemCodec.CreateHealingPotion(slot, 3));
            }
        }

        // 1x1 fits in first hole (0,7) = slot 68
        isTrue(InventoryGridHelper.TryFindFirstFreeSlotOffline(list, 1, 1, 0, out byte free1, TestSizeResolver) && free1 == 68,
            $"Expected 1x1 free slot 68, got {free1}");

        // 1x3 sword cannot fit anywhere
        isTrue(!InventoryGridHelper.TryFindFirstFreeSlotOffline(list, 1, 3, 0, out _, TestSizeResolver),
            "1x3 sword must fail when only 1x1 holes remain");

        // Fill remaining 2 holes -> 1x1 must fail (never fall back to slot 12!)
        list.Add(OfflineItemCodec.CreateHealingPotion(68, 3));
        list.Add(OfflineItemCodec.CreateHealingPotion(75, 3));
        isTrue(!InventoryGridHelper.TryFindFirstFreeSlotOffline(list, 1, 1, 0, out _, TestSizeResolver),
            "Full bag must return false instead of returning slot 12");
    }

    private static void TestRelocateOverlappingItems(Action<bool, string> isTrue)
    {
        // Simulate the exact screenshot bug:
        // Short Sword 1x3 at slot 13 (col 1, row 0), potions stacked onto slots 21 (col 1, row 1) and 29 (col 1, row 2)!
        // Plus Short Sword 1x3 at slot 17 (col 5, row 0) with a jewel stacked on slot 25 (col 5, row 1).
        var items = new List<OfflineItemData>
        {
            OfflineItemCodec.CreateShortSword(13),
            OfflineItemCodec.CreateHealingPotion(21, 5),
            OfflineItemCodec.CreateManaPotion(29, 7),
            OfflineItemCodec.CreateShortSword(17),
            OfflineItemCodec.CreateItem(25, 14, 13, 0, 1) // Jewel of Bless
        };

        int originalCount = items.Count;
        var report = InventoryGridHelper.RelocateOverlappingOfflineItems(items, 0, TestSizeResolver);

        isTrue(items.Count == originalCount, "Relocation must NEVER lose any item");
        isTrue(report.Count == 3, $"Expected 3 colliding items relocated, got {report.Count}");
        foreach (var entry in report)
            isTrue(entry.Placed, $"Relocated item from slot {entry.OldSlot} should be placed");

        // Verify zero overlaps remain on the 8x8 grid
        var grid = new int[8, 8];
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                grid[x, y] = -1;

        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            var (w, h) = TestSizeResolver(it.Group, it.Number)!.Value;
            isTrue(InventoryGridHelper.TrySlotToGrid(it.Slot, 12, out int gx, out int gy), $"Relocated slot {it.Slot} invalid");
            for (int dy = 0; dy < h; dy++)
            {
                for (int dx = 0; dx < w; dx++)
                {
                    isTrue(grid[gx + dx, gy + dy] == -1, $"Overlap detected at ({gx + dx},{gy + dy}) after relocation!");
                    grid[gx + dx, gy + dy] = i;
                }
            }
        }
    }

    private static void TestExtendedDurabilityAndJewels(Action<bool, string> isTrue)
    {
        var potData = OfflineItemCodec.CreateHealingPotion(12, count: 33);
        var rawPot = OfflineItemCodec.ToRaw(potData);
        isTrue(rawPot[2] == 0, "Extended potion byte[2] is level=0");
        isTrue(rawPot[3] == 33, "Extended potion byte[3] is durability=33");
        var decodedPot = OfflineItemCodec.FromRaw(12, rawPot);
        isTrue(decodedPot != null && decodedPot.Durability == 33, $"Expected durability 33, got {decodedPot?.Durability}");

        var blessRaw = OfflineItemCodec.ToRaw(OfflineItemCodec.CreateItem(13, group: 14, number: 13, level: 0, durability: 1));
        var decodedBless = OfflineItemCodec.FromRaw(13, blessRaw);
        isTrue(decodedBless != null && decodedBless.Group == 14 && decodedBless.Number == 13,
            "Jewel of Bless must decode as group 14, number 13");
    }
}
