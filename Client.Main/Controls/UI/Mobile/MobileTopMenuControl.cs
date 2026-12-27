using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Helpers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Mobile top bar controls laid out from the 2778x1284 reference screen and scaled proportionally:
    /// - 3 circular utility buttons (d=82 at (845,83), (958,83), (1074,83)): green battery, gold chest, blue calendar.
    /// - Helper + wrench pill box (x=1148..1320, y=40..126).
    /// - 5 borderless menu buttons (92x94 spanning x=1725..2285): translucent black fill, gold icon and label.
    /// - Vertical toggle switch centered at x=2331.
    /// </summary>
    public sealed class MobileTopMenuControl : GameControl
    {
        private const int MenuButtonCount = 5;
        private const int TotalHitCount = 11;

        private const int IndexMail = 0;
        private const int IndexGuild = 1;
        private const int IndexShop = 2;
        private const int IndexSettings = 3;
        private const int IndexInventory = 4;
        private const int IndexBattery = 5;
        private const int IndexChest = 6;
        private const int IndexCalendar = 7;
        private const int IndexHelper = 8;
        private const int IndexHelperSettings = 9;
        private const int IndexToggle = 10;

        private const int SlotTextureSize = 96;
        private const int CircleTextureSize = 96;
        private const int PillTextureW = 172;
        private const int PillTextureH = 86;
        private const int ToggleTextureW = 38;
        private const int ToggleTextureH = 86;
        private const int IconTextureSize = 64;

        private static readonly string[] ButtonLabels =
        {
            "Thư",
            "Guild",
            "Cửa hàng",
            "Cài đặt",
            "Túi"
        };

        // Menu buttons: translucent black fill, gold icon & label, no border.
        private static readonly Color MenuFillNormal = Color.FromNonPremultiplied(0, 0, 0, 165);
        private static readonly Color MenuFillActive = Color.FromNonPremultiplied(38, 30, 10, 210);
        private static readonly Color IconColorGold = Color.FromNonPremultiplied(238, 198, 92, 255);
        private static readonly Color IconColorActive = Color.FromNonPremultiplied(255, 228, 140, 255);
        private static readonly Color LabelColorGold = Color.FromNonPremultiplied(238, 198, 92, 255);
        private static readonly Color LabelColorActive = Color.FromNonPremultiplied(255, 228, 140, 255);

        // Utility circles (battery green, chest gold, calendar blue).
        private static readonly Color UtilityFillNormal = Color.FromNonPremultiplied(10, 14, 20, 195);
        private static readonly Color UtilityFillPressed = Color.FromNonPremultiplied(32, 38, 48, 225);
        private static readonly Color BatteryGreen = Color.FromNonPremultiplied(72, 220, 105, 255);
        private static readonly Color BatteryBorder = Color.FromNonPremultiplied(60, 185, 92, 205);
        private static readonly Color ChestGold = Color.FromNonPremultiplied(245, 202, 74, 255);
        private static readonly Color ChestBorder = Color.FromNonPremultiplied(218, 174, 64, 205);
        private static readonly Color CalendarBlue = Color.FromNonPremultiplied(78, 168, 255, 255);
        private static readonly Color CalendarBorder = Color.FromNonPremultiplied(68, 142, 228, 205);

        // Helper + wrench pill box.
        private static readonly Color HelperFillNormal = Color.FromNonPremultiplied(10, 14, 20, 195);
        private static readonly Color HelperFillPressed = Color.FromNonPremultiplied(36, 40, 48, 225);
        private static readonly Color HelperBorder = Color.FromNonPremultiplied(150, 160, 176, 165);
        private static readonly Color HelperDivider = Color.FromNonPremultiplied(150, 160, 176, 120);
        private static readonly Color HelperTextColor = Color.FromNonPremultiplied(242, 232, 196, 255);
        private static readonly Color WrenchIconColor = Color.FromNonPremultiplied(228, 232, 240, 255);

        // Vertical toggle switch.
        private static readonly Color ToggleTrackOff = Color.FromNonPremultiplied(14, 18, 24, 200);
        private static readonly Color ToggleTrackOn = Color.FromNonPremultiplied(42, 108, 60, 215);
        private static readonly Color ToggleBorder = Color.FromNonPremultiplied(158, 166, 180, 185);
        private static readonly Color ToggleKnobOff = Color.FromNonPremultiplied(208, 212, 220, 255);
        private static readonly Color ToggleKnobOn = Color.FromNonPremultiplied(142, 245, 166, 255);

        private static Texture2D _cachedMenuFill;
        private static Texture2D _cachedCircleFill;
        private static Texture2D _cachedCircleBorder;
        private static Texture2D _cachedHelperFill;
        private static Texture2D _cachedHelperBorder;
        private static Texture2D _cachedToggleFill;
        private static Texture2D _cachedToggleBorder;

        private static Texture2D _cachedMailIcon;
        private static Texture2D _cachedGuildIcon;
        private static Texture2D _cachedShopIcon;
        private static Texture2D _cachedSettingsIcon;
        private static Texture2D _cachedInventoryIcon;
        private static Texture2D _cachedBatteryIcon;
        private static Texture2D _cachedChestIcon;
        private static Texture2D _cachedCalendarIcon;
        private static Texture2D _cachedWrenchIcon;
        private static GraphicsDevice _cachedGraphicsDevice;
        private static SpriteFont _cachedMeasureFont;
        private static readonly System.Collections.Generic.Dictionary<string, Vector2> _labelSizeCache = new(16, StringComparer.Ordinal);

        private static Vector2 MeasureLabelCached(SpriteFont font, string label)
        {
            if (!ReferenceEquals(_cachedMeasureFont, font))
            {
                _cachedMeasureFont = font;
                _labelSizeCache.Clear();
            }

            if (!_labelSizeCache.TryGetValue(label, out Vector2 size))
            {
                size = font.MeasureString(label);
                _labelSizeCache[label] = size;
            }

            return size;
        }

        private readonly bool[] _wasPressed = new bool[TotalHitCount];
        private bool _topToggleOn;

        public event Action MailPressed;
        public event Action GuildPressed;
        public event Action ShopPressed;
        public event Action SettingsPressed;
        public event Action InventoryPressed;
        public event Action BatteryPressed;
        public event Action ChestPressed;
        public event Action CalendarPressed;
        public event Action HelperPressed;
        public event Action HelperSettingsPressed;
        public event Action<bool> TopToggleChanged;

        public bool SettingsActive { get; set; }
        public bool InventoryActive { get; set; }
        public bool BatterySaverActive { get; set; }
        public bool HelperActive { get; set; }
        public bool TopToggleOn
        {
            get => _topToggleOn;
            set => _topToggleOn = value;
        }

        public MobileTopMenuControl()
        {
            Interactive = true;
            Visible = VirtualJoystickControl.IsSupportedPlatform;
        }

        private readonly struct CircleArea
        {
            public readonly Vector2 Center;
            public readonly float RadiusX;
            public readonly float RadiusY;

            public CircleArea(Vector2 center, float radiusX, float radiusY)
            {
                Center = center;
                RadiusX = radiusX;
                RadiusY = radiusY;
            }

            public bool Contains(Vector2 point) =>
                MobileHudMetrics.ContainsEllipse(point, Center, RadiusX, RadiusY);

            public Rectangle GetBounds() => new(
                (int)MathF.Round(Center.X - RadiusX),
                (int)MathF.Round(Center.Y - RadiusY),
                Math.Max(1, (int)MathF.Round(RadiusX * 2f)),
                Math.Max(1, (int)MathF.Round(RadiusY * 2f)));
        }

        private readonly struct MenuLayout
        {
            public readonly Rectangle Button0;
            public readonly Rectangle Button1;
            public readonly Rectangle Button2;
            public readonly Rectangle Button3;
            public readonly Rectangle Button4;
            public readonly CircleArea Battery;
            public readonly CircleArea Chest;
            public readonly CircleArea Calendar;
            public readonly Rectangle HelperBox;
            public readonly Rectangle HelperMain;
            public readonly Rectangle HelperWrench;
            public readonly Rectangle Toggle;

            public MenuLayout(
                Rectangle b0,
                Rectangle b1,
                Rectangle b2,
                Rectangle b3,
                Rectangle b4,
                CircleArea battery,
                CircleArea chest,
                CircleArea calendar,
                Rectangle helperBox,
                Rectangle helperMain,
                Rectangle helperWrench,
                Rectangle toggle)
            {
                Button0 = b0;
                Button1 = b1;
                Button2 = b2;
                Button3 = b3;
                Button4 = b4;
                Battery = battery;
                Chest = chest;
                Calendar = calendar;
                HelperBox = helperBox;
                HelperMain = helperMain;
                HelperWrench = helperWrench;
                Toggle = toggle;
            }

            public Rectangle GetMenuButton(int index)
            {
                return index switch
                {
                    0 => Button0,
                    1 => Button1,
                    2 => Button2,
                    3 => Button3,
                    _ => Button4
                };
            }
        }

        private static MenuLayout ComputeLayout(Point virtualSize)
        {
            Vector2 viewSize = virtualSize.ToVector2();

            // Five 92x94 menu buttons spanning x=1725..2285 (gap = 25px).
            const float btnW = MobileHudMetrics.MenuRefBtnWidth;
            const float btnH = MobileHudMetrics.MenuRefBtnHeight;
            const float spanGap = (MobileHudMetrics.MenuRefEndX - MobileHudMetrics.MenuRefStartX - MenuButtonCount * btnW)
                / (MenuButtonCount - 1);
            const float step = btnW + spanGap;
            const float menuY = MobileHudMetrics.MenuRefY;

            Rectangle b0 = MobileHudMetrics.RefRect(viewSize, MobileHudMetrics.MenuRefStartX + step * 0f, menuY, btnW, btnH);
            Rectangle b1 = MobileHudMetrics.RefRect(viewSize, MobileHudMetrics.MenuRefStartX + step * 1f, menuY, btnW, btnH);
            Rectangle b2 = MobileHudMetrics.RefRect(viewSize, MobileHudMetrics.MenuRefStartX + step * 2f, menuY, btnW, btnH);
            Rectangle b3 = MobileHudMetrics.RefRect(viewSize, MobileHudMetrics.MenuRefStartX + step * 3f, menuY, btnW, btnH);
            Rectangle b4 = MobileHudMetrics.RefRect(viewSize, MobileHudMetrics.MenuRefStartX + step * 4f, menuY, btnW, btnH);

            // Three d=82 circular utility buttons centered at (845,83), (958,83), (1074,83).
            Vector2 radii = MobileHudMetrics.RefCircleRadii(viewSize, MobileHudMetrics.TopUtilityDiameterRef);
            float cy = MobileHudMetrics.RefY(viewSize, MobileHudMetrics.TopUtilityCenterYRef);
            var battery = new CircleArea(new Vector2(MobileHudMetrics.RefX(viewSize, MobileHudMetrics.TopBatteryCenterXRef), cy), radii.X, radii.Y);
            var chest = new CircleArea(new Vector2(MobileHudMetrics.RefX(viewSize, MobileHudMetrics.TopChestCenterXRef), cy), radii.X, radii.Y);
            var calendar = new CircleArea(new Vector2(MobileHudMetrics.RefX(viewSize, MobileHudMetrics.TopCalendarCenterXRef), cy), radii.X, radii.Y);

            // Helper + wrench pill box (x=1148..1320, y=40..126).
            Rectangle helperBox = MobileHudMetrics.RefRect(
                viewSize,
                MobileHudMetrics.HelperBoxRefX,
                MobileHudMetrics.HelperBoxRefY,
                MobileHudMetrics.HelperBoxRefWidth,
                MobileHudMetrics.HelperBoxRefHeight);
            int mainW = Math.Max(1, (int)MathF.Round(helperBox.Width * 0.62f));
            var helperMain = new Rectangle(helperBox.X, helperBox.Y, mainW, helperBox.Height);
            var helperWrench = new Rectangle(helperBox.X + mainW, helperBox.Y, Math.Max(1, helperBox.Width - mainW), helperBox.Height);

            // Vertical toggle switch centered at x=2331, aligned with the top bar.
            Rectangle toggle = MobileHudMetrics.RefRect(
                viewSize,
                MobileHudMetrics.TopToggleCenterXRef - MobileHudMetrics.TopToggleWidthRef * 0.5f,
                MobileHudMetrics.TopToggleCenterYRef - MobileHudMetrics.TopToggleHeightRef * 0.5f,
                MobileHudMetrics.TopToggleWidthRef,
                MobileHudMetrics.TopToggleHeightRef);

            return new MenuLayout(b0, b1, b2, b3, b4, battery, chest, calendar, helperBox, helperMain, helperWrench, toggle);
        }

        /// <summary>
        /// Returns true if the raw screen coordinate lands on any button, pill, or toggle in this top bar.
        /// </summary>
        public bool ShouldConsumeScreenPoint(Vector2 screenPoint)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return false;

            Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
            MenuLayout layout = ComputeLayout(UiScaler.VirtualSize);
            Span<bool> hits = stackalloc bool[TotalHitCount];
            MarkHits(vPos, in layout, hits);

            for (int i = 0; i < TotalHitCount; i++)
            {
                if (hits[i])
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Optional guard returning true when a modal window should block top bar controls.
        /// </summary>
        public Func<bool> InputBlocked { get; set; }

        public override void Update(GameTime gameTime)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Update(gameTime);

            if (TextFieldControl.ShouldBlockGameTouch || InputBlocked?.Invoke() == true)
            {
                for (int i = 0; i < TotalHitCount; i++)
                    _wasPressed[i] = false;
                return;
            }

            MenuLayout layout = ComputeLayout(UiScaler.VirtualSize);
            Span<bool> hitNow = stackalloc bool[TotalHitCount];

            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            for (int t = 0; t < touches.Count; t++)
            {
                TouchLocation touch = touches[t];
                if (touch.State != TouchLocationState.Pressed && touch.State != TouchLocationState.Moved)
                    continue;

                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);
                MarkHits(vPos, in layout, hitNow);
            }

            if (touches.Count == 0)
            {
                MouseState mouse = Mouse.GetState();
                if (mouse.LeftButton == ButtonState.Pressed)
                {
                    Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                    MarkHits(vPos, in layout, hitNow);
                }
            }

            for (int i = 0; i < TotalHitCount; i++)
            {
                if (hitNow[i] && !_wasPressed[i])
                {
                    _wasPressed[i] = true;
                    InvokeControl(i);
                }
                else if (!hitNow[i])
                {
                    _wasPressed[i] = false;
                }
            }
        }

        private static void MarkHits(Vector2 vPos, in MenuLayout layout, Span<bool> hitNow)
        {
            int px = (int)MathF.Round(vPos.X);
            int py = (int)MathF.Round(vPos.Y);

            for (int i = 0; i < MenuButtonCount; i++)
            {
                if (layout.GetMenuButton(i).Contains(px, py))
                    hitNow[i] = true;
            }

            if (layout.Battery.Contains(vPos))
                hitNow[IndexBattery] = true;
            if (layout.Chest.Contains(vPos))
                hitNow[IndexChest] = true;
            if (layout.Calendar.Contains(vPos))
                hitNow[IndexCalendar] = true;
            if (layout.HelperMain.Contains(px, py))
                hitNow[IndexHelper] = true;
            if (layout.HelperWrench.Contains(px, py))
                hitNow[IndexHelperSettings] = true;
            if (layout.Toggle.Contains(px, py))
                hitNow[IndexToggle] = true;
        }

        private void InvokeControl(int index)
        {
            switch (index)
            {
                case IndexMail:
                    MailPressed?.Invoke();
                    break;
                case IndexGuild:
                    GuildPressed?.Invoke();
                    break;
                case IndexShop:
                    ShopPressed?.Invoke();
                    break;
                case IndexSettings:
                    SettingsPressed?.Invoke();
                    break;
                case IndexInventory:
                    InventoryPressed?.Invoke();
                    break;
                case IndexBattery:
                    BatteryPressed?.Invoke();
                    break;
                case IndexChest:
                    ChestPressed?.Invoke();
                    break;
                case IndexCalendar:
                    CalendarPressed?.Invoke();
                    break;
                case IndexHelper:
                    HelperPressed?.Invoke();
                    break;
                case IndexHelperSettings:
                    HelperSettingsPressed?.Invoke();
                    break;
                case IndexToggle:
                    _topToggleOn = !_topToggleOn;
                    TopToggleChanged?.Invoke(_topToggleOn);
                    break;
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Draw(gameTime);

            GraphicsDevice gd = GraphicsManager.Instance.GraphicsDevice;
            EnsureTextures(gd);

            using var scope = new SpriteBatchScope(
                GraphicsManager.Instance.Sprite,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                transform: UiScaler.SpriteTransform);

            SpriteBatch sb = GraphicsManager.Instance.Sprite;
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            SpriteFont font = GraphicsManager.Instance.Font;
            MenuLayout layout = ComputeLayout(UiScaler.VirtualSize);
            float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);

            DrawUtilityCircle(sb, pixel, layout.Battery, _cachedBatteryIcon, BatteryGreen, BatteryBorder, _wasPressed[IndexBattery] || BatterySaverActive);
            DrawUtilityCircle(sb, pixel, layout.Chest, _cachedChestIcon, ChestGold, ChestBorder, _wasPressed[IndexChest]);
            DrawUtilityCircle(sb, pixel, layout.Calendar, _cachedCalendarIcon, CalendarBlue, CalendarBorder, _wasPressed[IndexCalendar]);

            DrawHelperBox(sb, pixel, font, in layout, y2x);

            DrawMenuButtons(sb, pixel, font, in layout, y2x);

            DrawVerticalToggle(sb, pixel, layout.Toggle);
        }

        private static void DrawUtilityCircle(
            SpriteBatch sb,
            Texture2D pixel,
            CircleArea circle,
            Texture2D icon,
            Color iconColor,
            Color borderColor,
            bool pressed)
        {
            Rectangle bounds = circle.GetBounds();
            Color fill = pressed ? UtilityFillPressed : UtilityFillNormal;

            if (_cachedCircleFill != null && _cachedCircleBorder != null)
            {
                sb.Draw(_cachedCircleFill, bounds, fill);
                sb.Draw(_cachedCircleBorder, bounds, pressed ? iconColor : borderColor);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, bounds, fill);
                UiDrawHelper.DrawBorder(sb, bounds, pressed ? iconColor : borderColor, 1);
            }

            if (icon != null)
            {
                int iconW = Math.Max(10, (int)MathF.Round(bounds.Width * 0.58f));
                int iconH = Math.Max(10, (int)MathF.Round(bounds.Height * 0.58f));
                var iconRect = new Rectangle(
                    bounds.X + (bounds.Width - iconW) / 2,
                    bounds.Y + (bounds.Height - iconH) / 2,
                    iconW,
                    iconH);
                sb.Draw(icon, iconRect, pressed ? Color.Lerp(iconColor, Color.White, 0.25f) : iconColor);
            }
        }

        private void DrawHelperBox(SpriteBatch sb, Texture2D pixel, SpriteFont font, in MenuLayout layout, float y2x)
        {
            Rectangle box = layout.HelperBox;
            bool mainPressed = _wasPressed[IndexHelper];
            bool wrenchPressed = _wasPressed[IndexHelperSettings];
            Color boxFill = HelperActive ? ToggleTrackOn : (mainPressed || wrenchPressed ? HelperFillPressed : HelperFillNormal);
            Color boxBorder = HelperActive ? ToggleKnobOn : HelperBorder;

            if (_cachedHelperFill != null && _cachedHelperBorder != null)
            {
                sb.Draw(_cachedHelperFill, box, boxFill);
                sb.Draw(_cachedHelperBorder, box, boxBorder);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, box, boxFill);
                UiDrawHelper.DrawBorder(sb, box, boxBorder, 1);
            }

            // Vertical divider between "Helper" label and wrench button.
            if (pixel != null)
            {
                int divPad = Math.Max(4, (int)MathF.Round(box.Height * 0.18f));
                var divRect = new Rectangle(layout.HelperWrench.X, box.Y + divPad, 1, Math.Max(2, box.Height - divPad * 2));
                sb.Draw(pixel, divRect, HelperDivider);
            }

            if (font != null)
            {
                const string label = "Helper";
                float maxTextW = MathF.Max(12f, layout.HelperMain.Width - 10f);
                float maxTextH = MathF.Max(8f, layout.HelperMain.Height - 8f);
                Vector2 rawSize = MeasureLabelCached(font, label);
                float textScale = 0.50f;
                Vector2 textSize = rawSize * textScale;
                if (textSize.X > maxTextW && textSize.X > 0f)
                {
                    textScale *= maxTextW / textSize.X;
                    textSize = rawSize * textScale;
                }
                if (textSize.Y > maxTextH && textSize.Y > 0f)
                {
                    textScale *= maxTextH / textSize.Y;
                    textSize = rawSize * textScale;
                }

                Vector2 pos = new(
                    layout.HelperMain.X + (layout.HelperMain.Width - textSize.X) * 0.5f,
                    layout.HelperMain.Y + (layout.HelperMain.Height - textSize.Y) * 0.5f);

                Color textColor = mainPressed ? Color.White : (HelperActive ? ToggleKnobOn : HelperTextColor);
                sb.DrawString(font, label, pos + new Vector2(1f, 1f), Color.Black * 0.85f, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
                sb.DrawString(font, label, pos, textColor, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
            }

            if (_cachedWrenchIcon != null)
            {
                int iconH = Math.Max(10, (int)MathF.Round(layout.HelperWrench.Height * 0.54f));
                int iconW = Math.Clamp((int)MathF.Round(iconH * y2x), 10, Math.Max(10, layout.HelperWrench.Width - 8));
                var iconRect = new Rectangle(
                    layout.HelperWrench.X + (layout.HelperWrench.Width - iconW) / 2,
                    layout.HelperWrench.Y + (layout.HelperWrench.Height - iconH) / 2,
                    iconW,
                    iconH);
                sb.Draw(_cachedWrenchIcon, iconRect, wrenchPressed ? ChestGold : WrenchIconColor);
            }
        }

        private void DrawMenuButtons(SpriteBatch sb, Texture2D pixel, SpriteFont font, in MenuLayout layout, float y2x)
        {
            for (int i = 0; i < MenuButtonCount; i++)
            {
                Rectangle rect = layout.GetMenuButton(i);
                bool active = _wasPressed[i]
                    || (i == IndexSettings && SettingsActive)
                    || (i == IndexInventory && InventoryActive);

                Color fill = active ? MenuFillActive : MenuFillNormal;
                Color iconColor = active ? IconColorActive : IconColorGold;
                Color labelColor = active ? LabelColorActive : LabelColorGold;

                // No border — translucent black rounded fill only.
                if (_cachedMenuFill != null)
                {
                    sb.Draw(_cachedMenuFill, rect, fill);
                }
                else if (pixel != null)
                {
                    sb.Draw(pixel, rect, fill);
                }

                // Reserve bottom ~34% for label under the icon.
                int labelZoneH = Math.Max(12, (int)MathF.Round(rect.Height * 0.34f));
                int iconZoneH = Math.Max(14, rect.Height - labelZoneH - 2);

                Texture2D icon = GetMenuIconTexture(i);
                if (icon != null)
                {
                    int iconH = Math.Max(12, (int)MathF.Round(iconZoneH * 0.78f));
                    int iconW = Math.Clamp((int)MathF.Round(iconH * y2x), 12, Math.Max(12, rect.Width - 8));
                    var iconRect = new Rectangle(
                        rect.X + (rect.Width - iconW) / 2,
                        rect.Y + 3 + (iconZoneH - iconH) / 2,
                        iconW,
                        iconH);
                    sb.Draw(icon, iconRect, iconColor);
                }

                if (font != null)
                {
                    string label = ButtonLabels[i];
                    float maxTextW = MathF.Max(8f, rect.Width - 4f);
                    float maxTextH = MathF.Max(8f, labelZoneH - 2f);
                    Vector2 rawSize = MeasureLabelCached(font, label);
                    float textScale = 0.42f;
                    Vector2 textSize = rawSize * textScale;
                    if (textSize.X > maxTextW && textSize.X > 0f)
                    {
                        textScale *= maxTextW / textSize.X;
                        textSize = rawSize * textScale;
                    }
                    if (textSize.Y > maxTextH && textSize.Y > 0f)
                    {
                        textScale *= maxTextH / textSize.Y;
                        textSize = rawSize * textScale;
                    }

                    Vector2 textPos = new(
                        rect.X + (rect.Width - textSize.X) * 0.5f,
                        rect.Bottom - labelZoneH + (labelZoneH - textSize.Y) * 0.5f - 1f);

                    sb.DrawString(font, label, textPos + new Vector2(1f, 1f), Color.Black * 0.9f, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
                    sb.DrawString(font, label, textPos, labelColor, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
                }
            }
        }

        private void DrawVerticalToggle(SpriteBatch sb, Texture2D pixel, Rectangle toggle)
        {
            Color trackFill = _topToggleOn ? ToggleTrackOn : ToggleTrackOff;
            Color knobColor = _topToggleOn ? ToggleKnobOn : ToggleKnobOff;

            if (_cachedToggleFill != null && _cachedToggleBorder != null)
            {
                sb.Draw(_cachedToggleFill, toggle, trackFill);
                sb.Draw(_cachedToggleBorder, toggle, _wasPressed[IndexToggle] ? Color.White : ToggleBorder);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, toggle, trackFill);
                UiDrawHelper.DrawBorder(sb, toggle, _wasPressed[IndexToggle] ? Color.White : ToggleBorder, 1);
            }

            // Circular thumb sliding between top (ON) and bottom (OFF).
            float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);
            int pad = Math.Max(2, (int)MathF.Round(toggle.Width * 0.14f));
            int knobW = Math.Max(6, toggle.Width - pad * 2);
            int knobH = Math.Clamp((int)MathF.Round(knobW / y2x), 6, Math.Max(6, toggle.Height / 2 - pad));
            int knobX = toggle.X + (toggle.Width - knobW) / 2;
            int knobY = _topToggleOn
                ? toggle.Y + pad
                : toggle.Bottom - pad - knobH;
            var knobRect = new Rectangle(knobX, knobY, knobW, knobH);

            if (_cachedCircleFill != null)
            {
                sb.Draw(_cachedCircleFill, knobRect, knobColor);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, knobRect, knobColor);
            }
        }

        private static Texture2D GetMenuIconTexture(int index)
        {
            return index switch
            {
                IndexMail => _cachedMailIcon,
                IndexGuild => _cachedGuildIcon,
                IndexShop => _cachedShopIcon,
                IndexSettings => _cachedSettingsIcon,
                _ => _cachedInventoryIcon
            };
        }

        private static void EnsureTextures(GraphicsDevice device)
        {
            if (device == null || device.IsDisposed)
                return;

            if (_cachedGraphicsDevice == device &&
                _cachedMenuFill != null && !_cachedMenuFill.IsDisposed &&
                _cachedCircleFill != null && !_cachedCircleFill.IsDisposed &&
                _cachedCircleBorder != null && !_cachedCircleBorder.IsDisposed &&
                _cachedHelperFill != null && !_cachedHelperFill.IsDisposed &&
                _cachedHelperBorder != null && !_cachedHelperBorder.IsDisposed &&
                _cachedToggleFill != null && !_cachedToggleFill.IsDisposed &&
                _cachedToggleBorder != null && !_cachedToggleBorder.IsDisposed &&
                _cachedMailIcon != null && !_cachedMailIcon.IsDisposed &&
                _cachedGuildIcon != null && !_cachedGuildIcon.IsDisposed &&
                _cachedShopIcon != null && !_cachedShopIcon.IsDisposed &&
                _cachedSettingsIcon != null && !_cachedSettingsIcon.IsDisposed &&
                _cachedInventoryIcon != null && !_cachedInventoryIcon.IsDisposed &&
                _cachedBatteryIcon != null && !_cachedBatteryIcon.IsDisposed &&
                _cachedChestIcon != null && !_cachedChestIcon.IsDisposed &&
                _cachedCalendarIcon != null && !_cachedCalendarIcon.IsDisposed &&
                _cachedWrenchIcon != null && !_cachedWrenchIcon.IsDisposed)
            {
                return;
            }

            _cachedMenuFill?.Dispose();
            _cachedCircleFill?.Dispose();
            _cachedCircleBorder?.Dispose();
            _cachedHelperFill?.Dispose();
            _cachedHelperBorder?.Dispose();
            _cachedToggleFill?.Dispose();
            _cachedToggleBorder?.Dispose();
            _cachedMailIcon?.Dispose();
            _cachedGuildIcon?.Dispose();
            _cachedShopIcon?.Dispose();
            _cachedSettingsIcon?.Dispose();
            _cachedInventoryIcon?.Dispose();
            _cachedBatteryIcon?.Dispose();
            _cachedChestIcon?.Dispose();
            _cachedCalendarIcon?.Dispose();
            _cachedWrenchIcon?.Dispose();

            _cachedMenuFill = CreateRoundedRectFillTexture(device, SlotTextureSize, SlotTextureSize, 12f);
            _cachedCircleFill = CreateCircleFillTexture(device, CircleTextureSize);
            _cachedCircleBorder = CreateCircleBorderTexture(device, CircleTextureSize, 2.2f);
            _cachedHelperFill = CreateRoundedRectFillTexture(device, PillTextureW, PillTextureH, 16f);
            _cachedHelperBorder = CreateRoundedRectBorderTexture(device, PillTextureW, PillTextureH, 16f, 2f);
            _cachedToggleFill = CreateRoundedRectFillTexture(device, ToggleTextureW, ToggleTextureH, ToggleTextureW * 0.5f);
            _cachedToggleBorder = CreateRoundedRectBorderTexture(device, ToggleTextureW, ToggleTextureH, ToggleTextureW * 0.5f, 2f);

            _cachedMailIcon = CreateMailIconTexture(device, IconTextureSize);
            _cachedGuildIcon = CreateGuildShieldIconTexture(device, IconTextureSize);
            _cachedShopIcon = CreateShopIconTexture(device, IconTextureSize);
            _cachedSettingsIcon = CreateGearIconTexture(device, IconTextureSize);
            _cachedInventoryIcon = CreateBagIconTexture(device, IconTextureSize);
            _cachedBatteryIcon = CreateBatteryIconTexture(device, IconTextureSize);
            _cachedChestIcon = CreateChestIconTexture(device, IconTextureSize);
            _cachedCalendarIcon = CreateCalendarIconTexture(device, IconTextureSize);
            _cachedWrenchIcon = CreateWrenchIconTexture(device, IconTextureSize);
            _cachedGraphicsDevice = device;
        }

        private static float SdRoundedBox(float px, float py, float halfW, float halfH, float radius)
        {
            float r = MathF.Min(radius, MathF.Min(halfW, halfH));
            float dx = MathF.Max(MathF.Abs(px) - (halfW - r), 0f);
            float dy = MathF.Max(MathF.Abs(py) - (halfH - r), 0f);
            float ox = MathF.Min(MathF.Max(MathF.Abs(px) - (halfW - r), MathF.Abs(py) - (halfH - r)), 0f);
            return MathF.Sqrt(dx * dx + dy * dy) + ox - r;
        }

        private static float SdSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float pax = px - ax, pay = py - ay;
            float bax = bx - ax, bay = by - ay;
            float denom = bax * bax + bay * bay;
            float h = denom > 1e-6f ? Math.Clamp((pax * bax + pay * bay) / denom, 0f, 1f) : 0f;
            float dx = pax - bax * h;
            float dy = pay - bay * h;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        private static Color AlphaPixel(float alpha)
        {
            byte v = (byte)(Math.Clamp(alpha, 0f, 1f) * 255f);
            return new Color(v, v, v, v);
        }

        private static Texture2D CreateRoundedRectFillTexture(GraphicsDevice device, int width, int height, float radius)
        {
            var tex = new Texture2D(device, width, height, false, SurfaceFormat.Color);
            var pixels = new Color[width * height];
            float halfW = (width - 1) * 0.5f;
            float halfH = (height - 1) * 0.5f;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float d = SdRoundedBox(x - halfW, y - halfH, halfW - 0.5f, halfH - 0.5f, radius);
                    pixels[y * width + x] = AlphaPixel(0.5f - d);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateRoundedRectBorderTexture(GraphicsDevice device, int width, int height, float radius, float thickness)
        {
            var tex = new Texture2D(device, width, height, false, SurfaceFormat.Color);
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

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateCircleFillTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float radius = half - 0.75f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float d = MathF.Sqrt(dx * dx + dy * dy) - radius;
                    pixels[y * size + x] = AlphaPixel(0.5f - d);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateCircleBorderTexture(GraphicsDevice device, int size, float thickness)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float radius = half - 0.75f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dOuter = MathF.Sqrt(dx * dx + dy * dy) - radius;
                    float outerAlpha = Math.Clamp(0.5f - dOuter, 0f, 1f);
                    float innerAlpha = Math.Clamp(dOuter + thickness + 0.5f, 0f, 1f);
                    pixels[y * size + x] = AlphaPixel(outerAlpha * innerAlpha);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateBatteryIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.7f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Vertical battery body outline + top positive terminal cap.
                    float bodyOuter = SdRoundedBox(nx, ny - 0.08f, 0.44f, 0.62f, 0.10f);
                    float bodyInner = SdRoundedBox(nx, ny - 0.08f, 0.31f, 0.49f, 0.05f);
                    float outline = Math.Clamp(0.5f - MathF.Max(bodyOuter, -bodyInner) * aa, 0f, 1f);

                    float cap = SdRoundedBox(nx, ny + 0.62f, 0.18f, 0.09f, 0.04f);
                    float capAlpha = Math.Clamp(0.5f - cap * aa, 0f, 1f);

                    // Three charge bars inside the battery.
                    float bar1 = SdRoundedBox(nx, ny - 0.36f, 0.22f, 0.10f, 0.02f);
                    float bar2 = SdRoundedBox(nx, ny - 0.08f, 0.22f, 0.10f, 0.02f);
                    float bar3 = SdRoundedBox(nx, ny + 0.20f, 0.22f, 0.10f, 0.02f);
                    float bars = Math.Clamp(0.5f - MathF.Min(bar1, MathF.Min(bar2, bar3)) * aa, 0f, 1f);

                    pixels[y * size + x] = AlphaPixel(MathF.Max(outline, MathF.Max(capAlpha, bars)));
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateChestIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.7f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Treasure chest: rounded domed lid + rectangular base.
                    float baseBox = SdRoundedBox(nx, ny - 0.22f, 0.68f, 0.36f, 0.08f);
                    float lidBox = SdRoundedBox(nx, ny + 0.24f, 0.68f, 0.26f, 0.22f);
                    float chestAlpha = Math.Clamp(0.5f - MathF.Min(baseBox, lidBox) * aa, 0f, 1f);

                    // Horizontal lid seam cutout.
                    float seam = SdRoundedBox(nx, ny + 0.04f, 0.68f, 0.055f, 0.01f);
                    float seamCut = Math.Clamp(0.5f - seam * aa, 0f, 1f);

                    // Vertical strap cutouts on left and right sides.
                    float strapL = SdRoundedBox(nx + 0.42f, ny - 0.02f, 0.045f, 0.52f, 0.01f);
                    float strapR = SdRoundedBox(nx - 0.42f, ny - 0.02f, 0.045f, 0.52f, 0.01f);
                    float strapCut = Math.Clamp(0.5f - MathF.Min(strapL, strapR) * aa, 0f, 1f) * 0.55f;

                    // Center clasp lock raised over the seam.
                    float clasp = SdRoundedBox(nx, ny - 0.01f, 0.14f, 0.17f, 0.04f);
                    float claspAlpha = Math.Clamp(0.5f - clasp * aa, 0f, 1f);
                    float keyhole = SdRoundedBox(nx, ny - 0.01f, 0.045f, 0.065f, 0.02f);
                    float keyCut = Math.Clamp(0.5f - keyhole * aa, 0f, 1f);

                    float alpha = chestAlpha * (1f - MathF.Max(seamCut * 0.92f, strapCut));
                    alpha = MathF.Max(alpha, claspAlpha);
                    alpha *= (1f - keyCut * 0.9f);

                    pixels[y * size + x] = AlphaPixel(alpha);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateCalendarIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.7f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Main calendar card.
                    float cardOuter = SdRoundedBox(nx, ny - 0.08f, 0.64f, 0.58f, 0.10f);
                    float cardAlpha = Math.Clamp(0.5f - cardOuter * aa, 0f, 1f);

                    // Hollow interior below header bar.
                    float innerCutBox = SdRoundedBox(nx, ny - 0.22f, 0.50f, 0.34f, 0.04f);
                    float innerCut = Math.Clamp(0.5f - innerCutBox * aa, 0f, 1f);

                    // Top binding rings.
                    float ringL = SdRoundedBox(nx + 0.32f, ny + 0.56f, 0.075f, 0.16f, 0.05f);
                    float ringR = SdRoundedBox(nx - 0.32f, ny + 0.56f, 0.075f, 0.16f, 0.05f);
                    float rings = Math.Clamp(0.5f - MathF.Min(ringL, ringR) * aa, 0f, 1f);

                    // 3x2 day squares inside the calendar grid.
                    float d = float.MaxValue;
                    for (int row = 0; row < 2; row++)
                    {
                        float cy = row == 0 ? 0.08f : 0.34f;
                        for (int col = -1; col <= 1; col++)
                        {
                            float cx = col * 0.28f;
                            d = MathF.Min(d, SdRoundedBox(nx - cx, ny - cy, 0.085f, 0.075f, 0.02f));
                        }
                    }
                    float dots = Math.Clamp(0.5f - d * aa, 0f, 1f);

                    float alpha = MathF.Max(cardAlpha * (1f - innerCut * 0.9f), MathF.Max(rings, dots));
                    pixels[y * size + x] = AlphaPixel(alpha);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateWrenchIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.7f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Diagonal handle running from bottom-left to top-right.
                    float handle = SdSegment(nx, ny, -0.58f, 0.58f, 0.26f, -0.26f) - 0.13f;

                    // Open jaw head at top-right.
                    float headDist = MathF.Sqrt((nx - 0.36f) * (nx - 0.36f) + (ny + 0.36f) * (ny + 0.36f)) - 0.30f;
                    // Notch oriented toward top-right (diagonal 45 deg).
                    float rx = (nx - 0.44f) * 0.7071f - (ny + 0.44f) * 0.7071f;
                    float ry = (nx - 0.44f) * 0.7071f + (ny + 0.44f) * 0.7071f;
                    float notch = SdRoundedBox(rx, ry, 0.12f, 0.26f, 0.03f);

                    // Rounded butt cap at bottom-left.
                    float tail = MathF.Sqrt((nx + 0.58f) * (nx + 0.58f) + (ny - 0.58f) * (ny - 0.58f)) - 0.15f;

                    float bodyAlpha = Math.Clamp(0.5f - MathF.Min(handle, MathF.Min(headDist, tail)) * aa, 0f, 1f);
                    float notchCut = Math.Clamp(0.5f - notch * aa, 0f, 1f);

                    pixels[y * size + x] = AlphaPixel(bodyAlpha * (1f - notchCut * 0.96f));
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateMailIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.65f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Outer envelope outline + V flap cutout.
                    float body = SdRoundedBox(nx, ny + 0.02f, 0.72f, 0.50f, 0.10f);
                    float bodyAlpha = Math.Clamp(0.5f - body * aa, 0f, 1f);

                    float flapL = SdSegment(nx, ny, -0.68f, -0.40f, 0f, 0.10f) - 0.07f;
                    float flapR = SdSegment(nx, ny, 0.68f, -0.40f, 0f, 0.10f) - 0.07f;
                    float flapCut = Math.Clamp(0.5f - MathF.Min(flapL, flapR) * aa, 0f, 1f);

                    pixels[y * size + x] = AlphaPixel(bodyAlpha * (1f - flapCut * 0.92f));
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateGuildShieldIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.65f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float ax = MathF.Abs(nx);

                    // Classic heraldic shield silhouette: flat top, tapering sides to pointed bottom.
                    float maxW;
                    if (ny < -0.68f || ny > 0.78f)
                        maxW = -1f;
                    else if (ny <= -0.05f)
                        maxW = 0.62f;
                    else
                    {
                        float t = (ny + 0.05f) / 0.83f;
                        maxW = 0.62f * MathF.Pow(1f - t, 0.72f);
                    }

                    float shieldDist;
                    if (maxW < 0f)
                    {
                        shieldDist = MathF.Max(-0.68f - ny, ny - 0.78f);
                    }
                    else
                    {
                        shieldDist = MathF.Max(ax - maxW, MathF.Max(-0.68f - ny, ny - 0.78f));
                    }

                    float shieldAlpha = Math.Clamp(0.5f - shieldDist * aa, 0f, 1f);

                    // Subtle cross emblem carved out of the shield center.
                    float vBar = SdRoundedBox(nx, ny - 0.02f, 0.075f, 0.36f, 0.02f);
                    float hBar = SdRoundedBox(nx, ny + 0.10f, 0.25f, 0.075f, 0.02f);
                    float crossCut = Math.Clamp(0.5f - MathF.Min(vBar, hBar) * aa, 0f, 1f);

                    pixels[y * size + x] = AlphaPixel(shieldAlpha * (1f - crossCut * 0.88f));
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateShopIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.65f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Storefront roof/awning (wider trapezoid at top).
                    float roofDist = float.MaxValue;
                    if (ny >= -0.66f && ny <= -0.14f)
                    {
                        float t = (ny + 0.66f) / 0.52f;
                        float halfW = MathHelper.Lerp(0.54f, 0.76f, t);
                        roofDist = MathF.Max(MathF.Abs(nx) - halfW, MathF.Max(-0.66f - ny, ny + 0.14f));
                    }

                    // Store body below awning.
                    float baseDist = SdRoundedBox(nx, ny - 0.26f, 0.58f, 0.42f, 0.06f);
                    float bodyAlpha = Math.Clamp(0.5f - MathF.Min(roofDist, baseDist) * aa, 0f, 1f);

                    // Door cutout at bottom-center + window cutouts.
                    float doorCut = Math.Clamp(0.5f - SdRoundedBox(nx, ny - 0.44f, 0.16f, 0.24f, 0.04f) * aa, 0f, 1f);
                    float winCutL = Math.Clamp(0.5f - SdRoundedBox(nx + 0.34f, ny - 0.24f, 0.11f, 0.12f, 0.02f) * aa, 0f, 1f);
                    float winCutR = Math.Clamp(0.5f - SdRoundedBox(nx - 0.34f, ny - 0.24f, 0.11f, 0.12f, 0.02f) * aa, 0f, 1f);
                    float cuts = MathF.Max(doorCut, MathF.Max(winCutL, winCutR));

                    // Subtle awning stripe gap.
                    float stripeCut = 0f;
                    if (ny >= -0.56f && ny <= -0.22f)
                    {
                        float wave = MathF.Abs(MathF.Sin(nx * 10.5f));
                        if (wave < 0.18f)
                            stripeCut = 0.75f;
                    }

                    pixels[y * size + x] = AlphaPixel(bodyAlpha * (1f - MathF.Max(cuts * 0.92f, stripeCut)));
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateGearIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.65f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = MathF.Sqrt(nx * nx + ny * ny);
                    float theta = MathF.Atan2(ny, nx);

                    // 8-tooth gear outer profile + circular center cutout.
                    float toothWave = MathF.Cos(theta * 8f);
                    float outerR = 0.56f + 0.16f * Math.Clamp(toothWave * 2.2f, -0.4f, 1f);
                    float bodyDist = r - outerR;
                    float holeDist = 0.24f - r;

                    float alpha = Math.Clamp(0.5f - MathF.Max(bodyDist, holeDist) * aa, 0f, 1f);
                    pixels[y * size + x] = AlphaPixel(alpha);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateBagIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.65f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Backpack body.
                    float body = SdRoundedBox(nx, ny - 0.12f, 0.58f, 0.56f, 0.18f);

                    // Top handle loop.
                    float hr = MathF.Sqrt(nx * nx + (ny + 0.46f) * (ny + 0.46f));
                    float handleOuter = hr - 0.26f;
                    float handleInner = 0.14f - hr;
                    float handle = ny <= -0.34f ? MathF.Max(handleOuter, handleInner) : float.MaxValue;

                    float bagAlpha = Math.Clamp(0.5f - MathF.Min(body, handle) * aa, 0f, 1f);

                    // Flap divider seam & front buckle cutout.
                    float seam = SdRoundedBox(nx, ny + 0.06f, 0.48f, 0.045f, 0.02f);
                    float buckle = SdRoundedBox(nx, ny - 0.06f, 0.11f, 0.11f, 0.03f);
                    float cuts = Math.Clamp(0.5f - MathF.Min(seam, buckle) * aa, 0f, 1f);

                    pixels[y * size + x] = AlphaPixel(bagAlpha * (1f - cuts * 0.88f));
                }
            }

            tex.SetData(pixels);
            return tex;
        }
    }
}
