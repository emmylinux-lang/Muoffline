#nullable enable
using System;
using System.Collections.Generic;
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

        public static (int min, int max) GetEquippedWeaponDamageBonus(CharacterState? state)
        {
            if (state == null) return (0, 0);

            int rightMin = 0, rightMax = 0;
            int leftMin = 0, leftMax = 0;
            bool hasRight = false, hasLeft = false;

            var items = state.GetInventoryItems();
            if (items.TryGetValue(OfflineItemCodec.SlotRightHand, out var rightRaw) && rightRaw != null)
            {
                var def = ItemDatabase.GetItemDefinition(rightRaw);
                if (def != null && (def.DamageMin > 0 || def.DamageMax > 0))
                {
                    int lvl = ItemDatabase.ParseItemDetails(rightRaw).Level;
                    int lvlBonus = CalculateItemLevelBonus(lvl);
                    rightMin = def.DamageMin + lvlBonus;
                    rightMax = def.DamageMax + lvlBonus;
                    hasRight = true;
                }
            }

            if (items.TryGetValue(OfflineItemCodec.SlotLeftHand, out var leftRaw) && leftRaw != null)
            {
                var def = ItemDatabase.GetItemDefinition(leftRaw);
                if (def != null && (def.DamageMin > 0 || def.DamageMax > 0) && def.Group != 6) // Group 6 = shields
                {
                    int lvl = ItemDatabase.ParseItemDetails(leftRaw).Level;
                    int lvlBonus = CalculateItemLevelBonus(lvl);
                    leftMin = def.DamageMin + lvlBonus;
                    leftMax = def.DamageMax + lvlBonus;
                    hasLeft = true;
                }
            }

            if (hasRight && hasLeft)
            {
                // Standard MU dual-wield: 55% of each weapon's damage.
                int min = (int)Math.Floor(rightMin * 0.55 + leftMin * 0.55);
                int max = (int)Math.Floor(rightMax * 0.55 + leftMax * 0.55);
                return (min, max);
            }

            if (hasRight) return (rightMin, rightMax);
            if (hasLeft) return (leftMin, leftMax);
            return (0, 0);
        }

        public static int GetEquippedMagicDamageBonus(CharacterState? state)
        {
            if (state == null) return 0;

            int bonus = 0;
            var items = state.GetInventoryItems();
            if (items.TryGetValue(OfflineItemCodec.SlotRightHand, out var rightRaw) && rightRaw != null)
            {
                var def = ItemDatabase.GetItemDefinition(rightRaw);
                if (def != null && def.MagicPower > 0)
                {
                    bonus = Math.Max(bonus, def.MagicPower + CalculateItemLevelBonus(ItemDatabase.ParseItemDetails(rightRaw).Level));
                }
            }

            if (items.TryGetValue(OfflineItemCodec.SlotLeftHand, out var leftRaw) && leftRaw != null)
            {
                var def = ItemDatabase.GetItemDefinition(leftRaw);
                if (def != null && def.MagicPower > 0)
                {
                    bonus = Math.Max(bonus, def.MagicPower + CalculateItemLevelBonus(ItemDatabase.ParseItemDetails(leftRaw).Level));
                }
            }

            return bonus;
        }

        public static int GetEquippedDefenseBonus(CharacterState? state)
        {
            if (state == null) return 0;

            int total = 0;
            var items = state.GetInventoryItems();
            // Slots: 1=LeftHand (shield), 2=Helm, 3=Armor, 4=Pants, 5=Gloves, 6=Boots, 7=Wings
            ReadOnlySpan<byte> armorSlots = stackalloc byte[] { 1, 2, 3, 4, 5, 6, 7 };
            for (int i = 0; i < armorSlots.Length; i++)
            {
                byte slot = armorSlots[i];
                if (!items.TryGetValue(slot, out var raw) || raw == null)
                    continue;

                var def = ItemDatabase.GetItemDefinition(raw);
                if (def == null || def.Defense <= 0)
                    continue;

                int lvl = ItemDatabase.ParseItemDetails(raw).Level;
                total += def.Defense + CalculateItemLevelBonus(lvl);
            }

            return total;
        }

        public static (int min, int max) GetPhysicalDamage(CharacterState? state)
        {
            if (state == null) return (0, 0);
            var (baseMin, baseMax) = CalculateBasePhysicalDamage(
                state.Class, state.TotalStrength, state.TotalAgility, state.TotalVitality, state.TotalEnergy);
            var (wpnMin, wpnMax) = GetEquippedWeaponDamageBonus(state);
            return (baseMin + wpnMin, baseMax + wpnMax);
        }

        public static (int min, int max) GetMagicalDamage(CharacterState? state)
        {
            if (state == null) return (0, 0);
            var (baseMin, baseMax) = CalculateBaseMagicalDamage(state.Class, state.TotalEnergy);
            if (baseMin == 0 && baseMax == 0)
                return (0, 0);

            int magicBonus = GetEquippedMagicDamageBonus(state);
            return (baseMin + magicBonus, baseMax + magicBonus);
        }

        public static int GetDefense(CharacterState? state)
        {
            if (state == null) return 0;
            return CalculateBaseDefense(state.Class, state.TotalAgility) + GetEquippedDefenseBonus(state);
        }

        public static int GetPvMAttackRate(CharacterState? state)
            => state == null ? 0 : CalculatePvMAttackRate(state.Class, state.Level, state.TotalStrength, state.TotalAgility, state.TotalLeadership);

        public static int GetPvMDefenseRate(CharacterState? state)
            => state == null ? 0 : CalculatePvMDefenseRate(state.Class, state.TotalAgility);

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
