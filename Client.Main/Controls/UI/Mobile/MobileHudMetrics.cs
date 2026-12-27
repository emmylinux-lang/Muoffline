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

        // Top-bar HUD reference layout dimensions: 2778 x 1284.
        // Kept separate from ReferenceWidth/ReferenceHeight so joystick, skill cluster,
        // quick slots, and chat metrics remain completely unchanged.
        public const float HudReferenceWidth = 2778f;
        public const float HudReferenceHeight = 1284f;

        // Player status frame (x=90, y=15, 680x135) with 120x120 3D head avatar and three 520x35 bars.
        public const float StatusHudRefX = 90f;
        public const float StatusHudRefY = 15f;
        public const float StatusHudRefWidth = 680f;
        public const float StatusHudRefHeight = 135f;
        public const float StatusAvatarRefSize = 120f;
        public const float StatusBarRefWidth = 520f;
        public const float StatusBarRefHeight = 35f;

        // Top-bar circular utility buttons (diameter 82, center Y=83).
        public const float TopUtilityDiameterRef = 82f;
        public const float TopUtilityCenterYRef = 83f;
        public const float TopBatteryCenterXRef = 845f;
        public const float TopChestCenterXRef = 958f;
        public const float TopCalendarCenterXRef = 1074f;

        // Helper + wrench pill box (x=1148..1320, y=40..126).
        public const float HelperBoxRefX = 1148f;
        public const float HelperBoxRefY = 40f;
        public const float HelperBoxRefWidth = 1320f - 1148f;
        public const float HelperBoxRefHeight = 126f - 40f;

        // Five menu buttons (92x94 each) spanning x=1725..2285 (gap = 25px).
        public const float MenuRefStartX = 1725f;
        public const float MenuRefEndX = 2285f;
        public const float MenuRefBtnWidth = 92f;
        public const float MenuRefBtnHeight = 94f;
        public const float MenuRefY = TopUtilityCenterYRef - MenuRefBtnHeight * 0.5f; // 36f -> center 83f

        // Vertical toggle switch centered at x=2331, aligned with the top bar.
        public const float TopToggleCenterXRef = 2331f;
        public const float TopToggleCenterYRef = TopUtilityCenterYRef;
        public const float TopToggleWidthRef = 38f;
        public const float TopToggleHeightRef = HelperBoxRefHeight;

        // Docked mobile minimap (x=2372..2713): header y=37..128, 340x272 map below.
        public const float MiniMapRefX = 2372f;
        public const float MiniMapRefRight = 2713f;
        public const float MiniMapRefWidth = MiniMapRefRight - MiniMapRefX; // 341f
        public const float MiniMapHeaderRefY = 37f;
        public const float MiniMapHeaderRefBottom = 128f;
        public const float MiniMapHeaderRefHeight = MiniMapHeaderRefBottom - MiniMapHeaderRefY; // 91f
        public const float MiniMapBodyRefWidth = 340f;
        public const float MiniMapBodyRefHeight = 272f;
        public const float MiniMapZoomBtnRefSize = 44f;
        public const float MiniMapZoomBtnRefInset = 8f;

        // Virtual joystick (diameter 460, knob diameter 155, center 415,933 on 2778x1284).
        public const float JoystickRefCenterX = 415f;
        public const float JoystickRefCenterY = 933f;
        public const float JoystickRefDiameter = 460f;
        public const float JoystickKnobRefDiameter = 155f;

        // Four potion quick slots (96x96, centers x=232, 362, 493, 623, y=630 on 2778x1284).
        public const float QuickSlotRefSize = 96f;
        public const float QuickSlotRefCenterY = 630f;
        public static readonly float[] QuickSlotRefCentersX = { 232f, 362f, 493f, 623f };

        // Bottom-right cluster & chat layout constants on 2778x1284 reference.
        public const float AtkLabelRefHeight = 36f;
        public const float TargetLockRefDiameter = 90f;

        // Chat box (x=925..1869, y=952..1284 on 2778x1284) with 24px font height.
        public const float ChatRefX = 925f;
        public const float ChatRefRight = 1869f;
        public const float ChatRefWidth = ChatRefRight - ChatRefX;
        public const float ChatRefY = 952f;
        public const float ChatRefBottom = 1284f;
        public const float ChatRefHeight = ChatRefBottom - ChatRefY;
        public const float ChatFontRefHeight = 24f;
        public const float ChatHeaderRefHeight = 34f;

        // Floating chat button (2 white speech bubbles, d=110, center 2606,569 on 2778x1284).
        public const float ChatBtnRefCenterX = 2606f;
        public const float ChatBtnRefCenterY = 569f;
        public const float ChatBtnRefDiameter = 110f;

        // Bottom EXP bar height (10px) and info strip height (28px) on 2778x1284.
        public const float ExpBarRefHeight = 10f;
        public const float BottomInfoStripRefHeight = 28f;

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
        /// Maps an X coordinate from the 2778x1284 top-bar reference space to virtual UI coordinates.
        /// </summary>
        public static float RefX(Vector2 viewSize, float x) => viewSize.X * (x / HudReferenceWidth);

        /// <summary>
        /// Maps a Y coordinate from the 2778x1284 top-bar reference space to virtual UI coordinates.
        /// </summary>
        public static float RefY(Vector2 viewSize, float y) => viewSize.Y * (y / HudReferenceHeight);

        /// <summary>
        /// Maps a rectangle from the 2778x1284 top-bar reference space to virtual UI coordinates.
        /// </summary>
        public static Rectangle RefRect(Vector2 viewSize, float x, float y, float width, float height)
        {
            int rx = (int)MathF.Round(RefX(viewSize, x));
            int ry = (int)MathF.Round(RefY(viewSize, y));
            int rw = Math.Max(1, (int)MathF.Round(RefX(viewSize, x + width)) - rx);
            int rh = Math.Max(1, (int)MathF.Round(RefY(viewSize, y + height)) - ry);
            return new Rectangle(rx, ry, rw, rh);
        }

        /// <summary>
        /// Maps a physically circular diameter from the 2778x1284 top-bar reference space into virtual (rx, ry) radii.
        /// </summary>
        public static Vector2 RefCircleRadii(Vector2 viewSize, float diameter)
        {
            float ry = viewSize.Y * (diameter / HudReferenceHeight) * 0.5f;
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
