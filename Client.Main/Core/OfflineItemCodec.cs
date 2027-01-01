using System;
using Client.Main.Core.Utilities;

namespace Client.Main.Core
{
    public sealed class OfflineItemData
    {
        public byte Slot { get; set; }
        public byte Group { get; set; }
        public short Number { get; set; }
        public byte Level { get; set; }
        public byte Durability { get; set; }
        public byte OptionLevel { get; set; }
        public byte OptionType { get; set; }
        public bool HasLuck { get; set; }
        public bool HasSkill { get; set; }
        public byte ExcellentFlags { get; set; }
        public byte AncientDiscriminator { get; set; }
        public byte AncientBonusOption { get; set; }
        public byte HarmonyOption { get; set; }
        public bool HasGuardian { get; set; }
        public byte SocketBonusOption { get; set; }
        public byte[] SocketOptions { get; set; }
        public string DataHex { get; set; }
    }

    public static class OfflineItemCodec
    {
        public const byte SlotRightHand = 0;
        public const byte SlotLeftHand = 1;
        public const byte SlotHelm = 2;
        public const byte SlotArmor = 3;
        public const byte SlotPants = 4;
        public const byte SlotGloves = 5;
        public const byte SlotBoots = 6;
        public const byte SlotWings = 7;
        public const byte SlotPet = 8;
        public const byte SlotPendant = 9;
        public const byte SlotRingLeft = 10;
        public const byte SlotRingRight = 11;
        public const byte InventoryStartSlot = 12;

        public const byte GroupSwords = 0;
        public const short ItemShortSword = 1;
        public const byte GroupPotions = 14;
        public const short ItemSmallHealingPotion = 1;
        public const short ItemHealingPotion = 2;
        public const short ItemLargeHealingPotion = 3;
        public const short ItemSmallManaPotion = 4;
        public const short ItemManaPotion = 5;
        public const short ItemLargeManaPotion = 6;
        public const short ItemAntidote = 8;
        public const short ItemTownPortalScroll = 10;

        public static byte[] EncodeExtended(
            byte group,
            short number,
            byte level = 0,
            byte durability = 0,
            byte optionLevel = 0,
            byte optionType = 0,
            bool hasLuck = false,
            bool hasSkill = false,
            byte excellentFlags = 0,
            byte ancientDiscriminator = 0,
            byte ancientBonusOption = 0,
            byte harmonyOption = 0,
            bool hasGuardian = false,
            byte socketBonusOption = 0,
            byte[] socketOptions = null)
        {
            var flags = ItemDataParser.ItemOptionFlags.None;
            bool hasOption = optionLevel > 0 || optionType > 0;
            bool hasExcellent = excellentFlags != 0;
            bool hasAncient = ancientDiscriminator != 0 || ancientBonusOption != 0;
            bool hasHarmony = harmonyOption != 0;
            int socketCount = socketOptions != null ? Math.Min(socketOptions.Length, 5) : 0;
            bool hasSockets = socketCount > 0 || socketBonusOption != 0;

            if (hasOption) flags |= ItemDataParser.ItemOptionFlags.HasOption;
            if (hasLuck) flags |= ItemDataParser.ItemOptionFlags.HasLuck;
            if (hasSkill) flags |= ItemDataParser.ItemOptionFlags.HasSkill;
            if (hasExcellent) flags |= ItemDataParser.ItemOptionFlags.HasExcellent;
            if (hasAncient) flags |= ItemDataParser.ItemOptionFlags.HasAncient;
            if (hasHarmony) flags |= ItemDataParser.ItemOptionFlags.HasHarmony;
            if (hasGuardian) flags |= ItemDataParser.ItemOptionFlags.HasGuardian;
            if (hasSockets) flags |= ItemDataParser.ItemOptionFlags.HasSockets;

            int size = ItemDataParser.ExtendedItemMinLength;
            if (hasOption) size++;
            if (hasExcellent) size++;
            if (hasAncient) size++;
            if (hasHarmony) size++;
            if (hasSockets) size += 1 + socketCount;

            var bytes = new byte[size];
            bytes[0] = (byte)(((group & 0x0F) << 4) | ((number >> 8) & 0x0F));
            bytes[1] = (byte)(number & 0xFF);
            bytes[2] = level;
            bytes[3] = durability;
            bytes[4] = (byte)flags;

            int offset = ItemDataParser.ExtendedItemMinLength;
            if (hasOption) bytes[offset++] = (byte)(((optionType & 0x0F) << 4) | (optionLevel & 0x0F));
            if (hasExcellent) bytes[offset++] = excellentFlags;
            if (hasAncient) bytes[offset++] = (byte)(((ancientBonusOption & 0x0F) << 4) | (ancientDiscriminator & 0x0F));
            if (hasHarmony) bytes[offset++] = harmonyOption;
            if (hasSockets)
            {
                bytes[offset++] = (byte)(((socketBonusOption & 0x0F) << 4) | (socketCount & 0x0F));
                for (int i = 0; i < socketCount; i++)
                {
                    bytes[offset++] = socketOptions[i];
                }
            }

            return bytes;
        }

