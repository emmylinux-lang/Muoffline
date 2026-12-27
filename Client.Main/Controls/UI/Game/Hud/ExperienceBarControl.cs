#nullable enable
using System;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// Full-width segmented experience bar anchored flush along the bottom edge of the screen,
    /// with level and percentage displayed at the right corner.
    /// </summary>
    public class ExperienceBarControl : UIControl
    {
        public const int BAR_HEIGHT = 14;
        private const float LERP_SPEED = 6f;
        private const float LABEL_SCALE = 0.42f;
        private const int LABEL_PAD_X = 6;

        private static readonly Color TrackColor = new(8, 10, 14, 235);
        private static readonly Color TopBorderColor = new(0, 0, 0, 245);
        private static readonly Color AccentBorderColor = new(212, 175, 85, 130);
        private static readonly Color FillTopColor = new(246, 206, 86);
        private static readonly Color FillBottomColor = new(186, 126, 24);
        private static readonly Color FillHighlightColor = new(255, 244, 186, 185);
        private static readonly Color FillEdgeGlow = new(255, 248, 210, 230);
        private static readonly Color MajorTickDark = new(0, 0, 0, 190);
        private static readonly Color MajorTickLight = new(255, 255, 255, 45);
        private static readonly Color MinorTickColor = new(0, 0, 0, 115);
        private static readonly Color LabelBgColor = new(8, 10, 14, 225);
        private static readonly Color LabelTextColor = new(255, 232, 154);

        private readonly CharacterState _characterState;
        private float _displayRatio;
        private float _targetRatio;
        private bool _ratioInitialized;

        // Cached text avoids per-frame string allocations.
        private ushort _lastLevel = ushort.MaxValue;
        private int _lastTenths = -1;
        private string _statusText = "Lv.1  0.0%";

        public ExperienceBarControl(CharacterState characterState)
        {
            _characterState = characterState ?? throw new ArgumentNullException(nameof(characterState));

            Align = ControlAlign.Left | ControlAlign.Bottom;
            Margin = Margin.Empty;
            AutoViewSize = false;
            int width = Math.Max(1, UiScaler.VirtualSize.X);
            ViewSize = new Point(width, BAR_HEIGHT);
            ControlSize = ViewSize;
            Interactive = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            _targetRatio = ComputeExpRatio();
            _displayRatio = _targetRatio;
            _ratioInitialized = true;
            UpdateStatusText(_targetRatio);
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            int width = Math.Max(1, UiScaler.VirtualSize.X);
            if (ViewSize.X != width || ViewSize.Y != BAR_HEIGHT)
            {
                ViewSize = new Point(width, BAR_HEIGHT);
                ControlSize = ViewSize;
            }
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            _targetRatio = ComputeExpRatio();
            UpdateStatusText(_targetRatio);

            if (!_ratioInitialized)
            {
                _displayRatio = _targetRatio;
                _ratioInitialized = true;
                return;
            }

            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
            float t = MathHelper.Clamp(LERP_SPEED * dt, 0f, 1f);
            _displayRatio = MathF.Abs(_displayRatio - _targetRatio) < 0.0005f
                ? _targetRatio
                : MathHelper.Lerp(_displayRatio, _targetRatio, t);
        }

        private void UpdateStatusText(float ratio)
        {
            ushort level = _characterState.Level;
            int tenths = Math.Clamp((int)MathF.Floor(MathHelper.Clamp(ratio, 0f, 1f) * 1000f + 0.0001f), 0, 1000);
            if (level == _lastLevel && tenths == _lastTenths)
                return;

            _lastLevel = level;
            _lastTenths = tenths;
            _statusText = $"Lv.{level}  {tenths / 10}.{tenths % 10}%";
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            var gm = GraphicsManager.Instance;
            var sb = gm?.Sprite;
            var pixel = gm?.Pixel;
            var font = gm?.Font;
            if (sb == null || pixel == null)
                return;

            int screenW = Math.Max(1, UiScaler.VirtualSize.X);
            int screenH = Math.Max(1, UiScaler.VirtualSize.Y);
            var barRect = new Rectangle(0, screenH - BAR_HEIGHT, screenW, BAR_HEIGHT);

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(
                    sb,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.PointClamp,
                    DepthStencilState.None,
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                // Track and top borders
                sb.Draw(pixel, barRect, TrackColor * Alpha);
                sb.Draw(pixel, new Rectangle(barRect.X, barRect.Y, barRect.Width, 1), TopBorderColor * Alpha);
                sb.Draw(pixel, new Rectangle(barRect.X, barRect.Y + 1, barRect.Width, 1), AccentBorderColor * Alpha);

                int innerY = barRect.Y + 2;
                int innerH = Math.Max(1, barRect.Height - 2);
                int fillW = (int)MathF.Round(barRect.Width * MathHelper.Clamp(_displayRatio, 0f, 1f));

                if (fillW > 0)
                {
                    int topH = Math.Max(1, innerH / 2);
                    int bottomH = Math.Max(0, innerH - topH);

                    sb.Draw(pixel, new Rectangle(barRect.X, innerY, fillW, topH), FillTopColor * Alpha);
                    if (bottomH > 0)
                    {
                        sb.Draw(pixel, new Rectangle(barRect.X, innerY + topH, fillW, bottomH), FillBottomColor * Alpha);
                    }
                    sb.Draw(pixel, new Rectangle(barRect.X, innerY, fillW, 1), FillHighlightColor * Alpha);

                    if (fillW < barRect.Width)
                    {
                        sb.Draw(pixel, new Rectangle(barRect.X + fillW - 1, innerY, 1, innerH), FillEdgeGlow * Alpha);
                    }
                }

                // Crisp segment ticks: 10 major (every 10%) and 10 minor (every 5%)
                for (int i = 1; i < 20; i++)
                {
                    int tickX = (barRect.Width * i) / 20;
                    if ((i & 1) == 0)
                    {
                        sb.Draw(pixel, new Rectangle(tickX, innerY, 1, innerH), MajorTickDark * Alpha);
                        if (tickX + 1 < barRect.Right)
                            sb.Draw(pixel, new Rectangle(tickX + 1, innerY, 1, innerH), MajorTickLight * Alpha);
                    }
                    else
                    {
                        int minorH = Math.Max(3, innerH / 2);
                        sb.Draw(pixel, new Rectangle(tickX, barRect.Bottom - minorH, 1, minorH), MinorTickColor * Alpha);
                    }
                }

                // Right-corner Lv & percentage badge
                if (font != null)
                {
                    float scale = LABEL_SCALE;
                    Vector2 textSize = font.MeasureString(_statusText) * scale;
                    float maxH = MathF.Max(6f, innerH - 1f);
                    if (textSize.Y > maxH && textSize.Y > 0f)
                    {
                        scale *= maxH / textSize.Y;
                        textSize = font.MeasureString(_statusText) * scale;
                    }

                    int badgeW = (int)MathF.Ceiling(textSize.X) + LABEL_PAD_X * 2;
                    int badgeX = Math.Max(0, barRect.Right - badgeW);
                    var badgeRect = new Rectangle(badgeX, innerY, barRect.Right - badgeX, innerH);

                    sb.Draw(pixel, badgeRect, LabelBgColor * Alpha);
                    sb.Draw(pixel, new Rectangle(badgeRect.X, innerY, 1, innerH), AccentBorderColor * Alpha);

                    Vector2 textPos = new(
                        badgeRect.X + (badgeRect.Width - textSize.X) * 0.5f,
                        badgeRect.Y + (badgeRect.Height - textSize.Y) * 0.5f);

                    sb.DrawString(font, _statusText, textPos + Vector2.One, Color.Black * (0.95f * Alpha), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                    sb.DrawString(font, _statusText, textPos, LabelTextColor * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                }
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private float ComputeExpRatio()
        {
            ushort currentLevel = _characterState.Level;
            ulong prevLevelExp = 0;
            if (currentLevel > 1)
            {
                ulong prev = (ulong)(currentLevel - 1);
                prevLevelExp = (prev + 9UL) * prev * prev * 10UL;
            }

            ulong exp = _characterState.Experience;
            ulong nextExp = _characterState.ExperienceForNextLevel;

            // Online OpenMU uses cumulative EXP; offline mode stores per-level EXP relative to 0.
            double ratio;
            if (nextExp > prevLevelExp && exp >= prevLevelExp)
            {
                ratio = (exp - prevLevelExp) / (double)(nextExp - prevLevelExp);
            }
            else if (nextExp > 0)
            {
                ratio = exp / (double)nextExp;
            }
            else
            {
                ratio = 0.0;
            }

            return MathHelper.Clamp((float)ratio, 0f, 1f);
        }
    }
}
