using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Client.Data.BMD;
using Client.Main.Controls.UI.Game.Skills;
using Client.Main.Core;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Xna.Framework;
using MUnique.OpenMU.Network.Packets;

internal static class SkillAssignmentTests
{
    private static SkillBMD MakeSkill(
        string name,
        byte[] requireClass,
        ushort reqLevel = 1,
        int reqStr = 0,
        int reqDex = 0,
        int reqEne = 0,
        ushort reqCmd = 0,
        ushort mana = 0,
        ushort ag = 0,
        int delayMs = 0,
        ushort magicIcon = 0,
        byte skillUseType = 0)
    {
        var s = new SkillBMD
        {
            Name = name,
            RequiredLevel = reqLevel,
            RequiredStrength = reqStr,
            RequiredDexterity = reqDex,
            RequiredEnergy = reqEne,
            RequiredLeadership = reqCmd,
            ManaCost = mana,
            AbilityGaugeCost = ag,
            Delay = delayMs,
            MagicIcon = magicIcon,
            SkillUseType = skillUseType
        };
        Array.Copy(requireClass, s.RequireClass, Math.Min(requireClass.Length, s.RequireClass.Length));
        return s;
    }

    private static Dictionary<int, SkillBMD> BuildFixtureSkills() => new()
    {
        // [DW, DK, FE, MG, DL, SUM, RF]
        [4] = MakeSkill("Fire Ball", [1, 0, 0, 1, 0, 0, 0], mana: 5),
        [9] = MakeSkill("Evil Spirit", [1, 0, 0, 1, 0, 0, 0], reqLevel: 50, mana: 90),
        [15] = MakeSkill("Teleport Ally", [2, 0, 0, 0, 0, 0, 0], mana: 90),
        [16] = MakeSkill("Soul Barrier", [2, 0, 0, 0, 0, 0, 0], mana: 70),
        [17] = MakeSkill("Energy Ball", [1, 0, 0, 1, 0, 0, 0], mana: 1),
        [18] = MakeSkill("Defense", [0, 1, 0, 0, 0, 0, 0], mana: 30),
        [22] = MakeSkill("Cyclone", [0, 0, 0, 0, 0, 0, 0], mana: 9), // common weapon skill
        [24] = MakeSkill("Triple Shot", [0, 0, 1, 0, 0, 0, 0], mana: 5),
        [26] = MakeSkill("Heal", [0, 0, 1, 0, 0, 0, 0], mana: 20),
        [41] = MakeSkill("Twisting Slash", [0, 1, 0, 1, 0, 0, 0], reqLevel: 80, mana: 10, ag: 10),
        [43] = MakeSkill("Death Stab", [0, 2, 0, 0, 0, 0, 0], reqLevel: 160, mana: 15, ag: 12),
        [47] = MakeSkill("Impale", [0, 1, 0, 1, 0, 0, 0], mana: 8),
        [51] = MakeSkill("Ice Arrow", [0, 0, 2, 0, 0, 0, 0], reqDex: 646, mana: 10),
        [55] = MakeSkill("Fire Slash", [0, 0, 0, 1, 0, 0, 0], reqStr: 596, mana: 15),
        [61] = MakeSkill("Fire Burst", [0, 0, 0, 0, 1, 0, 0], mana: 25),
        [62] = MakeSkill("Earthshake", [0, 0, 0, 0, 1, 0, 0], mana: 40),
        [78] = MakeSkill("Fire Scream", [0, 0, 0, 0, 1, 0, 0], mana: 65, reqCmd: 100),
        [214] = MakeSkill("Drain Life", [0, 0, 0, 0, 0, 1, 0], mana: 50),
        [218] = MakeSkill("Berserker", [0, 0, 0, 0, 0, 1, 0], mana: 100),
        [260] = MakeSkill("Killing Blow", [0, 0, 0, 0, 0, 0, 1], mana: 12, delayMs: 1200),
        [264] = MakeSkill("Dragon Roar", [0, 0, 0, 0, 0, 0, 1], mana: 25),
        [337] = MakeSkill("Strike of Destruction Master", [0, 3, 0, 0, 0, 0, 0], reqLevel: 400, mana: 35, magicIcon: 12, skillUseType: 3)
    };

