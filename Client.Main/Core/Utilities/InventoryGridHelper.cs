#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Core;

namespace Client.Main.Core.Utilities
{
    public enum InventoryMoveKind
    {
        Invalid = 0,
        SameSlot = 1,
        Move = 2,
        Swap = 3
    }

    public readonly struct InventoryMovePlan
    {
        public readonly InventoryMoveKind Kind;
        public readonly byte SourceSlot;
        public readonly byte TargetSlot;
        public readonly byte SwapItemSlot;
        public readonly byte SwapItemDestSlot;

        public InventoryMovePlan(
            InventoryMoveKind kind,
            byte sourceSlot = 0,
            byte targetSlot = 0,
            byte swapItemSlot = 0,
            byte swapItemDestSlot = 0)
        {
            Kind = kind;
            SourceSlot = sourceSlot;
            TargetSlot = targetSlot;
            SwapItemSlot = swapItemSlot;
            SwapItemDestSlot = swapItemDestSlot;
        }
    }

    public readonly struct InventoryRelocationEntry
    {
        public readonly byte OldSlot;
        public readonly byte NewSlot;
        public readonly bool Placed;

        public InventoryRelocationEntry(byte oldSlot, byte newSlot, bool placed)
        {
            OldSlot = oldSlot;
            NewSlot = newSlot;
            Placed = placed;
        }
    }

    /// <summary>
    /// Shared width×height grid math, collision checking, swap validation, and overlap relocation
    /// for MU Online 8×8 inventory pages.
    /// </summary>
    public static class InventoryGridHelper
    {
        public const int Columns = 8;
        public const int Rows = 8;
        public const int MainSlotCount = Columns * Rows;
        public const int MainOffset = OfflineItemCodec.InventoryStartSlot; // 12
        public const int ExtendedOffset = MainOffset + MainSlotCount;       // 76

        public static bool TrySlotToGrid(int slot, int pageOffset, out int col, out int row)
        {
            int rel = slot - pageOffset;
            if (rel < 0 || rel >= MainSlotCount)
            {
                col = -1;
                row = -1;
                return false;
            }

            col = rel % Columns;
            row = rel / Columns;
            return true;
        }

        public static bool TryGridToSlot(int col, int row, int pageOffset, out byte slot)
        {
            if (col < 0 || col >= Columns || row < 0 || row >= Rows)
            {
                slot = 0;
                return false;
            }

            int value = pageOffset + row * Columns + col;
            if (value < 0 || value > byte.MaxValue)
            {
                slot = 0;
                return false;
            }

            slot = (byte)value;
            return true;
        }

        public static (int Width, int Height) GetItemSize(
            byte group,
            short number,
            Func<byte, short, (int Width, int Height)?>? sizeResolver = null)
        {
            if (sizeResolver != null)
            {
                var resolved = sizeResolver(group, number);
                if (resolved.HasValue)
                    return (Math.Max(1, resolved.Value.Width), Math.Max(1, resolved.Value.Height));
            }

            try
            {
                var def = ItemDatabase.GetItemDefinition(group, number);
                if (def != null)
                    return (Math.Max(1, def.Width), Math.Max(1, def.Height));
            }
            catch
            {
                // Headless/early-boot fallback when ItemDatabase or MuGame isn't initialized yet.
            }

            // Safe fallback for offline starter/drop items when item.bmd is not loaded yet.
            if (group == OfflineItemCodec.GroupSwords && number == OfflineItemCodec.ItemShortSword)
                return (1, 3);

            return (1, 1);
        }

        public static (int Width, int Height) GetItemSize(
            ReadOnlySpan<byte> rawData,
            Func<byte, short, (int Width, int Height)?>? sizeResolver = null)
        {
            if (ItemDataParser.TryGetGroupAndNumber(rawData, out byte group, out short number))
                return GetItemSize(group, number, sizeResolver);

            return (1, 1);
        }

        public static int GetUnlockedRowsForPage(int pageOffset, byte expansionState)
        {
            if (pageOffset == MainOffset)
                return Rows;
            if (pageOffset == ExtendedOffset)
                return Math.Clamp(expansionState * 4, 0, Rows);
            return 0;
        }

        /// <summary>
        /// Builds an 8×8 grid storing the owning inventory slot index in every cell, or -1 if empty.
        /// </summary>
        public static int[,] BuildOccupancyGrid(
            IEnumerable<KeyValuePair<byte, (int Width, int Height)>> items,
            int pageOffset,
            int ignoreSlot = -1)
        {
            var grid = new int[Columns, Rows];
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Columns; x++)
                    grid[x, y] = -1;

