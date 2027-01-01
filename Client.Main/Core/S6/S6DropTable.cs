#nullable enable
using System;

namespace Client.Main.Core.S6
{
    public enum S6DropKind
    {
        None,
        Zen,
        Potion,
        Jewel,
        Equipment
    }

    public readonly struct S6DropResult
    {
        public readonly S6DropKind Kind;
        public readonly uint ZenAmount;
        public readonly byte Group;
        public readonly short Number;
        public readonly byte Level;
        public readonly byte Durability;
        public readonly bool HasLuck;
        public readonly bool HasSkill;
        public readonly byte ExcellentFlags;
        public readonly string DisplayName;

        private S6DropResult(
            S6DropKind kind,
            uint zenAmount = 0,
            byte group = 0,
            short number = 0,
            byte level = 0,
            byte durability = 1,
            bool hasLuck = false,
            bool hasSkill = false,
            byte excellentFlags = 0,
            string displayName = "")
        {
            Kind = kind;
            ZenAmount = zenAmount;
            Group = group;
            Number = number;
            Level = level;
            Durability = durability;
            HasLuck = hasLuck;
            HasSkill = hasSkill;
            ExcellentFlags = excellentFlags;
            DisplayName = displayName;
        }

        public static S6DropResult Nothing => new(S6DropKind.None);

        public static S6DropResult Zen(uint amount) => new(S6DropKind.Zen, zenAmount: amount, displayName: "Zen");

        public static S6DropResult Potion(byte group, short number, byte count, string name)
            => new(S6DropKind.Potion, group: group, number: number, durability: count, displayName: name);

        public static S6DropResult Jewel(byte group, short number, string name)
            => new(S6DropKind.Jewel, group: group, number: number, durability: 1, displayName: name);

        public static S6DropResult Equipment(
            byte group, short number, byte level, bool hasLuck, bool hasSkill, byte excFlags, string name)
            => new(S6DropKind.Equipment, group: group, number: number, level: level, durability: 0,
                hasLuck: hasLuck, hasSkill: hasSkill, excellentFlags: excFlags, displayName: name);
    }

    /// <summary>
    /// Authentic Webzen Season 6 Episode 3 1x drop resolver for Zen, Potions, Jewels, and Equipment.
    /// Zero dependencies on MonoGame, UI, or networking.
    /// </summary>
    public static class S6DropTable
    {
        private static readonly (byte Group, short Number, string Name, ushort MinLevel, ushort MaxLevel)[] EquipmentPool =
        {
            (0, 0, "Kris", 1, 20),
            (0, 1, "Short Sword", 1, 25),
            (0, 2, "Rapier", 6, 32),
            (0, 3, "Katana", 12, 42),
            (0, 4, "Sword of Assassin", 14, 48),
            (0, 5, "Blade", 20, 58),
            (1, 0, "Small Axe", 1, 18),
            (1, 1, "Hand Axe", 4, 24),
            (1, 2, "Double Axe", 10, 36),
            (2, 0, "Mace", 4, 26),
            (2, 1, "Morning Star", 10, 36),
            (4, 0, "Short Bow", 1, 20),
            (4, 1, "Bow", 8, 34),
            (5, 0, "Skull Staff", 4, 30),
            (5, 1, "Angelic Staff", 14, 44),
            (6, 0, "Small Shield", 1, 22),
            (6, 1, "Horn Shield", 6, 34),
            (6, 4, "Buckler", 10, 38),
            (7, 5, "Leather Helm", 1, 25),
            (8, 5, "Leather Armor", 1, 25),
            (9, 5, "Leather Pants", 1, 25),
            (10, 5, "Leather Gloves", 1, 25),
            (11, 5, "Leather Boots", 1, 25),
            (7, 0, "Bronze Helm", 12, 42),
            (8, 0, "Bronze Armor", 12, 42),
            (9, 0, "Bronze Pants", 12, 42),
            (10, 0, "Bronze Gloves", 12, 42),
            (11, 0, "Bronze Boots", 12, 42),
            (7, 2, "Pad Helm", 6, 35),
            (8, 2, "Pad Armor", 6, 35),
            (9, 2, "Pad Pants", 6, 35),
            (10, 2, "Pad Gloves", 6, 35),
            (11, 2, "Pad Boots", 6, 35),
        };

        /// <summary>Computes authentic Webzen S6 Zen drop amount scaled by level, Zen drop bonus %, and server Zen rate.</summary>
        public static uint CalculateZenAmount(int monsterLevel, int zenDropBonusPercent, double zenRate = S6GameRules.ZenRate, Random? rng = null)
        {
            rng ??= Random.Shared;
            int lvl = Math.Max(1, monsterLevel);
            // Webzen S6 baseline: modest Zen proportional to monster level (e.g. Lv6 -> ~42..102 Zen).
            double baseZen = lvl * 7.0 + rng.Next(0, lvl * 10 + 1);
            if (zenDropBonusPercent > 0)
                baseZen *= 1.0 + zenDropBonusPercent / 100.0;
            baseZen *= Math.Max(0.0, zenRate);
            return (uint)Math.Clamp(Math.Floor(baseZen), 1.0, uint.MaxValue);
        }