        public static OfflineItemData FromRaw(byte slot, byte[] rawData)
        {
            if (rawData == null || rawData.Length == 0)
            {
                return null;
            }

            var item = new OfflineItemData
            {
                Slot = slot,
                DataHex = ToHex(rawData)
            };

            if (ItemDataParser.TryParseExtendedItemData(rawData, out var ext) && ext.Length <= rawData.Length)
            {
                item.Group = ext.Group;
                item.Number = ext.Number;
                item.Level = ext.Level;
                item.Durability = ext.Durability;
                item.OptionLevel = ext.OptionLevel;
                item.OptionType = ext.OptionType;
                item.HasLuck = ext.HasLuck;
                item.HasSkill = ext.HasSkill;
                item.ExcellentFlags = ext.ExcellentFlags;
                item.AncientDiscriminator = ext.AncientDiscriminator;
                item.AncientBonusOption = ext.AncientBonusOption;
                item.HarmonyOption = ext.HarmonyOption;
                item.HasGuardian = ext.HasGuardian;
                item.SocketBonusOption = ext.SocketBonusOption;

                if (ext.HasSockets && ext.SocketCount > 0)
                {
                    int socketsStart = ext.Length - ext.SocketCount;
                    if (socketsStart >= ItemDataParser.ExtendedItemMinLength && socketsStart + ext.SocketCount <= rawData.Length)
                    {
                        var sockets = new byte[ext.SocketCount];
                        Array.Copy(rawData, socketsStart, sockets, 0, ext.SocketCount);
                        item.SocketOptions = sockets;
                    }
                }
            }
            else if (ItemDataParser.TryGetGroupAndNumber(rawData, out byte group, out short number))
            {
                var details = ItemDatabase.ParseItemDetails(rawData);
                item.Group = group;
                item.Number = number;
                item.Level = (byte)Math.Clamp(details.Level, 0, 15);
                item.Durability = details.Durability;
                item.OptionLevel = (byte)Math.Clamp(details.OptionLevel, 0, 15);
                item.OptionType = details.OptionType;
                item.HasLuck = details.HasLuck;
                item.HasSkill = details.HasSkill;
                item.ExcellentFlags = (byte)(details.ExcellentFlags & 0x3F);
            }

            return item;
        }

        public static void SyncDataHex(OfflineItemData item)
        {
            if (item == null)
                return;

            var bytes = EncodeExtended(
                item.Group,
                item.Number,
                item.Level,
                item.Durability,
                item.OptionLevel,
                item.OptionType,
                item.HasLuck,
                item.HasSkill,
                item.ExcellentFlags,
                item.AncientDiscriminator,
                item.AncientBonusOption,
                item.HarmonyOption,
                item.HasGuardian,
                item.SocketBonusOption,
                item.SocketOptions);
            item.DataHex = ToHex(bytes);
        }

