#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Mobile;
using Client.Main.Core.Utilities;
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
    /// Authentic Season 6 Character Creation screen using CharCreate/*.OZT textures,
    /// class buttons, spider stat portraits, base stats readout, class description,
    /// and a native TextBoxControl name field (supports iOS/Android keyboard).
    /// </summary>
    public class CharacterCreationDialog : UIControl
    {
        private static readonly Rectangle ClassDefaultSource = new(0, 0, 152, 30);
        private static readonly Rectangle ClassHoverSource = new(167, 0, 152, 30);
        private static readonly Rectangle ClassSelectedSource = new(333, 0, 152, 30);
        private static readonly Rectangle OkSource = new(0, 0, 233, 80);
        private static readonly Rectangle OkHoverSource = new(234, 0, 233, 80);
        private static readonly Rectangle PanelSource = new(0, 0, 344, 358);
        private static readonly Rectangle DescriptionSource = new(0, 0, 581, 366);
        private static readonly Rectangle NameInputSource = new(0, 0, 220, 58);
        private static readonly Rectangle NamePlateSource = new(0, 0, 123, 74);
        private static readonly Rectangle DarkLabelSource = new(0, 0, 220, 46);
        private static readonly Rectangle AttrRowSource = new(0, 0, 118, 33);
        private static readonly Rectangle SpiderSource = new(0, 0, 512, 512);

        private readonly IReadOnlyList<CharacterClasses.Info> _availableClasses = CharacterClasses.Creatable;
        private readonly List<Rectangle> _classRects = new();

        private int _selectedClassIndex = 1; // Default Dark Knight
        private int _pressedClassIndex = -1;
        private bool _pressedOk;
        private bool _pressedCancel;
        private float _scale = 1f;

        private TextBoxControl _nameInput = null!;
        private Rectangle _panelRect;
        private Rectangle _spiderRect;
        private Rectangle _statsBoxRect;
        private Rectangle _descFrameRect;
        private Rectangle _descInnerRect;
        private Rectangle _namePlateRect;
        private Rectangle _nameInputRect;
        private Rectangle _okRect;
        private Rectangle _cancelRect;
        private Rectangle _titleRect;

        public event EventHandler<(string Name, CharacterClassNumber Class)>? CharacterCreateRequested;
        public event EventHandler? CancelRequested;

        public CharacterClassNumber SelectedClass => _availableClasses[_selectedClassIndex].Class;

        public CharacterCreationDialog()
        {
            AutoViewSize = false;
            Align = ControlAlign.None;
            X = 0;
            Y = 0;
            CharCreateArt.Preload();
            InitializeNameInput();
            ViewSize = UiScaler.VirtualSize;
            ControlSize = ViewSize;
            Interactive = true;

            LayoutRects();
            BringToFront();
        }

        private void InitializeNameInput()
        {
            _nameInput = new TextBoxControl
            {
                AutoViewSize = false,
                MaxLength = CharacterClasses.MaxNameLength,
                Label = "Character Name",
                PlaceholderText = "Enter name (3-10 chars)...",
                FontSize = 13f,
                BackgroundColor = Color.Transparent,
                TextColor = Color.White,
                BorderColor = Color.Transparent,
                BorderThickness = 0,
                Interactive = true
            };
            Controls.Add(_nameInput);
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
            float safeLeft = 18f, safeTop = 18f, safeRightInset = 18f, safeBottomInset = 18f;
            if (VirtualJoystickControl.IsSupportedPlatform)
            {
                var safe = MobileHudMetrics.GetSafeInsets(vs.ToVector2());
                safeLeft = safe.Left;
                safeTop = safe.Top;
                safeRightInset = safe.Right;
                safeBottomInset = safe.Bottom;
            }
            float safeW = Math.Max(420f, vs.X - safeLeft - safeRightInset);
            float safeH = Math.Max(320f, vs.Y - safeTop - safeBottomInset);
            float cx = safeLeft + safeW * 0.5f;

            _scale = Math.Clamp(Math.Min(safeW / 1080f, safeH / 660f), 0.65f, 1.12f);
            int S(float v) => Math.Max(1, (int)MathF.Round(v * _scale));

            _titleRect = new Rectangle((int)safeLeft, (int)(safeTop + 6f), (int)safeW, S(34));

            // Left/Center-Top: Class preview panel (spider chart + stats) + Right class list
            int panelW = S(420);
            int panelH = S(330);
            int descW = S(680);
            int descH = S(228);
            int gapY = S(14);
            int totalH = panelH + gapY + descH;
            int topY = (int)MathF.Round(safeTop + S(42) + Math.Max(0f, (safeH - S(48) - totalH) * 0.5f));

            // Top row: Spider/Stats frame (left) + Class buttons column (right) inside panelRect
            int totalTopW = descW;
            int topX = (int)MathF.Round(cx - totalTopW * 0.5f);
            _panelRect = new Rectangle(topX, topY, totalTopW, panelH);

            int pad = S(18);
            int classColW = S(220);
            int classBtnH = S(36);
            int classGap = S(5);
            int classesTotalH = _availableClasses.Count * classBtnH + (_availableClasses.Count - 1) * classGap;
            int classesStartY = _panelRect.Y + (_panelRect.Height - classesTotalH) / 2;
            int classesX = _panelRect.Right - pad - classColW;

            _classRects.Clear();
            for (int i = 0; i < _availableClasses.Count; i++)
            {
                _classRects.Add(new Rectangle(classesX, classesStartY + i * (classBtnH + classGap), classColW, classBtnH));
            }

            // Left area inside top panel: spider radar portrait + base stats column
            int leftAreaW = classesX - _panelRect.X - pad * 2;
            int spiderSize = Math.Min(leftAreaW * 55 / 100, panelH - pad * 2 - S(10));
            _spiderRect = new Rectangle(
                _panelRect.X + pad,
                _panelRect.Y + (_panelRect.Height - spiderSize) / 2,
                spiderSize,
                spiderSize);

            int statsX = _spiderRect.Right + S(14);
            int statsW = Math.Max(S(130), classesX - statsX - S(14));
            _statsBoxRect = new Rectangle(statsX, _panelRect.Y + pad + S(8), statsW, panelH - pad * 2 - S(16));

            // Bottom row: Season 6 Name plate + input + description + OK/Cancel buttons
            _descFrameRect = new Rectangle(topX, _panelRect.Bottom + gapY, descW, descH);
            int innerPad = S(22);

            _namePlateRect = new Rectangle(_descFrameRect.X + innerPad, _descFrameRect.Y + S(24), S(108), S(42));
            _nameInputRect = new Rectangle(_namePlateRect.Right + S(8), _descFrameRect.Y + S(24), S(320), S(42));

            int btnW = S(132);
            int btnH = S(44);
            int btnX = _descFrameRect.Right - innerPad - btnW;
            _okRect = new Rectangle(btnX, _descFrameRect.Y + S(24), btnW, btnH);
            _cancelRect = new Rectangle(btnX, _okRect.Bottom + S(12), btnW, btnH);

            _descInnerRect = new Rectangle(
                _descFrameRect.X + innerPad,
                _nameInputRect.Bottom + S(14),
                Math.Max(S(200), _okRect.X - _descFrameRect.X - innerPad * 2),
                Math.Max(S(70), _descFrameRect.Bottom - _nameInputRect.Bottom - S(30)));

            // Position TextBoxControl precisely inside _nameInputRect
            if (_nameInput != null)
            {
                _nameInput.X = _nameInputRect.X + S(10);
                _nameInput.Y = _nameInputRect.Y + S(4);
                _nameInput.ViewSize = new Point(Math.Max(80, _nameInputRect.Width - S(20)), Math.Max(26, _nameInputRect.Height - S(8)));
                _nameInput.ControlSize = _nameInput.ViewSize;
                _nameInput.FontSize = Math.Clamp(12f * _scale, 10f, 15f);
            }
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible)
                return;

            // Keyboard shortcuts: Escape cancels, Enter creates
            KeyboardState keys = MuGame.Instance.Keyboard;
            KeyboardState prev = MuGame.Instance.PrevKeyboard;
            if (keys.IsKeyDown(Keys.Escape) && prev.IsKeyUp(Keys.Escape))
            {
                CancelRequested?.Invoke(this, EventArgs.Empty);
                return;
            }
            if (keys.IsKeyDown(Keys.Enter) && prev.IsKeyUp(Keys.Enter))
            {
                SubmitCreate();
                return;
            }

            // Sanitize name input in real time (alphanumeric only, max 10)
            string sanitized = CharacterClasses.SanitizeName(_nameInput.Text);
            if (!string.Equals(_nameInput.Text, sanitized, StringComparison.Ordinal))
                _nameInput.Text = sanitized;

            MouseState current = MuGame.Instance.UiMouseState;
            MouseState previous = MuGame.Instance.PrevUiMouseState;
            Point mouse = current.Position;
            bool pressed = current.LeftButton == ButtonState.Pressed;
            bool wasPressed = previous.LeftButton == ButtonState.Pressed;

            if (pressed && !wasPressed)
            {
                _pressedClassIndex = _classRects.FindIndex(r => r.Contains(mouse));
                _pressedOk = _okRect.Contains(mouse);
                _pressedCancel = _cancelRect.Contains(mouse);
            }
            else if (!pressed && wasPressed)
            {
                if (_pressedClassIndex >= 0 && _pressedClassIndex < _classRects.Count && _classRects[_pressedClassIndex].Contains(mouse))
                {
                    _selectedClassIndex = _pressedClassIndex;
                }
                else if (_pressedOk && _okRect.Contains(mouse))
                {
                    SubmitCreate();
                }
                else if (_pressedCancel && _cancelRect.Contains(mouse))
                {
                    CancelRequested?.Invoke(this, EventArgs.Empty);
                }

                _pressedClassIndex = -1;
                _pressedOk = false;
                _pressedCancel = false;
            }
        }

        private void SubmitCreate()
        {
            string name = CharacterClasses.SanitizeName(_nameInput?.Text?.Trim() ?? string.Empty);
            string? err = CharacterClasses.ValidateName(name);
            if (err != null)
            {
                MessageWindow.Show(err);
                return;
            }

            CharacterCreateRequested?.Invoke(this, (name, SelectedClass));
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
            var selected = _availableClasses[_selectedClassIndex];

            using (var scope = new SpriteBatchScope(
                sprite, SpriteSortMode.Deferred, BlendState.AlphaBlend,
                SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone,
                null, UiScaler.SpriteTransform))
            {
                // Dim backdrop so the S6 creation screen reads clearly over the 3D world
                sprite.Draw(pixel, new Rectangle(0, 0, UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y), Color.Black * 0.52f);

                // Header title
                DrawCentered(sprite, font, "CREATE CHARACTER", _titleRect, new Color(255, 218, 120), 0.62f * _scale);

                // Top panel frame (spider portrait + base stats + 7 class buttons)
                DrawFrame(sprite, pixel, CharCreateArt.PanelFrame, _panelRect, PanelSource);

                // Spider radar portrait
                Texture2D? spider = CharCreateArt.SpiderPortrait(selected.SpiderPortraitIndex);
                if (CharCreateArt.IsUsable(spider))
                {
                    sprite.Draw(spider!, CharCreateArt.AspectFit(_spiderRect, SpiderSource), SpiderSource, Color.White);
                }
                else
                {
                    DrawFallbackBox(sprite, pixel, _spiderRect, new Color(16, 18, 24, 210));
                    DrawCentered(sprite, font, selected.Name, _spiderRect, new Color(255, 218, 120), 0.44f * _scale);
                }

                // Stats panel
                DrawStatsBox(sprite, pixel, font, selected.Class);

                // Class selector buttons
                Texture2D? classTex = CharCreateArt.ClassButton;
                for (int i = 0; i < _classRects.Count; i++)
                {
                    Rectangle r = _classRects[i];
                    bool isSelected = i == _selectedClassIndex;
                    bool isHover = r.Contains(mouse) || _pressedClassIndex == i;
                    Rectangle src = isSelected ? ClassSelectedSource : (isHover ? ClassHoverSource : ClassDefaultSource);
                    if (CharCreateArt.IsUsable(classTex))
                        sprite.Draw(classTex!, r, src, Color.White);
                    else
                        DrawFallbackBox(sprite, pixel, r, isSelected ? new Color(92, 70, 32, 235) : new Color(24, 28, 36, 225));

                    DrawCentered(sprite, font, _availableClasses[i].Name, r,
                        isSelected ? new Color(255, 226, 130) : new Color(230, 232, 238), 0.40f * _scale);
                }

                // Bottom panel (name + description + OK / CANCEL)
                DrawFrame(sprite, pixel, CharCreateArt.NameDescription, _descFrameRect, DescriptionSource);

                // Name plate & input box
                DrawFrame(sprite, pixel, CharCreateArt.NamePlate, _namePlateRect, NamePlateSource);
                DrawCentered(sprite, font, "Name", _namePlateRect, new Color(255, 224, 145), 0.44f * _scale);
                DrawFrame(sprite, pixel, CharCreateArt.NameInput, _nameInputRect, NameInputSource);

                // Class description box
                DrawFrame(sprite, pixel, CharCreateArt.DarkLabel, _descInnerRect, DarkLabelSource);
                DrawDescription(sprite, font, selected);

                // OK / CANCEL buttons
                DrawOkCancelButton(sprite, pixel, font, _okRect, "OK", _okRect.Contains(mouse) || _pressedOk, new Color(42, 132, 72));
                DrawOkCancelButton(sprite, pixel, font, _cancelRect, "CANCEL", _cancelRect.Contains(mouse) || _pressedCancel, new Color(96, 48, 48));
            }

            // Draw native TextBoxControl on top so caret/placeholder/input text render accurately
            base.Draw(gameTime);
        }

        private void DrawStatsBox(SpriteBatch sprite, Texture2D pixel, SpriteFont font, CharacterClassNumber cls)
        {
            DrawFrame(sprite, pixel, CharCreateArt.DarkLabel, _statsBoxRect, DarkLabelSource);

            var stats = CharacterStatCalculator.GetBaseStats(cls);
            var rows = new List<(string Label, ushort Value)>
            {
                ("STR", stats.Strength),
                ("AGI", stats.Agility),
                ("VIT", stats.Vitality),
                ("ENE", stats.Energy)
            };
            if (cls == CharacterClassNumber.DarkLord || cls == CharacterClassNumber.LordEmperor)
                rows.Add(("CMD", stats.Leadership));

            int padX = Math.Max(8, (int)MathF.Round(10f * _scale));
            int headerH = Math.Max(26, (int)MathF.Round(30f * _scale));
            DrawCentered(sprite, font, "BASE STATS",
                new Rectangle(_statsBoxRect.X, _statsBoxRect.Y + 6, _statsBoxRect.Width, headerH),
                new Color(255, 218, 120), 0.40f * _scale);

            Texture2D? rowTex = CharCreateArt.AttrRow;
            int rowH = Math.Max(28, (int)MathF.Round(34f * _scale));
            int gap = Math.Max(5, (int)MathF.Round(8f * _scale));
            int y = _statsBoxRect.Y + headerH + 12;

            for (int i = 0; i < rows.Count; i++)
            {
                Rectangle row = new(_statsBoxRect.X + padX, y, _statsBoxRect.Width - padX * 2, rowH);
                if (CharCreateArt.IsUsable(rowTex))
                    sprite.Draw(rowTex!, row, AttrRowSource, Color.White);
                else
                    DrawFallbackBox(sprite, pixel, row, new Color(26, 30, 40, 215));

                DrawAligned(sprite, font, rows[i].Label, new Rectangle(row.X + 10, row.Y, row.Width - 20, row.Height),
                    new Color(215, 200, 165), 0.38f * _scale, right: false);
                DrawAligned(sprite, font, rows[i].Value.ToString(), new Rectangle(row.X + 10, row.Y, row.Width - 20, row.Height),
                    Color.White, 0.42f * _scale, right: true);

                y += rowH + gap;
            }
        }

        private void DrawDescription(SpriteBatch sprite, SpriteFont font, CharacterClasses.Info info)
        {
            int pad = Math.Max(10, (int)MathF.Round(14f * _scale));
            float scale = 0.38f * _scale;
            float lineH = Math.Max(16f, font.LineSpacing * scale * 1.15f);
            float y = _descInnerRect.Y + pad * 0.7f;

            DrawAligned(sprite, font, info.Name,
                new Rectangle(_descInnerRect.X + pad, (int)y, _descInnerRect.Width - pad * 2, (int)lineH + 4),
                new Color(255, 222, 125), 0.44f * _scale, right: false);
            y += lineH + 6f;

            string[] lines = info.Description.Replace("\r", string.Empty).Split('\n');
            for (int i = 0; i < lines.Length && y + lineH <= _descInnerRect.Bottom - 6; i++)
            {
                DrawAligned(sprite, font, lines[i],
                    new Rectangle(_descInnerRect.X + pad, (int)y, _descInnerRect.Width - pad * 2, (int)lineH + 2),
                    new Color(224, 226, 232), scale, right: false);
                y += lineH;
            }
        }

        private void DrawOkCancelButton(SpriteBatch sprite, Texture2D pixel, SpriteFont font, Rectangle rect, string text, bool hover, Color fallbackColor)
        {
            Texture2D? tex = CharCreateArt.OkCancel;
            if (CharCreateArt.IsUsable(tex))
            {
                Rectangle src = hover ? OkHoverSource : OkSource;
                sprite.Draw(tex!, rect, src, Color.White);
            }
            else
            {
                DrawFallbackBox(sprite, pixel, rect, hover ? Color.Lerp(fallbackColor, Color.White, 0.2f) : fallbackColor);
            }

            DrawCentered(sprite, font, text, rect, hover ? new Color(255, 235, 165) : Color.White, 0.44f * _scale);
        }

        private static void DrawFrame(SpriteBatch sprite, Texture2D pixel, Texture2D? texture, Rectangle rect, Rectangle source)
        {
            if (CharCreateArt.IsUsable(texture))
                sprite.Draw(texture!, rect, source, Color.White);
            else
                DrawFallbackBox(sprite, pixel, rect, new Color(16, 19, 26, 238));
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
            if (string.IsNullOrEmpty(text))
                return;
            Vector2 size = font.MeasureString(text) * scale;
            Vector2 pos = new(rect.X + (rect.Width - size.X) * 0.5f, rect.Y + (rect.Height - size.Y) * 0.5f);
            sprite.DrawString(font, text, pos + Vector2.One, Color.Black * 0.75f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sprite.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawAligned(SpriteBatch sprite, SpriteFont font, string text, Rectangle rect, Color color, float scale, bool right)
        {
            if (string.IsNullOrEmpty(text))
                return;
            Vector2 size = font.MeasureString(text) * scale;
            float x = right ? rect.Right - size.X : rect.X;
            float y = rect.Y + (rect.Height - size.Y) * 0.5f;
            Vector2 pos = new(x, y);
            sprite.DrawString(font, text, pos + Vector2.One, Color.Black * 0.65f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sprite.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}
