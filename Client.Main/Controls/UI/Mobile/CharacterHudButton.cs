using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Helpers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Mobile "Nhân vật" button placed immediately to the right of PlayerStatusHudControl.
    /// Opens CharacterInfoWindowControl for spending stat points and accessing skills.
    /// </summary>
    public sealed class CharacterHudButton : GameControl
    {
        private const string ButtonLabel = "Nhân vật";
        private const int DefaultButtonWidth = 62;
        private const int DefaultButtonHeight = 52;
        private const int MinButtonWidth = 42;
        private const int MinButtonHeight = 38;
        private const int GapFromHpHud = 6;
        private const int SlotTextureSize = 48;
        private const int IconTextureSize = 64;
        private const int MouseFallbackTouchId = int.MinValue;

        // Theme colors matching MobileTopMenuControl & PlayerStatusHudControl.
        private static readonly Color BtnFillNormal = Color.FromNonPremultiplied(20, 24, 34, 205);
        private static readonly Color BtnFillActive = Color.FromNonPremultiplied(212, 175, 85, 225);
        private static readonly Color BtnBorderGold = Color.FromNonPremultiplied(212, 175, 85, 225);
        private static readonly Color IconColorReady = Color.FromNonPremultiplied(245, 238, 220, 245);
        private static readonly Color IconColorActive = Color.FromNonPremultiplied(255, 255, 255, 255);
        private static readonly Color LabelColorReady = Color.FromNonPremultiplied(250, 240, 210, 250);
        private static readonly Color LabelColorActive = Color.FromNonPremultiplied(255, 255, 255, 255);
        private static readonly Color BadgeColor = Color.FromNonPremultiplied(255, 168, 42, 255);

        private static Texture2D _cachedSlotFill;
        private static Texture2D _cachedSlotBorder;
        private static Texture2D _cachedPersonIcon;
        private static Texture2D _cachedBadgeDot;
        private static GraphicsDevice _cachedGraphicsDevice;

        private int? _activeTouchId;
        private bool _prevMouseLeftDown;

        public event Action Pressed;

        public VirtualJoystickControl Joystick { get; set; }
        public bool Active { get; set; }
        public bool HasUnspentPoints { get; set; }

        public CharacterHudButton()
        {
            Interactive = true;
            Visible = VirtualJoystickControl.IsSupportedPlatform;
        }

        /// <summary>
        /// Single source of truth for the mobile "Nhân vật" button bounds immediately to the right of the HP frame.
        /// </summary>
        public static Rectangle ComputeBounds(Point virtualSize)
        {
            Vector2 viewSize = virtualSize.ToVector2();
            Rectangle statusBounds = PlayerStatusHudControl.ComputeMobileBounds(virtualSize);
            float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);
            int gap = Math.Max(4, (int)MathF.Round(GapFromHpHud * y2x));
            int btnH = Math.Clamp((int)MathF.Round(viewSize.Y * 0.072f), MinButtonHeight, DefaultButtonHeight);
            int btnW = Math.Clamp((int)MathF.Round(DefaultButtonWidth * y2x * (btnH / (float)DefaultButtonHeight)), MinButtonWidth, DefaultButtonWidth + 12);
            return new Rectangle(statusBounds.Right + gap, statusBounds.Y, btnW, btnH);
        }

        /// <summary>
        /// Returns true if the raw screen coordinate lands inside this button.
        /// </summary>
        public bool ShouldConsumeScreenPoint(Vector2 screenPoint)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return false;

            Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
            Rectangle bounds = ComputeBounds(UiScaler.VirtualSize);
            return bounds.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y));
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Update(gameTime);

            Rectangle bounds = ComputeBounds(UiScaler.VirtualSize);
            TouchCollection touches = TouchPanel.GetState();
            MouseState mouse = Mouse.GetState();
            bool mouseLeft = mouse.LeftButton == ButtonState.Pressed;
            int? joystickTouchId = Joystick?.ActiveTouchId;

            bool held = false;
            bool fired = false;

            if (touches.Count > 0)
            {
                for (int t = 0; t < touches.Count; t++)
                {
                    TouchLocation touch = touches[t];
                    if (touch.State != TouchLocationState.Pressed && touch.State != TouchLocationState.Moved)
                        continue;

                    if (joystickTouchId.HasValue && touch.Id == joystickTouchId.Value)
                        continue;

                    Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);
                    if (!bounds.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                        continue;

                    if (_activeTouchId == touch.Id)
                    {
                        held = true;
                    }
                    else if (touch.State == TouchLocationState.Pressed && _activeTouchId == null)
                    {
                        _activeTouchId = touch.Id;
                        held = true;
                        fired = true;
                    }
                }
            }
            else if (mouseLeft)
            {
                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                if (bounds.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                {
                    if (_activeTouchId == MouseFallbackTouchId)
                    {
                        held = true;
                    }
                    else if (!_prevMouseLeftDown && _activeTouchId == null)
                    {
                        _activeTouchId = MouseFallbackTouchId;
                        held = true;
                        fired = true;
                    }
                }
            }

            _prevMouseLeftDown = mouseLeft;

            if (!held)
                _activeTouchId = null;

            if (fired)
                Pressed?.Invoke();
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
            Rectangle rect = ComputeBounds(UiScaler.VirtualSize);

            bool active = _activeTouchId != null || Active;
            Color fill = active ? BtnFillActive : BtnFillNormal;
            Color iconColor = active ? IconColorActive : IconColorReady;
            Color labelColor = active ? LabelColorActive : LabelColorReady;

            if (_cachedSlotFill != null && _cachedSlotBorder != null)
            {
                sb.Draw(_cachedSlotFill, rect, fill);
                sb.Draw(_cachedSlotBorder, rect, BtnBorderGold);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, rect, fill);
                UiDrawHelper.DrawBorder(sb, rect, BtnBorderGold, 1);
            }

            int labelZoneH = Math.Max(12, (int)MathF.Round(rect.Height * 0.34f));
            int iconZoneH = Math.Max(14, rect.Height - labelZoneH - 2);

            if (_cachedPersonIcon != null)
            {
                float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);
                int iconH = Math.Max(12, (int)MathF.Round(iconZoneH * 0.78f));
                int iconW = Math.Clamp((int)MathF.Round(iconH * y2x), 12, rect.Width - 10);
                var iconRect = new Rectangle(
                    rect.X + (rect.Width - iconW) / 2,
                    rect.Y + 3 + (iconZoneH - iconH) / 2,
                    iconW,
                    iconH);
                sb.Draw(_cachedPersonIcon, iconRect, iconColor);
            }

            if (HasUnspentPoints && _cachedBadgeDot != null)
            {
                int dotSize = Math.Max(7, (int)MathF.Round(rect.Height * 0.19f));
                var dotRect = new Rectangle(rect.Right - dotSize - 3, rect.Y + 3, dotSize, dotSize);
                sb.Draw(_cachedBadgeDot, dotRect, BadgeColor);
            }

            if (font != null)
            {
                float maxTextW = MathF.Max(8f, rect.Width - 6f);
                float maxTextH = MathF.Max(8f, labelZoneH - 2f);
                float textScale = 0.42f;
                Vector2 textSize = font.MeasureString(ButtonLabel) * textScale;
                if (textSize.X > maxTextW && textSize.X > 0f)
                {
                    textScale *= maxTextW / textSize.X;
                    textSize = font.MeasureString(ButtonLabel) * textScale;
                }
                if (textSize.Y > maxTextH && textSize.Y > 0f)
                {
                    textScale *= maxTextH / textSize.Y;
                    textSize = font.MeasureString(ButtonLabel) * textScale;
                }

                Vector2 textPos = new(
                    rect.X + (rect.Width - textSize.X) * 0.5f,
                    rect.Bottom - labelZoneH + (labelZoneH - textSize.Y) * 0.5f - 1f);

                sb.DrawString(font, ButtonLabel, textPos + new Vector2(1f, 1f), Color.Black * 0.9f, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
                sb.DrawString(font, ButtonLabel, textPos, labelColor, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
            }
        }

        private static void EnsureTextures(GraphicsDevice device)
        {
            if (device == null || device.IsDisposed)
                return;

            if (_cachedGraphicsDevice == device &&
                _cachedSlotFill != null && !_cachedSlotFill.IsDisposed &&
                _cachedSlotBorder != null && !_cachedSlotBorder.IsDisposed &&
                _cachedPersonIcon != null && !_cachedPersonIcon.IsDisposed &&
                _cachedBadgeDot != null && !_cachedBadgeDot.IsDisposed)
            {
                return;
            }

            _cachedSlotFill?.Dispose();
            _cachedSlotBorder?.Dispose();
            _cachedPersonIcon?.Dispose();
            _cachedBadgeDot?.Dispose();

            _cachedSlotFill = CreateRoundedRectFillTexture(device, SlotTextureSize, 8f);
            _cachedSlotBorder = CreateRoundedRectBorderTexture(device, SlotTextureSize, 8f, 1.8f);
            _cachedPersonIcon = CreatePersonIconTexture(device, IconTextureSize);
            _cachedBadgeDot = CreateCircleTexture(device, 24);
            _cachedGraphicsDevice = device;
        }

        private static float SdRoundedBox(float px, float py, float halfW, float halfH, float radius)
        {
            float dx = MathF.Max(MathF.Abs(px) - (halfW - radius), 0f);
            float dy = MathF.Max(MathF.Abs(py) - (halfH - radius), 0f);
            float ox = MathF.Min(MathF.Max(MathF.Abs(px) - (halfW - radius), MathF.Abs(py) - (halfH - radius)), 0f);
            return MathF.Sqrt(dx * dx + dy * dy) + ox - radius;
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

        private static Texture2D CreateCircleTexture(GraphicsDevice device, int size)
        {
            var tex = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float r = half - 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float d = MathF.Sqrt(dx * dx + dy * dy) - r;
                    pixels[y * size + x] = AlphaPixel(0.5f - d);
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private static Texture2D CreatePersonIconTexture(GraphicsDevice device, int size)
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

                    // Head circle centered upper-middle.
                    float headDist = MathF.Sqrt(nx * nx + (ny + 0.34f) * (ny + 0.34f)) - 0.30f;

                    // Shoulders/torso rounded arch below head.
                    float sx = nx / 0.66f;
                    float sy = (ny - 0.60f) / 0.58f;
                    float bodyEllipse = (MathF.Sqrt(sx * sx + sy * sy) - 1f) * 0.58f;
                    float bodyDist = MathF.Max(bodyEllipse, ny - 0.72f);

                    float alpha = Math.Clamp(0.5f - MathF.Min(headDist, bodyDist) * aa, 0f, 1f);
                    pixels[y * size + x] = AlphaPixel(alpha);
                }
            }

            tex.SetData(pixels);
            return tex;
        }
    }
}
