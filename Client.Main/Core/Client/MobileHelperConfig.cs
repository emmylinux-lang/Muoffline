#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Client.Data.BMD;
using Client.Main.Core.Models;
using Client.Main.Core.Utilities;
using Microsoft.Extensions.Logging;

namespace Client.Main.Core.Client
{
    /// <summary>
    /// Persistent configuration model for the MU Helper system.
    /// Synchronized with the three HUD tabs (Hunting, Recovery, Loot) and
    /// validated before saving or executing gameplay automation.
    /// </summary>
    public sealed class MobileHelperConfig
    {
        public const int MinRange = 1;
        public const int MaxRange = 12;
        public const int MinPercent = 10;
        public const int MaxPercent = 95;
        public const int PercentStep = 5;
        public const int MinReturnSeconds = 1;
        public const int MaxReturnSeconds = 60;
        public const int MaxItemNameFilters = 40;
        public const int MaxItemNameLength = 40;

        // ─── Hunting tab ───────────────────────────────────────────
        public int HuntRange { get; set; } = 6;
        public bool AutoAttack { get; set; } = true;
        public bool RetaliateMode { get; set; } = true;
        /// <summary>0 means basic attack ("Đánh thường").</summary>
        public ushort PrimarySkillId { get; set; }
        /// <summary>0 means none ("Không").</summary>
        public ushort SecondarySkill2Id { get; set; }
        /// <summary>0 means none ("Không").</summary>
        public ushort SecondarySkill3Id { get; set; }
        /// <summary>Enabled self-buff skill IDs from the character's actual learned skills.</summary>
        public List<ushort> EnabledBuffSkillIds { get; set; } = new();

        // ─── Recovery tab ──────────────────────────────────────────
        public bool AutoPotion { get; set; }
        public int HpThresholdPercent { get; set; } = 50;
        public int MpThresholdPercent { get; set; } = 50;
        public bool AutoHeal { get; set; }
        public int HealThresholdPercent { get; set; } = 50;
        public bool ReturnToOrigin { get; set; }
        public int ReturnAfterSeconds { get; set; } = 5;
        public bool PartyMode { get; set; }
        public bool PartyHeal { get; set; }
        public bool PartyBuff { get; set; }

        // ─── Loot tab ──────────────────────────────────────────────
        public int LootRange { get; set; } = 6;
        public bool LootAll { get; set; } = true;
        public bool LootZen { get; set; } = true;
        public bool LootJewels { get; set; } = true;
        public bool LootExcellent { get; set; } = true;
        public bool LootAncient { get; set; } = true;
        public bool LootByName { get; set; }
        public List<string> ItemNameFilters { get; set; } = new();
        public bool AutoRepair { get; set; } = true;

        /// <summary>
        /// Real MU self/party buff skill IDs mapped to known buff effect IDs (where applicable).
        /// Effect IDs match BuffSlotControl / Season 6 eBuffState enum.
        /// </summary>
        private static readonly Dictionary<ushort, byte> s_skillToEffectId = new()
        {
            [16] = 4,    // Soul Barrier -> eBuff_WizDefense
            [18] = 2,    // Defense -> eBuff_Defense
            [27] = 2,    // Greater Defense -> eBuff_Defense
            [28] = 1,    // Greater Damage -> eBuff_Attack
            [48] = 8,    // Swell Life -> eBuff_Life
            [64] = 5,    // Increase Critical Damage -> eBuff_AddCriticalDamage
            [69] = 9,    // Swell Mana -> eBuff_AddMana
            [77] = 6,    // Infinity Arrow -> eBuff_InfinityArrow
            [201] = 62,  // Magic Attack Immunity
            [202] = 64,  // Physical Attack Immunity
            [210] = 34,  // Spell of Protection
            [217] = 71,  // Damage Reflection -> eBuff_Thorns
            [218] = 81,  // Berserker -> eBuff_Berserker
            [233] = 82,  // Expansion of Wizardry -> eBuff_SwellOfMagicPower
            [234] = 0,   // Recovery (instant SD recovery, no persistent buff)
            [266] = 129, // Ignore Defense (RF)
            [267] = 130, // Increase Health (RF)
            [268] = 131, // Increase Block (RF)
            [565] = 0,   // Blood Howling (short buff)
        };