            if (items == null)
                return grid;

            foreach (var entry in items)
            {
                int slot = entry.Key;
                if (slot == ignoreSlot)
                    continue;
                if (!TrySlotToGrid(slot, pageOffset, out int gx, out int gy))
                    continue;

                int w = Math.Max(1, entry.Value.Width);
                int h = Math.Max(1, entry.Value.Height);
                for (int dy = 0; dy < h; dy++)
                {
                    for (int dx = 0; dx < w; dx++)
                    {
                        int cx = gx + dx;
                        int cy = gy + dy;
                        if (cx >= 0 && cx < Columns && cy >= 0 && cy < Rows && grid[cx, cy] < 0)
                            grid[cx, cy] = slot;
                    }
                }
            }

            return grid;
        }

        public static bool CanPlaceAt(
            int[,] occupancy,
            int col,
            int row,
            int width,
            int height,
            int maxRows = Rows,
            int ignoreSlot = -1)
        {
            int w = Math.Max(1, width);
            int h = Math.Max(1, height);
            int allowedRows = Math.Clamp(maxRows, 0, Rows);
            if (col < 0 || row < 0 || col + w > Columns || row + h > allowedRows)
                return false;

            for (int dy = 0; dy < h; dy++)
            {
                for (int dx = 0; dx < w; dx++)
                {
                    int occupant = occupancy[col + dx, row + dy];
                    if (occupant >= 0 && occupant != ignoreSlot)
                        return false;
                }
            }

            return true;
        }

        public static bool CanPlaceItem(
            IEnumerable<KeyValuePair<byte, (int Width, int Height)>> items,
            int pageOffset,
            int maxRows,
            byte targetSlot,
            int itemWidth,
            int itemHeight,
            int ignoreSlot = -1)
        {
            if (!TrySlotToGrid(targetSlot, pageOffset, out int col, out int row))
                return false;

            var grid = BuildOccupancyGrid(items, pageOffset, ignoreSlot);
            return CanPlaceAt(grid, col, row, itemWidth, itemHeight, maxRows, ignoreSlot);
        }

        public static bool TryFindFirstFreeSlot(
            int[,] occupancy,
            int pageOffset,
            int maxRows,
            int itemWidth,
            int itemHeight,
            out byte freeSlot)
        {
            freeSlot = 0;
            int w = Math.Max(1, itemWidth);
            int h = Math.Max(1, itemHeight);
            int allowedRows = Math.Clamp(maxRows, 0, Rows);
            if (allowedRows <= 0 || w > Columns || h > allowedRows)
                return false;

            for (int y = 0; y <= allowedRows - h; y++)
            {
                for (int x = 0; x <= Columns - w; x++)
                {
                    if (CanPlaceAt(occupancy, x, y, w, h, allowedRows))
                        return TryGridToSlot(x, y, pageOffset, out freeSlot);
                }
            }

            return false;
        }

        public static bool TryFindFirstFreeSlot(
            IEnumerable<KeyValuePair<byte, (int Width, int Height)>> items,
            int pageOffset,
            int maxRows,
            int itemWidth,
            int itemHeight,
            int ignoreSlot,
            out byte freeSlot)
        {
            var grid = BuildOccupancyGrid(items, pageOffset, ignoreSlot);
            return TryFindFirstFreeSlot(grid, pageOffset, maxRows, itemWidth, itemHeight, out freeSlot);
        }

        public static bool TryFindFirstFreeSlotOffline(
            IReadOnlyList<OfflineItemData>? items,
            int itemWidth,
            int itemHeight,
            byte expansionState,
            out byte freeSlot,
            Func<byte, short, (int Width, int Height)?>? sizeResolver = null)
        {
            var entries = ToSizeEntries(items, sizeResolver);
            int mainRows = GetUnlockedRowsForPage(MainOffset, expansionState);
            if (TryFindFirstFreeSlot(entries, MainOffset, mainRows, itemWidth, itemHeight, ignoreSlot: -1, out freeSlot))
                return true;

            int extRows = GetUnlockedRowsForPage(ExtendedOffset, expansionState);
            if (extRows > 0 && TryFindFirstFreeSlot(entries, ExtendedOffset, extRows, itemWidth, itemHeight, ignoreSlot: -1, out freeSlot))
                return true;

            freeSlot = 0;
            return false;
        }

