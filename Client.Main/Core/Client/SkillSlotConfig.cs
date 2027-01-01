#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Client.Main.Core.Utilities;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Core.Client
{
    /// <summary>
    /// Persisted HUD skill-slot assignment for a single character (2 pages x 4 slots = 8 slots).
    /// Stores numeric Class ID alongside character name so class changes automatically trigger re-validation.
    /// </summary>
    public sealed class SkillSlotProfile
    {
        public int ClassId { get; set; }
        public ushort[] Slots { get; set; } = new ushort[SkillSlotConfigStore.TotalSlots];

        public void Normalize()
        {
            if (Slots == null || Slots.Length != SkillSlotConfigStore.TotalSlots)
            {
                var resized = new ushort[SkillSlotConfigStore.TotalSlots];
                if (Slots != null)
                {
                    Array.Copy(Slots, resized, Math.Min(Slots.Length, resized.Length));
                }
                Slots = resized;
            }

            // MU Online hotkeys prevent assigning the same skill to multiple slots simultaneously.
            var seen = new HashSet<ushort>();
            for (int i = 0; i < Slots.Length; i++)
            {
                ushort id = Slots[i];
                if (id == 0)
                    continue;
                if (!seen.Add(id))
                    Slots[i] = 0;
            }
        }

        public SkillSlotProfile Clone()
        {
            var copy = new SkillSlotProfile
            {
                ClassId = ClassId,
                Slots = new ushort[SkillSlotConfigStore.TotalSlots]
            };
            if (Slots != null)
                Array.Copy(Slots, copy.Slots, Math.Min(Slots.Length, copy.Slots.Length));
            copy.Normalize();
            return copy;
        }
    }

    public sealed class SkillSlotConfigFile
    {
        public int Version { get; set; } = 1;
        public Dictionary<string, SkillSlotProfile> Profiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    [JsonSourceGenerationOptions(
        WriteIndented = true,
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonSerializable(typeof(SkillSlotConfigFile))]
    [JsonSerializable(typeof(SkillSlotProfile))]
    [JsonSerializable(typeof(Dictionary<string, SkillSlotProfile>))]
    [JsonSerializable(typeof(ushort[]))]
    internal sealed partial class SkillSlotConfigJsonContext : JsonSerializerContext
    {
    }

    /// <summary>
    /// Atomic, AOT-safe local JSON persistence for mobile HUD skill slots, keyed per character.
    /// Re-validates stored slot assignments against character class and learned skills whenever loaded.
    /// </summary>
    public static class SkillSlotConfigStore
    {
        public const int SlotsPerPage = 4;
        public const int PageCount = 2;
        public const int TotalSlots = SlotsPerPage * PageCount;
        public const string FileName = "mobile_skill_slots.json";

        private static readonly object s_ioLock = new();
        private static SkillSlotConfigFile? s_cache;
        private static string? s_loadedPath;

        public static string SettingsPath
            => Path.Combine(MuGame.ConfigDirectory ?? AppContext.BaseDirectory, FileName);

        private static string ResolveProfileKey(string? characterName)
        {
            if (string.IsNullOrWhiteSpace(characterName))
                return "__default__";
            return characterName.Trim().ToLowerInvariant();
        }

        public static ushort[] Load(
            string? characterName,
            CharacterClassNumber characterClass,
            CharacterState? characterState = null,
            ILogger? logger = null,
            string? overridePath = null)
        {
            string targetPath = string.IsNullOrWhiteSpace(overridePath) ? SettingsPath : overridePath;
            string key = ResolveProfileKey(characterName);

            SkillSlotProfile profile;
            lock (s_ioLock)
            {
                EnsureLoaded(targetPath, logger);
                if (s_cache!.Profiles.TryGetValue(key, out var existing) && existing != null)
                {
                    profile = existing.Clone();
                }
                else
                {
                    return new ushort[TotalSlots];
                }
            }

            // Re-validate against current Class ID and learned skills if available.
            bool classChanged = profile.ClassId != (int)characterClass;
            if (characterState != null)
            {
                for (int i = 0; i < profile.Slots.Length; i++)
                {
                    ushort skillId = profile.Slots[i];
                    if (skillId == 0)
                        continue;

                    var check = SkillEligibilityService.CheckAssignable(characterState, skillId);
                    if (check != SkillEligibilityResult.Ok)
                    {
                        logger?.LogInformation(
                            "Cleared invalid HUD skill slot {Slot} (SkillId={SkillId}) for '{Character}' ({Class}): {Reason}",
                            i, skillId, key, characterClass, check);
                        profile.Slots[i] = 0;
                    }
                }
            }
            else if (classChanged && SkillDatabase.IsLoaded)
            {
                for (int i = 0; i < profile.Slots.Length; i++)
                {
                    ushort skillId = profile.Slots[i];
                    if (skillId == 0)
                        continue;

                    var def = SkillDatabase.GetSkillDefinition(skillId);
                    if (!SkillEligibilityService.IsSkillAllowedForClass(characterClass, def, skillId))
                    {
                        profile.Slots[i] = 0;
                    }
                }
            }

            profile.Normalize();
            return profile.Slots;
        }

        public static bool Save(
            string? characterName,
            CharacterClassNumber characterClass,
            ushort[] slots,
            ILogger? logger = null,
            string? overridePath = null)
        {
            if (slots == null)
                return false;

            string targetPath = string.IsNullOrWhiteSpace(overridePath) ? SettingsPath : overridePath;
            string key = ResolveProfileKey(characterName);

            var profile = new SkillSlotProfile
            {
                ClassId = (int)characterClass,
                Slots = new ushort[TotalSlots]
            };
            Array.Copy(slots, profile.Slots, Math.Min(slots.Length, TotalSlots));
            profile.Normalize();

            lock (s_ioLock)
            {
                EnsureLoaded(targetPath, logger);
                s_cache!.Profiles[key] = profile;

                try
                {
                    string? dir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);

                    string json = JsonSerializer.Serialize(s_cache, SkillSlotConfigJsonContext.Default.SkillSlotConfigFile);
                    string tempPath = targetPath + ".tmp";
                    File.WriteAllText(tempPath, json);
                    File.Move(tempPath, targetPath, overwrite: true);
                    logger?.LogInformation("Saved HUD skill slots for '{Profile}' (ClassId={ClassId}) to {Path}", key, profile.ClassId, targetPath);
                    return true;
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Failed to save HUD skill slots to {Path}", targetPath);
                    return false;
                }
            }
        }

        /// <summary>
        /// Assigns <paramref name="skillId"/> to <paramref name="targetGlobalIndex"/>,
        /// moving it if it already occupies another slot (preventing duplicates).
        /// Returns the previous slot index if moved, otherwise -1.
        /// </summary>
        public static int AssignSlotUnique(ushort[] slots, int targetGlobalIndex, ushort skillId)
        {
            if (slots == null || (uint)targetGlobalIndex >= (uint)slots.Length)
                return -1;

            int movedFrom = -1;
            if (skillId != 0)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (i != targetGlobalIndex && slots[i] == skillId)
                    {
                        slots[i] = 0;
                        movedFrom = i;
                    }
                }
            }

            slots[targetGlobalIndex] = skillId;
            return movedFrom;
        }

        private static void EnsureLoaded(string targetPath, ILogger? logger)
        {
            if (s_cache != null && string.Equals(s_loadedPath, targetPath, StringComparison.Ordinal))
                return;

            s_loadedPath = targetPath;
            if (!File.Exists(targetPath))
            {
                s_cache = new SkillSlotConfigFile();
                return;
            }

            try
            {
                string json = File.ReadAllText(targetPath);
                var parsed = JsonSerializer.Deserialize(json, SkillSlotConfigJsonContext.Default.SkillSlotConfigFile);
                if (parsed?.Profiles != null)
                {
                    var normalized = new Dictionary<string, SkillSlotProfile>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in parsed.Profiles)
                    {
                        if (kv.Value != null)
                        {
                            kv.Value.Normalize();
                            normalized[kv.Key] = kv.Value;
                        }
                    }
                    parsed.Profiles = normalized;
                    s_cache = parsed;
                }
                else
                {
                    s_cache = new SkillSlotConfigFile();
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to load HUD skill slots from {Path}; using empty slots.", targetPath);
                s_cache = new SkillSlotConfigFile();
            }
        }
    }
}