        private static readonly HashSet<ushort> s_partyBuffSkillIds = new()
        {
            16, // Soul Barrier
            27, // Greater Defense
            28, // Greater Damage
            48, // Swell Life
            64, // Increase Critical Damage
        };

        public static bool IsBuffSkill(ushort skillId)
        {
            if (s_skillToEffectId.ContainsKey(skillId))
                return true;

            if (SkillDatabase.GetSkillType(skillId) != SkillType.Self)
                return false;

            // Exclude non-buff self skills (summons, teleport ally, cancel stun/invis, etc.)
            return skillId switch
            {
                15 or 30 or 31 or 32 or 33 or 34 or 35 or 36 or 60 or 63 or 68 or 70 or 71 or 72 or 200 or 203 or 204 or 211 or 212 => false,
                _ => true
            };
        }

        public static bool IsHealSkill(ushort skillId) => skillId == 26 || skillId == 234;

        public static bool IsPartyBuffSkill(ushort skillId) => s_partyBuffSkillIds.Contains(skillId);

        public static bool TryGetBuffEffectId(ushort skillId, out byte effectId)
        {
            if (s_skillToEffectId.TryGetValue(skillId, out effectId) && effectId > 0)
                return true;

            effectId = 0;
            return false;
        }

        public MobileHelperConfig Clone()
        {
            var copy = new MobileHelperConfig
            {
                HuntRange = HuntRange,
                AutoAttack = AutoAttack,
                RetaliateMode = RetaliateMode,
                PrimarySkillId = PrimarySkillId,
                SecondarySkill2Id = SecondarySkill2Id,
                SecondarySkill3Id = SecondarySkill3Id,
                EnabledBuffSkillIds = EnabledBuffSkillIds != null ? new List<ushort>(EnabledBuffSkillIds) : new List<ushort>(),
                AutoPotion = AutoPotion,
                HpThresholdPercent = HpThresholdPercent,
                MpThresholdPercent = MpThresholdPercent,
                AutoHeal = AutoHeal,
                HealThresholdPercent = HealThresholdPercent,
                ReturnToOrigin = ReturnToOrigin,
                ReturnAfterSeconds = ReturnAfterSeconds,
                PartyMode = PartyMode,
                PartyHeal = PartyHeal,
                PartyBuff = PartyBuff,
                LootRange = LootRange,
                LootAll = LootAll,
                LootZen = LootZen,
                LootJewels = LootJewels,
                LootExcellent = LootExcellent,
                LootAncient = LootAncient,
                LootByName = LootByName,
                ItemNameFilters = ItemNameFilters != null ? new List<string>(ItemNameFilters) : new List<string>(),
                AutoRepair = AutoRepair
            };
            copy.ValidateAndClamp();
            return copy;
        }

        public void CopyFrom(MobileHelperConfig other)
        {
            if (other == null)
                return;

            HuntRange = other.HuntRange;
            AutoAttack = other.AutoAttack;
            RetaliateMode = other.RetaliateMode;
            PrimarySkillId = other.PrimarySkillId;
            SecondarySkill2Id = other.SecondarySkill2Id;
            SecondarySkill3Id = other.SecondarySkill3Id;
            EnabledBuffSkillIds = other.EnabledBuffSkillIds != null ? new List<ushort>(other.EnabledBuffSkillIds) : new List<ushort>();
            AutoPotion = other.AutoPotion;
            HpThresholdPercent = other.HpThresholdPercent;
            MpThresholdPercent = other.MpThresholdPercent;
            AutoHeal = other.AutoHeal;
            HealThresholdPercent = other.HealThresholdPercent;
            ReturnToOrigin = other.ReturnToOrigin;
            ReturnAfterSeconds = other.ReturnAfterSeconds;
            PartyMode = other.PartyMode;
            PartyHeal = other.PartyHeal;
            PartyBuff = other.PartyBuff;
            LootRange = other.LootRange;
            LootAll = other.LootAll;
            LootZen = other.LootZen;
            LootJewels = other.LootJewels;
            LootExcellent = other.LootExcellent;
            LootAncient = other.LootAncient;
            LootByName = other.LootByName;
            ItemNameFilters = other.ItemNameFilters != null ? new List<string>(other.ItemNameFilters) : new List<string>();
            AutoRepair = other.AutoRepair;
            ValidateAndClamp();
        }

