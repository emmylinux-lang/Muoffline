#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core.Client;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Core.Utilities
{
    public readonly struct CharacterBaseStats
    {
        public readonly ushort Strength;
        public readonly ushort Agility;
        public readonly ushort Vitality;
        public readonly ushort Energy;
        public readonly ushort Leadership;

        public CharacterBaseStats(ushort strength, ushort agility, ushort vitality, ushort energy, ushort leadership)
        {
            Strength = strength;
            Agility = agility;
            Vitality = vitality;
            Energy = energy;
            Leadership = leadership;
        }

        public ushort Get(CharacterStatAttribute attribute) => attribute switch
        {
            CharacterStatAttribute.Strength => Strength,
            CharacterStatAttribute.Agility => Agility,
            CharacterStatAttribute.Vitality => Vitality,
            CharacterStatAttribute.Energy => Energy,
            CharacterStatAttribute.Leadership => Leadership,
            _ => Strength
        };
    }

    public readonly struct DerivedCharacterStats
    {
        public readonly uint MaxHealth;
        public readonly uint MaxMana;
        public readonly uint MaxShield;
        public readonly uint MaxAbility;
        public readonly ushort AttackSpeed;
        public readonly ushort MagicSpeed;
        public readonly int Defense;
        public readonly int PhysicalMinDamage;
        public readonly int PhysicalMaxDamage;
        public readonly int MagicalMinDamage;
        public readonly int MagicalMaxDamage;
        public readonly int PvMAttackRate;
        public readonly int PvMDefenseRate;
        public readonly int PvPAttackRate;
        public readonly int PvPDefenseRate;

        public DerivedCharacterStats(
            uint maxHealth,
            uint maxMana,
            uint maxShield,
            uint maxAbility,
            ushort attackSpeed,
            ushort magicSpeed,
            int defense,
            int physicalMinDamage,
            int physicalMaxDamage,
            int magicalMinDamage,
            int magicalMaxDamage,
            int pvmAttackRate,
            int pvmDefenseRate,
            int pvpAttackRate,
            int pvpDefenseRate)
        {
            MaxHealth = maxHealth;
            MaxMana = maxMana;
            MaxShield = maxShield;
            MaxAbility = maxAbility;
            AttackSpeed = attackSpeed;
            MagicSpeed = magicSpeed;
            Defense = defense;
            PhysicalMinDamage = physicalMinDamage;
            PhysicalMaxDamage = physicalMaxDamage;
            MagicalMinDamage = magicalMinDamage;
            MagicalMaxDamage = magicalMaxDamage;
            PvMAttackRate = pvmAttackRate;
            PvMDefenseRate = pvmDefenseRate;
            PvPAttackRate = pvpAttackRate;
            PvPDefenseRate = pvpDefenseRate;
        }
    }

    /// <summary>
    /// Single source of truth for MU Season 6 character stat formulas (OpenMU compatible).
    /// Pure calculation methods accept primitive values so they can be unit tested directly without runtime state.
    /// </summary>
    public static class CharacterStatCalculator
    {
        public const ushort MaxStatValue = ushort.MaxValue;

        public static bool IsDarkLordFamily(CharacterClassNumber cls)
            => cls == CharacterClassNumber.DarkLord || cls == CharacterClassNumber.LordEmperor;

        public static CharacterBaseStats GetBaseStats(CharacterClassNumber cls) => cls switch
        {
            CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                new CharacterBaseStats(18, 18, 15, 30, 0),
            CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                new CharacterBaseStats(28, 20, 25, 10, 0),
            CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                new CharacterBaseStats(22, 25, 20, 15, 0),
            CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                new CharacterBaseStats(26, 26, 26, 26, 0),
            CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                new CharacterBaseStats(26, 20, 20, 15, 25),
            CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                new CharacterBaseStats(21, 21, 18, 23, 0),
            CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                new CharacterBaseStats(32, 27, 25, 20, 0),
            _ => new CharacterBaseStats(28, 20, 25, 10, 0)
        };

        public static ushort GetBaseStat(CharacterClassNumber cls, CharacterStatAttribute attribute)
            => GetBaseStats(cls).Get(attribute);

        public static ushort GetBaseStat(CharacterClassNumber cls, int statIndex) => statIndex switch
        {
            0 => GetBaseStats(cls).Strength,
            1 => GetBaseStats(cls).Agility,
            2 => GetBaseStats(cls).Vitality,
            3 => GetBaseStats(cls).Energy,
            4 => GetBaseStats(cls).Leadership,
            _ => 0
        };

        public static uint CalculateMaxHealth(CharacterClassNumber cls, ushort level, ushort totalVit)
        {
            int lv = Math.Max(1, (int)level) - 1;
            var b = GetBaseStats(cls);
            int vitDelta = totalVit - b.Vitality;

            double hp = cls switch
            {
                CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                    110.0 + lv * 2.0 + vitDelta * 3.0,
                CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                    60.0 + lv * 1.0 + vitDelta * 2.0,
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                    80.0 + lv * 1.0 + vitDelta * 2.0,
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                    110.0 + lv * 1.0 + vitDelta * 2.0,
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                    90.0 + lv * 1.5 + vitDelta * 2.0,
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                    70.0 + lv * 1.0 + vitDelta * 2.0,
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                    100.0 + lv * 1.3 + vitDelta * 2.0,
                _ => 110.0 + lv * 2.0 + vitDelta * 3.0
            };

            return (uint)Math.Max(1, (int)Math.Floor(hp));
        }

        public static uint CalculateMaxMana(CharacterClassNumber cls, ushort level, ushort totalEne)
        {
            int lv = Math.Max(1, (int)level) - 1;
            var b = GetBaseStats(cls);
            int eneDelta = totalEne - b.Energy;

            double mp = cls switch
            {
                CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                    20.0 + lv / 2.0 + eneDelta * 1.0,
                CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                    60.0 + lv * 2.0 + eneDelta * 2.0,
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                    30.0 + lv * 1.5 + eneDelta * 1.5,
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                    60.0 + lv * 1.0 + eneDelta * 2.0,
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                    40.0 + lv * 1.0 + eneDelta * 1.5,
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                    40.0 + lv * 1.5 + eneDelta * 1.5,
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                    40.0 + lv * 1.0 + eneDelta * 1.3,
                _ => 20.0 + lv / 2.0 + eneDelta * 1.0
            };

            return (uint)Math.Max(1, (int)Math.Floor(mp));
        }

        public static uint CalculateMaxAbility(CharacterClassNumber cls, ushort str, ushort agi, ushort vit, ushort ene, ushort cmd = 0)
        {
            double ag = cls switch
            {
                CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                    str * 0.15 + agi * 0.2 + vit * 0.3 + ene * 1.0,
                CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                    str * 0.2 + agi * 0.4 + vit * 0.3 + ene * 0.2,
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                    str * 0.3 + agi * 0.2 + vit * 0.3 + ene * 0.2,
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                    str * 0.2 + agi * 0.25 + vit * 0.3 + ene * 0.15,
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                    str * 0.3 + agi * 0.2 + vit * 0.1 + ene * 0.15 + cmd * 0.3,
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                    str * 0.2 + agi * 0.25 + vit * 0.3 + ene * 0.15,
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                    str * 0.15 + agi * 0.2 + vit * 0.3 + ene * 1.0,
                _ => str * 0.15 + agi * 0.2 + vit * 0.3 + ene * 1.0
            };

            return (uint)Math.Max(1, (int)Math.Floor(ag));
        }

        /// <summary>
        /// Standard MU Season 6 Max SD formula: (TotalStats * 1.2) + (Level^2 / 30) + (Defense / 2).
        /// </summary>
        public static uint CalculateMaxShield(ushort level, ushort str, ushort agi, ushort vit, ushort ene, ushort cmd, int defense)
        {
            double totalStats = (double)str + agi + vit + ene + cmd;
            double lv = Math.Max(1, (int)level);
            double sd = totalStats * 1.2 + (lv * lv) / 30.0 + Math.Max(0, defense) / 2.0;
            return (uint)Math.Max(1, (int)Math.Floor(sd));
        }

        public static ushort CalculateBaseAttackSpeed(CharacterClassNumber cls, ushort totalAgi)
        {
            int baseSpeed = cls switch
            {
                CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                    totalAgi / 15,
                CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                    totalAgi / 10,
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                    totalAgi / 50,
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                    totalAgi / 15,
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                    totalAgi / 10,
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                    totalAgi / 20,
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                    totalAgi / 9,
                _ => 0
            };

            return (ushort)Math.Max(0, baseSpeed);
        }

        public static ushort CalculateAttackSpeed(CharacterClassNumber cls, ushort totalAgi, int equipmentBonus)
            => (ushort)Math.Clamp(CalculateBaseAttackSpeed(cls, totalAgi) + Math.Max(0, equipmentBonus), 0, ushort.MaxValue);

        public static ushort CalculateMagicSpeed(CharacterClassNumber cls, ushort totalAgi, int equipmentBonus)
            => CalculateAttackSpeed(cls, totalAgi, equipmentBonus);

        public static (int min, int max) CalculateBasePhysicalDamage(CharacterClassNumber cls, ushort str, ushort agi, ushort vit, ushort ene)
            => cls switch
            {
                CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                    (str / 6, str / 4),
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                    ((str + agi * 2) / 14, (str + agi * 2) / 8),
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                    ((str * 2 + ene) / 12, (str * 2 + ene) / 8),
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                    ((str * 2 + ene) / 14, (str * 2 + ene) / 10),
                CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                    (str / 6 + vit / 10, str / 4 + vit / 8),
                _ => (0, 0)
            };

        public static (int min, int max) CalculateBaseMagicalDamage(CharacterClassNumber cls, ushort ene)
            => cls switch
            {
                CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                    (ene / 9, ene / 4),
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                    (ene / 9, ene / 4),
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                    (ene / 5, ene / 2),
                _ => (0, 0)
            };

        public static int CalculateBaseDefense(CharacterClassNumber cls, ushort totalAgi) => cls switch
        {
            CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                totalAgi / 3,
            CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                totalAgi / 4,
            CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                totalAgi / 10,
            CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                totalAgi / 5,
            CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                totalAgi / 7,
            CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                totalAgi / 4,
            CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                totalAgi / 7,
            _ => 0
        };

        public static int CalculatePvMAttackRate(CharacterClassNumber cls, ushort level, ushort str, ushort agi, ushort cmd) => cls switch
        {
            CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                (int)((level * 2 + agi) * 2.5f + str / 6 + cmd / 10),
            CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                (int)(level * 3 + agi * 1.25f + str / 6),
            _ => (int)(level * 5 + agi * 1.5f + str / 4)
        };

        public static int CalculatePvMDefenseRate(CharacterClassNumber cls, ushort totalAgi) => cls switch
        {
            CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                totalAgi / 4,
            CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                totalAgi / 7,
            CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                totalAgi / 10,
            _ => totalAgi / 3
        };

        public static int CalculatePvPAttackRate(CharacterClassNumber cls, ushort level, ushort totalAgi) => cls switch
        {
            CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                level * 3 + (int)(totalAgi * 4.5f),
            CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                level * 3 + totalAgi * 4,
            CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                (int)(level * 3 + totalAgi * 0.6f),
            CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                (int)(level * 3 + totalAgi * 3.5f),
            CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                level * 3 + totalAgi * 4,
            CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                (int)(level * 3 + totalAgi * 3.5f),
            CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                (int)(level * 2.6f + totalAgi * 3.6f),
            _ => 0
        };

        public static int CalculatePvPDefenseRate(CharacterClassNumber cls, ushort level, ushort totalAgi) => cls switch
        {
            CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster =>
                level * 2 + totalAgi / 2,
            CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster =>
                level * 2 + totalAgi / 4,
            CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf =>
                level * 2 + totalAgi / 10,
            CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster =>
                level * 2 + totalAgi / 4,
            CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor =>
                level * 2 + totalAgi / 2,
            CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster =>
                level * 2 + totalAgi / 2,
            CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster =>
                (int)(level * 1.5f + totalAgi / 5),
            _ => 0
        };

        public readonly struct EquipmentBonusSummary
        {
            public readonly int PhysicalMin;
            public readonly int PhysicalMax;
            public readonly int MagicBonus;
            public readonly int Defense;
            public readonly int DefenseRate;
            public readonly int DefenseRatePercent;
            public readonly int AttackSpeed;
            public readonly int LuckCount;
            public readonly int CritRate;
            public readonly int ExcDmgPercent;
            public readonly int ExcDmgRatePercent;
            public readonly int LifeOnKillCount;
            public readonly int ManaOnKillCount;
            public readonly int ZenDropBonusPercent;
            public readonly int PrimaryWeaponSkillId;
            public readonly int SecondaryWeaponSkillId;
            public readonly bool HasBrokenEquipped;

            public EquipmentBonusSummary(
                int physicalMin,
                int physicalMax,
                int magicBonus,
                int defense,
                int defenseRate,
                int defenseRatePercent,
                int attackSpeed,
                int luckCount,
                int excDmgPercent,
                int excDmgRatePercent,
                int lifeOnKillCount,
                int manaOnKillCount,
                int zenDropBonusPercent,
                int primaryWeaponSkillId,
                int secondaryWeaponSkillId,
                bool hasBrokenEquipped)
            {
                PhysicalMin = physicalMin;
                PhysicalMax = physicalMax;
                MagicBonus = magicBonus;
                Defense = defense;
                DefenseRate = defenseRate;
                DefenseRatePercent = defenseRatePercent;
                AttackSpeed = attackSpeed;
                LuckCount = luckCount;
                CritRate = Math.Min(100, luckCount * 5); // Standard MU Luck: +5% crit per item
                ExcDmgPercent = excDmgPercent;
                ExcDmgRatePercent = excDmgRatePercent;
                LifeOnKillCount = lifeOnKillCount;
                ManaOnKillCount = manaOnKillCount;
                ZenDropBonusPercent = zenDropBonusPercent;
                PrimaryWeaponSkillId = primaryWeaponSkillId;
                SecondaryWeaponSkillId = secondaryWeaponSkillId;
                HasBrokenEquipped = hasBrokenEquipped;
            }
        }

        // Excellent flag bits matching ItemDatabase.ParseExcellentOptions
        private const byte ExcManaOnKillBit = 0b0000_0001; // MP/8
        private const byte ExcLifeOnKillBit = 0b0000_0010; // HP/8
        private const byte ExcDmgPercentBit = 0b0000_0100; // Dmg% (+2% weapon)
        private const byte ExcSpeedBit = 0b0000_1000;      // Speed (+7)
        private const byte ExcRateBit = 0b0001_0000;       // Rate (+10% exc dmg / +10% def rate)
        private const byte ExcZenBit = 0b0010_0000;        // Zen (+30%)
        private const int ExcSpeedBonusPerItem = 7;

        private const byte WizardRingGroup = 13;
        private const short WizardRingId = 20;
        private const int WizardRingSpeedBonus = 10;

        /// <summary>
        /// Standard MU item level damage/defense bonus table (+3 per level up to +9, accelerating at +10..+15).
        /// </summary>
        public static int CalculateItemLevelBonus(int itemLevel)
        {
            int lvl = Math.Clamp(itemLevel, 0, 15);
            if (lvl <= 9)
                return lvl * 3;

            int bonus = 27; // +9
            for (int i = 10; i <= lvl; i++)
            {
                bonus += i - 6; // +10->+4, +11->+5, ..., +15->+9
            }
            return bonus;
        }

        /// <summary>
        /// Returns false when an item has base durability &gt; 0 and current durability has reached 0 (broken).
        /// Broken items grant no stat bonuses until repaired.
        /// </summary>
        public static bool IsItemActive(ItemDefinition? def, int durability)
        {
            if (def == null)
                return false;

            int baseMaxDur = def.Group == 5 ? def.MagicDurability : def.BaseDurability;
            return baseMaxDur <= 0 || durability > 0;
        }

        /// <summary>
        /// Calculates weapon physical damage including upgrade level (+N), Excellent bonus, and Additional Option (+4 per level).
        /// </summary>
        public static (int min, int max) CalculateEquipmentDamageBonus(
            int baseMin,
            int baseMax,
            int level,
            int optionLevel = 0,
            bool isExcellent = false,
            int dropLevel = 0)
        {
            if (baseMin <= 0 && baseMax <= 0)
                return (0, 0);

            int lvlBonus = CalculateItemLevelBonus(level);
            int excBonus = isExcellent && dropLevel > 0 ? baseMin * 25 / dropLevel + 5 : 0;
            int optBonus = Math.Max(0, optionLevel) * 4;

            int dmgMin = baseMin > 0 ? baseMin + excBonus + lvlBonus + optBonus : 0;
            int dmgMax = baseMax > 0 ? baseMax + excBonus + lvlBonus + optBonus : 0;
            return (dmgMin, dmgMax);
        }

        /// <summary>
        /// Calculates staff/magic weapon bonus including upgrade level (+N), Excellent bonus, and Additional Option (+4 per level).
        /// </summary>
        public static int CalculateEquipmentMagicDamageBonus(
            int magicPower,
            int level,
            int optionLevel = 0,
            bool isExcellent = false,
            int dropLevel = 0)
        {
            if (magicPower <= 0)
                return 0;

            int lvlBonus = CalculateItemLevelBonus(level);
            int excBonus = isExcellent && dropLevel > 0 ? magicPower * 25 / dropLevel + 5 : 0;
            int optBonus = Math.Max(0, optionLevel) * 4;
            return magicPower + excBonus + lvlBonus + optBonus;
        }

        /// <summary>
        /// Calculates armor/shield/wings defense including upgrade level (+N), Excellent bonus, and Additional Option.
        /// Shields gain +1 defense per level (their +Option goes to Defense Rate).
        /// </summary>
        public static int CalculateEquipmentDefenseBonus(
            int baseDefense,
            int level,
            int optionLevel = 0,
            bool isShield = false,
            bool isExcellent = false,
            int dropLevel = 0)
        {
            if (baseDefense <= 0)
                return 0;

            int clampedLevel = Math.Clamp(level, 0, 15);
            if (isShield)
                return baseDefense + clampedLevel;

            int excBonus = isExcellent && dropLevel > 0 ? baseDefense * 12 / dropLevel + 4 + dropLevel / 5 : 0;
            int lvlBonus = CalculateItemLevelBonus(clampedLevel);
            int optBonus = Math.Max(0, optionLevel) * 4;
            return baseDefense + excBonus + lvlBonus + optBonus;
        }

        /// <summary>
        /// Calculates Defense Rate bonus from an item (shields gain +5 per Additional Option level).
        /// </summary>
        public static int CalculateEquipmentDefenseRateBonus(int baseDefRate, int optionLevel, bool isShield)
        {
            int bonus = Math.Max(0, baseDefRate);
            if (isShield && optionLevel > 0)
                bonus += optionLevel * 5;
            return bonus;
        }

        /// <summary>
        /// Standard MU STR/AGI/VIT/CMD requirement scaling with item level (+N) and Excellent flag.
        /// Formula from ZzzInfomation.cpp.
        /// </summary>
        public static int CalculateRequiredStat(int baseRequirement, int level, bool isExcellent, int dropLevel)
        {
            if (baseRequirement <= 0)
                return 0;

            int itemLevel = dropLevel + (isExcellent ? 25 : 0);
            return 20 + baseRequirement * (itemLevel + Math.Clamp(level, 0, 15) * 3) * 3 / 100;
        }

        /// <summary>
        /// Standard MU Energy requirement scaling with item level (+N).
        /// Formula from ZzzInfomation.cpp.
        /// </summary>
        public static int CalculateRequiredEnergy(int baseEnergy, int level, int dropLevel)
        {
            if (baseEnergy <= 0)
                return 0;

            return 20 + baseEnergy * (dropLevel + Math.Clamp(level, 0, 15) * 3) * 4 / 10;
        }

        /// <summary>
        /// Converts AttackSpeed stat to basic attack cooldown in seconds for offline combat and auto-attack helper.
        /// Speed 0 -> 0.55s, Speed 30 -> 0.43s, Speed 100+ -> 0.16s.
        /// </summary>
        public static double CalculateBasicAttackCooldownSeconds(ushort attackSpeed)
            => Math.Clamp(0.55 - attackSpeed * 0.004, 0.16, 0.65);

        /// <summary>
        /// Reduces incoming raw monster damage by character total defense (MU standard simple reduction: max(1, dmg - def/2)).
        /// </summary>
        public static int CalculateIncomingDamage(int rawMonsterDamage, int totalDefense)
            => Math.Max(1, rawMonsterDamage - Math.Max(0, totalDefense) / 2);

        /// <summary>
        /// Rolls a single attack hit inside [min, max] with Luck (crit = max) and Excellent (1.2x max) rules.
        /// </summary>
        public static int RollDamage(
            int min,
            int max,
            int critRatePercent,
            int excDmgRatePercent,
            int excDmgPercent,
            Random? rng,
            out bool isCrit,
            out bool isExc)
        {
            isCrit = false;
            isExc = false;
            rng ??= Random.Shared;

            int lo = Math.Max(1, Math.Min(min, max));
            int hi = Math.Max(lo, max);

            if (excDmgRatePercent > 0 && rng.Next(100) < excDmgRatePercent)
            {
                isExc = true;
                double excVal = hi * 1.2;
                if (excDmgPercent > 0)
                    excVal *= 1.0 + excDmgPercent / 100.0;
                return Math.Max(1, (int)Math.Ceiling(excVal));
            }

            if (critRatePercent > 0 && rng.Next(100) < critRatePercent)
            {
                isCrit = true;
                int critVal = hi;
                if (excDmgPercent > 0)
                    critVal += critVal * excDmgPercent / 100;
                return Math.Max(1, critVal);
            }

            int dmg = lo == hi ? lo : rng.Next(lo, hi + 1);
            if (excDmgPercent > 0)
                dmg += dmg * excDmgPercent / 100;
            return Math.Max(1, dmg);
        }

        private struct EquipmentAccumulator
        {
            public int RightMin, RightMax;
            public int LeftMin, LeftMax;
            public bool HasRightWeapon, HasLeftWeapon;
            public int MagicBonus;
            public int Defense;
            public int DefenseRate;
            public int DefenseRatePercent;
            public int MaxWeaponSpeed;
            public int ExtraSpeed;
            public int LuckCount;
            public int ExcDmgPercent;
            public int ExcDmgRatePercent;
            public int LifeOnKillCount;
            public int ManaOnKillCount;
            public int ZenDropBonusPercent;
            public int PrimaryWeaponSkillId;
            public int SecondaryWeaponSkillId;
            public bool HasBrokenEquipped;

            public void AddItem(byte slot, ItemDefinition? def, ItemDatabase.ItemDetails details, byte group, short number)
            {
                if (slot >= OfflineItemCodec.InventoryStartSlot)
                    return;

                if (def != null && !IsItemActive(def, details.Durability))
                {
                    HasBrokenEquipped = true;
                    return;
                }

                // Wizard's Ring (+10 attack speed) in ring/pendant slots.
                if ((slot == OfflineItemCodec.SlotRingLeft ||
                     slot == OfflineItemCodec.SlotRingRight ||
                     slot == OfflineItemCodec.SlotPendant) &&
                    group == WizardRingGroup &&
                    number == WizardRingId)
                {
                    ExtraSpeed += WizardRingSpeedBonus;
                }

                byte excFlags = details.ExcellentFlags;
                if ((excFlags & ExcSpeedBit) != 0)
                    ExtraSpeed += ExcSpeedBonusPerItem;
                if ((excFlags & ExcManaOnKillBit) != 0)
                    ManaOnKillCount++;
                if ((excFlags & ExcLifeOnKillBit) != 0)
                    LifeOnKillCount++;
                if ((excFlags & ExcZenBit) != 0)
                    ZenDropBonusPercent += 30;

                if (details.HasLuck)
                    LuckCount++;

                if (def == null)
                    return;

                bool isWeaponSlot = slot == OfflineItemCodec.SlotRightHand || slot == OfflineItemCodec.SlotLeftHand;
                bool isShield = def.Group == 6;
                bool isStaff = def.Group == 5;

                if (isWeaponSlot && !isShield)
                {
                    if (def.AttackSpeed > MaxWeaponSpeed)
                        MaxWeaponSpeed = def.AttackSpeed;

                    if ((excFlags & ExcDmgPercentBit) != 0)
                        ExcDmgPercent += 2;
                    if ((excFlags & ExcRateBit) != 0)
                        ExcDmgRatePercent += 10;

                    if (def.DamageMin > 0 || def.DamageMax > 0)
                    {
                        // Staff physical damage is secondary; still computed for completeness.
                        var (dMin, dMax) = CalculateEquipmentDamageBonus(
                            def.DamageMin, def.DamageMax, details.Level, details.OptionLevel, details.IsExcellent, def.DropLevel);
                        if (slot == OfflineItemCodec.SlotRightHand)
                        {
                            RightMin = dMin;
                            RightMax = dMax;
                            HasRightWeapon = true;
                        }
                        else
                        {
                            LeftMin = dMin;
                            LeftMax = dMax;
                            HasLeftWeapon = true;
                        }
                    }

                    if (def.MagicPower > 0 || (isStaff && details.OptionLevel > 0))
                    {
                        int mBonus = CalculateEquipmentMagicDamageBonus(
                            def.MagicPower, details.Level, details.OptionLevel, details.IsExcellent, def.DropLevel);
                        if (mBonus > MagicBonus)
                            MagicBonus = mBonus;
                    }

                    if (details.HasSkill && def.SkillIndex > 0)
                    {
                        if (slot == OfflineItemCodec.SlotRightHand && PrimaryWeaponSkillId == 0)
                            PrimaryWeaponSkillId = def.SkillIndex;
                        else if (slot == OfflineItemCodec.SlotLeftHand && SecondaryWeaponSkillId == 0)
                            SecondaryWeaponSkillId = def.SkillIndex;
                    }
                }
                else
                {
                    // Armor, Shield, Helm, Pants, Gloves, Boots, Wings (slots 1..7)
                    if (slot is >= OfflineItemCodec.SlotLeftHand and <= OfflineItemCodec.SlotWings)
                    {
                        if (def.Defense > 0)
                        {
                            Defense += CalculateEquipmentDefenseBonus(
                                def.Defense, details.Level, details.OptionLevel, isShield, details.IsExcellent, def.DropLevel);
                        }

                        DefenseRate += CalculateEquipmentDefenseRateBonus(def.DefenseRate, details.OptionLevel, isShield);

                        if ((excFlags & ExcRateBit) != 0)
                            DefenseRatePercent += 10;
                        // TODO: S6 armor bit 0x04 represents Damage Decrease +4% (different from weapon Dmg% +2%).
                        // Wait until ItemDatabase distinguishes weapon vs armor excellent bit tables before applying armor 0x04.
                    }
                }
            }

            public EquipmentBonusSummary Build()
            {
                int physMin = 0;
                int physMax = 0;
                if (HasRightWeapon && HasLeftWeapon)
                {
                    // Standard MU dual-wield: 55% of each weapon's damage.
                    physMin = (int)Math.Floor(RightMin * 0.55 + LeftMin * 0.55);
                    physMax = (int)Math.Floor(RightMax * 0.55 + LeftMax * 0.55);
                }
                else if (HasRightWeapon)
                {
                    physMin = RightMin;
                    physMax = RightMax;
                }
                else if (HasLeftWeapon)
                {
                    physMin = LeftMin;
                    physMax = LeftMax;
                }

                return new EquipmentBonusSummary(
                    physMin,
                    physMax,
                    MagicBonus,
                    Defense,
                    DefenseRate,
                    DefenseRatePercent,
                    MaxWeaponSpeed + ExtraSpeed,
                    LuckCount,
                    ExcDmgPercent,
                    ExcDmgRatePercent,
                    LifeOnKillCount,
                    ManaOnKillCount,
                    ZenDropBonusPercent,
                    PrimaryWeaponSkillId,
                    SecondaryWeaponSkillId,
                    HasBrokenEquipped);
            }
        }

        /// <summary>
        /// Computes all equipment stat bonuses directly from a slot->raw-bytes collection without copying dictionaries.
        /// Accepts an optional definition resolver so unit tests can run without proprietary item.bmd data.
        /// </summary>
        public static EquipmentBonusSummary CalculateEquipmentBonuses(
            IEnumerable<KeyValuePair<byte, byte[]>>? items,
            Func<byte[], ItemDefinition?>? definitionResolver = null)
        {
            if (items == null)
                return default;

            var acc = new EquipmentAccumulator();
            foreach (var kvp in items)
            {
                byte slot = kvp.Key;
                byte[]? raw = kvp.Value;
                if (slot >= OfflineItemCodec.InventoryStartSlot || raw == null || raw.Length == 0)
                    continue;

                var def = definitionResolver != null
                    ? definitionResolver(raw)
                    : ItemDatabase.GetItemDefinition(raw);
                var details = ItemDatabase.ParseItemDetails(raw);
                ItemDatabase.TryGetItemGroupAndNumber(raw, out byte group, out short number);
                acc.AddItem(slot, def, details, group, number);
            }

            return acc.Build();
        }

        /// <summary>
        /// Computes all equipment stat bonuses from offline save item entries.
        /// </summary>
        public static EquipmentBonusSummary CalculateEquipmentBonuses(
            IReadOnlyList<OfflineItemData>? equippedItems,
            Func<byte, short, ItemDefinition?>? definitionResolver = null)
        {
            if (equippedItems == null || equippedItems.Count == 0)
                return default;

            var acc = new EquipmentAccumulator();
            for (int i = 0; i < equippedItems.Count; i++)
            {
                var entry = equippedItems[i];
                if (entry == null || entry.Slot >= OfflineItemCodec.InventoryStartSlot)
                    continue;

                var def = definitionResolver != null
                    ? definitionResolver(entry.Group, entry.Number)
                    : ItemDatabase.GetItemDefinition(entry.Group, entry.Number);

                var details = new ItemDatabase.ItemDetails
                {
                    Level = entry.Level,
                    HasSkill = entry.HasSkill,
                    HasLuck = entry.HasLuck,
                    OptionLevel = entry.OptionLevel,
                    OptionType = entry.OptionType,
                    IsExcellent = (entry.ExcellentFlags & 0x3F) != 0,
                    IsAncient = entry.AncientDiscriminator > 0,
                    ExcellentFlags = entry.ExcellentFlags,
                    Durability = entry.Durability
                };

                acc.AddItem(entry.Slot, def, details, entry.Group, entry.Number);
            }

            return acc.Build();
        }

        public static (int min, int max) GetEquippedWeaponDamageBonus(CharacterState? state)
        {
            if (state == null) return (0, 0);
            var b = state.GetEquipmentBonuses();
            return (b.PhysicalMin, b.PhysicalMax);
        }

        public static int GetEquippedMagicDamageBonus(CharacterState? state)
            => state == null ? 0 : state.GetEquipmentBonuses().MagicBonus;

        public static int GetEquippedDefenseBonus(CharacterState? state)
            => state == null ? 0 : state.GetEquipmentBonuses().Defense;

        public static (int min, int max) GetPhysicalDamage(CharacterState? state)
        {
            if (state == null) return (0, 0);
            var (baseMin, baseMax) = CalculateBasePhysicalDamage(
                state.Class, state.TotalStrength, state.TotalAgility, state.TotalVitality, state.TotalEnergy);
            var b = state.GetEquipmentBonuses();
            int min = baseMin + b.PhysicalMin;
            int max = baseMax + b.PhysicalMax;
            if (b.ExcDmgPercent > 0)
            {
                min += min * b.ExcDmgPercent / 100;
                max += max * b.ExcDmgPercent / 100;
            }
            return (min, max);
        }

        public static (int min, int max) GetMagicalDamage(CharacterState? state)
        {
            if (state == null) return (0, 0);
            var (baseMin, baseMax) = CalculateBaseMagicalDamage(state.Class, state.TotalEnergy);
            if (baseMin == 0 && baseMax == 0)
                return (0, 0);

            var b = state.GetEquipmentBonuses();
            int min = baseMin + b.MagicBonus;
            int max = baseMax + b.MagicBonus;
            if (b.ExcDmgPercent > 0)
            {
                min += min * b.ExcDmgPercent / 100;
                max += max * b.ExcDmgPercent / 100;
            }
            return (min, max);
        }

        public static int GetDefense(CharacterState? state)
        {
            if (state == null) return 0;
            return CalculateBaseDefense(state.Class, state.TotalAgility) + state.GetEquipmentBonuses().Defense;
        }

        public static int GetPvMAttackRate(CharacterState? state)
            => state == null ? 0 : CalculatePvMAttackRate(state.Class, state.Level, state.TotalStrength, state.TotalAgility, state.TotalLeadership);

        public static int GetPvMDefenseRate(CharacterState? state)
        {
            if (state == null) return 0;
            var b = state.GetEquipmentBonuses();
            int total = CalculatePvMDefenseRate(state.Class, state.TotalAgility) + b.DefenseRate;
            if (b.DefenseRatePercent > 0)
                total += total * b.DefenseRatePercent / 100;
            return total;
        }

        public static int GetPvPAttackRate(CharacterState? state)
            => state == null ? 0 : CalculatePvPAttackRate(state.Class, state.Level, state.TotalAgility);

        public static int GetPvPDefenseRate(CharacterState? state)
            => state == null ? 0 : CalculatePvPDefenseRate(state.Class, state.Level, state.TotalAgility);

        public static DerivedCharacterStats CalculateAll(
            CharacterClassNumber cls,
            ushort level,
            ushort str,
            ushort agi,
            ushort vit,
            ushort ene,
            ushort cmd,
            int equipAtkSpeedBonus = 0,
            int equipDefBonus = 0,
            int equipWpnMin = 0,
            int equipWpnMax = 0,
            int equipMagicBonus = 0)
        {
            uint maxHp = CalculateMaxHealth(cls, level, vit);
            uint maxMp = CalculateMaxMana(cls, level, ene);
            uint maxAg = CalculateMaxAbility(cls, str, agi, vit, ene, cmd);
            int defense = CalculateBaseDefense(cls, agi) + equipDefBonus;
            uint maxSd = CalculateMaxShield(level, str, agi, vit, ene, cmd, defense);
            ushort atkSpeed = CalculateAttackSpeed(cls, agi, equipAtkSpeedBonus);
            ushort magSpeed = CalculateMagicSpeed(cls, agi, equipAtkSpeedBonus);
            var (pMin, pMax) = CalculateBasePhysicalDamage(cls, str, agi, vit, ene);
            var (mMin, mMax) = CalculateBaseMagicalDamage(cls, ene);
            if (mMin > 0 || mMax > 0)
            {
                mMin += equipMagicBonus;
                mMax += equipMagicBonus;
            }

            return new DerivedCharacterStats(
                maxHp,
                maxMp,
                maxSd,
                maxAg,
                atkSpeed,
                magSpeed,
                defense,
                pMin + equipWpnMin,
                pMax + equipWpnMax,
                mMin,
                mMax,
                CalculatePvMAttackRate(cls, level, str, agi, cmd),
                CalculatePvMDefenseRate(cls, agi),
                CalculatePvPAttackRate(cls, level, agi),
                CalculatePvPDefenseRate(cls, level, agi));
        }

        public static int GetStatValue(CharacterState state, CharacterStatAttribute attribute) => attribute switch
        {
            CharacterStatAttribute.Strength => state.Strength,
            CharacterStatAttribute.Agility => state.Agility,
            CharacterStatAttribute.Vitality => state.Vitality,
            CharacterStatAttribute.Energy => state.Energy,
            CharacterStatAttribute.Leadership => state.Leadership,
            _ => 0
        };

        public static int GetMaxAddablePoints(CharacterState state, CharacterStatAttribute attribute)
        {
            if (state == null) return 0;
            if (attribute == CharacterStatAttribute.Leadership && !IsDarkLordFamily(state.Class)) return 0;

            int current = GetStatValue(state, attribute);
            int roomToCap = Math.Max(0, MaxStatValue - current);
            return Math.Min(state.LevelUpPoints, roomToCap);
        }

        public static int GetMaxSubtractablePoints(CharacterState state, CharacterStatAttribute attribute)
        {
            if (state == null) return 0;
            if (attribute == CharacterStatAttribute.Leadership && !IsDarkLordFamily(state.Class)) return 0;

            int current = GetStatValue(state, attribute);
            int baseVal = GetBaseStat(state.Class, attribute);
            int roomToPool = Math.Max(0, MaxStatValue - state.LevelUpPoints);
            return Math.Clamp(current - baseVal, 0, roomToPool);
        }

        /// <summary>
        /// Atomically applies a positive (add) or negative (refund) stat delta in offline mode
        /// and recalculates MaxHP/MaxMP/MaxSD/MaxAG/AttackSpeed/MagicSpeed immediately.
        /// </summary>
        public static bool TryApplyStatDelta(CharacterState state, CharacterStatAttribute attribute, int delta, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (state == null || delta == 0)
            {
                errorMessage = "Số điểm không hợp lệ.";
                return false;
            }

            if (attribute == CharacterStatAttribute.Leadership && !IsDarkLordFamily(state.Class))
            {
                errorMessage = "Chỉ Dark Lord mới có Mệnh lệnh.";
                return false;
            }

            if (delta > 0)
            {
                int maxAdd = GetMaxAddablePoints(state, attribute);
                if (delta > maxAdd)
                {
                    errorMessage = maxAdd <= 0 ? "Không còn điểm để cộng." : $"Chỉ có thể cộng tối đa {maxAdd} điểm.";
                    return false;
                }

                state.LevelUpPoints = (ushort)(state.LevelUpPoints - delta);
                AddRawStat(state, attribute, delta);
            }
            else
            {
                int removeAmount = -delta;
                int maxSub = GetMaxSubtractablePoints(state, attribute);
                if (removeAmount > maxSub)
                {
                    errorMessage = maxSub <= 0 ? "Không thể giảm dưới chỉ số gốc." : $"Chỉ có thể trừ tối đa {maxSub} điểm.";
                    return false;
                }

                AddRawStat(state, attribute, -removeAmount);
                state.LevelUpPoints = (ushort)Math.Min(MaxStatValue, state.LevelUpPoints + removeAmount);
            }

            RecalculateDerivedOffline(state);
            return true;
        }

        private static void AddRawStat(CharacterState state, CharacterStatAttribute attribute, int delta)
        {
            switch (attribute)
            {
                case CharacterStatAttribute.Strength:
                    state.Strength = (ushort)Math.Clamp(state.Strength + delta, 0, MaxStatValue);
                    break;
                case CharacterStatAttribute.Agility:
                    state.Agility = (ushort)Math.Clamp(state.Agility + delta, 0, MaxStatValue);
                    break;
                case CharacterStatAttribute.Vitality:
                    state.Vitality = (ushort)Math.Clamp(state.Vitality + delta, 0, MaxStatValue);
                    break;
                case CharacterStatAttribute.Energy:
                    state.Energy = (ushort)Math.Clamp(state.Energy + delta, 0, MaxStatValue);
                    break;
                case CharacterStatAttribute.Leadership:
                    state.Leadership = (ushort)Math.Clamp(state.Leadership + delta, 0, MaxStatValue);
                    break;
            }
        }

        public static void RecalculateDerivedOffline(CharacterState state)
        {
            if (state == null) return;

            state.InvalidateEquipmentBonuses();
            uint maxHp = CalculateMaxHealth(state.Class, state.Level, state.TotalVitality);
            uint maxMp = CalculateMaxMana(state.Class, state.Level, state.TotalEnergy);
            uint maxAg = CalculateMaxAbility(
                state.Class, state.TotalStrength, state.TotalAgility, state.TotalVitality, state.TotalEnergy, state.TotalLeadership);
            int defense = GetDefense(state);
            uint maxSd = CalculateMaxShield(
                state.Level, state.TotalStrength, state.TotalAgility, state.TotalVitality, state.TotalEnergy, state.TotalLeadership, defense);

            state.UpdateMaximumHealthShield(maxHp, maxSd);
            state.UpdateCurrentHealthShield(Math.Min(state.CurrentHealth, maxHp), Math.Min(state.CurrentShield, maxSd));
            state.UpdateMaximumManaAbility(maxMp, maxAg);
            state.UpdateCurrentManaAbility(Math.Min(state.CurrentMana, maxMp), Math.Min(state.CurrentAbility, maxAg));
            state.RecalculateAttackSpeeds();
            state.SyncWeaponSkillsOffline();
        }

        /// <summary>
        /// Returns concise Vietnamese stat hint lines matching the real formula of each class.
        /// </summary>
        public static string[] GetStatHintLines(CharacterClassNumber cls) => cls switch
        {
            CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster => new[]
            {
                "STR: ST vật lý (STR/6 ~ STR/4)",
                "AGI: Phòng thủ (AGI/3), Tốc đánh (AGI/15)",
                "VIT: +3 HP mỗi điểm | ENE: +1 MP, +1 AG"
            },
            CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster => new[]
            {
                "ENE: ST phép (ENE/9 ~ ENE/4), +2 MP",
                "AGI: Phòng thủ (AGI/4), Tốc đánh (AGI/10)",
                "VIT: +2 HP mỗi điểm | SD theo tổng điểm"
            },
            CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf => new[]
            {
                "STR+2*AGI: ST vật lý (÷14 ~ ÷8)",
                "AGI: Thủ (AGI/10), Tốc đánh (AGI/50)",
                "VIT: +2 HP | ENE: +1.5 MP mỗi điểm"
            },
            CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster => new[]
            {
                "2*STR+ENE: ST vật lý (÷12 ~ ÷8)",
                "ENE: ST phép (ENE/9 ~ ENE/4), +2 MP",
                "AGI: Thủ (AGI/5), Tốc đánh (AGI/15)"
            },
            CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor => new[]
            {
                "2*STR+ENE: ST vật lý (÷14 ~ ÷10)",
                "AGI: Thủ (AGI/7), Tốc đánh (AGI/10)",
                "CMD: Chính xác (CMD/10), AG | VIT: +2 HP"
            },
            CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster => new[]
            {
                "ENE: ST phép (ENE/5 ~ ENE/2), +1.5 MP",
                "AGI: Thủ (AGI/4), Tốc đánh (AGI/20)",
                "VIT: +2 HP mỗi điểm | SD theo tổng điểm"
            },
            CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster => new[]
            {
                "STR+VIT: ST vật lý (S/6+V/10 ~ S/4+V/8)",
                "AGI: Thủ (AGI/7), Tốc đánh (AGI/9)",
                "VIT: +2 HP | ENE: +1.3 MP, +1 AG"
            },
            _ => new[]
            {
                "STR: ST vật lý | ENE: ST phép, Mana",
                "AGI: Phòng thủ, Chính xác, Tốc đánh",
                "VIT: HP | SD tăng theo tổng điểm & cấp"
            }
        };
    }
}
