using Client.Main.Controllers;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using System;
using System.Text;
using System.Threading.Tasks;

namespace Client.Main.Controls.UI.Common
{
    /// <summary>
    /// A text input control for entering text across desktop and mobile platforms.
    /// Inherits from UIControl so hit-testing always uses virtual UI coordinates (UiMouseState).
    /// </summary>
    public class TextBoxControl : UIControl
    {
        private readonly StringBuilder _text = new();
        private bool _isFocused;
        private double _cursorBlinkTimer;
        private bool _cursorVisible = true;
        private KeyboardState _previousKeyboardState;
        private bool _wasTouchDownInside;
        private int? _activeTouchId;

        public string Text
        {
            get => _text.ToString();
            set
            {
                _text.Clear();
                if (!string.IsNullOrEmpty(value))
                {
                    string normalized = value.Normalize(NormalizationForm.FormC);
                    _text.Append(MaxLength > 0
                        ? normalized.Substring(0, Math.Min(normalized.Length, MaxLength))
                        : normalized);
                }
            }
        }

        public int MaxLength { get; set; } = 50;
        public string PlaceholderText { get; set; } = "";
        public string Label { get; set; } = "";
        public bool MaskValue { get; set; }
        public bool SubmitOnKeyboardConfirm { get; set; }
        public float FontSize { get; set; } = 14f;
        public Color TextColor { get; set; } = Color.White;
        public Color PlaceholderColor { get; set; } = Color.Gray;
        public new Color BackgroundColor { get; set; } = new Color(32, 32, 42, 200);
        public new Color BorderColor { get; set; } = Color.Gray;
        public Color FocusedBorderColor { get; set; } = Color.Gold;
        public new int BorderThickness { get; set; } = 1;
        public new int Padding { get; set; } = 8;

        public bool IsFocused => _isFocused;

        public event EventHandler ValueChanged;
        public event EventHandler EnterKeyPressed;

        public TextBoxControl()
        {
            Interactive = true;
            AutoViewSize = false;
            ViewSize = new Point(200, 30);
            _previousKeyboardState = Keyboard.GetState();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            if (Status != GameControlStatus.Ready || !Visible)
            {
                _wasTouchDownInside = false;
                _activeTouchId = null;
                return;
            }

            // Keep local focus in sync when another control receives focus.
            if (_isFocused && Scene != null && Scene.FocusControl != null && Scene.FocusControl != this)
            {
                _isFocused = false;
            }

            if ((OperatingSystem.IsIOS() || OperatingSystem.IsAndroid()) && !TextFieldControl.ShouldBlockGameTouch)
            {
                UpdateMobileTouchTap();
            }

            if (_isFocused && !TextFieldControl.IsMobileKeyboardOpen)
            {
                _cursorBlinkTimer += gameTime.ElapsedGameTime.TotalSeconds;
                if (_cursorBlinkTimer >= 0.5)
                {
                    _cursorVisible = !_cursorVisible;
                    _cursorBlinkTimer = 0;
                }

                // Desktop/hardware keyboard polling fallback.
                var currentKeyboardState = Keyboard.GetState();
                var pressedKeys = currentKeyboardState.GetPressedKeys();

                foreach (var key in pressedKeys)
                {
                    if (_previousKeyboardState.IsKeyUp(key))
                    {
                        HandleKeyPress(key, currentKeyboardState);
                    }
                }

                _previousKeyboardState = currentKeyboardState;
            }
            else if (TextFieldControl.IsMobileKeyboardOpen)
            {
                _previousKeyboardState = Keyboard.GetState();
            }
        }

        private void UpdateMobileTouchTap()
        {
            TouchCollection rawTouches = MuGame.Instance != null ? MuGame.Instance.RawTouch : default;
            if (rawTouches.Count == 0)
            {
                if (_wasTouchDownInside && _activeTouchId.HasValue)
                {
                    _wasTouchDownInside = false;
                    _activeTouchId = null;
                    ActivateForMobileInput("RawTouchRelease");
                }
                return;
            }

            Rectangle rect = DisplayRectangle;
            bool trackedStillActive = false;

            for (int i = 0; i < rawTouches.Count; i++)
            {
                TouchLocation touch = rawTouches[i];
                Vector2 vPos = UiScaler.ToVirtual(new Point((int)touch.Position.X, (int)touch.Position.Y)).ToVector2();
                bool inside = vPos.X >= rect.X && vPos.X <= rect.Right &&
                              vPos.Y >= rect.Y && vPos.Y <= rect.Bottom;

                if (touch.State == TouchLocationState.Pressed || touch.State == TouchLocationState.Moved)
                {
                    if (!_activeTouchId.HasValue && inside)
                    {
                        _activeTouchId = touch.Id;
                        _wasTouchDownInside = true;
                        trackedStillActive = true;
                    }
                    else if (_activeTouchId == touch.Id)
                    {
                        _wasTouchDownInside = inside;
                        trackedStillActive = true;
                    }
                }
                else if (touch.State == TouchLocationState.Released && _activeTouchId == touch.Id)
                {
                    _activeTouchId = null;
                    _wasTouchDownInside = false;
                    if (inside)
                    {
                        ActivateForMobileInput("RawTouchReleasedEvent");
                    }
                    return;
                }
            }

            if (!trackedStillActive)
            {
                _activeTouchId = null;
                _wasTouchDownInside = false;
            }
        }

