using Client.Data.BMD;
using Client.Main.Controllers;
using Client.Main.Core.Utilities;

internal static class Phase4EffectsTests
{
    public static void RunAll(Action<string, Action> run, Action<bool, string> isTrue)
    {
        run("ItemVisualRules remaps wings, jewels, arrows, and +15 gear levels", () => TestItemVisualRules(isTrue));
        run("EffectsController clears and prunes active effects safely", () => TestEffectsControllerCleanup(isTrue));
        run("SkillDefinitions preserves existing sounds and adds S6/Master entries", () => TestSkillDefinitions(isTrue));
    }

    private static void TestItemVisualRules(Action<bool, string> isTrue)
    {
        isTrue(ItemVisualRules.GetRenderLevel(0, 0, 15) == 15, "Sword +15 should stay level 15");
        isTrue(ItemVisualRules.GetRenderLevel(12, 0, 13) == 0, "Wings should not glow from level");
        isTrue(ItemVisualRules.GetRenderLevel(12, 15, 0) == 8, "Jewel of Chaos should render as level 8");
        isTrue(ItemVisualRules.GetRenderLevel(4, 15, 2) == 5, "Arrows +2 should remap to 5");
    }

    private static void TestEffectsControllerCleanup(Action<bool, string> isTrue)
    {
        var controller = new EffectsController(null!);
        controller.Add(null!);
        isTrue(controller.ActiveEffects.Count == 0, "Null effect must not be added");
        controller.PruneInactive();
        controller.ClearAndDispose();
        isTrue(controller.ActiveEffects.Count == 0, "ActiveEffects must be empty after ClearAndDispose");
    }

    private static void TestSkillDefinitions(Action<bool, string> isTrue)
    {
        // Preserved packet sounds for existing Muoffline effects
        isTrue(SkillDefinitions.GetSkillSound(9) != null, "Evil Spirit sound must stay mapped");
        isTrue(SkillDefinitions.GetSkillSound(10) != null, "Hellfire sound must stay mapped");
        isTrue(SkillDefinitions.GetSkillSound(12) != null, "Aqua Beam sound must stay mapped");
        // Newly added S6/Master/RF entries
        isTrue(SkillDefinitions.GetSkillSound(58) == "Sound/eHellFire2_1.wav", "Nova charge sound mismatch");
        isTrue(SkillDefinitions.GetSkillSound(220) == "Sound/SE_Ch_summoner_skill04_blind.wav", "Blind sound mismatch");
        isTrue(SkillDefinitions.GetSkillSound(260) == "Sound/Ragefighter/Rage_Thrust.wav", "RF Killing Blow sound mismatch");
        isTrue(SkillDefinitions.GetSkillSound(508) == "Sound/eFirebust.wav", "Fire Burst Strength sound mismatch");
    }
}