        /// <summary>
        /// Plans a move or 1-for-1 swap inside an inventory page while guaranteeing zero cell overlap.
        /// </summary>
        public static InventoryMovePlan PlanMoveOrSwap(
            IReadOnlyList<KeyValuePair<byte, (int Width, int Height)>> items,
            byte sourceSlot,
            byte targetSlot,
            int pageOffset,
            int maxRows)
        {
            if (sourceSlot == targetSlot)
                return new InventoryMovePlan(InventoryMoveKind.SameSlot, sourceSlot, targetSlot);

            if (!TrySlotToGrid(targetSlot, pageOffset, out int tx, out int ty))
                return new InventoryMovePlan(InventoryMoveKind.Invalid);

            int srcW = 1, srcH = 1;
            bool foundSrc = false;
            var sizesBySlot = new Dictionary<byte, (int Width, int Height)>();
            for (int i = 0; i < items.Count; i++)
            {
                var kv = items[i];
                var sz = (Math.Max(1, kv.Value.Width), Math.Max(1, kv.Value.Height));
                sizesBySlot[kv.Key] = sz;
                if (kv.Key == sourceSlot)
                {
                    srcW = sz.Item1;
                    srcH = sz.Item2;
                    foundSrc = true;
                }
            }

            if (!foundSrc)
                return new InventoryMovePlan(InventoryMoveKind.Invalid);

            int allowedRows = Math.Clamp(maxRows, 0, Rows);
            if (tx + srcW > Columns || ty + srcH > allowedRows)
                return new InventoryMovePlan(InventoryMoveKind.Invalid);

            var gridWithoutSource = BuildOccupancyGrid(items, pageOffset, ignoreSlot: sourceSlot);
            int blockingSlot = -1;
            for (int dy = 0; dy < srcH; dy++)
            {
                for (int dx = 0; dx < srcW; dx++)
                {
                    int occ = gridWithoutSource[tx + dx, ty + dy];
                    if (occ < 0)
                        continue;

                    if (blockingSlot < 0)
                        blockingSlot = occ;
                    else if (blockingSlot != occ)
                        return new InventoryMovePlan(InventoryMoveKind.Invalid); // More than 1 blocking item
                }
            }

            if (blockingSlot < 0)
                return new InventoryMovePlan(InventoryMoveKind.Move, sourceSlot, targetSlot);

            // Check if the single blocking item can move cleanly to sourceSlot (only valid for same-page moves).
            if (!TrySlotToGrid(sourceSlot, pageOffset, out int sx, out int sy))
                return new InventoryMovePlan(InventoryMoveKind.Invalid);

            if (!sizesBySlot.TryGetValue((byte)blockingSlot, out var otherSize))
                return new InventoryMovePlan(InventoryMoveKind.Invalid);

            // Build grid without either source or blocking item, then place source at target and blocking at source.
            var gridWithoutBoth = new int[Columns, Rows];
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Columns; x++)
                    gridWithoutBoth[x, y] = -1;

            for (int i = 0; i < items.Count; i++)
            {
                var kv = items[i];
                if (kv.Key == sourceSlot || kv.Key == blockingSlot)
                    continue;
                if (!TrySlotToGrid(kv.Key, pageOffset, out int gx, out int gy))
                    continue;

                int w = Math.Max(1, kv.Value.Width);
                int h = Math.Max(1, kv.Value.Height);
                for (int dy = 0; dy < h; dy++)
                    for (int dx = 0; dx < w; dx++)
                        if (gx + dx < Columns && gy + dy < Rows)
                            gridWithoutBoth[gx + dx, gy + dy] = kv.Key;
            }

            if (!CanPlaceAt(gridWithoutBoth, tx, ty, srcW, srcH, allowedRows))
                return new InventoryMovePlan(InventoryMoveKind.Invalid);

            // Mark source's new footprint before checking blocking item's destination at sourceSlot.
            for (int dy = 0; dy < srcH; dy++)
                for (int dx = 0; dx < srcW; dx++)
                    gridWithoutBoth[tx + dx, ty + dy] = sourceSlot;

            if (!CanPlaceAt(gridWithoutBoth, sx, sy, otherSize.Width, otherSize.Height, allowedRows))
                return new InventoryMovePlan(InventoryMoveKind.Invalid);

