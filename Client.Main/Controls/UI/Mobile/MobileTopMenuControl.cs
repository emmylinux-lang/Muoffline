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
            "Cửa\nhàng",
            "Cài đặt",
            "Túi"
        };

        // Shared design tokens from MobileHudTheme
        private static Color MenuFillNormal => MobileHudTheme.PanelBg;
        private static Color MenuFillActive => MobileHudTheme.PanelBgActive;
        private static Color IconColorGold => MobileHudTheme.GoldText;
        private static Color IconColorActive => MobileHudTheme.GoldTextActive;
        private static Color LabelColorGold => MobileHudTheme.GoldText;
        private static Color LabelColorActive => MobileHudTheme.GoldTextActive;

        // Utility circles: semi-transparent colored fill, NO colored border, WHITE icon.
        private static Color BatteryFill => MobileHudTheme.UtilityBatteryBg;
        private static Color BatteryFillActive => MobileHudTheme.UtilityBatteryBgActive;
        private static Color ChestFill => MobileHudTheme.UtilityChestBg;
        private static Color ChestFillActive => MobileHudTheme.UtilityChestBgActive;
        private static Color CalendarFill => MobileHudTheme.UtilityCalendarBg;
        private static Color CalendarFillActive => MobileHudTheme.UtilityCalendarBgActive;

        // Helper + wrench pill box.
        private static Color HelperFillNormal => MobileHudTheme.PanelBg;
        private static Color HelperFillPressed => MobileHudTheme.PanelBgActive;
        private static Color HelperDivider => MobileHudTheme.PanelDivider;
        private static Color HelperTextColor => MobileHudTheme.WhiteSoft;
        private static Color HelperTagColor => MobileHudTheme.GoldText;
        private static Color WrenchIconColor => MobileHudTheme.GoldText;

        // Vertical toggle switch: warm gold track + cream knob.
        private static Color ToggleTrackOff => MobileHudTheme.ToggleTrackOff;
        private static Color ToggleTrackOn => MobileHudTheme.ToggleTrackOn;
        private static Color ToggleKnob => MobileHudTheme.ToggleKnob;

        private static Texture2D _cachedMenuFill;
        private static Texture2D _cachedCircleFill;
        private static Texture2D _cachedHelperFill;
        private static Texture2D _cachedToggleFill;

        private static Texture2D _cachedMailIcon;
        private static Texture2D _cachedGuildIcon;
        private static Texture2D _cachedShopIcon;
        private static Texture2D _cachedSettingsIcon;
        private static Texture2D _cachedInventoryIcon;
        private static Texture2D _cachedBatteryIcon;
        private static Texture2D _cachedChestIcon;
        private static Texture2D _cachedCalendarIcon;
        private static Texture2D _cachedWrenchIcon;
        private static Texture2D _cachedPlayIcon;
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
        private int _helperUnlockLevel = 20;
        private string _helperLevelText = "Lv.20";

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
        public int HelperUnlockLevel
        {
            get => _helperUnlockLevel;
            set
            {
                int clamped = Math.Max(1, value);
                if (_helperUnlockLevel != clamped)
                {
                    _helperUnlockLevel = clamped;
                    _helperLevelText = $"Lv.{clamped}";
                }
            }
        }
        public bool TopToggleOn
        {
            get => _topToggleOn;
            set => _topToggleOn = value;
        }
        public bool RightMenuVisible { get; set; } = true;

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

            if (TextFieldControl.ShouldBlockGameTouch || InputBlocked?.Invoke() == true || MobileInputGuard.IsFrameConsumed)
            {
                for (int i = 0; i < TotalHitCount; i++)
                    _wasPressed[i] = false;
                return;
            }

            MenuLayout layout = ComputeLayout(UiScaler.VirtualSize);
            Span<bool> hitNow = stackalloc bool[TotalHitCount];

            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            if (touches.Count > 0)
            {
                for (int t = 0; t < touches.Count; t++)
                {
                    TouchLocation touch = touches[t];
                    if (touch.State != TouchLocationState.Pressed && touch.State != TouchLocationState.Moved)
                        continue;
                    if (MobileInputGuard.IsTouchBlocked(touch.Id))
                        continue;

                    Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);
                    MarkHits(vPos, in layout, hitNow);
                }
            }
            else if (!MobileInputGuard.IsMouseBlocked)
            {
                MouseState mouse = Mouse.GetState();
                if (mouse.LeftButton == ButtonState.Pressed)
                {
                    Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                    MarkHits(vPos, in layout, hitNow);
                }
            }

            // Trigger on release for buttons that started pressed, consuming the frame so nothing underneath fires.
            for (int i = 0; i < TotalHitCount; i++)
            {
                if (hitNow[i] && !_wasPressed[i])
                {
                    _wasPressed[i] = true;
                }
                else if (!hitNow[i] && _wasPressed[i])
                {
                    _wasPressed[i] = false;
                    InvokeControl(i);
                    MobileInputGuard.ConsumeFrame(Scene);
                }
            }
        }

        private void MarkHits(Vector2 vPos, in MenuLayout layout, Span<bool> hitNow)
        {
            int px = (int)MathF.Round(vPos.X);
            int py = (int)MathF.Round(vPos.Y);

            if (RightMenuVisible)
            {
                for (int i = 0; i < MenuButtonCount; i++)
                {
                    if (layout.GetMenuButton(i).Contains(px, py))
                        hitNow[i] = true;
                }
                if (layout.Toggle.Contains(px, py))
                    hitNow[IndexToggle] = true;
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

            DrawUtilityCircle(sb, pixel, layout.Battery, _cachedBatteryIcon, BatteryFill, BatteryFillActive, _wasPressed[IndexBattery] || BatterySaverActive);
            DrawUtilityCircle(sb, pixel, layout.Chest, _cachedChestIcon, ChestFill, ChestFillActive, _wasPressed[IndexChest]);
            DrawUtilityCircle(sb, pixel, layout.Calendar, _cachedCalendarIcon, CalendarFill, CalendarFillActive, _wasPressed[IndexCalendar]);

            DrawHelperBox(sb, pixel, font, in layout, y2x);

            if (RightMenuVisible)
            {
                DrawMenuButtons(sb, pixel, font, in layout, y2x);

                DrawVerticalToggle(sb, pixel, layout.Toggle);
            }
        }

        private static void DrawUtilityCircle(
            SpriteBatch sb,
            Texture2D pixel,
            CircleArea circle,
            Texture2D icon,
            Color normalFill,
            Color activeFill,
            bool active)
        {
            Rectangle bounds = circle.GetBounds();
            Color fill = active ? activeFill : normalFill;

            // Semi-transparent colored circle with NO colored border and crisp WHITE icon.
            if (_cachedCircleFill != null)
            {
                sb.Draw(_cachedCircleFill, bounds, fill);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, bounds, fill);
            }

            if (icon != null)
            {
                int iconW = Math.Max(10, (int)MathF.Round(bounds.Width * 0.56f));
                int iconH = Math.Max(10, (int)MathF.Round(bounds.Height * 0.56f));
                var iconRect = new Rectangle(
                    bounds.X + (bounds.Width - iconW) / 2,
                    bounds.Y + (bounds.Height - iconH) / 2,
                    iconW,
                    iconH);
                sb.Draw(icon, iconRect, MobileHudTheme.White);
            }
        }

        private void DrawHelperBox(SpriteBatch sb, Texture2D pixel, SpriteFont font, in MenuLayout layout, float y2x)
        {
            Rectangle box = layout.HelperBox;
            bool mainPressed = _wasPressed[IndexHelper];
            bool wrenchPressed = _wasPressed[IndexHelperSettings];
            Color boxFill = HelperActive ? MobileHudTheme.PanelBgActive : (mainPressed || wrenchPressed ? HelperFillPressed : HelperFillNormal);

            // Soft rounded dark fill with NO bright border.
            if (_cachedHelperFill != null)
            {
                sb.Draw(_cachedHelperFill, new Rectangle(box.X, box.Y + (int)MobileHudTheme.ShadowOffsetY, box.Width, box.Height), MobileHudTheme.PanelShadow);
                sb.Draw(_cachedHelperFill, box, boxFill);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, box, boxFill);
            }

            // Subtle vertical divider between play/Lv and wrench halves.
            if (pixel != null)
            {
                int divPad = Math.Max(4, (int)MathF.Round(box.Height * 0.22f));
                var divRect = new Rectangle(layout.HelperWrench.X, box.Y + divPad, 1, Math.Max(2, box.Height - divPad * 2));
                sb.Draw(pixel, divRect, HelperDivider);
            }

            // Gold bold "Helper" tag straddling the top-left edge of the box.
            if (font != null)
            {
                const string tag = "Helper";
                Vector2 tagRaw = MeasureLabelCached(font, tag);
                float tagScale = MathF.Min(0.42f * (box.Height / 42f), (layout.HelperMain.Width * 1.15f) / MathF.Max(tagRaw.X, 1f));
                tagScale = Math.Clamp(tagScale, 0.28f, 0.56f);
                Vector2 tagSize = tagRaw * tagScale;
                Vector2 tagPos = new(
                    box.X + MathF.Max(4f, box.Width * 0.04f),
                    box.Y - tagSize.Y * 0.56f);

                sb.DrawString(font, tag, tagPos + new Vector2(1f, 1f), Color.Black * 0.85f, 0f, Vector2.Zero, tagScale, SpriteEffects.None, 0f);
                sb.DrawString(font, tag, tagPos, HelperTagColor, 0f, Vector2.Zero, tagScale, SpriteEffects.None, 0f);
                sb.DrawString(font, tag, tagPos + new Vector2(0.55f, 0f), HelperTagColor, 0f, Vector2.Zero, tagScale, SpriteEffects.None, 0f);
            }

            // Left half: play triangle on top + "Lv.20" below.
            int playH = Math.Max(8, (int)MathF.Round(layout.HelperMain.Height * 0.30f));
            int playW = Math.Clamp((int)MathF.Round(playH * y2x), 8, Math.Max(8, layout.HelperMain.Width - 10));
            if (_cachedPlayIcon != null)
            {
                var playRect = new Rectangle(
                    layout.HelperMain.X + (layout.HelperMain.Width - playW) / 2,
                    layout.HelperMain.Y + Math.Max(2, (int)MathF.Round(layout.HelperMain.Height * 0.24f)),
                    playW,
                    playH);
                Color playColor = HelperActive ? MobileHudTheme.StatusGood : (mainPressed ? MobileHudTheme.White : HelperTextColor);
                sb.Draw(_cachedPlayIcon, playRect, playColor);
            }

            if (font != null)
            {
                Vector2 lvRaw = MeasureLabelCached(font, _helperLevelText);
                float maxLvW = MathF.Max(10f, layout.HelperMain.Width - 8f);
                float maxLvH = MathF.Max(8f, layout.HelperMain.Height * 0.34f);
                float lvScale = MathF.Min(maxLvW / MathF.Max(lvRaw.X, 1f), maxLvH / MathF.Max(lvRaw.Y, 1f));
                lvScale = Math.Clamp(lvScale, 0.24f, 0.44f);
                Vector2 lvSize = lvRaw * lvScale;
                Vector2 lvPos = new(
                    layout.HelperMain.X + (layout.HelperMain.Width - lvSize.X) * 0.5f,
                    layout.HelperMain.Bottom - lvSize.Y - MathF.Max(2f, layout.HelperMain.Height * 0.08f));
                Color lvColor = HelperActive ? MobileHudTheme.GoldTextActive : HelperTextColor;
                sb.DrawString(font, _helperLevelText, lvPos, lvColor, 0f, Vector2.Zero, lvScale, SpriteEffects.None, 0f);
            }

            // Right half: gold wrench icon.
            if (_cachedWrenchIcon != null)
            {
                int iconH = Math.Max(10, (int)MathF.Round(layout.HelperWrench.Height * 0.52f));
                int iconW = Math.Clamp((int)MathF.Round(iconH * y2x), 10, Math.Max(10, layout.HelperWrench.Width - 8));
                var iconRect = new Rectangle(
                    layout.HelperWrench.X + (layout.HelperWrench.Width - iconW) / 2,
                    layout.HelperWrench.Y + (layout.HelperWrench.Height - iconH) / 2,
                    iconW,
                    iconH);
                sb.Draw(_cachedWrenchIcon, iconRect, wrenchPressed ? MobileHudTheme.GoldTextActive : WrenchIconColor);
            }
        }

        private void DrawMenuButtons(SpriteBatch sb, Texture2D pixel, SpriteFont font, in MenuLayout layout, float y2x)
        {
            // Compute ONE shared uniform font scale across all 5 labels ("Cửa\nhàng" wraps onto 2 lines without shrinking).
            float sharedScale = 0.42f;
            if (font != null)
            {
                Rectangle sampleRect = layout.GetMenuButton(0);
                float maxSingleW = MathF.Max(8f, sampleRect.Width - 4f);
                float maxSingleH = MathF.Max(8f, sampleRect.Height * 0.28f);
                sharedScale = 0.44f * (sampleRect.Height / 47f);
                sharedScale = Math.Clamp(sharedScale, 0.28f, 0.52f);

                for (int i = 0; i < MenuButtonCount; i++)
                {
                    string lbl = ButtonLabels[i];
                    if (lbl.Contains('\n'))
                    {
                        int nl = lbl.IndexOf('\n');
                        Vector2 s1 = MeasureLabelCached(font, lbl.Substring(0, nl));
                        Vector2 s2 = MeasureLabelCached(font, lbl.Substring(nl + 1));
                        float lineW = MathF.Max(s1.X, s2.X);
                        if (lineW * sharedScale > maxSingleW && lineW > 0f)
                            sharedScale = maxSingleW / lineW;
                    }
                    else
                    {
                        Vector2 s = MeasureLabelCached(font, lbl);
                        if (s.X * sharedScale > maxSingleW && s.X > 0f)
                            sharedScale = maxSingleW / s.X;
                        if (s.Y * sharedScale > maxSingleH && s.Y > 0f)
                            sharedScale = maxSingleH / s.Y;
                    }
                }
            }

            for (int i = 0; i < MenuButtonCount; i++)
            {
                Rectangle rect = layout.GetMenuButton(i);
                bool active = _wasPressed[i]
                    || (i == IndexSettings && SettingsActive)
                    || (i == IndexInventory && InventoryActive);

                Color fill = active ? MenuFillActive : MenuFillNormal;
                Color iconColor = active ? IconColorActive : IconColorGold;
                Color labelColor = active ? LabelColorActive : LabelColorGold;

                // Solid dark rounded fill (~85% alpha), NO bright border.
                if (_cachedMenuFill != null)
                {
                    sb.Draw(_cachedMenuFill, rect, fill);
                }
                else if (pixel != null)
                {
                    sb.Draw(pixel, rect, fill);
                }

                // Keep icon anchored consistently near upper 62% of the button.
                int iconZoneH = Math.Max(14, (int)MathF.Round(rect.Height * 0.62f));
                Texture2D icon = GetMenuIconTexture(i);
                if (icon != null)
                {
                    int iconH = Math.Max(12, (int)MathF.Round(iconZoneH * 0.72f));
                    int iconW = Math.Clamp((int)MathF.Round(iconH * y2x), 12, Math.Max(12, rect.Width - 10));
                    var iconRect = new Rectangle(
                        rect.X + (rect.Width - iconW) / 2,
                        rect.Y + Math.Max(2, (iconZoneH - iconH) / 2 + 1),
                        iconW,
                        iconH);
                    sb.Draw(icon, iconRect, iconColor);
                }

                if (font != null)
                {
                    string label = ButtonLabels[i];
                    float labelZoneTop = rect.Y + iconZoneH - 2f;
                    int nlIdx = label.IndexOf('\n');
                    if (nlIdx >= 0)
                    {
                        // Two-line label rendered at exact same font size ("Cửa" / "hàng").
                        string line1 = label.Substring(0, nlIdx);
                        string line2 = label.Substring(nlIdx + 1);
                        Vector2 s1 = MeasureLabelCached(font, line1) * sharedScale;
                        Vector2 s2 = MeasureLabelCached(font, line2) * sharedScale;
                        float lineStep = MathF.Max(s1.Y * 0.88f, font.LineSpacing * sharedScale * 0.88f);
                        Vector2 p1 = new(rect.X + (rect.Width - s1.X) * 0.5f, labelZoneTop);
                        Vector2 p2 = new(rect.X + (rect.Width - s2.X) * 0.5f, labelZoneTop + lineStep);
                        DrawBoldGoldText(sb, font, line1, p1, sharedScale, labelColor);
                        DrawBoldGoldText(sb, font, line2, p2, sharedScale, labelColor);
                    }
                    else
                    {
                        Vector2 textSize = MeasureLabelCached(font, label) * sharedScale;
                        Vector2 textPos = new(
                            rect.X + (rect.Width - textSize.X) * 0.5f,
                            labelZoneTop);
                        DrawBoldGoldText(sb, font, label, textPos, sharedScale, labelColor);
                    }
                }
            }
        }

        private static void DrawBoldGoldText(SpriteBatch sb, SpriteFont font, string text, Vector2 pos, float scale, Color color)
        {
            sb.DrawString(font, text, pos + new Vector2(1f, 1f), Color.Black * 0.85f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos + new Vector2(0.5f, 0f), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawVerticalToggle(SpriteBatch sb, Texture2D pixel, Rectangle toggle)
        {
            Color trackFill = _topToggleOn ? ToggleTrackOn : ToggleTrackOff;

            // Gold-brown rounded pill track with cream circular knob, no border.
            if (_cachedToggleFill != null)
            {
                sb.Draw(_cachedToggleFill, toggle, trackFill);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, toggle, trackFill);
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
                sb.Draw(_cachedCircleFill, knobRect, ToggleKnob);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, knobRect, ToggleKnob);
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
                _cachedHelperFill != null && !_cachedHelperFill.IsDisposed &&
                _cachedToggleFill != null && !_cachedToggleFill.IsDisposed &&
                _cachedMailIcon != null && !_cachedMailIcon.IsDisposed &&
                _cachedGuildIcon != null && !_cachedGuildIcon.IsDisposed &&
                _cachedShopIcon != null && !_cachedShopIcon.IsDisposed &&
                _cachedSettingsIcon != null && !_cachedSettingsIcon.IsDisposed &&
                _cachedInventoryIcon != null && !_cachedInventoryIcon.IsDisposed &&
                _cachedBatteryIcon != null && !_cachedBatteryIcon.IsDisposed &&
                _cachedChestIcon != null && !_cachedChestIcon.IsDisposed &&
                _cachedCalendarIcon != null && !_cachedCalendarIcon.IsDisposed &&
                _cachedWrenchIcon != null && !_cachedWrenchIcon.IsDisposed &&
                _cachedPlayIcon != null && !_cachedPlayIcon.IsDisposed)
            {
                return;
            }

            _cachedMenuFill?.Dispose();
            _cachedCircleFill?.Dispose();
            _cachedHelperFill?.Dispose();
            _cachedToggleFill?.Dispose();
            _cachedMailIcon?.Dispose();
            _cachedGuildIcon?.Dispose();
            _cachedShopIcon?.Dispose();
            _cachedSettingsIcon?.Dispose();
            _cachedInventoryIcon?.Dispose();
            _cachedBatteryIcon?.Dispose();
            _cachedChestIcon?.Dispose();
            _cachedCalendarIcon?.Dispose();
            _cachedWrenchIcon?.Dispose();
            _cachedPlayIcon?.Dispose();

            _cachedMenuFill = MobileHudTheme.CreateRoundedRectTexture(device, SlotTextureSize, SlotTextureSize, MobileHudTheme.DefaultCornerRadius);
            _cachedCircleFill = CreateCircleFillTexture(device, CircleTextureSize);
            _cachedHelperFill = MobileHudTheme.CreateRoundedRectTexture(device, PillTextureW, PillTextureH, 14f);
            _cachedToggleFill = MobileHudTheme.CreateRoundedRectTexture(device, ToggleTextureW, ToggleTextureH, ToggleTextureW * 0.5f);

            _cachedMailIcon = CreateMailOutlineIconTexture(device, IconTextureSize);
            _cachedGuildIcon = CreateFlagOutlineIconTexture(device, IconTextureSize);
            _cachedShopIcon = CreateCartOutlineIconTexture(device, IconTextureSize);
            _cachedSettingsIcon = CreateSlidersOutlineIconTexture(device, IconTextureSize);
            _cachedInventoryIcon = CreateGridOutlineIconTexture(device, IconTextureSize);
            _cachedBatteryIcon = CreateBatteryIconTexture(device, IconTextureSize);
            _cachedChestIcon = CreateChestIconTexture(device, IconTextureSize);
            _cachedCalendarIcon = CreateCalendarIconTexture(device, IconTextureSize);
            _cachedWrenchIcon = CreateWrenchIconTexture(device, IconTextureSize);
            _cachedPlayIcon = CreatePlayIconTexture(device, IconTextureSize);
            _cachedGraphicsDevice = device;
        }

        private static float SdRoundedBox(float px, float py, float halfW, float halfH, float radius) =>
            MobileHudTheme.SdRoundedBox(px, py, halfW, halfH, radius);

        private static float SdSegment(float px, float py, float ax, float ay, float bx, float by) =>
            MobileHudTheme.SdSegment(px, py, ax, ay, bx, by);

        private static Color AlphaPixel(float alpha) =>
            MobileHudTheme.AlphaPixel(alpha);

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

        private static Texture2D CreatePlayIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.8f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Right-pointing triangle centered visually
                    if (nx < -0.56f || nx > 0.64f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float t = (nx + 0.56f) / 1.20f;
                    float halfH = 0.68f * (1f - t);
                    float dEdge = MathF.Max(MathF.Abs(ny) - halfH, MathF.Max(-0.56f - nx, nx - 0.64f));
                    pixels[y * size + x] = AlphaPixel(0.5f - dEdge * aa);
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

        // Outline icons matching reference HUD: envelope, flag, shopping cart, horizontal sliders, 3x3 grid.
        private static Texture2D CreateMailOutlineIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.75f;
            const float stroke = 0.075f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    float outer = MathF.Abs(SdRoundedBox(nx, ny, 0.74f, 0.52f, 0.10f)) - stroke;
                    float flapL = SdSegment(nx, ny, -0.68f, -0.44f, 0f, 0.08f) - stroke;
                    float flapR = SdSegment(nx, ny, 0.68f, -0.44f, 0f, 0.08f) - stroke;
                    float d = MathF.Min(outer, MathF.Min(flapL, flapR));
                    pixels[y * size + x] = AlphaPixel(0.5f - d * aa);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateFlagOutlineIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.75f;
            const float stroke = 0.075f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    float pole = SdSegment(nx, ny, -0.48f, -0.72f, -0.48f, 0.74f) - stroke;
                    float top = SdSegment(nx, ny, -0.48f, -0.62f, 0.54f, -0.62f) - stroke;
                    float right = SdSegment(nx, ny, 0.54f, -0.62f, 0.24f, -0.18f) - stroke;
                    float right2 = SdSegment(nx, ny, 0.24f, -0.18f, 0.54f, 0.18f) - stroke;
                    float bot = SdSegment(nx, ny, -0.48f, 0.18f, 0.54f, 0.18f) - stroke;
                    float d = MathF.Min(pole, MathF.Min(top, MathF.Min(right, MathF.Min(right2, bot))));
                    pixels[y * size + x] = AlphaPixel(0.5f - d * aa);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateCartOutlineIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.75f;
            const float stroke = 0.075f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    float handle = SdSegment(nx, ny, -0.74f, -0.58f, -0.44f, -0.58f) - stroke;
                    float stem = SdSegment(nx, ny, -0.44f, -0.58f, -0.22f, 0.26f) - stroke;
                    float topBar = SdSegment(nx, ny, -0.36f, -0.32f, 0.68f, -0.32f) - stroke;
                    float rightBar = SdSegment(nx, ny, 0.68f, -0.32f, 0.52f, 0.26f) - stroke;
                    float botBar = SdSegment(nx, ny, -0.22f, 0.26f, 0.52f, 0.26f) - stroke;
                    float w1 = MathF.Abs(MathF.Sqrt((nx + 0.12f) * (nx + 0.12f) + (ny - 0.54f) * (ny - 0.54f)) - 0.13f) - stroke * 0.85f;
                    float w2 = MathF.Abs(MathF.Sqrt((nx - 0.42f) * (nx - 0.42f) + (ny - 0.54f) * (ny - 0.54f)) - 0.13f) - stroke * 0.85f;

                    float d = MathF.Min(handle, MathF.Min(stem, MathF.Min(topBar, MathF.Min(rightBar, MathF.Min(botBar, MathF.Min(w1, w2))))));
                    pixels[y * size + x] = AlphaPixel(0.5f - d * aa);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateSlidersOutlineIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.75f;
            const float stroke = 0.068f;
            const float knobR = 0.145f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Three horizontal tracks with offset hollow knobs
                    float t1 = SdSegment(nx, ny, -0.72f, -0.46f, 0.72f, -0.46f) - stroke;
                    float k1 = MathF.Sqrt((nx - 0.24f) * (nx - 0.24f) + (ny + 0.46f) * (ny + 0.46f)) - knobR;
                    float k1h = MathF.Sqrt((nx - 0.24f) * (nx - 0.24f) + (ny + 0.46f) * (ny + 0.46f)) - (knobR - 0.065f);

                    float t2 = SdSegment(nx, ny, -0.72f, 0.0f, 0.72f, 0.0f) - stroke;
                    float k2 = MathF.Sqrt((nx + 0.28f) * (nx + 0.28f) + ny * ny) - knobR;
                    float k2h = MathF.Sqrt((nx + 0.28f) * (nx + 0.28f) + ny * ny) - (knobR - 0.065f);

                    float t3 = SdSegment(nx, ny, -0.72f, 0.46f, 0.72f, 0.46f) - stroke;
                    float k3 = MathF.Sqrt((nx - 0.08f) * (nx - 0.08f) + (ny - 0.46f) * (ny - 0.46f)) - knobR;
                    float k3h = MathF.Sqrt((nx - 0.08f) * (nx - 0.08f) + (ny - 0.46f) * (ny - 0.46f)) - (knobR - 0.065f);

                    float d = MathF.Min(t1, MathF.Min(t2, t3));
                    float alpha = Math.Clamp(0.5f - d * aa, 0f, 1f);

                    // Erase inside hollow knobs, then draw crisp knob rings
                    float hole = Math.Clamp(0.5f - MathF.Min(k1h, MathF.Min(k2h, k3h)) * aa, 0f, 1f);
                    alpha *= (1f - hole);
                    float ring = Math.Clamp(0.5f - MathF.Min(MathF.Abs(k1) - 0.03f, MathF.Min(MathF.Abs(k2) - 0.03f, MathF.Abs(k3) - 0.03f)) * aa, 0f, 1f);
                    alpha = MathF.Max(alpha, ring);

                    pixels[y * size + x] = AlphaPixel(alpha);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateGridOutlineIconTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.75f;
            const float stroke = 0.055f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // 3x3 rounded outline cells
                    float d = float.MaxValue;
                    for (int row = -1; row <= 1; row++)
                    {
                        float cy = row * 0.50f;
                        for (int col = -1; col <= 1; col++)
                        {
                            float cx = col * 0.50f;
                            float cell = MathF.Abs(SdRoundedBox(nx - cx, ny - cy, 0.17f, 0.17f, 0.05f)) - stroke;
                            d = MathF.Min(d, cell);
                        }
                    }

                    pixels[y * size + x] = AlphaPixel(0.5f - d * aa);
                }
            }

            tex.SetData(pixels);
            return tex;
        }
    }
}
