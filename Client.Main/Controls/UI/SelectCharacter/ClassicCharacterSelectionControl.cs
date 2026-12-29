#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Mobile;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Controls.UI.SelectCharacter
{
    /// <summary>
    /// Season 6 character selection overlay using authentic CharCreate/*.OZT assets.
    /// Owns the 5 character slots on the right, vacant-slot creation triggers,
    /// contextual delete icon beside the active slot, bottom-center START GAME button,
    /// and top-left BACK button (inset safely for notched mobile screens).
    /// </summary>
    public sealed class ClassicCharacterSelectionControl : UIControl
    {
        public const int MaxSlots = 5;

        private static readonly Rectangle SlotSelectedSource = new(0, 2, 231, 55);
        private static readonly Rectangle SlotHoverSource = new(0, 116, 231, 55);
        private static readonly Rectangle SlotNormalSource = new(0, 173, 231, 55);
        private static readonly Rectangle BorderSource = new(0, 0, 388, 118);
        private static readonly Rectangle StartSource = new(0, 0, 471, 146);
        private static readonly Rectangle BackSource = new(0, 0, 249, 213);
        private static readonly Rectangle DeleteSource = new(0, 0, 246, 213);

        private readonly List<Entry> _entries = new();
        private readonly List<Rectangle> _slotRects = new(MaxSlots);

        private int _selectedIndex = -1;
        private int _pressedSlot = -1;
        private bool _pressedStart;
        private bool _pressedBack;
        private bool _pressedDelete;
        private int _lastClickSlot = -1;
        private long _lastClickTicks;
        private const int DoubleClickMs = 450;

        private Rectangle _startRect;
        private Rectangle _backRect;
        private Rectangle _deleteRect;

        public sealed record Entry(string Name, CharacterClassNumber Class, ushort Level);

        public bool CanEnter { get; set; }
        public int SelectedIndex => _selectedIndex;

        public event EventHandler<string>? CharacterSelected;
        public event EventHandler? EmptySlotClicked;
        public event EventHandler? EnterClicked;
        public event EventHandler? DeleteClicked;
        public event EventHandler? BackClicked;

        public ClassicCharacterSelectionControl()
        {
            AutoViewSize = false;
            ControlSize = new Point(UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y);
            ViewSize = ControlSize;
            Interactive = true;
            CharCreateArt.Preload();
            LayoutRects();
        }

        public override Task Load()
        {
            CharCreateArt.Preload();
            return base.Load();
        }

        public void SetCharacters(IEnumerable<Entry> entries)
        {
            _entries.Clear();
            _entries.AddRange(entries.Take(MaxSlots));
            if (_selectedIndex >= _entries.Count)
                _selectedIndex = _entries.Count > 0 ? 0 : -1;
            else if (_selectedIndex < 0 && _entries.Count > 0)
                _selectedIndex = 0;
            LayoutRects();
        }

        public void SetSelectedIndex(int index)
        {
            _selectedIndex = index >= 0 && index < _entries.Count ? index : -1;
            UpdateDeleteRect();
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            ControlSize = new Point(UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y);
            ViewSize = ControlSize;
            LayoutRects();
        }

        private void LayoutRects()
        {
            Point vs = UiScaler.VirtualSize;
            float safeLeft = 20f, safeTop = 20f, safeRight = vs.X - 20f, safeBottom = vs.Y - 20f;
            if (VirtualJoystickControl.IsSupportedPlatform)
            {
                var safe = MobileHudMetrics.GetSafeInsets(vs.ToVector2());
                safeLeft = safe.Left;
                safeTop = safe.Top;
                safeRight = vs.X - safe.Right;
                safeBottom = vs.Y - safe.Bottom;
            }
            float safeW = Math.Max(320f, safeRight - safeLeft);
            float safeH = Math.Max(240f, safeBottom - safeTop);

            float scale = Math.Clamp(Math.Min(safeW / 1200f, safeH / 680f), 0.72f, 1.15f);

            // Top-left BACK button (replaces the old top-left FPS badge area)
            int backSize = Math.Max(48, (int)MathF.Round(56f * scale));
            _backRect = new Rectangle(
                (int)MathF.Round(safeLeft + 6f),
                (int)MathF.Round(safeTop + 6f),
                backSize,
                backSize);

            // Right-hand 5 character slots + delete icon column beside them
            int deleteSize = Math.Max(44, (int)MathF.Round(52f * scale));
            int gap = Math.Max(6, (int)MathF.Round(8f * scale));
            int slotW = Math.Max(188, (int)MathF.Round(218f * scale));
            int slotH = Math.Max(52, (int)MathF.Round(58f * scale));
            int pitch = Math.Max(slotH + 6, (int)MathF.Round(66f * scale));

            int slotsRight = (int)MathF.Round(safeRight - deleteSize - gap - 6f);
            int slotsX = Math.Max((int)MathF.Round(safeLeft), slotsRight - slotW);
            int totalSlotsH = MaxSlots * slotH + (MaxSlots - 1) * (pitch - slotH);
            int slotsTop = (int)MathF.Round((safeTop + safeBottom - totalSlotsH) * 0.5f);

            _slotRects.Clear();
            for (int i = 0; i < MaxSlots; i++)
                _slotRects.Add(new Rectangle(slotsX, slotsTop + i * pitch, slotW, slotH));

            // Bottom-center START GAME button
            int startW = Math.Max(190, (int)MathF.Round(236f * scale));
            int startH = Math.Max(58, (int)MathF.Round(72f * scale));
            _startRect = new Rectangle(
                (int)MathF.Round((vs.X - startW) * 0.5f),
                (int)MathF.Round(safeBottom - startH - 12f),
                startW,
                startH);

            UpdateDeleteRect();
        }

        private void UpdateDeleteRect()
        {
            if (_slotRects.Count == 0)
            {
                _deleteRect = Rectangle.Empty;
                return;
            }

            int idx = _selectedIndex >= 0 && _selectedIndex < _slotRects.Count ? _selectedIndex : 0;
            Rectangle slot = _slotRects[idx];
            int size = Math.Max(42, slot.Height - 6);
            int gap = Math.Max(6, (int)MathF.Round(size * 0.14f));
            _deleteRect = new Rectangle(slot.Right + gap, slot.Y + (slot.Height - size) / 2, size, size);
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible || !Interactive)
                return;

            // Keyboard shortcuts (Up/Down switch slot, Enter starts game)
            if (_entries.Count > 0)
            {
                KeyboardState keys = MuGame.Instance.Keyboard;
                KeyboardState prevKeys = MuGame.Instance.PrevKeyboard;
                if (keys.IsKeyDown(Keys.Up) && prevKeys.IsKeyUp(Keys.Up))
                {
                    int next = Math.Clamp((_selectedIndex >= 0 ? _selectedIndex : 0) - 1, 0, _entries.Count - 1);
                    if (next != _selectedIndex)
                    {
                        _selectedIndex = next;
                        UpdateDeleteRect();
                        CharacterSelected?.Invoke(this, _entries[next].Name);
                    }
                }
                else if (keys.IsKeyDown(Keys.Down) && prevKeys.IsKeyUp(Keys.Down))
                {
                    int next = Math.Clamp((_selectedIndex >= 0 ? _selectedIndex : 0) + 1, 0, _entries.Count - 1);
                    if (next != _selectedIndex)
                    {
                        _selectedIndex = next;
                        UpdateDeleteRect();
                        CharacterSelected?.Invoke(this, _entries[next].Name);
                    }
                }
                else if (keys.IsKeyDown(Keys.Enter) && prevKeys.IsKeyUp(Keys.Enter) && CanEnter)
                {
                    EnterClicked?.Invoke(this, EventArgs.Empty);
                    return;
                }
            }

            MouseState current = MuGame.Instance.UiMouseState;
            MouseState previous = MuGame.Instance.PrevUiMouseState;
            Point mouse = current.Position;
            bool pressed = current.LeftButton == ButtonState.Pressed;
            bool wasPressed = previous.LeftButton == ButtonState.Pressed;

            if (pressed && !wasPressed)
            {
                _pressedSlot = _slotRects.FindIndex(rect => rect.Contains(mouse));
                _pressedStart = CanEnter && _startRect.Contains(mouse);
                _pressedBack = _backRect.Contains(mouse);
                _pressedDelete = CanEnter && _selectedIndex >= 0 && _deleteRect.Contains(mouse);
            }
            else if (!pressed && wasPressed)
            {
                if (_pressedSlot >= 0 && _pressedSlot < _slotRects.Count && _slotRects[_pressedSlot].Contains(mouse))
                {
                    SelectSlot(_pressedSlot);
                }
                else if (_pressedStart && CanEnter && _startRect.Contains(mouse))
                {
                    EnterClicked?.Invoke(this, EventArgs.Empty);
                }
                else if (_pressedDelete && CanEnter && _selectedIndex >= 0 && _deleteRect.Contains(mouse))
                {
                    DeleteClicked?.Invoke(this, EventArgs.Empty);
                }
                else if (_pressedBack && _backRect.Contains(mouse))
                {
                    BackClicked?.Invoke(this, EventArgs.Empty);
                }

                _pressedSlot = -1;
                _pressedStart = false;
                _pressedBack = false;
                _pressedDelete = false;
            }
        }

        private void SelectSlot(int index)
        {
            if (index >= _entries.Count)
            {
                EmptySlotClicked?.Invoke(this, EventArgs.Empty);
                return;
            }

            long now = Environment.TickCount64;
            bool doubleTap = index == _lastClickSlot && now - _lastClickTicks <= DoubleClickMs;
            _lastClickSlot = index;
            _lastClickTicks = now;

            if (doubleTap && index == _selectedIndex && CanEnter)
            {
                EnterClicked?.Invoke(this, EventArgs.Empty);
                return;
            }

            _selectedIndex = index;
            UpdateDeleteRect();
            CharacterSelected?.Invoke(this, _entries[index].Name);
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

            Texture2D? slotTex = CharCreateArt.CharSlots;
            Texture2D? borderTex = CharCreateArt.SlotBorder;
            Texture2D? startTex = CharCreateArt.StartGame;
            Texture2D? backTex = CharCreateArt.BackButton;
            Texture2D? deleteTex = CharCreateArt.DeleteButton;

            using var scope = new SpriteBatchScope(
                sprite, SpriteSortMode.Deferred, BlendState.AlphaBlend,
                SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone,
                null, UiScaler.SpriteTransform);

            Point mouse = MuGame.Instance.UiMouseState.Position;

            // Draw the 5 character slots
            for (int i = 0; i < _slotRects.Count; i++)
            {
                Rectangle rect = _slotRects[i];
                bool selected = i == _selectedIndex && i < _entries.Count;
                bool hover = rect.Contains(mouse) || _pressedSlot == i;
                Rectangle source = selected ? SlotSelectedSource : (hover ? SlotHoverSource : SlotNormalSource);

                if (CharCreateArt.IsUsable(slotTex))
                    sprite.Draw(slotTex!, rect, source, Color.White);
                else
                    DrawFallbackPanel(sprite, pixel, rect, selected ? new Color(75, 58, 28, 235) : new Color(18, 20, 26, 225));

                if (CharCreateArt.IsUsable(borderTex))
                    sprite.Draw(borderTex!, rect, BorderSource, selected ? Color.White : new Color(215, 215, 215, 235));

                if (i < _entries.Count)
                    DrawEntry(sprite, font, rect, _entries[i], selected);
                else
                    DrawCentered(sprite, font, "+ Create Character", rect, hover ? new Color(255, 220, 120) : new Color(175, 175, 185), 0.42f);
            }

            // START GAME button
            bool startHover = CanEnter && (_startRect.Contains(mouse) || _pressedStart);
            DrawTextureButton(sprite, pixel, font, startTex, _startRect, StartSource,
                CanEnter, startHover, "START GAME", new Color(40, 130, 70));

            // Top-left BACK button
            bool backHover = _backRect.Contains(mouse) || _pressedBack;
            DrawTextureButton(sprite, pixel, font, backTex, _backRect, BackSource,
                true, backHover, "BACK", new Color(70, 58, 42));

            // DELETE button beside selected slot
            if (_selectedIndex >= 0 && _selectedIndex < _entries.Count)
            {
                bool delHover = CanEnter && (_deleteRect.Contains(mouse) || _pressedDelete);
                DrawTextureButton(sprite, pixel, font, deleteTex, _deleteRect, DeleteSource,
                    CanEnter, delHover, "DEL", new Color(145, 42, 42));
            }
        }

        private static void DrawEntry(SpriteBatch sprite, SpriteFont font, Rectangle rect, Entry entry, bool selected)
        {
            string className = CharacterClasses.GetEvolutionDisplayName(entry.Class);
            Rectangle topBand = new(rect.X + 14, rect.Y + 6, rect.Width - 28, rect.Height / 2 - 4);
            Rectangle botBand = new(rect.X + 14, rect.Y + rect.Height / 2 - 2, rect.Width - 28, rect.Height / 2 - 4);

            Color topColor = selected ? new Color(235, 230, 210) : new Color(195, 198, 206);
            Color nameColor = selected ? new Color(255, 222, 120) : new Color(240, 240, 246);

            DrawFittedString(sprite, font, className, topBand, topColor, 0.36f, right: false);
            DrawFittedString(sprite, font, $"Lv.{entry.Level}", topBand, selected ? Color.White : topColor, 0.38f, right: true);
            DrawFittedString(sprite, font, entry.Name, botBand, nameColor, 0.48f, right: false);
        }

        private static void DrawTextureButton(
            SpriteBatch sprite,
            Texture2D pixel,
            SpriteFont font,
            Texture2D? texture,
            Rectangle rect,
            Rectangle source,
            bool enabled,
            bool hover,
            string fallbackText,
            Color fallbackColor)
        {
            if (CharCreateArt.IsUsable(texture))
            {
                Rectangle fitted = CharCreateArt.AspectFit(rect, source);
                Color tint = !enabled
                    ? Color.White * 0.4f
                    : (hover ? new Color(255, 248, 220) : Color.White);
                if (hover && enabled)
                    fitted.Inflate(2, 2);
                sprite.Draw(texture!, fitted, source, tint);
                return;
            }

            Color bg = enabled ? (hover ? Color.Lerp(fallbackColor, Color.White, 0.2f) : fallbackColor) : new Color(28, 30, 36, 200);
            DrawFallbackPanel(sprite, pixel, rect, bg * 0.9f);
            DrawCentered(sprite, font, fallbackText, rect, enabled ? Color.White : Color.Gray, 0.42f);
        }

        private static void DrawFallbackPanel(SpriteBatch sprite, Texture2D pixel, Rectangle rect, Color color)
        {
            sprite.Draw(pixel, rect, color);
            Color border = new(140, 115, 65, 230);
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

        private static void DrawFittedString(SpriteBatch sprite, SpriteFont font, string text, Rectangle rect, Color color, float maxScale, bool right)
        {
            Vector2 measured = font.MeasureString(text);
            float scale = maxScale;
            if (measured.X * scale > rect.Width)
                scale = Math.Max(0.24f, rect.Width / measured.X);
            Vector2 size = measured * scale;
            float x = right ? rect.Right - size.X : rect.X;
            float y = rect.Y + (rect.Height - size.Y) * 0.5f;
            Vector2 pos = new(x, y);
            sprite.DrawString(font, text, pos + Vector2.One, Color.Black * 0.65f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sprite.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}
