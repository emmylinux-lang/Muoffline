#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Single source of truth for mobile HUD design tokens (colors, alphas, corner radii,
    /// layout typography scales) and shared cached SDF texture generators.
    /// Sampled from the 2778x1284 reference HUD mockup.
    /// </summary>
    public static class MobileHudTheme
    {
        // Primary accent & text tokens
        public static readonly Color GoldText = Color.FromNonPremultiplied(235, 194, 93, 255);          // #EBC25D
        public static readonly Color GoldTextActive = Color.FromNonPremultiplied(255, 224, 138, 255);   // #FFE08A
        public static readonly Color GoldDim = Color.FromNonPremultiplied(166, 134, 62, 235);
        public static readonly Color White = Color.FromNonPremultiplied(255, 255, 255, 255);
        public static readonly Color WhiteSoft = Color.FromNonPremultiplied(245, 245, 248, 245);
        public static readonly Color MutedGray = Color.FromNonPremultiplied(162, 166, 172, 230);
        public static readonly Color ZeroCountGray = Color.FromNonPremultiplied(158, 162, 168, 225);

        // Panel / button backgrounds (#0C0A0A ~85% alpha, soft rounded corners, no bright border)
        public static readonly Color PanelBg = Color.FromNonPremultiplied(12, 10, 10, 217);
        public static readonly Color PanelBgActive = Color.FromNonPremultiplied(38, 30, 16, 232);
        public static readonly Color PanelBgPressed = Color.FromNonPremultiplied(48, 42, 30, 238);
        public static readonly Color PanelShadow = Color.FromNonPremultiplied(0, 0, 0, 110);
        public static readonly Color PanelDivider = Color.FromNonPremultiplied(255, 255, 255, 42);
        public static readonly Color ActionBtnBg = Color.FromNonPremultiplied(12, 10, 10, 178);
        public static readonly Color ActionBtnBgPressed = Color.FromNonPremultiplied(44, 40, 36, 218);
        public static readonly Color ActionBtnRing = Color.FromNonPremultiplied(240, 242, 248, 245);
        public static readonly Color ActionBtnRingPressed = Color.FromNonPremultiplied(255, 224, 128, 255);
        public static readonly Color ActionClusterArc = Color.FromNonPremultiplied(238, 228, 206, 78);

        // Player status bar gradients (matte, no glossy highlight)
        public static readonly Color BarTrackNeutral = Color.FromNonPremultiplied(28, 26, 28, 225);
        public static readonly Color HpTop = Color.FromNonPremultiplied(201, 64, 74, 255);              // #C9404A
        public static readonly Color HpBottom = Color.FromNonPremultiplied(126, 39, 45, 255);           // #7E272D
        public static readonly Color MpTop = Color.FromNonPremultiplied(21, 91, 192, 255);              // #155BC0
        public static readonly Color MpBottom = Color.FromNonPremultiplied(12, 56, 128, 255);           // #0C3880
        public static readonly Color SpTop = Color.FromNonPremultiplied(144, 74, 153, 255);             // #904A99
        public static readonly Color SpBottom = Color.FromNonPremultiplied(93, 48, 103, 255);           // #5D3067

        // Top-bar circular utility buttons (no colored border, white icon)
        public static readonly Color UtilityBatteryBg = Color.FromNonPremultiplied(28, 99, 50, 226);    // #1C6332
        public static readonly Color UtilityChestBg = Color.FromNonPremultiplied(105, 87, 39, 226);     // #695727
        public static readonly Color UtilityCalendarBg = Color.FromNonPremultiplied(39, 80, 90, 226);    // #27505A
        public static readonly Color UtilityBatteryBgActive = Color.FromNonPremultiplied(42, 134, 68, 242);
        public static readonly Color UtilityChestBgActive = Color.FromNonPremultiplied(138, 114, 52, 242);
        public static readonly Color UtilityCalendarBgActive = Color.FromNonPremultiplied(54, 110, 122, 242);

        // Toggle switch next to minimap
        public static readonly Color ToggleTrackOn = Color.FromNonPremultiplied(138, 117, 72, 232);     // #8A7548
        public static readonly Color ToggleTrackOff = Color.FromNonPremultiplied(72, 62, 42, 215);
        public static readonly Color ToggleKnob = Color.FromNonPremultiplied(255, 243, 207, 255);       // #FFF3CF

        // Chat panel & header (transparent dark body ~45% alpha, no border, teal collapse tab)
        public static readonly Color ChatHeaderBg = Color.FromNonPremultiplied(34, 80, 92, 208);        // #22505C
        public static readonly Color ChatHeaderBgHover = Color.FromNonPremultiplied(44, 100, 114, 224);
        public static readonly Color ChatBodyBg = Color.FromNonPremultiplied(10, 10, 12, 115);          // ~45% alpha
        public static readonly Color ChatTextPlayer = Color.FromNonPremultiplied(255, 255, 255, 255);   // #FFFFFF
        public static readonly Color ChatTextSystem = Color.FromNonPremultiplied(111, 155, 255, 255);   // #6F9BFF
        public static readonly Color ChatTextWhisper = Color.FromNonPremultiplied(255, 138, 216, 255);  // #FF8AD8
        public static readonly Color ChatTextPrivate = GoldText;                                        // #EBC25D
        public static readonly Color ChatInputFieldBg = Color.FromNonPremultiplied(18, 16, 16, 220);

        // Minimap palette
        public static readonly Color MinimapHeaderBg = PanelBg;
        public static readonly Color MinimapZoomBg = Color.FromNonPremultiplied(10, 10, 12, 208);
        public static readonly Color MinimapZoomBgPressed = Color.FromNonPremultiplied(48, 44, 34, 232);
        public static readonly Color MinimapZoomBorder = Color.FromNonPremultiplied(255, 255, 255, 72);
        public static readonly Color MinimapZoomGlyph = Color.FromNonPremultiplied(245, 245, 248, 250);
        public static readonly Color MinimapPlayerDot = Color.FromNonPremultiplied(72, 232, 112, 255);
        public static readonly Color MinimapPlayerHalo = Color.FromNonPremultiplied(72, 232, 112, 115);

        // Bottom status strip colors
        public static readonly Color StatusGood = Color.FromNonPremultiplied(74, 214, 104, 255);
        public static readonly Color StatusWarn = GoldText;
        public static readonly Color StatusBad = Color.FromNonPremultiplied(240, 88, 76, 255);
        public static readonly Color StatusOfflineIcon = Color.FromNonPremultiplied(166, 174, 184, 225);

        // Shared target-lock active colors
        public static readonly Color TargetLockActiveBg = Color.FromNonPremultiplied(140, 38, 42, 200);
        public static readonly Color TargetLockActiveRing = Color.FromNonPremultiplied(235, 118, 112, 235);
        public static readonly Color TargetLockIcon = GoldText;
        public static readonly Color TargetLockIconActive = GoldTextActive;

        // Shared modal window tokens (Character / Inventory window, sampled from 2778x1284 reference)
        public static readonly Color WindowBgTop = Color.FromNonPremultiplied(26, 34, 46, 236);          // #1A222E
        public static readonly Color WindowBgBottom = Color.FromNonPremultiplied(10, 14, 20, 240);       // #0A0E14
        public static readonly Color WindowBackdropDim = Color.FromNonPremultiplied(0, 0, 0, 96);
        public static readonly Color WindowPanelBg = Color.FromNonPremultiplied(10, 10, 10, 236);        // #0A0A0A
        public static readonly Color WindowPanelBorder = Color.FromNonPremultiplied(46, 50, 54, 255);    // #2E3236
        public static readonly Color WindowOuterBorder = Color.FromNonPremultiplied(52, 60, 72, 220);
        public static readonly Color WindowNameText = Color.FromNonPremultiplied(202, 222, 254, 255);    // #CADEFE
        public static readonly Color WindowTabActiveBg = Color.FromNonPremultiplied(142, 122, 82, 255);  // #8E7A52
        public static readonly Color WindowTabActiveText = Color.FromNonPremultiplied(234, 206, 130, 255); // #EACE82
        public static readonly Color WindowTabInactiveBg = Color.FromNonPremultiplied(26, 26, 30, 255);  // #1A1A1E
        public static readonly Color WindowTabInactiveBorder = Color.FromNonPremultiplied(72, 76, 84, 220);
        public static readonly Color WindowCloseBg = Color.FromNonPremultiplied(22, 24, 28, 255);
        public static readonly Color WindowCloseBgPressed = Color.FromNonPremultiplied(44, 48, 56, 255);
        public static readonly Color WindowCloseBorder = Color.FromNonPremultiplied(86, 92, 102, 235);
        public static readonly Color WindowSlotEmptyBg = Color.FromNonPremultiplied(6, 6, 6, 255);       // #060606
        public static readonly Color WindowSlotEmptyBorder = Color.FromNonPremultiplied(22, 22, 22, 255);// #161616
        public static readonly Color WindowSlotFilledBg = Color.FromNonPremultiplied(30, 46, 46, 255);   // #1E2E2E

        // Shared geometry tokens (reference 2778x1284)
        public const float DefaultCornerRadius = 12f;
        public const float SmallCornerRadius = 8f;
        public const float PortraitCornerRadius = 10f;
        public const float BarCornerRadius = 3f;
        public const float WindowCornerRadius = 16f;
        public const float SlotCornerRadius = 5f;
        public const float ShadowOffsetY = 2f;

        /// <summary>
        /// Signed distance to a rounded rectangle centered at the origin.
        /// </summary>
        public static float SdRoundedBox(float px, float py, float halfW, float halfH, float radius)
        {
            float r = MathF.Min(radius, MathF.Min(halfW, halfH));
            float dx = MathF.Max(MathF.Abs(px) - (halfW - r), 0f);
            float dy = MathF.Max(MathF.Abs(py) - (halfH - r), 0f);
            float ox = MathF.Min(MathF.Max(MathF.Abs(px) - (halfW - r), MathF.Abs(py) - (halfH - r)), 0f);
            return MathF.Sqrt(dx * dx + dy * dy) + ox - r;
        }

        /// <summary>
        /// Signed distance from point (px, py) to segment (ax, ay)-(bx, by).
        /// </summary>
        public static float SdSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float pax = px - ax, pay = py - ay;
            float bax = bx - ax, bay = by - ay;
            float denom = bax * bax + bay * bay;
            float h = denom > 1e-6f ? Math.Clamp((pax * bax + pay * bay) / denom, 0f, 1f) : 0f;
            float dx = pax - bax * h;
            float dy = pay - bay * h;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Returns a premultiplied white pixel with the given alpha in [0, 1].
        /// </summary>
        public static Color AlphaPixel(float alpha)
        {
            byte v = (byte)(Math.Clamp(alpha, 0f, 1f) * 255f);
            return new Color(v, v, v, v);
        }

        private static bool IsPowerOfTwo(int v) => v > 0 && (v & (v - 1)) == 0;

        /// <summary>
        /// Creates a Texture2D from premultiplied RGBA level-0 pixels and populates the entire mipmap chain
        /// (via 2x2 box averaging down to 1x1) when width and height are powers of two.
        /// Safe across MonoGame Metal (iOS), OpenGL ES (Android), DesktopGL, and WindowsDX.
        /// </summary>
        public static Texture2D CreateMipmappedTexture(GraphicsDevice device, int width, int height, Color[] level0Pixels)
        {
            if (!IsPowerOfTwo(width) || !IsPowerOfTwo(height))
            {
                var nonMip = new Texture2D(device, width, height, false, SurfaceFormat.Color);
                nonMip.SetData(level0Pixels);
                return nonMip;
            }

            var tex = new Texture2D(device, width, height, true, SurfaceFormat.Color);
            tex.SetData(0, null, level0Pixels, 0, level0Pixels.Length);

            int prevW = width;
            int prevH = height;
            Color[] prev = level0Pixels;
            int levelCount = tex.LevelCount;

            for (int level = 1; level < levelCount; level++)
            {
                int nextW = Math.Max(1, prevW >> 1);
                int nextH = Math.Max(1, prevH >> 1);
                var next = new Color[nextW * nextH];

                for (int y = 0; y < nextH; y++)
                {
                    int sy0 = y << 1;
                    int sy1 = Math.Min(sy0 + 1, prevH - 1);
                    int row0 = sy0 * prevW;
                    int row1 = sy1 * prevW;

                    for (int x = 0; x < nextW; x++)
                    {
                        int sx0 = x << 1;
                        int sx1 = Math.Min(sx0 + 1, prevW - 1);

                        Color c00 = prev[row0 + sx0];
                        Color c10 = prev[row0 + sx1];
                        Color c01 = prev[row1 + sx0];
                        Color c11 = prev[row1 + sx1];

                        next[y * nextW + x] = new Color(
                            (byte)((c00.R + c10.R + c01.R + c11.R + 2) >> 2),
                            (byte)((c00.G + c10.G + c01.G + c11.G + 2) >> 2),
                            (byte)((c00.B + c10.B + c01.B + c11.B + 2) >> 2),
                            (byte)((c00.A + c10.A + c01.A + c11.A + 2) >> 2));
                    }
                }

                tex.SetData(level, null, next, 0, next.Length);
                prev = next;
                prevW = nextW;
                prevH = nextH;
            }

            return tex;
        }

        /// <summary>
        /// Creates a white premultiplied rounded-rectangle fill mask texture for tinting with SpriteBatch.
        /// </summary>
        public static Texture2D CreateRoundedRectTexture(
            GraphicsDevice device,
            int width,
            int height,
            float radius,
            bool roundTopLeft = true,
            bool roundTopRight = true,
            bool roundBottomLeft = true,
            bool roundBottomRight = true)
        {
            var pixels = new Color[width * height];
            float halfW = (width - 1) * 0.5f;
            float halfH = (height - 1) * 0.5f;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float px = x - halfW;
                    float py = y - halfH;
                    bool applyRound =
                        (px < 0f && py < 0f && roundTopLeft) ||
                        (px >= 0f && py < 0f && roundTopRight) ||
                        (px < 0f && py >= 0f && roundBottomLeft) ||
                        (px >= 0f && py >= 0f && roundBottomRight);
                    float d = SdRoundedBox(px, py, halfW - 0.5f, halfH - 0.5f, applyRound ? radius : 0f);
                    pixels[y * width + x] = AlphaPixel(0.5f - d);
                }
            }

            return CreateMipmappedTexture(device, width, height, pixels);
        }

        /// <summary>
        /// Creates a white premultiplied rounded-rectangle border texture for tinting with SpriteBatch.
        /// </summary>
        public static Texture2D CreateRoundedRectBorderTexture(
            GraphicsDevice device,
            int width,
            int height,
            float radius,
            float thickness)
        {
            var pixels = new Color[width * height];
            float halfW = (width - 1) * 0.5f;
            float halfH = (height - 1) * 0.5f;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float dOuter = SdRoundedBox(x - halfW, y - halfH, halfW - 0.5f, halfH - 0.5f, radius);
                    float outerAlpha = Math.Clamp(0.5f - dOuter, 0f, 1f);
                    float innerAlpha = Math.Clamp(dOuter + thickness + 0.5f, 0f, 1f);
                    pixels[y * width + x] = AlphaPixel(outerAlpha * innerAlpha);
                }
            }

            return CreateMipmappedTexture(device, width, height, pixels);
        }

        /// <summary>
        /// Creates a smooth vertical gradient texture (1xH) for matte HP/MP/SP bars.
        /// </summary>
        public static Texture2D CreateVerticalGradientTexture(GraphicsDevice device, int height, Color top, Color bottom)
        {
            int h = Math.Max(2, height);
            var tex = new Texture2D(device, 1, h, false, SurfaceFormat.Color);
            var pixels = new Color[h];
            for (int y = 0; y < h; y++)
            {
                float t = y / (float)(h - 1);
                pixels[y] = Color.Lerp(top, bottom, t);
            }
            tex.SetData(pixels);
            return tex;
        }

        /// <summary>
        /// Draws a rounded-rectangle SDF texture as a 9-slice with independent source and destination corner sizes
        /// so corners stay sharp and undistorted at any panel aspect ratio.
        /// </summary>
        public static void DrawNineSlice(SpriteBatch sb, Texture2D? tex, Rectangle dest, int srcCorner, int dstCorner, Color color)
        {
            if (tex == null || tex.IsDisposed || dest.Width <= 0 || dest.Height <= 0)
                return;

            int tw = tex.Width;
            int th = tex.Height;
            int sc = Math.Clamp(srcCorner, 0, Math.Min(tw / 2, th / 2));
            int dc = Math.Clamp(dstCorner, 0, Math.Min(dest.Width / 2, dest.Height / 2));
            if (sc <= 0 || dc <= 0)
            {
                sb.Draw(tex, dest, color);
                return;
            }

            int srcMidW = Math.Max(1, tw - sc * 2);
            int srcMidH = Math.Max(1, th - sc * 2);
            int dstMidW = dest.Width - dc * 2;
            int dstMidH = dest.Height - dc * 2;

            // Corners
            sb.Draw(tex, new Rectangle(dest.X, dest.Y, dc, dc), new Rectangle(0, 0, sc, sc), color);
            sb.Draw(tex, new Rectangle(dest.Right - dc, dest.Y, dc, dc), new Rectangle(tw - sc, 0, sc, sc), color);
            sb.Draw(tex, new Rectangle(dest.X, dest.Bottom - dc, dc, dc), new Rectangle(0, th - sc, sc, sc), color);
            sb.Draw(tex, new Rectangle(dest.Right - dc, dest.Bottom - dc, dc, dc), new Rectangle(tw - sc, th - sc, sc, sc), color);

            // Edges
            if (dstMidW > 0)
            {
                sb.Draw(tex, new Rectangle(dest.X + dc, dest.Y, dstMidW, dc), new Rectangle(sc, 0, srcMidW, sc), color);
                sb.Draw(tex, new Rectangle(dest.X + dc, dest.Bottom - dc, dstMidW, dc), new Rectangle(sc, th - sc, srcMidW, sc), color);
            }
            if (dstMidH > 0)
            {
                sb.Draw(tex, new Rectangle(dest.X, dest.Y + dc, dc, dstMidH), new Rectangle(0, sc, sc, srcMidH), color);
                sb.Draw(tex, new Rectangle(dest.Right - dc, dest.Y + dc, dc, dstMidH), new Rectangle(tw - sc, sc, sc, srcMidH), color);
            }

            // Center
            if (dstMidW > 0 && dstMidH > 0)
            {
                sb.Draw(tex, new Rectangle(dest.X + dc, dest.Y + dc, dstMidW, dstMidH), new Rectangle(sc, sc, srcMidW, srcMidH), color);
            }
        }

        // Cached 1:1 analytic 8x8 SSAA quarter-circle corner masks (top-left quadrant, flipped for other 3 corners).
        // Straight edges and interiors are drawn directly with the 1x1 white pixel texture so borders stay razor-sharp,
        // flat, exact-thickness (1-2px), and free of 9-slice curve bleed or Stretch-mode distortion.
        private static GraphicsDevice? _cornerCacheDevice;
        private static readonly Dictionary<int, Texture2D> _quarterFillCache = new();
        private static readonly Dictionary<int, Texture2D> _quarterBorderCache = new();

        private static void EnsureCornerCacheDevice(GraphicsDevice gd)
        {
            if (ReferenceEquals(_cornerCacheDevice, gd))
                return;

            foreach (var tex in _quarterFillCache.Values)
            {
                if (!tex.IsDisposed) tex.Dispose();
            }
            _quarterFillCache.Clear();

            foreach (var tex in _quarterBorderCache.Values)
            {
                if (!tex.IsDisposed) tex.Dispose();
            }
            _quarterBorderCache.Clear();

            _cornerCacheDevice = gd;
        }

        private static Texture2D GetQuarterFillTexture(GraphicsDevice gd, int radius)
        {
            EnsureCornerCacheDevice(gd);
            if (_quarterFillCache.TryGetValue(radius, out var cached) && !cached.IsDisposed)
                return cached;

            const int samples = 8;
            const float invSamples = 1f / samples;
            const float invTotal = 1f / (samples * samples);
            float r = radius;
            float rSq = r * r;

            var pixels = new Color[radius * radius];
            for (int py = 0; py < radius; py++)
            {
                for (int px = 0; px < radius; px++)
                {
                    int hits = 0;
                    for (int iy = 0; iy < samples; iy++)
                    {
                        float dy = r - (py + (iy + 0.5f) * invSamples);
                        float dySq = dy * dy;
                        for (int ix = 0; ix < samples; ix++)
                        {
                            float dx = r - (px + (ix + 0.5f) * invSamples);
                            if (dx * dx + dySq <= rSq)
                                hits++;
                        }
                    }

                    pixels[py * radius + px] = AlphaPixel(hits * invTotal);
                }
            }

            var tex = new Texture2D(gd, radius, radius, false, SurfaceFormat.Color);
            tex.SetData(pixels);
            _quarterFillCache[radius] = tex;
            return tex;
        }

        private static Texture2D GetQuarterBorderTexture(GraphicsDevice gd, int radius, int thickness)
        {
            EnsureCornerCacheDevice(gd);
            int clampedT = Math.Clamp(thickness, 1, radius);
            int key = (radius << 8) | clampedT;
            if (_quarterBorderCache.TryGetValue(key, out var cached) && !cached.IsDisposed)
                return cached;

            const int samples = 8;
            const float invSamples = 1f / samples;
            const float invTotal = 1f / (samples * samples);
            float outerR = radius;
            float outerRSq = outerR * outerR;
            float innerR = Math.Max(0f, outerR - clampedT);
            float innerRSq = innerR * innerR;

            var pixels = new Color[radius * radius];
            for (int py = 0; py < radius; py++)
            {
                for (int px = 0; px < radius; px++)
                {
                    int hits = 0;
                    for (int iy = 0; iy < samples; iy++)
                    {
                        float dy = outerR - (py + (iy + 0.5f) * invSamples);
                        float dySq = dy * dy;
                        for (int ix = 0; ix < samples; ix++)
                        {
                            float dx = outerR - (px + (ix + 0.5f) * invSamples);
                            float dSq = dx * dx + dySq;
                            if (dSq <= outerRSq && dSq >= innerRSq)
                                hits++;
                        }
                    }

                    pixels[py * radius + px] = AlphaPixel(hits * invTotal);
                }
            }

            var tex = new Texture2D(gd, radius, radius, false, SurfaceFormat.Color);
            tex.SetData(pixels);
            _quarterBorderCache[key] = tex;
            return tex;
        }

        /// <summary>
        /// Draws a flat anti-aliased rounded rectangle fill in exact pixel coordinates using cached 8x8 SSAA corners.
        /// Set <paramref name="roundTop"/> or <paramref name="roundBottom"/> to false for card header bands or clipped strips.
        /// </summary>
        public static void DrawRoundedRect(
            SpriteBatch sb,
            GraphicsDevice gd,
            Texture2D pixel,
            Rectangle rect,
            int radius,
            Color fillColor,
            bool roundTop = true,
            bool roundBottom = true)
        {
            if (rect.Width <= 0 || rect.Height <= 0 || fillColor.A == 0 || gd.IsDisposed)
                return;

            int maxR = Math.Min(rect.Width, rect.Height) / 2;
            int r = Math.Clamp(radius, 0, Math.Min(maxR, 32));
            if (r <= 0 || (!roundTop && !roundBottom))
            {
                sb.Draw(pixel, rect, fillColor);
                return;
            }

            int midW = rect.Width - r * 2;
            int topInset = roundTop ? r : 0;
            int botInset = roundBottom ? r : 0;
            int midH = rect.Height - topInset - botInset;

            if (midW > 0)
            {
                sb.Draw(pixel, new Rectangle(rect.X + r, rect.Y, midW, rect.Height), fillColor);
            }
            if (midH > 0)
            {
                sb.Draw(pixel, new Rectangle(rect.X, rect.Y + topInset, r, midH), fillColor);
                sb.Draw(pixel, new Rectangle(rect.Right - r, rect.Y + topInset, r, midH), fillColor);
            }

            var corner = GetQuarterFillTexture(gd, r);
            if (roundTop)
            {
                sb.Draw(corner, new Rectangle(rect.X, rect.Y, r, r), null, fillColor, 0f, Vector2.Zero, SpriteEffects.None, 0f);
                sb.Draw(corner, new Rectangle(rect.Right - r, rect.Y, r, r), null, fillColor, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 0f);
            }
            if (roundBottom)
            {
                sb.Draw(corner, new Rectangle(rect.X, rect.Bottom - r, r, r), null, fillColor, 0f, Vector2.Zero, SpriteEffects.FlipVertically, 0f);
                sb.Draw(corner, new Rectangle(rect.Right - r, rect.Bottom - r, r, r), null, fillColor, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally | SpriteEffects.FlipVertically, 0f);
            }
        }

        /// <summary>
        /// Draws a crisp flat rounded-rectangle outline with exact pixel border thickness (1-2px) and cached 8x8 SSAA corners.
        /// </summary>
        public static void DrawRoundedRectBorder(
            SpriteBatch sb,
            GraphicsDevice gd,
            Texture2D pixel,
            Rectangle rect,
            int radius,
            int thickness,
            Color borderColor)
        {
            if (rect.Width <= 0 || rect.Height <= 0 || thickness <= 0 || borderColor.A == 0 || gd.IsDisposed)
                return;

            int t = Math.Clamp(thickness, 1, Math.Min(rect.Width, rect.Height) / 2);
            int maxR = Math.Min(rect.Width, rect.Height) / 2;
            int r = Math.Clamp(radius, 0, Math.Min(maxR, 32));
            if (r <= 0)
            {
                sb.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, t), borderColor);
                sb.Draw(pixel, new Rectangle(rect.X, rect.Bottom - t, rect.Width, t), borderColor);
                int innerH = rect.Height - t * 2;
                if (innerH > 0)
                {
                    sb.Draw(pixel, new Rectangle(rect.X, rect.Y + t, t, innerH), borderColor);
                    sb.Draw(pixel, new Rectangle(rect.Right - t, rect.Y + t, t, innerH), borderColor);
                }
                return;
            }

            int midW = rect.Width - r * 2;
            int midH = rect.Height - r * 2;

            if (midW > 0)
            {
                sb.Draw(pixel, new Rectangle(rect.X + r, rect.Y, midW, t), borderColor);
                sb.Draw(pixel, new Rectangle(rect.X + r, rect.Bottom - t, midW, t), borderColor);
            }
            if (midH > 0)
            {
                sb.Draw(pixel, new Rectangle(rect.X, rect.Y + r, t, midH), borderColor);
                sb.Draw(pixel, new Rectangle(rect.Right - t, rect.Y + r, t, midH), borderColor);
            }

            var corner = GetQuarterBorderTexture(gd, r, t);
            sb.Draw(corner, new Rectangle(rect.X, rect.Y, r, r), null, borderColor, 0f, Vector2.Zero, SpriteEffects.None, 0f);
            sb.Draw(corner, new Rectangle(rect.Right - r, rect.Y, r, r), null, borderColor, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 0f);
            sb.Draw(corner, new Rectangle(rect.X, rect.Bottom - r, r, r), null, borderColor, 0f, Vector2.Zero, SpriteEffects.FlipVertically, 0f);
            sb.Draw(corner, new Rectangle(rect.Right - r, rect.Bottom - r, r, r), null, borderColor, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally | SpriteEffects.FlipVertically, 0f);
        }

        /// <summary>
        /// Draws a flat rounded-rectangle fill followed by a crisp exact-thickness anti-aliased border.
        /// Single shared frame helper for all mobile modal panels, cards, rows, bars, tabs, buttons, and slots.
        /// </summary>
        public static void DrawRoundedPanel(
            SpriteBatch sb,
            GraphicsDevice gd,
            Texture2D pixel,
            Rectangle rect,
            int radius,
            int borderThickness,
            Color fillColor,
            Color borderColor)
        {
            DrawRoundedRect(sb, gd, pixel, rect, radius, fillColor);
            if (borderThickness > 0 && borderColor.A > 0)
            {
                DrawRoundedRectBorder(sb, gd, pixel, rect, radius, borderThickness, borderColor);
            }
        }

        /// <summary>
        /// Draws a vertical gradient fill clipped cleanly inside a rounded rectangle with zero edge bulge.
        /// </summary>
        public static void DrawRoundedVerticalGradient(
            SpriteBatch sb,
            GraphicsDevice gd,
            Texture2D pixel,
            Rectangle rect,
            int radius,
            Texture2D? gradTex,
            Color topColor,
            Color bottomColor,
            float alpha = 1f)
        {
            if (rect.Width <= 0 || rect.Height <= 0 || alpha <= 0f || gd.IsDisposed)
                return;

            int maxR = Math.Min(rect.Width, rect.Height) / 2;
            int r = Math.Clamp(radius, 0, Math.Min(maxR, 32));
            if (r <= 0)
            {
                if (gradTex != null && !gradTex.IsDisposed)
                    sb.Draw(gradTex, rect, Color.White * alpha);
                else
                    sb.Draw(pixel, rect, topColor * alpha);
                return;
            }

            // Rounded top & bottom caps flush with the middle gradient band (no pixel-0 bulge).
            DrawRoundedRect(sb, gd, pixel, new Rectangle(rect.X, rect.Y, rect.Width, r), r, topColor * alpha, roundTop: true, roundBottom: false);
            DrawRoundedRect(sb, gd, pixel, new Rectangle(rect.X, rect.Bottom - r, rect.Width, r), r, bottomColor * alpha, roundTop: false, roundBottom: true);

            int midH = rect.Height - r * 2;
            if (midH > 0)
            {
                var midRect = new Rectangle(rect.X, rect.Y + r, rect.Width, midH);
                if (gradTex != null && !gradTex.IsDisposed)
                    sb.Draw(gradTex, midRect, Color.White * alpha);
                else
                    sb.Draw(pixel, midRect, Color.Lerp(topColor, bottomColor, 0.5f) * alpha);
            }
        }
    }
}