        public static S6DropResult RollDrop(
            int monsterLevel,
            byte maxItemLevel,
            int zenDropBonusPercent = 0,
            S6RateSettings? ratesOverride = null,
            Random? rng = null)
        {
            rng ??= Random.Shared;
            var rates = ratesOverride ?? S6RateSettings.WebzenDefault;
            int lvl = Math.Max(1, monsterLevel);

            // 1. Rare Jewel roll (scaled by DropRate; authentic 1x rates are out of 10,000 kills).
            double rateScale = Math.Max(0.0, rates.DropRate);
            int jewelRoll = rng.Next(10_000);
            int cursor = 0;

            if (lvl >= S6GameRules.JewelOfChaosMinMonsterLevel)
            {
                cursor += (int)Math.Round(S6GameRules.JewelOfChaosRatePer10k * rateScale);
                if (jewelRoll < cursor)
                    return S6DropResult.Jewel(12, 15, "Jewel of Chaos");
            }

            if (lvl >= S6GameRules.JewelOfBlessMinMonsterLevel)
            {
                cursor += (int)Math.Round(S6GameRules.JewelOfBlessRatePer10k * rateScale);
                if (jewelRoll < cursor)
                    return S6DropResult.Jewel(14, 13, "Jewel of Bless");
            }

            if (lvl >= S6GameRules.JewelOfSoulMinMonsterLevel)
            {
                cursor += (int)Math.Round(S6GameRules.JewelOfSoulRatePer10k * rateScale);
                if (jewelRoll < cursor)
                    return S6DropResult.Jewel(14, 14, "Jewel of Soul");
            }

            if (lvl >= S6GameRules.JewelOfLifeMinMonsterLevel)
            {
                cursor += (int)Math.Round(S6GameRules.JewelOfLifeRatePer10k * rateScale);
                if (jewelRoll < cursor)
                    return S6DropResult.Jewel(14, 16, "Jewel of Life");
            }

            // 2. Standard Webzen ItemDropPer check (default 30% * DropRate).
            int itemDropChance = (int)Math.Clamp(Math.Round(rates.ItemDropPercent * rateScale), 0, 100);
            if (rng.Next(100) < itemDropChance)
            {
                // 55% consumables (potions), 45% equipment.
                if (rng.Next(100) < 55)
                    return RollPotion(lvl, rng);

                return RollEquipment(lvl, maxItemLevel, rates.ExcellentDropDenominator, rng);
            }

            // 3. Otherwise roll Zen drop (default ~70% of remaining kills).
            if (rng.Next(100) < Math.Clamp(rates.ZenDropPercentOfRemaining, 0, 100))
            {
                uint zen = CalculateZenAmount(lvl, zenDropBonusPercent, rates.ZenRate, rng);
                return S6DropResult.Zen(zen);
            }

            return S6DropResult.Nothing;
        }

        private static S6DropResult RollPotion(int monsterLevel, Random rng)
        {
            bool isMana = rng.Next(3) == 0;
            byte stack = (byte)rng.Next(1, 4); // 1..3

            if (isMana)
            {
                if (monsterLevel >= 40)
                    return S6DropResult.Potion(14, 6, stack, "Large Mana Potion");
                if (monsterLevel >= 16)
                    return S6DropResult.Potion(14, 5, stack, "Medium Mana Potion");
                return S6DropResult.Potion(14, 4, stack, "Small Mana Potion");
            }

            if (monsterLevel >= 40)
                return S6DropResult.Potion(14, 3, stack, "Large Healing Potion");
            if (monsterLevel >= 16)
                return S6DropResult.Potion(14, 2, stack, "Medium Healing Potion");
            if (monsterLevel >= 8)
                return S6DropResult.Potion(14, 1, stack, "Small Healing Potion");
            return S6DropResult.Potion(14, 0, stack, "Apple");
        }

        private static S6DropResult RollEquipment(int monsterLevel, byte maxItemLevel, int excDenominator, Random rng)
        {
            int eligibleCount = 0;
            for (int i = 0; i < EquipmentPool.Length; i++)
            {
                if (monsterLevel >= EquipmentPool[i].MinLevel && monsterLevel <= EquipmentPool[i].MaxLevel)
                    eligibleCount++;
            }

            int pickIndex = 0;
            if (eligibleCount > 0)
            {
                int target = rng.Next(eligibleCount);
                int seen = 0;
                for (int i = 0; i < EquipmentPool.Length; i++)
                {
                    if (monsterLevel >= EquipmentPool[i].MinLevel && monsterLevel <= EquipmentPool[i].MaxLevel)
                    {
                        if (seen == target)
                        {
                            pickIndex = i;
                            break;
                        }
                        seen++;
                    }
                }
            }

            var entry = EquipmentPool[pickIndex];
            byte level = maxItemLevel > 0 ? (byte)rng.Next(0, maxItemLevel + 1) : (byte)0;
            bool hasLuck = rng.Next(100) < S6GameRules.EquipmentLuckPercent;
            bool hasSkill = entry.Group <= 5 && rng.Next(100) < S6GameRules.EquipmentSkillPercent;
            byte excFlags = 0;
            if (monsterLevel >= 12 && excDenominator > 0 && rng.Next(excDenominator) == 0)
            {
                excFlags = (byte)(1 << rng.Next(0, 6));
                level = 0; // Webzen excellent drops start at +0.
            }

            return S6DropResult.Equipment(entry.Group, entry.Number, level, hasLuck, hasSkill, excFlags, entry.Name);
        }
    }
}
