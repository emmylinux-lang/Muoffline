#nullable enable
using System;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.SelectCharacter
{
    /// <summary>
    /// Season 6 character deletion confirmation dialog.
    /// In offline mode it confirms directly with DELETE / CANCEL;
    /// in online mode it collects the account security code.
    /// </summary>
    public class CharacterDeletionDialog : UIControl
    {
        private static readonly Rectangle PanelSource = new(0, 0, 344, 358);
        private static readonly Rectangle DarkLabelSource = new(0, 0, 220, 46);
        private static readonly Rectangle NameInputSource = new(0, 0, 220, 58);
        private static readonly Rectangle OkSource = new(0, 0, 233, 80);
        private static readonly Rectangle OkHoverSource = new(234, 0, 233, 80);

        private readonly string _characterName;
        private readonly bool _requireSecurityCode;
        private TextBoxControl? _securityCodeInput;
        private Rectangle _panelRect;
        private Rectangle _messageRect;
        private Rectangle _inputRect;
        private Rectangle _confirmRect;
        private Rectangle _cancelRect;
        private bool _pressedConfirm;
        private bool _pressedCancel;

        public event EventHandler<string>? DeleteConfirmed;
        public event EventHandler? CancelRequested;

        public CharacterDeletionDialog(string characterName)
        {
            _characterName = characterName;
            _requireSecurityCode = MuGame.AppSettings?.OfflineMode != true;

            AutoViewSize = false;
            Align = ControlAlign.None;
            X = 0;
            Y = 0;
            ViewSize = UiScaler.VirtualSize;
            ControlSize = ViewSize;
            Interactive = true;

            CharCreateArt.Preload();
            if (_requireSecurityCode)
            {
                _securityCodeInput = new TextBoxControl
                {
                    AutoViewSize = false,
                    MaxLength = 20,
                    Label = "Security Code",
                    MaskValue = true,
                    PlaceholderText = "Enter security code...",
                    FontSize = 13f,
                    BackgroundColor = Color.Transparent,
                    TextColor = Color.White,
                    BorderColor = Color.Transparent,
                    BorderThickness = 0,
                    Interactive = true
                };
                Controls.Add(_securityCodeInput);
                _securityCodeInput.Focus();
            }

            LayoutRects();
            BringToFront();
        }

        public override Task Load()
        {
            CharCreateArt.Preload();
            return base.Load();
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            ViewSize = UiScaler.VirtualSize;
            ControlSize = ViewSize;
            LayoutRects();
        }

        private void LayoutRects()
        {
            Point vs = UiScaler.VirtualSize;
            int w = 460;
            int h = _requireSecurityCode ? 300 : 230;
            _panelRect = new Rectangle((vs.X - w) / 2, (vs.Y - h) / 2, w, h);
            _messageRect = new Rectangle(_panelRect.X + 28, _panelRect.Y + 62, w - 56, 86);
            _inputRect = new Rectangle(_panelRect.X + 38, _panelRect.Y + 162, w - 76, 40);

            int btnW = 152;
            int btnH = 44;
            int btnY = _panelRect.Bottom - btnH - 22;
            _confirmRect = new Rectangle(_panelRect.X + 54, btnY, btnW, btnH);
            _cancelRect = new Rectangle(_panelRect.Right - 54 - btnW, btnY, btnW, btnH);

            if (_securityCodeInput != null)
            {
                _securityCodeInput.X = _inputRect.X + 10;
                _securityCodeInput.Y = _inputRect.Y + 4;
                _securityCodeInput.ViewSize = new Point(_inputRect.Width - 20, _inputRect.Height - 8);
                _securityCodeInput.ControlSize = _securityCodeInput.ViewSize;
            }
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible)
                return;

            KeyboardState keys = MuGame.Instance.Keyboard;
            KeyboardState prev = MuGame.Instance.PrevKeyboard;
            if (keys.IsKeyDown(Keys.Escape) && prev.IsKeyUp(Keys.Escape))
            {
                CancelRequested?.Invoke(this, EventArgs.Empty);
                return;
            }
            if (keys.IsKeyDown(Keys.Enter) && prev.IsKeyUp(Keys.Enter))
            {
                Confirm();
                return;
            }

            MouseState current = MuGame.Instance.UiMouseState;
            MouseState previous = MuGame.Instance.PrevUiMouseState;
            Point mouse = current.Position;
            bool pressed = current.LeftButton == ButtonState.Pressed;
            bool wasPressed = previous.LeftButton == ButtonState.Pressed;

            if (pressed && !wasPressed)
            {
                _pressedConfirm = _confirmRect.Contains(mouse);
                _pressedCancel = _cancelRect.Contains(mouse);
            }
            else if (!pressed && wasPressed)
            {
                if (_pressedConfirm && _confirmRect.Contains(mouse))
                    Confirm();
                else if (_pressedCancel && _cancelRect.Contains(mouse))
                    CancelRequested?.Invoke(this, EventArgs.Empty);

                _pressedConfirm = false;
                _pressedCancel = false;
            }
        }

        private void Confirm()
        {
            string code = _securityCodeInput?.Text?.Trim() ?? string.Empty;
            DeleteConfirmed?.Invoke(this, code);
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            SpriteBatch? sprite = GraphicsManager.Instance.Sprite;
            Texture2D? pixel = GraphicsManager.Instance.Pixel;
            SpriteFont? font = GraphicsManager.Instance.Font;
            if (sprite == null || pixel == null || font == null)
                return;

            Point mouse = MuGame.Instance.UiMouseState.Position;
            using (var scope = new SpriteBatchScope(
                sprite, SpriteSortMode.Deferred, BlendState.AlphaBlend,
                SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone,
                null, UiScaler.SpriteTransform))
            {
                sprite.Draw(pixel, new Rectangle(0, 0, UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y), Color.Black * 0.58f);

                DrawFrame(sprite, pixel, CharCreateArt.PanelFrame, _panelRect, PanelSource);

                // Title
                DrawCentered(sprite, font, "DELETE CHARACTER",
                    new Rectangle(_panelRect.X, _panelRect.Y + 18, _panelRect.Width, 32),
                    new Color(235, 92, 86), 0.52f);

                // Message box
                DrawFrame(sprite, pixel, CharCreateArt.DarkLabel, _messageRect, DarkLabelSource);
                string message = _requireSecurityCode
                    ? $"Delete '{_characterName}' permanently?\nEnter your security code to confirm:"
                    : $"Delete '{_characterName}' permanently?\nThis action cannot be undone.";
                DrawCenteredMultiline(sprite, font, message, _messageRect, new Color(240, 240, 245), 0.40f);

                if (_requireSecurityCode)
                    DrawFrame(sprite, pixel, CharCreateArt.NameInput, _inputRect, NameInputSource);

                DrawButton(sprite, pixel, font, _confirmRect, "DELETE", _confirmRect.Contains(mouse) || _pressedConfirm, new Color(155, 42, 42));
                DrawButton(sprite, pixel, font, _cancelRect, "CANCEL", _cancelRect.Contains(mouse) || _pressedCancel, new Color(55, 62, 74));
            }

            base.Draw(gameTime);
        }

        private static void DrawButton(SpriteBatch sprite, Texture2D pixel, SpriteFont font, Rectangle rect, string text, bool hover, Color fallback)
        {
            Texture2D? tex = CharCreateArt.OkCancel;
            if (CharCreateArt.IsUsable(tex))
                sprite.Draw(tex!, rect, hover ? OkHoverSource : OkSource, Color.White);
            else
                DrawFallbackBox(sprite, pixel, rect, hover ? Color.Lerp(fallback, Color.White, 0.2f) : fallback);

            DrawCentered(sprite, font, text, rect, hover ? new Color(255, 232, 165) : Color.White, 0.42f);
        }

        private static void DrawFrame(SpriteBatch sprite, Texture2D pixel, Texture2D? tex, Rectangle rect, Rectangle source)
        {
            if (CharCreateArt.IsUsable(tex))
                sprite.Draw(tex!, rect, source, Color.White);
            else
                DrawFallbackBox(sprite, pixel, rect, new Color(16, 18, 24, 242));
        }

        private static void DrawFallbackBox(SpriteBatch sprite, Texture2D pixel, Rectangle rect, Color fill)
        {
            sprite.Draw(pixel, rect, fill);
            Color border = new(142, 118, 68, 225);
            sprite.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 1), border);
            sprite.Draw(pixel, new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1), border);
            sprite.Draw(pixel, new Rectangle(rect.X, rect.Y, 1, rect.Height), border);
            sprite.Draw(pixel, new Rectangle(rect.Right - 1, rect.Y, 1, rect.Height), border);
        }

        private static void DrawCentered(SpriteBatch sprite, SpriteFont font, string text, Rectangle rect, Color color, float scale)
        {
            Vector2 size = font.MeasureString(text) * scale;
            Vector2 pos = new(rect.X + (rect.Width - size.X) * 0.5f, rect.Y + (rect.Height - size.Y) * 0.5f);
            sprite.DrawString(font, text, pos + Vector2.One, Color.Black * 0.75f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sprite.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawCenteredMultiline(SpriteBatch sprite, SpriteFont font, string text, Rectangle rect, Color color, float scale)
        {
            string[] lines = text.Split('\n');
            float lineH = font.LineSpacing * scale * 1.15f;
            float totalH = lines.Length * lineH;
            float y = rect.Y + (rect.Height - totalH) * 0.5f;
            for (int i = 0; i < lines.Length; i++)
            {
                Vector2 size = font.MeasureString(lines[i]) * scale;
                Vector2 pos = new(rect.X + (rect.Width - size.X) * 0.5f, y);
                sprite.DrawString(font, lines[i], pos + Vector2.One, Color.Black * 0.7f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                sprite.DrawString(font, lines[i], pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                y += lineH;
            }
        }
    }
}
