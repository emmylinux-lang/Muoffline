#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Main.Core.Utilities;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Core.Admin
{
    public sealed record AdminItemCatalogEntry(
        byte Group,
        short Number,
        string Name,
        int Width,
        int Height,
        byte DefaultDurability,
        bool IsWing);

    public sealed record AdminSkillCatalogEntry(
        ushort SkillId,
        string Name,
        ushort RequiredLevel);

    public sealed record AdminMapCatalogEntry(
        ushort MapId,
        string Name,
        byte DefaultX,
        byte DefaultY);

    /// <summary>
    /// Shared Season 6 catalog and item-encoding helpers built directly on embedded S6 BMD tables.
    /// </summary>
    public static class AdminCatalog
    {
        public static readonly (byte Group, string Label)[] ItemGroups =
        {
            (255, "Tất cả"),
            (0, "0 - Kiếm (Swords)"),
            (1, "1 - Rìu (Axes)"),
            (2, "2 - Chùy (Maces/Scepters)"),
            (3, "3 - Giáo (Spears)"),
            (4, "4 - Cung/Nỏ (Bows/Crossbows)"),
            (5, "5 - Gậy/Sách (Staffs/Sticks)"),
            (6, "6 - Khiên (Shields)"),
            (7, "7 - Mũ (Helms)"),
            (8, "8 - Áo (Armors)"),
            (9, "9 - Quần (Pants)"),
            (10, "10 - Tay (Gloves)"),
            (11, "11 - Chân (Boots)"),
            (12, "12 - Cánh/Ngọc/Orb"),
            (13, "13 - Pet/Nhẫn/Dây chuyền"),
            (14, "14 - Bình/Ngọc/Hộp/Vé"),
            (15, "15 - Sách phép (Scrolls)")
        };

        public static readonly (byte BitMask, string Label)[] ExcellentOptionBits =
        {
            (0b0000_0001, "Hồi Mana /8 (MP/8)"),
            (0b0000_0010, "Hồi Máu /8 (HP/8)"),
            (0b0000_0100, "Tăng Sát thương / Giảm ST (Dmg%)"),
            (0b0000_1000, "Tăng Tốc đánh / Phản ST (Speed)"),
            (0b0001_0000, "Tỉ lệ chí mạng / Tránh né (Rate)"),
            (0b0010_0000, "Tăng Zen / Tăng Máu (Zen/HP)")
        };

        public static readonly (byte Slot, string Label)[] EquipSlots =
        {
            (OfflineItemCodec.SlotRightHand, "Tay phải (Vũ khí 1)"),
            (OfflineItemCodec.SlotLeftHand, "Tay trái (Vũ khí 2 / Khiên)"),
            (OfflineItemCodec.SlotHelm, "Mũ (Helm)"),
            (OfflineItemCodec.SlotArmor, "Áo (Armor)"),
            (OfflineItemCodec.SlotPants, "Quần (Pants)"),
            (OfflineItemCodec.SlotGloves, "Tay (Gloves)"),
            (OfflineItemCodec.SlotBoots, "Chân (Boots)"),
            (OfflineItemCodec.SlotWings, "Cánh / Áo choàng"),
            (OfflineItemCodec.SlotPet, "Pet / Thú cưỡi"),
            (OfflineItemCodec.SlotPendant, "Dây chuyền (Pendant)"),
            (OfflineItemCodec.SlotRingLeft, "Nhẫn trái"),
            (OfflineItemCodec.SlotRingRight, "Nhẫn phải")
        };

        public static readonly CharacterClassNumber[] AllClasses =
        {
            CharacterClassNumber.DarkWizard,
            CharacterClassNumber.SoulMaster,
            CharacterClassNumber.GrandMaster,
            CharacterClassNumber.DarkKnight,
            CharacterClassNumber.BladeKnight,
            CharacterClassNumber.BladeMaster,
            CharacterClassNumber.FairyElf,
            CharacterClassNumber.MuseElf,
            CharacterClassNumber.HighElf,
            CharacterClassNumber.MagicGladiator,
            CharacterClassNumber.DuelMaster,
            CharacterClassNumber.DarkLord,
            CharacterClassNumber.LordEmperor,
            CharacterClassNumber.Summoner,
            CharacterClassNumber.BloodySummoner,
            CharacterClassNumber.DimensionMaster,
            CharacterClassNumber.RageFighter,
            CharacterClassNumber.FistMaster
        };

        public static string GetEquipSlotLabel(byte slot)
        {
            for (int i = 0; i < EquipSlots.Length; i++)
            {
                if (EquipSlots[i].Slot == slot)
                    return EquipSlots[i].Label;
            }
            return $"Slot {slot}";
        }

        public static IReadOnlyList<AdminItemCatalogEntry> SearchItems(
            byte? groupFilter = null,
            string? query = null,
            IAdminNameLocalizer? localizer = null,
            int maxResults = 200)
        {
            IEnumerable<Controls.UI.Game.Inventory.ItemDefinition> source;
            try
            {
                source = groupFilter.HasValue && groupFilter.Value <= 15
                    ? ItemDatabase.GetItemDefinitions(groupFilter.Value)
                    : ItemDatabase.GetAllDefinitions();
            }
            catch
            {
                return Array.Empty<AdminItemCatalogEntry>();
            }

            string q = query?.Trim() ?? string.Empty;
            var results = new List<AdminItemCatalogEntry>(Math.Min(maxResults, 64));

            foreach (var def in source)
            {
                if (def == null || string.IsNullOrWhiteSpace(def.Name))
                    continue;

                byte group = (byte)Math.Clamp(def.Group, 0, 15);
                short number = (short)def.Id;
                string name = localizer?.GetItemName(group, number, def.Name) ?? def.Name;

                if (q.Length > 0)
                {
                    bool matches = name.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || def.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || $"{group},{number}".Contains(q, StringComparison.OrdinalIgnoreCase)
                        || $"{group} {number}".Contains(q, StringComparison.OrdinalIgnoreCase);
                    if (!matches)
                        continue;
                }

                byte defaultDur = (byte)Math.Clamp(group == 5 && def.MagicDurability > 0 ? def.MagicDurability : def.BaseDurability, 1, 255);
                results.Add(new AdminItemCatalogEntry(
                    group,
                    number,
                    name,
                    Math.Max(1, def.Width),
                    Math.Max(1, def.Height),
                    defaultDur,
                    ItemDatabase.IsWingItem(group, number)));
            }

            results.Sort((a, b) =>
            {
                int g = a.Group.CompareTo(b.Group);
                return g != 0 ? g : a.Number.CompareTo(b.Number);
            });

            if (results.Count > maxResults)
                return results.GetRange(0, maxResults);
            return results;
        }

        public static IReadOnlyList<AdminSkillCatalogEntry> SearchSkills(
            string? query = null,
            IAdminNameLocalizer? localizer = null,
            int maxResults = 200)
        {
            var all = SkillDatabase.GetAllSkills();
            if (all == null || all.Count == 0)
                return Array.Empty<AdminSkillCatalogEntry>();

            string q = query?.Trim() ?? string.Empty;
            var results = new List<AdminSkillCatalogEntry>();
            foreach (var kv in all)
            {
                if (kv.Key <= 0 || kv.Key > ushort.MaxValue || kv.Value == null)
                    continue;
                string rawName = kv.Value.Name ?? string.Empty;
                if (string.IsNullOrWhiteSpace(rawName))
                    continue;

                ushort id = (ushort)kv.Key;
                string name = localizer?.GetSkillName(id, rawName) ?? rawName;
                if (q.Length > 0 &&
                    !name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !rawName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !id.ToString().Contains(q, StringComparison.Ordinal))
                {
                    continue;
                }

                results.Add(new AdminSkillCatalogEntry(id, name, kv.Value.RequiredLevel));
            }

            results.Sort((a, b) => a.SkillId.CompareTo(b.SkillId));
            if (results.Count > maxResults)
                return results.GetRange(0, maxResults);
            return results;
        }

        public static IReadOnlyList<AdminMapCatalogEntry> GetMaps(IAdminNameLocalizer? localizer = null)
        {
            var maps = MapDatabase.GetAllMaps();
            var list = new List<AdminMapCatalogEntry>(maps.Count);
            foreach (var kv in maps)
            {
                var (dx, dy) = GetDefaultSpawn(kv.Key);
                string name = localizer?.GetMapName(kv.Key, kv.Value) ?? kv.Value;
                list.Add(new AdminMapCatalogEntry(kv.Key, name, dx, dy));
            }
            list.Sort((a, b) => a.MapId.CompareTo(b.MapId));
            return list;
        }

        public static (byte X, byte Y) GetDefaultSpawn(ushort mapId) => mapId switch
        {
            0 => (130, 130),  // Lorencia
            1 => (108, 247),  // Dungeon
            2 => (208, 42),   // Devias
            3 => (174, 112),  // Noria
            4 => (207, 77),   // Lost Tower
            6 => (62, 115),   // Arena
            7 => (22, 19),    // Atlans
            8 => (195, 62),   // Tarkan
            10 => (15, 13),   // Icarus
            33 => (82, 9),    // Aida
            37 => (20, 218),  // Kanturu 1
            51 => (51, 216),  // Elbeland
            57 => (222, 211), // Raklion
            _ => (128, 128)
        };

        public static string BuildDataHex(AdminItemSpec spec)
        {
            byte[] bytes = OfflineItemCodec.EncodeExtended(
                spec.Group,
                spec.Number,
                (byte)Math.Clamp((int)spec.Level, 0, 15),
                spec.Durability,
                (byte)Math.Clamp((int)spec.OptionLevel, 0, 7),
                (byte)Math.Clamp((int)spec.OptionType, 0, 15),
                spec.HasLuck,
                spec.HasSkill,
                (byte)(spec.ExcellentFlags & 0x3F),
                (byte)(spec.AncientDiscriminator & 0x0F),
                (byte)(spec.AncientBonusOption & 0x0F),
                spec.HarmonyOption,
                spec.HasGuardian,
                (byte)(spec.SocketBonusOption & 0x0F),
                spec.SocketOptions);
            return OfflineItemCodec.ToHex(bytes);
        }

        public static string FormatItemSummary(AdminItemSpec item, IAdminNameLocalizer? localizer = null)
        {
            string rawName = string.Empty;
            try
            {
                rawName = ItemDatabase.GetItemName(item.Group, item.Number) ?? string.Empty;
            }
            catch
            {
            }

            string name = localizer?.GetItemName(item.Group, item.Number, rawName)
                ?? (string.IsNullOrWhiteSpace(rawName) ? $"Item ({item.Group},{item.Number})" : rawName);

            var tags = new List<string>(5);
            if (item.Level > 0) tags.Add($"+{item.Level}");
            if (item.HasLuck) tags.Add("Luck");
            if (item.HasSkill) tags.Add("Skill");
            if (item.OptionLevel > 0) tags.Add($"+{item.OptionLevel * 4}Opt");
            if ((item.ExcellentFlags & 0x3F) != 0)
                tags.Add(item.ExcellentFlags == 0x3F ? "Full Exc" : "Exc");
            if (item.AncientDiscriminator > 0) tags.Add("Thần");
            if (item.HarmonyOption > 0) tags.Add("Harmony");
            if (item.HasGuardian) tags.Add("380");
            if (item.SocketOptions != null && item.SocketOptions.Length > 0)
                tags.Add($"{item.SocketOptions.Length}sk");

            return tags.Count > 0 ? $"{name} [{string.Join(" ", tags)}]" : name;
        }

        public static AdminItemSpec FromOfflineItem(OfflineItemData src)
        {
            return new AdminItemSpec
            {
                Slot = src.Slot,
                Group = src.Group,
                Number = src.Number,
                Level = src.Level,
                Durability = src.Durability,
                OptionLevel = src.OptionLevel,
                OptionType = src.OptionType,
                HasLuck = src.HasLuck,
                HasSkill = src.HasSkill,
                ExcellentFlags = src.ExcellentFlags,
                AncientDiscriminator = src.AncientDiscriminator,
                AncientBonusOption = src.AncientBonusOption,
                HarmonyOption = src.HarmonyOption,
                HasGuardian = src.HasGuardian,
                SocketBonusOption = src.SocketBonusOption,
                SocketOptions = src.SocketOptions != null ? (byte[])src.SocketOptions.Clone() : null,
                DataHex = src.DataHex ?? string.Empty
            };
        }

        public static OfflineItemData ToOfflineItem(AdminItemSpec src, byte slot)
        {
            var dst = new OfflineItemData
            {
                Slot = slot,
                Group = src.Group,
                Number = src.Number,
                Level = (byte)Math.Clamp((int)src.Level, 0, 15),
                Durability = src.Durability,
                OptionLevel = (byte)Math.Clamp((int)src.OptionLevel, 0, 7),
                OptionType = (byte)Math.Clamp((int)src.OptionType, 0, 15),
                HasLuck = src.HasLuck,
                HasSkill = src.HasSkill,
                ExcellentFlags = (byte)(src.ExcellentFlags & 0x3F),
                AncientDiscriminator = (byte)(src.AncientDiscriminator & 0x0F),
                AncientBonusOption = (byte)(src.AncientBonusOption & 0x0F),
                HarmonyOption = src.HarmonyOption,
                HasGuardian = src.HasGuardian,
                SocketBonusOption = (byte)(src.SocketBonusOption & 0x0F),
                SocketOptions = src.SocketOptions != null ? (byte[])src.SocketOptions.Clone() : null
            };
            OfflineItemCodec.SyncDataHex(dst);
            return dst;
        }

        public static List<AdminItemSpec> BuildClass380Preset(CharacterClassNumber cls, bool fullExc = true)
        {
            var list = new List<AdminItemSpec>(12);
            foreach (var it in OfflineItemCodec.CreateClass380Weapons(cls))
            {
                var spec = FromOfflineItem(it);
                spec.HasLuck = true;
                spec.OptionLevel = 7;
                spec.HasGuardian = true;
                if (fullExc) spec.ExcellentFlags = 0x3F;
                spec.DataHex = BuildDataHex(spec);
                list.Add(spec);
            }
            foreach (var it in OfflineItemCodec.CreateClass380Equipment(cls))
            {
                var spec = FromOfflineItem(it);
                spec.HasLuck = true;
                spec.OptionLevel = 7;
                if (spec.Group is >= 7 and <= 11) spec.HasGuardian = true;
                if (fullExc) spec.ExcellentFlags = 0x3F;
                spec.DataHex = BuildDataHex(spec);
                list.Add(spec);
            }
            return list;
        }

        public static List<AdminItemSpec> BuildJewelPackPreset()
        {
            (byte Group, short Number, byte Dur)[] jewels =
            {
                (14, 13, 1), // Jewel of Bless
                (14, 14, 1), // Jewel of Soul
                (14, 16, 1), // Jewel of Life
                (12, 15, 1), // Jewel of Chaos
                (14, 22, 1), // Jewel of Creation
                (14, 42, 1), // Jewel of Harmony
                (14, 31, 1), // Jewel of Guardian
            };

            var list = new List<AdminItemSpec>(jewels.Length);
            foreach (var j in jewels)
            {
                var spec = new AdminItemSpec { Group = j.Group, Number = j.Number, Durability = j.Dur };
                spec.DataHex = BuildDataHex(spec);
                list.Add(spec);
            }
            return list;
        }
    }
}
