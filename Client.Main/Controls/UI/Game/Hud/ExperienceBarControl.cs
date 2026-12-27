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
    /// Thin full-width experience bar anchored flush along the bottom edge of the screen.
    /// </summary>
    public class ExperienceBarControl : UIControl
    {
        public const int BAR_HEIGHT = 6;
        private const float LERP_SPEED = 6f;

        private static readonly Color TrackColor = new(8, 10, 14, 220);
        private static readonly Color TopBorderColor = new(0, 0, 0, 235);
        private static readonly Color FillTopColor = new(242, 200, 82);
        private static readonly Color FillBottomColor = new(190, 132, 28);
        private static readonly Color FillHighlightColor = new(255, 240, 170, 160);
        private static readonly Color TickColor = new(0, 0, 0, 110);

        private readonly CharacterState _characterState;
        private float _displayRatio;
        private float _targetRatio;
        private bool _ratioInitialized;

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

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            var gm = GraphicsManager.Instance;
            var sb = gm?.Sprite;
            var pixel = gm?.Pixel;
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
                // Track and top divider
                sb.Draw(pixel, barRect, TrackColor * Alpha);
                sb.Draw(pixel, new Rectangle(barRect.X, barRect.Y, barRect.Width, 1), TopBorderColor * Alpha);

                int innerY = barRect.Y + 1;
                int innerH = Math.Max(1, barRect.Height - 1);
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
                }

                // Subtle 10% segment ticks along the bar
                for (int i = 1; i < 10; i++)
                {
                    int tickX = (barRect.Width * i) / 10;
                    sb.Draw(pixel, new Rectangle(tickX, innerY, 1, innerH), TickColor * Alpha);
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
