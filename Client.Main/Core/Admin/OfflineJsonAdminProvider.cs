#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Scenes;
using MUnique.OpenMU.Network.Packets;
using MUnique.OpenMU.Network.Packets.ServerToClient;

namespace Client.Main.Core.Admin
{
    /// <summary>
    /// Live offline admin backend backed directly by <see cref="OfflineSaveService"/>.
    /// Applies edits immediately to the running CharacterState on the main thread with zero sandbox or race issues.
    /// </summary>
    public sealed class OfflineJsonAdminProvider : IMuAdminProvider
    {
        private const int VaultColumns = 8;
        private const int VaultRows = 15;

        private readonly OfflineSaveService _saveService;
        private readonly Func<CharacterState?> _liveStateProvider;
        private readonly Action<Action> _mainThreadDispatcher;
        private readonly Action<ushort, byte, byte>? _teleportHandler;
        private readonly Action<string, string, string>? _auditRecorder;

        public ServerProfile Profile { get; }
        public AdminCapabilities Capabilities => AdminCapabilities.AllOffline;

        public OfflineJsonAdminProvider(
            OfflineSaveService saveService,
            ServerProfile? profile = null,
            Func<CharacterState?>? liveStateProvider = null,
            Action<Action>? mainThreadDispatcher = null,
            Action<ushort, byte, byte>? teleportHandler = null,
            Action<string, string, string>? auditRecorder = null)
        {
            _saveService = saveService ?? throw new ArgumentNullException(nameof(saveService));
            Profile = profile ?? new ServerProfile();
            _liveStateProvider = liveStateProvider ?? (() => MuGame.Network?.GetCharacterState());
            _mainThreadDispatcher = mainThreadDispatcher ?? (action => MuGame.ScheduleOnMainThread(action));
            _teleportHandler = teleportHandler ?? DefaultTeleportHandler;
            _auditRecorder = auditRecorder;
        }

        private static void DefaultTeleportHandler(ushort mapId, byte x, byte y)
        {
            var state = MuGame.Network?.GetCharacterState();
            if (state != null)
            {
                state.MapId = mapId;
                state.UpdatePosition(x, y);
            }
        }

        private OfflineSaveData EnsureLoaded() => _saveService.Current ?? _saveService.LoadOrCreate();

