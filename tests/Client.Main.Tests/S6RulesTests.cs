#nullable enable
using System;
using Client.Main.Core;
using Client.Main.Core.S6;
using MUnique.OpenMU.Network.Packets;

internal static class S6RulesTests
{
    public static void RunAll(Action<string, Action> run, Action<bool, string> isTrue)
    {
        run("S6 EXP curve matches Webzen Season 6 (Lv1/2/3/256/400)", () =>
        {
            isTrue(S6ExperienceTable.GetCumulativeExpForLevel(1) == 0UL, "Lv1 cumulative EXP must be 0");
            isTrue(S6ExperienceTable.GetCumulativeExpForLevel(2) == 100UL, "Lv2 cumulative EXP must be 100");
            isTrue(S6ExperienceTable.GetCumulativeExpForLevel(3) == 440UL, "Lv3 cumulative EXP must be 440");
            isTrue(S6ExperienceTable.GetCumulativeExpForLevel(400) == 3_822_148_080UL, "Lv400 cumulative EXP must be 3,822,148,080");
            isTrue(S6ExperienceTable.GetRequiredExpForNextLevel(400) == 3_892_250_000UL, "Lv400 next-EXP display / Master baseline must be 3,892,250,000");
            isTrue(S6ExperienceTable.GetRequiredExpForNextLevel(1) == 100UL, "Req next exp at Lv1 must be 100");
            isTrue(S6ExperienceTable.GetDeltaExpForLevel(1) == 100UL, "Delta exp Lv1->2 must be 100");
            isTrue(S6ExperienceTable.GetDeltaExpForLevel(2) == 340UL, "Delta exp Lv2->3 must be 340");
        });

        run("S6 Master Level EXP curve is monotonic and starts > 0", () =>
        {
            ulong ml1 = S6ExperienceTable.GetCumulativeMasterExpForLevel(1);
            ulong ml2 = S6ExperienceTable.GetCumulativeMasterExpForLevel(2);
            ulong ml200 = S6ExperienceTable.GetCumulativeMasterExpForLevel(200);
            isTrue(ml1 > 0UL, "ML1 EXP must be > 0");
            isTrue(ml2 > ml1, "ML2 EXP must be > ML1");
            isTrue(ml200 > ml2, "ML200 EXP must be > ML2");
            isTrue(S6ExperienceTable.CalculateMasterMonsterExperience(94, 400) == 0UL, "Monster Lv94 must give 0 Master EXP");
            isTrue(S6ExperienceTable.CalculateMasterMonsterExperience(96, 400) > 0UL, "Monster Lv96 must give > 0 Master EXP");
        });

        run("S6 class level-up points and starter spawns", () =>
        {
            isTrue(S6ClassRules.GetLevelUpPoints(CharacterClassNumber.DarkKnight) == 5, "DK gives 5 pts/level");
            isTrue(S6ClassRules.GetLevelUpPoints(CharacterClassNumber.DarkKnight, hasMarlonQuest: true) == 6, "DK with Marlon gives 6 pts/level");
            isTrue(S6ClassRules.GetLevelUpPoints(CharacterClassNumber.BladeMaster) == 6, "BM gives 6 pts/level");
            isTrue(S6ClassRules.GetLevelUpPoints(CharacterClassNumber.MagicGladiator) == 7, "MG gives 7 pts/level");
            isTrue(S6ClassRules.GetLevelUpPoints(CharacterClassNumber.DarkLord) == 7, "DL gives 7 pts/level");
            isTrue(S6ClassRules.GetLevelUpPoints(CharacterClassNumber.RageFighter) == 7, "RF gives 7 pts/level");
            isTrue(S6ClassRules.GetStarterSpawn(CharacterClassNumber.FairyElf).MapId == 3, "Elf spawns in Noria (3)");
            isTrue(S6ClassRules.GetStarterSpawn(CharacterClassNumber.Summoner).MapId == 51, "Summoner spawns in Elbeland (51)");
            isTrue(S6ClassRules.GetStarterSpawn(CharacterClassNumber.DarkKnight).MapId == 0, "DK spawns in Lorencia (0)");
        });

        run("S6 Webzen 1x defaults and strict movement rule", () =>
        {
            isTrue(Math.Abs(S6GameRules.ExperienceRate - 1.0) < 0.0001, "EXP rate default must be 1.0x");
            isTrue(Math.Abs(S6GameRules.DropRate - 1.0) < 0.0001, "Drop rate default must be 1.0x");
            isTrue(Math.Abs(S6GameRules.ZenRate - 1.0) < 0.0001, "Zen rate default must be 1.0x");
            isTrue(!S6GameRules.AllowRunWithoutGear, "Strict S6 forbids running without gear");
            isTrue(S6GameRules.ClampAddZen(1_999_999_990u, 100u) == S6GameRules.MaxZen, "Zen must clamp at 2,000,000,000");
            isTrue(OfflineSaveService.DefaultLevel == 1, "Default offline level must be 1");
            isTrue(OfflineSaveService.DefaultLevelUpPoints == 0, "Default offline level-up points must be 0");
            isTrue(OfflineSaveService.DefaultZen == 0u, "Default offline Zen must be 0");
        });

        run("S6 monster stats, PvM hit/miss, potion %, and 1x drops", () =>
        {
            isTrue(S6MonsterDatabase.TryGet(0, out var bull) && bull != null && bull.Level == 6 && bull.MaxHealth == 100u, "Bull Fighter must match Webzen S6 Lv6 / 100 HP");
            isTrue(S6MonsterDatabase.TryGet(3, out var spider) && spider != null && spider.Level == 2 && spider.MaxHealth == 30u, "Spider must match Webzen S6 Lv2 / 30 HP");
            isTrue(S6MonsterDatabase.GetSpawnsForMap(0).Count > 0, "Lorencia must have S6 spawns");
            isTrue(S6MonsterDatabase.GetSpawnsForMap(3).Count > 0, "Noria must have S6 spawns");
            isTrue(S6MonsterDatabase.GetSpawnsForMap(51).Count > 0, "Elbeland must have S6 spawns");

            isTrue(S6CombatRules.CalculateHitChancePercent(100, 100) == 5, "Equal/higher defRate must yield 5% hit floor");
            isTrue(S6CombatRules.CalculateHitChancePercent(100, 50) == 50, "DefRate 50 vs AtkRate 100 must yield 50% hit");
            isTrue(S6CombatRules.CalculatePvMDamageReduction(20, 10, 10) == 15, "20 raw - 10/2 def = 15");
            isTrue(S6CombatRules.GetHealingPotionPercent(14, 0) == 10, "Apple heals 10%");
            isTrue(S6CombatRules.GetHealingPotionPercent(14, 3) == 40, "Large Healing Potion heals 40%");

            // Deterministic drop test: low-level Lorencia spider (Lv2) must never drop Jewels at 1x Webzen rules.
            var rng = new Random(12345);
            int jewelDrops = 0;
            for (int i = 0; i < 5000; i++)
            {
                var d = S6DropTable.RollDrop(monsterLevel: 2, maxItemLevel: 0, rng: rng);
                if (d.Kind == S6DropKind.Jewel)
                    jewelDrops++;
            }
            isTrue(jewelDrops == 0, "Lv2 Spider must never drop Jewels in Webzen S6");
        });

        run("S6 monster EXP scales down for high-level players", () =>
        {
            ulong expAtLv6 = S6ExperienceTable.CalculateMonsterExperience(monsterLevel: 6, playerLevel: 6);
            ulong expAtLv100 = S6ExperienceTable.CalculateMonsterExperience(monsterLevel: 6, playerLevel: 100);
            isTrue(expAtLv6 > expAtLv100, "Lv100 player must receive less EXP from Lv6 monster than Lv6 player");
            isTrue(expAtLv100 >= 1UL, "Minimum EXP must be >= 1");
        });
    }
}
