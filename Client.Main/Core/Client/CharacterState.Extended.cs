using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Client.Main.Core.Utilities;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Core.Client
{
    public partial class CharacterState
    {
        internal sealed record StorageMove(ItemStorageKind Source, byte From, ItemStorageKind Target, byte To)
        {
            public long StartedAt { get; } = Environment.TickCount64;
            public bool IsShop => Source == ItemStorageKind.PlayerShop || Target == ItemStorageKind.PlayerShop;
            public ItemStorageKind ExternalStorage => Source == ItemStorageKind.Inventory ? Target : Source;
            public bool IsExternal => !IsShop && ExternalStorage != ItemStorageKind.Inventory;
            public bool IsMix => IsExternal && ExternalStorage is not (ItemStorageKind.Vault or ItemStorageKind.Trade);
        }

        private sealed record ShopPrice(byte From, byte To, uint Price)
        {
            public long StartedAt { get; } = Environment.TickCount64;
        }

        // A rejection contains no coordinates. Keep exactly one outstanding move across all storages.
        private readonly object _playerShopMoveLock = new();
        private volatile ShopPrice _pendingPlayerShopPrice;
        private volatile StorageMove _pendingMove;
        private volatile bool _invalidInventory;
        public bool IsStorageMovePending => _pendingMove != null || _invalidInventory || IsPlayerShopPricePending;
        internal StorageMove PendingStorageMove => _pendingMove;
        public bool InventoryRefreshRequired => _invalidInventory ||
            (_pendingMove is { } move && Environment.TickCount64 - move.StartedAt >= 1200) ||
            (_pendingPlayerShopPrice is { } price && Environment.TickCount64 - price.StartedAt >= 1200);

        internal void RequireInventoryRefresh() => _invalidInventory = true;

        /// <summary>

        /// Event ticket used from the inventory while waiting for MiniGameOpeningState (0x91):
        /// (mini game type, item level, inventory slot). Original: g_pMyInventory->SetStandbyItemKey.
        /// </summary>
        public (byte Type, byte Level, byte Slot)? PendingEventTicket { get; set; }

#nullable enable annotations
        /// <summary>MiniGameOpeningState (0x91): (mini game type, minutes until opening, participants).</summary>
        public event Action<byte, int, byte>? MiniGameOpeningStateReceived;
        public void RaiseMiniGameOpeningState(byte type, int minutes, byte users) => MiniGameOpeningStateReceived?.Invoke(type, minutes, users);


        internal volatile ushort[] PlayerShopCurrencies = Array.Empty<ushort>();
        public bool IsPlayerShopOpen { get; private set; }
        public event Action<bool> PlayerShopOpenChanged;

        /// <summary>Titles of the open personal shops in scope (own shop included).</summary>
        public PlayerShopTitleRegistry PlayerShopTitles { get; } = new();

        /// <summary>Title sent with the last shop open request; shown above the hero once the server confirms.</summary>
        public string PendingPlayerShopTitle { get; set; }

        public void SetPlayerShopOpen(bool value)
        {
            if (IsPlayerShopOpen == value) return;
            IsPlayerShopOpen = value;
            if (value)
                PlayerShopTitles.Set(Id, PendingPlayerShopTitle);
            else
                PlayerShopTitles.Remove(Id);
            PlayerShopOpenChanged?.Invoke(value);
        }

        public event Action<byte, byte, uint, bool> PlayerShopPriceResult;
        public event Action<byte, byte, bool> PlayerShopMoveResult;

        public void NotifyPlayerShopMoveResult(byte fromSlot, byte toSlot, bool success)
            => PlayerShopMoveResult?.Invoke(fromSlot, toSlot, success);
        public bool IsPlayerShopPricePending => _pendingPlayerShopPrice != null;

        public bool TryBeginPlayerShopPrice(byte fromSlot, byte toSlot, uint price)
        {
            lock (_playerShopMoveLock)
            {
                if (IsPlayerShopOpen || price == 0 || price > int.MaxValue || fromSlot < 12 || fromSlot >= 236 ||
                    toSlot < 204 || toSlot >= 236 || IsStorageMovePending || !_inventoryItems.ContainsKey(fromSlot)) return false;
                _pendingPlayerShopPrice = new ShopPrice(fromSlot, toSlot, price);
                return true;
            }
        }

        public bool CompletePlayerShopPrice(byte sourceSlot, bool success)
        {
            ShopPrice pending;
            lock (_playerShopMoveLock)
            {
                pending = _pendingPlayerShopPrice;
                if (pending == null || pending.From != sourceSlot) return false;
                _pendingPlayerShopPrice = null;
            }
            PlayerShopPriceResult?.Invoke(pending.From, pending.To, pending.Price, success);
            return true;
        }

        public bool IsPlayerShopMovePending => _pendingMove?.IsShop == true;

        public bool TryBeginPlayerShopMove(byte fromSlot, byte toSlot)
            => fromSlot >= 12 && toSlot >= 12 && (fromSlot >= 204 || toSlot >= 204) &&
                TryBeginStorageMove(fromSlot >= 204 ? ItemStorageKind.PlayerShop : ItemStorageKind.Inventory, fromSlot,
                toSlot >= 204 ? ItemStorageKind.PlayerShop : ItemStorageKind.Inventory, toSlot);

        public bool TryFinishPlayerShopMove(byte? targetSlot, out byte fromSlot)
        {
            lock (_playerShopMoveLock)
            {
                if (_pendingMove is not { IsShop: true } move || (targetSlot.HasValue && move.To != targetSlot.Value))
                {
                    fromSlot = 0;
                    return false;
                }
                fromSlot = move.From;
                _pendingMove = null;
                return true;
            }
        }

        public bool TryBeginStorageMove(ItemStorageKind source, byte from, ItemStorageKind target, byte to)
        {
            lock (_playerShopMoveLock)
            {
                if (IsStorageMovePending || !IsStorageSlot(source, from) || !IsStorageSlot(target, to) ||
                    (source != target && source != ItemStorageKind.Inventory && target != ItemStorageKind.Inventory) ||
                    !GetMoveStorage(source).ContainsKey(from) ||
                    (IsPlayerShopOpen && (source == ItemStorageKind.PlayerShop || target == ItemStorageKind.PlayerShop)))
                    return false;

                _pendingMove = new StorageMove(source, from, target, to);
                return true;
            }
        }

        // The 0.11.0 packet library predates David's two Season 6 storage names.
        internal const ItemStorageKind LuckyItemTrade = (ItemStorageKind)15;
        internal const ItemStorageKind LuckyItemRefinery = (ItemStorageKind)16;

        private static bool IsStorageSlot(ItemStorageKind storage, byte slot) => storage switch
        {
            ItemStorageKind.Inventory => slot < 204,
            ItemStorageKind.PlayerShop => slot is >= 204 and < 236,
            ItemStorageKind.Vault => slot < 240, // two 8 x 15 grids on an extended account
            LuckyItemTrade or LuckyItemRefinery => slot < 32,
            _ => System.Enum.IsDefined(storage) && slot < 32 // trade and crafting share an 8 x 4 grid
        };

        private ConcurrentDictionary<byte, byte[]> GetMoveStorage(ItemStorageKind storage) => storage switch
        {
            ItemStorageKind.Inventory or ItemStorageKind.PlayerShop => _inventoryItems,
            ItemStorageKind.Vault => _vaultItems,
            ItemStorageKind.Trade => _myTradeItems,
            _ => _chaosMachineItems
        };

        internal bool TryFinishStorageMove(ItemStorageKind? target, byte slot, byte[] data, out StorageMove move,
            StorageMove expected = null)
        {
            bool inventoryChanged = false, equipmentChanged = false;
            lock (_playerShopMoveLock)
            {
                move = _pendingMove;
                if (move == null || (expected != null && !ReferenceEquals(move, expected))) return false;

                // OpenMU reports a personal shop destination as an absolute inventory slot.
                if (target.HasValue && (move.To != slot || (move.Target != target.Value &&
                    !(move.Target == ItemStorageKind.PlayerShop && target.Value == ItemStorageKind.Inventory))))
                    return false;

                if (target.HasValue)
                {
                    // Commit both sides before releasing the request or notifying any view.
                    var source = GetMoveStorage(move.Source);
                    var destination = GetMoveStorage(move.Target);
                    if (!source.TryGetValue(move.From, out var item) ||
                        (ItemDatabase.TryGetItemGroupAndNumber(item, out var group, out var number) &&
                         ItemDatabase.TryGetItemGroupAndNumber(data, out var receivedGroup, out var receivedNumber) &&
                         (group != receivedGroup || number != receivedNumber)))
                        return false;

                    if (source != destination || move.From != move.To)
                        source.TryRemove(move.From, out _);
                    destination[move.To] = data;
                    inventoryChanged = source == _inventoryItems || destination == _inventoryItems;
                    equipmentChanged = (source == _inventoryItems && move.From < 12) ||
                                       (destination == _inventoryItems && move.To < 12);
                }
                _pendingMove = null;
            }

            if (equipmentChanged)
                EquipmentChanged?.Invoke();
            if (inventoryChanged || !target.HasValue) InventoryChanged?.Invoke();
            if (move.Source == ItemStorageKind.Trade || move.Target == ItemStorageKind.Trade) TradeItemsChanged?.Invoke();
            if (move.Source == ItemStorageKind.Vault || move.Target == ItemStorageKind.Vault) RaiseVaultItemsChanged();
            if (move.IsMix) RaiseChaosMachineItemsChanged();
            if (move.IsShop) NotifyPlayerShopMoveResult(move.From, move.To, target.HasValue);
            return true;
        }

        // AA/07 initializes participants as well as spectators. Watching must not enable PvP targeting.
        public bool IsDuelSpectator
        {
            get
            {
                lock (_duelLock)
                {
                    return _currentDuelChannel >= 0 && !_isDuelActive &&
                           _duelPlayers[0].Id != NormalizeDuelObjectId(Id) &&
                           _duelPlayers[1].Id != NormalizeDuelObjectId(Id);
                }
            }
        }

        public (bool Running, bool Joinable, string First, string Second) GetDuelChannel(int index)
        {
            lock (_duelLock)
            {
                var room = _duelChannels[index];
                return (room.Enabled, room.Joinable, room.Player1Name, room.Player2Name);
            }
        }

        // A short-lived, read-only view for decoding one slot on the update thread.
        internal ReadOnlySpan<byte> GetInventorySlot(byte slot) =>
            _inventoryItems.TryGetValue(slot, out var data) ? data : ReadOnlySpan<byte>.Empty;



        private volatile bool _darkRavenEquipped;
        public void SetDarkRavenEquipped(bool equipped) => _darkRavenEquipped = equipped;
        public bool IsDarkRavenEquipped => _darkRavenEquipped;

        /// <summary>
        /// Clears the character's skill list.

        /// <summary>Looks up a helper skill without sorting the skill list, including equipped Dark Raven commands.</summary>
        public SkillEntryState FindSkill(int skillId)
        {
            if (skillId <= 0 || skillId > ushort.MaxValue)
                return null;

            if (_skillList.TryGetValue((ushort)skillId, out var skill))
                return skill;

            return _darkRavenEquipped && skillId is >= 120 and <= 123
                ? new SkillEntryState { SkillId = (ushort)skillId, SkillLevel = 1 }
                : null;
        }

    }
}