    private static CharacterState CreateState(string name, CharacterClassNumber cls, ushort level = 400, ushort str = 1000, ushort dex = 1000, ushort ene = 1000, ushort cmd = 500)
    {
        var state = new CharacterState(NullLoggerFactory.Instance);
        state.UpdateCoreCharacterInfo(1, name, cls, level, 130, 130, 0);
        state.UpdateStats(str, dex, 500, ene, cmd);
        state.UpdateMaximumManaAbility(1000, 1000);
        state.UpdateCurrentManaAbility(1000, 1000);
        return state;
    }

    public static void RunAll(Action<string, Action> run, Action<bool, string> isTrue)
    {
        run("All 18 classes map to valid RequireClass slot (0..6) and evolution tier (1..3)", () =>
        {
            var expected = new (CharacterClassNumber Cls, int BaseIdx, byte Tier)[]
            {
                (CharacterClassNumber.DarkWizard, 0, 1),
                (CharacterClassNumber.SoulMaster, 0, 2),
                (CharacterClassNumber.GrandMaster, 0, 3),
                (CharacterClassNumber.DarkKnight, 1, 1),
                (CharacterClassNumber.BladeKnight, 1, 2),
                (CharacterClassNumber.BladeMaster, 1, 3),
                (CharacterClassNumber.FairyElf, 2, 1),
                (CharacterClassNumber.MuseElf, 2, 2),
                (CharacterClassNumber.HighElf, 2, 3),
                (CharacterClassNumber.MagicGladiator, 3, 1),
                (CharacterClassNumber.DuelMaster, 3, 3),
                (CharacterClassNumber.DarkLord, 4, 1),
                (CharacterClassNumber.LordEmperor, 4, 3),
                (CharacterClassNumber.Summoner, 5, 1),
                (CharacterClassNumber.BloodySummoner, 5, 2),
                (CharacterClassNumber.DimensionMaster, 5, 3),
                (CharacterClassNumber.RageFighter, 6, 1),
                (CharacterClassNumber.FistMaster, 6, 3),
            };

            foreach (var (cls, baseIdx, tier) in expected)
            {
                isTrue(SkillEligibilityService.GetBaseClassIndex(cls) == baseIdx, $"{cls} baseIdx");
                isTrue(SkillEligibilityService.GetClassEvolutionTier(cls) == tier, $"{cls} tier");
            }
        });

        run("All 7 base classes strictly filter exclusive skills and enforce evolution inheritance", () =>
        {
            SkillDatabase.SetSkillDefinitions(BuildFixtureSkills());

            void VerifyClass(CharacterClassNumber cls, ushort[] allowed, ushort[] forbidden)
            {
                var st = CreateState($"Hero_{cls}", cls);
                // Give hero ALL skills to verify strict class filtering (even if server/corrupt save had wrong-class skill)
                foreach (var id in allowed.Concat(forbidden))
                    st.AddOrUpdateSkill(new SkillEntryState { SkillId = id, SkillLevel = 1 });

                var eligible = SkillEligibilityService.GetEligibleSkillsForPicker(st).Select(s => s.SkillId).ToHashSet();
                foreach (var id in allowed)
                    isTrue(eligible.Contains(id), $"{cls} should allow skill {id}");
                foreach (var id in forbidden)
                    isTrue(!eligible.Contains(id), $"{cls} must NOT allow skill {id}");
            }

            VerifyClass(CharacterClassNumber.DarkWizard, [4, 9, 17, 22], [16, 24, 41, 43, 55, 61, 214, 260, 337]);
            VerifyClass(CharacterClassNumber.SoulMaster, [4, 9, 15, 16, 17], [24, 41, 43, 61, 214, 260]);
            VerifyClass(CharacterClassNumber.DarkKnight, [18, 22, 41, 47], [4, 9, 24, 43, 55, 61, 214, 260, 337]);
            VerifyClass(CharacterClassNumber.BladeKnight, [18, 22, 41, 43, 47], [4, 24, 61, 214, 260, 337]);
            VerifyClass(CharacterClassNumber.BladeMaster, [18, 22, 41, 43, 47, 337], [4, 24, 61, 214, 260]);
            VerifyClass(CharacterClassNumber.FairyElf, [22, 24, 26], [4, 9, 41, 51, 61, 214, 260]);
            VerifyClass(CharacterClassNumber.MuseElf, [22, 24, 26, 51], [4, 41, 61, 214, 260]);
            VerifyClass(CharacterClassNumber.MagicGladiator, [4, 9, 17, 22, 41, 47, 55], [16, 24, 43, 61, 214, 260]);
            VerifyClass(CharacterClassNumber.DarkLord, [22, 61, 62, 78], [4, 24, 41, 214, 260]);
            VerifyClass(CharacterClassNumber.Summoner, [22, 214, 218], [4, 24, 41, 61, 260]);
            VerifyClass(CharacterClassNumber.RageFighter, [22, 260, 264], [4, 24, 41, 61, 214]);
        });

        run("Unlearned skills and unmet level/stat requirements are rejected", () =>
        {
            SkillDatabase.SetSkillDefinitions(BuildFixtureSkills());
            var dk = CreateState("LowDK", CharacterClassNumber.DarkKnight, level: 40, str: 100, dex: 100, ene: 100, cmd: 0);
            dk.AddOrUpdateSkill(new SkillEntryState { SkillId = 41, SkillLevel = 1 }); // reqLevel 80
            isTrue(SkillEligibilityService.CheckAssignable(dk, 18) == SkillEligibilityResult.NotLearned, "unlearned blocked");
            isTrue(SkillEligibilityService.CheckAssignable(dk, 41) == SkillEligibilityResult.InsufficientLevel, "low level blocked");

            var dl = CreateState("LowDL", CharacterClassNumber.DarkLord, level: 200, str: 200, dex: 200, ene: 200, cmd: 50);
            dl.AddOrUpdateSkill(new SkillEntryState { SkillId = 78, SkillLevel = 1 }); // reqCmd 100
            isTrue(SkillEligibilityService.CheckAssignable(dl, 78) == SkillEligibilityResult.InsufficientLeadership, "low cmd blocked");

            var me = CreateState("LowME", CharacterClassNumber.MuseElf, level: 200, str: 200, dex: 300, ene: 100, cmd: 0);
            me.AddOrUpdateSkill(new SkillEntryState { SkillId = 51, SkillLevel = 1 }); // reqDex 646
            isTrue(SkillEligibilityService.CheckAssignable(me, 51) == SkillEligibilityResult.InsufficientDexterity, "low dex blocked");
        });

        run("Runtime checks enforce weapon, shield, mount, Dark Horse, party, Mana, AG, SafeZone, and cooldown", () =>
        {
            SkillDatabase.SetSkillDefinitions(BuildFixtureSkills());
            var dk = CreateState("GearDK", CharacterClassNumber.DarkKnight);
            dk.AddOrUpdateSkill(new SkillEntryState { SkillId = 41, SkillLevel = 1 }); // Twisting Slash
            dk.AddOrUpdateSkill(new SkillEntryState { SkillId = 18, SkillLevel = 1 }); // Defense
            isTrue(SkillEligibilityService.CanUseSkillNow(dk, 41) == SkillEligibilityResult.MissingWeapon, "Twisting Slash needs melee weapon");
            isTrue(SkillEligibilityService.CanUseSkillNow(dk, 18) == SkillEligibilityResult.MissingShield, "Defense needs shield");

            var sword = OfflineItemCodec.EncodeExtended(0, 1, 0, 22, 0, 0, false, true);
            var shield = OfflineItemCodec.EncodeExtended(6, 0, 0, 22, 0, 0, false, false);
            dk.AddOrUpdateInventoryItem(OfflineItemCodec.SlotRightHand, sword);
            dk.AddOrUpdateInventoryItem(OfflineItemCodec.SlotLeftHand, shield);
            isTrue(SkillEligibilityService.CanUseSkillNow(dk, 41) == SkillEligibilityResult.Ok, "Twisting Slash ok with sword");
            isTrue(SkillEligibilityService.CanUseSkillNow(dk, 18) == SkillEligibilityResult.Ok, "Defense ok with shield");
            isTrue(SkillEligibilityService.CanUseSkillNow(dk, 41, isInSafeZone: true) == SkillEligibilityResult.InSafeZone, "SafeZone blocked");
            isTrue(SkillEligibilityService.CanUseSkillNow(dk, 41, isOnCooldown: true) == SkillEligibilityResult.OnCooldown, "Cooldown blocked");
            isTrue(SkillEligibilityService.CanUseSkillNow(dk, 41, isHeroDead: true) == SkillEligibilityResult.Dead, "Dead blocked");

            dk.UpdateCurrentManaAbility(2, 1000);
            isTrue(SkillEligibilityService.CanUseSkillNow(dk, 41) == SkillEligibilityResult.InsufficientMana, "Mana blocked");
            dk.UpdateCurrentManaAbility(1000, 2);
            isTrue(SkillEligibilityService.CanUseSkillNow(dk, 41) == SkillEligibilityResult.InsufficientAg, "AG blocked");

            var dl = CreateState("HorseDL", CharacterClassNumber.DarkLord);
            dl.AddOrUpdateSkill(new SkillEntryState { SkillId = 62, SkillLevel = 1 }); // Earthshake
            isTrue(SkillEligibilityService.CanUseSkillNow(dl, 62) == SkillEligibilityResult.MissingDarkHorse, "Earthshake needs Dark Horse");
            var horse = OfflineItemCodec.EncodeExtended(13, 4, 0, 255, 0, 0, false, false);
            dl.AddOrUpdateInventoryItem(OfflineItemCodec.SlotPet, horse);
            isTrue(SkillEligibilityService.CanUseSkillNow(dl, 62) == SkillEligibilityResult.Ok, "Earthshake ok with Dark Horse");

            var elf = CreateState("BowElf", CharacterClassNumber.FairyElf);
            elf.AddOrUpdateSkill(new SkillEntryState { SkillId = 24, SkillLevel = 1 }); // Triple Shot
            isTrue(SkillEligibilityService.CanUseSkillNow(elf, 24) == SkillEligibilityResult.MissingWeapon, "Triple Shot needs bow");
            var bow = OfflineItemCodec.EncodeExtended(4, 0, 0, 20, 0, 0, false, true);
            elf.AddOrUpdateInventoryItem(OfflineItemCodec.SlotRightHand, bow);
            isTrue(SkillEligibilityService.CanUseSkillNow(elf, 24) == SkillEligibilityResult.Ok, "Triple Shot ok with bow");

            var sm = CreateState("PartySM", CharacterClassNumber.SoulMaster);
            sm.AddOrUpdateSkill(new SkillEntryState { SkillId = 15, SkillLevel = 1 }); // Teleport Ally
            isTrue(SkillEligibilityService.CanUseSkillNow(sm, 15, hasParty: false) == SkillEligibilityResult.NoParty, "Teleport Ally needs party");
            isTrue(SkillEligibilityService.CanUseSkillNow(sm, 15, hasParty: true) == SkillEligibilityResult.Ok, "Teleport Ally ok in party");
        });

        run("SkillIconAtlas maps Main 5.2 skill IDs to exact atlases/cells and preserves aspect ratio", () =>
        {
            var energyBall = SkillIconAtlas.ResolveCoord(17, 0, 0, usable: true);
            isTrue(energyBall.Atlas == SkillIconAtlasType.Skill1 && energyBall.Column == 0 && energyBall.Row == 2 && energyBall.AtlasPath == "Interface/newui_skill.jpg", "Energy Ball cell (0,2)");

            var energyBallGrey = SkillIconAtlas.ResolveCoord(17, 0, 0, usable: false);
            isTrue(energyBallGrey.AtlasPath == "Interface/newui_non_skill.jpg", "Energy Ball grey atlas");

            var fenrir = SkillIconAtlas.ResolveCoord(76, 0, 0, usable: true);
            isTrue(fenrir.Atlas == SkillIconAtlasType.Command && fenrir.Column == 4 && fenrir.Row == 0, "Fenrir Plasma Storm");

            var drainLife = SkillIconAtlas.ResolveCoord(214, 0, 0, usable: true);
            isTrue(drainLife.Atlas == SkillIconAtlasType.Skill2 && drainLife.Column == 0 && drainLife.Row == 3, "Drain Life (0,3)");

            var killingBlow = SkillIconAtlas.ResolveCoord(260, 0, 0, usable: true);
            isTrue(killingBlow.Atlas == SkillIconAtlasType.Skill3 && killingBlow.Column == 0 && killingBlow.Row == 0, "Killing Blow (0,0)");

            var master = SkillIconAtlas.ResolveCoord(337, 27, 3, usable: true);
            isTrue(master.Atlas == SkillIconAtlasType.Master && master.Column == 2 && master.Row == 1 && master.AtlasPath == "Interface/new_Master_Icon.jpg", "Master skill (2,1)");

            var rect2x = SkillIconAtlas.ComputeSourceRect(energyBall, 512, 512);
            isTrue(rect2x.X == 0 && rect2x.Y == 112 && rect2x.Width == 40 && rect2x.Height == 56, "HD 2x atlas scaling");

            var fit = SkillIconAtlas.ComputeAspectFitRect(new Rectangle(0, 0, 100, 100), 20, 28, 1f);
            isTrue(fit.Height == 100 && fit.Width == 71 && fit.X == 14 && fit.Y == 0, $"20:28 aspect ratio preserved (got {fit})");
        });

        run("SkillSlotConfigStore persists per character, prevents duplicates, and re-validates on class change", () =>
        {
            SkillDatabase.SetSkillDefinitions(BuildFixtureSkills());
            string tmpPath = Path.Combine(Path.GetTempPath(), $"mu_skill_slots_test_{Guid.NewGuid():N}.json");
            try
            {
                var dkSlots = new ushort[SkillSlotConfigStore.TotalSlots];
                dkSlots[0] = 41;
                dkSlots[1] = 18;
                int moved = SkillSlotConfigStore.AssignSlotUnique(dkSlots, 3, 41);
                isTrue(moved == 0 && dkSlots[0] == 0 && dkSlots[3] == 41, "AssignSlotUnique moves existing skill");

                isTrue(SkillSlotConfigStore.Save("KnightOne", CharacterClassNumber.DarkKnight, dkSlots, NullLogger.Instance, tmpPath), "Save DK");

                var dwSlots = new ushort[SkillSlotConfigStore.TotalSlots];
                dwSlots[0] = 4;
                dwSlots[1] = 17;
                isTrue(SkillSlotConfigStore.Save("WizardOne", CharacterClassNumber.DarkWizard, dwSlots, NullLogger.Instance, tmpPath), "Save DW");

                var loadedDkState = CreateState("KnightOne", CharacterClassNumber.DarkKnight);
                loadedDkState.AddOrUpdateSkill(new SkillEntryState { SkillId = 41, SkillLevel = 1 });
                loadedDkState.AddOrUpdateSkill(new SkillEntryState { SkillId = 18, SkillLevel = 1 });
                var loadedDk = SkillSlotConfigStore.Load("KnightOne", CharacterClassNumber.DarkKnight, loadedDkState, NullLogger.Instance, tmpPath);
                isTrue(loadedDk[3] == 41 && loadedDk[1] == 18 && loadedDk[0] == 0, "Loaded DK matches saved slots");

                var loadedDwState = CreateState("WizardOne", CharacterClassNumber.DarkWizard);
                loadedDwState.AddOrUpdateSkill(new SkillEntryState { SkillId = 4, SkillLevel = 1 });
                loadedDwState.AddOrUpdateSkill(new SkillEntryState { SkillId = 17, SkillLevel = 1 });
                var loadedDw = SkillSlotConfigStore.Load("WizardOne", CharacterClassNumber.DarkWizard, loadedDwState, NullLogger.Instance, tmpPath);
                isTrue(loadedDw[0] == 4 && loadedDw[1] == 17, "DW isolated from DK");

                // Simulate KnightOne somehow switching to DarkWizard — DK-only skills must be purged automatically
                var changedClass = CreateState("KnightOne", CharacterClassNumber.DarkWizard);
                changedClass.AddOrUpdateSkill(new SkillEntryState { SkillId = 41, SkillLevel = 1 });
                changedClass.AddOrUpdateSkill(new SkillEntryState { SkillId = 18, SkillLevel = 1 });
                var revalidated = SkillSlotConfigStore.Load("KnightOne", CharacterClassNumber.DarkWizard, changedClass, NullLogger.Instance, tmpPath);
                isTrue(revalidated.All(id => id == 0), "Invalid class skills cleared after class change");
            }
            finally
            {
                if (File.Exists(tmpPath))
                    File.Delete(tmpPath);
            }
        });
    }
}