            return new InventoryMovePlan(
                InventoryMoveKind.Swap,
                sourceSlot,
                targetSlot,
                swapItemSlot: (byte)blockingSlot,
                swapItemDestSlot: sourceSlot);
        }

        /// <summary>
        /// Relocates any overlapping or out-of-bounds inventory items into the first free valid slot
        /// without deleting any item. Returns the list of relocated / unplaceable items.
        /// </summary>
        public static List<InventoryRelocationEntry> RelocateOverlappingOfflineItems(
            List<OfflineItemData> items,
            byte expansionState,
            Func<byte, short, (int Width, int Height)?>? sizeResolver = null)
        {
            var report = new List<InventoryRelocationEntry>();
            if (items == null || items.Count == 0)
                return report;

            int mainRows = GetUnlockedRowsForPage(MainOffset, expansionState);
            int extRows = GetUnlockedRowsForPage(ExtendedOffset, expansionState);

            var mainGrid = CreateEmptyGrid();
            var extGrid = CreateEmptyGrid();
            var pending = new List<(OfflineItemData Item, int Width, int Height)>();

            // First pass: keep every item whose current slot is valid and non-overlapping.
            // Prefer keeping larger items (e.g., 1×3 swords) in place before 1×1 potions if they collide.
            var ordered = new List<(OfflineItemData Item, int Width, int Height, int OriginalIndex)>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it == null) continue;
                var (w, h) = GetItemSize(it.Group, it.Number, sizeResolver);
                ordered.Add((it, w, h, i));
            }

            ordered.Sort((a, b) =>
            {
                int areaCmp = (b.Width * b.Height).CompareTo(a.Width * a.Height);
                if (areaCmp != 0) return areaCmp;
                int slotCmp = a.Item.Slot.CompareTo(b.Item.Slot);
                return slotCmp != 0 ? slotCmp : a.OriginalIndex.CompareTo(b.OriginalIndex);
            });

            for (int i = 0; i < ordered.Count; i++)
            {
                var (it, w, h, _) = ordered[i];
                if (TrySlotToGrid(it.Slot, MainOffset, out int mc, out int mr) &&
                    CanPlaceAt(mainGrid, mc, mr, w, h, mainRows))
                {
                    MarkGrid(mainGrid, mc, mr, w, h, it.Slot);
                }
                else if (extRows > 0 &&
                         TrySlotToGrid(it.Slot, ExtendedOffset, out int ec, out int er) &&
                         CanPlaceAt(extGrid, ec, er, w, h, extRows))
                {
                    MarkGrid(extGrid, ec, er, w, h, it.Slot);
                }
                else
                {
                    pending.Add((it, w, h));
                }
            }

            // Second pass: relocate colliding / out-of-bounds items to the first free slot.
            for (int i = 0; i < pending.Count; i++)
            {
                var (it, w, h) = pending[i];
                byte oldSlot = it.Slot;
                if (TryFindFirstFreeSlot(mainGrid, MainOffset, mainRows, w, h, out byte newMain))
                {
                    TrySlotToGrid(newMain, MainOffset, out int c, out int r);
                    MarkGrid(mainGrid, c, r, w, h, newMain);
                    it.Slot = newMain;
                    report.Add(new InventoryRelocationEntry(oldSlot, newMain, placed: true));
                }
                else if (extRows > 0 && TryFindFirstFreeSlot(extGrid, ExtendedOffset, extRows, w, h, out byte newExt))
                {
                    TrySlotToGrid(newExt, ExtendedOffset, out int c, out int r);
                    MarkGrid(extGrid, c, r, w, h, newExt);
                    it.Slot = newExt;
                    report.Add(new InventoryRelocationEntry(oldSlot, newExt, placed: true));
                }
                else
                {
                    // Never delete the item; report it as unplaceable so the caller can warn the player.
                    report.Add(new InventoryRelocationEntry(oldSlot, oldSlot, placed: false));
                }
            }

            return report;
        }

        private static int[,] CreateEmptyGrid()
        {
            var grid = new int[Columns, Rows];
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Columns; x++)
                    grid[x, y] = -1;
            return grid;
        }

        private static void MarkGrid(int[,] grid, int col, int row, int w, int h, int slot)
        {
            for (int dy = 0; dy < h; dy++)
                for (int dx = 0; dx < w; dx++)
                    if (col + dx < Columns && row + dy < Rows)
                        grid[col + dx, row + dy] = slot;
        }

        private static List<KeyValuePair<byte, (int Width, int Height)>> ToSizeEntries(
            IReadOnlyList<OfflineItemData>? items,
            Func<byte, short, (int Width, int Height)?>? sizeResolver)
        {
            var entries = new List<KeyValuePair<byte, (int Width, int Height)>>();
            if (items == null)
                return entries;

            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it == null) continue;
                entries.Add(new KeyValuePair<byte, (int, int)>(it.Slot, GetItemSize(it.Group, it.Number, sizeResolver)));
            }

            return entries;
        }
    }
}