        public static byte[] ToRaw(OfflineItemData item)
        {
            if (item == null)
            {
                return Array.Empty<byte>();
            }

            if (!string.IsNullOrWhiteSpace(item.DataHex) && TryFromHex(item.DataHex, out var raw) && raw.Length >= ItemDataParser.ExtendedItemMinLength)
            {
                var details = ItemDatabase.ParseItemDetails(raw);
                bool matchesStructured =
                    details.Level == item.Level &&
                    details.Durability == item.Durability &&
                    details.OptionLevel == item.OptionLevel &&
                    details.HasLuck == item.HasLuck &&
                    details.HasSkill == item.HasSkill &&
                    (details.ExcellentFlags & 0x3F) == (item.ExcellentFlags & 0x3F);
                if (matchesStructured)
                    return raw;
            }

            return EncodeExtended(
                item.Group,
                item.Number,
                item.Level,
                item.Durability,
                item.OptionLevel,
                item.OptionType,
                item.HasLuck,
                item.HasSkill,
                item.ExcellentFlags,
                item.AncientDiscriminator,
                item.AncientBonusOption,
                item.HarmonyOption,
                item.HasGuardian,
                item.SocketBonusOption,
                item.SocketOptions);
        }

        public static OfflineItemData CreateItem(
            byte slot,
            byte group,
            short number,
            byte level = 0,
            byte durability = 1,
            byte optionLevel = 0,
            bool hasLuck = false,
            bool hasSkill = false,
            byte excellentFlags = 0)
        {
            var bytes = EncodeExtended(
                group: group,
                number: number,
                level: level,
                durability: durability,
                optionLevel: optionLevel,
                hasLuck: hasLuck,
                hasSkill: hasSkill,
                excellentFlags: excellentFlags);

            return new OfflineItemData
            {
                Slot = slot,
                Group = group,
                Number = number,
                Level = level,
                Durability = durability,
                OptionLevel = optionLevel,
                HasLuck = hasLuck,
                HasSkill = hasSkill,
                ExcellentFlags = excellentFlags,
                DataHex = ToHex(bytes)
            };
        }

        public static OfflineItemData CreateShortSword(byte slot = SlotRightHand)
            => CreateItem(slot, GroupSwords, ItemShortSword, level: 0, durability: 22);

        public static OfflineItemData CreateHealingPotion(byte slot, byte count = 3)
            => CreateItem(slot, GroupPotions, ItemHealingPotion, level: 0, durability: count);

        public static OfflineItemData CreateManaPotion(byte slot, byte count = 3)
            => CreateItem(slot, GroupPotions, ItemManaPotion, level: 0, durability: count);

        public static OfflineItemData CreateAntidote(byte slot, byte count = 3)
            => CreateItem(slot, GroupPotions, ItemAntidote, level: 0, durability: count);

        public static OfflineItemData CreateTownPortalScroll(byte slot, byte count = 3)
            => CreateItem(slot, GroupPotions, ItemTownPortalScroll, level: 0, durability: count);

