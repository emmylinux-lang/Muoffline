using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Helpers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Mobile top-right quick menu bar placed immediately to the left of the docked minimap:
    /// Mail, Guild, Shop, Settings, and Inventory.
    /// Positions itself dynamically to guarantee it never overlaps the top-left PlayerStatusHudControl.
    /// </summary>
    public sealed class MobileTopMenuControl : GameControl
    {
        private const int ButtonCount = 5;
        private const int DefaultButtonWidth = 54;
        private const int DefaultButtonHeight = 52;
        private const int MinButtonWidth = 34;
        private const int MinButtonHeight = 38;
        private const int DefaultButtonGap = 6;
        private const int GapToMiniMap = 10;
        private const int GapFromHpHud = 8;
        private const int TopMargin = MiniMapControl.MOBILE_MARGIN_TOP;
        private const int SlotTextureSize = 48;
        private const int IconTextureSize = 64;

        private const int IndexMail = 0;
        private const int IndexGuild = 1;
        private const int IndexShop = 2;
        private const int IndexSettings = 3;
        private const int IndexInventory = 4;

        private static readonly string[] ButtonLabels =
        {
            "Thư",
            "Guild",
            "Cửa hàng",
            "Cài đặt",
            "Túi"
        };

        // Precomputed theme colors matching MobileHudControl & PlayerStatusHudControl.
        private static readonly Color BtnFillNormal = Color.FromNonPremultiplied(20, 24, 34, 205);
        private static readonly Color BtnFillActive = Color.FromNonPremultiplied(212, 175, 85, 225);
        private static readonly Color BtnBorderGold = Color.FromNonPremultiplied(212, 175, 85, 225);
        private static readonly Color BtnBorderDim = Color.FromNonPremultiplied(145, 130, 96, 185);
        private static readonly Color IconColorReady = Color.FromNonPremultiplied(245, 238, 220, 245);
        private static readonly Color IconColorPlaceholder = Color.FromNonPremultiplied(198, 198, 208, 210);
        private static readonly Color IconColorActive = Color.FromNonPremultiplied(255, 255, 255, 255);
        private static readonly Color LabelColorReady = Color.FromNonPremultiplied(250, 240, 210, 250);
        private static readonly Color LabelColorPlaceholder = Color.FromNonPremultiplied(215, 215, 222, 235);
        private static readonly Color LabelColorActive = Color.FromNonPremultiplied(255, 255, 255, 255);

        private static Texture2D _cachedSlotFill;
        private static Texture2D _cachedSlotBorder;
        private static Texture2D _cachedMailIcon;
        private static Texture2D _cachedGuildIcon;
        private static Texture2D _cachedShopIcon;
        private static Texture2D _cachedSettingsIcon;
        private static Texture2D _cachedInventoryIcon;
        private static GraphicsDevice _cachedGraphicsDevice;

        private readonly bool[] _wasPressed = new bool[ButtonCount];

        public event Action MailPressed;
        public event Action GuildPressed;
        public event Action ShopPressed;
        public event Action SettingsPressed;
        public event Action InventoryPressed;

        public bool SettingsActive { get; set; }
        public bool InventoryActive { get; set; }

        public MobileTopMenuControl()
        {
            Interactive = true;
            Visible = VirtualJoystickControl.IsSupportedPlatform;
        }

        private readonly struct MenuLayout
        {
            public readonly Rectangle Button0;
            public readonly Rectangle Button1;
            public readonly Rectangle Button2;
            public readonly Rectangle Button3;
            public readonly Rectangle Button4;

            public MenuLayout(Rectangle b0, Rectangle b1, Rectangle b2, Rectangle b3, Rectangle b4)
            {
                Button0 = b0;
                Button1 = b1;
                Button2 = b2;
                Button3 = b3;
                Button4 = b4;
            }

            public Rectangle GetButton(int index)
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
            Rectangle miniMapBounds = MiniMapControl.ComputeMobileDockedBounds(virtualSize);
            Rectangle statusBounds = PlayerStatusHudControl.ComputeMobileBounds(virtualSize);

            int rightLimit = miniMapBounds.X - GapToMiniMap;
            int leftLimit = statusBounds.Right + GapFromHpHud;
            int availWidth = Math.Max(0, rightLimit - leftLimit);

            float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);
            int gap = Math.Max(3, (int)MathF.Round(DefaultButtonGap * y2x));
            int btnH = Math.Clamp((int)MathF.Round(viewSize.Y * 0.072f), MinButtonHeight, DefaultButtonHeight);
            int btnW = Math.Clamp((int)MathF.Round(DefaultButtonWidth * y2x * (btnH / (float)DefaultButtonHeight)), MinButtonWidth, DefaultButtonWidth + 8);
            int requiredWidth = ButtonCount * btnW + (ButtonCount - 1) * gap;

            if (availWidth < requiredWidth && availWidth > 0)
            {
                gap = Math.Max(2, availWidth / 40);
                btnW = Math.Clamp((availWidth - (ButtonCount - 1) * gap) / ButtonCount, 28, btnW);
                btnH = Math.Clamp((int)MathF.Round(btnW * 0.96f / y2x), MinButtonHeight, DefaultButtonHeight);
                requiredWidth = ButtonCount * btnW + (ButtonCount - 1) * gap;
            }

            int startX = Math.Max(leftLimit, rightLimit - requiredWidth);
            int y = miniMapBounds.Y;

            int step = btnW + gap;
            return new MenuLayout(
                new Rectangle(startX + step * 0, y, btnW, btnH),
                new Rectangle(startX + step * 1, y, btnW, btnH),
                new Rectangle(startX + step * 2, y, btnW, btnH),
                new Rectangle(startX + step * 3, y, btnW, btnH),
                new Rectangle(startX + step * 4, y, btnW, btnH));
        }

        /// <summary>
        /// Returns true if the raw screen coordinate lands on any button in this top menu row.
        /// </summary>
        public bool ShouldConsumeScreenPoint(Vector2 screenPoint)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return false;

            Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
            int px = (int)MathF.Round(vPos.X);
            int py = (int)MathF.Round(vPos.Y);

            MenuLayout layout = ComputeLayout(UiScaler.VirtualSize);
            for (int i = 0; i < ButtonCount; i++)
            {
                if (layout.GetButton(i).Contains(px, py))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Optional guard returning true when a modal window should block top menu buttons.
        /// </summary>
        public Func<bool> InputBlocked { get; set; }

        public override void Update(GameTime gameTime)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Update(gameTime);

            if (TextFieldControl.ShouldBlockGameTouch || InputBlocked?.Invoke() == true)
            {
                for (int i = 0; i < ButtonCount; i++)
                    _wasPressed[i] = false;
                return;
            }

            MenuLayout layout = ComputeLayout(UiScaler.VirtualSize);
            Span<bool> hitNow = stackalloc bool[ButtonCount];

            TouchCollection touches = TouchPanel.GetState();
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

            for (int i = 0; i < ButtonCount; i++)
            {
                if (hitNow[i] && !_wasPressed[i])
                {
                    _wasPressed[i] = true;
                    InvokeButton(i);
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
            for (int i = 0; i < ButtonCount; i++)
            {
                if (layout.GetButton(i).Contains(px, py))
                    hitNow[i] = true;
            }
        }

        private void InvokeButton(int index)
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

            for (int i = 0; i < ButtonCount; i++)
            {
                Rectangle rect = layout.GetButton(i);
                bool hasWindow = i == IndexSettings || i == IndexInventory;
                bool active = _wasPressed[i]
                    || (i == IndexSettings && SettingsActive)
                    || (i == IndexInventory && InventoryActive);

                Color fill = active ? BtnFillActive : BtnFillNormal;
                Color border = active || hasWindow ? BtnBorderGold : BtnBorderDim;
                Color iconColor = active
                    ? IconColorActive
                    : (hasWindow ? IconColorReady : IconColorPlaceholder);
                Color labelColor = active
                    ? LabelColorActive
                    : (hasWindow ? LabelColorReady : LabelColorPlaceholder);

                if (_cachedSlotFill != null && _cachedSlotBorder != null)
                {
                    sb.Draw(_cachedSlotFill, rect, fill);
                    sb.Draw(_cachedSlotBorder, rect, border);
                }
                else if (pixel != null)
                {
                    sb.Draw(pixel, rect, fill);
                    UiDrawHelper.DrawBorder(sb, rect, border, 1);
                }

                // Reserve the bottom ~34% for the Vietnamese label under the icon.
                int labelZoneH = Math.Max(12, (int)MathF.Round(rect.Height * 0.34f));
                int iconZoneH = Math.Max(14, rect.Height - labelZoneH - 2);

                Texture2D icon = GetIconTexture(i);
                if (icon != null)
                {
                    float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);
                    int iconH = Math.Max(12, (int)MathF.Round(iconZoneH * 0.78f));
                    int iconW = Math.Clamp((int)MathF.Round(iconH * y2x), 12, rect.Width - 10);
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
                    float maxTextW = MathF.Max(8f, rect.Width - 6f);
                    float maxTextH = MathF.Max(8f, labelZoneH - 2f);
                    float textScale = 0.42f;
                    Vector2 textSize = font.MeasureString(label) * textScale;
                    if (textSize.X > maxTextW && textSize.X > 0f)
                    {
                        textScale *= maxTextW / textSize.X;
                        textSize = font.MeasureString(label) * textScale;
                    }
                    if (textSize.Y > maxTextH && textSize.Y > 0f)
                    {
                        textScale *= maxTextH / textSize.Y;
                        textSize = font.MeasureString(label) * textScale;
                    }

                    Vector2 textPos = new(
                        rect.X + (rect.Width - textSize.X) * 0.5f,
                        rect.Bottom - labelZoneH + (labelZoneH - textSize.Y) * 0.5f - 1f);

                    sb.DrawString(font, label, textPos + new Vector2(1f, 1f), Color.Black * 0.9f, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
                    sb.DrawString(font, label, textPos, labelColor, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
                }
            }
        }

        private static Texture2D GetIconTexture(int index)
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
                _cachedSlotFill != null && !_cachedSlotFill.IsDisposed &&
                _cachedSlotBorder != null && !_cachedSlotBorder.IsDisposed &&
                _cachedMailIcon != null && !_cachedMailIcon.IsDisposed &&
                _cachedGuildIcon != null && !_cachedGuildIcon.IsDisposed &&
                _cachedShopIcon != null && !_cachedShopIcon.IsDisposed &&
                _cachedSettingsIcon != null && !_cachedSettingsIcon.IsDisposed &&
                _cachedInventoryIcon != null && !_cachedInventoryIcon.IsDisposed)
            {
                return;
            }

            _cachedSlotFill?.Dispose();
            _cachedSlotBorder?.Dispose();
            _cachedMailIcon?.Dispose();
            _cachedGuildIcon?.Dispose();
            _cachedShopIcon?.Dispose();
            _cachedSettingsIcon?.Dispose();
            _cachedInventoryIcon?.Dispose();

            _cachedSlotFill = CreateRoundedRectFillTexture(device, SlotTextureSize, 8f);
            _cachedSlotBorder = CreateRoundedRectBorderTexture(device, SlotTextureSize, 8f, 1.8f);
            _cachedMailIcon = CreateMailIconTexture(device, IconTextureSize);
            _cachedGuildIcon = CreateGuildShieldIconTexture(device, IconTextureSize);
            _cachedShopIcon = CreateShopIconTexture(device, IconTextureSize);
            _cachedSettingsIcon = CreateGearIconTexture(device, IconTextureSize);
            _cachedInventoryIcon = CreateBagIconTexture(device, IconTextureSize);
            _cachedGraphicsDevice = device;
        }

        private static float SdRoundedBox(float px, float py, float halfW, float halfH, float radius)
        {
            float dx = MathF.Max(MathF.Abs(px) - (halfW - radius), 0f);
            float dy = MathF.Max(MathF.Abs(py) - (halfH - radius), 0f);
            float ox = MathF.Min(MathF.Max(MathF.Abs(px) - (halfW - radius), MathF.Abs(py) - (halfH - radius)), 0f);
            return MathF.Sqrt(dx * dx + dy * dy) + ox - radius;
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

        private static Texture2D CreateRoundedRectFillTexture(GraphicsDevice device, int size, float radius)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = SdRoundedBox(x - half, y - half, half - 0.5f, half - 0.5f, radius);
                    pixels[y * size + x] = AlphaPixel(0.5f - d);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreateRoundedRectBorderTexture(GraphicsDevice device, int size, float radius, float thickness)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dOuter = SdRoundedBox(x - half, y - half, half - 0.5f, half - 0.5f, radius);
                    float outerAlpha = Math.Clamp(0.5f - dOuter, 0f, 1f);
                    float innerAlpha = Math.Clamp(dOuter + thickness + 0.5f, 0f, 1f);
                    pixels[y * size + x] = AlphaPixel(outerAlpha * innerAlpha);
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

                    // Door cutout at bottom-center + stripe slits in awning.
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
