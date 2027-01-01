#nullable enable
using System;
using Client.Main.Configuration;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Ornate;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Shared renderer helpers for the optional Modern Ornate HUD/UI theme.
    /// Activated live when <see cref="GameSettings.UseModernHud"/> is true; falls back cleanly to classic colors while textures load.
    /// </summary>
    public static class OrnateHudSkin
    {
        public static bool IsModernEnabled => GameSettingsStore.Current.UseModernHud;

        public static readonly Color GoldRim = Color.FromNonPremultiplied(214, 178, 96, 240);
        public static readonly Color GoldDim = Color.FromNonPremultiplied(136, 108, 52, 200);
        public static readonly Color PanelTint = Color.FromNonPremultiplied(18, 15, 12, 232);

        private static bool _preloaded;

        public static void Preload()
        {
            if (_preloaded)
                return;
            _preloaded = true;
            _ = OrnateAssets.PreloadAsync();
        }

        public static void DrawOrnateSlot(SpriteBatch sb, Rectangle rect, bool active, float alpha = 1f)
        {
            Texture2D? tex = active ? OrnateAssets.HudSlotActive ?? OrnateAssets.HudSlot : OrnateAssets.HudSlot;
            if (tex != null && !tex.IsDisposed)
            {
                sb.Draw(tex, rect, Color.White * alpha);
                return;
            }

            Texture2D px = GraphicsManager.Instance.Pixel;
            sb.Draw(px, rect, PanelTint * alpha);
            DrawBorder(sb, px, rect, (active ? GoldRim : GoldDim) * alpha, Math.Max(1, rect.Width / 28));
        }

        public static void DrawOrnateButton(SpriteBatch sb, Rectangle rect, bool active, bool primary = false, float alpha = 1f)
        {
            Texture2D? tex = primary
                ? (active ? OrnateAssets.ButtonPrimaryHover ?? OrnateAssets.ButtonPrimary : OrnateAssets.ButtonPrimary)
                : (active ? OrnateAssets.ButtonHover ?? OrnateAssets.Button : OrnateAssets.Button);

            if (tex != null && !tex.IsDisposed)
            {
                sb.Draw(tex, rect, Color.White * alpha);
                return;
            }

            Texture2D px = GraphicsManager.Instance.Pixel;
            sb.Draw(px, rect, (active ? Color.FromNonPremultiplied(54, 42, 22, 240) : PanelTint) * alpha);
            DrawBorder(sb, px, rect, (active ? GoldRim : GoldDim) * alpha, 1);
        }

        public static void DrawOrnateOrbRing(SpriteBatch sb, Rectangle orbRect, float alpha = 1f)
        {
            Texture2D? ring = OrnateAssets.HudOrbRing;
            if (ring == null || ring.IsDisposed)
                return;

            // Ornate orb ring frames the liquid sphere with slight outward bevel padding.
            int pad = Math.Max(3, (int)MathF.Round(orbRect.Width * 0.14f));
            var ringRect = new Rectangle(orbRect.X - pad, orbRect.Y - pad, orbRect.Width + pad * 2, orbRect.Height + pad * 2);
            sb.Draw(ring, ringRect, Color.White * alpha);
        }

        /// <summary>Draws ornate gilded corners and subtle double-border over any modal/panel rect.</summary>
        public static void DrawOrnateFrameOverlay(SpriteBatch sb, Rectangle rect, float scale = 1f, float alpha = 1f)
        {
            Texture2D px = GraphicsManager.Instance.Pixel;
            int thick = Math.Max(1, (int)MathF.Round(2 * scale));
            DrawBorder(sb, px, rect, GoldRim * (0.9f * alpha), thick);
            if (rect.Width > 10 && rect.Height > 10)
            {
                var inner = new Rectangle(rect.X + thick + 2, rect.Y + thick + 2, rect.Width - (thick + 2) * 2, rect.Height - (thick + 2) * 2);
                DrawBorder(sb, px, inner, GoldDim * (0.55f * alpha), 1);
            }

            Texture2D? corner = OrnateAssets.Corner;
            if (corner != null && !corner.IsDisposed)
            {
                int cSize = Math.Clamp((int)MathF.Round(34 * scale), 18, Math.Min(48, Math.Min(rect.Width, rect.Height) / 3));
                int inset = Math.Max(1, (int)MathF.Round(2 * scale));
                Color c = Color.White * alpha;

                sb.Draw(corner, new Rectangle(rect.X - inset, rect.Y - inset, cSize, cSize), null, c, 0f, Vector2.Zero, SpriteEffects.None, 0f);
                sb.Draw(corner, new Rectangle(rect.Right + inset - cSize, rect.Y - inset, cSize, cSize), null, c, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 0f);
                sb.Draw(corner, new Rectangle(rect.X - inset, rect.Bottom + inset - cSize, cSize, cSize), null, c, 0f, Vector2.Zero, SpriteEffects.FlipVertically, 0f);
                sb.Draw(corner, new Rectangle(rect.Right + inset - cSize, rect.Bottom + inset - cSize, cSize, cSize), null, c, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally | SpriteEffects.FlipVertically, 0f);
            }
        }

        public static void DrawOrnateDivider(SpriteBatch sb, int x, int y, int width, float alpha = 1f)
        {
            Texture2D? div = OrnateAssets.Divider;
            if (div != null && !div.IsDisposed)
            {
                int h = Math.Max(6, (int)MathF.Round(width * div.Height / (float)Math.Max(1, div.Width)));
                h = Math.Clamp(h, 6, 18);
                sb.Draw(div, new Rectangle(x, y - h / 2, width, h), Color.White * alpha);
                return;
            }

            sb.Draw(GraphicsManager.Instance.Pixel, new Rectangle(x, y, width, 1), GoldDim * (0.7f * alpha));
        }

        private static void DrawBorder(SpriteBatch sb, Texture2D px, Rectangle r, Color color, int thickness)
        {
            sb.Draw(px, new Rectangle(r.X, r.Y, r.Width, thickness), color);
            sb.Draw(px, new Rectangle(r.X, r.Bottom - thickness, r.Width, thickness), color);
            sb.Draw(px, new Rectangle(r.X, r.Y, thickness, r.Height), color);
            sb.Draw(px, new Rectangle(r.Right - thickness, r.Y, thickness, r.Height), color);
        }
    }
}