        /// <summary>
        /// Builds a +15 Level 380 armor set matching the given class (using exact S6 item.bmd indices
        /// and durabilities), plus its matching +15 Level 3 wing/cape, 2 rings, and 1 pendant.
        /// Magic Gladiator omits Helm (Volcano has no helm) and Rage Fighter omits Gloves (Phoenix Soul has no gloves).
        /// </summary>
        public static System.Collections.Generic.List<OfflineItemData> CreateClass380Equipment(
            MUnique.OpenMU.Network.Packets.CharacterClassNumber characterClass)
        {
            const byte gearLevel = 15;
            const byte groupHelm = 7;
            const byte groupArmor = 8;
            const byte groupPants = 9;
            const byte groupGloves = 10;
            const byte groupBoots = 11;
            const byte groupWings = 12;
            const byte groupAccessory = 13;

            var (setIndex, setDur, hasHelm, hasGloves, wingIndex) = characterClass switch
            {
                MUnique.OpenMU.Network.Packets.CharacterClassNumber.DarkWizard
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.SoulMaster
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.GrandMaster
                    => ((short)30, (byte)86, true, true, (short)37),   // Venom Mist + Wings of Eternal

                MUnique.OpenMU.Network.Packets.CharacterClassNumber.FairyElf
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.MuseElf
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.HighElf
                    => ((short)31, (byte)86, true, true, (short)38),   // Sylphid Ray + Wings of Illusion

                MUnique.OpenMU.Network.Packets.CharacterClassNumber.MagicGladiator
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.DuelMaster
                    => ((short)32, (byte)95, false, true, (short)39),  // Volcano (no helm) + Wings of Ruin

                MUnique.OpenMU.Network.Packets.CharacterClassNumber.DarkLord
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.LordEmperor
                    => ((short)33, (byte)82, true, true, (short)40),   // Sunlight + Cape of Emperor

                MUnique.OpenMU.Network.Packets.CharacterClassNumber.Summoner
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.BloodySummoner
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.DimensionMaster
                    => ((short)43, (byte)75, true, true, (short)43),   // Storm Blitz + Wings of Dimension

                MUnique.OpenMU.Network.Packets.CharacterClassNumber.RageFighter
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.FistMaster
                    => ((short)73, (byte)88, true, false, (short)50),  // Phoenix Soul (no gloves) + Cape of Overrule

                _ => ((short)29, (byte)90, true, true, (short)36),     // Dragon Knight + Wings of Storm (DK/BK/BM)
            };

            var items = new System.Collections.Generic.List<OfflineItemData>(9);
            if (hasHelm)
                items.Add(CreateItem(SlotHelm, groupHelm, setIndex, level: gearLevel, durability: setDur));
            items.Add(CreateItem(SlotArmor, groupArmor, setIndex, level: gearLevel, durability: setDur));
            items.Add(CreateItem(SlotPants, groupPants, setIndex, level: gearLevel, durability: setDur));
            if (hasGloves)
                items.Add(CreateItem(SlotGloves, groupGloves, setIndex, level: gearLevel, durability: setDur));
            items.Add(CreateItem(SlotBoots, groupBoots, setIndex, level: gearLevel, durability: setDur));
            items.Add(CreateItem(SlotWings, groupWings, wingIndex, level: gearLevel, durability: 220));
            items.Add(CreateItem(SlotPendant, groupAccessory, 12, level: gearLevel, durability: 50));  // Pendant of Lightning
            items.Add(CreateItem(SlotRingLeft, groupAccessory, 8, level: gearLevel, durability: 50));  // Ring of Ice
            items.Add(CreateItem(SlotRingRight, groupAccessory, 9, level: gearLevel, durability: 50)); // Ring of Poison
            return items;
        }

        /// <summary>
        /// Promotes any character class to its completed 3rd-class evolution (3rd quest completed).
        /// </summary>
        public static MUnique.OpenMU.Network.Packets.CharacterClassNumber PromoteToThirdClass(
            MUnique.OpenMU.Network.Packets.CharacterClassNumber characterClass) => characterClass switch
        {
            MUnique.OpenMU.Network.Packets.CharacterClassNumber.DarkWizard
                or MUnique.OpenMU.Network.Packets.CharacterClassNumber.SoulMaster
                or MUnique.OpenMU.Network.Packets.CharacterClassNumber.GrandMaster
                => MUnique.OpenMU.Network.Packets.CharacterClassNumber.GrandMaster,

            MUnique.OpenMU.Network.Packets.CharacterClassNumber.FairyElf
                or MUnique.OpenMU.Network.Packets.CharacterClassNumber.MuseElf
                or MUnique.OpenMU.Network.Packets.CharacterClassNumber.HighElf
                => MUnique.OpenMU.Network.Packets.CharacterClassNumber.HighElf,

            MUnique.OpenMU.Network.Packets.CharacterClassNumber.MagicGladiator
                or MUnique.OpenMU.Network.Packets.CharacterClassNumber.DuelMaster
                => MUnique.OpenMU.Network.Packets.CharacterClassNumber.DuelMaster,

            MUnique.OpenMU.Network.Packets.CharacterClassNumber.DarkLord
                or MUnique.OpenMU.Network.Packets.CharacterClassNumber.LordEmperor
                => MUnique.OpenMU.Network.Packets.CharacterClassNumber.LordEmperor,

            MUnique.OpenMU.Network.Packets.CharacterClassNumber.Summoner
                or MUnique.OpenMU.Network.Packets.CharacterClassNumber.BloodySummoner
                or MUnique.OpenMU.Network.Packets.CharacterClassNumber.DimensionMaster
                => MUnique.OpenMU.Network.Packets.CharacterClassNumber.DimensionMaster,

            MUnique.OpenMU.Network.Packets.CharacterClassNumber.RageFighter
                or MUnique.OpenMU.Network.Packets.CharacterClassNumber.FistMaster
                => MUnique.OpenMU.Network.Packets.CharacterClassNumber.FistMaster,

            _ => MUnique.OpenMU.Network.Packets.CharacterClassNumber.BladeMaster,
        };

