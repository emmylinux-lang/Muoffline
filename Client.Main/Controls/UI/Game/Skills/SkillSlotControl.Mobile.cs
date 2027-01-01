using Client.Main.Core.Utilities;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Skills
{
    public partial class SkillSlotControl
    {
        internal static bool TryGetSkillIconSprite(
            GraphicsDevice gd,
            ushort skillId,
            ushort magicIcon,
            bool usable,
            out SkillIconSprite sprite,
            out string missingAtlasPath)
        {
            byte useType = SkillDatabase.GetSkillUseType(skillId);
            return SkillIconAtlas.TryGetSkillIcon(gd, skillId, magicIcon, useType, usable, out sprite, out missingAtlasPath);
        }
    }
}
