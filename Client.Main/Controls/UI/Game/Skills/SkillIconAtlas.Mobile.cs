using System;
using Client.Main.Content;
using Client.Main.Core.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Skills
{
    internal readonly struct SkillIconSprite
    {
        public readonly Texture2D Texture;
        public readonly Rectangle SourceRect;

        public SkillIconSprite(Texture2D texture, Rectangle sourceRect)
        {
            Texture = texture;
            SourceRect = sourceRect;
        }
    }

    internal static partial class SkillIconAtlas
    {
        public static bool TryGetSkillIcon(
            GraphicsDevice gd,
            ushort skillId,
            ushort magicIcon,
            byte useType,
            bool usable,
            out SkillIconSprite sprite,
            out string missingAtlasPath)
        {
            sprite = default;
            missingAtlasPath = null;
            var def = SkillDatabase.GetSkillDefinition(skillId);
            if (!TryResolve(skillId, def, out var frame))
                return false;

            string path = frame.TexturePath;
            if (!usable)
            {
                int idx = Array.IndexOf(TexturePaths, path);
                if (idx >= 0 && idx < DisabledTexturePaths.Length)
                    path = DisabledTexturePaths[idx];
            }

            var texture = TextureLoader.Instance.GetTexture2D(path);
            if (texture == null || texture.IsDisposed)
            {
                missingAtlasPath = path;
                _ = TextureLoader.Instance.Prepare(path);
                return false;
            }

            Rectangle src = ScaleToTexture(frame.SourceRectangle, texture);
            sprite = new SkillIconSprite(texture, src);
            return true;
        }

        public static Rectangle ComputeAspectFitRect(Rectangle bounds, int srcWidth, int srcHeight, float fillRatio = 1f)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0 || srcWidth <= 0 || srcHeight <= 0)
                return bounds;

            float availW = bounds.Width * fillRatio;
            float availH = bounds.Height * fillRatio;
            float scale = MathF.Min(availW / srcWidth, availH / srcHeight);
            int dw = Math.Max(1, (int)MathF.Round(srcWidth * scale));
            int dh = Math.Max(1, (int)MathF.Round(srcHeight * scale));
            return new Rectangle(
                bounds.X + (bounds.Width - dw) / 2,
                bounds.Y + (bounds.Height - dh) / 2,
                dw,
                dh);
        }
    }
}
