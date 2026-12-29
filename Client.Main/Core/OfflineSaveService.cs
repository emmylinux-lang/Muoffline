using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using Client.Main.Core.Client;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Core
{
    public sealed class OfflineSaveData
    {
        public int Version { get; set; } = 1;
        public string LastSavedUtc { get; set; } = string.Empty;
        public OfflineCharacterData Character { get; set; } = new();
    }

    public sealed class OfflineCharacterData
    {
        public string Name { get; set; } = OfflineSaveService.DefaultCharacterName;
        public string Class { get; set; } = "DarkKnight";
        public ushort Level { get; set; } = OfflineSaveService.DefaultLevel;
        public int Resets { get; set; }
        public ulong Experience { get; set; }
        public ulong ExperienceForNextLevel { get; set; } = 100;
        public ushort LevelUpPoints { get; set; } = OfflineSaveService.DefaultLevelUpPoints;

        public ushort MasterLevel { get; set; }
        public ulong MasterExperience { get; set; }
        public ulong MasterExperienceForNextLevel { get; set; } = 1;
        public ushort MasterLevelUpPoints { get; set; }

        public ushort MapId { get; set; } = OfflineSaveService.DefaultMapId;
        public byte PositionX { get; set; } = OfflineSaveService.DefaultPositionX;
        public byte PositionY { get; set; } = OfflineSaveService.DefaultPositionY;
        public byte Direction { get; set; }

        public ushort Strength { get; set; } = 28;
        public ushort Agility { get; set; } = 20;
        public ushort Vitality { get; set; } = 25;
        public ushort Energy { get; set; } = 10;
        public ushort Leadership { get; set; }

        public uint CurrentHealth { get; set; } = 908;
        public uint MaximumHealth { get; set; } = 908;
        public uint CurrentMana { get; set; } = 219;
        public uint MaximumMana { get; set; } = 219;
        public uint CurrentShield { get; set; } = 100;
        public uint MaximumShield { get; set; } = 100;
        public uint CurrentAbility { get; set; } = 24;
        public uint MaximumAbility { get; set; } = 24;

        public uint Zen { get; set; } = OfflineSaveService.DefaultZen;
        public byte InventoryExpansionState { get; set; }
        public bool Starter380GearApplied { get; set; }
        public bool Class3And380WeaponsApplied { get; set; }
        public List<OfflineItemData> EquippedItems { get; set; } = new();
        public List<OfflineItemData> InventoryItems { get; set; } = new();
        public List<OfflineSkillData> Skills { get; set; } = new();
    }

    public sealed class OfflineSkillData
    {
        public ushort SkillId { get; set; }
        public byte SkillLevel { get; set; }
    }

    [JsonSourceGenerationOptions(
        WriteIndented = true,
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonSerializable(typeof(OfflineSaveData))]
    [JsonSerializable(typeof(OfflineCharacterData))]
    [JsonSerializable(typeof(OfflineItemData))]
    [JsonSerializable(typeof(OfflineSkillData))]
    [JsonSerializable(typeof(List<OfflineItemData>))]
    [JsonSerializable(typeof(List<OfflineSkillData>))]
    internal sealed partial class OfflineSaveJsonContext : JsonSerializerContext
    {
    }

    public sealed class OfflineSaveService : IDisposable
    {
        public const string DefaultSaveFileName = "mu_offline_save.json";
        public const string DefaultCharacterName = "OfflineHero";
        public const ushort DefaultLevel = 400;
        public const ushort DefaultLevelUpPoints = 65000;
        public const ushort DefaultMapId = 0; // Lorencia
        public const byte DefaultPositionX = 130;
        public const byte DefaultPositionY = 130;
        public const uint DefaultZen = 10000;

        private const int AutoSaveDebounceMs = 1500;

        private readonly object _sync = new();
        private readonly object _fileWriteLock = new();
        private readonly ILogger _logger;
        private readonly Timer _autoSaveTimer;
        private bool _isDirty;
        private bool _disposed;
        private long _saveVersion;
        private long _pendingVersion;
        private long _writtenVersion;

        private readonly record struct SaveWriteRequest(long Version, string Json, string TargetPath);

        public string SaveFilePath { get; }
        public OfflineSaveData Current { get; private set; }

        public OfflineSaveService(string fileName = null, ILoggerFactory loggerFactory = null)
        {
            _logger = loggerFactory?.CreateLogger<OfflineSaveService>();
            SaveFilePath = ResolveSaveFilePath(fileName);
            _autoSaveTimer = new Timer(OnAutoSaveTimerElapsed, null, Timeout.Infinite, Timeout.Infinite);
        }

        public static string ResolveSaveFilePath(string fileName = null)
        {
            string resolvedName = string.IsNullOrWhiteSpace(fileName) ? DefaultSaveFileName : fileName.Trim();
            if (Path.IsPathRooted(resolvedName)) return resolvedName;

            string baseDir = OperatingSystem.IsIOS()
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(baseDir)) baseDir = AppContext.BaseDirectory;
            return Path.Combine(baseDir, resolvedName);
        }

        public OfflineSaveData LoadOrCreate()
        {
            SaveWriteRequest? writeRequest = null;
            OfflineSaveData created = null;
            lock (_sync)
            {
                if (File.Exists(SaveFilePath))
                {
                    try
                    {
                        string json = File.ReadAllText(SaveFilePath);
                        var loaded = JsonSerializer.Deserialize(json, OfflineSaveJsonContext.Default.OfflineSaveData);
                        if (loaded?.Character != null)
                        {
                            bool upgraded = NormalizeSaveData(loaded);
                            Current = loaded;
                            if (upgraded)
                            {
                                _pendingVersion = ++_saveVersion;
                                _isDirty = true;
                                writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
                                created = Current;
                            }
                            else
                            {
                                _isDirty = false;
                                _logger?.LogInformation("Loaded offline save from {Path} ({Name}, Lv {Level}, Map {MapId} {X},{Y}).",
                                    SaveFilePath, loaded.Character.Name, loaded.Character.Level,
                                    loaded.Character.MapId, loaded.Character.PositionX, loaded.Character.PositionY);
                                return Current;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Failed to load offline save from {Path}; creating default save.", SaveFilePath);
                    }
                }

                if (created == null)
                {
                    Current = CreateDefaultSave();
                    _pendingVersion = ++_saveVersion;
                    _isDirty = true;
                    writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
                    created = Current;
                }
            }

            if (writeRequest.HasValue)
                WriteRequestToDisk(writeRequest.Value);
            _logger?.LogInformation("Initialized offline save at {Path}.", SaveFilePath);
            return created;
        }

        public static OfflineSaveData CreateDefaultSave()
        {
            const CharacterClassNumber defaultClass = CharacterClassNumber.BladeMaster;
            var baseStats = Utilities.CharacterStatCalculator.GetBaseStats(defaultClass);
            ushort str = baseStats.Strength, agi = baseStats.Agility, vit = baseStats.Vitality, ene = baseStats.Energy, cmd = baseStats.Leadership;
            var equipped = new List<OfflineItemData>();
            equipped.AddRange(OfflineItemCodec.CreateClass380Weapons(defaultClass));
            equipped.AddRange(OfflineItemCodec.CreateClass380Equipment(defaultClass));

            var derived = Utilities.CharacterStatCalculator.CalculateAll(defaultClass, DefaultLevel, str, agi, vit, ene, cmd);
            var equipBonuses = Utilities.CharacterStatCalculator.CalculateEquipmentBonuses(equipped);
            int totalDef = Utilities.CharacterStatCalculator.CalculateBaseDefense(defaultClass, agi) + equipBonuses.Defense;
            uint maxHp = derived.MaxHealth;
            uint maxMp = derived.MaxMana;
            uint maxAg = derived.MaxAbility;
            uint maxSd = Utilities.CharacterStatCalculator.CalculateMaxShield(DefaultLevel, str, agi, vit, ene, cmd, totalDef);

            return new OfflineSaveData
            {
                Version = 1,
                LastSavedUtc = DateTime.UtcNow.ToString("O"),
                Character = new OfflineCharacterData
                {
                    Name = DefaultCharacterName,
                    Class = FormatClass(defaultClass),
                    Level = DefaultLevel,
                    Resets = 0,
                    Experience = 0,
                    ExperienceForNextLevel = CharacterState.CalculateExperienceForNextLevel(DefaultLevel),
                    LevelUpPoints = DefaultLevelUpPoints,
                    MapId = DefaultMapId,
                    PositionX = DefaultPositionX,
                    PositionY = DefaultPositionY,
                    Strength = str,
                    Agility = agi,
                    Vitality = vit,
                    Energy = ene,
                    Leadership = cmd,
                    CurrentHealth = maxHp,
                    MaximumHealth = maxHp,
                    CurrentMana = maxMp,
                    MaximumMana = maxMp,
                    CurrentShield = maxSd,
                    MaximumShield = maxSd,
                    CurrentAbility = maxAg,
                    MaximumAbility = maxAg,
                    Zen = DefaultZen,
                    Starter380GearApplied = true,
                    Class3And380WeaponsApplied = true,
                    EquippedItems = equipped,
                    InventoryItems = new List<OfflineItemData>
                    {
                        OfflineItemCodec.CreateHealingPotion(OfflineItemCodec.InventoryStartSlot, count: 10),
                        OfflineItemCodec.CreateManaPotion((byte)(OfflineItemCodec.InventoryStartSlot + 1), count: 10),
                        OfflineItemCodec.CreateAntidote((byte)(OfflineItemCodec.InventoryStartSlot + 2), count: 5),
                        OfflineItemCodec.CreateTownPortalScroll((byte)(OfflineItemCodec.InventoryStartSlot + 3), count: 5)
                    },
                    Skills = CreateStarterSkills(defaultClass)
                }
            };
        }
        public void SaveNow(CharacterState state, int? resets = null)
        {
            if (state == null) return;
            SaveWriteRequest writeRequest;
            lock (_sync)
            {
                CaptureFromCharacterStateNoLock(state, resets);
                _pendingVersion = ++_saveVersion;
                _isDirty = true;
                writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
            }

            WriteRequestToDisk(writeRequest);
        }

        public void Save(OfflineSaveData data = null)
        {
            SaveWriteRequest writeRequest;
            lock (_sync)
            {
                if (data != null)
                {
                    NormalizeSaveData(data);
                    Current = data;
                }

                Current ??= CreateDefaultSave();
                _pendingVersion = ++_saveVersion;
                _isDirty = true;
                writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
            }

            WriteRequestToDisk(writeRequest);
        }

        public void RequestAutoSave(CharacterState state, int? resets = null)
        {
            if (state == null || _disposed) return;
            lock (_sync)
            {
                if (_disposed) return;
                CaptureFromCharacterStateNoLock(state, resets);
                _pendingVersion = ++_saveVersion;
                _isDirty = true;
                _autoSaveTimer.Change(AutoSaveDebounceMs, Timeout.Infinite);
            }
        }

        public void MarkDirty()
        {
            if (_disposed) return;
            lock (_sync)
            {
                if (_disposed || Current == null) return;
                _pendingVersion = ++_saveVersion;
                _isDirty = true;
                _autoSaveTimer.Change(AutoSaveDebounceMs, Timeout.Infinite);
            }
        }

        public void FlushAutoSave()
        {
            SaveWriteRequest? writeRequest = null;
            lock (_sync)
            {
                if (!_disposed) _autoSaveTimer.Change(Timeout.Infinite, Timeout.Infinite);
                if (_isDirty && Current != null)
                    writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
            }

            if (writeRequest.HasValue)
                WriteRequestToDisk(writeRequest.Value);
        }

        public OfflineSaveData CaptureFromCharacterState(CharacterState state, int? resets = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            lock (_sync)
            {
                CaptureFromCharacterStateNoLock(state, resets);
                return Current;
            }
        }

        public void ApplyToCharacterState(CharacterState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            OfflineSaveData snapshot;
            lock (_sync)
            {
                if (Current == null) LoadOrCreate();
                snapshot = Current;
            }

            var c = snapshot.Character;
            state.UpdateCoreCharacterInfo(
                id: state.Id == 0 || state.Id == 0xFFFF ? (ushort)1 : state.Id,
                name: c.Name,
                characterClass: ParseClass(c.Class),
                level: c.Level,
                posX: c.PositionX,
                posY: c.PositionY,
                mapId: c.MapId);

            state.UpdateDirection(c.Direction);
            ulong nextExp = c.ExperienceForNextLevel > 1UL
                ? c.ExperienceForNextLevel
                : CharacterState.CalculateExperienceForNextLevel(Math.Max((ushort)1, c.Level));
            state.UpdateLevelAndExperience(c.Level, c.Experience, nextExp, c.LevelUpPoints);
            state.UpdateMasterLevelAndExperience(c.MasterLevel, c.MasterExperience, Math.Max(1UL, c.MasterExperienceForNextLevel), c.MasterLevelUpPoints);
            state.UpdateStats(c.Strength, c.Agility, c.Vitality, c.Energy, c.Leadership);

            uint maxHp = Math.Max(1u, c.MaximumHealth);
            uint maxMp = Math.Max(1u, c.MaximumMana);
            state.UpdateMaximumHealthShield(maxHp, c.MaximumShield);
            state.UpdateCurrentHealthShield(Math.Min(c.CurrentHealth, maxHp), Math.Min(c.CurrentShield, c.MaximumShield));
            state.UpdateMaximumManaAbility(maxMp, c.MaximumAbility);
            state.UpdateCurrentManaAbility(Math.Min(c.CurrentMana, maxMp), Math.Min(c.CurrentAbility, c.MaximumAbility));

            state.InventoryExpansionState = c.InventoryExpansionState;
            state.UpdateInventoryZen(c.Zen);

            state.ClearInventory();
            ApplyItems(state, c.EquippedItems);
            ApplyItems(state, c.InventoryItems);

            state.ClearSkillList();
            if (c.Skills != null)
            {
                for (int i = 0; i < c.Skills.Count; i++)
                {
                    var skill = c.Skills[i];
                    if (skill == null) continue;
                    state.AddOrUpdateSkill(new SkillEntryState { SkillId = skill.SkillId, SkillLevel = skill.SkillLevel });
                }
            }

            Utilities.CharacterStatCalculator.RecalculateDerivedOffline(state);
        }

        public OfflineSaveData ResetToDefault()
        {
            SaveWriteRequest writeRequest;
            OfflineSaveData reset;
            lock (_sync)
            {
                Current = CreateDefaultSave();
                _pendingVersion = ++_saveVersion;
                _isDirty = true;
                writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
                reset = Current;
            }

            WriteRequestToDisk(writeRequest);
            return reset;
        }

        public void Dispose()
        {
            SaveWriteRequest? writeRequest = null;
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                _autoSaveTimer.Change(Timeout.Infinite, Timeout.Infinite);
                if (_isDirty && Current != null)
                    writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
                _autoSaveTimer.Dispose();
            }

            if (writeRequest.HasValue)
                WriteRequestToDisk(writeRequest.Value);
        }
        private void CaptureFromCharacterStateNoLock(CharacterState state, int? resets)
        {
            Current ??= CreateDefaultSave();
            Current.Character ??= new OfflineCharacterData();

            var c = Current.Character;
            c.Name = string.IsNullOrWhiteSpace(state.Name) || state.Name == "???" ? DefaultCharacterName : state.Name;
            c.Class = FormatClass(state.Class);
            c.Level = state.Level;
            if (resets.HasValue) c.Resets = Math.Max(0, resets.Value);

            c.Experience = state.Experience;
            c.ExperienceForNextLevel = state.ExperienceForNextLevel > 1UL
                ? state.ExperienceForNextLevel
                : CharacterState.CalculateExperienceForNextLevel(Math.Max((ushort)1, state.Level));
            c.LevelUpPoints = state.LevelUpPoints;

            c.MasterLevel = state.MasterLevel;
            c.MasterExperience = state.MasterExperience;
            c.MasterExperienceForNextLevel = Math.Max(1UL, state.MasterExperienceForNextLevel);
            c.MasterLevelUpPoints = state.MasterLevelUpPoints;

            c.MapId = state.MapId;
            c.PositionX = state.PositionX;
            c.PositionY = state.PositionY;
            c.Direction = state.Direction;

            c.Strength = state.Strength;
            c.Agility = state.Agility;
            c.Vitality = state.Vitality;
            c.Energy = state.Energy;
            c.Leadership = state.Leadership;

            c.CurrentHealth = state.CurrentHealth;
            c.MaximumHealth = Math.Max(1u, state.MaximumHealth);
            c.CurrentMana = state.CurrentMana;
            c.MaximumMana = Math.Max(1u, state.MaximumMana);
            c.CurrentShield = state.CurrentShield;
            c.MaximumShield = state.MaximumShield;
            c.CurrentAbility = state.CurrentAbility;
            c.MaximumAbility = state.MaximumAbility;

            c.Zen = state.InventoryZen;
            c.InventoryExpansionState = state.InventoryExpansionState;

            var equipped = new List<OfflineItemData>();
            var inventory = new List<OfflineItemData>();
            foreach (var kvp in state.GetInventoryItems())
            {
                var encoded = OfflineItemCodec.FromRaw(kvp.Key, kvp.Value);
                if (encoded == null) continue;
                if (kvp.Key < OfflineItemCodec.InventoryStartSlot) equipped.Add(encoded);
                else inventory.Add(encoded);
            }

            equipped.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            inventory.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            c.EquippedItems = equipped;
            c.InventoryItems = inventory;

            var skills = new List<OfflineSkillData>();
            foreach (var skill in state.GetSkills())
            {
                skills.Add(new OfflineSkillData { SkillId = skill.SkillId, SkillLevel = skill.SkillLevel });
            }

            c.Skills = skills;
        }

        private static void ApplyItems(CharacterState state, List<OfflineItemData> items)
        {
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null) continue;
                var raw = OfflineItemCodec.ToRaw(item);
                if (raw.Length > 0) state.AddOrUpdateInventoryItem(item.Slot, raw);
            }
        }
        private void OnAutoSaveTimerElapsed(object state)
        {
            SaveWriteRequest? writeRequest = null;
            lock (_sync)
            {
                if (_disposed || !_isDirty || Current == null) return;
                writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
            }

            if (writeRequest.HasValue)
                WriteRequestToDisk(writeRequest.Value);
        }

        private SaveWriteRequest PrepareWriteNoLock(OfflineSaveData data, long version)
        {
            data.Version = 1;
            data.LastSavedUtc = DateTime.UtcNow.ToString("O");
            string json = JsonSerializer.Serialize(data, OfflineSaveJsonContext.Default.OfflineSaveData);
            return new SaveWriteRequest(version, json, SaveFilePath);
        }

        private void WriteRequestToDisk(SaveWriteRequest request)
        {
            try
            {
                // Serialize all disk writes independently of _sync and drop stale snapshots
                // so out-of-order threads can never overwrite a newer save with an older one.
                lock (_fileWriteLock)
                {
                    if (request.Version <= _writtenVersion)
                    {
                        lock (_sync)
                        {
                            if (_pendingVersion <= _writtenVersion)
                                _isDirty = false;
                        }
                        return;
                    }

                    string directory = Path.GetDirectoryName(request.TargetPath);
                    if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

                    string tempPath = request.TargetPath + ".tmp";
                    File.WriteAllText(tempPath, request.Json);
                    File.Move(tempPath, request.TargetPath, overwrite: true);

                    _writtenVersion = request.Version;
                }

                // Clear _isDirty only if no newer mutation arrived while writing to disk.
                lock (_sync)
                {
                    if (_pendingVersion <= request.Version)
                        _isDirty = false;
                }

                _logger?.LogDebug("Saved offline progress v{Version} to {Path}.", request.Version, request.TargetPath);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to save offline progress v{Version} to {Path}.", request.Version, request.TargetPath);
            }
        }

        private static bool NormalizeSaveData(OfflineSaveData data)
        {
            bool upgraded = false;
            data.Character ??= new OfflineCharacterData();
            data.Character.EquippedItems ??= new List<OfflineItemData>();
            data.Character.InventoryItems ??= new List<OfflineItemData>();
            // Fix legacy offline drops where Bless (13), Soul (14), and Life (16) were saved under group 12 instead of 14.
            for (int i = 0; i < data.Character.InventoryItems.Count; i++)
            {
                var it = data.Character.InventoryItems[i];
                if (it != null && it.Group == 12 && (it.Number == 13 || it.Number == 14 || it.Number == 16))
                {
                    it.Group = 14;
                    var raw = OfflineItemCodec.EncodeExtended(
                        it.Group, it.Number, it.Level, it.Durability, it.OptionLevel, it.OptionType,
                        it.HasLuck, it.HasSkill, it.ExcellentFlags, it.AncientDiscriminator,
                        it.AncientBonusOption, it.HarmonyOption, it.HasGuardian, it.SocketBonusOption, it.SocketOptions);
                    it.DataHex = OfflineItemCodec.ToHex(raw);
                    upgraded = true;
                }
            }
            Utilities.InventoryGridHelper.RelocateOverlappingOfflineItems(
                data.Character.InventoryItems,
                data.Character.InventoryExpansionState);
            data.Character.Skills ??= new List<OfflineSkillData>();
            if (data.Character.Skills.Count == 0)
            {
                data.Character.Skills = CreateStarterSkills(ParseClass(data.Character.Class));
            }
            if (data.Character.ExperienceForNextLevel <= 1)
                data.Character.ExperienceForNextLevel = CharacterState.CalculateExperienceForNextLevel(Math.Max((ushort)1, data.Character.Level));
            if (data.Character.MasterExperienceForNextLevel == 0) data.Character.MasterExperienceForNextLevel = 1;
            if (data.Character.MaximumHealth == 0) data.Character.MaximumHealth = 1;
            if (data.Character.MaximumMana == 0) data.Character.MaximumMana = 1;

            // Ensure legacy save entries without DataHex (or with stale hex) still deserialize all attributes cleanly.
            for (int i = 0; i < data.Character.EquippedItems.Count; i++)
            {
                var eq = data.Character.EquippedItems[i];
                if (eq != null && string.IsNullOrWhiteSpace(eq.DataHex))
                    OfflineItemCodec.SyncDataHex(eq);
            }
            for (int i = 0; i < data.Character.InventoryItems.Count; i++)
            {
                var it = data.Character.InventoryItems[i];
                if (it != null && string.IsNullOrWhiteSpace(it.DataHex))
                    OfflineItemCodec.SyncDataHex(it);
            }

            var cls = ParseClass(data.Character.Class);
            if (!data.Character.Class3And380WeaponsApplied)
            {
                var promoted = OfflineItemCodec.PromoteToThirdClass(cls);
                if (promoted != cls)
                {
                    cls = promoted;
                    data.Character.Class = FormatClass(promoted);
                }
                ApplyEquippedLoadout(data.Character, OfflineItemCodec.CreateClass380Weapons(cls));
                data.Character.Class3And380WeaponsApplied = true;
                upgraded = true;
            }

            if (!data.Character.Starter380GearApplied)
            {
                ApplyEquippedLoadout(data.Character, OfflineItemCodec.CreateClass380Equipment(cls));
                data.Character.Starter380GearApplied = true;
                upgraded = true;
            }

            var equipBonuses = Utilities.CharacterStatCalculator.CalculateEquipmentBonuses(data.Character.EquippedItems);
            int totalDef = Utilities.CharacterStatCalculator.CalculateBaseDefense(cls, data.Character.Agility) + equipBonuses.Defense;
            uint computedSd = Utilities.CharacterStatCalculator.CalculateMaxShield(
                data.Character.Level,
                data.Character.Strength,
                data.Character.Agility,
                data.Character.Vitality,
                data.Character.Energy,
                data.Character.Leadership,
                totalDef);
            if (data.Character.MaximumShield == 0 || (data.Character.MaximumShield == 100 && computedSd > 100) || upgraded)
            {
                bool wasFull = data.Character.CurrentShield >= data.Character.MaximumShield;
                data.Character.MaximumShield = computedSd;
                data.Character.CurrentShield = wasFull ? computedSd : Math.Min(data.Character.CurrentShield, computedSd);
            }

            return upgraded;
        }

        private static void ApplyEquippedLoadout(OfflineCharacterData character, List<OfflineItemData> loadout)
        {
            for (int i = 0; i < loadout.Count; i++)
            {
                var target = loadout[i];
                int existingIndex = character.EquippedItems.FindIndex(eq => eq != null && eq.Slot == target.Slot);
                if (existingIndex >= 0)
                {
                    var existing = character.EquippedItems[existingIndex];
                    // Already wearing the exact requested item at +15? Leave it untouched.
                    if (existing.Group == target.Group && existing.Number == target.Number && existing.Level >= target.Level)
                        continue;

                    var def = Utilities.ItemDatabase.GetItemDefinition(existing.Group, existing.Number);
                    int w = Math.Max(1, def?.Width ?? 1);
                    int h = Math.Max(1, def?.Height ?? 1);
                    if (Utilities.InventoryGridHelper.TryFindFirstFreeSlotOffline(
                            character.InventoryItems, w, h, character.InventoryExpansionState, out byte freeSlot))
                    {
                        existing.Slot = freeSlot;
                        character.InventoryItems.Add(existing);
                    }
                    else
                    {
                        // Inventory full: preserve existing equipped item instead of overwriting/losing it.
                        continue;
                    }

                    character.EquippedItems[existingIndex] = target;
                }
                else
                {
                    character.EquippedItems.Add(target);
                }
            }

            character.EquippedItems.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            character.InventoryItems.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        }

        private static List<OfflineSkillData> CreateStarterSkills(CharacterClassNumber characterClass)
        {
            return characterClass switch
            {
                CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster => new List<OfflineSkillData>
                {
                    new() { SkillId = 4, SkillLevel = 1 },   // Fire Ball
                    new() { SkillId = 3, SkillLevel = 1 },   // Lightning
                    new() { SkillId = 9, SkillLevel = 1 },   // Evil Spirit
                    new() { SkillId = 14, SkillLevel = 1 },  // Inferno
                    new() { SkillId = 16, SkillLevel = 1 },  // Soul Barrier
                    new() { SkillId = 39, SkillLevel = 1 },  // Ice Storm
                },
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf => new List<OfflineSkillData>
                {
                    new() { SkillId = 24, SkillLevel = 1 },  // Triple Shot
                    new() { SkillId = 26, SkillLevel = 1 },  // Heal
                    new() { SkillId = 27, SkillLevel = 1 },  // Greater Defense
                    new() { SkillId = 28, SkillLevel = 1 },  // Greater Damage
                    new() { SkillId = 51, SkillLevel = 1 },  // Ice Arrow
                    new() { SkillId = 52, SkillLevel = 1 },  // Penetration
                },
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster => new List<OfflineSkillData>
                {
                    new() { SkillId = 55, SkillLevel = 1 },  // Fire Slash
                    new() { SkillId = 56, SkillLevel = 1 },  // Power Slash
                    new() { SkillId = 41, SkillLevel = 1 },  // Twisting Slash
                    new() { SkillId = 9, SkillLevel = 1 },   // Evil Spirit
                },
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor => new List<OfflineSkillData>
                {
                    new() { SkillId = 60, SkillLevel = 1 },  // Force
                    new() { SkillId = 61, SkillLevel = 1 },  // Fire Burst
                    new() { SkillId = 62, SkillLevel = 1 },  // Earthshake
                    new() { SkillId = 64, SkillLevel = 1 },  // Increase Critical Damage
                    new() { SkillId = 78, SkillLevel = 1 },  // Fire Scream
                },
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster => new List<OfflineSkillData>
                {
                    new() { SkillId = 214, SkillLevel = 1 }, // Drain Life
                    new() { SkillId = 215, SkillLevel = 1 }, // Chain Lightning
                    new() { SkillId = 217, SkillLevel = 1 }, // Damage Reflection
                    new() { SkillId = 218, SkillLevel = 1 }, // Berserker
                    new() { SkillId = 230, SkillLevel = 1 }, // Lightning Shock
                },
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster => new List<OfflineSkillData>
                {
                    new() { SkillId = 260, SkillLevel = 1 }, // Killing Blow
                    new() { SkillId = 261, SkillLevel = 1 }, // Beast Uppercut
                    new() { SkillId = 262, SkillLevel = 1 }, // Chain Drive
                    new() { SkillId = 263, SkillLevel = 1 }, // Dark Side
                    new() { SkillId = 264, SkillLevel = 1 }, // Dragon Roar
                },
                _ => new List<OfflineSkillData>
                {
                    new() { SkillId = 19, SkillLevel = 1 },  // Falling Slash
                    new() { SkillId = 22, SkillLevel = 1 },  // Cyclone
                    new() { SkillId = 41, SkillLevel = 1 },  // Twisting Slash
                    new() { SkillId = 42, SkillLevel = 1 },  // Rageful Blow
                    new() { SkillId = 43, SkillLevel = 1 },  // Death Stab
                    new() { SkillId = 48, SkillLevel = 1 },  // Swell Life
                }
            };
        }

        public static string FormatClass(CharacterClassNumber characterClass) => characterClass switch
        {
            CharacterClassNumber.DarkWizard => "DarkWizard",
            CharacterClassNumber.SoulMaster => "SoulMaster",
            CharacterClassNumber.GrandMaster => "GrandMaster",
            CharacterClassNumber.DarkKnight => "DarkKnight",
            CharacterClassNumber.BladeKnight => "BladeKnight",
            CharacterClassNumber.BladeMaster => "BladeMaster",
            CharacterClassNumber.FairyElf => "FairyElf",
            CharacterClassNumber.MuseElf => "MuseElf",
            CharacterClassNumber.HighElf => "HighElf",
            CharacterClassNumber.MagicGladiator => "MagicGladiator",
            CharacterClassNumber.DuelMaster => "DuelMaster",
            CharacterClassNumber.DarkLord => "DarkLord",
            CharacterClassNumber.LordEmperor => "LordEmperor",
            CharacterClassNumber.Summoner => "Summoner",
            CharacterClassNumber.BloodySummoner => "BloodySummoner",
            CharacterClassNumber.DimensionMaster => "DimensionMaster",
            CharacterClassNumber.RageFighter => "RageFighter",
            CharacterClassNumber.FistMaster => "FistMaster",
            _ => "DarkKnight"
        };

        public static CharacterClassNumber ParseClass(string className) => className switch
        {
            "DarkWizard" or "Dark Wizard" => CharacterClassNumber.DarkWizard,
            "SoulMaster" or "Soul Master" => CharacterClassNumber.SoulMaster,
            "GrandMaster" or "Grand Master" => CharacterClassNumber.GrandMaster,
            "DarkKnight" or "Dark Knight" => CharacterClassNumber.DarkKnight,
            "BladeKnight" or "Blade Knight" => CharacterClassNumber.BladeKnight,
            "BladeMaster" or "Blade Master" => CharacterClassNumber.BladeMaster,
            "FairyElf" or "Fairy Elf" => CharacterClassNumber.FairyElf,
            "MuseElf" or "Muse Elf" => CharacterClassNumber.MuseElf,
            "HighElf" or "High Elf" => CharacterClassNumber.HighElf,
            "MagicGladiator" or "Magic Gladiator" => CharacterClassNumber.MagicGladiator,
            "DuelMaster" or "Duel Master" => CharacterClassNumber.DuelMaster,
            "DarkLord" or "Dark Lord" => CharacterClassNumber.DarkLord,
            "LordEmperor" or "Lord Emperor" => CharacterClassNumber.LordEmperor,
            "Summoner" => CharacterClassNumber.Summoner,
            "BloodySummoner" or "Bloody Summoner" => CharacterClassNumber.BloodySummoner,
            "DimensionMaster" or "Dimension Master" => CharacterClassNumber.DimensionMaster,
            "RageFighter" or "Rage Fighter" => CharacterClassNumber.RageFighter,
            "FistMaster" or "Fist Master" => CharacterClassNumber.FistMaster,
            _ => CharacterClassNumber.DarkKnight
        };
    }
}
