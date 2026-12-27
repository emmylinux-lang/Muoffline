#nullable enable
using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Core.Client;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// Top-left player status HUD frame for GameScene.
    /// Displays a class avatar box alongside HP (red), MP (blue), and AG (purple) bars
    /// with "current / max" values sourced from <see cref="CharacterState"/>.
    /// </summary>
    public sealed class PlayerStatusHudControl : UIControl
    {
        private static class Theme
        {
            public static readonly Color BgDarkest = new(8, 10, 14, 240);
            public static readonly Color BgDark = new(18, 22, 30, 232);
            public static readonly Color BorderOuter = new(5, 6, 8, 255);
            public static readonly Color BorderInner = new(70, 80, 96, 180);
            public static readonly Color Accent = new(212, 175, 85);
            public static readonly Color AccentDim = new(140, 115, 55);
            public static readonly Color SlotBg = new(12, 15, 20, 245);

            public static readonly Color HpTrack = new(29, 10, 10, 235);
            public static readonly Color HpTop = new(224, 58, 58);
            public static readonly Color HpBottom = new(148, 24, 24);
            public static readonly Color HpHighlight = new(255, 130, 120, 110);
            public static readonly Color HpLabel = new(255, 195, 195);

            public static readonly Color MpTrack = new(9, 20, 38, 235);
            public static readonly Color MpTop = new(46, 140, 255);
            public static readonly Color MpBottom = new(19, 74, 166);
            public static readonly Color MpHighlight = new(140, 205, 255, 110);
            public static readonly Color MpLabel = new(185, 220, 255);

            public static readonly Color AgTrack = new(26, 11, 40, 235);
            public static readonly Color AgTop = new(166, 77, 255);
            public static readonly Color AgBottom = new(92, 30, 166);
            public static readonly Color AgHighlight = new(220, 165, 255, 110);
            public static readonly Color AgLabel = new(225, 190, 255);

            public static readonly Color TextWhite = new(245, 245, 250);
            public static readonly Color TextGold = new(255, 222, 138);
            public static readonly Color LevelPillBg = new(8, 10, 14, 205);
        }

        public const int HUD_WIDTH = 256;
        public const int HUD_HEIGHT = 66;

        private const int PADDING = 7;
        private const int AVATAR_SIZE = 52;
        private const int AVATAR_INNER_SIZE = AVATAR_SIZE - 4;
        private const int BAR_GAP = 2;
        private const int BAR_HEIGHT = 16;
        private const int BARS_X = PADDING + AVATAR_SIZE + PADDING;
        private const int BARS_WIDTH = HUD_WIDTH - BARS_X - PADDING;
        private const float LERP_SPEED = 8f;
        private const float TAG_SCALE = 0.34f;
        private const float VALUE_SCALE = 0.37f;
        private const float LEVEL_SCALE = 0.32f;

        private readonly CharacterState _characterState;
        private SpriteFont? _font;

        private uint _lastHp = uint.MaxValue;
        private uint _lastMaxHp = uint.MaxValue;
        private uint _lastMp = uint.MaxValue;
        private uint _lastMaxMp = uint.MaxValue;
        private uint _lastAg = uint.MaxValue;
        private uint _lastMaxAg = uint.MaxValue;
        private ushort _lastLevel = ushort.MaxValue;

        private string _hpText = "0 / 0";
        private string _mpText = "0 / 0";
        private string _agText = "0 / 0";
        private string _levelText = "Lv.1";

        private float _hpRatio;
        private float _mpRatio;
        private float _agRatio;
        private float _hpTargetRatio;
        private float _mpTargetRatio;
        private float _agTargetRatio;
        private bool _ratiosInitialized;

        private Texture2D? _portraitTexture;
        private GraphicsDevice? _portraitDevice;
        private CharacterClassNumber _lastClass;
        private bool _hasPortraitClass;

        public PlayerStatusHudControl(CharacterState characterState)
        {
            _characterState = characterState ?? throw new ArgumentNullException(nameof(characterState));

            Align = ControlAlign.Top | ControlAlign.Left;
            Margin = new Margin { Left = 10, Top = 10 };
            AutoViewSize = false;
            ViewSize = new Point(HUD_WIDTH, HUD_HEIGHT);
            ControlSize = ViewSize;
            Interactive = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            ApplyMobileLayoutIfNeeded();
            SyncFromState(snap: true);
        }

        /// <summary>
        /// Computes the virtual-space bounding rectangle for PlayerStatusHudControl on mobile (15% screen width, inside safe area).
        /// </summary>
        public static Rectangle ComputeMobileBounds(Point virtualSize)
        {
            Vector2 viewSize = virtualSize.ToVector2();
            Mobile.MobileHudMetrics.SafeInsets safe = Mobile.MobileHudMetrics.GetSafeInsets(viewSize);
            int width = Math.Max(120, (int)MathF.Round(viewSize.X * Mobile.MobileHudMetrics.StatusHudWidthRatio));
            float scale = width / (float)HUD_WIDTH;
            int height = Math.Max(36, (int)MathF.Round(HUD_HEIGHT * scale));
            return new Rectangle(
                (int)MathF.Round(safe.Left),
                (int)MathF.Round(safe.Top),
                width,
                height);
        }

        private void ApplyMobileLayoutIfNeeded()
        {
            if (!Mobile.VirtualJoystickControl.IsSupportedPlatform)
                return;

            Rectangle bounds = ComputeMobileBounds(UiScaler.VirtualSize);
            Align = ControlAlign.None;
            Margin = Margin.Empty;
            X = bounds.X;
            Y = bounds.Y;
            ViewSize = new Point(bounds.Width, bounds.Height);
            ControlSize = ViewSize;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            ApplyMobileLayoutIfNeeded();
        }

        public override void Update(GameTime gameTime)
        {
            ApplyMobileLayoutIfNeeded();
            base.Update(gameTime);

            SyncFromState(snap: !_ratiosInitialized);

            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
            float t = MathHelper.Clamp(LERP_SPEED * dt, 0f, 1f);

            _hpRatio = MathF.Abs(_hpRatio - _hpTargetRatio) < 0.001f
                ? _hpTargetRatio
                : MathHelper.Lerp(_hpRatio, _hpTargetRatio, t);
            _mpRatio = MathF.Abs(_mpRatio - _mpTargetRatio) < 0.001f
                ? _mpTargetRatio
                : MathHelper.Lerp(_mpRatio, _mpTargetRatio, t);
            _agRatio = MathF.Abs(_agRatio - _agTargetRatio) < 0.001f
                ? _agTargetRatio
                : MathHelper.Lerp(_agRatio, _agTargetRatio, t);
        }

        private void SyncFromState(bool snap)
        {
            uint hp = _characterState.CurrentHealth;
            uint maxHp = _characterState.MaximumHealth;
            uint mp = _characterState.CurrentMana;
            uint maxMp = _characterState.MaximumMana;
            uint ag = _characterState.CurrentAbility;
            uint maxAg = _characterState.MaximumAbility;
            ushort level = _characterState.Level;

            if (hp != _lastHp || maxHp != _lastMaxHp)
            {
                _lastHp = hp;
                _lastMaxHp = maxHp;
                _hpText = $"{hp} / {maxHp}";
                _hpTargetRatio = maxHp > 0 ? MathHelper.Clamp(hp / (float)maxHp, 0f, 1f) : 0f;
            }

            if (mp != _lastMp || maxMp != _lastMaxMp)
            {
                _lastMp = mp;
                _lastMaxMp = maxMp;
                _mpText = $"{mp} / {maxMp}";
                _mpTargetRatio = maxMp > 0 ? MathHelper.Clamp(mp / (float)maxMp, 0f, 1f) : 0f;
            }

            if (ag != _lastAg || maxAg != _lastMaxAg)
            {
                _lastAg = ag;
                _lastMaxAg = maxAg;
                _agText = $"{ag} / {maxAg}";
                _agTargetRatio = maxAg > 0 ? MathHelper.Clamp(ag / (float)maxAg, 0f, 1f) : 0f;
            }

            if (level != _lastLevel)
            {
                _lastLevel = level;
                _levelText = $"Lv.{level}";
            }

            if (snap)
            {
                _hpRatio = _hpTargetRatio;
                _mpRatio = _mpTargetRatio;
                _agRatio = _agTargetRatio;
                _ratiosInitialized = true;
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            var gm = GraphicsManager.Instance;
            if (gm == null)
                return;

            var sb = gm.Sprite;
            var pixel = gm.Pixel;
            var gd = gm.GraphicsDevice;
            if (sb == null || pixel == null || gd == null)
                return;

            _font ??= gm.Font;
            EnsurePortraitTexture(gd, _characterState.Class);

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
                Rectangle frame = DisplayRectangle;
                float scale = frame.Width / (float)HUD_WIDTH;
                bool isMobile = Mobile.VirtualJoystickControl.IsSupportedPlatform;
                int pad = isMobile ? Math.Max(3, (int)MathF.Round(PADDING * scale)) : PADDING;
                int avatarH = isMobile ? Math.Max(20, frame.Height - pad * 2) : AVATAR_SIZE;
                int avatarW = isMobile
                    ? Math.Max(20, (int)MathF.Round(avatarH * Mobile.MobileHudMetrics.HeightToWidthAspectFactor))
                    : AVATAR_SIZE;
                int barGap = isMobile ? Math.Max(1, (int)MathF.Round(BAR_GAP * scale)) : BAR_GAP;
                int barH = isMobile ? Math.Max(8, (avatarH - barGap * 2) / 3) : BAR_HEIGHT;
                int barX = frame.X + pad + avatarW + pad;
                int barW = Math.Max(20, frame.Right - pad - barX);
                int barY = frame.Y + pad + Math.Max(0, (avatarH - (barH * 3 + barGap * 2)) / 2);

                DrawFrame(sb, pixel, frame);

                var avatarRect = new Rectangle(frame.X + pad, frame.Y + pad, avatarW, avatarH);
                DrawAvatarBox(sb, pixel, avatarRect, scale);

                DrawResourceBar(
                    sb, pixel,
                    new Rectangle(barX, barY, barW, barH),
                    _hpRatio, _hpText, "HP", scale,
                    Theme.HpTrack, Theme.HpTop, Theme.HpBottom, Theme.HpHighlight, Theme.HpLabel);

                DrawResourceBar(
                    sb, pixel,
                    new Rectangle(barX, barY + barH + barGap, barW, barH),
                    _mpRatio, _mpText, "MP", scale,
                    Theme.MpTrack, Theme.MpTop, Theme.MpBottom, Theme.MpHighlight, Theme.MpLabel);

                DrawResourceBar(
                    sb, pixel,
                    new Rectangle(barX, barY + (barH + barGap) * 2, barW, barH),
                    _agRatio, _agText, "AG", scale,
                    Theme.AgTrack, Theme.AgTop, Theme.AgBottom, Theme.AgHighlight, Theme.AgLabel);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void DrawFrame(SpriteBatch sb, Texture2D pixel, Rectangle frame)
        {
            sb.Draw(pixel, frame, Theme.BorderOuter * Alpha);

            var inner = new Rectangle(frame.X + 1, frame.Y + 1, frame.Width - 2, frame.Height - 2);
            sb.Draw(pixel, inner, Theme.BgDarkest * Alpha);

            // Subtle top shading band inside panel
            var topBand = new Rectangle(inner.X + 1, inner.Y + 1, inner.Width - 2, inner.Height / 2);
            sb.Draw(pixel, topBand, Theme.BgDark * (0.45f * Alpha));

            // Inner bevel border
            UiDrawHelper.DrawBorder(sb, inner, Theme.BorderInner * Alpha, 1);

            // Gold corner accents
            int cornerSize = Math.Max(4, (int)MathF.Round(8f * (frame.Width / (float)HUD_WIDTH)));
            UiDrawHelper.DrawCornerAccents(sb, frame, Theme.Accent * (0.85f * Alpha), size: cornerSize, thickness: 1);
        }

        private void DrawAvatarBox(SpriteBatch sb, Texture2D pixel, Rectangle avatarRect, float uiScale)
        {
            sb.Draw(pixel, avatarRect, Theme.BorderOuter * Alpha);

            var borderRect = new Rectangle(avatarRect.X + 1, avatarRect.Y + 1, avatarRect.Width - 2, avatarRect.Height - 2);
            sb.Draw(pixel, borderRect, Theme.SlotBg * Alpha);

            if (_portraitTexture != null && !_portraitTexture.IsDisposed)
            {
                var imgRect = new Rectangle(avatarRect.X + 2, avatarRect.Y + 2, Math.Max(1, avatarRect.Width - 4), Math.Max(1, avatarRect.Height - 4));
                sb.Draw(_portraitTexture, imgRect, Color.White * Alpha);
            }

            UiDrawHelper.DrawBorder(sb, borderRect, Theme.AccentDim * (0.9f * Alpha), 1);

            // Level badge anchored cleanly along bottom inside edge of avatar box
            if (_font != null)
            {
                int pillH = Math.Max(9, (int)MathF.Round(12f * uiScale));
                var pillRect = new Rectangle(avatarRect.X + 2, avatarRect.Bottom - pillH - 2, Math.Max(1, avatarRect.Width - 4), pillH);
                sb.Draw(pixel, pillRect, Theme.LevelPillBg * Alpha);

                float scale = LEVEL_SCALE * uiScale;
                Vector2 textSize = _font.MeasureString(_levelText) * scale;
                float maxTextW = MathF.Max(4f, pillRect.Width - 4f);
                if (textSize.X > maxTextW && textSize.X > 0f)
                {
                    scale *= maxTextW / textSize.X;
                    textSize = _font.MeasureString(_levelText) * scale;
                }

                Vector2 pos = new(
                    pillRect.X + (pillRect.Width - textSize.X) * 0.5f,
                    pillRect.Y + (pillRect.Height - textSize.Y) * 0.5f);

                sb.DrawString(_font, _levelText, pos + Vector2.One, Color.Black * (0.85f * Alpha), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                sb.DrawString(_font, _levelText, pos, Theme.TextGold * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private void DrawResourceBar(
            SpriteBatch sb,
            Texture2D pixel,
            Rectangle rect,
            float ratio,
            string valueText,
            string tag,
            float uiScale,
            Color trackColor,
            Color fillTop,
            Color fillBottom,
            Color highlight,
            Color tagColor)
        {
            // Outer dark border
            sb.Draw(pixel, rect, Theme.BorderOuter * Alpha);

            var inner = new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2);
            sb.Draw(pixel, inner, trackColor * Alpha);

            int fillWidth = (int)MathF.Round(inner.Width * MathHelper.Clamp(ratio, 0f, 1f));
            if (fillWidth > 0)
            {
                int topH = inner.Height / 2;
                int bottomH = inner.Height - topH;

                sb.Draw(pixel, new Rectangle(inner.X, inner.Y, fillWidth, topH), fillTop * Alpha);
                sb.Draw(pixel, new Rectangle(inner.X, inner.Y + topH, fillWidth, bottomH), fillBottom * Alpha);
                sb.Draw(pixel, new Rectangle(inner.X, inner.Y, fillWidth, 1), highlight * Alpha);
            }

            // Subtle inner top/bottom rim for depth
            sb.Draw(pixel, new Rectangle(inner.X, inner.Bottom - 1, inner.Width, 1), Color.Black * (0.35f * Alpha));

            if (_font == null)
                return;

            // Left tag ("HP", "MP", "AG")
            float tagScale = TAG_SCALE * uiScale;
            Vector2 tagSize = _font.MeasureString(tag) * tagScale;
            float maxTagH = MathF.Max(4f, inner.Height - 1f);
            if (tagSize.Y > maxTagH && tagSize.Y > 0f)
            {
                tagScale *= maxTagH / tagSize.Y;
                tagSize = _font.MeasureString(tag) * tagScale;
            }
            float tagPadX = MathF.Max(2f, 4f * uiScale);
            Vector2 tagPos = new(inner.X + tagPadX, inner.Y + (inner.Height - tagSize.Y) * 0.5f);
            sb.DrawString(_font, tag, tagPos + Vector2.One, Color.Black * (0.85f * Alpha), 0f, Vector2.Zero, tagScale, SpriteEffects.None, 0f);
            sb.DrawString(_font, tag, tagPos, tagColor * Alpha, 0f, Vector2.Zero, tagScale, SpriteEffects.None, 0f);

            // "current / max" centered across remaining bar space
            float valueAreaX = tagPos.X + tagSize.X + MathF.Max(2f, 4f * uiScale);
            float valueAreaW = MathF.Max(12f, inner.Right - valueAreaX - tagPadX);

            float valueScale = VALUE_SCALE * uiScale;
            Vector2 valueSize = _font.MeasureString(valueText) * valueScale;
            if (valueSize.X > valueAreaW && valueSize.X > 0f)
            {
                valueScale *= valueAreaW / valueSize.X;
                valueSize = _font.MeasureString(valueText) * valueScale;
            }
            if (valueSize.Y > maxTagH && valueSize.Y > 0f)
            {
                valueScale *= maxTagH / valueSize.Y;
                valueSize = _font.MeasureString(valueText) * valueScale;
            }

            Vector2 valuePos = new(
                valueAreaX + (valueAreaW - valueSize.X) * 0.5f,
                inner.Y + (inner.Height - valueSize.Y) * 0.5f);

            sb.DrawString(_font, valueText, valuePos + Vector2.One, Color.Black * (0.9f * Alpha), 0f, Vector2.Zero, valueScale, SpriteEffects.None, 0f);
            sb.DrawString(_font, valueText, valuePos, Theme.TextWhite * Alpha, 0f, Vector2.Zero, valueScale, SpriteEffects.None, 0f);
        }

        private void EnsurePortraitTexture(GraphicsDevice gd, CharacterClassNumber charClass)
        {
            if (_portraitTexture != null && !_portraitTexture.IsDisposed && _portraitDevice == gd && _hasPortraitClass && _lastClass == charClass)
                return;

            _portraitTexture?.Dispose();
            _portraitDevice = gd;
            _lastClass = charClass;
            _hasPortraitClass = true;

            GetClassPalette(charClass, out Color bgCenter, out Color bgEdge, out Color silhouetteAccent);

            const int size = AVATAR_INNER_SIZE;
            var pixels = new Color[size * size];

            float cx = (size - 1) * 0.5f;
            float cy = (size - 1) * 0.42f;
            float headCx = size * 0.5f;
            float headCy = size * 0.34f;
            float headRx = size * 0.165f;
            float headRy = size * 0.195f;
            float shoulderCx = size * 0.5f;
            float shoulderCy = size * 0.86f;
            float shoulderRx = size * 0.36f;
            float shoulderRy = size * 0.33f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Radial vignette backdrop tinted by character class
                    float dx = (x - cx) / (size * 0.65f);
                    float dy = (y - cy) / (size * 0.65f);
                    float dist = MathHelper.Clamp(MathF.Sqrt(dx * dx + dy * dy), 0f, 1f);
                    Color color = Color.Lerp(bgCenter, bgEdge, dist);

                    // Head & shoulders silhouette mask
                    float hx = (x - headCx) / headRx;
                    float hy = (y - headCy) / headRy;
                    float headDist = hx * hx + hy * hy;

                    float sx = (x - shoulderCx) / shoulderRx;
                    float sy = (y - shoulderCy) / shoulderRy;
                    float shoulderDist = sx * sx + sy * sy;

                    // Neck bridge
                    bool inNeck = MathF.Abs(x - headCx) <= size * 0.075f && y >= size * 0.47f && y <= size * 0.60f;
                    bool inHead = headDist <= 1.0f;
                    bool inShoulders = shoulderDist <= 1.0f && y >= size * 0.53f;

                    if (inHead || inNeck || inShoulders)
                    {
                        float rim = 0f;
                        if (inHead && headDist > 0.72f)
                            rim = (headDist - 0.72f) / 0.28f;
                        else if (inShoulders && shoulderDist > 0.78f)
                            rim = (shoulderDist - 0.78f) / 0.22f;

                        // Subtle directional lighting from top-left
                        float light = MathHelper.Clamp(0.45f - (x - headCx) / (size * 0.9f) - (y - headCy) / (size * 1.4f), 0f, 0.55f);
                        var baseSil = new Color(18, 22, 30);
                        color = Color.Lerp(baseSil, silhouetteAccent, rim * 0.75f + light * 0.28f);
                    }
                    else
                    {
                        // Subtle halo glow around the head
                        float glow = MathF.Exp(-headDist * 0.55f) * 0.24f;
                        color = Color.Lerp(color, silhouetteAccent, glow);
                    }

                    pixels[y * size + x] = color;
                }
            }

            _portraitTexture = new Texture2D(gd, size, size, false, SurfaceFormat.Color);
            _portraitTexture.SetData(pixels);
        }

        private static void GetClassPalette(CharacterClassNumber charClass, out Color bgCenter, out Color bgEdge, out Color accent)
        {
            switch (charClass)
            {
                case CharacterClassNumber.DarkKnight:
                case CharacterClassNumber.BladeKnight:
                case CharacterClassNumber.BladeMaster:
                    bgCenter = new Color(86, 26, 26);
                    bgEdge = new Color(20, 10, 12);
                    accent = new Color(235, 92, 82);
                    break;

                case CharacterClassNumber.DarkWizard:
                case CharacterClassNumber.SoulMaster:
                case CharacterClassNumber.GrandMaster:
                    bgCenter = new Color(24, 52, 98);
                    bgEdge = new Color(10, 14, 28);
                    accent = new Color(96, 178, 255);
                    break;

                case CharacterClassNumber.FairyElf:
                case CharacterClassNumber.MuseElf:
                case CharacterClassNumber.HighElf:
                    bgCenter = new Color(26, 76, 52);
                    bgEdge = new Color(10, 20, 16);
                    accent = new Color(108, 225, 152);
                    break;

                case CharacterClassNumber.MagicGladiator:
                case CharacterClassNumber.DuelMaster:
                    bgCenter = new Color(56, 36, 94);
                    bgEdge = new Color(14, 10, 26);
                    accent = new Color(172, 128, 255);
                    break;

                case CharacterClassNumber.DarkLord:
                case CharacterClassNumber.LordEmperor:
                    bgCenter = new Color(84, 62, 24);
                    bgEdge = new Color(20, 14, 8);
                    accent = new Color(242, 198, 96);
                    break;

                case CharacterClassNumber.Summoner:
                case CharacterClassNumber.BloodySummoner:
                case CharacterClassNumber.DimensionMaster:
                    bgCenter = new Color(78, 28, 76);
                    bgEdge = new Color(18, 10, 22);
                    accent = new Color(230, 118, 220);
                    break;

                case CharacterClassNumber.RageFighter:
                case CharacterClassNumber.FistMaster:
                    bgCenter = new Color(88, 48, 24);
                    bgEdge = new Color(22, 12, 8);
                    accent = new Color(245, 152, 82);
                    break;

                default:
                    bgCenter = new Color(46, 54, 68);
                    bgEdge = new Color(14, 16, 22);
                    accent = new Color(212, 175, 85);
                    break;
            }
        }

        public override void Dispose()
        {
            _portraitTexture?.Dispose();
            _portraitTexture = null;
            _portraitDevice = null;
            base.Dispose();
        }
    }
}
