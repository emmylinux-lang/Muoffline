#nullable enable
using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Self-contained in-game numeric keypad modal for adding or refunding character stat points.
    /// Does not depend on the OS keyboard. Uses shared MobileHudTheme tokens and blocks background touches.
    /// </summary>
    public sealed class MobileStatKeypadModal
    {
        private enum KeyId
        {
            None = -1,
            Digit0 = 0,
            Digit1 = 1,
            Digit2 = 2,
            Digit3 = 3,
            Digit4 = 4,
            Digit5 = 5,
            Digit6 = 6,
            Digit7 = 7,
            Digit8 = 8,
            Digit9 = 9,
            Backspace = 10,
            Max = 11,
            Cancel = 12,
            Confirm = 13
        }

        private const int MaxDigits = 5;

        private bool _visible;
        private bool _isAdd;
        private string _statName = string.Empty;
        private int _statIndex;
        private int _currentValue;
        private int _maxAmount;
        private string _digits = string.Empty;
        private string _errorMessage = string.Empty;
        private bool _confirmSubmitted;

        private int? _activeTouchId;
        private KeyId _pressedKey = KeyId.None;
        private bool _prevMouseDown;

        private GraphicsDevice? _texDevice;
        private Texture2D? _panelFillTex;
        private Texture2D? _panelBorderTex;
        private Texture2D? _keyFillTex;
        private Texture2D? _keyBorderTex;

        private Action<int, bool, int>? _onConfirm;

        public bool Visible => _visible;

        public void Open(
            int statIndex,
            string statName,
            bool isAdd,
            int currentValue,
            int maxAmount,
            Action<int, bool, int> onConfirm)
        {
            _statIndex = statIndex;
            _statName = statName;
            _isAdd = isAdd;
            _currentValue = currentValue;
            _maxAmount = Math.Max(0, maxAmount);
            _digits = string.Empty;
            _errorMessage = string.Empty;
            _confirmSubmitted = false;
            _activeTouchId = null;
            _pressedKey = KeyId.None;
            _prevMouseDown = Mouse.GetState().LeftButton == ButtonState.Pressed;
            _onConfirm = onConfirm;
            _visible = true;
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        public void Close()
        {
            _visible = false;
            _activeTouchId = null;
            _pressedKey = KeyId.None;
            _errorMessage = string.Empty;
            _confirmSubmitted = false;
            _onConfirm = null;
            MobileInputGuard.ConsumeAllActivePointersUntilRelease();
        }

        public void Dispose()
        {
            _panelFillTex?.Dispose(); _panelFillTex = null;
            _panelBorderTex?.Dispose(); _panelBorderTex = null;
            _keyFillTex?.Dispose(); _keyFillTex = null;
            _keyBorderTex?.Dispose(); _keyBorderTex = null;
            _texDevice = null;
        }

        private void EnsureTextures(GraphicsDevice gd)
        {
            if (ReferenceEquals(_texDevice, gd) &&
                _panelFillTex != null && !_panelFillTex.IsDisposed &&
                _panelBorderTex != null && !_panelBorderTex.IsDisposed &&
                _keyFillTex != null && !_keyFillTex.IsDisposed &&
                _keyBorderTex != null && !_keyBorderTex.IsDisposed)
            {
                return;
            }

            Dispose();
            _texDevice = gd;
            _panelFillTex = MobileHudTheme.CreateRoundedRectTexture(gd, 48, 48, 10f);
            _panelBorderTex = MobileHudTheme.CreateRoundedRectBorderTexture(gd, 48, 48, 10f, 1.5f);
            _keyFillTex = MobileHudTheme.CreateRoundedRectTexture(gd, 32, 32, 6f);
            _keyBorderTex = MobileHudTheme.CreateRoundedRectBorderTexture(gd, 32, 32, 6f, 1f);
        }

        private readonly struct KeypadLayout
        {
            public readonly Rectangle Panel;
            public readonly Rectangle TitleRect;
            public readonly Rectangle InfoRect;
            public readonly Rectangle DisplayRect;
            public readonly Rectangle ErrorRect;
            public readonly Rectangle[] Keys;

            public KeypadLayout(
                Rectangle panel,
                Rectangle titleRect,
                Rectangle infoRect,
                Rectangle displayRect,
                Rectangle errorRect,
                Rectangle[] keys)
            {
                Panel = panel;
                TitleRect = titleRect;
                InfoRect = infoRect;
                DisplayRect = displayRect;
                ErrorRect = errorRect;
                Keys = keys;
            }
        }

        private static KeypadLayout ComputeLayout(Point vs)
        {
            float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);
            int panelH = Math.Clamp((int)MathF.Round(vs.Y * 0.78f), 280, 440);
            int panelW = Math.Clamp((int)MathF.Round(panelH * 0.86f * y2x), 260, Math.Min(380, vs.X - 24));
            var panel = new Rectangle((vs.X - panelW) / 2, (vs.Y - panelH) / 2, panelW, panelH);

            int padX = Math.Clamp(panelW / 18, 10, 18);
            int padY = Math.Clamp(panelH / 26, 8, 14);
            int innerW = panelW - padX * 2;
            int y = panel.Y + padY;

            int titleH = Math.Clamp(panelH / 12, 24, 34);
            var titleRect = new Rectangle(panel.X + padX, y, innerW, titleH);
            y += titleH + 2;

            int infoH = Math.Clamp(panelH / 16, 18, 24);
            var infoRect = new Rectangle(panel.X + padX, y, innerW, infoH);
            y += infoH + 6;

            int displayH = Math.Clamp(panelH / 9, 32, 46);
            var displayRect = new Rectangle(panel.X + padX, y, innerW, displayH);
            y += displayH + 4;

            int errorH = Math.Clamp(panelH / 18, 14, 20);
            var errorRect = new Rectangle(panel.X + padX, y, innerW, errorH);
            y += errorH + 6;

            int gap = 6;
            int gridH = Math.Max(120, panel.Bottom - padY - y);
            // 5 rows: [7][8][9], [4][5][6], [1][2][3], [Xoá][0][Tối đa], [Huỷ][Xác nhận]
            int rowH = Math.Max(26, (gridH - gap * 4) / 5);
            int colW = Math.Max(40, (innerW - gap * 2) / 3);
            int actionW = Math.Max(60, (innerW - gap) / 2);

            var keys = new Rectangle[14];
            // Row 0: 7 8 9
            keys[(int)KeyId.Digit7] = new Rectangle(panel.X + padX + (colW + gap) * 0, y + (rowH + gap) * 0, colW, rowH);
            keys[(int)KeyId.Digit8] = new Rectangle(panel.X + padX + (colW + gap) * 1, y + (rowH + gap) * 0, colW, rowH);
            keys[(int)KeyId.Digit9] = new Rectangle(panel.X + padX + (colW + gap) * 2, y + (rowH + gap) * 0, innerW - (colW + gap) * 2, rowH);
            // Row 1: 4 5 6
            keys[(int)KeyId.Digit4] = new Rectangle(panel.X + padX + (colW + gap) * 0, y + (rowH + gap) * 1, colW, rowH);
            keys[(int)KeyId.Digit5] = new Rectangle(panel.X + padX + (colW + gap) * 1, y + (rowH + gap) * 1, colW, rowH);
            keys[(int)KeyId.Digit6] = new Rectangle(panel.X + padX + (colW + gap) * 2, y + (rowH + gap) * 1, innerW - (colW + gap) * 2, rowH);
            // Row 2: 1 2 3
            keys[(int)KeyId.Digit1] = new Rectangle(panel.X + padX + (colW + gap) * 0, y + (rowH + gap) * 2, colW, rowH);
            keys[(int)KeyId.Digit2] = new Rectangle(panel.X + padX + (colW + gap) * 1, y + (rowH + gap) * 2, colW, rowH);
            keys[(int)KeyId.Digit3] = new Rectangle(panel.X + padX + (colW + gap) * 2, y + (rowH + gap) * 2, innerW - (colW + gap) * 2, rowH);
            // Row 3: Xoá 0 Tối đa
            keys[(int)KeyId.Backspace] = new Rectangle(panel.X + padX + (colW + gap) * 0, y + (rowH + gap) * 3, colW, rowH);
            keys[(int)KeyId.Digit0] = new Rectangle(panel.X + padX + (colW + gap) * 1, y + (rowH + gap) * 3, colW, rowH);
            keys[(int)KeyId.Max] = new Rectangle(panel.X + padX + (colW + gap) * 2, y + (rowH + gap) * 3, innerW - (colW + gap) * 2, rowH);
            // Row 4: Huỷ Xác nhận
            int row4Y = y + (rowH + gap) * 4;
            int row4H = Math.Max(26, Math.Min(rowH, panel.Bottom - padY - row4Y));
            keys[(int)KeyId.Cancel] = new Rectangle(panel.X + padX, row4Y, actionW, row4H);
            keys[(int)KeyId.Confirm] = new Rectangle(panel.X + padX + actionW + gap, row4Y, innerW - actionW - gap, row4H);

            return new KeypadLayout(panel, titleRect, infoRect, displayRect, errorRect, keys);
        }

        private static KeyId HitTest(Vector2 vPos, in KeypadLayout layout)
        {
            int px = (int)MathF.Round(vPos.X);
            int py = (int)MathF.Round(vPos.Y);
            for (int i = 0; i < layout.Keys.Length; i++)
            {
                if (layout.Keys[i].Contains(px, py))
                    return (KeyId)i;
            }
            return KeyId.None;
        }

        public void HandleInput()
        {
            if (!_visible)
                return;

            MobileInputGuard.ConsumeFrame();

            KeypadLayout layout = ComputeLayout(UiScaler.VirtualSize);
            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            MouseState mouse = Mouse.GetState();
            bool mouseLeft = mouse.LeftButton == ButtonState.Pressed;

            KeyId fired = KeyId.None;

            if (touches.Count > 0)
            {
                if (_activeTouchId.HasValue)
                {
                    if (MobileInputGuard.TryFindActiveTouch(touches, _activeTouchId.Value, out TouchLocation activeTouch))
                    {
                        Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(activeTouch.Position);
                        if (HitTest(vPos, in layout) != _pressedKey)
                            _pressedKey = KeyId.None;
                    }
                    else
                    {
                        bool haveRelease = false;
                        Vector2 releasePos = Vector2.Zero;
                        for (int i = 0; i < touches.Count; i++)
                        {
                            if (touches[i].Id == _activeTouchId.Value)
                            {
                                releasePos = VirtualJoystickControl.ScreenToVirtual(touches[i].Position);
                                haveRelease = true;
                                break;
                            }
                        }

                        if (_pressedKey != KeyId.None && (!haveRelease || HitTest(releasePos, in layout) == _pressedKey))
                        {
                            fired = _pressedKey;
                        }

                        MobileInputGuard.ConsumeTouchUntilRelease(_activeTouchId.Value);
                        _activeTouchId = null;
                        _pressedKey = KeyId.None;
                    }
                }
                else
                {
                    for (int i = 0; i < touches.Count; i++)
                    {
                        TouchLocation touch = touches[i];
                        if (touch.State != TouchLocationState.Pressed)
                            continue;

                        Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);
                        _activeTouchId = touch.Id;
                        _pressedKey = HitTest(vPos, in layout);
                        break;
                    }
                }

                _prevMouseDown = false;
            }
            else
            {
                if (_activeTouchId.HasValue)
                {
                    if (_pressedKey != KeyId.None)
                        fired = _pressedKey;
                    MobileInputGuard.ConsumeTouchUntilRelease(_activeTouchId.Value);
                    _activeTouchId = null;
                    _pressedKey = KeyId.None;
                }

                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                KeyId hit = HitTest(vPos, in layout);
                if (mouseLeft)
                {
                    if (!_prevMouseDown)
                    {
                        _pressedKey = hit;
                    }
                    else if (_pressedKey != KeyId.None && hit != _pressedKey)
                    {
                        _pressedKey = KeyId.None;
                    }
                }
                else if (_prevMouseDown)
                {
                    if (_pressedKey != KeyId.None && hit == _pressedKey)
                        fired = _pressedKey;
                    MobileInputGuard.ConsumeMouseUntilRelease();
                    _pressedKey = KeyId.None;
                }
                else
                {
                    _pressedKey = KeyId.None;
                }

                _prevMouseDown = mouseLeft;
            }

            if (fired != KeyId.None)
            {
                ExecuteKey(fired);
            }
        }

        private void ExecuteKey(KeyId key)
        {
            _errorMessage = string.Empty;

            if (key >= KeyId.Digit0 && key <= KeyId.Digit9)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                if (_digits.Length >= MaxDigits)
                {
                    _errorMessage = $"Tối đa {MaxDigits} chữ số.";
                    return;
                }

                string candidate = _digits == "0" ? ((int)key).ToString() : _digits + ((int)key).ToString();
                if (long.TryParse(candidate, out long parsed))
                {
                    if (parsed > _maxAmount)
                    {
                        _digits = _maxAmount.ToString();
                        _errorMessage = $"Đã giới hạn ở mức tối đa ({_maxAmount}).";
                    }
                    else
                    {
                        _digits = parsed == 0 ? string.Empty : parsed.ToString();
                    }
                }
                return;
            }

            switch (key)
            {
                case KeyId.Backspace:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    if (_digits.Length > 0)
                        _digits = _digits[..^1];
                    break;

                case KeyId.Max:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _digits = _maxAmount > 0 ? _maxAmount.ToString() : string.Empty;
                    break;

                case KeyId.Cancel:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    Close();
                    break;

                case KeyId.Confirm:
                    if (_confirmSubmitted)
                        return;

                    if (string.IsNullOrEmpty(_digits) || !int.TryParse(_digits, out int amount) || amount <= 0)
                    {
                        _errorMessage = "Vui lòng nhập số điểm > 0.";
                        return;
                    }

                    if (amount > _maxAmount)
                    {
                        _errorMessage = $"Vượt quá giới hạn tối đa ({_maxAmount}).";
                        return;
                    }

                    _confirmSubmitted = true;
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    var cb = _onConfirm;
                    int statIdx = _statIndex;
                    bool isAdd = _isAdd;
                    Close();
                    cb?.Invoke(statIdx, isAdd, amount);
                    break;
            }
        }

        public void Draw(GraphicsDevice gd, SpriteBatch sb, Texture2D pixel, SpriteFont font, float alpha)
        {
            if (!_visible)
                return;

            EnsureTextures(gd);
            Point vs = UiScaler.VirtualSize;
            KeypadLayout layout = ComputeLayout(vs);

            // Dim backdrop over character window so keypad stands out clearly and blocks visual confusion.
            sb.Draw(pixel, new Rectangle(0, 0, vs.X, vs.Y), new Color(0, 0, 0, 155) * alpha);

            // Panel shadow, dark rounded body, subtle outer border
            var shadow = new Rectangle(layout.Panel.X + 2, layout.Panel.Y + 4, layout.Panel.Width, layout.Panel.Height);
            DrawNineSlice(sb, _panelFillTex, shadow, 10, MobileHudTheme.PanelShadow * alpha);
            DrawNineSlice(sb, _panelFillTex, layout.Panel, 10, MobileHudTheme.WindowBgTop * (0.98f * alpha));
            DrawNineSlice(sb, _panelBorderTex, layout.Panel, 10, MobileHudTheme.WindowOuterBorder * alpha);

            // Title: clearly states add vs subtract and which stat
            string modeLabel = _isAdd ? $"CỘNG: {_statName} (+)" : $"TRỪ: {_statName} (-)";
            Color titleColor = _isAdd ? new Color(132, 228, 152) : new Color(255, 168, 132);
            DrawTextFitCenter(sb, font, modeLabel, layout.TitleRect, 0.56f, titleColor * alpha);

            string infoText = _isAdd
                ? $"Hiện tại: {_currentValue} | Tối đa cộng: {_maxAmount}"
                : $"Hiện tại: {_currentValue} | Hoàn lại tối đa: {_maxAmount}";
            DrawTextFitCenter(sb, font, infoText, layout.InfoRect, 0.40f, MobileHudTheme.MutedGray * alpha);

            // Numeric readout box
            DrawNineSlice(sb, _keyFillTex, layout.DisplayRect, 6, MobileHudTheme.WindowSlotEmptyBg * alpha);
            DrawNineSlice(sb, _keyBorderTex, layout.DisplayRect, 6, MobileHudTheme.WindowTabActiveBg * alpha);
            string displayVal = string.IsNullOrEmpty(_digits) ? "0" : _digits;
            Color valColor = string.IsNullOrEmpty(_digits) ? MobileHudTheme.MutedGray : MobileHudTheme.GoldTextActive;
            DrawTextFitCenter(sb, font, displayVal, layout.DisplayRect, 0.72f, valColor * alpha);

            if (!string.IsNullOrEmpty(_errorMessage))
            {
                DrawTextFitCenter(sb, font, _errorMessage, layout.ErrorRect, 0.36f, new Color(255, 128, 118) * alpha);
            }

            // Keypad buttons
            for (int i = 0; i < 10; i++)
            {
                DrawKey(sb, font, layout.Keys[i], i.ToString(), _pressedKey == (KeyId)i,
                    MobileHudTheme.WindowTabInactiveBg, MobileHudTheme.WindowTabInactiveBorder, Color.White, 0.58f, alpha);
            }

            DrawKey(sb, font, layout.Keys[(int)KeyId.Backspace], "Xoá", _pressedKey == KeyId.Backspace,
                new Color(44, 34, 34), new Color(108, 78, 78), Color.White, 0.46f, alpha);
            DrawKey(sb, font, layout.Keys[(int)KeyId.Max], "Tối đa", _pressedKey == KeyId.Max,
                new Color(38, 52, 66), new Color(96, 134, 166), MobileHudTheme.WindowNameText, 0.44f, alpha);

            DrawKey(sb, font, layout.Keys[(int)KeyId.Cancel], "Huỷ", _pressedKey == KeyId.Cancel,
                MobileHudTheme.WindowCloseBg, MobileHudTheme.WindowCloseBorder, MobileHudTheme.WhiteSoft, 0.48f, alpha);

            bool canConfirm = !string.IsNullOrEmpty(_digits) && int.TryParse(_digits, out int parsed) && parsed > 0 && parsed <= _maxAmount;
            Color confirmFill = canConfirm
                ? (_isAdd ? new Color(34, 102, 56) : new Color(138, 74, 36))
                : new Color(28, 30, 34);
            Color confirmBorder = canConfirm
                ? (_isAdd ? new Color(96, 198, 118) : new Color(224, 138, 78))
                : MobileHudTheme.WindowTabInactiveBorder;
            Color confirmText = canConfirm ? Color.White : MobileHudTheme.MutedGray;
            DrawKey(sb, font, layout.Keys[(int)KeyId.Confirm], "Xác nhận", _pressedKey == KeyId.Confirm,
                confirmFill, confirmBorder, confirmText, 0.48f, alpha);
        }

        private void DrawKey(
            SpriteBatch sb,
            SpriteFont font,
            Rectangle rect,
            string label,
            bool pressed,
            Color baseBg,
            Color border,
            Color textColor,
            float scale,
            float alpha)
        {
            Color bg = pressed ? Color.Lerp(baseBg, Color.White, 0.16f) : baseBg;
            DrawNineSlice(sb, _keyFillTex, rect, 6, bg * alpha);
            DrawNineSlice(sb, _keyBorderTex, rect, 6, border * alpha);
            DrawTextFitCenter(sb, font, label, rect, scale, textColor * alpha);
        }

        private static void DrawNineSlice(SpriteBatch sb, Texture2D? tex, Rectangle dest, int corner, Color color)
        {
            if (tex == null || tex.IsDisposed || dest.Width <= 0 || dest.Height <= 0)
                return;

            int tw = tex.Width;
            int th = tex.Height;
            int c = Math.Min(corner, Math.Min(tw / 2, th / 2));
            int dc = Math.Min(c, Math.Min(dest.Width / 2, dest.Height / 2));
            if (dc <= 0)
            {
                sb.Draw(tex, dest, color);
                return;
            }

            int srcMidW = tw - c * 2;
            int srcMidH = th - c * 2;
            int dstMidW = dest.Width - dc * 2;
            int dstMidH = dest.Height - dc * 2;

            sb.Draw(tex, new Rectangle(dest.X, dest.Y, dc, dc), new Rectangle(0, 0, c, c), color);
            sb.Draw(tex, new Rectangle(dest.Right - dc, dest.Y, dc, dc), new Rectangle(tw - c, 0, c, c), color);
            sb.Draw(tex, new Rectangle(dest.X, dest.Bottom - dc, dc, dc), new Rectangle(0, th - c, c, c), color);
            sb.Draw(tex, new Rectangle(dest.Right - dc, dest.Bottom - dc, dc, dc), new Rectangle(tw - c, th - c, c, c), color);

            if (dstMidW > 0)
            {
                sb.Draw(tex, new Rectangle(dest.X + dc, dest.Y, dstMidW, dc), new Rectangle(c, 0, srcMidW, c), color);
                sb.Draw(tex, new Rectangle(dest.X + dc, dest.Bottom - dc, dstMidW, dc), new Rectangle(c, th - c, srcMidW, c), color);
            }
            if (dstMidH > 0)
            {
                sb.Draw(tex, new Rectangle(dest.X, dest.Y + dc, dc, dstMidH), new Rectangle(0, c, c, srcMidH), color);
                sb.Draw(tex, new Rectangle(dest.Right - dc, dest.Y + dc, dc, dstMidH), new Rectangle(tw - c, c, c, srcMidH), color);
            }
            if (dstMidW > 0 && dstMidH > 0)
            {
                sb.Draw(tex, new Rectangle(dest.X + dc, dest.Y + dc, dstMidW, dstMidH), new Rectangle(c, c, srcMidW, srcMidH), color);
            }
        }

        private static void DrawTextFitCenter(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, float baseScale, Color color)
        {
            if (string.IsNullOrEmpty(text))
                return;

            Vector2 raw = font.MeasureString(text);
            float maxW = MathF.Max(8f, rect.Width - 8f);
            float maxH = MathF.Max(8f, rect.Height - 4f);
            float scale = baseScale;
            if (raw.X * scale > maxW && raw.X > 0f)
                scale *= maxW / (raw.X * scale);
            if (raw.Y * scale > maxH && raw.Y > 0f)
                scale *= maxH / (raw.Y * scale);

            Vector2 sz = raw * scale;
            Vector2 pos = new(rect.X + (rect.Width - sz.X) * 0.5f, rect.Y + (rect.Height - sz.Y) * 0.5f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}
