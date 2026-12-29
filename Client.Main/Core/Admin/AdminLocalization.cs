#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Core.Admin
{
    /// <summary>
    /// Abstraction for item/skill/map name localization.
    /// Defaults to original English BMD names so Vietnamese translations can be plugged in later via JSON.
    /// </summary>
    public interface IAdminNameLocalizer
    {
        string GetItemName(byte group, short number, string fallbackEnglishName);
        string GetSkillName(ushort skillId, string fallbackEnglishName);
        string GetMapName(ushort mapId, string fallbackName);
        string GetRoleDisplayName(AccountRole role);
        string GetCtlCodeDisplayName(byte ctlCode);
        string GetStorageDisplayName(StorageKind storage);
        string GetClassDisplayName(CharacterClassNumber characterClass);
    }

    public sealed class DefaultAdminNameLocalizer : IAdminNameLocalizer
    {
        private readonly Dictionary<string, string> _itemOverrides = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _skillOverrides = new(StringComparer.OrdinalIgnoreCase);

        public void LoadItemOverridesFromFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;

            string json = File.ReadAllText(path);
            var map = JsonSerializer.Deserialize(json, AdminJsonContext.Default.DictionaryStringString);
            if (map == null)
                return;

            _itemOverrides.Clear();
            foreach (var kv in map)
            {
                if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                    _itemOverrides[kv.Key] = kv.Value;
            }
        }

        public void LoadSkillOverridesFromFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;

            string json = File.ReadAllText(path);
            var map = JsonSerializer.Deserialize(json, AdminJsonContext.Default.DictionaryStringString);
            if (map == null)
                return;

            _skillOverrides.Clear();
            foreach (var kv in map)
            {
                if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                    _skillOverrides[kv.Key] = kv.Value;
            }
        }

        public string GetItemName(byte group, short number, string fallbackEnglishName)
        {
            string key = $"{group}:{number}";
            if (_itemOverrides.TryGetValue(key, out string? localized) && !string.IsNullOrWhiteSpace(localized))
                return localized;
            return string.IsNullOrWhiteSpace(fallbackEnglishName) ? $"Item ({group},{number})" : fallbackEnglishName;
        }

        public string GetSkillName(ushort skillId, string fallbackEnglishName)
        {
            string key = skillId.ToString();
            if (_skillOverrides.TryGetValue(key, out string? localized) && !string.IsNullOrWhiteSpace(localized))
                return localized;
            return string.IsNullOrWhiteSpace(fallbackEnglishName) ? $"Skill #{skillId}" : fallbackEnglishName;
        }

        public string GetMapName(ushort mapId, string fallbackName)
            => string.IsNullOrWhiteSpace(fallbackName) ? $"Map #{mapId}" : fallbackName;

        public string GetRoleDisplayName(AccountRole role) => role switch
        {
            AccountRole.Normal => "Thường (Normal)",
            AccountRole.Vip => "VIP",
            AccountRole.GameMaster => "GM (Game Master)",
            AccountRole.Admin => "Admin (Quản trị)",
            _ => "Thường (Normal)"
        };

        public string GetCtlCodeDisplayName(byte ctlCode) => ctlCode switch
        {
            0 => "Bình thường (0)",
            1 => "Bị khóa (1)",
            32 => "Game Master (32)",
            _ => $"Mã {ctlCode}"
        };

        public string GetStorageDisplayName(StorageKind storage) => storage switch
        {
            StorageKind.Equipped => "Trang bị",
            StorageKind.Inventory => "Túi đồ",
            StorageKind.Vault => "Rương đồ",
            _ => "Túi đồ"
        };

        public string GetClassDisplayName(CharacterClassNumber characterClass) => characterClass switch
        {
            CharacterClassNumber.DarkWizard => "Dark Wizard (DW)",
            CharacterClassNumber.SoulMaster => "Soul Master (SM)",
            CharacterClassNumber.GrandMaster => "Grand Master (GM)",
            CharacterClassNumber.DarkKnight => "Dark Knight (DK)",
            CharacterClassNumber.BladeKnight => "Blade Knight (BK)",
            CharacterClassNumber.BladeMaster => "Blade Master (BM)",
            CharacterClassNumber.FairyElf => "Fairy Elf (FE)",
            CharacterClassNumber.MuseElf => "Muse Elf (ME)",
            CharacterClassNumber.HighElf => "High Elf (HE)",
            CharacterClassNumber.MagicGladiator => "Magic Gladiator (MG)",
            CharacterClassNumber.DuelMaster => "Duel Master (DM)",
            CharacterClassNumber.DarkLord => "Dark Lord (DL)",
            CharacterClassNumber.LordEmperor => "Lord Emperor (LE)",
            CharacterClassNumber.Summoner => "Summoner (SU)",
            CharacterClassNumber.BloodySummoner => "Bloody Summoner (BS)",
            CharacterClassNumber.DimensionMaster => "Dimension Master (DM)",
            CharacterClassNumber.RageFighter => "Rage Fighter (RF)",
            CharacterClassNumber.FistMaster => "Fist Master (FM)",
            _ => characterClass.ToString()
        };
    }
}
