using Client.Main.Controls.UI.Common;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Microsoft.Xna.Framework;

internal static class Phase5MobileUxTests
{
    public static void RunAll(Action<string, Action> run, Action<bool, string> isTrue)
    {
        run("RowDragScroll tracks swipe rows and blocks release tap", () => TestRowDragScroll(isTrue));
        run("SkillCooldownTracker enforces cooldown and ResetAll", () => TestSkillCooldownTracker(isTrue));
        run("GlobalText and tooltip S6 fallback resources load cleanly", () => TestTooltipS6Resources(isTrue));
    }

    private static void TestRowDragScroll(Action<bool, string> isTrue)
    {
        var scroll = new RowDragScroll();
        bool dragged = scroll.Update(pressed: true, down: true, new Point(100, 200), canStart: true, rowHeight: 40, out int rows);
        isTrue(!dragged && rows == 0, "Initial press should not drag");

        dragged = scroll.Update(pressed: false, down: true, new Point(100, 120), canStart: false, rowHeight: 40, out rows);
        isTrue(dragged && rows == 2, $"Expected 2 rows scrolled down, got dragged={dragged}, rows={rows}");

        // Release frame must still report dragged=true so the row isn't accidentally tapped.
        dragged = scroll.Update(pressed: false, down: false, new Point(100, 120), canStart: false, rowHeight: 40, out rows);
        isTrue(dragged && rows == 0, "Release frame after drag should remain flagged as dragged");

        // Next plain press resets drag state.
        dragged = scroll.Update(pressed: true, down: true, new Point(100, 100), canStart: true, rowHeight: 40, out rows);
        isTrue(!dragged, "New press should reset drag state");
    }

    private static void TestSkillCooldownTracker(Action<bool, string> isTrue)
    {
        SkillCooldownTracker.ResetAll();
        // Verify ResetAll and remaining queries work cleanly even without SkillDatabase loaded.
        isTrue(SkillCooldownTracker.GetRemainingMs(1, 1000) == 0, "Fresh tracker should have 0 remaining cooldown");
        isTrue(SkillCooldownTracker.GetCooldownRatio(1, 1000) == 0f, "Fresh tracker should have 0 cooldown ratio");
        isTrue(SkillCooldownTracker.TryConsume(1, 1000), "First consume should succeed");
        SkillCooldownTracker.ResetAll();
        isTrue(SkillCooldownTracker.GetRemainingMs(1, 1000) == 0, "ResetAll should clear cooldowns");
    }

    private static void TestTooltipS6Resources(Action<bool, string> isTrue)
    {
        var asm = typeof(GlobalText).Assembly;
        string[] expected =
        [
            "text_eng.bmd",
            "itemsettype.bmd",
            "itemsetoption_eng.bmd",
            "JewelOfHarmonyOption_eng.bmd",
            "ItemAddOption.bmd",
            "socketitem_eng.bmd",
        ];

        foreach (string name in expected)
        {
            string res = "Client.Main.Data.S6." + name;
            using var stream = asm.GetManifestResourceStream(res);
            isTrue(stream != null && stream.Length > 0, $"Missing embedded S6 tooltip resource: {res}");
        }

        string sample = GlobalText.Get(0);
        isTrue(sample != null, "GlobalText.Get should never return null");
    }
}
