using System;
using System.Collections.Generic;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.Network.Packets;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static void Main()
    {
        Run("DK Lv.400 screenshot verification (HP, MP, Def, PvM Atk, SD)", TestDarkKnightScreenshotValues);
        Run("DK Agility speed scaling (162 -> 165 = +1, 162 -> 312 = +10)", TestDarkKnightAttackSpeedScaling);
        Run("All 7 class families: HP, MP, AG, SD, Defense, AttackSpeed, Damage, PvM/PvP", TestAllClassFamilies);
        Run("TryApplyStatDelta add/subtract bounds, refund, overflow, and AttackSpeedsChanged event", TestTryApplyStatDelta);
        Run("Stat hints exist and match class family", TestStatHintLines);
        Run("Item level damage/defense bonus progression (+0..+15)", TestItemLevelBonus);
        Run("CharacterState.IncrementStat(Agility) triggers AttackSpeedsChanged", TestIncrementStatAgility);
        InventoryGridTests.RunAll(Run, True);
        EquipmentAttributeTests.RunAll(Run, True);
        MovementSimulationTests.RunAll(Run, True);
        SkillAssignmentTests.RunAll(Run, True);
        Phase1DataAndAudioTests.RunAll(Run, True);
        Phase5MobileUxTests.RunAll(Run, True);
        Phase4EffectsTests.RunAll(Run, True);
        Phase3GpuTests.RunAll(Run, True);
        AdminCoreTests.RunAll(Run, True);
        S6RulesTests.RunAll(Run, True);

        Console.WriteLine();
        Console.WriteLine($"Summary: {_passed} passed, {_failed} failed.");
        Environment.ExitCode = _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static void Equal<T>(T expected, T actual, string label)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{label}: expected {expected}, got {actual}");
    }

    private static void True(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private static void TestDarkKnightScreenshotValues()
    {
        // Screenshot: Dark Knight Lv.400, STR 173, AGI 162, VIT 157, ENE 207, CMD 0
        const CharacterClassNumber dk = CharacterClassNumber.DarkKnight;
        var d = CharacterStatCalculator.CalculateAll(dk, 400, 173, 162, 157, 207, 0, equipAtkSpeedBonus: 20);

        Equal(1304u, d.MaxHealth, "DK MaxHP");
        Equal(416u, d.MaxMana, "DK MaxMP (pure formula)"); // 20 + 399/2 + (207-10) = 416
        Equal(54, d.Defense, "DK Defense");
        Equal(2286, d.PvMAttackRate, "DK PvM Attack Rate");
        Equal(28, d.PhysicalMinDamage, "DK Base Phys Min");
        Equal(43, d.PhysicalMaxDamage, "DK Base Phys Max");
        Equal((ushort)30, d.AttackSpeed, "DK AttackSpeed (AGI 162/15 + Short Sword 20)");
        Equal((ushort)30, d.MagicSpeed, "DK MagicSpeed");
        True(d.MaxShield > 6000u, $"DK MaxSD should be >6000 at Lv.400, got {d.MaxShield}");
        Equal(6199u, d.MaxShield, "DK MaxSD formula");
    }

    private static void TestDarkKnightAttackSpeedScaling()
    {
        const CharacterClassNumber dk = CharacterClassNumber.DarkKnight;
        ushort base162 = CharacterStatCalculator.CalculateAttackSpeed(dk, 162, equipmentBonus: 20);
        ushort base165 = CharacterStatCalculator.CalculateAttackSpeed(dk, 165, equipmentBonus: 20);
        ushort base312 = CharacterStatCalculator.CalculateAttackSpeed(dk, 312, equipmentBonus: 20);

        Equal((ushort)30, base162, "AGI 162");
        Equal((ushort)31, base165, "AGI 165 (+1)");
        Equal((ushort)40, base312, "AGI 312 (+10)");
        Equal(1, base165 - base162, "Delta 162->165");
        Equal(10, base312 - base162, "Delta 162->312");
    }

    private static void TestAllClassFamilies()
    {
        var cases = new[]
        {
            (Cls: CharacterClassNumber.DarkWizard, ExpectedSpeedAt100: (ushort)10, ExpectedDefAt100: 25, HasMagic: true, HasPhys: false),
            (Cls: CharacterClassNumber.DarkKnight, ExpectedSpeedAt100: (ushort)6, ExpectedDefAt100: 33, HasMagic: false, HasPhys: true),
            (Cls: CharacterClassNumber.FairyElf, ExpectedSpeedAt100: (ushort)2, ExpectedDefAt100: 10, HasMagic: false, HasPhys: true),
            (Cls: CharacterClassNumber.MagicGladiator, ExpectedSpeedAt100: (ushort)6, ExpectedDefAt100: 20, HasMagic: true, HasPhys: true),
            (Cls: CharacterClassNumber.DarkLord, ExpectedSpeedAt100: (ushort)10, ExpectedDefAt100: 14, HasMagic: false, HasPhys: true),
            (Cls: CharacterClassNumber.Summoner, ExpectedSpeedAt100: (ushort)5, ExpectedDefAt100: 25, HasMagic: true, HasPhys: false),
            (Cls: CharacterClassNumber.RageFighter, ExpectedSpeedAt100: (ushort)11, ExpectedDefAt100: 14, HasMagic: false, HasPhys: true),
        };

        foreach (var c in cases)
        {
            var b = CharacterStatCalculator.GetBaseStats(c.Cls);
            var d = CharacterStatCalculator.CalculateAll(c.Cls, 100, 100, 100, 100, 100, 50);

            Equal(c.ExpectedSpeedAt100, d.AttackSpeed, $"{c.Cls} AttackSpeed@100");
            Equal(c.ExpectedSpeedAt100, d.MagicSpeed, $"{c.Cls} MagicSpeed@100");
            Equal(c.ExpectedDefAt100, d.Defense, $"{c.Cls} Defense@100");
            True(d.MaxHealth > 0, $"{c.Cls} MaxHealth > 0");
            True(d.MaxMana > 0, $"{c.Cls} MaxMana > 0");
            True(d.MaxAbility > 0, $"{c.Cls} MaxAbility > 0");
            True(d.MaxShield > 500, $"{c.Cls} MaxShield > 500 at Lv.100");
            True(d.PvMAttackRate > 0, $"{c.Cls} PvMAttackRate > 0");
            True(d.PvMDefenseRate > 0, $"{c.Cls} PvMDefenseRate > 0");
            True(d.PvPAttackRate > 0, $"{c.Cls} PvPAttackRate > 0");
            True(d.PvPDefenseRate > 0, $"{c.Cls} PvPDefenseRate > 0");
            True(c.HasPhys ? d.PhysicalMaxDamage > 0 : d.PhysicalMaxDamage == 0, $"{c.Cls} HasPhys");
            True(c.HasMagic ? d.MagicalMaxDamage > 0 : d.MagicalMaxDamage == 0, $"{c.Cls} HasMagic");
            True(b.Strength > 0 && b.Agility > 0 && b.Vitality > 0 && b.Energy > 0, $"{c.Cls} base stats positive");
        }
    }

    private static void TestTryApplyStatDelta()
    {
        var state = new CharacterState(NullLoggerFactory.Instance)
        {
            Class = CharacterClassNumber.DarkKnight,
            Level = 400,
            Strength = 173,
            Agility = 162,
            Vitality = 157,
            Energy = 207,
            Leadership = 0,
            LevelUpPoints = 500
        };
        CharacterStatCalculator.RecalculateDerivedOffline(state);
        uint initialSd = state.MaximumShield;
        ushort initialSpeed = state.AttackSpeed;
        Equal((ushort)10, initialSpeed, "Initial unarmed DK speed");

        int speedEvents = 0;
        state.AttackSpeedsChanged += () => speedEvents++;

        // Adding 3 AGI (162 -> 165) must increase AttackSpeed by +1 and fire event.
        True(CharacterStatCalculator.TryApplyStatDelta(state, CharacterStatAttribute.Agility, 3, out _), "Add 3 AGI");
        Equal((ushort)165, state.Agility, "AGI after +3");
        Equal((ushort)497, state.LevelUpPoints, "Points after +3");
        Equal((ushort)11, state.AttackSpeed, "Speed after +3 AGI");
        Equal((ushort)11, state.MagicSpeed, "MagicSpeed after +3 AGI");
        True(speedEvents >= 1, "AttackSpeedsChanged fired on +3 AGI");
        True(state.MaximumShield > initialSd, "MaxSD increased after +3 AGI");

        // Adding 150 AGI (165 -> 315) must increase AttackSpeed by +10 (11 -> 21).
        True(CharacterStatCalculator.TryApplyStatDelta(state, CharacterStatAttribute.Agility, 150, out _), "Add 150 AGI");
        Equal((ushort)21, state.AttackSpeed, "Speed after +150 AGI");

        // Subtracting 153 AGI refunds back to 162 and restores pool.
        True(CharacterStatCalculator.TryApplyStatDelta(state, CharacterStatAttribute.Agility, -153, out _), "Sub 153 AGI");
        Equal((ushort)162, state.Agility, "AGI restored to 162");
        Equal((ushort)500, state.LevelUpPoints, "Points refunded to 500");
        Equal((ushort)10, state.AttackSpeed, "Speed restored to 10");

        // Cannot subtract below base stat (DK base AGI = 20).
        int maxSub = CharacterStatCalculator.GetMaxSubtractablePoints(state, CharacterStatAttribute.Agility);
        Equal(142, maxSub, "DK max subtractable AGI from 162");
        True(!CharacterStatCalculator.TryApplyStatDelta(state, CharacterStatAttribute.Agility, -143, out _), "Block sub below base");

        // Cannot add 0 or more than available points.
        True(!CharacterStatCalculator.TryApplyStatDelta(state, CharacterStatAttribute.Strength, 0, out _), "Block 0 delta");
        True(!CharacterStatCalculator.TryApplyStatDelta(state, CharacterStatAttribute.Strength, 501, out _), "Block over pool");

        // Non-DL cannot touch Leadership.
        True(!CharacterStatCalculator.TryApplyStatDelta(state, CharacterStatAttribute.Leadership, 1, out _), "Block Leadership on DK");
    }

    private static void TestStatHintLines()
    {
        CharacterClassNumber[] all =
        {
            CharacterClassNumber.DarkWizard,
            CharacterClassNumber.DarkKnight,
            CharacterClassNumber.FairyElf,
            CharacterClassNumber.MagicGladiator,
            CharacterClassNumber.DarkLord,
            CharacterClassNumber.Summoner,
            CharacterClassNumber.RageFighter
        };

        foreach (var cls in all)
        {
            string[] lines = CharacterStatCalculator.GetStatHintLines(cls);
            True(lines.Length >= 3, $"{cls} should have at least 3 hint lines");
            foreach (var line in lines)
            {
                True(!string.IsNullOrWhiteSpace(line), $"{cls} hint line should be non-empty");
            }
        }
    }

    private static void TestItemLevelBonus()
    {
        Equal(0, CharacterStatCalculator.CalculateItemLevelBonus(0), "+0");
        Equal(27, CharacterStatCalculator.CalculateItemLevelBonus(9), "+9");
        Equal(31, CharacterStatCalculator.CalculateItemLevelBonus(10), "+10");
        Equal(66, CharacterStatCalculator.CalculateItemLevelBonus(15), "+15");
    }

    private static void TestIncrementStatAgility()
    {
        var state = new CharacterState(NullLoggerFactory.Instance)
        {
            Class = CharacterClassNumber.DarkKnight,
            Agility = 162
        };
        state.RecalculateAttackSpeeds();
        Equal((ushort)10, state.AttackSpeed, "Before IncrementStat");

        int fired = 0;
        state.AttackSpeedsChanged += () => fired++;
        state.IncrementStat(CharacterStatAttribute.Agility, 3);
        Equal((ushort)11, state.AttackSpeed, "After IncrementStat(+3 AGI)");
        Equal(1, fired, "Event fired once");
    }
}
