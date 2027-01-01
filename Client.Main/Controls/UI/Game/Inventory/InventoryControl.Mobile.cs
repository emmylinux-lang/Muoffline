using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Networking;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Controls.UI.Game.Inventory
{
    public partial class InventoryControl
    {
        public const string DefaultItemIconTexturePath = "Interface/newui_item_box.tga";
        public const int MainInventorySlotCount = 64;
        public const int ExtendedSlotOffsetConstant = InventorySlotOffsetConstant + MainInventorySlotCount;

        public static Color GetLevelBadgeColor(int level)
            => level >= 9 ? Theme.Danger :
               level >= 7 ? Theme.Accent :
               level >= 4 ? Theme.Secondary :
               Theme.TextGray;

        public Texture2D ResolveItemTextureForUi(InventoryItem item, int width, int height, GameTime gameTime = null, bool isHovered = false)
        {
            if (gameTime != null)
                _currentGameTime = gameTime;
            if (item == null)
                return null;

            string texturePath = item.Definition?.TexturePath;
            if (string.IsNullOrEmpty(texturePath))
                return null;

            if (!texturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
            {
                if (_itemTextureCache.TryGetValue(texturePath, out var cachedTexture) && cachedTexture != null && !cachedTexture.IsDisposed)
                    return cachedTexture;

                var texture = TextureLoader.Instance.GetTexture2D(texturePath);
                if (texture != null)
                    _itemTextureCache[texturePath] = texture;
                else
                    _ = TextureLoader.Instance.Prepare(texturePath);
                return texture;
            }

            InventoryItem prevHover = _hoveredItem;
            _hoveredItem = isHovered ? item : null;
            try
            {
                return ResolveItemTexture(item, Math.Max(1, width), Math.Max(1, height));
            }
            finally
            {
                _hoveredItem = prevHover;
            }
        }

        public Texture2D TryGetCachedItemTextureForUi(InventoryItem item, int width, int height, GameTime gameTime = null, bool isHovered = false)
        {
            if (gameTime != null)
                _currentGameTime = gameTime;
            if (item == null)
                return null;

            string texturePath = item.Definition?.TexturePath;
            if (string.IsNullOrEmpty(texturePath))
                return null;

            if (!texturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
            {
                if (_itemTextureCache.TryGetValue(texturePath, out var cachedTexture) && cachedTexture != null && !cachedTexture.IsDisposed)
                    return cachedTexture;

                var texture = TextureLoader.Instance.GetTexture2D(texturePath);
                if (texture != null)
                    _itemTextureCache[texturePath] = texture;
                else
                    _ = TextureLoader.Instance.Prepare(texturePath);
                return texture;
            }

            int w = Math.Max(1, width);
            int h = Math.Max(1, height);
            var preview = BmdPreviewRenderer.TryGetCachedPreview(item, w, h);
            if (preview != null && !preview.IsDisposed)
                return preview;

            _ = BMDLoader.Instance.Prepare(texturePath);
            return null;
        }

        public void ConsumeInventorySlot(byte itemSlot, ItemDefinition definition)
        {
            string itemName = definition?.Name?.ToLowerInvariant() ?? string.Empty;
            SoundController.Instance.PlayBuffer(itemName.Contains("apple") ? "Sound/pEatApple.wav" : "Sound/pDrink.wav");

            if (_networkManager == null)
                return;

            var svc = _networkManager.GetCharacterService();
            if (MuGame.AppSettings?.OfflineMode == true)
            {
                _ = svc.SendConsumeItemRequestAsync(itemSlot);
                _networkManager.GetCharacterState()?.RaiseInventoryChanged();
                return;
            }

            _ = Task.Run(async () =>
            {
                await svc.SendConsumeItemRequestAsync(itemSlot);
                await Task.Delay(300);
                var state = _networkManager.GetCharacterState();
                if (state != null)
                    MuGame.ScheduleOnMainThread(state.RaiseInventoryChanged);
            });
        }

        public static void BuildInventoryPageGrid(
            IReadOnlyDictionary<byte, byte[]> allItems,
            int pageOffset,
            List<InventoryItem> outItems,
            InventoryItem[,] outGrid)
        {
            outItems.Clear();
            Array.Clear(outGrid, 0, outGrid.Length);
            if (allItems == null)
                return;

            int endExclusive = pageOffset + MainInventorySlotCount;
            foreach (var entry in allItems)
            {
                int slotIndex = entry.Key;
                byte[] itemData = entry.Value;
                if (itemData == null || slotIndex < pageOffset || slotIndex >= endExclusive)
                    continue;

                int adjusted = slotIndex - pageOffset;
                int gridX = adjusted % Columns;
                int gridY = adjusted / Columns;
                if (gridX < 0 || gridX >= Columns || gridY < 0 || gridY >= Rows)
                    continue;

                string itemName = ItemDatabase.GetItemName(itemData) ?? "Unknown Item";
                ItemDefinition itemDef = ItemDatabase.GetItemDefinition(itemData)
                    ?? new ItemDefinition(0, itemName, 1, 1, DefaultItemIconTexturePath);

                var invItem = new InventoryItem(itemDef, new Point(gridX, gridY), itemData)
                {
                    Durability = ItemDatabase.GetItemDurability(itemData)
                };

                if (CanPlaceRaw(outGrid, invItem, invItem.GridPosition))
                {
                    outItems.Add(invItem);
                    PlaceRaw(outGrid, invItem);
                }
            }
        }

        public static void BuildEquippedMap(
            IReadOnlyDictionary<byte, byte[]> allItems,
            Dictionary<byte, InventoryItem> outEquipped)
        {
            outEquipped.Clear();
            if (allItems == null)
                return;

            foreach (var entry in allItems)
            {
                if (entry.Key > 11 || entry.Value == null)
                    continue;

                byte[] itemData = entry.Value;
                ItemDefinition itemDef = ItemDatabase.GetItemDefinition(itemData)
                    ?? new ItemDefinition(0, ItemDatabase.GetItemName(itemData) ?? "Unknown Item", 1, 1, DefaultItemIconTexturePath);
                outEquipped[entry.Key] = new InventoryItem(itemDef, Point.Zero, itemData)
                {
                    Durability = ItemDatabase.GetItemDurability(itemData)
                };
            }
        }

        public static bool CanClassDualWield(CharacterClassNumber cls)
            => cls is CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster
                or CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster
                or CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster;

        public static bool TryResolveEquipSlot(
            ItemDefinition def,
            IReadOnlyDictionary<byte, InventoryItem> equippedItems,
            CharacterClassNumber characterClass,
            out byte targetSlot)
        {
            targetSlot = 0;
            if (def == null)
                return false;

            string nameLower = def.Name?.ToLowerInvariant() ?? string.Empty;
            switch (def.Group)
            {
                case 0: case 1: case 2: case 3:
                    targetSlot = (!def.TwoHanded && CanClassDualWield(characterClass) &&
                                  equippedItems != null && equippedItems.ContainsKey(0) && !equippedItems.ContainsKey(1))
                        ? (byte)1 : (byte)0;
                    return true;
                case 4:
                    targetSlot = def.Id == 15 ? (byte)0 : def.Id == 7 ? (byte)1 : nameLower.Contains("crossbow") ? (byte)0 : (byte)1;
                    return true;
                case 5:
                    targetSlot = (def.Id >= 21 && def.Id <= 23) || nameLower.Contains("book of") ? (byte)1 : (byte)0;
                    return true;
                case 6: targetSlot = 1; return true;
                case 7: targetSlot = 2; return true;
                case 8: targetSlot = 3; return true;
                case 9: targetSlot = 4; return true;
                case 10: targetSlot = 5; return true;
                case 11: targetSlot = 6; return true;
                case 12:
                    if (ItemDatabase.IsWingItem(12, def.Id) || nameLower.Contains("wing") || nameLower.Contains("cape") || nameLower.Contains("cloak"))
                    {
                        targetSlot = 7;
                        return true;
                    }
                    return false;
                case 13:
                    if (def.Id == 5 || nameLower.Contains("dark raven")) { targetSlot = 1; return true; }
                    if (nameLower.Contains("pendant") || nameLower.Contains("necklace") || def.Id is 12 or 13 or 25 or 26 or 27 or 28 or 109) { targetSlot = 9; return true; }
                    if (nameLower.Contains("ring") || def.Id is 8 or 9 or 10 or 20 or 21 or 22 or 23 or 24 or 38 or 39 or 40 or 41 or 42)
                    {
                        targetSlot = (equippedItems == null || !equippedItems.ContainsKey(10)) ? (byte)10 : (!equippedItems.ContainsKey(11) ? (byte)11 : (byte)10);
                        return true;
                    }
                    targetSlot = 8;
                    return true;
                default:
                    return false;
            }
        }

        public bool TryToggleEquipItem(byte sourceSlot, int preferredPageOffset, out string statusMessage)
        {
            statusMessage = null;
            var network = _networkManager ?? MuGame.Network;
            var state = network?.GetCharacterState();
            if (state == null)
            {
                statusMessage = "Không tìm thấy dữ liệu nhân vật.";
                return false;
            }

            var allItems = state.GetInventoryItems();
            if (!allItems.TryGetValue(sourceSlot, out var rawData) || rawData == null)
                return false;

            var def = ItemDatabase.GetItemDefinition(rawData);
            string displayName = def?.Name ?? ItemDatabase.GetItemName(rawData) ?? "vật phẩm";
            bool isOffline = MuGame.AppSettings?.OfflineMode == true;

            if (sourceSlot < InventorySlotOffsetConstant)
            {
                int w = Math.Max(1, def?.Width ?? 1);
                int h = Math.Max(1, def?.Height ?? 1);
                int otherPageOffset = preferredPageOffset == ExtendedSlotOffsetConstant ? InventorySlotOffsetConstant : ExtendedSlotOffsetConstant;
                int prefRows = GetUnlockedRowsForPage(preferredPageOffset, state.InventoryExpansionState);
                int otherRows = GetUnlockedRowsForPage(otherPageOffset, state.InventoryExpansionState);

                if (!TryFindFirstFreeSlotInPage(allItems, preferredPageOffset, prefRows, w, h, sourceSlot, out byte destSlot) &&
                    !TryFindFirstFreeSlotInPage(allItems, otherPageOffset, otherRows, w, h, sourceSlot, out destSlot))
                {
                    statusMessage = "Túi đồ đã đầy.";
                    return false;
                }

                ExecuteInventoryMove(network, state, sourceSlot, destSlot, rawData, isOffline);
                statusMessage = $"Đã tháo: {displayName}";
                return true;
            }

            var equippedMap = new Dictionary<byte, InventoryItem>();
            BuildEquippedMap(allItems, equippedMap);
            if (!TryResolveEquipSlot(def, equippedMap, state.Class, out byte equipSlot))
            {
                statusMessage = $"Không thể mặc: {displayName}";
                return false;
            }

            if (def != null && !ItemUiHelper.CanEquipItem(def, ItemDatabase.ParseItemDetails(rawData), state, out string reqReason))
            {
                statusMessage = reqReason;
                return false;
            }

            if (isOffline)
            {
                if (allItems.TryGetValue(equipSlot, out var existingRaw) && existingRaw != null)
                {
                    var existingDef = ItemDatabase.GetItemDefinition(existingRaw);
                    int ew = Math.Max(1, existingDef?.Width ?? 1);
                    int eh = Math.Max(1, existingDef?.Height ?? 1);
                    int sourcePage = sourceSlot >= ExtendedSlotOffsetConstant ? ExtendedSlotOffsetConstant : InventorySlotOffsetConstant;
                    int sourceMaxRows = GetUnlockedRowsForPage(sourcePage, state.InventoryExpansionState);
                    byte existingDestSlot = sourceSlot;
                    if (!CanPlaceRawItemAtSlot(allItems, sourceSlot, sourceMaxRows, sourcePage, ew, eh, sourceSlot))
                    {
                        int mainRows = GetUnlockedRowsForPage(InventorySlotOffsetConstant, state.InventoryExpansionState);
                        int extRows = GetUnlockedRowsForPage(ExtendedSlotOffsetConstant, state.InventoryExpansionState);
                        if (!TryFindFirstFreeSlotInPage(allItems, InventorySlotOffsetConstant, mainRows, ew, eh, sourceSlot, out existingDestSlot) &&
                            !TryFindFirstFreeSlotInPage(allItems, ExtendedSlotOffsetConstant, extRows, ew, eh, sourceSlot, out existingDestSlot))
                        {
                            statusMessage = "Túi đồ không đủ chỗ để đổi.";
                            return false;
                        }
                    }

                    state.RemoveInventoryItem(sourceSlot);
                    state.RemoveInventoryItem(equipSlot);
                    state.AddOrUpdateInventoryItem(equipSlot, rawData);
                    state.AddOrUpdateInventoryItem(existingDestSlot, existingRaw);
                }
                else
                {
                    state.RemoveInventoryItem(sourceSlot);
                    state.AddOrUpdateInventoryItem(equipSlot, rawData);
                }
                MuGame.OfflineSaveService?.RequestAutoSave(state);
                statusMessage = $"Đã mặc: {displayName}";
                return true;
            }

            ExecuteInventoryMove(network, state, sourceSlot, equipSlot, rawData, isOffline: false);
            statusMessage = $"Đã mặc: {displayName}";
            return true;
        }

        private static bool CanPlaceRaw(InventoryItem[,] grid, InventoryItem item, Point pos)
        {
            int w = Math.Max(1, item.Definition?.Width ?? 1);
            int h = Math.Max(1, item.Definition?.Height ?? 1);
            if (pos.X < 0 || pos.Y < 0 || pos.X + w > Columns || pos.Y + h > Rows)
                return false;
            for (int y = pos.Y; y < pos.Y + h; y++)
                for (int x = pos.X; x < pos.X + w; x++)
                    if (grid[x, y] != null) return false;
            return true;
        }

        private static void PlaceRaw(InventoryItem[,] grid, InventoryItem item)
        {
            int w = Math.Max(1, item.Definition?.Width ?? 1);
            int h = Math.Max(1, item.Definition?.Height ?? 1);
            for (int y = item.GridPosition.Y; y < item.GridPosition.Y + h; y++)
                for (int x = item.GridPosition.X; x < item.GridPosition.X + w; x++)
                    grid[x, y] = item;
        }

        private static int GetUnlockedRowsForPage(int pageOffset, byte expansionState)
            => pageOffset == InventorySlotOffsetConstant ? Rows
             : pageOffset == ExtendedSlotOffsetConstant ? Math.Clamp(expansionState * 4, 0, Rows)
             : 0;

        private static bool TryFindFirstFreeSlotInPage(
            IReadOnlyDictionary<byte, byte[]> allItems,
            int pageOffset,
            int maxRows,
            int width,
            int height,
            byte ignoreSlot,
            out byte slot)
        {
            slot = 0;
            if (maxRows <= 0) return false;
            var grid = new bool[Columns, maxRows];
            int end = pageOffset + maxRows * Columns;
            foreach (var kvp in allItems)
            {
                if (kvp.Key == ignoreSlot || kvp.Key < pageOffset || kvp.Key >= end || kvp.Value == null) continue;
                int adj = kvp.Key - pageOffset;
                int gx = adj % Columns, gy = adj / Columns;
                var d = ItemDatabase.GetItemDefinition(kvp.Value);
                int iw = Math.Max(1, d?.Width ?? 1), ih = Math.Max(1, d?.Height ?? 1);
                for (int y = gy; y < Math.Min(maxRows, gy + ih); y++)
                    for (int x = gx; x < Math.Min(Columns, gx + iw); x++)
                        grid[x, y] = true;
            }
            for (int y = 0; y <= maxRows - height; y++)
            {
                for (int x = 0; x <= Columns - width; x++)
                {
                    bool free = true;
                    for (int dy = 0; dy < height && free; dy++)
                        for (int dx = 0; dx < width && free; dx++)
                            if (grid[x + dx, y + dy]) free = false;
                    if (free)
                    {
                        slot = (byte)(pageOffset + y * Columns + x);
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool CanPlaceRawItemAtSlot(
            IReadOnlyDictionary<byte, byte[]> allItems,
            byte targetSlot,
            int maxRows,
            int pageOffset,
            int width,
            int height,
            byte ignoreSlot)
        {
            if (maxRows <= 0 || targetSlot < pageOffset) return false;
            int adj = targetSlot - pageOffset;
            int tx = adj % Columns, ty = adj / Columns;
            if (tx + width > Columns || ty + height > maxRows) return false;
            var grid = new bool[Columns, maxRows];
            int end = pageOffset + maxRows * Columns;
            foreach (var kvp in allItems)
            {
                if (kvp.Key == ignoreSlot || kvp.Key < pageOffset || kvp.Key >= end || kvp.Value == null) continue;
                int a = kvp.Key - pageOffset;
                int gx = a % Columns, gy = a / Columns;
                var d = ItemDatabase.GetItemDefinition(kvp.Value);
                int iw = Math.Max(1, d?.Width ?? 1), ih = Math.Max(1, d?.Height ?? 1);
                for (int y = gy; y < Math.Min(maxRows, gy + ih); y++)
                    for (int x = gx; x < Math.Min(Columns, gx + iw); x++)
                        grid[x, y] = true;
            }
            for (int dy = 0; dy < height; dy++)
                for (int dx = 0; dx < width; dx++)
                    if (grid[tx + dx, ty + dy]) return false;
            return true;
        }

        private static void ExecuteInventoryMove(
            NetworkManager network,
            CharacterState state,
            byte fromSlot,
            byte toSlot,
            byte[] rawData,
            bool isOffline)
        {
            if (isOffline)
            {
                state.RemoveInventoryItem(fromSlot);
                state.AddOrUpdateInventoryItem(toSlot, rawData);
                MuGame.OfflineSaveService?.RequestAutoSave(state);
                return;
            }
            var svc = network?.GetCharacterService();
            if (svc == null) return;
            var version = network.TargetVersion;
            var raw = rawData ?? Array.Empty<byte>();
            state.StashPendingInventoryMove(fromSlot, toSlot);
            _ = Task.Run(async () =>
            {
                await svc.SendItemMoveRequestAsync(fromSlot, toSlot, version, raw);
                await Task.Delay(1200);
                if (state.IsInventoryMovePending(fromSlot, toSlot))
                    MuGame.ScheduleOnMainThread(state.RaiseInventoryChanged);
            });
        }
    }
}