        private void ActivateForMobileInput(string source)
        {
            MuGame.DiagnosticLog?.Invoke(
                $"[CharCreateFlow] TextBoxControl.ActivateForMobileInput: source={source}, " +
                $"label='{Label}', placeholder='{PlaceholderText}', maxLen={MaxLength}, " +
                $"handlerSet={TextFieldControl.PlatformKeyboardHandler != null}, isKbOpen={TextFieldControl.IsMobileKeyboardOpen}");

            Scene?.FocusControlIfInteractive(this);
            Focus();
            OpenMobileKeyboard();
        }

        private void HandleKeyPress(Keys key, KeyboardState keyboardState)
        {
            bool shift = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);

            if (key == Keys.Back && _text.Length > 0)
            {
                _text.Remove(_text.Length - 1, 1);
                ValueChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (key == Keys.Delete)
            {
                _text.Clear();
                ValueChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (key == Keys.Enter)
            {
                _isFocused = false;
                EnterKeyPressed?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (key == Keys.Escape)
            {
                _isFocused = false;
                return;
            }

            if (MaxLength > 0 && _text.Length >= MaxLength)
            {
                return;
            }

            char? c = KeyToChar(key, shift);
            if (c.HasValue)
            {
                _text.Append(c.Value);
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private static char? KeyToChar(Keys key, bool shift)
        {
            if (key >= Keys.A && key <= Keys.Z)
            {
                char baseChar = (char)('a' + (key - Keys.A));
                return shift ? char.ToUpper(baseChar) : baseChar;
            }

            if (key >= Keys.D0 && key <= Keys.D9)
            {
                if (shift)
                {
                    return key switch
                    {
                        Keys.D1 => '!',
                        Keys.D2 => '@',
                        Keys.D3 => '#',
                        Keys.D4 => '$',
                        Keys.D5 => '%',
                        Keys.D6 => '^',
                        Keys.D7 => '&',
                        Keys.D8 => '*',
                        Keys.D9 => '(',
                        Keys.D0 => ')',
                        _ => null
                    };
                }
                return (char)('0' + (key - Keys.D0));
            }

            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            {
                return (char)('0' + (key - Keys.NumPad0));
            }

            return key switch
            {
                Keys.Space => ' ',
                Keys.OemMinus => shift ? '_' : '-',
                Keys.OemPeriod => shift ? '>' : '.',
                Keys.OemComma => shift ? '<' : ',',
                _ => null
            };
        }

        public override bool OnClick()
        {
            Scene?.FocusControlIfInteractive(this);
            Focus();

            if (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
            {
                OpenMobileKeyboard();
                base.OnClick();
                return true;
            }

            base.OnClick();
            return true;
        }

        public override void OnFocus()
        {
            _isFocused = true;
            _cursorVisible = true;
            _cursorBlinkTimer = 0;
            _previousKeyboardState = Keyboard.GetState();
            base.OnFocus();
        }

        public override void OnBlur()
        {
            _isFocused = false;
            _cursorVisible = false;
            base.OnBlur();
        }

        public void OpenMobileKeyboard()
        {
            if (TextFieldControl.PlatformKeyboardHandler == null)
            {
                MuGame.DiagnosticLog?.Invoke("[CharCreateFlow] TextBoxControl.OpenMobileKeyboard: ABORT PlatformKeyboardHandler is null.");
                return;
            }

            if (TextFieldControl.IsMobileKeyboardOpen)
            {
                MuGame.DiagnosticLog?.Invoke("[CharCreateFlow] TextBoxControl.OpenMobileKeyboard: ABORT IsMobileKeyboardOpen is true.");
                return;
            }

            string title = !string.IsNullOrWhiteSpace(Label) ? Label : PlaceholderText;
            var request = new MobileKeyboardRequest(
                title: title,
                placeholder: PlaceholderText,
                defaultText: Text,
                isPassword: MaskValue,
                submitOnConfirm: SubmitOnKeyboardConfirm,
                maxLength: MaxLength);

            _ = PromptMobileKeyboardAsync(request);
        }

        private async Task PromptMobileKeyboardAsync(MobileKeyboardRequest request)
        {
            string result = await TextFieldControl.ShowMobileKeyboardAsync(request).ConfigureAwait(false);
            MuGame.DiagnosticLog?.Invoke(
                $"[CharCreateFlow] TextBoxControl.PromptMobileKeyboardAsync: completed result={(result == null ? "null" : $"len={result.Length}")}");
            if (result == null)
                return;

            string normalized = result.Normalize(NormalizationForm.FormC);
            if (MaxLength > 0 && normalized.Length > MaxLength)
                normalized = normalized.Substring(0, MaxLength);

            MuGame.ScheduleOnMainThread(() =>
            {
                if (Status == GameControlStatus.Disposed)
                    return;

                Text = normalized;
                ValueChanged?.Invoke(this, EventArgs.Empty);

                if (SubmitOnKeyboardConfirm)
                {
                    EnterKeyPressed?.Invoke(this, EventArgs.Empty);
                }
            });
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible)
                return;

            var gm = GraphicsManager.Instance;
            var spriteBatch = gm?.Sprite;
            var pixel = gm?.Pixel;
            if (spriteBatch == null || pixel == null) return;

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(
                    spriteBatch,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.PointClamp,
                    DepthStencilState.None,
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                var bounds = DisplayRectangle;

                // Background
                spriteBatch.Draw(pixel, bounds, BackgroundColor);

                // Border
                var borderColor = _isFocused ? FocusedBorderColor : BorderColor;
                DrawBorder(spriteBatch, pixel, bounds, borderColor, BorderThickness);

                // Text
                var font = gm.Font;
                if (font != null)
                {
                    float scale = Math.Max(0.25f, FontSize / Constants.BASE_FONT_SIZE);
                    string rawText = MaskValue && _text.Length > 0 ? new string('*', _text.Length) : _text.ToString();
                    bool hasValue = _text.Length > 0;
                    string displayText = hasValue ? rawText : PlaceholderText;
                    var textColor = hasValue ? TextColor : PlaceholderColor;

                    float lineH = font.MeasureString("A").Y * scale;
                    var textPosition = new Vector2(
                        bounds.X + Padding,
                        bounds.Y + (bounds.Height - lineH) * 0.5f
                    );

                    float maxTextW = Math.Max(8f, bounds.Width - Padding * 2);
                    Vector2 measured = font.MeasureString(displayText) * scale;
                    float scrollX = hasValue && measured.X > maxTextW ? measured.X - maxTextW : 0f;

                    var gd = gm.GraphicsDevice;
                    var prevScissor = gd.ScissorRectangle;
                    var clipVirtual = new Rectangle(bounds.X + Padding, bounds.Y, Math.Max(1, bounds.Width - Padding * 2), bounds.Height);
                    var clipPhysical = TransformToScissor(clipVirtual);

                    using (new SpriteBatchScope(
                        spriteBatch,
                        SpriteSortMode.Deferred,
                        BlendState.AlphaBlend,
                        SamplerState.LinearClamp,
                        DepthStencilState.None,
                        s_scissorRasterizer,
                        null,
                        UiScaler.SpriteTransform))
                    {
                        gd.ScissorRectangle = Rectangle.Intersect(prevScissor, clipPhysical);
                        var drawPos = new Vector2(textPosition.X - scrollX, textPosition.Y);
                        spriteBatch.DrawString(font, displayText, drawPos, textColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);

                        if (_isFocused && _cursorVisible)
                        {
                            float cursorOffset = hasValue ? font.MeasureString(rawText).X * scale : 0f;
                            var cursorRect = new Rectangle(
                                (int)(drawPos.X + cursorOffset + 1f),
                                (int)textPosition.Y,
                                2,
                                Math.Max(8, (int)lineH)
                            );
                            spriteBatch.Draw(pixel, cursorRect, TextColor);
                        }
                    }

                    gd.ScissorRectangle = prevScissor;
                }
            }
            finally
            {
                scope?.Dispose();
            }

            base.Draw(gameTime);
        }

        private static readonly RasterizerState s_scissorRasterizer = new()
        {
            ScissorTestEnable = true,
            CullMode = CullMode.None
        };

        private static Rectangle TransformToScissor(Rectangle virtualRect)
        {
            float sx = UiScaler.ScaleX;
            float sy = UiScaler.ScaleY;
            Vector2 offset = UiScaler.Offset;
            return new Rectangle(
                (int)MathF.Floor(virtualRect.X * sx + offset.X),
                (int)MathF.Floor(virtualRect.Y * sy + offset.Y),
                Math.Max(1, (int)MathF.Ceiling(virtualRect.Width * sx)),
                Math.Max(1, (int)MathF.Ceiling(virtualRect.Height * sy)));
        }

        private static void DrawBorder(SpriteBatch spriteBatch, Texture2D pixel, Rectangle rect, Color color, int thickness)
        {
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, thickness), color);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Bottom - thickness, rect.Width, thickness), color);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, thickness, rect.Height), color);
            spriteBatch.Draw(pixel, new Rectangle(rect.Right - thickness, rect.Y, thickness, rect.Height), color);
        }

        public new void Focus()
        {
            _isFocused = true;
            _cursorVisible = true;
            _cursorBlinkTimer = 0;
            _previousKeyboardState = Keyboard.GetState();
            if (Scene != null)
                Scene.FocusControl = this;
        }

        public void Unfocus()
        {
            _isFocused = false;
            _cursorVisible = false;
            if (Scene != null && Scene.FocusControl == this)
                Scene.FocusControl = null;
        }
    }
}