        /// <summary>
        /// Builds two +15 Level 380 weapons matching the given class (or one for bow/scepter classes)
        /// using exact S6 item.bmd indices, durabilities, and weapon skill flags.
        /// </summary>
        public static System.Collections.Generic.List<OfflineItemData> CreateClass380Weapons(
            MUnique.OpenMU.Network.Packets.CharacterClassNumber characterClass)
        {
            const byte weaponLevel = 15;
            var (group, number, dur, hasSkill, dualWield) = characterClass switch
            {
                MUnique.OpenMU.Network.Packets.CharacterClassNumber.DarkWizard
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.SoulMaster
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.GrandMaster
                    => ((byte)5, (short)12, (byte)100, false, true),  // Grand Viper Staff (MagicDur=100)

                MUnique.OpenMU.Network.Packets.CharacterClassNumber.FairyElf
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.MuseElf
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.HighElf
                    => ((byte)4, (short)21, (byte)93, true, false),   // Sylph Wind Bow

                MUnique.OpenMU.Network.Packets.CharacterClassNumber.MagicGladiator
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.DuelMaster
                    => ((byte)0, (short)28, (byte)90, true, true),    // Rune Bastard Sword (1H)

                MUnique.OpenMU.Network.Packets.CharacterClassNumber.DarkLord
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.LordEmperor
                    => ((byte)2, (short)14, (byte)95, true, false),   // Soleil Scepter

                MUnique.OpenMU.Network.Packets.CharacterClassNumber.Summoner
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.BloodySummoner
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.DimensionMaster
                    => ((byte)5, (short)19, (byte)95, false, true),   // Storm Blitz Stick (MagicDur=95)

                MUnique.OpenMU.Network.Packets.CharacterClassNumber.RageFighter
                    or MUnique.OpenMU.Network.Packets.CharacterClassNumber.FistMaster
                    => ((byte)0, (short)35, (byte)98, true, true),    // Phoenix Soul Star (1H)

                _ => ((byte)0, (short)22, (byte)95, true, true),      // Bone Blade (1H, DK/BK/BM)
            };

            var weapons = new System.Collections.Generic.List<OfflineItemData>(2)
            {
                CreateItem(SlotRightHand, group, number, level: weaponLevel, durability: dur, hasSkill: hasSkill)
            };
            if (dualWield)
                weapons.Add(CreateItem(SlotLeftHand, group, number, level: weaponLevel, durability: dur, hasSkill: hasSkill));
            return weapons;
        }

        public static string ToHex(ReadOnlySpan<byte> data) => Convert.ToHexString(data);

        public static bool TryFromHex(string hex, out byte[] bytes)
        {
            bytes = Array.Empty<byte>();
            if (string.IsNullOrWhiteSpace(hex))
            {
                return false;
            }

            try
            {
                bytes = Convert.FromHexString(hex.Trim());
                return bytes.Length > 0;
            }
            catch (FormatException)
            {
                bytes = Array.Empty<byte>();
                return false;
            }
        }
    }
}
