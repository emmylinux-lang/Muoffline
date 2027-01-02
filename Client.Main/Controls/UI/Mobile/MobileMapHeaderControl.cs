using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Compact top-right mobile map header pill ("Lorencia (127, 120) ▾") aligned with
    /// MobileHudMetrics.MiniMapRefX..MiniMapRefRight. Tapping it toggles MobileMapWarpDropdown.
    /// </summary>
    public sealed class MobileMapHeaderControl : GameControl
    {
        private bool _wasPressed;
        private string _mapName = "Lorencia";
        private int _tileX;
        private int _tileY;
        private string _displayText = "Lorencia (0, 0)";
        private int _lastTileX = int.MinValue;
        private int _lastTileY = int.MinValue;
        private string _lastMapName = string.Empty;

        public event Action HeaderPressed;
        public Func<bool> InputBlocked { get; set; }
        public bool IsDropdownOpen { get; set; }

        public MobileMapHeaderControl()
        {
            Interactive = true;
            Visible = VirtualJoystickControl.IsSupportedPlatform;
            Align = ControlAlign.None;
            AutoViewSize = false;
        }

        public static Rectangle ComputeHeaderBounds(Point virtualSize)
        {
            Vector2 vs = virtualSize.ToVector2();
            return MobileHudMetrics.RefRect(
                vs,
                MobileHudMetrics.MiniMapRefX,
                MobileHudMetrics.MiniMapHeaderRefY,
                MobileHudMetrics.MiniMapRefWidth,
                MobileHudMetrics.MiniMapHeaderRefHeight);
        }

        public Rectangle GetHeaderVirtualRect() => ComputeHeaderBounds(UiScaler.VirtualSize);

        public void SetLocationInfo(string mapName, int tileX, int tileY)
        {
            string safeName = string.IsNullOrWhiteSpace(mapName) ? "Map" : mapName.Trim();
            if (safeName == _lastMapName && tileX == _lastTileX && tileY == _lastTileY)
                return;

            _lastMapName = safeName;
            _lastTileX = tileX;
            _lastTileY = tileY;
            _mapName = safeName;
            _tileX = tileX;
            _tileY = tileY;
            _displayText = $"{_mapName} ({_tileX}, {_tileY})";
        }

        public bool ShouldConsumeScreenPoint(Vector2 screenPoint)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return false;

            Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
            Rectangle rect = ComputeHeaderBounds(UiScaler.VirtualSize);
            return rect.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y));
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Update(gameTime);

            if (TextFieldControl.ShouldBlockGameTouch || (InputBlocked?.Invoke() == true && !IsDropdownOpen) || MobileInputGuard.IsFrameConsumed)
            {
                _wasPressed = false;
                return;
            }

            Rectangle rect = ComputeHeaderBounds(UiScaler.VirtualSize);
            bool hitNow = false;

            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            if (touches.Count > 0)
            {
                for (int i = 0; i < touches.Count; i++)
                {
                    var touch = touches[i];
                    if (touch.State != TouchLocationState.Pressed && touch.State != TouchLocationState.Moved)
                        continue;
                    if (MobileInputGuard.IsTouchBlocked(touch.Id))
                        continue;

                    Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);
                    if (rect.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                    {
                        hitNow = true;
                        break;
                    }
                }
            }
            else if (!MobileInputGuard.IsMouseBlocked)
            {
                MouseState mouse = Mouse.GetState();
                if (mouse.LeftButton == ButtonState.Pressed)
                {
                    Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                    hitNow = rect.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y));
                }
            }

            if (hitNow && !_wasPressed)
            {
                _wasPressed = true;
            }
            else if (!hitNow && _wasPressed)
            {
                _wasPressed = false;
                HeaderPressed?.Invoke();
                MobileInputGuard.ConsumeFrame(Scene);
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Draw(gameTime);

            var gm = GraphicsManager.Instance;
            var gd = gm?.GraphicsDevice;
            var sb = gm?.Sprite;
            var pixel = gm?.Pixel;
            var font = gm?.Font;
            if (gd == null || gd.IsDisposed || sb == null || pixel == null)
                return;

            Rectangle vRect = ComputeHeaderBounds(UiScaler.VirtualSize);
            Rectangle rect = UiScaler.ToActual(vRect);
            float scaleRef = MathF.Max(0.4f, UiScaler.ActualSize.Y / MobileHudMetrics.HudReferenceHeight);

            using var scope = new SpriteBatchScope(
                sb,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                UiScaler.GetNativeUiTransform(gd));

            Color bg = (_wasPressed || IsDropdownOpen) ? MobileHudTheme.PanelBgActive : MobileHudTheme.PanelBg;
            int shadowOff = Math.Max(1, (int)MathF.Round(MobileHudTheme.ShadowOffsetY * scaleRef));
            sb.Draw(pixel, new Rectangle(rect.X, rect.Y + shadowOff, rect.Width, rect.Height), MobileHudTheme.PanelShadow);
            sb.Draw(pixel, rect, bg);

            Color border = IsDropdownOpen ? MobileHudTheme.GoldTextActive : MobileHudTheme.GoldText * 0.65f;
            int bw = Math.Max(1, (int)MathF.Round(1.5f * scaleRef));
            UiDrawHelper.DrawBorder(sb, rect, border, bw);

            if (font == null)
                return;

            string label = IsDropdownOpen ? $"{_displayText} ▲" : $"{_displayText} ▼";
            float hudFontMul = Math.Clamp(Configuration.GameSettingsStore.Current.HudFontSizePercent / 100f, 0.75f, 1.4f);
            float padX = MathF.Max(8f, rect.Width * 0.05f);
            float innerW = MathF.Max(16f, rect.Width - padX * 2f);
            Vector2 measured = font.MeasureString(label);
            float scale = MathF.Min(
                innerW / MathF.Max(measured.X, 1f),
                (rect.Height * 0.42f * hudFontMul) / MathF.Max(font.LineSpacing, 1f));
            scale = Math.Clamp(scale, 0.22f, 1.15f);
            Vector2 sz = measured * scale;
            Vector2 pos = new(
                MathF.Round(rect.X + (rect.Width - sz.X) * 0.5f),
                MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));

            Color txtColor = IsDropdownOpen ? MobileHudTheme.GoldTextActive : MobileHudTheme.GoldText;
            sb.DrawString(font, label, pos + new Vector2(1f, 1f), Color.Black * 0.85f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, label, pos, txtColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}