        public void ValidateAndClamp()
        {
            HuntRange = Math.Clamp(HuntRange, MinRange, MaxRange);
            LootRange = Math.Clamp(LootRange, MinRange, MaxRange);
            HpThresholdPercent = ClampPercent(HpThresholdPercent);
            MpThresholdPercent = ClampPercent(MpThresholdPercent);
            HealThresholdPercent = ClampPercent(HealThresholdPercent);
            ReturnAfterSeconds = Math.Clamp(ReturnAfterSeconds, MinReturnSeconds, MaxReturnSeconds);

            EnabledBuffSkillIds ??= new List<ushort>();
            var uniqueBuffs = new HashSet<ushort>();
            for (int i = EnabledBuffSkillIds.Count - 1; i >= 0; i--)
            {
                ushort id = EnabledBuffSkillIds[i];
                if (id == 0 || !uniqueBuffs.Add(id))
                    EnabledBuffSkillIds.RemoveAt(i);
            }

            ItemNameFilters ??= new List<string>();
            var normalizedNames = new List<string>(ItemNameFilters.Count);
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ItemNameFilters.Count && normalizedNames.Count < MaxItemNameFilters; i++)
            {
                string clean = NormalizeItemName(ItemNameFilters[i]);
                if (clean.Length > 0 && seenNames.Add(clean))
                    normalizedNames.Add(clean);
            }
            ItemNameFilters = normalizedNames;
        }

        private static int ClampPercent(int value)
        {
            int clamped = Math.Clamp(value, MinPercent, MaxPercent);
            int snapped = ((clamped + PercentStep / 2) / PercentStep) * PercentStep;
            return Math.Clamp(snapped, MinPercent, MaxPercent);
        }

        public static string NormalizeItemName(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;

            string trimmed = raw.Trim();
            while (trimmed.Contains("  ", StringComparison.Ordinal))
                trimmed = trimmed.Replace("  ", " ", StringComparison.Ordinal);

            if (trimmed.Length > MaxItemNameLength)
                trimmed = trimmed[..MaxItemNameLength].Trim();

            return trimmed;
        }

        public bool IsBuffEnabled(ushort skillId)
        {
            if (EnabledBuffSkillIds == null)
                return false;

            for (int i = 0; i < EnabledBuffSkillIds.Count; i++)
            {
                if (EnabledBuffSkillIds[i] == skillId)
                    return true;
            }
            return false;
        }

        public void SetBuffEnabled(ushort skillId, bool enabled)
        {
            EnabledBuffSkillIds ??= new List<ushort>();
            int idx = EnabledBuffSkillIds.IndexOf(skillId);
            if (enabled)
            {
                if (idx < 0)
                    EnabledBuffSkillIds.Add(skillId);
            }
            else if (idx >= 0)
            {
                EnabledBuffSkillIds.RemoveAt(idx);
            }
        }

