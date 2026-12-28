using System;
using System.Collections.Generic;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Xna.Framework;
using MUnique.OpenMU.Network.Packets;

internal static class EquipmentAttributeTests
{
    private static ItemDefinition CreateShortSwordDef() => new(1, "Short Sword", 1, 3)
    {
        Group = 0,
        DamageMin = 3,
        DamageMax = 7,
        AttackSpeed = 20,
        BaseDurability = 22,
        DropLevel = 3,
        RequiredStrength = 25,
        SkillIndex = 22, // Cyclone
        AllowedClasses = new List<string> { "Dark Knight", "Blade Knight", "Dark Wizard", "Fairy Elf", "Magic Gladiator", "Dark Lord" }
    };

    private static ItemDefinition CreateLeatherArmorDef() => new(5, "Leather Armor", 2, 3)
    {
        Group = 8,
        Defense = 10,
        DefenseRate = 5,
        BaseDurability = 30,
        DropLevel = 8,
        RequiredStrength = 30
    };

    private static ItemDefinition CreateSmallShieldDef() => new(0, "Small Shield", 2, 2)
    {
        Group = 6,
        Defense = 3,
        DefenseRate = 4,
        BaseDurability = 22,
        DropLevel = 3,
        RequiredStrength = 20
    };

    private static ItemDefinition CreateStaffDef() => new(0, "Skull Staff", 1, 3)
    {
        Group = 5,
        DamageMin = 3,
        DamageMax = 4,
        MagicPower = 10,
        AttackSpeed = 20,
        MagicDurability = 20,
        DropLevel = 6,
        RequiredStrength = 20,
        RequiredEnergy = 10
    };

    public static void RunAll(Action<string, Action> run, Action<bool, string> isTrue)
    {
        run("Equipment: Short Sword damage, speed, dual-wield 55%", () => TestShortSwordAndDualWield(isTrue));
        run("Equipment: +N level, Option (+4/+5 shield), Excellent, Luck, Skill", () => TestLevelOptionsExcellentLuckSkill(isTrue));
        run("Equipment: durability 0 disables ALL bonuses (weapon, armor, skill)", () => TestBrokenItemDisablesBonuses(isTrue));
        run("Equipment: requirements (class, level, STR/AGI/VIT/ENE/CMD, +N)", () => TestEquipRequirements(isTrue));
        run("Equipment: attack speed cooldown, defense reduction, damage roll", () => TestCombatHelpers(isTrue));
        run("Equipment: OfflineItemCodec round-trip, stale DataHex, legacy save", () => TestOfflineSaveCodec(isTrue));
        run("Equipment: online server AttackSpeed priority (no client overwrite)", () => TestOnlineServerSpeedPriority(isTrue));
        run("Equipment: repair price ratio (npcDiscount=false is 2.5x, not 6.25x)", () => TestRepairPriceRatio(isTrue));
        run("Equipment: tooltip name colors (normal, +lvl, exc, anc, broken)", () => TestTooltipNameColors(isTrue));
    }

