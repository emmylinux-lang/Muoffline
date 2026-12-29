#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Lazy loader and nine-slice helpers for the classic ornate MU Inventory UI art
    /// embedded under Assets/Interface/Inventory/*.OZP.
    /// Returns null until loaded so MobileInventoryPanel falls back cleanly to MuClassicSkin.
    /// </summary>
    internal static class InventoryFrameArt
    {
        private const string Root = "Interface/Inventory/";

        private static readonly ConcurrentDictionary<string, Task<Texture2D?>> Tasks =
            new(StringComparer.OrdinalIgnoreCase);

        private static bool _preloaded;

        public static Texture2D? Panel => Get("inv_panel.OZP");
        public static Texture2D? Title => Get("inv_title.OZP");
        public static Texture2D? Rect => Get("inv_rect.OZP");
        public static Texture2D? GridRow => Get("inv_grid_row.OZP");
        public static Texture2D? BottomBar => Get("inv_bottom_bar.OZP");
        public static Texture2D? Field => Get("inv_field.OZP");
        public static Texture2D? CoinGold => Get("inv_coin_gold.OZP");
        public static Texture2D? Tooltip => Get("inv_tooltip.OZP");
        public static Texture2D? ButtonDark => Get("inv_btn_dark.OZP");
        public static Texture2D? ButtonGold => Get("inv_btn_gold.OZP");

        private static readonly string[] AllFiles =
        {
            "inv_panel.OZP", "inv_title.OZP", "inv_rect.OZP", "inv_grid_row.OZP",
            "inv_bottom_bar.OZP", "inv_field.OZP", "inv_coin_gold.OZP", "inv_tooltip.OZP",
            "inv_btn_dark.OZP", "inv_btn_gold.OZP",
            "inv_box_pet.OZP", "inv_box_helm.OZP", "inv_box_wings.OZP",
            "inv_box_weapon.OZP", "inv_box_shield.OZP", "inv_box_armor.OZP",
            "inv_box_pants.OZP", "inv_box_gloves.OZP", "inv_box_boots.OZP",
            "inv_box_pend.OZP", "inv_box_ring.OZP"
        };

        public static Texture2D? EquipBox(byte slotId) => slotId switch
        {
            0 => Get("inv_box_weapon.OZP"),
            1 => Get("inv_box_shield.OZP"),
            2 => Get("inv_box_helm.OZP"),
            3 => Get("inv_box_armor.OZP"),
            4 => Get("inv_box_pants.OZP"),
            5 => Get("inv_box_gloves.OZP"),
            6 => Get("inv_box_boots.OZP"),
            7 => Get("inv_box_wings.OZP"),
            8 => Get("inv_box_pet.OZP"),
            9 => Get("inv_box_pend.OZP"),
            10 or 11 => Get("inv_box_ring.OZP"),
            _ => null
        };

        public static void Preload()
        {
            if (_preloaded)
                return;
            _preloaded = true;
            for (int i = 0; i < AllFiles.Length; i++)
                Tasks.GetOrAdd(AllFiles[i], Load);
        }

        private static Texture2D? Get(string file)
        {
            Task<Texture2D?> task = Tasks.GetOrAdd(file, Load);
            if (!task.IsCompletedSuccessfully)
                return null;
            Texture2D? tex = task.Result;
            return tex != null && !tex.IsDisposed ? tex : null;
        }

        private static async Task<Texture2D?> Load(string file)
        {
            try
            {
                return await TextureLoader.Instance.PrepareAndGetTexture(Root + file).ConfigureAwait(false);
            }
            catch
            {
                return null;
            }
        }

        public static void DrawNineSlice(SpriteBatch sb, Texture2D tex, Rectangle dest, int border, Color tint)
        {
            if (tex.IsDisposed || dest.Width <= 0 || dest.Height <= 0)
                return;

            int srcB = Math.Min(border, Math.Min(tex.Width / 3, tex.Height / 3));
            int dstB = Math.Min(border, Math.Min(dest.Width / 2, dest.Height / 2));
            if (srcB <= 0 || dstB <= 0)
            {
                sb.Draw(tex, dest, tint);
                return;
            }

            int sx0 = 0, sx1 = srcB, sx2 = tex.Width - srcB;
            int sy0 = 0, sy1 = srcB, sy2 = tex.Height - srcB;
            int swM = tex.Width - srcB * 2;
            int shM = tex.Height - srcB * 2;

            int dx0 = dest.X, dx1 = dest.X + dstB, dx2 = dest.Right - dstB;
            int dy0 = dest.Y, dy1 = dest.Y + dstB, dy2 = dest.Bottom - dstB;
            int dwM = dest.Width - dstB * 2;
            int dhM = dest.Height - dstB * 2;

            // Corners
            sb.Draw(tex, new Rectangle(dx0, dy0, dstB, dstB), new Rectangle(sx0, sy0, srcB, srcB), tint);
            sb.Draw(tex, new Rectangle(dx2, dy0, dstB, dstB), new Rectangle(sx2, sy0, srcB, srcB), tint);
            sb.Draw(tex, new Rectangle(dx0, dy2, dstB, dstB), new Rectangle(sx0, sy2, srcB, srcB), tint);
            sb.Draw(tex, new Rectangle(dx2, dy2, dstB, dstB), new Rectangle(sx2, sy2, srcB, srcB), tint);

            // Edges
            if (dwM > 0)
            {
                sb.Draw(tex, new Rectangle(dx1, dy0, dwM, dstB), new Rectangle(sx1, sy0, swM, srcB), tint);
                sb.Draw(tex, new Rectangle(dx1, dy2, dwM, dstB), new Rectangle(sx1, sy2, swM, srcB), tint);
            }
            if (dhM > 0)
            {
                sb.Draw(tex, new Rectangle(dx0, dy1, dstB, dhM), new Rectangle(sx0, sy1, srcB, shM), tint);
                sb.Draw(tex, new Rectangle(dx2, dy1, dstB, dhM), new Rectangle(sx2, sy1, srcB, shM), tint);
            }

            // Center
            if (dwM > 0 && dhM > 0)
                sb.Draw(tex, new Rectangle(dx1, dy1, dwM, dhM), new Rectangle(sx1, sy1, swM, shM), tint);
        }
    }
}