        public bool MatchesNameFilter(string? itemName)
        {
            if (!LootByName || ItemNameFilters == null || ItemNameFilters.Count == 0 || string.IsNullOrWhiteSpace(itemName))
                return false;

            for (int i = 0; i < ItemNameFilters.Count; i++)
            {
                string token = ItemNameFilters[i];
                if (token.Length > 0 && itemName.Contains(token, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Evaluates whether a real ground ScopeObject passes the configured Loot tab filters.
        /// Zero allocations in the hot path.
        /// </summary>
        public bool MatchesDropFilter(ScopeObject? scopeObject)
        {
            if (scopeObject == null)
                return false;

            if (scopeObject is MoneyScopeObject)
                return LootAll || LootZen;

            if (scopeObject is not ItemScopeObject itemScope)
                return false;

            if (LootAll)
                return true;

            ReadOnlySpan<byte> itemData = itemScope.ItemData.Span;
            var def = ItemDatabase.GetItemDefinition(itemData);
            if (LootJewels && def != null && def.IsJewel())
                return true;

            if (LootExcellent || LootAncient)
            {
                var details = ItemDatabase.ParseItemDetails(itemData);
                if (LootExcellent && details.IsExcellent)
                    return true;
                if (LootAncient && details.IsAncient)
                    return true;
            }

            if (LootByName && ItemNameFilters.Count > 0)
            {
                if (MatchesNameFilter(itemScope.ItemDescription) || MatchesNameFilter(def?.Name))
                    return true;
            }

            return false;
        }
    }

    public sealed class MobileHelperConfigFile
    {
        public int Version { get; set; } = 1;
        public Dictionary<string, MobileHelperConfig> Profiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    [JsonSourceGenerationOptions(
        WriteIndented = true,
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonSerializable(typeof(MobileHelperConfigFile))]
    [JsonSerializable(typeof(MobileHelperConfig))]
    [JsonSerializable(typeof(Dictionary<string, MobileHelperConfig>))]
    [JsonSerializable(typeof(List<ushort>))]
    [JsonSerializable(typeof(List<string>))]
    internal sealed partial class MobileHelperConfigJsonContext : JsonSerializerContext
    {
    }

    /// <summary>
    /// Local JSON persistence store for MU Helper configurations (keyed by character name).
    /// Note: Season 6 OpenMU server helper-config packet (0xBF/0x51) is not implemented in
    /// CharacterService/PacketRouter, so configurations are stored locally with atomic writes.
    /// </summary>
    public static class MobileHelperConfigStore
    {
        public const string FileName = "mu_helper_settings.json";
        private static readonly object s_ioLock = new();
        private static MobileHelperConfigFile? s_cache;

        public static string SettingsPath
            => Path.Combine(MuGame.ConfigDirectory ?? AppContext.BaseDirectory, FileName);

        private static string ResolveProfileKey(string? characterName)
        {
            if (string.IsNullOrWhiteSpace(characterName))
                return "__default__";
            return characterName.Trim().ToLowerInvariant();
        }

        public static MobileHelperConfig Load(string? characterName, ILogger? logger = null)
        {
            lock (s_ioLock)
            {
                EnsureLoaded(logger);
                string key = ResolveProfileKey(characterName);
                if (s_cache!.Profiles.TryGetValue(key, out var existing) && existing != null)
                    return existing.Clone();

                return new MobileHelperConfig();
            }
        }

        public static bool Save(string? characterName, MobileHelperConfig config, ILogger? logger = null)
        {
            if (config == null)
                return false;

            config.ValidateAndClamp();
            string key = ResolveProfileKey(characterName);

            lock (s_ioLock)
            {
                EnsureLoaded(logger);
                s_cache!.Profiles[key] = config.Clone();

                try
                {
                    string targetPath = SettingsPath;
                    string? dir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);

                    string json = JsonSerializer.Serialize(s_cache, MobileHelperConfigJsonContext.Default.MobileHelperConfigFile);
                    string tempPath = targetPath + ".tmp";
                    File.WriteAllText(tempPath, json);
                    File.Move(tempPath, targetPath, overwrite: true);
                    logger?.LogInformation("Saved MU Helper config for '{Profile}' to {Path}", key, targetPath);
                    return true;
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Failed to save MU Helper config to {Path}", SettingsPath);
                    return false;
                }
            }
        }

        private static void EnsureLoaded(ILogger? logger)
        {
            if (s_cache != null)
                return;

            string path = SettingsPath;
            if (!File.Exists(path))
            {
                s_cache = new MobileHelperConfigFile();
                return;
            }

            try
            {
                string json = File.ReadAllText(path);
                var parsed = JsonSerializer.Deserialize(json, MobileHelperConfigJsonContext.Default.MobileHelperConfigFile);
                if (parsed?.Profiles != null)
                {
                    var normalized = new Dictionary<string, MobileHelperConfig>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in parsed.Profiles)
                    {
                        if (kv.Value != null)
                        {
                            kv.Value.ValidateAndClamp();
                            normalized[kv.Key] = kv.Value;
                        }
                    }
                    parsed.Profiles = normalized;
                    s_cache = parsed;
                }
                else
                {
                    s_cache = new MobileHelperConfigFile();
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to load MU Helper config from {Path}; using defaults.", path);
                s_cache = new MobileHelperConfigFile();
            }
        }
    }
}