    private static void Equal<T>(T expected, T actual, string label)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{label}: expected {expected}, got {actual}");
    }

    private static void TestShortSwordAndDualWield(Action<bool, string> isTrue)
    {
        var sword = CreateShortSwordDef();
        byte[] raw = OfflineItemCodec.EncodeExtended(0, 1, level: 0, durability: 22);

        var single = CharacterStatCalculator.CalculateEquipmentBonuses(
            new[] { new KeyValuePair<byte, byte[]>(OfflineItemCodec.SlotRightHand, raw) },
            _ => sword);

        Equal(3, single.PhysicalMin, "Single Short Sword min");
        Equal(7, single.PhysicalMax, "Single Short Sword max");
        Equal(20, single.AttackSpeed, "Single Short Sword speed");
        isTrue(!single.HasBrokenEquipped, "Active sword should not be flagged broken");

        var dual = CharacterStatCalculator.CalculateEquipmentBonuses(
            new[]
            {
                new KeyValuePair<byte, byte[]>(OfflineItemCodec.SlotRightHand, raw),
                new KeyValuePair<byte, byte[]>(OfflineItemCodec.SlotLeftHand, raw)
            },
            _ => sword);

        // 55% + 55% = 110% floored per weapon: floor(3*0.55 + 3*0.55) = 3, floor(7*0.55 + 7*0.55) = 7
        Equal(3, dual.PhysicalMin, "Dual Short Sword min");
        Equal(7, dual.PhysicalMax, "Dual Short Sword max");
        Equal(20, dual.AttackSpeed, "Dual Short Sword max speed (not stacked)");
    }

    private static void TestLevelOptionsExcellentLuckSkill(Action<bool, string> isTrue)
    {
        var sword = CreateShortSwordDef();
        var armor = CreateLeatherArmorDef();
        var shield = CreateSmallShieldDef();
        var staff = CreateStaffDef();

        // Weapon +9, Opt +12 (optionLevel=3), Luck, Skill, Exc(MP/8 + HP/8 + Dmg% + Speed + Rate + Zen = 0x3F)
        byte[] swordRaw = OfflineItemCodec.EncodeExtended(0, 1, level: 9, durability: 30, optionLevel: 3, hasLuck: true, hasSkill: true, excellentFlags: 0x3F);
        byte[] shieldRaw = OfflineItemCodec.EncodeExtended(6, 0, level: 9, durability: 30, optionLevel: 2, hasLuck: true);
        byte[] armorRaw = OfflineItemCodec.EncodeExtended(8, 5, level: 10, durability: 40, optionLevel: 4, hasLuck: false, excellentFlags: 0x18); // Speed + Rate

        var summary = CharacterStatCalculator.CalculateEquipmentBonuses(
            new[]
            {
                new KeyValuePair<byte, byte[]>(OfflineItemCodec.SlotRightHand, swordRaw),
                new KeyValuePair<byte, byte[]>(OfflineItemCodec.SlotLeftHand, shieldRaw),
                new KeyValuePair<byte, byte[]>(OfflineItemCodec.SlotArmor, armorRaw)
            },
            raw =>
            {
                ItemDatabase.TryGetItemGroupAndNumber(raw, out byte g, out _);
                return g switch
                {
                    0 => sword,
                    6 => shield,
                    8 => armor,
                    _ => null
                };
            });

        // Short Sword: base 3~7, +9 bonus=27, exc bonus = 3*25/3 + 5 = 30, opt = 3*4 = 12
        Equal(3 + 30 + 27 + 12, summary.PhysicalMin, "Sword +9 +12 Exc min");
        Equal(7 + 30 + 27 + 12, summary.PhysicalMax, "Sword +9 +12 Exc max");
        // Shield: base 3 + level 9 = 12; Armor: base 10 + +10 bonus(31) + opt(16) + exc(10*12/8+4+8/5 = 15+4+1 = 20) = 77
        Equal(12 + 77, summary.Defense, "Shield +9 + Armor +10 +16 Exc defense");
        // DefRate: shield(4 + 2*5 = 14) + armor(5) = 19
        Equal(19, summary.DefenseRate, "Shield +10 opt DefRate + armor DefRate");
        Equal(10, summary.DefenseRatePercent, "Armor Exc Rate +10%");
        // Speed: sword 20 + sword ExcSpeed(7) + armor ExcSpeed(7) = 34
        Equal(34, summary.AttackSpeed, "AttackSpeed with 2x Exc Speed");
        Equal(2, summary.LuckCount, "2 Luck items");
        Equal(10, summary.CritRate, "CritRate = 10%");
        Equal(2, summary.ExcDmgPercent, "Weapon Exc Dmg% +2%");
        Equal(10, summary.ExcDmgRatePercent, "Weapon Exc Rate +10%");
        Equal(1, summary.LifeOnKillCount, "HP/8 count");
        Equal(1, summary.ManaOnKillCount, "MP/8 count");
        Equal(30, summary.ZenDropBonusPercent, "Zen +30%");
        Equal(22, summary.PrimaryWeaponSkillId, "Cyclone skill granted");

        // Staff magic power bonus
        int staffBonus = CharacterStatCalculator.CalculateEquipmentMagicDamageBonus(staff.MagicPower, level: 9, optionLevel: 2, isExcellent: false, dropLevel: staff.DropLevel);
        Equal(10 + 27 + 8, staffBonus, "Staff +9 +8 magic bonus");

        // Verify ItemUiHelper parity
        var (uiMin, uiMax) = ItemUiHelper.CalculateDamageWithLevel(sword.DamageMin, sword.DamageMax, 9, isExcellent: true, sword.DropLevel, optionLevel: 3);
        Equal(summary.PhysicalMin, uiMin, "Tooltip/Calc min parity");
        Equal(summary.PhysicalMax, uiMax, "Tooltip/Calc max parity");
    }

    private static void TestBrokenItemDisablesBonuses(Action<bool, string> isTrue)
    {
        var sword = CreateShortSwordDef();
        var armor = CreateLeatherArmorDef();

        byte[] brokenSword = OfflineItemCodec.EncodeExtended(0, 1, level: 9, durability: 0, optionLevel: 4, hasLuck: true, hasSkill: true, excellentFlags: 0x3F);
        byte[] activeArmor = OfflineItemCodec.EncodeExtended(8, 5, level: 0, durability: 30);

        var summary = CharacterStatCalculator.CalculateEquipmentBonuses(
            new[]
            {
                new KeyValuePair<byte, byte[]>(OfflineItemCodec.SlotRightHand, brokenSword),
                new KeyValuePair<byte, byte[]>(OfflineItemCodec.SlotArmor, activeArmor)
            },
            raw =>
            {
                ItemDatabase.TryGetItemGroupAndNumber(raw, out byte g, out _);
                return g == 0 ? sword : armor;
            });

        isTrue(summary.HasBrokenEquipped, "Broken sword must set HasBrokenEquipped");
        Equal(0, summary.PhysicalMin, "Broken weapon min = 0");
        Equal(0, summary.PhysicalMax, "Broken weapon max = 0");
        Equal(0, summary.AttackSpeed, "Broken weapon speed = 0");
        Equal(0, summary.LuckCount, "Broken weapon luck ignored");
        Equal(0, summary.ExcDmgPercent, "Broken weapon exc dmg% ignored");
        Equal(0, summary.PrimaryWeaponSkillId, "Broken weapon skill disabled");
        Equal(10, summary.Defense, "Active armor still gives defense");
    }

    private static void TestEquipRequirements(Action<bool, string> isTrue)
    {
        var state = new CharacterState(NullLoggerFactory.Instance)
        {
            Class = CharacterClassNumber.DarkKnight,
            Level = 10,
            Strength = 30,
            Agility = 20,
            Vitality = 25,
            Energy = 10,
            Leadership = 0
        };

        var strictItem = new ItemDefinition(10, "Strict Blade", 1, 3)
        {
            Group = 0,
            DropLevel = 10,
            RequiredLevel = 20,
            RequiredStrength = 40,
            RequiredDexterity = 20,
            RequiredVitality = 20,
            RequiredEnergy = 10,
            RequiredCommand = 20,
            AllowedClasses = new List<string> { "Dark Knight" }
        };

        // Level fail
        isTrue(!ItemUiHelper.CanEquipItem(strictItem, default, state, out string reason) && reason.Contains("cấp"), $"Should fail level: {reason}");
        state.Level = 25;

        // Class fail
        state.Class = CharacterClassNumber.Summoner;
        isTrue(!ItemUiHelper.CanEquipItem(strictItem, default, state, out reason) && reason.Contains("Summoner"), $"Should fail class: {reason}");
        state.Class = CharacterClassNumber.DarkKnight;

        // STR fail (with +9 scaling: 20 + 40*(10+27)*3/100 = 20 + 44 = 64)
        var plus9 = new ItemDatabase.ItemDetails { Level = 9 };
        isTrue(!ItemUiHelper.CanEquipItem(strictItem, plus9, state, out reason) && reason.Contains("Sức mạnh"), $"Should fail +9 STR: {reason}");
        state.Strength = 100;

        // AGI fail
        isTrue(!ItemUiHelper.CanEquipItem(strictItem, plus9, state, out reason) && reason.Contains("Nhanh nhẹn"), $"Should fail +9 AGI: {reason}");
        state.Agility = 100;

        // VIT fail
        isTrue(!ItemUiHelper.CanEquipItem(strictItem, plus9, state, out reason) && reason.Contains("Thể lực"), $"Should fail +9 VIT: {reason}");
        state.Vitality = 100;

        // ENE fail
        isTrue(!ItemUiHelper.CanEquipItem(strictItem, plus9, state, out reason) && reason.Contains("Năng lượng"), $"Should fail +9 ENE: {reason}");
        state.Energy = 300;

        // CMD fail
        isTrue(!ItemUiHelper.CanEquipItem(strictItem, plus9, state, out reason) && reason.Contains("Mệnh lệnh"), $"Should fail +9 CMD: {reason}");
        state.Leadership = 100;

        // All satisfied
        isTrue(ItemUiHelper.CanEquipItem(strictItem, plus9, state, out reason), $"Should pass all requirements, got: {reason}");
    }

    private static void TestCombatHelpers(Action<bool, string> isTrue)
    {
        double slow = CharacterStatCalculator.CalculateBasicAttackCooldownSeconds(0);
        double withSword = CharacterStatCalculator.CalculateBasicAttackCooldownSeconds(30);
        double fast = CharacterStatCalculator.CalculateBasicAttackCooldownSeconds(150);
        isTrue(withSword < slow, "Higher AttackSpeed must reduce basic attack cooldown");
        isTrue(fast >= 0.16 && fast < withSword, "Cooldown must clamp at minimum 0.16s");

        Equal(5, CharacterStatCalculator.CalculateIncomingDamage(25, 40), "Defense 40 reduces 25 by 20 -> 5");
        Equal(1, CharacterStatCalculator.CalculateIncomingDamage(10, 100), "Incoming damage min 1");

        var rng = new Random(42);
        for (int i = 0; i < 50; i++)
        {
            int dmg = CharacterStatCalculator.RollDamage(10, 20, critRatePercent: 0, excDmgRatePercent: 0, excDmgPercent: 0, rng, out bool isCrit, out bool isExc);
            isTrue(!isCrit && !isExc && dmg >= 10 && dmg <= 20, $"Normal roll out of range: {dmg}");
        }

        int crit = CharacterStatCalculator.RollDamage(10, 20, critRatePercent: 100, excDmgRatePercent: 0, excDmgPercent: 10, rng, out bool c, out bool e);
        isTrue(c && !e && crit == 22, $"100% crit with +10% dmg expected 22, got {crit}");

        int exc = CharacterStatCalculator.RollDamage(10, 20, critRatePercent: 0, excDmgRatePercent: 100, excDmgPercent: 0, rng, out c, out e);
        isTrue(!c && e && exc == 24, $"100% exc expected ceil(20*1.2)=24, got {exc}");
    }

    private static void TestOfflineSaveCodec(Action<bool, string> isTrue)
    {
        var orig = OfflineItemCodec.CreateItem(OfflineItemCodec.SlotRightHand, 0, 1, level: 9, durability: 17, optionLevel: 3, hasLuck: true, hasSkill: true, excellentFlags: 0x0C);
        byte[] raw = OfflineItemCodec.ToRaw(orig);
        var roundTrip = OfflineItemCodec.FromRaw(OfflineItemCodec.SlotRightHand, raw);

        Equal((byte)9, roundTrip.Level, "Round-trip level");
        Equal((byte)17, roundTrip.Durability, "Round-trip durability");
        Equal((byte)3, roundTrip.OptionLevel, "Round-trip optionLevel");
        isTrue(roundTrip.HasLuck, "Round-trip luck");
        isTrue(roundTrip.HasSkill, "Round-trip skill");
        Equal((byte)0x0C, roundTrip.ExcellentFlags, "Round-trip excellentFlags");

        // Stale DataHex after mutating Durability directly must re-encode properly
        roundTrip.Durability = 0;
        byte[] updatedRaw = OfflineItemCodec.ToRaw(roundTrip);
        Equal((byte)0, ItemDatabase.GetItemDurability(updatedRaw), "Stale DataHex should re-encode new durability 0");

        // Legacy item without DataHex must still encode cleanly
        var legacy = new OfflineItemData { Slot = 0, Group = 0, Number = 1, Level = 5, Durability = 12, OptionLevel = 2, HasLuck = true, DataHex = null };
        byte[] legacyRaw = OfflineItemCodec.ToRaw(legacy);
        var parsedLegacy = ItemDatabase.ParseItemDetails(legacyRaw);
        Equal(5, parsedLegacy.Level, "Legacy no-hex level");
        Equal((byte)12, parsedLegacy.Durability, "Legacy no-hex durability");
        Equal(2, parsedLegacy.OptionLevel, "Legacy no-hex optionLevel");
        isTrue(parsedLegacy.HasLuck, "Legacy no-hex luck");
    }

    private static void TestOnlineServerSpeedPriority(Action<bool, string> isTrue)
    {
        var state = new CharacterState(NullLoggerFactory.Instance)
        {
            Class = CharacterClassNumber.DarkKnight,
            Agility = 150
        };

        state.UpdateAttackSpeeds(55, 42, 200);
        isTrue(state.HasServerAttackSpeeds, "Server-provided non-zero speeds set HasServerAttackSpeeds");
        Equal((ushort)55, state.AttackSpeed, "Server AttackSpeed");
        Equal((ushort)42, state.MagicSpeed, "Server MagicSpeed");

        // Equipping an item in online mode must NOT overwrite server-provided speeds
        byte[] excSword = OfflineItemCodec.EncodeExtended(0, 1, level: 0, durability: 22, excellentFlags: 0x08);
        state.AddOrUpdateInventoryItem(OfflineItemCodec.SlotRightHand, excSword);
        Equal((ushort)55, state.AttackSpeed, "Online equip must not overwrite server AttackSpeed");
        Equal((ushort)42, state.MagicSpeed, "Online equip must not overwrite server MagicSpeed");
    }

    private static void TestRepairPriceRatio(Action<bool, string> isTrue)
    {
        var sword = CreateShortSwordDef();
        byte[] raw = OfflineItemCodec.EncodeExtended(0, 1, level: 9, durability: 10);
        var item = new InventoryItem(sword, Point.Zero, raw, durability: 10, level: 9);

        int npcCost = ItemPriceCalculator.CalculateRepairPrice(item, npcDiscount: true);
        int selfCost = ItemPriceCalculator.CalculateRepairPrice(item, npcDiscount: false);
        isTrue(npcCost > 0, "NPC repair cost must be > 0");
        double ratio = (double)selfCost / npcCost;
        isTrue(ratio >= 2.0 && ratio <= 3.0, $"Self repair should be ~2.5x NPC repair (not 6.25x), got ratio {ratio:F2} (npc={npcCost}, self={selfCost})");
    }

    private static void TestTooltipNameColors(Action<bool, string> isTrue)
    {
        var sword = CreateShortSwordDef();
        var normal = new InventoryItem(sword, Point.Zero, OfflineItemCodec.EncodeExtended(0, 1, level: 0, durability: 22), 22, 0);
        var plus3 = new InventoryItem(sword, Point.Zero, OfflineItemCodec.EncodeExtended(0, 1, level: 3, durability: 22), 22, 3);
        var plus9 = new InventoryItem(sword, Point.Zero, OfflineItemCodec.EncodeExtended(0, 1, level: 9, durability: 22), 22, 9);
        var exc = new InventoryItem(sword, Point.Zero, OfflineItemCodec.EncodeExtended(0, 1, level: 0, durability: 22, excellentFlags: 0x04), 22, 0);
        var broken = new InventoryItem(sword, Point.Zero, OfflineItemCodec.EncodeExtended(0, 1, level: 9, durability: 0, excellentFlags: 0x04), 0, 9);

        Equal(Color.White, ItemUiHelper.GetItemNameColor(normal, 22), "Normal color");
        Equal(new Color(130, 190, 255), ItemUiHelper.GetItemNameColor(plus3, 25), "+3 color");
        Equal(new Color(255, 210, 80), ItemUiHelper.GetItemNameColor(plus9, 35), "+9 color");
        Equal(new Color(110, 255, 110), ItemUiHelper.GetItemNameColor(exc, 37), "Excellent color");
        Equal(new Color(255, 90, 90), ItemUiHelper.GetItemNameColor(broken, 50), "Broken color overrides rarity");
    }
}
