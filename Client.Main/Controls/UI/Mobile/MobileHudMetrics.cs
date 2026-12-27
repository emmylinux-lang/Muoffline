using System;
using Client.Main.Controllers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Shared layout metrics for mobile HUD controls: safe-area insets in virtual UI coordinates
    /// and aspect-preserving conversions between screen-height / screen-width percentages and virtual pixels.
    /// </summary>
    public static class MobileHudMetrics
    {
        // Reference landscape design dimensions: 2576 x 1191.
        public const float ReferenceWidth = 2576f;
        public const float ReferenceHeight = 1191f;

        // Proportional sizing ratios derived from reference 2576x1191 measurements.
        public const float JoystickDiameterHeightRatio = 430f / ReferenceHeight;
        public const float AtkDiameterHeightRatio = 0.10f;
        public const float SkillDiameterHeightRatio = 0.10f;
        public const float UtilityButtonDiameterHeightRatio = 0.07f;
        public const float QuickSlotSizeHeightRatio = 92f / ReferenceHeight;
        public const float QuickSlotSpacingHeightRatio = 29f / ReferenceHeight;
        public const float StatusHudWidthRatio = 610f / ReferenceWidth;
        public const float StatusHudHeightRatio = 125f / ReferenceHeight;
        public const float MiniMapWidthRatio = 315f / ReferenceWidth;
        public const float ChatWidthRatio = 860f / ReferenceWidth;
        public const float ChatHeightRatio = 290f / ReferenceHeight;
        public const float MenuButtonSizeHeightRatio = 87f / ReferenceHeight;

        // Visual model scale multiplier for players, monsters, and humanoid NPCs on mobile.
        public const float WalkerVisualScale = 1.25f;

        // Minimum landscape safe-area margins as fractions of screen size (used when TitleSafeArea is full-screen).
        private const float MinSafeLeftWidthRatio = 0.04f;
        private const float MinSafeRightWidthRatio = 0.04f;
        private const float MinSafeTopHeightRatio = 0.025f;
        private const float MinSafeBottomHeightRatio = 0.04f;

        public readonly struct SafeInsets
        {
            public readonly float Left;
            public readonly float Top;
            public readonly float Right;
            public readonly float Bottom;

            public SafeInsets(float left, float top, float right, float bottom)
            {
                Left = left;
                Top = top;
                Right = right;
                Bottom = bottom;
            }
        }

        /// <summary>
        /// Ratio converting a virtual Y span into the virtual X span that has the same physical pixel length.
        /// Equals 1.0 in Uniform mode and ScaleY / ScaleX in Stretch mode.
        /// </summary>
        public static float HeightToWidthAspectFactor
        {
            get
            {
                float sx = UiScaler.ScaleX;
                float sy = UiScaler.ScaleY;
                if (sx <= 0.0001f || sy <= 0.0001f)
                    return 1f;

                return sy / sx;
            }
        }

        /// <summary>
        /// Returns safe-area insets in virtual coordinates, taking the maximum of the graphics viewport's
        /// <see cref="Viewport.TitleSafeArea"/> insets and landscape minimum margins.
        /// </summary>
        public static SafeInsets GetSafeInsets(Vector2 viewSize)
        {
            float left = viewSize.X * MinSafeLeftWidthRatio;
            float right = viewSize.X * MinSafeRightWidthRatio;
            float top = viewSize.Y * MinSafeTopHeightRatio;
            float bottom = viewSize.Y * MinSafeBottomHeightRatio;

            GraphicsDevice gd = GraphicsManager.Instance?.GraphicsDevice;
            if (gd != null && !gd.IsDisposed)
            {
                Viewport vp = gd.Viewport;
                Rectangle safe = vp.TitleSafeArea;
                if (vp.Width > 0 && vp.Height > 0 && safe.Width > 0 && safe.Height > 0)
                {
                    float safeLeft = MathF.Max(0f, safe.Left) * (viewSize.X / vp.Width);
                    float safeTop = MathF.Max(0f, safe.Top) * (viewSize.Y / vp.Height);
                    float safeRight = MathF.Max(0f, vp.Width - safe.Right) * (viewSize.X / vp.Width);
                    float safeBottom = MathF.Max(0f, vp.Height - safe.Bottom) * (viewSize.Y / vp.Height);

                    left = MathF.Max(left, safeLeft);
                    top = MathF.Max(top, safeTop);
                    right = MathF.Max(right, safeRight);
                    bottom = MathF.Max(bottom, safeBottom);
                }
            }

            return new SafeInsets(left, top, right, bottom);
        }

        /// <summary>
        /// Returns virtual (width, height) for a physically square/circular element whose side/diameter
        /// is <paramref name="heightRatio"/> of the screen height.
        /// </summary>
        public static Vector2 SquareSizeFromHeightRatio(Vector2 viewSize, float heightRatio)
        {
            float h = viewSize.Y * heightRatio;
            float w = h * HeightToWidthAspectFactor;
            return new Vector2(w, h);
        }

        /// <summary>
        /// Returns virtual (radiusX, radiusY) for a physically circular element whose diameter
        /// is <paramref name="diameterHeightRatio"/> of the screen height.
        /// </summary>
        public static Vector2 CircleRadiiFromHeightRatio(Vector2 viewSize, float diameterHeightRatio)
        {
            float ry = viewSize.Y * diameterHeightRatio * 0.5f;
            float rx = ry * HeightToWidthAspectFactor;
            return new Vector2(rx, ry);
        }

        /// <summary>
        /// Exact hit test for a physically circular button represented in virtual space by ellipse radii (rx, ry).
        /// </summary>
        public static bool ContainsEllipse(Vector2 point, Vector2 center, float radiusX, float radiusY)
        {
            if (radiusX <= 0.0001f || radiusY <= 0.0001f)
                return false;

            float nx = (point.X - center.X) / radiusX;
            float ny = (point.Y - center.Y) / radiusY;
            return (nx * nx + ny * ny) <= 1f;
        }
    }
}