        private void ApplyLiveIfActive(string? editedCharacterName)
        {
            var save = EnsureLoaded();
            var state = _liveStateProvider?.Invoke();
            if (state == null)
                return;

            bool shouldApply = string.IsNullOrWhiteSpace(editedCharacterName)
                || string.Equals(save.ActiveCharacterName, editedCharacterName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(state.Name, editedCharacterName, StringComparison.OrdinalIgnoreCase);
            if (!shouldApply)
                return;

            try
            {
                _mainThreadDispatcher(() =>
                {
                    try
                    {
                        _saveService.ApplyToCharacterState(state);
                        var active = _saveService.Current?.Character;
                        if (active != null)
                        {
                            var status = active.CtlCode == 1
                                ? CharacterStatus.Banned
                                : (active.CtlCode == 32 ? CharacterStatus.GameMaster : CharacterStatus.Normal);
                            state.UpdateStatus(status, state.HeroState);
                        }
                    }
                    catch
                    {
                        // Guard live UI sync against headless test environments.
                    }
                });
            }
            catch
            {
                // Ignore if no game loop dispatcher is active.
            }
        }

        private void Audit(string action, string target, string detail)
            => _auditRecorder?.Invoke(action, target, detail);

        private static OfflineCharacterData? FindCharacter(OfflineSaveData save, string characterId)
        {
            if (save.Characters == null)
                return null;
            return save.Characters.Find(c => c != null && string.Equals(c.Name, characterId, StringComparison.OrdinalIgnoreCase));
        }

        public Task<IReadOnlyList<AdminAccountSummary>> GetAccountsAsync(string? search = null, CancellationToken ct = default)
        {
            var save = EnsureLoaded();
            string accName = string.IsNullOrWhiteSpace(save.AccountName) ? "offline_admin" : save.AccountName;
            if (!string.IsNullOrWhiteSpace(search) && !accName.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
                return Task.FromResult<IReadOnlyList<AdminAccountSummary>>(Array.Empty<AdminAccountSummary>());

            var summary = new AdminAccountSummary
            {
                AccountId = accName,
                AccountName = accName,
                Role = (AccountRole)Math.Clamp(save.AccountRole, 0, 3),
                IsBanned = save.IsBanned,
                WCoinC = save.WCoinC,
                WCoinP = save.WCoinP,
                GoblinPoints = save.GoblinPoints,
                CharacterCount = save.Characters?.Count ?? 0
            };
            return Task.FromResult<IReadOnlyList<AdminAccountSummary>>(new[] { summary });
        }

        public Task<AdminAccountDetail?> GetAccountAsync(string accountId, CancellationToken ct = default)
        {
            var save = EnsureLoaded();
            string accName = string.IsNullOrWhiteSpace(save.AccountName) ? "offline_admin" : save.AccountName;
            var detail = new AdminAccountDetail
            {
                AccountId = accName,
                AccountName = accName,
                Role = (AccountRole)Math.Clamp(save.AccountRole, 0, 3),
                VipLevel = save.VipLevel,
                VipExpireUtc = save.VipExpireUtc ?? string.Empty,
                IsBanned = save.IsBanned,
                BanReason = save.BanReason ?? string.Empty,
                WCoinC = save.WCoinC,
                WCoinP = save.WCoinP,
                GoblinPoints = save.GoblinPoints,
                VaultZen = save.VaultZen,
                VaultExpansionState = save.VaultExpansionState,
                VaultItems = (save.VaultItems ?? new List<OfflineItemData>())
                    .Where(it => it != null)
                    .OrderBy(it => it.Slot)
                    .Select(AdminCatalog.FromOfflineItem)
                    .ToList()
            };
            return Task.FromResult<AdminAccountDetail?>(detail);
        }

        public Task<AdminActionResult> UpdateAccountRoleAsync(string accountId, AdminRoleUpdateRequest request, CancellationToken ct = default)
        {
            if (request == null)
                return Task.FromResult(AdminActionResult.Fail("Yêu cầu không hợp lệ."));

            var role = (AccountRole)Math.Clamp(request.Role, 0, 3);
            _saveService.MutateAndSave(save =>
            {
                save.AccountRole = (int)role;
                save.VipLevel = Math.Max(0, request.VipLevel);
                save.VipExpireUtc = request.VipExpireUtc ?? string.Empty;
                save.IsBanned = request.IsBanned;
                save.BanReason = request.IsBanned ? (request.BanReason ?? string.Empty) : string.Empty;

                // Mirror role/ban into active character CtlCode for immediate S6 consistency.
                if (save.Character != null)
                {
                    if (request.IsBanned)
                        save.Character.CtlCode = 1;
                    else if (role is AccountRole.GameMaster or AccountRole.Admin)
                        save.Character.CtlCode = 32;
                    else if (save.Character.CtlCode == 1 || save.Character.CtlCode == 32)
                        save.Character.CtlCode = 0;
                }
            });

            ApplyLiveIfActive(null);
            Audit("Cập nhật quyền", accountId, $"Role={role}, VIP={request.VipLevel}, Ban={request.IsBanned}");
            return Task.FromResult(AdminActionResult.Ok($"Đã cập nhật quyền: {role}{(request.IsBanned ? " (ĐÃ KHÓA)" : string.Empty)}."));
        }

        public Task<AdminActionResult> AdjustCurrenciesAsync(string accountId, AdminCurrencyAdjustRequest request, CancellationToken ct = default)
        {
            if (request == null)
                return Task.FromResult(AdminActionResult.Fail("Dữ liệu tiền tệ không hợp lệ."));

            long newC = 0, newP = 0, newG = 0;
            _saveService.MutateAndSave(save =>
            {
                save.WCoinC = Math.Clamp(save.WCoinC + request.DeltaWCoinC, 0, 999_999_999_999L);
                save.WCoinP = Math.Clamp(save.WCoinP + request.DeltaWCoinP, 0, 999_999_999_999L);
                save.GoblinPoints = Math.Clamp(save.GoblinPoints + request.DeltaGoblinPoints, 0, 999_999_999_999L);
                newC = save.WCoinC;
                newP = save.WCoinP;
                newG = save.GoblinPoints;
            });

            Audit("Chỉnh WCoin", accountId, $"WCoinC={newC:N0}, WCoinP={newP:N0}, GP={newG:N0}");
            return Task.FromResult(AdminActionResult.Ok($"WCoinC: {newC:N0} | WCoinP: {newP:N0} | GP: {newG:N0}"));
        }

        public Task<AdminActionResult> SetVaultZenAsync(string accountId, uint vaultZen, CancellationToken ct = default)
        {
            uint clamped = Math.Min(vaultZen, 2_000_000_000u);
            _saveService.MutateAndSave(save => save.VaultZen = clamped);
            Audit("Chỉnh Zen rương", accountId, $"VaultZen={clamped:N0}");
            return Task.FromResult(AdminActionResult.Ok($"Đã đặt Zen rương: {clamped:N0}."));
        }

        public Task<IReadOnlyList<AdminCharacterSummary>> GetCharactersAsync(string? accountId = null, string? search = null, CancellationToken ct = default)
        {
            var save = EnsureLoaded();
            string accName = string.IsNullOrWhiteSpace(save.AccountName) ? "offline_admin" : save.AccountName;
            string q = search?.Trim() ?? string.Empty;
            var list = new List<AdminCharacterSummary>();

            if (save.Characters != null)
            {
                foreach (var c in save.Characters)
                {
                    if (c == null || string.IsNullOrWhiteSpace(c.Name))
                        continue;
                    if (q.Length > 0 && !c.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                        continue;

                    list.Add(new AdminCharacterSummary
                    {
                        CharacterId = c.Name,
                        AccountId = accName,
                        Name = c.Name,
                        Class = OfflineSaveService.ParseClass(c.Class),
                        Level = c.Level,
                        Resets = c.Resets,
                        MapId = c.MapId,
                        CtlCode = c.CtlCode,
                        Zen = c.Zen,
                        IsActive = string.Equals(save.ActiveCharacterName, c.Name, StringComparison.OrdinalIgnoreCase)
                    });
                }
            }

            return Task.FromResult<IReadOnlyList<AdminCharacterSummary>>(list);
        }

        public Task<AdminCharacterDetail?> GetCharacterAsync(string characterId, CancellationToken ct = default)
        {
            var save = EnsureLoaded();
            var c = FindCharacter(save, characterId) ?? save.Character;
            if (c == null)
                return Task.FromResult<AdminCharacterDetail?>(null);

            string accName = string.IsNullOrWhiteSpace(save.AccountName) ? "offline_admin" : save.AccountName;
            var detail = new AdminCharacterDetail
            {
                CharacterId = c.Name,
                AccountId = accName,
                Name = c.Name,
                Class = OfflineSaveService.ParseClass(c.Class),
                Level = c.Level,
                Resets = c.Resets,
                GrandResets = c.GrandResets,
                CtlCode = c.CtlCode,
                PkLevel = c.PkLevel,
                PkCount = c.PkCount,
                Experience = c.Experience,
                LevelUpPoints = c.LevelUpPoints,
                MasterLevel = c.MasterLevel,
                MasterExperience = c.MasterExperience,
                MasterLevelUpPoints = c.MasterLevelUpPoints,
                MapId = c.MapId,
                PositionX = c.PositionX,
                PositionY = c.PositionY,
                Strength = c.Strength,
                Agility = c.Agility,
                Vitality = c.Vitality,
                Energy = c.Energy,
                Leadership = c.Leadership,
                CurrentHealth = c.CurrentHealth,
                MaximumHealth = c.MaximumHealth,
                CurrentMana = c.CurrentMana,
                MaximumMana = c.MaximumMana,
                CurrentShield = c.CurrentShield,
                MaximumShield = c.MaximumShield,
                CurrentAbility = c.CurrentAbility,
                MaximumAbility = c.MaximumAbility,
                Zen = c.Zen,
                InventoryExpansionState = c.InventoryExpansionState,
                IsActive = string.Equals(save.ActiveCharacterName, c.Name, StringComparison.OrdinalIgnoreCase),
                EquippedItems = (c.EquippedItems ?? new List<OfflineItemData>())
                    .Where(it => it != null)
                    .OrderBy(it => it.Slot)
                    .Select(AdminCatalog.FromOfflineItem)
                    .ToList(),
                InventoryItems = (c.InventoryItems ?? new List<OfflineItemData>())
                    .Where(it => it != null)
                    .OrderBy(it => it.Slot)
                    .Select(AdminCatalog.FromOfflineItem)
                    .ToList(),
                Skills = (c.Skills ?? new List<OfflineSkillData>())
                    .Where(sk => sk != null)
                    .Select(sk => new AdminSkillEntry { SkillId = sk.SkillId, SkillLevel = sk.SkillLevel })
                    .OrderBy(sk => sk.SkillId)
                    .ToList()
            };

            return Task.FromResult<AdminCharacterDetail?>(detail);
        }

        public Task<AdminActionResult> CreateCharacterAsync(string accountId, string name, CharacterClassNumber characterClass, CancellationToken ct = default)
        {
            var created = _saveService.CreateCharacter(name, characterClass, out string error);
            if (created == null)
                return Task.FromResult(AdminActionResult.Fail(error ?? "Không tạo được nhân vật."));

            ApplyLiveIfActive(created.Name);
            Audit("Tạo nhân vật", created.Name, $"Class={characterClass}");
            return Task.FromResult(AdminActionResult.Ok($"Đã tạo nhân vật '{created.Name}'."));
        }

        public Task<AdminActionResult> DeleteCharacterAsync(string characterId, CancellationToken ct = default)
        {
            if (!_saveService.DeleteCharacter(characterId, out string error))
                return Task.FromResult(AdminActionResult.Fail(error ?? "Không xóa được nhân vật."));

            ApplyLiveIfActive(null);
            Audit("Xóa nhân vật", characterId, "Deleted from offline roster");
            return Task.FromResult(AdminActionResult.Ok($"Đã xóa nhân vật '{characterId}'."));
        }

        public Task<AdminActionResult> SelectActiveCharacterAsync(string characterId, CancellationToken ct = default)
        {
            if (!_saveService.SelectActiveCharacter(characterId))
                return Task.FromResult(AdminActionResult.Fail($"Không tìm thấy nhân vật '{characterId}'."));

            ApplyLiveIfActive(null);
            Audit("Đổi nhân vật active", characterId, "Switched active character");
            return Task.FromResult(AdminActionResult.Ok($"Đã chuyển sang '{characterId}'."));
        }

        public Task<AdminActionResult> UpdateCharacterStatsAsync(string characterId, CharacterStatsPatch patch, CancellationToken ct = default)
        {
            if (patch == null)
                return Task.FromResult(AdminActionResult.Fail("Thiếu dữ liệu cập nhật."));

            bool found = false;
            string resolvedName = characterId;
            _saveService.MutateAndSave(save =>
            {
                var c = FindCharacter(save, characterId) ?? save.Character;
                if (c == null)
                    return;
                found = true;
                resolvedName = c.Name;

                if (patch.Class.HasValue)
                    c.Class = OfflineSaveService.FormatClass(patch.Class.Value);
                if (patch.Level.HasValue)
                {
                    c.Level = (ushort)Math.Clamp((int)patch.Level.Value, 1, 400);
                    c.ExperienceForNextLevel = CharacterState.CalculateExperienceForNextLevel(c.Level);
                }
                if (patch.Resets.HasValue) c.Resets = Math.Max(0, patch.Resets.Value);
                if (patch.GrandResets.HasValue) c.GrandResets = Math.Max(0, patch.GrandResets.Value);
                if (patch.LevelUpPoints.HasValue) c.LevelUpPoints = patch.LevelUpPoints.Value;
                if (patch.MasterLevel.HasValue) c.MasterLevel = (ushort)Math.Clamp((int)patch.MasterLevel.Value, 0, 1000);
                if (patch.MasterLevelUpPoints.HasValue) c.MasterLevelUpPoints = patch.MasterLevelUpPoints.Value;
                if (patch.Strength.HasValue) c.Strength = patch.Strength.Value;
                if (patch.Agility.HasValue) c.Agility = patch.Agility.Value;
                if (patch.Vitality.HasValue) c.Vitality = patch.Vitality.Value;
                if (patch.Energy.HasValue) c.Energy = patch.Energy.Value;
                if (patch.Leadership.HasValue) c.Leadership = patch.Leadership.Value;
                if (patch.Zen.HasValue) c.Zen = Math.Min(patch.Zen.Value, 2_000_000_000u);
                if (patch.CtlCode.HasValue) c.CtlCode = patch.CtlCode.Value;
                if (patch.PkLevel.HasValue) c.PkLevel = Math.Clamp(patch.PkLevel.Value, 0, 6);
                if (patch.PkCount.HasValue) c.PkCount = Math.Max(0, patch.PkCount.Value);
                if (patch.InventoryExpansionState.HasValue)
                    c.InventoryExpansionState = (byte)Math.Clamp((int)patch.InventoryExpansionState.Value, 0, 2);

                RecalculateVitals(c, patch.RestoreVitals);
            });

            if (!found)
                return Task.FromResult(AdminActionResult.Fail("Không tìm thấy nhân vật."));

            ApplyLiveIfActive(resolvedName);
            Audit("Cập nhật chỉ số", resolvedName, $"Lv={patch.Level}, Rs={patch.Resets}, Zen={patch.Zen}, Ctl={patch.CtlCode}");
            return Task.FromResult(AdminActionResult.Ok($"Đã lưu & áp dụng ngay cho '{resolvedName}'."));
        }

        private static void RecalculateVitals(OfflineCharacterData c, bool restoreFull)
        {
            var cls = OfflineSaveService.ParseClass(c.Class);
            var derived = CharacterStatCalculator.CalculateAll(cls, c.Level, c.Strength, c.Agility, c.Vitality, c.Energy, c.Leadership);
            var equip = CharacterStatCalculator.CalculateEquipmentBonuses(c.EquippedItems ?? new List<OfflineItemData>());
            int totalDef = CharacterStatCalculator.CalculateBaseDefense(cls, c.Agility) + equip.Defense;
            uint maxSd = CharacterStatCalculator.CalculateMaxShield(c.Level, c.Strength, c.Agility, c.Vitality, c.Energy, c.Leadership, totalDef);

            c.MaximumHealth = Math.Max(1u, derived.MaxHealth);
            c.MaximumMana = Math.Max(1u, derived.MaxMana);
            c.MaximumAbility = Math.Max(1u, derived.MaxAbility);
            c.MaximumShield = Math.Max(1u, maxSd);

            if (restoreFull)
            {
                c.CurrentHealth = c.MaximumHealth;
                c.CurrentMana = c.MaximumMana;
                c.CurrentAbility = c.MaximumAbility;
                c.CurrentShield = c.MaximumShield;
            }
            else
            {
                c.CurrentHealth = Math.Min(c.CurrentHealth, c.MaximumHealth);
                c.CurrentMana = Math.Min(c.CurrentMana, c.MaximumMana);
                c.CurrentAbility = Math.Min(c.CurrentAbility, c.MaximumAbility);
                c.CurrentShield = Math.Min(c.CurrentShield, c.MaximumShield);
            }
        }

        public Task<AdminActionResult> TeleportCharacterAsync(string characterId, ushort mapId, byte x, byte y, CancellationToken ct = default)
        {
            byte tx = (byte)Math.Clamp((int)x, 1, 253);
            byte ty = (byte)Math.Clamp((int)y, 1, 253);
            bool found = false;
            bool isActive = false;
            string resolvedName = characterId;

            _saveService.MutateAndSave(save =>
            {
                var c = FindCharacter(save, characterId) ?? save.Character;
                if (c == null) return;
                found = true;
                resolvedName = c.Name;
                isActive = string.Equals(save.ActiveCharacterName, c.Name, StringComparison.OrdinalIgnoreCase);
                c.MapId = mapId;
                c.PositionX = tx;
                c.PositionY = ty;
            });

            if (!found)
                return Task.FromResult(AdminActionResult.Fail("Không tìm thấy nhân vật."));

            if (isActive && _teleportHandler != null)
            {
                _mainThreadDispatcher(() => _teleportHandler(mapId, tx, ty));
            }

            Audit("Teleport", resolvedName, $"{MapDatabase.GetMapName(mapId)} ({mapId}) @ {tx},{ty}");
            return Task.FromResult(AdminActionResult.Ok($"Đã dịch chuyển tới {MapDatabase.GetMapName(mapId)} ({tx},{ty})."));
        }

        public Task<AdminActionResult> UpsertSkillsAsync(string characterId, IReadOnlyList<AdminSkillEntry> skills, CancellationToken ct = default)
        {
            if (skills == null)
                return Task.FromResult(AdminActionResult.Fail("Danh sách kỹ năng rỗng."));

            bool found = false;
            string resolvedName = characterId;
            _saveService.MutateAndSave(save =>
            {
                var c = FindCharacter(save, characterId) ?? save.Character;
                if (c == null) return;
                found = true;
                resolvedName = c.Name;
                c.Skills = skills
                    .Where(s => s != null && s.SkillId > 0)
                    .GroupBy(s => s.SkillId)
                    .Select(g => new OfflineSkillData { SkillId = g.Key, SkillLevel = Math.Max((byte)1, g.Last().SkillLevel) })
                    .OrderBy(s => s.SkillId)
                    .ToList();
            });

            if (!found)
                return Task.FromResult(AdminActionResult.Fail("Không tìm thấy nhân vật."));

            ApplyLiveIfActive(resolvedName);
            Audit("Cập nhật kỹ năng", resolvedName, $"Count={skills.Count}");
            return Task.FromResult(AdminActionResult.Ok($"Đã cập nhật {skills.Count} kỹ năng."));
        }

        public Task<AdminActionResult> AddItemAsync(string targetId, StorageKind storage, AdminItemSpec item, byte? preferredSlot = null, CancellationToken ct = default)
        {
            if (item == null)
                return Task.FromResult(AdminActionResult.Fail("Thiếu thông tin vật phẩm."));

            byte? assignedSlot = null;
            string? err = null;
            string resolvedName = targetId;

            _saveService.MutateAndSave(save =>
            {
                var c = FindCharacter(save, targetId) ?? save.Character;
                if (storage != StorageKind.Vault && c == null)
                {
                    err = "Không tìm thấy nhân vật.";
                    return;
                }
                if (c != null) resolvedName = c.Name;

                var (w, h) = InventoryGridHelper.GetItemSize(item.Group, item.Number);

                switch (storage)
                {
                    case StorageKind.Equipped:
                        {
                            byte slot = preferredSlot ?? InferEquipSlot(item.Group);
                            if (slot >= OfflineItemCodec.InventoryStartSlot)
                            {
                                err = $"Ô trang bị {slot} không hợp lệ (chỉ 0..11).";
                                return;
                            }
                            c!.EquippedItems ??= new List<OfflineItemData>();
                            c.EquippedItems.RemoveAll(e => e != null && e.Slot == slot);
                            c.EquippedItems.Add(AdminCatalog.ToOfflineItem(item, slot));
                            c.EquippedItems.Sort((a, b) => a.Slot.CompareTo(b.Slot));
                            assignedSlot = slot;
                            RecalculateVitals(c, restoreFull: false);
                            break;
                        }
                    case StorageKind.Inventory:
                        {
                            c!.InventoryItems ??= new List<OfflineItemData>();
                            byte slot;
                            if (preferredSlot.HasValue && preferredSlot.Value >= OfflineItemCodec.InventoryStartSlot)
                            {
                                slot = preferredSlot.Value;
                                c.InventoryItems.RemoveAll(e => e != null && e.Slot == slot);
                            }
                            else if (!InventoryGridHelper.TryFindFirstFreeSlotOffline(c.InventoryItems, w, h, c.InventoryExpansionState, out slot))
                            {
                                err = $"Túi đồ đã đầy (cần {w}x{h} ô trống).";
                                return;
                            }
                            c.InventoryItems.Add(AdminCatalog.ToOfflineItem(item, slot));
                            c.InventoryItems.Sort((a, b) => a.Slot.CompareTo(b.Slot));
                            assignedSlot = slot;
                            break;
                        }
                    case StorageKind.Vault:
                        {
                            save.VaultItems ??= new List<OfflineItemData>();
                            byte slot;
                            if (preferredSlot.HasValue && preferredSlot.Value < VaultColumns * VaultRows)
                            {
                                slot = preferredSlot.Value;
                                save.VaultItems.RemoveAll(e => e != null && e.Slot == slot);
                            }
                            else if (!TryFindFreeVaultSlot(save.VaultItems, w, h, out slot))
                            {
                                err = $"Rương đồ đã đầy (cần {w}x{h} ô trống).";
                                return;
                            }
                            save.VaultItems.Add(AdminCatalog.ToOfflineItem(item, slot));
                            save.VaultItems.Sort((a, b) => a.Slot.CompareTo(b.Slot));
                            assignedSlot = slot;
                            break;
                        }
                }
            });

            if (err != null)
                return Task.FromResult(AdminActionResult.Fail(err));

            ApplyLiveIfActive(storage == StorageKind.Vault ? null : resolvedName);
            string summary = AdminCatalog.FormatItemSummary(item);
            Audit("Thêm đồ", $"{storage}:{resolvedName}", $"Slot {assignedSlot} -> {summary}");
            return Task.FromResult(AdminActionResult.Ok($"Đã thêm {summary} (slot {assignedSlot}).", assignedSlot));
        }

        public Task<AdminActionResult> UpdateItemAsync(string targetId, StorageKind storage, byte slot, AdminItemSpec item, CancellationToken ct = default)
        {
            if (item == null)
                return Task.FromResult(AdminActionResult.Fail("Thiếu thông tin vật phẩm."));

            bool updated = false;
            string resolvedName = targetId;

            _saveService.MutateAndSave(save =>
            {
                var list = ResolveStorageList(save, targetId, storage, out var owner);
                if (list == null) return;
                if (owner != null) resolvedName = owner.Name;

                int idx = list.FindIndex(e => e != null && e.Slot == slot);
                if (idx < 0) return;

                list[idx] = AdminCatalog.ToOfflineItem(item, slot);
                if (owner != null && storage == StorageKind.Equipped)
                    RecalculateVitals(owner, restoreFull: false);
                updated = true;
            });

            if (!updated)
                return Task.FromResult(AdminActionResult.Fail($"Không tìm thấy vật phẩm ở slot {slot}."));

            ApplyLiveIfActive(storage == StorageKind.Vault ? null : resolvedName);
            string summary = AdminCatalog.FormatItemSummary(item);
            Audit("Sửa đồ", $"{storage}:{resolvedName}", $"Slot {slot} -> {summary}");
            return Task.FromResult(AdminActionResult.Ok($"Đã cập nhật slot {slot}: {summary}.", slot));
        }

        public Task<AdminActionResult> RemoveItemAsync(string targetId, StorageKind storage, byte slot, CancellationToken ct = default)
        {
            int removed = 0;
            string resolvedName = targetId;

            _saveService.MutateAndSave(save =>
            {
                var list = ResolveStorageList(save, targetId, storage, out var owner);
                if (list == null) return;
                if (owner != null) resolvedName = owner.Name;

                removed = list.RemoveAll(e => e != null && e.Slot == slot);
                if (removed > 0 && owner != null && storage == StorageKind.Equipped)
                    RecalculateVitals(owner, restoreFull: false);
            });

            if (removed == 0)
                return Task.FromResult(AdminActionResult.Fail($"Không có vật phẩm ở slot {slot}."));

            ApplyLiveIfActive(storage == StorageKind.Vault ? null : resolvedName);
            Audit("Xóa đồ", $"{storage}:{resolvedName}", $"Removed slot {slot}");
            return Task.FromResult(AdminActionResult.Ok($"Đã xóa vật phẩm ở slot {slot}."));
        }

        public Task<AdminActionResult> ClearStorageAsync(string targetId, StorageKind storage, CancellationToken ct = default)
        {
            int count = 0;
            string resolvedName = targetId;

            _saveService.MutateAndSave(save =>
            {
                var list = ResolveStorageList(save, targetId, storage, out var owner);
                if (list == null) return;
                if (owner != null) resolvedName = owner.Name;
                count = list.Count;
                list.Clear();
                if (owner != null && storage == StorageKind.Equipped)
                    RecalculateVitals(owner, restoreFull: false);
            });

            ApplyLiveIfActive(storage == StorageKind.Vault ? null : resolvedName);
            Audit("Dọn kho", $"{storage}:{resolvedName}", $"Cleared {count} items");
            return Task.FromResult(AdminActionResult.Ok($"Đã xóa {count} vật phẩm."));
        }

        public Task<AdminActionResult> RepairAllItemsAsync(string targetId, StorageKind storage, CancellationToken ct = default)
        {
            int repaired = 0;
            string resolvedName = targetId;

            _saveService.MutateAndSave(save =>
            {
                var list = ResolveStorageList(save, targetId, storage, out var owner);
                if (list == null) return;
                if (owner != null) resolvedName = owner.Name;

                foreach (var it in list)
                {
                    if (it == null) continue;
                    var def = ItemDatabase.GetItemDefinition(it.Group, it.Number);
                    if (def == null) continue;
                    byte maxDur = (byte)Math.Clamp(it.Group == 5 && def.MagicDurability > 0 ? def.MagicDurability : def.BaseDurability, 1, 255);
                    if (it.Durability < maxDur)
                    {
                        it.Durability = maxDur;
                        OfflineItemCodec.SyncDataHex(it);
                        repaired++;
                    }
                }
            });

            ApplyLiveIfActive(storage == StorageKind.Vault ? null : resolvedName);
            Audit("Sửa độ bền", $"{storage}:{resolvedName}", $"Repaired {repaired} items");
            return Task.FromResult(AdminActionResult.Ok($"Đã sửa độ bền cho {repaired} vật phẩm."));
        }

        public Task<IReadOnlyList<AdminBackupEntry>> ListBackupsAsync(CancellationToken ct = default)
        {
            var entries = _saveService.ListBackups()
                .Select(b => new AdminBackupEntry
                {
                    FileName = b.FileName,
                    CreatedUtc = b.CreatedUtc,
                    SizeBytes = b.SizeBytes
                })
                .ToList();
            return Task.FromResult<IReadOnlyList<AdminBackupEntry>>(entries);
        }

        public Task<AdminActionResult> CreateBackupAsync(string reason = "manual", CancellationToken ct = default)
        {
            string file = _saveService.CreateBackup(reason);
            Audit("Backup", Profile.Name, file);
            return Task.FromResult(AdminActionResult.Ok($"Đã sao lưu: {file}"));
        }

        public Task<AdminActionResult> RestoreBackupAsync(string fileName, CancellationToken ct = default)
        {
            if (!_saveService.RestoreBackup(fileName, out string error))
                return Task.FromResult(AdminActionResult.Fail(error));

            ApplyLiveIfActive(null);
            Audit("Khôi phục backup", Profile.Name, fileName);
            return Task.FromResult(AdminActionResult.Ok($"Đã khôi phục từ '{fileName}' và áp dụng ngay."));
        }

        private static List<OfflineItemData>? ResolveStorageList(
            OfflineSaveData save,
            string targetId,
            StorageKind storage,
            out OfflineCharacterData? owner)
        {
            if (storage == StorageKind.Vault)
            {
                owner = null;
                save.VaultItems ??= new List<OfflineItemData>();
                return save.VaultItems;
            }

            owner = FindCharacter(save, targetId) ?? save.Character;
            if (owner == null) return null;

            if (storage == StorageKind.Equipped)
            {
                owner.EquippedItems ??= new List<OfflineItemData>();
                return owner.EquippedItems;
            }

            owner.InventoryItems ??= new List<OfflineItemData>();
            return owner.InventoryItems;
        }

        private static byte InferEquipSlot(byte group) => group switch
        {
            0 or 1 or 2 or 3 or 4 or 5 => OfflineItemCodec.SlotRightHand,
            6 => OfflineItemCodec.SlotLeftHand,
            7 => OfflineItemCodec.SlotHelm,
            8 => OfflineItemCodec.SlotArmor,
            9 => OfflineItemCodec.SlotPants,
            10 => OfflineItemCodec.SlotGloves,
            11 => OfflineItemCodec.SlotBoots,
            12 => OfflineItemCodec.SlotWings,
            13 => OfflineItemCodec.SlotPet,
            _ => OfflineItemCodec.SlotRightHand
        };

        private static bool TryFindFreeVaultSlot(IReadOnlyList<OfflineItemData> items, int width, int height, out byte freeSlot)
        {
            int w = Math.Max(1, width);
            int h = Math.Max(1, height);
            bool[,] occupied = new bool[VaultColumns, VaultRows];

            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it == null || it.Slot >= VaultColumns * VaultRows)
                    continue;
                int x = it.Slot % VaultColumns;
                int y = it.Slot / VaultColumns;
                var (iw, ih) = InventoryGridHelper.GetItemSize(it.Group, it.Number);
                for (int dy = 0; dy < ih && y + dy < VaultRows; dy++)
                {
                    for (int dx = 0; dx < iw && x + dx < VaultColumns; dx++)
                        occupied[x + dx, y + dy] = true;
                }
            }

            for (int y = 0; y <= VaultRows - h; y++)
            {
                for (int x = 0; x <= VaultColumns - w; x++)
                {
                    bool fits = true;
                    for (int dy = 0; dy < h && fits; dy++)
                    {
                        for (int dx = 0; dx < w && fits; dx++)
                        {
                            if (occupied[x + dx, y + dy])
                                fits = false;
                        }
                    }
                    if (fits)
                    {
                        freeSlot = (byte)(y * VaultColumns + x);
                        return true;
                    }
                }
            }

            freeSlot = 0;
            return false;
        }
    }
}
