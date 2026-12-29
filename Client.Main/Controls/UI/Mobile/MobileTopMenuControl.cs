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

        private const int SlotTextureSize = 128;
        private const int CircleTextureSize = 128;
        private const int PillTextureW = 256;
        private const int PillTextureH = 128;
        private const int ToggleTextureW = 64;
        private const int ToggleTextureH = 128;
        private const int IconTextureSize = 128;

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

            // Render in native back-buffer pixels (LinearClamp + mipmaps) so icons and text stay razor-sharp
            // with zero non-integer virtual->actual stretching on iPhone and Android.
            using var scope = new SpriteBatchScope(
                GraphicsManager.Instance.Sprite,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                UiScaler.GetNativeUiTransform(gd));

            SpriteBatch sb = GraphicsManager.Instance.Sprite;
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            SpriteFont font = GraphicsManager.Instance.Font;
            MenuLayout layout = ComputeLayout(UiScaler.VirtualSize);
            float scaleRef = MathF.Max(0.4f, UiScaler.ActualSize.Y / MobileHudMetrics.HudReferenceHeight);

            DrawUtilityCircle(sb, pixel, layout.Battery, _cachedBatteryIcon, BatteryFill, BatteryFillActive, _wasPressed[IndexBattery] || BatterySaverActive);
            DrawUtilityCircle(sb, pixel, layout.Chest, _cachedChestIcon, ChestFill, ChestFillActive, _wasPressed[IndexChest]);
            DrawUtilityCircle(sb, pixel, layout.Calendar, _cachedCalendarIcon, CalendarFill, CalendarFillActive, _wasPressed[IndexCalendar]);

            DrawHelperBox(sb, pixel, font, in layout, scaleRef);

            if (RightMenuVisible)
            {
                DrawMenuButtons(sb, pixel, font, in layout, scaleRef);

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
            Rectangle bounds = UiScaler.ToActual(circle.GetBounds());
            int diameter = Math.Max(12, Math.Min(bounds.Width, bounds.Height));
            var squareBounds = new Rectangle(
                bounds.X + (bounds.Width - diameter) / 2,
                bounds.Y + (bounds.Height - diameter) / 2,
                diameter,
                diameter);
            Color fill = active ? activeFill : normalFill;

            // Semi-transparent colored circle with NO colored border and bold crisp WHITE icon.
            if (_cachedCircleFill != null)
            {
                sb.Draw(_cachedCircleFill, squareBounds, fill);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, squareBounds, fill);
            }

            if (icon != null)
            {
                // Solid glyph fills ~66% of the circular button.
                int iconSize = Math.Max(12, (int)MathF.Round(diameter * 0.66f));
                var iconRect = new Rectangle(
                    squareBounds.X + (squareBounds.Width - iconSize) / 2,
                    squareBounds.Y + (squareBounds.Height - iconSize) / 2,
                    iconSize,
                    iconSize);
                sb.Draw(icon, iconRect, MobileHudTheme.White);
            }
        }

        private void DrawHelperBox(SpriteBatch sb, Texture2D pixel, SpriteFont font, in MenuLayout layout, float scaleRef)
        {
            Rectangle box = UiScaler.ToActual(layout.HelperBox);
            Rectangle helperMain = UiScaler.ToActual(layout.HelperMain);
            Rectangle helperWrench = UiScaler.ToActual(layout.HelperWrench);
            bool mainPressed = _wasPressed[IndexHelper];
            bool wrenchPressed = _wasPressed[IndexHelperSettings];
            Color boxFill = HelperActive ? MobileHudTheme.PanelBgActive : (mainPressed || wrenchPressed ? HelperFillPressed : HelperFillNormal);

            // Soft rounded dark fill with NO bright border.
            if (_cachedHelperFill != null)
            {
                int shadowOff = Math.Max(1, (int)MathF.Round(MobileHudTheme.ShadowOffsetY * scaleRef));
                sb.Draw(_cachedHelperFill, new Rectangle(box.X, box.Y + shadowOff, box.Width, box.Height), MobileHudTheme.PanelShadow);
                sb.Draw(_cachedHelperFill, box, boxFill);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, box, boxFill);
            }

            if (OrnateHudSkin.IsModernEnabled && pixel != null)
            {
                OrnateHudSkin.Preload();
                UiDrawHelper.DrawBorder(sb, box, HelperActive ? MobileHudTheme.StatusGood : OrnateHudSkin.GoldRim * 0.9f, Math.Max(1, (int)MathF.Round(1.5f * scaleRef)));
            }

            // Subtle vertical divider between play/Lv and wrench halves.
            if (pixel != null)
            {
                int divPad = Math.Max(4, (int)MathF.Round(box.Height * 0.22f));
                int divW = Math.Max(1, (int)MathF.Round(1.5f * scaleRef));
                var divRect = new Rectangle(helperWrench.X, box.Y + divPad, divW, Math.Max(2, box.Height - divPad * 2));
                sb.Draw(pixel, divRect, HelperDivider);
            }

            // Gold bold "Helper" label strictly INSIDE the top of helperMain (auto-fit width/height, never overflows).
            float padX = MathF.Max(4f, helperMain.Width * 0.08f);
            float padTop = MathF.Max(3f, helperMain.Height * 0.08f);
            float padBottom = MathF.Max(3f, helperMain.Height * 0.08f);
            float innerW = MathF.Max(12f, helperMain.Width - padX * 2f);
            float innerH = MathF.Max(16f, helperMain.Height - padTop - padBottom);
            float topRowH = innerH * 0.44f;
            float botRowH = innerH * 0.50f;
            float botRowY = helperMain.Y + padTop + innerH - botRowH;

            float hudFontMul = Math.Clamp(Configuration.GameSettingsStore.Current.HudFontSizePercent / 100f, 0.75f, 1.4f);

            if (font != null)
            {
                const string tag = "Helper";
                Vector2 tagRaw = MeasureLabelCached(font, tag);
                float tagScale = MathF.Min((topRowH * hudFontMul) / MathF.Max(tagRaw.Y, 1f), innerW / MathF.Max(tagRaw.X, 1f));
                tagScale = Math.Clamp(tagScale, 0.12f, 1.35f);
                Vector2 tagSize = tagRaw * tagScale;
                Vector2 tagPos = new(
                    MathF.Round(helperMain.X + (helperMain.Width - tagSize.X) * 0.5f),
                    MathF.Round(helperMain.Y + padTop + (topRowH - tagSize.Y) * 0.5f));

                DrawBoldGoldText(sb, font, tag, tagPos, tagScale, HelperTagColor, scaleRef);
            }

            // Bottom row inside helperMain: compact play triangle + auto-fitted "Lv.XX" side-by-side, centered.
            int playSize = Math.Clamp((int)MathF.Round(botRowH * 0.58f), 6, Math.Max(6, (int)MathF.Round(innerW * 0.28f)));
            int gapPlayLv = Math.Max(2, (int)MathF.Round(4f * scaleRef));
            if (font != null)
            {
                Vector2 lvRaw = MeasureLabelCached(font, _helperLevelText);
                float maxLvW = MathF.Max(8f, innerW - (_cachedPlayIcon != null ? playSize + gapPlayLv : 0f));
                float maxLvH = MathF.Max(8f, botRowH * 0.90f);
                float lvScale = MathF.Min(maxLvW / MathF.Max(lvRaw.X, 1f), MathF.Min((maxLvH * hudFontMul) / MathF.Max(lvRaw.Y, 1f), maxLvH / MathF.Max(lvRaw.Y, 1f)));
                lvScale = Math.Clamp(lvScale, 0.10f, 1.25f);
                Vector2 lvSize = lvRaw * lvScale;

                float totalRowW = (_cachedPlayIcon != null ? playSize + gapPlayLv : 0f) + lvSize.X;
                float rowStartX = helperMain.X + (helperMain.Width - totalRowW) * 0.5f;
                float lvX = rowStartX;

                if (_cachedPlayIcon != null)
                {
                    var playRect = new Rectangle(
                        (int)MathF.Round(rowStartX),
                        (int)MathF.Round(botRowY + (botRowH - playSize) * 0.5f),
                        playSize,
                        playSize);
                    Color playColor = HelperActive ? MobileHudTheme.StatusGood : (mainPressed ? MobileHudTheme.White : HelperTextColor);
                    sb.Draw(_cachedPlayIcon, playRect, playColor);
                    lvX = rowStartX + playSize + gapPlayLv;
                }

                Vector2 lvPos = new(
                    MathF.Round(lvX),
                    MathF.Round(botRowY + (botRowH - lvSize.Y) * 0.5f));
                Color lvColor = HelperActive ? MobileHudTheme.GoldTextActive : HelperTextColor;
                sb.DrawString(font, _helperLevelText, lvPos, lvColor, 0f, Vector2.Zero, lvScale, SpriteEffects.None, 0f);
            }
            else if (_cachedPlayIcon != null)
            {
                var playRect = new Rectangle(
                    helperMain.X + (helperMain.Width - playSize) / 2,
                    (int)MathF.Round(botRowY + (botRowH - playSize) * 0.5f),
                    playSize,
                    playSize);
                Color playColor = HelperActive ? MobileHudTheme.StatusGood : (mainPressed ? MobileHudTheme.White : HelperTextColor);
                sb.Draw(_cachedPlayIcon, playRect, playColor);
            }

            // Right half: bold gold wrench icon.
            if (_cachedWrenchIcon != null)
            {
                int iconSize = Math.Clamp((int)MathF.Round(helperWrench.Height * 0.62f), 12, Math.Max(12, helperWrench.Width - 8));
                var iconRect = new Rectangle(
                    helperWrench.X + (helperWrench.Width - iconSize) / 2,
                    helperWrench.Y + (helperWrench.Height - iconSize) / 2,
                    iconSize,
                    iconSize);
                sb.Draw(_cachedWrenchIcon, iconRect, wrenchPressed ? MobileHudTheme.GoldTextActive : WrenchIconColor);
            }
        }

        private void DrawMenuButtons(SpriteBatch sb, Texture2D pixel, SpriteFont font, in MenuLayout layout, float scaleRef)
        {
            Rectangle sampleRect = UiScaler.ToActual(layout.GetMenuButton(0));
            float bottomPad = MathF.Max(2f, sampleRect.Height * 0.04f);
            int iconZoneH = Math.Max(18, (int)MathF.Round(sampleRect.Height * 0.58f));
            float labelZoneH = MathF.Max(14f, sampleRect.Height - iconZoneH - bottomPad);

            float hudFontMul = Math.Clamp(Configuration.GameSettingsStore.Current.HudFontSizePercent / 100f, 0.75f, 1.4f);

            // Compute ONE shared uniform compact font scale across all 5 labels so "Cửa\nhàng"
            // fits comfortably on 2 lines without clipping or crowding the icon.
            float sharedScale = 0.5f;
            float lineStepFactor = 0.88f;
            if (font != null)
            {
                float maxSingleW = MathF.Max(12f, sampleRect.Width - MathF.Max(6f, sampleRect.Width * 0.08f));
                float maxTwoLineH = MathF.Max(12f, labelZoneH * 1.0f);
                sharedScale = MathF.Min(1.45f, ((sampleRect.Height * 0.18f) * hudFontMul) / MathF.Max(font.LineSpacing, 1f));

                for (int i = 0; i < MenuButtonCount; i++)
                {
                    string lbl = ButtonLabels[i];
                    int nl = lbl.IndexOf('\n');
                    if (nl >= 0)
                    {
                        Vector2 s1 = MeasureLabelCached(font, lbl.Substring(0, nl));
                        Vector2 s2 = MeasureLabelCached(font, lbl.Substring(nl + 1));
                        float lineW = MathF.Max(s1.X, s2.X);
                        float totalH = MathF.Max(s1.Y, s2.Y) + font.LineSpacing * lineStepFactor;
                        if (lineW > 0f)
                            sharedScale = MathF.Min(sharedScale, maxSingleW / lineW);
                        if (totalH > 0f)
                            sharedScale = MathF.Min(sharedScale, maxTwoLineH / totalH);
                    }
                    else
                    {
                        Vector2 s = MeasureLabelCached(font, lbl);
                        if (s.X > 0f)
                            sharedScale = MathF.Min(sharedScale, maxSingleW / s.X);
                        if (s.Y > 0f)
                            sharedScale = MathF.Min(sharedScale, labelZoneH / s.Y);
                    }
                }

                sharedScale = MathF.Max(0.20f, sharedScale);
            }

            for (int i = 0; i < MenuButtonCount; i++)
            {
                Rectangle rect = UiScaler.ToActual(layout.GetMenuButton(i));
                bool active = _wasPressed[i]
                    || (i == IndexSettings && SettingsActive)
                    || (i == IndexInventory && InventoryActive);

                Color fill = active ? MenuFillActive : MenuFillNormal;
                Color iconColor = active ? IconColorActive : IconColorGold;
                Color labelColor = active ? LabelColorActive : LabelColorGold;

                bool modern = OrnateHudSkin.IsModernEnabled;
                if (modern)
                {
                    OrnateHudSkin.Preload();
                    OrnateHudSkin.DrawOrnateButton(sb, rect, active, primary: i == IndexInventory && active);
                }
                else if (_cachedMenuFill != null)
                {
                    sb.Draw(_cachedMenuFill, rect, fill);
                }
                else if (pixel != null)
                {
                    sb.Draw(pixel, rect, fill);
                }

                // Bold solid icon occupying ~62% of the button width/upper zone.
                Texture2D icon = GetMenuIconTexture(i);
                if (icon != null)
                {
                    int btnMin = Math.Min(rect.Width, rect.Height);
                    int iconSize = Math.Clamp((int)MathF.Round(btnMin * 0.62f), 14, Math.Max(14, rect.Width - 6));
                    int topZone = Math.Max(iconSize, (int)MathF.Round(rect.Height * 0.59f));
                    var iconRect = new Rectangle(
                        rect.X + (rect.Width - iconSize) / 2,
                        rect.Y + Math.Max(1, (topZone - iconSize) / 2 + (int)MathF.Round(1f * scaleRef)),
                        iconSize,
                        iconSize);
                    sb.Draw(icon, iconRect, iconColor);
                }

                if (font != null)
                {
                    string label = ButtonLabels[i];
                    float localZoneTop = rect.Y + rect.Height * 0.58f;
                    float localZoneH = MathF.Max(10f, rect.Bottom - bottomPad - localZoneTop);
                    int nlIdx = label.IndexOf('\n');
                    if (nlIdx >= 0)
                    {
                        // Two-line label rendered at exact same font size ("Cửa" / "hàng"), centered cleanly.
                        string line1 = label.Substring(0, nlIdx);
                        string line2 = label.Substring(nlIdx + 1);
                        Vector2 s1 = MeasureLabelCached(font, line1) * sharedScale;
                        Vector2 s2 = MeasureLabelCached(font, line2) * sharedScale;
                        float lineStep = font.LineSpacing * sharedScale * lineStepFactor;
                        float totalH = lineStep + MathF.Max(s1.Y, s2.Y);
                        float y1 = MathF.Round(localZoneTop + (localZoneH - totalH) * 0.5f);
                        Vector2 p1 = new(MathF.Round(rect.X + (rect.Width - s1.X) * 0.5f), y1);
                        Vector2 p2 = new(MathF.Round(rect.X + (rect.Width - s2.X) * 0.5f), MathF.Round(y1 + lineStep));
                        DrawBoldGoldText(sb, font, line1, p1, sharedScale, labelColor, scaleRef);
                        DrawBoldGoldText(sb, font, line2, p2, sharedScale, labelColor, scaleRef);
                    }
                    else
                    {
                        Vector2 textSize = MeasureLabelCached(font, label) * sharedScale;
                        Vector2 textPos = new(
                            MathF.Round(rect.X + (rect.Width - textSize.X) * 0.5f),
                            MathF.Round(localZoneTop + (localZoneH - textSize.Y) * 0.5f));
                        DrawBoldGoldText(sb, font, label, textPos, sharedScale, labelColor, scaleRef);
                    }
                }
            }
        }

        private static void DrawBoldGoldText(SpriteBatch sb, SpriteFont font, string text, Vector2 pos, float scale, Color color, float scaleRef)
        {
            float shadowOff = MathF.Max(1f, MathF.Round(1.2f * scaleRef));
            float boldOff = MathF.Max(0.55f, 0.7f * scaleRef);
            sb.DrawString(font, text, pos + new Vector2(shadowOff, shadowOff), Color.Black * 0.88f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos + new Vector2(boldOff, 0f), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawVerticalToggle(SpriteBatch sb, Texture2D pixel, Rectangle toggleVirt)
        {
            Rectangle toggle = UiScaler.ToActual(toggleVirt);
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
            int pad = Math.Max(2, (int)MathF.Round(toggle.Width * 0.14f));
            int knobSize = Math.Clamp(toggle.Width - pad * 2, 8, Math.Max(8, toggle.Height / 2 - pad));
            int knobX = toggle.X + (toggle.Width - knobSize) / 2;
            int knobY = _topToggleOn
                ? toggle.Y + pad
                : toggle.Bottom - pad - knobSize;
            var knobRect = new Rectangle(knobX, knobY, knobSize, knobSize);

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

            _cachedMenuFill = MobileHudTheme.CreateRoundedRectTexture(device, SlotTextureSize, SlotTextureSize, 18f);
            _cachedCircleFill = CreateCircleFillTexture(device, CircleTextureSize);
            _cachedHelperFill = MobileHudTheme.CreateRoundedRectTexture(device, PillTextureW, PillTextureH, 21f);
            _cachedToggleFill = MobileHudTheme.CreateRoundedRectTexture(device, ToggleTextureW, ToggleTextureH, ToggleTextureW * 0.5f);

            _cachedMailIcon = CreateMailSolidIconTexture(device, IconTextureSize);
            _cachedGuildIcon = CreateFlagSolidIconTexture(device, IconTextureSize);
            _cachedShopIcon = CreateCartSolidIconTexture(device, IconTextureSize);
            _cachedSettingsIcon = CreateSlidersSolidIconTexture(device, IconTextureSize);
            _cachedInventoryIcon = CreateGridSolidIconTexture(device, IconTextureSize);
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
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float radius = half - 1.25f;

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

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreatePlayIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.8f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Bold right-pointing triangle centered visually.
                    if (nx < -0.62f || nx > 0.72f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float t = (nx + 0.62f) / 1.34f;
                    float halfH = 0.76f * (1f - t);
                    float dEdge = MathF.Max(MathF.Abs(ny) - halfH, MathF.Max(-0.62f - nx, nx - 0.72f));
                    pixels[y * size + x] = AlphaPixel(0.5f - dEdge * aa);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateBatteryIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.75f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Bold vertical battery body + positive terminal cap.
                    float bodyOuter = SdRoundedBox(nx, ny - 0.08f, 0.52f, 0.68f, 0.12f);
                    float bodyInner = SdRoundedBox(nx, ny - 0.08f, 0.35f, 0.51f, 0.05f);
                    float outline = Math.Clamp(0.5f - MathF.Max(bodyOuter, -bodyInner) * aa, 0f, 1f);

                    float cap = SdRoundedBox(nx, ny + 0.68f, 0.24f, 0.12f, 0.05f);
                    float capAlpha = Math.Clamp(0.5f - cap * aa, 0f, 1f);

                    // Three thick solid charge bars inside.
                    float bar1 = SdRoundedBox(nx, ny - 0.36f, 0.26f, 0.115f, 0.03f);
                    float bar2 = SdRoundedBox(nx, ny - 0.08f, 0.26f, 0.115f, 0.03f);
                    float bar3 = SdRoundedBox(nx, ny + 0.20f, 0.26f, 0.115f, 0.03f);
                    float bars = Math.Clamp(0.5f - MathF.Min(bar1, MathF.Min(bar2, bar3)) * aa, 0f, 1f);

                    pixels[y * size + x] = AlphaPixel(MathF.Max(outline, MathF.Max(capAlpha, bars)));
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateChestIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.75f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Bold solid treasure chest: rounded domed lid + rectangular base.
                    float baseBox = SdRoundedBox(nx, ny - 0.24f, 0.78f, 0.40f, 0.09f);
                    float lidBox = SdRoundedBox(nx, ny + 0.28f, 0.78f, 0.30f, 0.25f);
                    float chestAlpha = Math.Clamp(0.5f - MathF.Min(baseBox, lidBox) * aa, 0f, 1f);

                    // Crisp horizontal lid seam cutout.
                    float seam = SdRoundedBox(nx, ny + 0.04f, 0.80f, 0.065f, 0.01f);
                    float seamCut = Math.Clamp(0.5f - seam * aa, 0f, 1f);

                    // Side strap cutouts for silhouette depth.
                    float strapL = SdRoundedBox(nx + 0.46f, ny - 0.02f, 0.055f, 0.60f, 0.01f);
                    float strapR = SdRoundedBox(nx - 0.46f, ny - 0.02f, 0.055f, 0.60f, 0.01f);
                    float strapCut = Math.Clamp(0.5f - MathF.Min(strapL, strapR) * aa, 0f, 1f) * 0.65f;

                    // Bold center clasp lock raised over the seam.
                    float clasp = SdRoundedBox(nx, ny - 0.01f, 0.17f, 0.20f, 0.05f);
                    float claspAlpha = Math.Clamp(0.5f - clasp * aa, 0f, 1f);
                    float keyhole = SdRoundedBox(nx, ny - 0.01f, 0.055f, 0.08f, 0.025f);
                    float keyCut = Math.Clamp(0.5f - keyhole * aa, 0f, 1f);

                    float alpha = chestAlpha * (1f - MathF.Max(seamCut * 0.96f, strapCut));
                    alpha = MathF.Max(alpha, claspAlpha);
                    alpha *= (1f - keyCut * 0.94f);

                    pixels[y * size + x] = AlphaPixel(alpha);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateCalendarIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.75f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Bold solid calendar card with thick header bar.
                    float cardOuter = SdRoundedBox(nx, ny - 0.08f, 0.74f, 0.64f, 0.11f);
                    float cardAlpha = Math.Clamp(0.5f - cardOuter * aa, 0f, 1f);

                    // Hollow interior below thick header bar.
                    float innerCutBox = SdRoundedBox(nx, ny - 0.24f, 0.56f, 0.36f, 0.045f);
                    float innerCut = Math.Clamp(0.5f - innerCutBox * aa, 0f, 1f);

                    // Bold top binding rings.
                    float ringL = SdRoundedBox(nx + 0.36f, ny + 0.62f, 0.095f, 0.18f, 0.06f);
                    float ringR = SdRoundedBox(nx - 0.36f, ny + 0.62f, 0.095f, 0.18f, 0.06f);
                    float rings = Math.Clamp(0.5f - MathF.Min(ringL, ringR) * aa, 0f, 1f);

                    // 3x2 bold solid day blocks inside the grid.
                    float d = float.MaxValue;
                    for (int row = 0; row < 2; row++)
                    {
                        float cy = row == 0 ? 0.08f : 0.38f;
                        for (int col = -1; col <= 1; col++)
                        {
                            float cx = col * 0.32f;
                            d = MathF.Min(d, SdRoundedBox(nx - cx, ny - cy, 0.105f, 0.095f, 0.025f));
                        }
                    }
                    float dots = Math.Clamp(0.5f - d * aa, 0f, 1f);

                    float alpha = MathF.Max(cardAlpha * (1f - innerCut * 0.94f), MathF.Max(rings, dots));
                    pixels[y * size + x] = AlphaPixel(alpha);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateWrenchIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.75f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Bold diagonal handle running from bottom-left to top-right.
                    float handle = SdSegment(nx, ny, -0.64f, 0.64f, 0.28f, -0.28f) - 0.155f;

                    // Bold open jaw head at top-right.
                    float headDist = MathF.Sqrt((nx - 0.38f) * (nx - 0.38f) + (ny + 0.38f) * (ny + 0.38f)) - 0.34f;
                    float rx = (nx - 0.47f) * 0.7071f - (ny + 0.47f) * 0.7071f;
                    float ry = (nx - 0.47f) * 0.7071f + (ny + 0.47f) * 0.7071f;
                    float notch = SdRoundedBox(rx, ry, 0.135f, 0.29f, 0.03f);

                    // Rounded butt cap at bottom-left.
                    float tail = MathF.Sqrt((nx + 0.64f) * (nx + 0.64f) + (ny - 0.64f) * (ny - 0.64f)) - 0.175f;

                    float bodyAlpha = Math.Clamp(0.5f - MathF.Min(handle, MathF.Min(headDist, tail)) * aa, 0f, 1f);
                    float notchCut = Math.Clamp(0.5f - notch * aa, 0f, 1f);

                    pixels[y * size + x] = AlphaPixel(bodyAlpha * (1f - notchCut * 0.97f));
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        // Bold solid-filled menu icons (128x128 mipmapped): envelope, guild flag, shopping cart, sliders, 3x3 bag grid.
        private static Texture2D CreateMailSolidIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.8f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Solid filled rounded envelope occupying ~84% width x ~60% height.
                    float body = SdRoundedBox(nx, ny, 0.84f, 0.60f, 0.10f);
                    float bodyAlpha = Math.Clamp(0.5f - body * aa, 0f, 1f);

                    // Crisp carved V-flap groove across the top half.
                    float flapL = SdSegment(nx, ny, -0.82f, -0.44f, 0f, 0.12f) - 0.072f;
                    float flapR = SdSegment(nx, ny, 0.82f, -0.44f, 0f, 0.12f) - 0.072f;
                    float cut = Math.Clamp(0.5f - MathF.Min(flapL, flapR) * aa, 0f, 1f);

                    // Subtle lower side fold creases for classic solid mail silhouette.
                    float foldL = SdSegment(nx, ny, -0.78f, 0.50f, -0.26f, 0.06f) - 0.036f;
                    float foldR = SdSegment(nx, ny, 0.78f, 0.50f, 0.26f, 0.06f) - 0.036f;
                    float foldCut = Math.Clamp(0.5f - MathF.Min(foldL, foldR) * aa, 0f, 1f) * 0.78f;

                    pixels[y * size + x] = AlphaPixel(bodyAlpha * (1f - MathF.Max(cut, foldCut)));
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateFlagSolidIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.8f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Bold solid vertical flagpole + top finial + small foot base.
                    float pole = SdRoundedBox(nx + 0.56f, ny + 0.02f, 0.095f, 0.78f, 0.04f);
                    float finial = MathF.Sqrt((nx + 0.56f) * (nx + 0.56f) + (ny + 0.78f) * (ny + 0.78f)) - 0.13f;
                    float foot = SdRoundedBox(nx + 0.56f, ny - 0.76f, 0.22f, 0.08f, 0.04f);

                    // Solid filled swallowtail guild banner.
                    float bannerBox = SdRoundedBox(nx - 0.14f, ny + 0.26f, 0.58f, 0.44f, 0.06f);
                    float notchDepth = Math.Clamp(1f - MathF.Abs(ny + 0.26f) / 0.44f, 0f, 1f) * 0.34f;
                    float notchCut = Math.Clamp((nx - (0.72f - notchDepth)) * aa + 0.5f, 0f, 1f);
                    float bannerAlpha = Math.Clamp(0.5f - bannerBox * aa, 0f, 1f) * (1f - notchCut);

                    // Small crisp vertical gap separating pole and banner for bold icon legibility.
                    float gap = SdRoundedBox(nx + 0.40f, ny + 0.26f, 0.055f, 0.50f, 0.01f);
                    float gapCut = Math.Clamp(0.5f - gap * aa, 0f, 1f);
                    bannerAlpha *= (1f - gapCut);

                    float poleAlpha = Math.Clamp(0.5f - MathF.Min(pole, MathF.Min(finial, foot)) * aa, 0f, 1f);
                    pixels[y * size + x] = AlphaPixel(MathF.Max(poleAlpha, bannerAlpha));
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateCartSolidIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.8f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Thick handle + angled stem + bottom axle bar.
                    float handle = SdSegment(nx, ny, -0.82f, -0.60f, -0.46f, -0.60f) - 0.095f;
                    float stem = SdSegment(nx, ny, -0.46f, -0.60f, -0.22f, 0.30f) - 0.090f;
                    float axle = SdSegment(nx, ny, -0.22f, 0.30f, 0.62f, 0.30f) - 0.085f;
                    float frameAlpha = Math.Clamp(0.5f - MathF.Min(handle, MathF.Min(stem, axle)) * aa, 0f, 1f);

                    // Solid filled trapezoid shopping basket.
                    float topY = -0.38f;
                    float botY = 0.20f;
                    float t = Math.Clamp((ny - topY) / (botY - topY), 0f, 1f);
                    float leftX = MathHelper.Lerp(-0.42f, -0.24f, t);
                    float rightX = MathHelper.Lerp(0.82f, 0.64f, t);
                    float basketDx = MathF.Max(leftX - nx, nx - rightX);
                    float basketDy = MathF.Max(topY - ny, ny - botY);
                    float basketDist = MathF.Max(basketDx, basketDy);
                    float basketAlpha = Math.Clamp(0.5f - basketDist * aa, 0f, 1f);

                    // Two bold solid wheels with tiny inner hub cutout.
                    float w1 = MathF.Sqrt((nx + 0.14f) * (nx + 0.14f) + (ny - 0.60f) * (ny - 0.60f));
                    float w2 = MathF.Sqrt((nx - 0.50f) * (nx - 0.50f) + (ny - 0.60f) * (ny - 0.60f));
                    float wOuter = MathF.Min(w1, w2) - 0.185f;
                    float wInner = MathF.Min(w1, w2) - 0.065f;
                    float wheelsAlpha = Math.Clamp(0.5f - wOuter * aa, 0f, 1f) * (1f - Math.Clamp(0.5f - wInner * aa, 0f, 1f) * 0.85f);

                    pixels[y * size + x] = AlphaPixel(MathF.Max(frameAlpha, MathF.Max(basketAlpha, wheelsAlpha)));
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateSlidersSolidIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.8f;
            const float barHalf = 0.095f;
            const float knobR = 0.215f;
            const float cutR = 0.29f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Three thick horizontal slider tracks with large solid filled knobs.
                    float t1 = SdSegment(nx, ny, -0.82f, -0.52f, 0.82f, -0.52f) - barHalf;
                    float t2 = SdSegment(nx, ny, -0.82f, 0.0f, 0.82f, 0.0f) - barHalf;
                    float t3 = SdSegment(nx, ny, -0.82f, 0.52f, 0.82f, 0.52f) - barHalf;
                    float barsAlpha = Math.Clamp(0.5f - MathF.Min(t1, MathF.Min(t2, t3)) * aa, 0f, 1f);

                    float d1 = MathF.Sqrt((nx - 0.30f) * (nx - 0.30f) + (ny + 0.52f) * (ny + 0.52f));
                    float d2 = MathF.Sqrt((nx + 0.32f) * (nx + 0.32f) + ny * ny);
                    float d3 = MathF.Sqrt((nx - 0.12f) * (nx - 0.12f) + (ny - 0.52f) * (ny - 0.52f));
                    float knobMin = MathF.Min(d1, MathF.Min(d2, d3));

                    float cutout = Math.Clamp(0.5f - (knobMin - cutR) * aa, 0f, 1f);
                    float knobsAlpha = Math.Clamp(0.5f - (knobMin - knobR) * aa, 0f, 1f);

                    float alpha = MathF.Max(barsAlpha * (1f - cutout), knobsAlpha);
                    pixels[y * size + x] = AlphaPixel(alpha);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateGridSolidIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.8f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // 3x2 bold solid filled rounded squares (6 squares total).
                    float d = float.MaxValue;
                    for (int row = 0; row < 2; row++)
                    {
                        float cy = row == 0 ? -0.34f : 0.34f;
                        for (int col = -1; col <= 1; col++)
                        {
                            float cx = col * 0.60f;
                            float cell = SdRoundedBox(nx - cx, ny - cy, 0.225f, 0.225f, 0.055f);
                            d = MathF.Min(d, cell);
                        }
                    }

                    pixels[y * size + x] = AlphaPixel(0.5f - d * aa);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }
    }
}
