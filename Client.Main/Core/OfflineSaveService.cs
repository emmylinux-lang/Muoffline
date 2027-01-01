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
        public int Version { get; set; } = 2;
        public string LastSavedUtc { get; set; } = string.Empty;
        public string ActiveCharacterName { get; set; } = string.Empty;

        // Account-level metadata (v2, backward-compatible defaults for v1 saves)
        public string AccountName { get; set; } = "offline_admin";
        public int AccountRole { get; set; } // 0=Normal, 1=VIP, 2=GameMaster, 3=Admin
        public int VipLevel { get; set; }
        public string VipExpireUtc { get; set; } = string.Empty;
        public bool IsBanned { get; set; }
        public string BanReason { get; set; } = string.Empty;
        public long WCoinC { get; set; }
        public long WCoinP { get; set; }
        public long GoblinPoints { get; set; }
        public uint VaultZen { get; set; }
        public byte VaultExpansionState { get; set; }
        public List<OfflineItemData> VaultItems { get; set; } = new();

        public OfflineCharacterData Character { get; set; } = new();
        public List<OfflineCharacterData> Characters { get; set; } = new();
    }

    public sealed class OfflineCharacterData
    {
        public string Name { get; set; } = OfflineSaveService.DefaultCharacterName;
        public string Class { get; set; } = "DarkKnight";
        public ushort Level { get; set; } = OfflineSaveService.DefaultLevel;
        public int Resets { get; set; }
        public int GrandResets { get; set; }
        public byte CtlCode { get; set; } // 0=Normal, 1=Blocked, 32=GameMaster (Season 6)
        public int PkLevel { get; set; }
        public int PkCount { get; set; }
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
    [JsonSerializable(typeof(List<OfflineCharacterData>))]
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
        public const ushort DefaultLevel = S6.S6GameRules.StartingLevel;
        public const ushort DefaultLevelUpPoints = S6.S6GameRules.StartingLevelUpPoints;
        public const ushort DefaultMapId = 0; // Lorencia
        public const byte DefaultPositionX = 125;
        public const byte DefaultPositionY = 125;
        public const uint DefaultZen = S6.S6GameRules.StartingZen;
        public const int MaxCharacters = 5;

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
                        if (loaded != null && (loaded.Character != null || (loaded.Characters != null && loaded.Characters.Count > 0)))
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
                                var c = loaded.Character;
                                _logger?.LogInformation("Loaded offline save from {Path} ({Name}, Lv {Level}, Map {MapId} {X},{Y}, Roster {Count}).",
                                    SaveFilePath, c?.Name ?? "-", c?.Level ?? 0,
                                    c?.MapId ?? 0, c?.PositionX ?? 0, c?.PositionY ?? 0, loaded.Characters?.Count ?? 0);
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

        public string BackupDirectory
        {
            get
            {
                string dir = Path.GetDirectoryName(SaveFilePath);
                if (string.IsNullOrEmpty(dir))
                    dir = AppContext.BaseDirectory;
                return Path.Combine(dir, "backups");
            }
        }

        /// <summary>Re-reads and normalizes the save file from disk under lock.</summary>
        public OfflineSaveData ReloadFromDisk()
        {
            lock (_sync)
            {
                if (!File.Exists(SaveFilePath))
                    return Current ?? LoadOrCreate();

                string json = File.ReadAllText(SaveFilePath);
                var loaded = JsonSerializer.Deserialize(json, OfflineSaveJsonContext.Default.OfflineSaveData);
                if (loaded != null)
                {
                    NormalizeSaveData(loaded);
                    Current = loaded;
                    _isDirty = false;
                }
                return Current;
            }
        }

        /// <summary>
        /// Thread-safe atomic mutation + immediate disk persistence, preventing auto-save races.
        /// </summary>
        public OfflineSaveData MutateAndSave(Action<OfflineSaveData> mutator, bool writeImmediately = true)
        {
            if (mutator == null) throw new ArgumentNullException(nameof(mutator));

            SaveWriteRequest? writeRequest = null;
            OfflineSaveData snapshot;
            lock (_sync)
            {
                if (Current == null) LoadOrCreate();
                mutator(Current);
                NormalizeSaveData(Current);
                _pendingVersion = ++_saveVersion;
                _isDirty = true;
                if (writeImmediately)
                {
                    if (!_disposed) _autoSaveTimer.Change(Timeout.Infinite, Timeout.Infinite);
                    writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
                }
                else
                {
                    _autoSaveTimer.Change(AutoSaveDebounceMs, Timeout.Infinite);
                }
                snapshot = Current;
            }

            if (writeRequest.HasValue)
                WriteRequestToDisk(writeRequest.Value);
            return snapshot;
        }

        /// <summary>Creates a timestamped JSON snapshot inside the backups folder.</summary>
        public string CreateBackup(string reason = "manual")
        {
            string safeReason = SanitizeFileToken(reason);
            string fileName = $"mu_offline_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}_{safeReason}.json";
            string targetPath = Path.Combine(BackupDirectory, fileName);

            string json;
            lock (_sync)
            {
                if (Current == null) LoadOrCreate();
                Current.LastSavedUtc = DateTime.UtcNow.ToString("O");
                json = JsonSerializer.Serialize(Current, OfflineSaveJsonContext.Default.OfflineSaveData);
            }

            lock (_fileWriteLock)
            {
                Directory.CreateDirectory(BackupDirectory);
                string tempPath = targetPath + ".tmp";
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, targetPath, overwrite: true);
            }

            _logger?.LogInformation("Created offline save backup at {Path}.", targetPath);
            return fileName;
        }

        public IReadOnlyList<(string FileName, DateTime CreatedUtc, long SizeBytes)> ListBackups()
        {
            if (!Directory.Exists(BackupDirectory))
                return Array.Empty<(string, DateTime, long)>();

            var result = new List<(string FileName, DateTime CreatedUtc, long SizeBytes)>();
            var files = new DirectoryInfo(BackupDirectory).GetFiles("*.json");
            Array.Sort(files, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
            for (int i = 0; i < files.Length; i++)
            {
                result.Add((files[i].Name, files[i].LastWriteTimeUtc, files[i].Length));
            }
            return result;
        }

        public bool RestoreBackup(string fileName, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(fileName))
            {
                error = "Tên file backup không hợp lệ.";
                return false;
            }

            string cleanName = Path.GetFileName(fileName.Trim());
            string backupPath = Path.Combine(BackupDirectory, cleanName);
            if (!File.Exists(backupPath))
            {
                error = $"Không tìm thấy bản backup '{cleanName}'.";
                return false;
            }

            try
            {
                string json = File.ReadAllText(backupPath);
                var loaded = JsonSerializer.Deserialize(json, OfflineSaveJsonContext.Default.OfflineSaveData);
                if (loaded == null)
                {
                    error = "File backup rỗng hoặc sai định dạng JSON.";
                    return false;
                }

                // Always snapshot current state before overwriting with a backup.
                CreateBackup("pre_restore");

                SaveWriteRequest writeRequest;
                lock (_sync)
                {
                    NormalizeSaveData(loaded);
                    Current = loaded;
                    _pendingVersion = ++_saveVersion;
                    _isDirty = true;
                    if (!_disposed) _autoSaveTimer.Change(Timeout.Infinite, Timeout.Infinite);
                    writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
                }

                WriteRequestToDisk(writeRequest);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                _logger?.LogError(ex, "Failed to restore backup {Path}.", backupPath);
                return false;
            }
        }

        private static string SanitizeFileToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) return "manual";
            var chars = new char[Math.Min(token.Length, 24)];
            int len = 0;
            for (int i = 0; i < token.Length && len < chars.Length; i++)
            {
                char ch = token[i];
                if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '-')
                    chars[len++] = char.ToLowerInvariant(ch);
            }
            return len > 0 ? new string(chars, 0, len) : "manual";
        }

        public static OfflineSaveData CreateDefaultSave()
        {
            const CharacterClassNumber defaultClass = S6.S6ClassRules.DefaultStarterClass;
            var baseStats = Utilities.CharacterStatCalculator.GetBaseStats(defaultClass);
            ushort str = baseStats.Strength, agi = baseStats.Agility, vit = baseStats.Vitality, ene = baseStats.Energy, cmd = baseStats.Leadership;
            var spawn = S6.S6ClassRules.GetStarterSpawn(defaultClass);

            var derived = Utilities.CharacterStatCalculator.CalculateAll(defaultClass, DefaultLevel, str, agi, vit, ene, cmd);
            int totalDef = Utilities.CharacterStatCalculator.CalculateBaseDefense(defaultClass, agi);
            uint maxHp = derived.MaxHealth;
            uint maxMp = derived.MaxMana;
            uint maxAg = derived.MaxAbility;
            uint maxSd = Utilities.CharacterStatCalculator.CalculateMaxShield(DefaultLevel, str, agi, vit, ene, cmd, totalDef);

            var hero = new OfflineCharacterData
            {
                Name = DefaultCharacterName,
                Class = FormatClass(defaultClass),
                Level = DefaultLevel,
                Resets = 0,
                Experience = 0,
                ExperienceForNextLevel = S6.S6ExperienceTable.GetRequiredExpForNextLevel(DefaultLevel),
                LevelUpPoints = DefaultLevelUpPoints,
                MasterLevel = 0,
                MasterExperience = 0,
                MasterExperienceForNextLevel = S6.S6ExperienceTable.GetRequiredMasterExpForNextLevel(0),
                MasterLevelUpPoints = 0,
                MapId = spawn.MapId,
                PositionX = spawn.X,
                PositionY = spawn.Y,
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
                // Mark legacy auto-upgrade migrations applied so Webzen S6 Lv.1 characters stay genuine.
                Starter380GearApplied = true,
                Class3And380WeaponsApplied = true,
                EquippedItems = new List<OfflineItemData>(),
                InventoryItems = new List<OfflineItemData>
                {
                    OfflineItemCodec.CreateItem(OfflineItemCodec.InventoryStartSlot, OfflineItemCodec.GroupPotions, 0, level: 0, durability: S6.S6ClassRules.StarterAppleCount)
                },
                Skills = CreateStarterSkills(defaultClass)
            };

            return new OfflineSaveData
            {
                Version = 1,
                LastSavedUtc = DateTime.UtcNow.ToString("O"),
                ActiveCharacterName = hero.Name,
                Character = hero,
                Characters = new List<OfflineCharacterData> { hero }
            };
        }

        /// <summary>Returns all saved offline characters (always ensuring the roster is normalized).</summary>
        public IReadOnlyList<OfflineCharacterData> GetCharacters()
        {
            lock (_sync)
            {
                if (Current == null) LoadOrCreate();
                return Current.Characters?.ToArray() ?? Array.Empty<OfflineCharacterData>();
            }
        }

        /// <summary>Builds the character selection list with real extended 25-byte equipped gear appearance.</summary>
        public static List<(string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance)> ToCharacterList(OfflineSaveData save)
        {
            var result = new List<(string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance)>();
            if (save == null)
                return result;

            var roster = (save.Characters != null && save.Characters.Count > 0)
                ? save.Characters
                : (save.Character != null ? new List<OfflineCharacterData> { save.Character } : null);

            if (roster == null)
                return result;

            for (int i = 0; i < roster.Count; i++)
            {
                var c = roster[i];
                if (c == null || string.IsNullOrWhiteSpace(c.Name))
                    continue;
                result.Add((c.Name, ParseClass(c.Class), c.Level, BuildExtendedAppearance(c)));
            }

            return result;
        }

        /// <summary>
        /// Encodes equipped items into the 25-byte SourceMain5.2 extended appearance format
        /// so SelectCharacterScene renders real weapons, armor, helm, wings, and +level glow.
        /// Note: AppearanceData maps LeftHand (Weapon1, slot 0) to offset 3..5 and RightHand (Weapon2, slot 1) to offset 0..2.
        /// </summary>
        public static byte[] BuildExtendedAppearance(OfflineCharacterData character)
        {
            byte[] data = new byte[25];
            Array.Fill(data, (byte)0xFF);

            if (character?.EquippedItems == null || character.EquippedItems.Count == 0)
                return data;

            static byte ToGlowLevel(byte level) => level switch
            {
                >= 15 => 7,
                >= 13 => 6,
                >= 11 => 5,
                >= 9 => 4,
                >= 7 => 3,
                >= 5 => 2,
                >= 3 => 1,
                _ => 0
            };

            static void WriteSlot(byte[] buf, int offset, OfflineItemData item)
            {
                byte b0 = (byte)(((item.Group & 0x0F) << 4) | ((item.Number >> 8) & 0x0F));
                byte b1 = (byte)(item.Number & 0xFF);
                byte b2 = (byte)((ToGlowLevel(item.Level) << 4)
                    | (item.ExcellentFlags > 0 ? 0x08 : 0x00)
                    | (item.AncientDiscriminator > 0 ? 0x04 : 0x00));
                buf[offset] = b0;
                buf[offset + 1] = b1;
                buf[offset + 2] = b2;
            }

            for (int i = 0; i < character.EquippedItems.Count; i++)
            {
                var item = character.EquippedItems[i];
                if (item == null || item.Number < 0)
                    continue;

                switch (item.Slot)
                {
                    case OfflineItemCodec.SlotRightHand: // 0 -> PlayerObject Weapon1 (LeftHandItemNumber)
                        WriteSlot(data, 3, item);
                        break;
                    case OfflineItemCodec.SlotLeftHand: // 1 -> PlayerObject Weapon2 (RightHandItemNumber)
                        WriteSlot(data, 0, item);
                        break;
                    case OfflineItemCodec.SlotHelm: // 2
                        WriteSlot(data, 6, item);
                        break;
                    case OfflineItemCodec.SlotArmor: // 3
                        WriteSlot(data, 9, item);
                        break;
                    case OfflineItemCodec.SlotPants: // 4
                        WriteSlot(data, 12, item);
                        break;
                    case OfflineItemCodec.SlotGloves: // 5
                        WriteSlot(data, 15, item);
                        break;
                    case OfflineItemCodec.SlotBoots: // 6
                        WriteSlot(data, 18, item);
                        break;
                    case OfflineItemCodec.SlotWings: // 7 (ParseExtendedWings: b1 + ((b0 & 0x0F) << 4))
                        data[21] = (byte)(((item.Group & 0x0F) << 4) | ((item.Number >> 4) & 0x0F));
                        data[22] = (byte)(item.Number & 0x0F);
                        break;
                    case OfflineItemCodec.SlotPet: // 8
                        data[23] = (byte)(((item.Group & 0x0F) << 4) | ((item.Number >> 8) & 0x0F));
                        data[24] = (byte)(item.Number & 0xFF);
                        break;
                }
            }

            return data;
        }

        /// <summary>Switches the active offline character and persists the selection.</summary>
        public bool SelectActiveCharacter(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;

            SaveWriteRequest? writeRequest = null;
            lock (_sync)
            {
                if (Current == null) LoadOrCreate();
                if (Current.Characters == null || Current.Characters.Count == 0)
                    return false;

                int idx = Current.Characters.FindIndex(c => c != null && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
                if (idx < 0)
                    return false;

                Current.ActiveCharacterName = Current.Characters[idx].Name;
                Current.Character = Current.Characters[idx];
                _pendingVersion = ++_saveVersion;
                _isDirty = true;
                writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
            }

            if (writeRequest.HasValue)
                WriteRequestToDisk(writeRequest.Value);
            return true;
        }

        /// <summary>Creates a new Level 1 offline character, adds it to the roster, and persists to disk.</summary>
        public OfflineCharacterData CreateCharacter(string name, CharacterClassNumber characterClass, out string error)
        {
            error = null;
            string trimmed = name?.Trim() ?? string.Empty;
            if (trimmed.Length < 3 || trimmed.Length > 10)
            {
                error = "Character name must be 3-10 characters.";
                return null;
            }
            for (int i = 0; i < trimmed.Length; i++)
            {
                if (!char.IsLetterOrDigit(trimmed[i]))
                {
                    error = "Character name may only contain letters and digits.";
                    return null;
                }
            }

            SaveWriteRequest writeRequest;
            OfflineCharacterData created;
            lock (_sync)
            {
                if (Current == null) LoadOrCreate();
                Current.Characters ??= new List<OfflineCharacterData>();

                if (Current.Characters.Count >= MaxCharacters)
                {
                    error = $"Maximum character limit ({MaxCharacters}) reached.";
                    return null;
                }

                bool exists = Current.Characters.Exists(c => c != null && string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase));
                if (exists)
                {
                    error = $"Character name '{trimmed}' already exists.";
                    return null;
                }

                var baseStats = Utilities.CharacterStatCalculator.GetBaseStats(characterClass);
                ushort str = baseStats.Strength, agi = baseStats.Agility, vit = baseStats.Vitality, ene = baseStats.Energy, cmd = baseStats.Leadership;
                const ushort startLevel = S6.S6GameRules.StartingLevel;
                var spawn = S6.S6ClassRules.GetStarterSpawn(characterClass);
                var derived = Utilities.CharacterStatCalculator.CalculateAll(characterClass, startLevel, str, agi, vit, ene, cmd);
                int totalDef = Utilities.CharacterStatCalculator.CalculateBaseDefense(characterClass, agi);
                uint maxSd = Utilities.CharacterStatCalculator.CalculateMaxShield(startLevel, str, agi, vit, ene, cmd, totalDef);

                created = new OfflineCharacterData
                {
                    Name = trimmed,
                    Class = FormatClass(characterClass),
                    Level = startLevel,
                    Resets = 0,
                    Experience = 0,
                    ExperienceForNextLevel = S6.S6ExperienceTable.GetRequiredExpForNextLevel(startLevel),
                    LevelUpPoints = 0,
                    MasterLevel = 0,
                    MasterExperience = 0,
                    MasterExperienceForNextLevel = S6.S6ExperienceTable.GetRequiredMasterExpForNextLevel(0),
                    MasterLevelUpPoints = 0,
                    MapId = spawn.MapId,
                    PositionX = spawn.X,
                    PositionY = spawn.Y,
                    Strength = str,
                    Agility = agi,
                    Vitality = vit,
                    Energy = ene,
                    Leadership = cmd,
                    CurrentHealth = derived.MaxHealth,
                    MaximumHealth = derived.MaxHealth,
                    CurrentMana = derived.MaxMana,
                    MaximumMana = derived.MaxMana,
                    CurrentShield = maxSd,
                    MaximumShield = maxSd,
                    CurrentAbility = derived.MaxAbility,
                    MaximumAbility = derived.MaxAbility,
                    Zen = DefaultZen,
                    // Mark migrations applied so newly created Lv.1 characters stay genuine base classes without auto-promotion.
                    Starter380GearApplied = true,
                    Class3And380WeaponsApplied = true,
                    EquippedItems = new List<OfflineItemData>(),
                    InventoryItems = new List<OfflineItemData>
                    {
                        OfflineItemCodec.CreateItem(OfflineItemCodec.InventoryStartSlot, OfflineItemCodec.GroupPotions, 0, level: 0, durability: S6.S6ClassRules.StarterAppleCount)
                    },
                    Skills = CreateStarterSkills(characterClass)
                };

                Current.Characters.Add(created);
                Current.ActiveCharacterName = created.Name;
                Current.Character = created;
                _pendingVersion = ++_saveVersion;
                _isDirty = true;
                writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
            }

            WriteRequestToDisk(writeRequest);
            return created;
        }

        /// <summary>Deletes an offline character from the roster and persists to disk.</summary>
        public bool DeleteCharacter(string name, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(name))
            {
                error = "No character selected.";
                return false;
            }

            SaveWriteRequest writeRequest;
            lock (_sync)
            {
                if (Current == null) LoadOrCreate();
                if (Current.Characters == null || Current.Characters.Count == 0)
                {
                    error = "Character not found.";
                    return false;
                }

                int idx = Current.Characters.FindIndex(c => c != null && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
                if (idx < 0)
                {
                    error = $"Character '{name}' not found.";
                    return false;
                }

                Current.Characters.RemoveAt(idx);
                if (Current.Characters.Count > 0)
                {
                    bool deletedActive = string.Equals(Current.ActiveCharacterName, name, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(Current.Character?.Name, name, StringComparison.OrdinalIgnoreCase);
                    if (deletedActive)
                    {
                        Current.Character = Current.Characters[0];
                        Current.ActiveCharacterName = Current.Characters[0].Name;
                    }
                }
                else
                {
                    Current.Character = null;
                    Current.ActiveCharacterName = string.Empty;
                }

                _pendingVersion = ++_saveVersion;
                _isDirty = true;
                writeRequest = PrepareWriteNoLock(Current, _pendingVersion);
            }

            WriteRequestToDisk(writeRequest);
            return true;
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
            ulong nextMasterExp = c.MasterExperienceForNextLevel > 1UL
                ? c.MasterExperienceForNextLevel
                : S6.S6ExperienceTable.GetRequiredMasterExpForNextLevel(c.MasterLevel);
            state.UpdateMasterLevelAndExperience(c.MasterLevel, c.MasterExperience, nextMasterExp, c.MasterLevelUpPoints);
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

            state.ClearVaultItems();
            if (snapshot.VaultItems != null)
            {
                for (int i = 0; i < snapshot.VaultItems.Count; i++)
                {
                    var vItem = snapshot.VaultItems[i];
                    if (vItem == null) continue;
                    var raw = OfflineItemCodec.ToRaw(vItem);
                    if (raw.Length > 0) state.AddOrUpdateVaultItem(vItem.Slot, raw);
                }
                state.RaiseVaultItemsChanged();
            }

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
            Current.Characters ??= new List<OfflineCharacterData>();

            string targetName = string.IsNullOrWhiteSpace(state.Name) || state.Name == "???"
                ? (Current.Character?.Name ?? DefaultCharacterName)
                : state.Name;

            var c = Current.Characters.Find(ch => ch != null && string.Equals(ch.Name, targetName, StringComparison.OrdinalIgnoreCase));
            if (c == null)
            {
                c = Current.Character ?? new OfflineCharacterData();
                Current.Characters.Add(c);
            }

            Current.Character = c;
            Current.ActiveCharacterName = targetName;

            c.Name = targetName;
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
            c.MasterExperienceForNextLevel = state.MasterExperienceForNextLevel > 1UL
                ? state.MasterExperienceForNextLevel
                : S6.S6ExperienceTable.GetRequiredMasterExpForNextLevel(state.MasterLevel);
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
            data.Version = 2;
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
            if (data.Version < 2)
            {
                data.Version = 2;
                upgraded = true;
            }
            if (string.IsNullOrWhiteSpace(data.AccountName))
                data.AccountName = "offline_admin";
            data.AccountRole = Math.Clamp(data.AccountRole, 0, 3);
            data.BanReason ??= string.Empty;
            data.VipExpireUtc ??= string.Empty;
            data.VaultItems ??= new List<OfflineItemData>();
            data.VaultItems.RemoveAll(it => it == null);
            for (int i = 0; i < data.VaultItems.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(data.VaultItems[i].DataHex))
                    OfflineItemCodec.SyncDataHex(data.VaultItems[i]);
            }
            data.Characters ??= new List<OfflineCharacterData>();
            if (data.Characters.Count == 0 && data.Character != null)
            {
                data.Characters.Add(data.Character);
                upgraded = true;
            }

            // Drop any null slots that might exist in hand-edited JSON.
            data.Characters.RemoveAll(c => c == null);

            for (int i = 0; i < data.Characters.Count; i++)
            {
                if (NormalizeCharacter(data.Characters[i]))
                    upgraded = true;
            }

            if (data.Characters.Count > 0)
            {
                OfflineCharacterData active = null;
                if (!string.IsNullOrWhiteSpace(data.ActiveCharacterName))
                    active = data.Characters.Find(c => string.Equals(c.Name, data.ActiveCharacterName, StringComparison.OrdinalIgnoreCase));
                if (active == null && data.Character != null && !string.IsNullOrWhiteSpace(data.Character.Name))
                    active = data.Characters.Find(c => string.Equals(c.Name, data.Character.Name, StringComparison.OrdinalIgnoreCase));
                active ??= data.Characters[0];
                data.Character = active;
                data.ActiveCharacterName = active.Name;
            }
            else
            {
                data.Character = null;
                data.ActiveCharacterName = string.Empty;
            }

            return upgraded;
        }

        private static bool NormalizeCharacter(OfflineCharacterData character)
        {
            bool upgraded = false;
            character.EquippedItems ??= new List<OfflineItemData>();
            character.InventoryItems ??= new List<OfflineItemData>();
            // Fix legacy offline drops where Bless (13), Soul (14), and Life (16) were saved under group 12 instead of 14.
            for (int i = 0; i < character.InventoryItems.Count; i++)
            {
                var it = character.InventoryItems[i];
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
                character.InventoryItems,
                character.InventoryExpansionState);
            character.Skills ??= new List<OfflineSkillData>();
            if (character.Skills.Count == 0)
            {
                character.Skills = CreateStarterSkills(ParseClass(character.Class));
            }
            if (character.ExperienceForNextLevel <= 1)
                character.ExperienceForNextLevel = CharacterState.CalculateExperienceForNextLevel(Math.Max((ushort)1, character.Level));
            if (character.MasterExperienceForNextLevel <= 1)
                character.MasterExperienceForNextLevel = S6.S6ExperienceTable.GetRequiredMasterExpForNextLevel(character.MasterLevel);
            if (character.MaximumHealth == 0) character.MaximumHealth = 1;
            if (character.MaximumMana == 0) character.MaximumMana = 1;

            // Ensure legacy save entries without DataHex (or with stale hex) still deserialize all attributes cleanly.
            for (int i = 0; i < character.EquippedItems.Count; i++)
            {
                var eq = character.EquippedItems[i];
                if (eq != null && string.IsNullOrWhiteSpace(eq.DataHex))
                    OfflineItemCodec.SyncDataHex(eq);
            }
            for (int i = 0; i < character.InventoryItems.Count; i++)
            {
                var it = character.InventoryItems[i];
                if (it != null && string.IsNullOrWhiteSpace(it.DataHex))
                    OfflineItemCodec.SyncDataHex(it);
            }

            var cls = ParseClass(character.Class);
            if (!character.Class3And380WeaponsApplied)
            {
                var promoted = OfflineItemCodec.PromoteToThirdClass(cls);
                if (promoted != cls)
                {
                    cls = promoted;
                    character.Class = FormatClass(promoted);
                }
                ApplyEquippedLoadout(character, OfflineItemCodec.CreateClass380Weapons(cls));
                character.Class3And380WeaponsApplied = true;
                upgraded = true;
            }

            if (!character.Starter380GearApplied)
            {
                ApplyEquippedLoadout(character, OfflineItemCodec.CreateClass380Equipment(cls));
                character.Starter380GearApplied = true;
                upgraded = true;
            }

            var equipBonuses = Utilities.CharacterStatCalculator.CalculateEquipmentBonuses(character.EquippedItems);
            int totalDef = Utilities.CharacterStatCalculator.CalculateBaseDefense(cls, character.Agility) + equipBonuses.Defense;
            uint computedSd = Utilities.CharacterStatCalculator.CalculateMaxShield(
                character.Level,
                character.Strength,
                character.Agility,
                character.Vitality,
                character.Energy,
                character.Leadership,
                totalDef);
            if (character.MaximumShield == 0 || (character.MaximumShield == 100 && computedSd > 100) || upgraded)
            {
                bool wasFull = character.CurrentShield >= character.MaximumShield;
                character.MaximumShield = computedSd;
                character.CurrentShield = wasFull ? computedSd : Math.Min(character.CurrentShield, computedSd);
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
