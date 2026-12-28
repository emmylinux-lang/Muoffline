#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Reusable classic MU Online metallic/stone UI skin for mobile panels (Inventory, and ready for
    /// future Shop/Vault/Trade panels). Opportunistically loads native MU <c>Data/Interface/</c>
    /// textures on a background thread and pairs them with high-resolution mipmapped SDF-crafted
    /// metallic 9-slice chrome, corner ornaments, header crest, recessed grid cells, coin stack,
    /// embossed gold footer buttons, and slot silhouette fallbacks so visuals stay razor-sharp on
    /// Retina iPhones with zero per-frame allocations.
    /// </summary>
    public static class MuClassicSkin
    {
        // Classic MU dark obsidian-iron & silver-pewter palette
        public static readonly Color OuterOutline = Color.FromNonPremultiplied(8, 10, 13, 255);
        public static readonly Color MetalBright = Color.FromNonPremultiplied(204, 210, 220, 255);
        public static readonly Color MetalLight = Color.FromNonPremultiplied(154, 160, 170, 255);
        public static readonly Color MetalMid = Color.FromNonPremultiplied(98, 104, 114, 255);
        public static readonly Color MetalDark = Color.FromNonPremultiplied(54, 58, 66, 255);
        public static readonly Color MetalDeep = Color.FromNonPremultiplied(28, 31, 37, 255);
        public static readonly Color CavityDark = Color.FromNonPremultiplied(9, 10, 13, 252);
        public static readonly Color CavityMid = Color.FromNonPremultiplied(18, 20, 25, 250);
        public static readonly Color GoldBevel = Color.FromNonPremultiplied(208, 168, 86, 230);
        public static readonly Color GoldBright = Color.FromNonPremultiplied(255, 226, 138, 255);
        public static readonly Color GoldMid = Color.FromNonPremultiplied(228, 184, 78, 255);
        public static readonly Color GoldDark = Color.FromNonPremultiplied(128, 92, 28, 255);
        public static readonly Color StoneTint = Color.FromNonPremultiplied(136, 140, 148, 255);
        public static readonly Color EquipWellTint = Color.FromNonPremultiplied(210, 216, 226, 215);

        private static GraphicsDevice? _device;
        private static bool _muTexturesRequested;

        // Cached procedural high-res mipmapped textures (created once per GraphicsDevice)
        private static Texture2D? _stoneTileTex;
        private static Texture2D? _cornerOrnamentTex;
        private static Texture2D? _headerCenterTex;
        private static Texture2D? _headerFinialTex;
        private static Texture2D? _gridCellTex;
        private static Texture2D? _btnNormalTex;
        private static Texture2D? _btnPressedTex;
        private static Texture2D? _btnActiveTex;
        private static Texture2D? _btnDisabledTex;
        private static Texture2D? _coinStackTex;
        private static Texture2D? _iconCloseTex;
        private static Texture2D? _iconHammerTex;
        private static Texture2D? _iconChestTex;
        private static Texture2D? _iconPlusTex;
        private static readonly Dictionary<byte, Texture2D> _slotSilhouettes = new();

        // Optional real MU Data/Interface textures loaded asynchronously in background
        private static Texture2D? _muMsgBoxBack;
        private static Texture2D? _muItemBox;
        private static Rectangle _muItemBoxSrc;
        private static Texture2D? _muBackTop;
        private static Rectangle _muBackTopSrc;
        private static Texture2D? _muBackBottom;
        private static Rectangle _muBackBottomSrc;
        private static Texture2D? _muBackLeft;
        private static Rectangle _muBackLeftSrc;
        private static Texture2D? _muBackRight;
        private static Rectangle _muBackRightSrc;

        // Public accessors for cached textures
        public static Texture2D? CoinStackTexture => _coinStackTex;
        public static Texture2D? IconCloseTexture => _iconCloseTex;
        public static Texture2D? IconHammerTexture => _iconHammerTex;
        public static Texture2D? IconChestTexture => _iconChestTex;
        public static Texture2D? IconPlusTexture => _iconPlusTex;

        public static Texture2D? GetFallbackSlotSilhouette(byte slotId)
        {
            byte key = slotId == 11 ? (byte)10 : slotId;
            return _slotSilhouettes.TryGetValue(key, out var tex) && !tex.IsDisposed ? tex : null;
        }

        public static void EnsureResources(GraphicsDevice gd)
        {
            EnsureOptionalMuTexturesRequested();

            if (ReferenceEquals(_device, gd) && _stoneTileTex != null && !_stoneTileTex.IsDisposed)
                return;

            DisposeProceduralTextures();
            _device = gd;

            _stoneTileTex = CreateStoneMetalTileTexture(gd, 256);
            _cornerOrnamentTex = CreateCornerOrnamentTexture(gd, 128);
            _headerCenterTex = CreateHeaderCenterBandTexture(gd, 256, 64);
            _headerFinialTex = CreateHeaderFinialTexture(gd, 96, 64);
            _gridCellTex = CreateRecessedCellTexture(gd, 128);
            _btnNormalTex = CreateMetallicButtonTexture(gd, 128, pressed: false, active: false, disabled: false);
            _btnPressedTex = CreateMetallicButtonTexture(gd, 128, pressed: true, active: false, disabled: false);
            _btnActiveTex = CreateMetallicButtonTexture(gd, 128, pressed: false, active: true, disabled: false);
            _btnDisabledTex = CreateMetallicButtonTexture(gd, 128, pressed: false, active: false, disabled: true);
            _coinStackTex = CreateCoinStackTexture(gd, 128);
            _iconCloseTex = CreateEmbossedCloseIcon(gd, 128);
            _iconHammerTex = CreateEmbossedHammerIcon(gd, 128);
            _iconChestTex = CreateEmbossedChestIcon(gd, 128);
            _iconPlusTex = CreateEmbossedPlusIcon(gd, 128);

            _slotSilhouettes[0] = CreateSlotSilhouetteTexture(gd, 128, 0);
            _slotSilhouettes[1] = CreateSlotSilhouetteTexture(gd, 128, 1);
            _slotSilhouettes[2] = CreateSlotSilhouetteTexture(gd, 128, 2);
            _slotSilhouettes[3] = CreateSlotSilhouetteTexture(gd, 128, 3);
            _slotSilhouettes[4] = CreateSlotSilhouetteTexture(gd, 128, 4);
            _slotSilhouettes[5] = CreateSlotSilhouetteTexture(gd, 128, 5);
            _slotSilhouettes[6] = CreateSlotSilhouetteTexture(gd, 128, 6);
            _slotSilhouettes[7] = CreateSlotSilhouetteTexture(gd, 128, 7);
            _slotSilhouettes[8] = CreateSlotSilhouetteTexture(gd, 128, 8);
            _slotSilhouettes[9] = CreateSlotSilhouetteTexture(gd, 128, 9);
            _slotSilhouettes[10] = CreateSlotSilhouetteTexture(gd, 128, 10);
        }

        private static void DisposeProceduralTextures()
        {
            _stoneTileTex?.Dispose(); _stoneTileTex = null;
            _cornerOrnamentTex?.Dispose(); _cornerOrnamentTex = null;
            _headerCenterTex?.Dispose(); _headerCenterTex = null;
            _headerFinialTex?.Dispose(); _headerFinialTex = null;
            _gridCellTex?.Dispose(); _gridCellTex = null;
            _btnNormalTex?.Dispose(); _btnNormalTex = null;
            _btnPressedTex?.Dispose(); _btnPressedTex = null;
            _btnActiveTex?.Dispose(); _btnActiveTex = null;
            _btnDisabledTex?.Dispose(); _btnDisabledTex = null;
            _coinStackTex?.Dispose(); _coinStackTex = null;
            _iconCloseTex?.Dispose(); _iconCloseTex = null;
            _iconHammerTex?.Dispose(); _iconHammerTex = null;
            _iconChestTex?.Dispose(); _iconChestTex = null;
            _iconPlusTex?.Dispose(); _iconPlusTex = null;

            foreach (var tex in _slotSilhouettes.Values)
            {
                if (!tex.IsDisposed)
                    tex.Dispose();
            }
            _slotSilhouettes.Clear();
            _device = null;
        }

        public static void EnsureOptionalMuTexturesRequested()
        {
            if (_muTexturesRequested)
                return;
            _muTexturesRequested = true;

            var tl = Content.TextureLoader.Instance;
            if (tl == null)
                return;

            _ = LoadOptionalAsync(tl, "Interface/newui_msgbox_back.jpg", tex => _muMsgBoxBack = tex);
            _ = LoadOptionalAsync(tl, "Interface/newui_item_box.tga", tex =>
            {
                _muItemBox = tex;
                _muItemBoxSrc = ComputeOpaqueBounds(tex);
            });
            _ = LoadOptionalAsync(tl, "Interface/newui_item_back04.tga", tex =>
            {
                _muBackTop = tex;
                _muBackTopSrc = ComputeOpaqueBounds(tex);
            });
            _ = LoadOptionalAsync(tl, "Interface/newui_item_back03.tga", tex =>
            {
                _muBackBottom = tex;
                _muBackBottomSrc = ComputeOpaqueBounds(tex);
            });
            _ = LoadOptionalAsync(tl, "Interface/newui_item_back02-L.tga", tex =>
            {
                _muBackLeft = tex;
                _muBackLeftSrc = ComputeOpaqueBounds(tex);
            });
            _ = LoadOptionalAsync(tl, "Interface/newui_item_back02-R.tga", tex =>
            {
                _muBackRight = tex;
                _muBackRightSrc = ComputeOpaqueBounds(tex);
            });
        }

        private static async Task LoadOptionalAsync(Content.TextureLoader tl, string path, Action<Texture2D> onLoaded)
        {
            try
            {
                var tex = await tl.PrepareAndGetTexture(path).ConfigureAwait(false);
                if (tex != null && !tex.IsDisposed)
                {
                    MuGame.ScheduleOnMainThread(() => onLoaded(tex));
                }
            }
            catch
            {
                // Graceful fallback to high-res procedural classic MU textures.
            }
        }

        public static Rectangle ComputeOpaqueBounds(Texture2D tex)
        {
            var full = new Rectangle(0, 0, tex.Width, tex.Height);
            if (tex.IsDisposed || tex.Width <= 0 || tex.Height <= 0 || tex.Width * tex.Height > 262144)
                return full;

            try
            {
                var px = new Color[tex.Width * tex.Height];
                tex.GetData(px);
                int minX = tex.Width, minY = tex.Height, maxX = -1, maxY = -1;
                for (int y = 0; y < tex.Height; y++)
                {
                    int row = y * tex.Width;
                    for (int x = 0; x < tex.Width; x++)
                    {
                        if (px[row + x].A > 16)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                if (maxX >= minX && maxY >= minY)
                    return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
            }
            catch
            {
                // Fall back to full bounds if texture data is unreadable on the current backend.
            }

            return full;
        }

        /// <summary>
        /// Draws the classic MU stone/metal window shell with thick raised beveled silver borders,
        /// fixed-aspect corner ornaments (never stretched with panel ratio), optional native MU
        /// stone grain texture, and a sculpted gothic header ribbon with centered white title.
        /// </summary>
        public static void DrawClassicWindowFrame(
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont? font,
            Rectangle panel,
            Rectangle headerBand,
            string? title,
            float uniformScale,
            bool drawHeaderRibbon = true,
            bool drawShadow = true)
        {
            if (panel.Width <= 8 || panel.Height <= 8)
                return;

            // Grounded soft drop shadow around panel
            if (drawShadow)
            {
                int sh = Math.Max(3, (int)MathF.Round(6f * uniformScale));
                sb.Draw(pixel, new Rectangle(panel.X - sh / 2, panel.Y + sh / 2, panel.Width + sh, panel.Height + sh), Color.FromNonPremultiplied(0, 0, 0, 118));
            }

            // Outer sharp dark silhouette border
            sb.Draw(pixel, panel, OuterOutline);

            int frameThick = Math.Clamp((int)MathF.Round(12f * uniformScale), 4, 16);
            var interior = new Rectangle(
                panel.X + frameThick,
                panel.Y + frameThick,
                Math.Max(1, panel.Width - frameThick * 2),
                Math.Max(1, panel.Height - frameThick * 2));

            // Textured dark stone/obsidian interior (tiled, never blurry-stretched)
            if (_stoneTileTex != null && !_stoneTileTex.IsDisposed)
            {
                int tileSize = Math.Clamp((int)MathF.Round(160f * MathF.Max(0.7f, uniformScale)), 96, 256);
                DrawTiledClamped(sb, _stoneTileTex, null, interior, tileSize, tileSize, Color.White);
            }
            else
            {
                sb.Draw(pixel, interior, CavityMid);
            }

            // Layer authentic MU newui_msgbox_back.jpg stone grain when present (tiled cleanly if large enough)
            if (_muMsgBoxBack != null && !_muMsgBoxBack.IsDisposed)
            {
                if (_muMsgBoxBack.Width >= 128 && _muMsgBoxBack.Height >= 128)
                {
                    int tw = Math.Max(_muMsgBoxBack.Width, (int)MathF.Round(_muMsgBoxBack.Width * MathF.Min(1.25f, MathF.Max(0.75f, uniformScale))));
                    int th = Math.Max(_muMsgBoxBack.Height, (int)MathF.Round(_muMsgBoxBack.Height * MathF.Min(1.25f, MathF.Max(0.75f, uniformScale))));
                    DrawTiledClamped(sb, _muMsgBoxBack, null, interior, tw, th, Color.FromNonPremultiplied(132, 136, 144, 145));
                }
            }

            // Subtle dark inner vignette strips around the recessed cavity walls
            int vig = Math.Max(4, (int)MathF.Round(10f * uniformScale));
            sb.Draw(pixel, new Rectangle(interior.X, interior.Y, interior.Width, vig), Color.FromNonPremultiplied(0, 0, 0, 110));
            sb.Draw(pixel, new Rectangle(interior.X, interior.Y, vig, interior.Height), Color.FromNonPremultiplied(0, 0, 0, 95));
            sb.Draw(pixel, new Rectangle(interior.Right - vig, interior.Y, vig, interior.Height), Color.FromNonPremultiplied(0, 0, 0, 95));
            sb.Draw(pixel, new Rectangle(interior.X, interior.Bottom - vig, interior.Width, vig), Color.FromNonPremultiplied(0, 0, 0, 120));

            // Use real classic MU frame textures ONLY if they are high enough resolution to avoid blurry upscaling.
            bool useNativeMuBorders =
                _muBackTop != null && !_muBackTop.IsDisposed && _muBackTopSrc.Width >= panel.Width * 0.72f &&
                _muBackBottom != null && !_muBackBottom.IsDisposed && _muBackBottomSrc.Width >= panel.Width * 0.72f &&
                _muBackLeft != null && !_muBackLeft.IsDisposed && _muBackLeftSrc.Height >= panel.Height * 0.50f &&
                _muBackRight != null && !_muBackRight.IsDisposed && _muBackRightSrc.Height >= panel.Height * 0.50f;

            if (useNativeMuBorders)
            {
                int sideW = Math.Clamp((int)MathF.Round(_muBackLeftSrc.Width * uniformScale), 8, 28);
                int topH = Math.Clamp((int)MathF.Round(_muBackTopSrc.Height * uniformScale), 24, 78);
                int botH = Math.Clamp((int)MathF.Round(_muBackBottomSrc.Height * uniformScale), 18, 56);
                sb.Draw(_muBackLeft!, new Rectangle(panel.X, panel.Y, sideW, panel.Height), _muBackLeftSrc, Color.White);
                sb.Draw(_muBackRight!, new Rectangle(panel.Right - sideW, panel.Y, sideW, panel.Height), _muBackRightSrc, Color.White);
                sb.Draw(_muBackTop!, new Rectangle(panel.X, panel.Y, panel.Width, topH), _muBackTopSrc, Color.White);
                sb.Draw(_muBackBottom!, new Rectangle(panel.X, panel.Bottom - botH, panel.Width, botH), _muBackBottomSrc, Color.White);
            }
            else
            {
                // Thick raised sculpted silver-grey metallic 9-slice border
                DrawRaisedSilverFrame(sb, pixel, panel, frameThick, uniformScale);

                // Fixed-size ornate gothic corner clasps (square, NEVER stretched with panel aspect ratio!)
                if (_cornerOrnamentTex != null && !_cornerOrnamentTex.IsDisposed)
                {
                    int cSize = Math.Clamp((int)MathF.Round(44f * uniformScale), 18, Math.Min(54, Math.Min(panel.Width, panel.Height) / 3));
                    sb.Draw(_cornerOrnamentTex, new Rectangle(panel.X, panel.Y, cSize, cSize), null, Color.White, 0f, Vector2.Zero, SpriteEffects.None, 0f);
                    sb.Draw(_cornerOrnamentTex, new Rectangle(panel.Right - cSize, panel.Y, cSize, cSize), null, Color.White, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 0f);
                    sb.Draw(_cornerOrnamentTex, new Rectangle(panel.X, panel.Bottom - cSize, cSize, cSize), null, Color.White, 0f, Vector2.Zero, SpriteEffects.FlipVertically, 0f);
                    sb.Draw(_cornerOrnamentTex, new Rectangle(panel.Right - cSize, panel.Bottom - cSize, cSize, cSize), null, Color.White, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally | SpriteEffects.FlipVertically, 0f);
                }
            }

            // Sculpted top decorative header band & centered white title
            if (drawHeaderRibbon && headerBand.Width > 32 && headerBand.Height > 12)
            {
                int ribH = Math.Clamp((int)MathF.Round(MathF.Min(headerBand.Height * 0.72f, 54f * uniformScale)), 20, Math.Max(20, headerBand.Height - 4));
                int ribMarginX = Math.Clamp((int)MathF.Round(34f * uniformScale), 16, Math.Max(16, panel.Width / 7));
                int ribW = Math.Max(80, panel.Width - ribMarginX * 2);
                int ribX = panel.X + (panel.Width - ribW) / 2;
                int ribY = headerBand.Y + Math.Max(2, (headerBand.Height - ribH) / 2);
                var ribRect = new Rectangle(ribX, ribY, ribW, ribH);

                DrawHeaderRibbon(sb, pixel, ribRect, uniformScale);

                if (font != null && !string.IsNullOrEmpty(title))
                {
                    float titleScale = Math.Clamp(22f * uniformScale / MathF.Max(font.LineSpacing, 1f), 0.34f, 1.25f);
                    Vector2 ts = font.MeasureString(title) * titleScale;
                    float maxTitleW = MathF.Max(24f, ribRect.Width - ribH * 1.4f);
                    if (ts.X > maxTitleW && ts.X > 0f)
                    {
                        titleScale *= maxTitleW / ts.X;
                        ts = font.MeasureString(title) * titleScale;
                    }
                    Vector2 tPos = new(
                        MathF.Round(ribRect.X + (ribRect.Width - ts.X) * 0.5f),
                        MathF.Round(ribRect.Y + (ribRect.Height - ts.Y) * 0.5f));
                    sb.DrawString(font, title, tPos + Vector2.One, Color.Black * 0.92f, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
                    sb.DrawString(font, title, tPos, Color.White, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
                }
            }
            else if (font != null && !string.IsNullOrEmpty(title))
            {
                float titleScale = Math.Clamp(22f * uniformScale / MathF.Max(font.LineSpacing, 1f), 0.34f, 1.25f);
                Vector2 ts = font.MeasureString(title) * titleScale;
                Vector2 tPos = new(
                    MathF.Round(headerBand.X + (headerBand.Width - ts.X) * 0.5f),
                    MathF.Round(headerBand.Y + (headerBand.Height - ts.Y) * 0.5f));
                sb.DrawString(font, title, tPos + Vector2.One, Color.Black * 0.92f, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
                sb.DrawString(font, title, tPos, Color.White, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
            }
        }

        private static void DrawRaisedSilverFrame(SpriteBatch sb, Texture2D pixel, Rectangle r, int thickness, float uniformScale)
        {
            int outer = Math.Max(1, (int)MathF.Round(1.2f * uniformScale));
            int hi = Math.Max(1, (int)MathF.Round(1.6f * uniformScale));
            int band = Math.Max(2, thickness - outer - hi * 2);

            // Level 0: crisp dark outer frame
            DrawRectBorder(sb, pixel, r, outer, OuterOutline);

            // Level 1: bright raised outer silver bevel (light top-left, dark bottom-right)
            var r1 = Shrink(r, outer);
            DrawBevelBorder(sb, pixel, r1, hi, MetalBright, MetalDeep);

            // Level 2: thick brushed gunmetal-silver body rail
            var r2 = Shrink(r1, hi);
            DrawBevelBorder(sb, pixel, r2, band, MetalMid, Color.FromNonPremultiplied(64, 69, 78, 255));

            // Engraved center hairline groove along the thick metal rail
            int grooveInset = outer + hi + Math.Max(1, band / 2);
            var rGroove = Shrink(r, grooveInset);
            DrawRectBorder(sb, pixel, rGroove, 1, Color.FromNonPremultiplied(32, 35, 42, 210));
            if (rGroove.Width > 6 && rGroove.Height > 6)
            {
                var rGrooveHi = Shrink(rGroove, 1);
                DrawBevelBorder(sb, pixel, rGrooveHi, 1, Color.FromNonPremultiplied(178, 184, 194, 140), Color.FromNonPremultiplied(18, 20, 24, 180));
            }

            // Level 3: inner bevel drop into recessed cavity
            var r3 = Shrink(r2, band);
            DrawBevelBorder(sb, pixel, r3, hi, MetalDark, MetalLight);

            // Level 4: crisp dark hairline separating metal rim from recessed dark stone
            var r4 = Shrink(r3, hi);
            DrawRectBorder(sb, pixel, r4, Math.Max(1, outer - 0), OuterOutline);
        }

        private static void DrawHeaderRibbon(SpriteBatch sb, Texture2D pixel, Rectangle rib, float uniformScale)
        {
            if (_headerCenterTex == null || _headerCenterTex.IsDisposed || _headerFinialTex == null || _headerFinialTex.IsDisposed)
            {
                DrawBevelBorder(sb, pixel, rib, 2, MetalLight, MetalDeep);
                sb.Draw(pixel, Shrink(rib, 2), Color.FromNonPremultiplied(36, 40, 48, 240));
                return;
            }

            // Drop shadow under header ribbon
            sb.Draw(pixel, new Rectangle(rib.X + 2, rib.Y + 3, rib.Width, rib.Height), Color.FromNonPremultiplied(0, 0, 0, 115));

            // Keep finial aspect ratio EXACT (never horizontally squished or stretched!)
            int finialW = Math.Clamp((int)MathF.Round(rib.Height * (_headerFinialTex.Width / (float)_headerFinialTex.Height)), 18, Math.Max(18, rib.Width / 3));
            int midW = rib.Width - finialW * 2;

            sb.Draw(_headerFinialTex, new Rectangle(rib.X, rib.Y, finialW, rib.Height), null, Color.White, 0f, Vector2.Zero, SpriteEffects.None, 0f);
            sb.Draw(_headerFinialTex, new Rectangle(rib.Right - finialW, rib.Y, finialW, rib.Height), null, Color.White, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 0f);

            if (midW > 0)
            {
                sb.Draw(_headerCenterTex, new Rectangle(rib.X + finialW, rib.Y, midW, rib.Height), Color.White);
            }
        }

        /// <summary>
        /// Draws a deeply recessed classic MU metal trough frame around a dark area (e.g. 8x8 grid or Zen bar).
        /// </summary>
        public static void DrawRecessedTrough(SpriteBatch sb, Texture2D pixel, Rectangle outerRect, Color fillColor, int borderPx = 3, bool drawCornerRivets = false)
        {
            if (outerRect.Width <= 4 || outerRect.Height <= 4)
                return;

            int t = Math.Clamp(borderPx, 2, Math.Min(outerRect.Width, outerRect.Height) / 3);
            int lip = Math.Max(1, t / 3);

            // Subtle outer dark groove
            sb.Draw(pixel, outerRect, OuterOutline);

            // Outer recessed bevel: dark shadow top-left, bright steel catch-light bottom-right
            var r1 = Shrink(outerRect, 1);
            DrawBevelBorder(sb, pixel, r1, lip, Color.FromNonPremultiplied(24, 27, 33, 255), MetalLight);

            // Secondary metal rim
            var r2 = Shrink(r1, lip);
            int midT = Math.Max(1, t - lip - 1);
            DrawBevelBorder(sb, pixel, r2, midT, MetalDeep, MetalDark);

            // Inner dark fill
            var inner = Shrink(r2, midT);
            if (inner.Width > 0 && inner.Height > 0)
            {
                sb.Draw(pixel, inner, fillColor);
                // Inner cast shadow along top and left edge for genuine depth
                sb.Draw(pixel, new Rectangle(inner.X, inner.Y, inner.Width, Math.Min(2, inner.Height)), Color.FromNonPremultiplied(0, 0, 0, 150));
                sb.Draw(pixel, new Rectangle(inner.X, inner.Y, Math.Min(2, inner.Width), inner.Height), Color.FromNonPremultiplied(0, 0, 0, 130));
            }

            if (drawCornerRivets && outerRect.Width > 24 && outerRect.Height > 24)
            {
                int rv = Math.Max(2, t);
                Color rivet = Color.FromNonPremultiplied(192, 198, 208, 210);
                sb.Draw(pixel, new Rectangle(outerRect.X, outerRect.Y, rv, rv), rivet);
                sb.Draw(pixel, new Rectangle(outerRect.Right - rv, outerRect.Y, rv, rv), rivet);
                sb.Draw(pixel, new Rectangle(outerRect.X, outerRect.Bottom - rv, rv, rv), rivet);
                sb.Draw(pixel, new Rectangle(outerRect.Right - rv, outerRect.Bottom - rv, rv, rv), rivet);
            }
        }

        /// <summary>
        /// Draws a double-bordered raised metallic equipment slot with a deeply recessed dark cavity.
        /// No flat teal fill; items sit directly on the sculpted dark metal well.
        /// </summary>
        public static void DrawEquipSlotFrame(
            SpriteBatch sb,
            Texture2D pixel,
            Rectangle rect,
            bool selected,
            bool upgradeHighlight,
            Color? customFill,
            float uniformScale)
        {
            if (rect.Width <= 4 || rect.Height <= 4)
                return;

            int outerLine = Math.Max(1, (int)MathF.Round(1f * uniformScale));
            int bevel = Math.Max(1, (int)MathF.Round(1.4f * uniformScale));
            int groove = Math.Max(1, (int)MathF.Round(1f * uniformScale));

            // 1. Dark outer outline
            sb.Draw(pixel, rect, OuterOutline);

            // 2. Outer raised metal bevel (gold when selected/upgrade-eligible)
            var r1 = Shrink(rect, outerLine);
            if (selected)
            {
                DrawBevelBorder(sb, pixel, r1, bevel + 1, GoldBright, GoldMid);
            }
            else if (upgradeHighlight)
            {
                DrawBevelBorder(sb, pixel, r1, bevel + 1, Color.FromNonPremultiplied(255, 216, 112, 245), GoldDark);
            }
            else
            {
                DrawBevelBorder(sb, pixel, r1, bevel, MetalBright, MetalDeep);
            }

            // 3. Recessed mid channel
            var r2 = Shrink(r1, bevel);
            DrawBevelBorder(sb, pixel, r2, groove, MetalDark, MetalMid);

            // 4. Inner raised-to-recessed second border lip (creates classic MU double frame)
            var r3 = Shrink(r2, groove);
            DrawBevelBorder(sb, pixel, r3, 1, Color.FromNonPremultiplied(18, 20, 25, 255), Color.FromNonPremultiplied(112, 118, 128, 195));

            // 5. Deeply recessed dark interior cavity
            var well = Shrink(r3, 1);
            if (well.Width > 0 && well.Height > 0)
            {
                sb.Draw(pixel, well, CavityDark);
                if (customFill.HasValue)
                    sb.Draw(pixel, well, customFill.Value);

                // Subtle top-left inner shadow + bottom highlight inside the well
                int sh = Math.Max(2, Math.Min(6, well.Height / 10));
                sb.Draw(pixel, new Rectangle(well.X, well.Y, well.Width, sh), Color.FromNonPremultiplied(0, 0, 0, 125));
                sb.Draw(pixel, new Rectangle(well.X, well.Y, Math.Max(2, sh - 1), well.Height), Color.FromNonPremultiplied(0, 0, 0, 105));
            }
        }

        /// <summary>
        /// Draws a single recessed inventory grid cell using the real MU <c>newui_item_box.tga</c>
        /// when loaded at sufficient resolution, or the high-res mipmapped recessed cell texture.
        /// </summary>
        public static void DrawGridCell(SpriteBatch sb, Texture2D pixel, Rectangle cellRect)
        {
            if (_muItemBox != null && !_muItemBox.IsDisposed && _muItemBoxSrc.Width >= cellRect.Width * 0.72f)
            {
                sb.Draw(_muItemBox, cellRect, _muItemBoxSrc, Color.White);
                return;
            }

            if (_gridCellTex != null && !_gridCellTex.IsDisposed)
            {
                sb.Draw(_gridCellTex, cellRect, Color.White);
                return;
            }

            DrawRecessedTrough(sb, pixel, cellRect, CavityDark, 2);
        }

        /// <summary>
        /// Draws a sculpted classic MU metallic horizontal divider bar with a tiny central diamond clasp.
        /// </summary>
        public static void DrawDividerBar(SpriteBatch sb, Texture2D pixel, int x, int y, int width, float uniformScale)
        {
            if (width <= 16)
                return;

            int h = Math.Max(3, (int)MathF.Round(4f * uniformScale));
            int cy = y - h / 2;
            sb.Draw(pixel, new Rectangle(x, cy, width, 1), Color.FromNonPremultiplied(10, 12, 16, 235));
            sb.Draw(pixel, new Rectangle(x, cy + 1, width, Math.Max(1, h - 2)), Color.FromNonPremultiplied(92, 98, 108, 220));
            sb.Draw(pixel, new Rectangle(x, cy + h - 1, width, 1), Color.FromNonPremultiplied(178, 184, 194, 145));

            // Center clasp stud
            int stud = Math.Max(5, h + 3);
            var sRect = new Rectangle(x + (width - stud) / 2, cy + h / 2 - stud / 2, stud, stud);
            sb.Draw(pixel, sRect, OuterOutline);
            sb.Draw(pixel, Shrink(sRect, 1), MetalLight);
            if (stud >= 6)
                sb.Draw(pixel, Shrink(sRect, 2), GoldBevel);
        }

        /// <summary>
        /// Draws a raised double-bevel metallic footer button with an embossed gold icon,
        /// supporting normal, active, pressed (darkened + slightly sunken), and disabled states.
        /// </summary>
        public static void DrawMetallicButton(
            SpriteBatch sb,
            Texture2D pixel,
            Rectangle rect,
            Texture2D? icon,
            bool active,
            bool pressed,
            bool disabled,
            float uniformScale)
        {
            if (rect.Width <= 4 || rect.Height <= 4)
                return;

            Texture2D? plate = disabled ? _btnDisabledTex
                : pressed ? _btnPressedTex
                : active ? _btnActiveTex
                : _btnNormalTex;

            if (plate != null && !plate.IsDisposed)
            {
                sb.Draw(plate, rect, Color.White);
            }
            else
            {
                Color bg = disabled ? MetalDeep : pressed ? MetalDark : active ? Color.FromNonPremultiplied(78, 60, 26, 250) : Color.FromNonPremultiplied(48, 52, 60, 250);
                DrawBevelBorder(sb, pixel, rect, 2, pressed ? MetalDeep : MetalBright, pressed ? MetalMid : MetalDeep);
                sb.Draw(pixel, Shrink(rect, 2), bg);
            }

            if (icon != null && !icon.IsDisposed)
            {
                int sz = Math.Max(16, (int)MathF.Round(Math.Min(rect.Width, rect.Height) * 0.62f));
                int sink = pressed && !disabled ? Math.Max(1, (int)MathF.Round(1.8f * uniformScale)) : 0;
                var ir = new Rectangle(
                    rect.X + (rect.Width - sz) / 2 + sink,
                    rect.Y + (rect.Height - sz) / 2 + sink,
                    sz,
                    sz);

                Color tint = disabled
                    ? Color.FromNonPremultiplied(135, 138, 146, 155)
                    : pressed
                        ? Color.FromNonPremultiplied(212, 186, 128, 240)
                        : active
                            ? Color.FromNonPremultiplied(255, 240, 178, 255)
                            : Color.White;

                sb.Draw(icon, ir, tint);
            }
        }

        public static void DrawBevelBorder(SpriteBatch sb, Texture2D pixel, Rectangle r, int thickness, Color topLeft, Color bottomRight)
        {
            if (r.Width <= 0 || r.Height <= 0 || thickness <= 0)
                return;

            int t = Math.Clamp(thickness, 1, Math.Min(r.Width, r.Height) / 2);
            sb.Draw(pixel, new Rectangle(r.X, r.Y, r.Width, t), topLeft);
            sb.Draw(pixel, new Rectangle(r.X, r.Y, t, r.Height), topLeft);
            sb.Draw(pixel, new Rectangle(r.X, r.Bottom - t, r.Width, t), bottomRight);
            sb.Draw(pixel, new Rectangle(r.Right - t, r.Y, t, r.Height), bottomRight);
        }

        public static void DrawRectBorder(SpriteBatch sb, Texture2D pixel, Rectangle r, int thickness, Color color)
        {
            if (r.Width <= 0 || r.Height <= 0 || thickness <= 0)
                return;

            int t = Math.Clamp(thickness, 1, Math.Min(r.Width, r.Height) / 2);
            sb.Draw(pixel, new Rectangle(r.X, r.Y, r.Width, t), color);
            sb.Draw(pixel, new Rectangle(r.X, r.Bottom - t, r.Width, t), color);
            int innerH = r.Height - t * 2;
            if (innerH > 0)
            {
                sb.Draw(pixel, new Rectangle(r.X, r.Y + t, t, innerH), color);
                sb.Draw(pixel, new Rectangle(r.Right - t, r.Y + t, t, innerH), color);
            }
        }

        private static Rectangle Shrink(Rectangle r, int amount)
            => new(r.X + amount, r.Y + amount, Math.Max(0, r.Width - amount * 2), Math.Max(0, r.Height - amount * 2));

        private static void DrawTiledClamped(SpriteBatch sb, Texture2D tex, Rectangle? srcOpt, Rectangle dest, int tileW, int tileH, Color tint)
        {
            int sw = srcOpt?.Width ?? tex.Width;
            int sh = srcOpt?.Height ?? tex.Height;
            int sx0 = srcOpt?.X ?? 0;
            int sy0 = srcOpt?.Y ?? 0;
            if (sw <= 0 || sh <= 0 || tileW <= 0 || tileH <= 0 || dest.Width <= 0 || dest.Height <= 0)
                return;

            for (int y = dest.Y; y < dest.Bottom; y += tileH)
            {
                int drawH = Math.Min(tileH, dest.Bottom - y);
                int srcH = Math.Max(1, (int)MathF.Round(sh * (drawH / (float)tileH)));
                for (int x = dest.X; x < dest.Right; x += tileW)
                {
                    int drawW = Math.Min(tileW, dest.Right - x);
                    int srcW = Math.Max(1, (int)MathF.Round(sw * (drawW / (float)tileW)));
                    sb.Draw(tex, new Rectangle(x, y, drawW, drawH), new Rectangle(sx0, sy0, Math.Min(sw, srcW), Math.Min(sh, srcH)), tint);
                }
            }
        }

        // ═══════════════════════════════════════════════════════════════════════
        // High-Resolution Procedural Classic MU Texture Generators
        // ═══════════════════════════════════════════════════════════════════════

        private static float Hash2D(int x, int y, int seed)
        {
            unchecked
            {
                uint n = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                n = (n ^ (n >> 13)) * 1274126177u;
                n ^= n >> 16;
                return (n & 0xFFFFu) / 65535f;
            }
        }

        private static float TileableValueNoise(float x, float y, int period, int seed)
        {
            int xi = (int)MathF.Floor(x);
            int yi = (int)MathF.Floor(y);
            float fx = x - xi;
            float fy = y - yi;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);

            int x0 = ((xi % period) + period) % period;
            int y0 = ((yi % period) + period) % period;
            int x1 = (x0 + 1) % period;
            int y1 = (y0 + 1) % period;

            float v00 = Hash2D(x0, y0, seed);
            float v10 = Hash2D(x1, y0, seed);
            float v01 = Hash2D(x0, y1, seed);
            float v11 = Hash2D(x1, y1, seed);

            float vx0 = v00 + (v10 - v00) * ux;
            float vx1 = v01 + (v11 - v01) * ux;
            return vx0 + (vx1 - vx0) * uy;
        }

        private static float TileableFbm(float u, float v, int baseFreq, int octaves, int seed)
        {
            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;
            int freq = baseFreq;
            for (int o = 0; o < octaves; o++)
            {
                sum += TileableValueNoise(u * freq, v * freq, freq, seed + o * 31) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2;
            }
            return norm > 0f ? sum / norm : 0.5f;
        }

        private static Texture2D CreateStoneMetalTileTexture(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float macro = TileableFbm(u, v, 4, 4, 17);
                    float fine = TileableFbm(u, v, 16, 3, 91);
                    float brush = TileableValueNoise(u * 8f, v * 64f, 64, 211) * 0.5f + 0.5f;
                    float grain = Hash2D(x, y, 503);

                    // Subtle dark hammered slate-stone base with carved seam cracks
                    float h = macro * 0.55f + fine * 0.27f + brush * 0.08f + grain * 0.10f;
                    float seam = 1f;
                    if (MathF.Abs(macro - 0.50f) < 0.012f && fine > 0.42f)
                        seam = 0.78f;

                    float lum = (19f + h * 26f) * seam;
                    byte r = (byte)Math.Clamp(lum * 0.96f, 0f, 255f);
                    byte g = (byte)Math.Clamp(lum * 1.00f, 0f, 255f);
                    byte b = (byte)Math.Clamp(lum * 1.09f, 0f, 255f);
                    px[y * size + x] = new Color(r, g, b, (byte)255);
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreateCornerOrnamentTexture(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)(size - 1); // 0..1 (top-left corner is 0,0)
                for (int x = 0; x < size; x++)
                {
                    float nx = x / (float)(size - 1);

                    // Sculpted L-bracket shield arms
                    float hBar = MobileHudTheme.SdRoundedBox(nx - 0.44f, ny - 0.135f, 0.45f, 0.13f, 0.05f);
                    float vBar = MobileHudTheme.SdRoundedBox(nx - 0.135f, ny - 0.44f, 0.13f, 0.45f, 0.05f);
                    // Diagonal gothic corner gusset plate
                    float diag = (nx + ny) - 0.54f;
                    float box = MathF.Max(MathF.Max(-nx, -ny), MathF.Max(nx - 0.88f, ny - 0.88f));
                    float plate = MathF.Max(diag, box);

                    // Decorative stepped outer fillet tips
                    float tipH = MobileHudTheme.SdRoundedBox(nx - 0.88f, ny - 0.12f, 0.10f, 0.09f, 0.04f);
                    float tipV = MobileHudTheme.SdRoundedBox(nx - 0.12f, ny - 0.88f, 0.09f, 0.10f, 0.04f);
                    // Curved inner scroll collar
                    float arcR = MathF.Sqrt((nx - 0.44f) * (nx - 0.44f) + (ny - 0.44f) * (ny - 0.44f));
                    float scroll = MathF.Abs(arcR - 0.25f) - 0.052f;
                    if (nx > 0.45f || ny > 0.45f)
                        scroll = 1f;

                    float bodyD = MathF.Min(MathF.Min(hBar, vBar), MathF.Min(plate, MathF.Min(tipH, tipV)));
                    bodyD = MathF.Min(bodyD, scroll);

                    float alpha = Math.Clamp(0.5f - bodyD * (size * 0.5f), 0f, 1f);
                    if (alpha <= 0.002f)
                    {
                        px[y * size + x] = Color.Transparent;
                        continue;
                    }

                    // Bevel lighting from top-left (-0.7, -0.7)
                    float bevel = Math.Clamp(-bodyD * 14f, 0f, 1f);
                    float rimLight = MathF.Max(0f, 1f - (nx + ny) * 0.95f);
                    float metalNoise = (Hash2D(x, y, 71) - 0.5f) * 14f;

                    float baseShade;
                    if (bodyD > -0.022f)
                    {
                        // Dark crisp metallic outline
                        baseShade = 22f;
                    }
                    else if (bodyD > -0.062f)
                    {
                        // Bright raised chamfered rim
                        baseShade = 128f + rimLight * 98f;
                    }
                    else
                    {
                        // Brushed silver-steel interior plate
                        baseShade = 84f + rimLight * 74f + bevel * 18f + metalNoise;
                    }

                    // Domed circular corner rivet boss at (0.20, 0.20)
                    float rx = nx - 0.20f;
                    float ry = ny - 0.20f;
                    float rd = MathF.Sqrt(rx * rx + ry * ry);
                    float rivetTintGold = 0f;
                    if (rd < 0.115f)
                    {
                        if (rd > 0.088f)
                        {
                            baseShade = 28f; // dark socket ring
                        }
                        else
                        {
                            float spec = MathF.Exp(-((rx + 0.032f) * (rx + 0.032f) + (ry + 0.032f) * (ry + 0.032f)) / 0.0016f);
                            baseShade = 128f + spec * 122f - rd * 360f;
                            rivetTintGold = 0.22f;
                        }
                    }

                    // Engraved small accent diamond at (0.40, 0.13) and (0.13, 0.40)
                    float d1 = MathF.Abs(nx - 0.46f) + MathF.Abs(ny - 0.13f);
                    float d2 = MathF.Abs(nx - 0.13f) + MathF.Abs(ny - 0.46f);
                    if (d1 < 0.055f || d2 < 0.055f)
                    {
                        baseShade = Math.Min(245f, baseShade * 1.16f + 16f);
                        rivetTintGold = 0.35f;
                    }

                    // Slight dark cast shadow on far bottom-right inner edges
                    float r = Math.Clamp(baseShade * (0.98f + rivetTintGold * 0.24f), 0f, 255f);
                    float g = Math.Clamp(baseShade * (1.00f + rivetTintGold * 0.04f), 0f, 255f);
                    float b = Math.Clamp(baseShade * (1.05f - rivetTintGold * 0.34f), 0f, 255f);
                    px[y * size + x] = new Color(
                        (byte)(r * alpha),
                        (byte)(g * alpha),
                        (byte)(b * alpha),
                        (byte)(255f * alpha));
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreateHeaderCenterBandTexture(GraphicsDevice gd, int width, int height)
        {
            var px = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = y / (float)(height - 1); // 0..1
                for (int x = 0; x < width; x++)
                {
                    float u = x / (float)width;
                    float brush = (TileableValueNoise(u * 12f, ny * 24f, 24, 307) - 0.5f) * 14f;

                    float alpha = 1f;
                    if (ny < 0.04f || ny > 0.96f)
                    {
                        px[y * width + x] = Color.Transparent;
                        continue;
                    }

                    float r, g, b;
                    if (ny < 0.11f || ny > 0.89f)
                    {
                        // Outer dark iron outline
                        r = 12; g = 14; b = 18;
                    }
                    else if (ny < 0.20f)
                    {
                        // Upper raised silver chamfer
                        r = 194 + brush; g = 200 + brush; b = 210 + brush;
                    }
                    else if (ny > 0.80f)
                    {
                        // Lower shadow chamfer
                        r = 74 + brush; g = 78 + brush; b = 86 + brush;
                    }
                    else if (ny < 0.26f || ny > 0.74f)
                    {
                        // Fine engraved gold-bronze trim line
                        r = 166; g = 136; b = 78;
                    }
                    else
                    {
                        // Dark brushed slate-steel nameplate interior
                        float arch = 1f - MathF.Abs(ny - 0.5f) * 1.4f;
                        float lum = 30f + arch * 24f + brush * 0.45f;
                        r = lum * 0.96f;
                        g = lum * 1.00f;
                        b = lum * 1.12f;
                    }

                    px[y * width + x] = new Color(
                        (byte)(Math.Clamp(r, 0f, 255f) * alpha),
                        (byte)(Math.Clamp(g, 0f, 255f) * alpha),
                        (byte)(Math.Clamp(b, 0f, 255f) * alpha),
                        (byte)(255f * alpha));
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, width, height, px);
        }

        private static Texture2D CreateHeaderFinialTexture(GraphicsDevice gd, int width, int height)
        {
            var px = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = y / (float)(height - 1);
                float cy = (ny - 0.5f) * 2f; // -1..1
                for (int x = 0; x < width; x++)
                {
                    float nx = x / (float)(width - 1); // 0=left tip, 1=joins center band

                    // Tapered gothic spear/wing silhouette converging cleanly to right-hand band
                    float halfHeight = 0.88f * MathF.Pow(Math.Clamp((nx - 0.04f) / 0.55f, 0f, 1f), 0.52f);
                    float dTip = MathF.Abs(cy) - Math.Max(0.06f, halfHeight);
                    // Right side flush with center band edges (ny in 0.04..0.96)
                    float dRight = nx > 0.72f ? MathF.Abs(cy) - 0.92f : dTip;
                    float d = nx < 0.04f ? 1f : MathF.Min(dRight, nx > 0.72f ? 1f : dTip);

                    // Decorative upper/lower wing curl notches
                    float jewelX = nx - 0.62f;
                    float jewelY = cy;
                    float jewelD = MathF.Sqrt(jewelX * jewelX * 1.4f + jewelY * jewelY);

                    float alpha = nx > 0.92f
                        ? (ny >= 0.04f && ny <= 0.96f ? 1f : 0f)
                        : Math.Clamp(0.5f - d * (height * 0.45f), 0f, 1f);

                    if (alpha <= 0.002f)
                    {
                        px[y * width + x] = Color.Transparent;
                        continue;
                    }

                    // Match seamless center band profile on the right edge (nx >= 0.75)
                    float r, g, b;
                    float brush = (Hash2D(x, y, 313) - 0.5f) * 10f;
                    if (nx >= 0.78f)
                    {
                        if (ny < 0.11f || ny > 0.89f) { r = 12; g = 14; b = 18; }
                        else if (ny < 0.20f) { r = 194 + brush; g = 200 + brush; b = 210 + brush; }
                        else if (ny > 0.80f) { r = 74 + brush; g = 78 + brush; b = 86 + brush; }
                        else if (ny < 0.26f || ny > 0.74f) { r = 166; g = 136; b = 78; }
                        else
                        {
                            float arch = 1f - MathF.Abs(ny - 0.5f) * 1.4f;
                            float lum = 30f + arch * 24f + brush * 0.4f;
                            r = lum * 0.96f; g = lum; b = lum * 1.12f;
                        }
                    }
                    else if (d > -0.09f)
                    {
                        r = 16; g = 18; b = 22;
                    }
                    else
                    {
                        float shade = (cy < 0f ? 168f : 86f) + nx * 38f + brush;
                        r = shade * 0.98f; g = shade; b = shade * 1.06f;
                    }

                    // Silver-gold decorative diamond boss on the finial
                    if (jewelD < 0.28f)
                    {
                        if (jewelD > 0.22f) { r = 24; g = 22; b = 20; }
                        else
                        {
                            float spec = MathF.Exp(-((jewelX + 0.05f) * (jewelX + 0.05f) + (jewelY + 0.08f) * (jewelY + 0.08f)) / 0.018f);
                            r = 168 + spec * 86;
                            g = 134 + spec * 102;
                            b = 62 + spec * 96;
                        }
                    }

                    px[y * width + x] = new Color(
                        (byte)(Math.Clamp(r, 0f, 255f) * alpha),
                        (byte)(Math.Clamp(g, 0f, 255f) * alpha),
                        (byte)(Math.Clamp(b, 0f, 255f) * alpha),
                        (byte)(255f * alpha));
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, width, height, px);
        }

        private static Texture2D CreateRecessedCellTexture(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)(size - 1);
                for (int x = 0; x < size; x++)
                {
                    float nx = x / (float)(size - 1);
                    float noise = (Hash2D(x, y, 419) - 0.5f) * 4.5f;

                    float r, g, b;
                    // Outer dark grid groove
                    if (x < 3 || y < 3 || x >= size - 3 || y >= size - 3)
                    {
                        r = 7; g = 8; b = 10;
                    }
                    // Inner recessed bevel: shadow on top/left, subtle raised steel catch-light on bottom/right
                    else if (x < 6 || y < 6)
                    {
                        r = 18; g = 20; b = 26;
                    }
                    else if (x >= size - 6 || y >= size - 6)
                    {
                        r = 68; g = 73; b = 82;
                    }
                    else if (x < 10 || y < 10)
                    {
                        // Soft inner ambient shadow
                        r = 11 + noise; g = 13 + noise; b = 17 + noise;
                    }
                    else
                    {
                        // Concave dark slate-iron cell floor with subtle diagonal sheen
                        float sheen = (nx * 0.4f + ny * 0.6f) * 9f;
                        float vignette = 1f - 0.24f * (MathF.Abs(nx - 0.5f) + MathF.Abs(ny - 0.5f));
                        float lum = (14f + sheen) * vignette + noise * 0.6f;
                        r = lum * 0.94f;
                        g = lum * 1.00f;
                        b = lum * 1.12f;
                    }

                    px[y * size + x] = new Color(
                        (byte)Math.Clamp(r, 0f, 255f),
                        (byte)Math.Clamp(g, 0f, 255f),
                        (byte)Math.Clamp(b, 0f, 255f),
                        (byte)255);
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreateMetallicButtonTexture(GraphicsDevice gd, int size, bool pressed, bool active, bool disabled)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)(size - 1);
                for (int x = 0; x < size; x++)
                {
                    float nx = x / (float)(size - 1);
                    float dEdge = MathF.Min(MathF.Min(nx, 1f - nx), MathF.Min(ny, 1f - ny));
                    float brush = (TileableValueNoise(nx * 6f, ny * 22f, 22, 601) - 0.5f) * 10f;
                    bool isTopLeft = (nx + ny) < 1f;

                    float r, g, b;
                    if (dEdge < 0.032f)
                    {
                        // Outer crisp dark outline
                        r = 10; g = 11; b = 14;
                    }
                    else if (dEdge < 0.072f)
                    {
                        // Outer metallic bevel
                        bool lit = pressed ? !isTopLeft : isTopLeft;
                        if (disabled) { r = lit ? 68 : 34; g = lit ? 72 : 36; b = lit ? 78 : 40; }
                        else if (active) { r = lit ? 236 : 98; g = lit ? 196 : 74; b = lit ? 110 : 32; }
                        else { r = lit ? 192 : 44; g = lit ? 198 : 48; b = lit ? 208 : 54; }
                    }
                    else if (dEdge < 0.105f)
                    {
                        // Double-border recessed dark channel
                        r = active ? 58 : 20;
                        g = active ? 44 : 22;
                        b = active ? 18 : 26;
                    }
                    else if (dEdge < 0.138f)
                    {
                        // Inner raised bevel
                        bool lit = pressed ? !isTopLeft : isTopLeft;
                        if (disabled) { r = lit ? 60 : 32; g = lit ? 64 : 34; b = lit ? 70 : 38; }
                        else if (active) { r = lit ? 198 : 82; g = lit ? 158 : 62; b = lit ? 82 : 24; }
                        else { r = lit ? 148 : 38; g = lit ? 154 : 42; b = lit ? 164 : 48; }
                    }
                    else
                    {
                        // Brushed metallic pillow center
                        float dome = 1f - ((nx - 0.5f) * (nx - 0.5f) + (ny - 0.5f) * (ny - 0.5f)) * 1.15f;
                        float grad = (pressed ? 0.72f : 1f) * (0.85f + (1f - ny) * 0.30f) * Math.Clamp(dome, 0.55f, 1.05f);
                        if (disabled)
                        {
                            float lum = 34f * grad + brush * 0.3f;
                            r = lum; g = lum * 1.02f; b = lum * 1.05f;
                        }
                        else if (active)
                        {
                            r = 92f * grad + brush * 0.6f;
                            g = 68f * grad + brush * 0.45f;
                            b = 26f * grad + brush * 0.25f;
                        }
                        else
                        {
                            float lum = 52f * grad + brush * 0.55f;
                            r = lum * 0.96f;
                            g = lum * 1.00f;
                            b = lum * 1.08f;
                        }
                    }

                    // Corner micro-rivets on raised button corners
                    if (!disabled && dEdge > 0.040f && dEdge < 0.095f)
                    {
                        float rx = MathF.Min(nx, 1f - nx) - 0.068f;
                        float ry = MathF.Min(ny, 1f - ny) - 0.068f;
                        if (rx * rx + ry * ry < 0.00055f)
                        {
                            r = Math.Min(255f, r + 52f);
                            g = Math.Min(255f, g + 50f);
                            b = Math.Min(255f, b + 46f);
                        }
                    }

                    px[y * size + x] = new Color(
                        (byte)Math.Clamp(r, 0f, 255f),
                        (byte)Math.Clamp(g, 0f, 255f),
                        (byte)Math.Clamp(b, 0f, 255f),
                        (byte)255);
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreateCoinStackTexture(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];

            // 6 layered gold coins forming a classic MU Zen coin pile (back-to-front painter order)
            (float cx, float cy, float rx, float ry, float thickness)[] coins =
            {
                (-0.24f,  0.34f, 0.38f, 0.16f, 0.14f), // bottom-left
                ( 0.24f,  0.34f, 0.38f, 0.16f, 0.14f), // bottom-right
                (-0.22f,  0.14f, 0.38f, 0.16f, 0.14f), // mid-left
                ( 0.22f,  0.10f, 0.38f, 0.16f, 0.14f), // mid-right
                (-0.18f, -0.06f, 0.37f, 0.155f, 0.14f), // upper-left
                ( 0.04f, -0.22f, 0.39f, 0.165f, 0.14f)  // top hero coin
            };

            float half = (size - 1) * 0.5f;
            float aa = size * 0.42f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float cr = 0f, cg = 0f, cb = 0f, ca = 0f;

                    for (int i = 0; i < coins.Length; i++)
                    {
                        var c = coins[i];
                        // Side cylinder edge (extruded downward)
                        float sideX = (nx - c.cx) / c.rx;
                        float sideTopY = c.cy;
                        float sideBotY = c.cy + c.thickness;
                        float inX = MathF.Abs(sideX) - 1f;
                        float sideAlpha = 0f;
                        if (ny >= sideTopY && ny <= sideBotY + c.ry)
                        {
                            float bottomCurve = MathF.Sqrt(MathF.Max(0f, 1f - sideX * sideX)) * c.ry;
                            float dSide = MathF.Max(inX, (ny - (sideBotY + bottomCurve)) / c.ry);
                            sideAlpha = Math.Clamp(0.5f - dSide * aa * 0.4f, 0f, 1f);
                        }

                        if (sideAlpha > 0.004f)
                        {
                            float ribbed = MathF.Sin((nx - c.cx) * 90f) * 14f;
                            float shade = 0.52f + (1f - Math.Abs(sideX)) * 0.45f;
                            float sr = Math.Clamp((178f + ribbed) * shade, 48f, 232f);
                            float sg = Math.Clamp((126f + ribbed * 0.7f) * shade, 32f, 180f);
                            float sb = Math.Clamp(28f * shade, 10f, 64f);
                            if (MathF.Abs(sideX) > 0.90f) { sr *= 0.55f; sg *= 0.52f; sb *= 0.48f; }
                            float inv = 1f - sideAlpha;
                            cr = sr * sideAlpha + cr * inv;
                            cg = sg * sideAlpha + cg * inv;
                            cb = sb * sideAlpha + cb * inv;
                            ca = sideAlpha + ca * inv;
                        }

                        // Top elliptical coin face
                        float tx = (nx - c.cx) / c.rx;
                        float ty = (ny - c.cy) / c.ry;
                        float td = MathF.Sqrt(tx * tx + ty * ty) - 1f;
                        float topAlpha = Math.Clamp(0.5f - td * aa * 0.35f, 0f, 1f);
                        if (topAlpha > 0.004f)
                        {
                            float fr, fg, fb;
                            if (td > -0.10f)
                            {
                                // Crisp dark-bronze outer rim
                                fr = 128f; fg = 84f; fb = 20f;
                            }
                            else if (td > -0.22f)
                            {
                                // Raised gleaming coin lip
                                fr = 255f; fg = 228f; fb = 128f;
                            }
                            else
                            {
                                float spec = MathF.Exp(-((tx + 0.32f) * (tx + 0.32f) + (ty + 0.28f) * (ty + 0.28f)) / 0.24f);
                                fr = 226f + spec * 29f;
                                fg = 178f + spec * 62f;
                                fb = 54f + spec * 96f;
                                // Tiny recessed center emblem dot
                                float er = MathF.Sqrt(tx * tx + ty * ty);
                                if (er < 0.32f && er > 0.22f)
                                {
                                    fr *= 0.80f; fg *= 0.78f; fb *= 0.72f;
                                }
                            }
                            float inv = 1f - topAlpha;
                            cr = fr * topAlpha + cr * inv;
                            cg = fg * topAlpha + cg * inv;
                            cb = fb * topAlpha + cb * inv;
                            ca = topAlpha + ca * inv;
                        }
                    }

                    px[y * size + x] = ca <= 0.002f
                        ? Color.Transparent
                        : new Color((byte)Math.Clamp(cr, 0f, 255f), (byte)Math.Clamp(cg, 0f, 255f), (byte)Math.Clamp(cb, 0f, 255f), (byte)Math.Clamp(255f * ca, 0f, 255f));
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Color ShadeEmbossedGold(float dist, float ny, float aa)
        {
            float outerAlpha = Math.Clamp(0.5f - (dist - 0.055f) * aa, 0f, 1f);
            float fillAlpha = Math.Clamp(0.5f - dist * aa, 0f, 1f);
            if (outerAlpha <= 0.002f)
                return Color.Transparent;

            if (fillAlpha <= 0.01f)
            {
                // Crisp dark contact outline around the gold icon
                return new Color((byte)(16 * outerAlpha), (byte)(12 * outerAlpha), (byte)(8 * outerAlpha), (byte)(240 * outerAlpha));
            }

            float shine = Math.Clamp(0.5f - ny * 0.65f, 0f, 1f);
            float bevelEdge = Math.Clamp(-dist * 10f, 0f, 1f);
            Color topGold = Color.Lerp(GoldMid, GoldBright, shine);
            Color shaded = Color.Lerp(GoldDark, topGold, 0.45f + bevelEdge * 0.55f);
            return new Color(
                (byte)(shaded.R * fillAlpha + 16 * (outerAlpha - fillAlpha)),
                (byte)(shaded.G * fillAlpha + 12 * (outerAlpha - fillAlpha)),
                (byte)(shaded.B * fillAlpha + 8 * (outerAlpha - fillAlpha)),
                (byte)(255f * outerAlpha));
        }

        private static Texture2D CreateEmbossedCloseIcon(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.72f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float d1 = MobileHudTheme.SdSegment(nx, ny, -0.50f, -0.50f, 0.50f, 0.50f) - 0.125f;
                    float d2 = MobileHudTheme.SdSegment(nx, ny, 0.50f, -0.50f, -0.50f, 0.50f) - 0.125f;
                    px[y * size + x] = ShadeEmbossedGold(MathF.Min(d1, d2), ny, aa);
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreateEmbossedHammerIcon(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.72f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float handle = MobileHudTheme.SdSegment(nx, ny, -0.52f, 0.54f, 0.24f, -0.22f) - 0.088f;
                    float head = MobileHudTheme.SdSegment(nx, ny, -0.04f, -0.50f, 0.52f, 0.06f) - 0.165f;
                    float claw = MobileHudTheme.SdSegment(nx, ny, -0.10f, -0.44f, 0.04f, -0.58f) - 0.075f;
                    float d = MathF.Min(handle, MathF.Min(head, claw));
                    px[y * size + x] = ShadeEmbossedGold(d, ny, aa);
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreateEmbossedChestIcon(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.72f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float body = MobileHudTheme.SdRoundedBox(nx, ny - 0.14f, 0.58f, 0.34f, 0.06f);
                    float lid = MobileHudTheme.SdRoundedBox(nx, ny + 0.26f, 0.56f, 0.22f, 0.16f);
                    float seam = MathF.Abs(ny + 0.06f) - 0.048f;
                    float clasp = MobileHudTheme.SdRoundedBox(nx, ny + 0.04f, 0.11f, 0.13f, 0.03f);
                    float d = MathF.Min(MathF.Max(MathF.Min(body, lid), -seam), clasp);
                    px[y * size + x] = ShadeEmbossedGold(d, ny, aa);
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreateEmbossedPlusIcon(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.72f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float h = MobileHudTheme.SdRoundedBox(nx, ny, 0.54f, 0.135f, 0.045f);
                    float v = MobileHudTheme.SdRoundedBox(nx, ny, 0.135f, 0.54f, 0.045f);
                    px[y * size + x] = ShadeEmbossedGold(MathF.Min(h, v), ny, aa);
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreateSlotSilhouetteTexture(GraphicsDevice gd, int size, byte slotId)
        {
            var px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.65f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float d = slotId switch
                    {
                        0 => SdSword(nx, ny),
                        1 => SdShield(nx, ny),
                        2 => SdHelm(nx, ny),
                        3 => SdArmor(nx, ny),
                        4 => SdPants(nx, ny),
                        5 => SdGloves(nx, ny),
                        6 => SdBoots(nx, ny),
                        7 => SdWings(nx, ny),
                        8 => SdPet(nx, ny),
                        9 => SdNecklace(nx, ny),
                        _ => SdRing(nx, ny)
                    };

                    float alpha = Math.Clamp(0.5f - d * aa, 0f, 1f);
                    if (alpha <= 0.002f)
                    {
                        px[y * size + x] = Color.Transparent;
                        continue;
                    }

                    // Soft embossed silver-gray ghost silhouette
                    float emboss = Math.Clamp(0.55f - ny * 0.28f + MathF.Min(0.25f, -d * 1.4f), 0.25f, 0.92f);
                    float a = alpha * 0.42f;
                    byte r = (byte)(156 * emboss * a);
                    byte g = (byte)(162 * emboss * a);
                    byte b = (byte)(172 * emboss * a);
                    px[y * size + x] = new Color(r, g, b, (byte)(255 * a));
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static float SdSword(float x, float y)
        {
            float blade = MobileHudTheme.SdSegment(x, y, -0.34f, 0.34f, 0.56f, -0.56f) - 0.085f;
            float guard = MobileHudTheme.SdSegment(x, y, -0.34f, -0.02f, 0.02f, 0.34f) - 0.06f;
            float hilt = MobileHudTheme.SdSegment(x, y, -0.56f, 0.56f, -0.22f, 0.22f) - 0.05f;
            return MathF.Min(blade, MathF.Min(guard, hilt));
        }

        private static float SdShield(float x, float y)
        {
            float top = MobileHudTheme.SdRoundedBox(x, y + 0.14f, 0.44f, 0.36f, 0.10f);
            float taper = MathF.Abs(x) - (0.48f * MathF.Max(0f, 1f - MathF.Max(0f, y - 0.05f) * 1.48f));
            return MathF.Max(y - 0.64f, MathF.Max(-y - 0.52f, MathF.Min(top, MathF.Max(taper, -y - 0.1f))));
        }

        private static float SdHelm(float x, float y)
        {
            float dome = MathF.Sqrt(x * x + (y + 0.06f) * (y + 0.06f)) - 0.46f;
            float cheek = MobileHudTheme.SdRoundedBox(x, y - 0.24f, 0.42f, 0.26f, 0.08f);
            float visor = MobileHudTheme.SdRoundedBox(x, y - 0.12f, 0.22f, 0.07f, 0.03f);
            return MathF.Max(MathF.Min(dome, cheek), -visor);
        }

        private static float SdArmor(float x, float y)
        {
            float torso = MobileHudTheme.SdRoundedBox(x, y - 0.04f, 0.36f, 0.52f, 0.10f);
            float shL = MobileHudTheme.SdRoundedBox(x + 0.42f, y + 0.28f, 0.20f, 0.20f, 0.08f);
            float shR = MobileHudTheme.SdRoundedBox(x - 0.42f, y + 0.28f, 0.20f, 0.20f, 0.08f);
            float neck = MathF.Sqrt(x * x + (y + 0.54f) * (y + 0.54f)) - 0.18f;
            return MathF.Max(MathF.Min(torso, MathF.Min(shL, shR)), -neck);
        }

        private static float SdPants(float x, float y)
        {
            float waist = MobileHudTheme.SdRoundedBox(x, y + 0.36f, 0.44f, 0.14f, 0.05f);
            float legL = MobileHudTheme.SdRoundedBox(x + 0.23f, y - 0.12f, 0.18f, 0.44f, 0.06f);
            float legR = MobileHudTheme.SdRoundedBox(x - 0.23f, y - 0.12f, 0.18f, 0.44f, 0.06f);
            return MathF.Min(waist, MathF.Min(legL, legR));
        }

        private static float SdGloves(float x, float y)
        {
            float palm = MobileHudTheme.SdRoundedBox(x, y - 0.08f, 0.34f, 0.40f, 0.12f);
            float thumb = MobileHudTheme.SdSegment(x, y, -0.32f, 0.06f, -0.48f, -0.22f) - 0.10f;
            return MathF.Min(palm, thumb);
        }

        private static float SdBoots(float x, float y)
        {
            float shaft = MobileHudTheme.SdRoundedBox(x + 0.10f, y + 0.08f, 0.24f, 0.44f, 0.08f);
            float foot = MobileHudTheme.SdRoundedBox(x - 0.14f, y - 0.38f, 0.40f, 0.16f, 0.10f);
            return MathF.Min(shaft, foot);
        }

        private static float SdWings(float x, float y)
        {
            float ax = MathF.Abs(x);
            float upper = MobileHudTheme.SdSegment(ax, y, 0.08f, 0.12f, 0.72f, -0.38f) - 0.14f;
            float mid = MobileHudTheme.SdSegment(ax, y, 0.10f, 0.20f, 0.62f, 0.02f) - 0.11f;
            float low = MobileHudTheme.SdSegment(ax, y, 0.10f, 0.26f, 0.42f, 0.30f) - 0.09f;
            return MathF.Min(upper, MathF.Min(mid, low));
        }

        private static float SdPet(float x, float y)
        {
            float body = MathF.Sqrt(x * x + (y - 0.12f) * (y - 0.12f)) - 0.26f;
            float head = MathF.Sqrt(x * x + (y + 0.28f) * (y + 0.28f)) - 0.20f;
            float wingL = MobileHudTheme.SdSegment(x, y, -0.14f, 0.04f, -0.58f, -0.24f) - 0.09f;
            float wingR = MobileHudTheme.SdSegment(x, y, 0.14f, 0.04f, 0.58f, -0.24f) - 0.09f;
            return MathF.Min(MathF.Min(body, head), MathF.Min(wingL, wingR));
        }

        private static float SdNecklace(float x, float y)
        {
            float chain = MathF.Abs(MathF.Sqrt(x * x + (y + 0.10f) * (y + 0.10f)) - 0.42f) - 0.055f;
            float pendant = MathF.Abs(x) + MathF.Abs(y - 0.36f) - 0.20f;
            return MathF.Min(chain, pendant);
        }

        private static float SdRing(float x, float y)
        {
            float band = MathF.Abs(MathF.Sqrt(x * x + (y - 0.08f) * (y - 0.08f)) - 0.36f) - 0.085f;
            float gem = MathF.Abs(x) + MathF.Abs(y + 0.34f) - 0.18f;
            return MathF.Min(band, gem);
        }
    }
}
