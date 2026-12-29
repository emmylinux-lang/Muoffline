#nullable enable
using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Core.Client;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Objects;
using Client.Main.Objects.Player;
using Client.Main.Scenes;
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

        public const int HUD_WIDTH = 268;
        public const int HUD_HEIGHT = 82;

        private const int PADDING = 7;
        private const int AVATAR_SIZE = 68;
        private const int AVATAR_INNER_SIZE = 64;
        private const int BAR_GAP = 3;
        private const int BAR_HEIGHT = 21;
        private const int BARS_X = PADDING + AVATAR_SIZE + PADDING;
        private const int BARS_WIDTH = HUD_WIDTH - BARS_X - PADDING;
        private const float LERP_SPEED = 8f;
        private const float VALUE_SCALE = 0.48f;
        private const float LEVEL_SCALE = 0.34f;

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
        private float _hpTrail;
        private float _mpTrail;
        private float _orbTime;
        private float _hpPulse;
        private float _mpPulse;
        private bool _ratiosInitialized;

        private SpriteFont? _cachedMeasureFont;
        private Vector2 _hpTextSize;
        private Vector2 _mpTextSize;
        private Vector2 _agTextSize;
        private Vector2 _levelTextSize;
        private bool _textSizesDirty = true;

        private const int PortraitCacheSize = 128;
        private const int StaticHeadPortraitSize = 128;
        private const double HeadCaptureRetryIntervalSeconds = 0.25;
        private static GraphicsDevice? _portraitCacheDevice;
        private static readonly System.Collections.Generic.Dictionary<int, Texture2D> _portraitCache = new();
        private static readonly System.Collections.Generic.Dictionary<int, RenderTarget2D> _staticHeadPortraits = new();
        private static readonly System.Collections.Generic.Dictionary<int, string> _lastHeadFailureReasons = new();

        private Texture2D? _portraitTexture;
        private GraphicsDevice? _portraitDevice;
        private CharacterClassNumber _lastClass;
        private bool _hasPortraitClass;
        private double _nextHeadCaptureAttemptTime;
        private bool _usingStaticHeadPortrait;

        private int? _activeAvatarTouchId;
        private bool _avatarPressed;
        private bool _prevMouseLeftDown;

        /// <summary>
        /// Fired on mobile when the player taps the class avatar box.
        /// </summary>
        public event Action? AvatarPressed;

        /// <summary>
        /// Optional joystick reference so touches owned by the joystick are ignored by the avatar.
        /// </summary>
        public Mobile.VirtualJoystickControl? Joystick { get; set; }

        /// <summary>
        /// Optional guard returning true when a modal window should block tapping the avatar.
        /// </summary>
        public Func<bool>? AvatarInputBlocked { get; set; }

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
        /// Computes the virtual-space bounding rectangle for PlayerStatusHudControl on mobile
        /// (x=90, y=15, size 680x135 on a 2778x1284 reference screen, scaled proportionally).
        /// </summary>
        public static Rectangle ComputeMobileBounds(Point virtualSize)
        {
            Vector2 viewSize = virtualSize.ToVector2();
            return Mobile.MobileHudMetrics.RefRect(
                viewSize,
                Mobile.MobileHudMetrics.StatusHudRefX,
                Mobile.MobileHudMetrics.StatusHudRefY,
                Mobile.MobileHudMetrics.StatusHudRefWidth,
                Mobile.MobileHudMetrics.StatusHudRefHeight);
        }

        private static Rectangle ComputeAvatarRect(Rectangle frame, bool isMobile)
        {
            if (isMobile)
            {
                int avatarH = Math.Max(20, (int)MathF.Round(frame.Height * (Mobile.MobileHudMetrics.StatusAvatarRefSize / Mobile.MobileHudMetrics.StatusHudRefHeight)));
                int avatarW = Math.Max(20, (int)MathF.Round(avatarH * Mobile.MobileHudMetrics.HeightToWidthAspectFactor));
                int leftPad = Math.Max(2, (int)MathF.Round(frame.Width * (10f / Mobile.MobileHudMetrics.StatusHudRefWidth)));
                int topPad = Math.Max(1, (frame.Height - avatarH) / 2);
                return new Rectangle(frame.X + leftPad, frame.Y + topPad, avatarW, avatarH);
            }

            return new Rectangle(frame.X + PADDING, frame.Y + PADDING, AVATAR_SIZE, AVATAR_SIZE);
        }

        /// <summary>
        /// Computes the virtual-space bounding rectangle for the class avatar box on mobile.
        /// </summary>
        public static Rectangle ComputeMobileAvatarBounds(Point virtualSize)
        {
            return ComputeAvatarRect(ComputeMobileBounds(virtualSize), isMobile: true);
        }

        /// <summary>
        /// Returns true if the raw screen coordinate lands inside this HUD frame on mobile.
        /// </summary>
        public bool ShouldConsumeScreenPoint(Vector2 screenPoint)
        {
            if (!Visible || !Mobile.VirtualJoystickControl.IsSupportedPlatform)
                return false;

            Vector2 vPos = Mobile.VirtualJoystickControl.ScreenToVirtual(screenPoint);
            Rectangle bounds = ComputeMobileBounds(UiScaler.VirtualSize);
            return bounds.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y));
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
            UpdateMobileAvatarTouch();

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

            _orbTime += dt;
            float trailDrop = MathHelper.Clamp(0.45f * dt, 0f, 1f);
            _hpTrail = _hpRatio >= _hpTrail ? _hpRatio : MathF.Max(_hpRatio, _hpTrail - trailDrop);
            _mpTrail = _mpRatio >= _mpTrail ? _mpRatio : MathF.Max(_mpRatio, _mpTrail - trailDrop);
            _hpPulse = MathF.Max(0f, _hpPulse - dt * 2.5f);
            _mpPulse = MathF.Max(0f, _mpPulse - dt * 2.5f);
        }

        private void UpdateMobileAvatarTouch()
        {
            if (!Visible || !Mobile.VirtualJoystickControl.IsSupportedPlatform)
            {
                _activeAvatarTouchId = null;
                _avatarPressed = false;
                _prevMouseLeftDown = false;
                return;
            }

            var touches = MuGame.Instance != null ? MuGame.Instance.Touch : default(Microsoft.Xna.Framework.Input.Touch.TouchCollection);
            var mouse = Microsoft.Xna.Framework.Input.Mouse.GetState();
            bool mouseLeft = mouse.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed;

            if (TextFieldControl.ShouldBlockGameTouch || AvatarInputBlocked?.Invoke() == true || Mobile.MobileInputGuard.IsFrameConsumed)
            {
                _activeAvatarTouchId = null;
                _avatarPressed = false;
                _prevMouseLeftDown = mouseLeft;
                return;
            }

            Rectangle avatarBounds = ComputeMobileAvatarBounds(UiScaler.VirtualSize);
            int? joystickTouchId = Joystick?.ActiveTouchId;
            bool held = false;
            bool fired = false;

            if (touches.Count > 0)
            {
                if (_activeAvatarTouchId.HasValue)
                {
                    if (Mobile.MobileInputGuard.TryFindActiveTouch(touches, _activeAvatarTouchId.Value, out var activeTouch))
                    {
                        Vector2 vPos = Mobile.VirtualJoystickControl.ScreenToVirtual(activeTouch.Position);
                        held = avatarBounds.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y));
                    }
                    else
                    {
                        bool insideOnRelease = true;
                        for (int i = 0; i < touches.Count; i++)
                        {
                            if (touches[i].Id == _activeAvatarTouchId.Value)
                            {
                                Vector2 rel = Mobile.VirtualJoystickControl.ScreenToVirtual(touches[i].Position);
                                insideOnRelease = avatarBounds.Contains((int)MathF.Round(rel.X), (int)MathF.Round(rel.Y));
                                break;
                            }
                        }
                        if (insideOnRelease && _avatarPressed)
                        {
                            fired = true;
                            Mobile.MobileInputGuard.ConsumeTouchUntilRelease(_activeAvatarTouchId.Value, Scene);
                        }
                        _activeAvatarTouchId = null;
                        held = false;
                    }
                }
                else
                {
                    for (int i = 0; i < touches.Count; i++)
                    {
                        var touch = touches[i];
                        if (touch.State != Microsoft.Xna.Framework.Input.Touch.TouchLocationState.Pressed)
                            continue;
                        if (Mobile.MobileInputGuard.IsTouchBlocked(touch.Id))
                            continue;
                        if (joystickTouchId.HasValue && touch.Id == joystickTouchId.Value)
                            continue;

                        Vector2 vPos = Mobile.VirtualJoystickControl.ScreenToVirtual(touch.Position);
                        if (avatarBounds.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                        {
                            _activeAvatarTouchId = touch.Id;
                            held = true;
                            break;
                        }
                    }
                }

                _prevMouseLeftDown = false;
            }
            else
            {
                if (_activeAvatarTouchId.HasValue)
                {
                    if (_avatarPressed)
                        fired = true;
                    _activeAvatarTouchId = null;
                }

                if (!Mobile.MobileInputGuard.IsMouseBlocked)
                {
                    Vector2 vPos = Mobile.VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                    bool inside = avatarBounds.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y));
                    if (mouseLeft)
                    {
                        if (!_prevMouseLeftDown && inside)
                            held = true;
                        else if (_avatarPressed && inside)
                            held = true;
                    }
                    else if (_prevMouseLeftDown && _avatarPressed && inside)
                    {
                        fired = true;
                        Mobile.MobileInputGuard.ConsumeMouseUntilRelease(Scene);
                    }
                }

                _prevMouseLeftDown = mouseLeft;
            }

            _avatarPressed = held;
            if (fired)
                AvatarPressed?.Invoke();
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
                _textSizesDirty = true;
            }

            if (mp != _lastMp || maxMp != _lastMaxMp)
            {
                _lastMp = mp;
                _lastMaxMp = maxMp;
                _mpText = $"{mp} / {maxMp}";
                _mpTargetRatio = maxMp > 0 ? MathHelper.Clamp(mp / (float)maxMp, 0f, 1f) : 0f;
                _textSizesDirty = true;
            }

            if (ag != _lastAg || maxAg != _lastMaxAg)
            {
                _lastAg = ag;
                _lastMaxAg = maxAg;
                _agText = $"{ag} / {maxAg}";
                _agTargetRatio = maxAg > 0 ? MathHelper.Clamp(ag / (float)maxAg, 0f, 1f) : 0f;
                _textSizesDirty = true;
            }

            if (level != _lastLevel)
            {
                _lastLevel = level;
                _levelText = $"Lv.{level}";
                _textSizesDirty = true;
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
            bool isMobile = Mobile.VirtualJoystickControl.IsSupportedPlatform;
            EnsurePortraitTexture(gd, _characterState.Class, gameTime);

            if (_font != null && (_textSizesDirty || !ReferenceEquals(_cachedMeasureFont, _font)))
            {
                _cachedMeasureFont = _font;
                _hpTextSize = _font.MeasureString(_hpText);
                _mpTextSize = _font.MeasureString(_mpText);
                _agTextSize = _font.MeasureString(_agText);
                _levelTextSize = _font.MeasureString(_levelText);
                _textSizesDirty = false;
            }

            Rectangle frame = DisplayRectangle;
            float scale = frame.Width / (float)HUD_WIDTH;
            var avatarRect = ComputeAvatarRect(frame, isMobile);

            if (isMobile)
            {
                EnsureMobileTextures(gd);
                Rectangle frameActual = UiScaler.ToActual(frame);
                float scaleRef = MathF.Max(0.4f, UiScaler.ActualSize.Y / Mobile.MobileHudMetrics.HudReferenceHeight);

                int avatarH = Math.Max(24, (int)MathF.Round(frameActual.Height * (Mobile.MobileHudMetrics.StatusAvatarRefSize / Mobile.MobileHudMetrics.StatusHudRefHeight)));
                int leftPad = Math.Max(3, (int)MathF.Round(frameActual.Width * (10f / Mobile.MobileHudMetrics.StatusHudRefWidth)));
                int topPad = Math.Max(2, (frameActual.Height - avatarH) / 2);
                Rectangle avatarActual = new Rectangle(frameActual.X + leftPad, frameActual.Y + topPad, avatarH, avatarH);

                int gapToBars = Math.Max(4, (int)MathF.Round(frameActual.Width * (14f / Mobile.MobileHudMetrics.StatusHudRefWidth)));
                int rightPad = Math.Max(4, (int)MathF.Round(frameActual.Width * (14f / Mobile.MobileHudMetrics.StatusHudRefWidth)));
                int barH = Math.Max(14, (int)MathF.Round(frameActual.Height * (Mobile.MobileHudMetrics.StatusBarRefHeight / Mobile.MobileHudMetrics.StatusHudRefHeight)));
                int barGap = Math.Max(2, (int)MathF.Round(frameActual.Height * (4f / Mobile.MobileHudMetrics.StatusHudRefHeight)));
                int barX = avatarActual.Right + gapToBars;
                int barW = Math.Max(24, frameActual.Right - rightPad - barX);
                int barY = frameActual.Y + Math.Max(0, (frameActual.Height - (barH * 3 + barGap * 2)) / 2);

                if (Mobile.OrnateHudSkin.IsModernEnabled)
                {
                    DrawModernMobileHud(sb, pixel, gd, frameActual, avatarActual, barX, barW, rightPad, scaleRef);
                    return;
                }

                using (new SpriteBatchScope(
                    sb,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.LinearClamp,
                    DepthStencilState.None,
                    RasterizerState.CullNone,
                    null,
                    UiScaler.GetNativeUiTransform(GraphicsDevice)))
                {
                    DrawMobileFrame(sb, pixel, frameActual, scaleRef);
                    DrawMobileAvatarBox(sb, pixel, avatarActual);

                    DrawMobileResourceBar(
                        sb, pixel,
                        new Rectangle(barX, barY, barW, barH),
                        _hpRatio, _hpText, _hpTextSize, scaleRef,
                        _mobileHpGradient);

                    DrawMobileResourceBar(
                        sb, pixel,
                        new Rectangle(barX, barY + barH + barGap, barW, barH),
                        _mpRatio, _mpText, _mpTextSize, scaleRef,
                        _mobileMpGradient);

                    DrawMobileResourceBar(
                        sb, pixel,
                        new Rectangle(barX, barY + (barH + barGap) * 2, barW, barH),
                        _agRatio, _agText, _agTextSize, scaleRef,
                        _mobileSpGradient);
                }
                return;
            }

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
                int barGap = BAR_GAP;
                int barH = BAR_HEIGHT;
                int barX = avatarRect.Right + PADDING;
                int barW = Math.Max(20, frame.Right - PADDING - barX);
                int barY = frame.Y + PADDING + Math.Max(0, (avatarRect.Height - (barH * 3 + barGap * 2)) / 2);

                DrawFrame(sb, pixel, frame);

                DrawAvatarBox(sb, pixel, avatarRect, scale, isMobile: false);

                DrawResourceBar(
                    sb, pixel,
                    new Rectangle(barX, barY, barW, barH),
                    _hpRatio, _hpText, _hpTextSize, scale,
                    Theme.HpTrack, Theme.HpTop, Theme.HpBottom, Theme.HpHighlight);

                DrawResourceBar(
                    sb, pixel,
                    new Rectangle(barX, barY + barH + barGap, barW, barH),
                    _mpRatio, _mpText, _mpTextSize, scale,
                    Theme.MpTrack, Theme.MpTop, Theme.MpBottom, Theme.MpHighlight);

                DrawResourceBar(
                    sb, pixel,
                    new Rectangle(barX, barY + (barH + barGap) * 2, barW, barH),
                    _agRatio, _agText, _agTextSize, scale,
                    Theme.AgTrack, Theme.AgTop, Theme.AgBottom, Theme.AgHighlight);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private static GraphicsDevice? _mobileTexDevice;
        private static Texture2D? _mobilePanelTex;
        private static Texture2D? _mobilePanelBorderTex;
        private static Texture2D? _mobileAvatarCutoutTex;
        private static Texture2D? _mobileBarTrackTex;
        private static Texture2D? _mobileBarBorderTex;
        private static Texture2D? _mobileBarCutoutTex;
        private static Texture2D? _mobileHpGradient;
        private static Texture2D? _mobileMpGradient;
        private static Texture2D? _mobileSpGradient;

        private static readonly Color MobilePanelBorderColor = Color.FromNonPremultiplied(255, 255, 255, 42);
        private static readonly Color MobileBarBorderColor = Color.FromNonPremultiplied(255, 255, 255, 38);

        private static void EnsureMobileTextures(GraphicsDevice gd)
        {
            if (gd == null || gd.IsDisposed)
                return;

            if (_mobileTexDevice == gd &&
                _mobilePanelTex != null && !_mobilePanelTex.IsDisposed &&
                _mobilePanelBorderTex != null && !_mobilePanelBorderTex.IsDisposed &&
                _mobileAvatarCutoutTex != null && !_mobileAvatarCutoutTex.IsDisposed &&
                _mobileBarTrackTex != null && !_mobileBarTrackTex.IsDisposed &&
                _mobileBarBorderTex != null && !_mobileBarBorderTex.IsDisposed &&
                _mobileBarCutoutTex != null && !_mobileBarCutoutTex.IsDisposed &&
                _mobileHpGradient != null && !_mobileHpGradient.IsDisposed &&
                _mobileMpGradient != null && !_mobileMpGradient.IsDisposed &&
                _mobileSpGradient != null && !_mobileSpGradient.IsDisposed)
            {
                return;
            }

            _mobilePanelTex?.Dispose();
            _mobilePanelBorderTex?.Dispose();
            _mobileAvatarCutoutTex?.Dispose();
            _mobileBarTrackTex?.Dispose();
            _mobileBarBorderTex?.Dispose();
            _mobileBarCutoutTex?.Dispose();
            _mobileHpGradient?.Dispose();
            _mobileMpGradient?.Dispose();
            _mobileSpGradient?.Dispose();

            _mobilePanelTex = Mobile.MobileHudTheme.CreateRoundedRectTexture(gd, 512, 128, 22f);
            _mobilePanelBorderTex = Mobile.MobileHudTheme.CreateRoundedRectBorderTexture(gd, 512, 128, 22f, 3.5f);
            _mobileAvatarCutoutTex = CreateInvertedRoundedMask(gd, 128, 128, 14f);
            _mobileBarTrackTex = Mobile.MobileHudTheme.CreateRoundedRectTexture(gd, 256, 64, 12f);
            _mobileBarBorderTex = Mobile.MobileHudTheme.CreateRoundedRectBorderTexture(gd, 256, 64, 12f, 2.5f);
            _mobileBarCutoutTex = CreateInvertedRoundedMask(gd, 256, 64, 12f);
            _mobileHpGradient = Mobile.MobileHudTheme.CreateVerticalGradientTexture(gd, 32, Mobile.MobileHudTheme.HpTop, Mobile.MobileHudTheme.HpBottom);
            _mobileMpGradient = Mobile.MobileHudTheme.CreateVerticalGradientTexture(gd, 32, Mobile.MobileHudTheme.MpTop, Mobile.MobileHudTheme.MpBottom);
            _mobileSpGradient = Mobile.MobileHudTheme.CreateVerticalGradientTexture(gd, 32, Mobile.MobileHudTheme.SpTop, Mobile.MobileHudTheme.SpBottom);
            _mobileTexDevice = gd;
        }

        private static Texture2D CreateInvertedRoundedMask(GraphicsDevice gd, int width, int height, float radius)
        {
            var pixels = new Color[width * height];
            float halfW = (width - 1) * 0.5f;
            float halfH = (height - 1) * 0.5f;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float d = Mobile.MobileHudTheme.SdRoundedBox(x - halfW, y - halfH, halfW - 0.5f, halfH - 0.5f, radius);
                    float outside = Math.Clamp(d + 0.5f, 0f, 1f);
                    pixels[y * width + x] = Mobile.MobileHudTheme.AlphaPixel(outside);
                }
            }

            return Mobile.MobileHudTheme.CreateMipmappedTexture(gd, width, height, pixels);
        }

        private void DrawMobileFrame(SpriteBatch sb, Texture2D pixel, Rectangle frame, float scaleRef)
        {
            int shadowOff = Math.Max(1, (int)MathF.Round(Mobile.MobileHudTheme.ShadowOffsetY * scaleRef));
            var shadowRect = new Rectangle(frame.X, frame.Y + shadowOff, frame.Width, frame.Height);
            if (_mobilePanelTex != null)
            {
                sb.Draw(_mobilePanelTex, shadowRect, Mobile.MobileHudTheme.PanelShadow * Alpha);
                sb.Draw(_mobilePanelTex, frame, Mobile.MobileHudTheme.PanelBg * Alpha);
                if (_mobilePanelBorderTex != null)
                    sb.Draw(_mobilePanelBorderTex, frame, MobilePanelBorderColor * Alpha);
            }
            else
            {
                sb.Draw(pixel, shadowRect, Mobile.MobileHudTheme.PanelShadow * Alpha);
                sb.Draw(pixel, frame, Mobile.MobileHudTheme.PanelBg * Alpha);
            }
        }

        private void DrawModernMobileHud(
            SpriteBatch sb,
            Texture2D pixel,
            GraphicsDevice gd,
            Rectangle frameActual,
            Rectangle avatarActual,
            int barX,
            int barW,
            int rightPad,
            float scaleRef)
        {
            Mobile.OrnateHudSkin.Preload();
            Matrix nativeTransform = UiScaler.GetNativeUiTransform(gd);

            // Compute two equal liquid orbs (HP red + MP blue) with padding for ornate metal rings.
            int orbPad = Math.Max(4, (int)MathF.Round(frameActual.Height * 0.13f));
            int maxOrbByHeight = Math.Max(28, frameActual.Height - orbPad * 2);
            int maxOrbByWidth = Math.Max(28, (int)MathF.Round(barW * 0.25f));
            int orbSize = Math.Min(maxOrbByHeight, maxOrbByWidth);
            int orbGap = Math.Max(6, (int)MathF.Round(orbSize * 0.28f));
            int orbY = frameActual.Y + (frameActual.Height - orbSize) / 2;

            var hpOrbRect = new Rectangle(barX + Math.Max(2, orbPad / 2), orbY, orbSize, orbSize);
            var mpOrbRect = new Rectangle(hpOrbRect.Right + orbGap, orbY, orbSize, orbSize);

            int infoX = mpOrbRect.Right + Math.Max(8, (int)MathF.Round(12f * scaleRef));
            int infoW = Math.Max(40, frameActual.Right - rightPad - infoX);

            // Pass 1: Ornate dark gilded backing plate + portrait + level badge.
            using (new SpriteBatchScope(
                sb,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                nativeTransform))
            {
                int shadowOff = Math.Max(1, (int)MathF.Round(Mobile.MobileHudTheme.ShadowOffsetY * scaleRef));
                var shadowRect = new Rectangle(frameActual.X, frameActual.Y + shadowOff, frameActual.Width, frameActual.Height);
                sb.Draw(pixel, shadowRect, Mobile.MobileHudTheme.PanelShadow * Alpha);
                sb.Draw(pixel, frameActual, Mobile.OrnateHudSkin.PanelTint * Alpha);

                // Subtle portrait frame inside avatarActual
                sb.Draw(pixel, avatarActual, Mobile.MobileHudTheme.BarTrackNeutral * Alpha);
                if (_portraitTexture != null && !_portraitTexture.IsDisposed)
                {
                    sb.Draw(_portraitTexture, avatarActual, Color.White * Alpha);
                }
                if (_avatarPressed)
                {
                    sb.Draw(pixel, avatarActual, Mobile.MobileHudTheme.GoldText * (0.22f * Alpha));
                }
                UiDrawHelper.DrawBorder(sb, avatarActual, Mobile.OrnateHudSkin.GoldRim * (0.85f * Alpha), Math.Max(1, (int)MathF.Round(1.5f * scaleRef)));

                if (_font != null && !string.IsNullOrEmpty(_levelText))
                {
                    float lvScale = Math.Clamp((avatarActual.Height * 0.22f) / MathF.Max(_font.LineSpacing, 1f), 0.28f, 0.90f);
                    Vector2 lvSize = _levelTextSize * lvScale;
                    int pillPadX = Math.Max(4, (int)MathF.Round(5f * scaleRef));
                    int pillH = Math.Max(12, (int)MathF.Round(lvSize.Y + 3f * scaleRef));
                    int pillW = Math.Min(avatarActual.Width, (int)MathF.Round(lvSize.X) + pillPadX * 2);
                    var pillRect = new Rectangle(avatarActual.X + (avatarActual.Width - pillW) / 2, avatarActual.Bottom - pillH - 1, pillW, pillH);
                    sb.Draw(pixel, pillRect, Theme.LevelPillBg * Alpha);
                    UiDrawHelper.DrawBorder(sb, pillRect, Mobile.OrnateHudSkin.GoldDim * Alpha, 1);
                    Vector2 lvPos = new(
                        MathF.Round(pillRect.X + (pillRect.Width - lvSize.X) * 0.5f),
                        MathF.Round(pillRect.Y + (pillRect.Height - lvSize.Y) * 0.5f));
                    sb.DrawString(_font, _levelText, lvPos, Theme.TextGold * Alpha, 0f, Vector2.Zero, lvScale, SpriteEffects.None, 0f);
                }

                Mobile.OrnateHudSkin.DrawOrnateFrameOverlay(sb, frameActual, scaleRef, Alpha);
            }

            // Pass 2: Liquid shader HP & MP orbs (each manages its own SpriteBatchScope with HudOrb.fx).
            HudOrb.Draw(sb, hpOrbRect, _hpRatio, _hpTrail, HudOrb.Health, _hpPulse, _orbTime, Alpha, nativeTransform);
            HudOrb.Draw(sb, mpOrbRect, _mpRatio, _mpTrail, HudOrb.Mana, _mpPulse, _orbTime, Alpha, nativeTransform);

            // Pass 3: Ornate orb rings, crisp numeric readouts, and gilded AG bar.
            using (new SpriteBatchScope(
                sb,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                nativeTransform))
            {
                Mobile.OrnateHudSkin.DrawOrnateOrbRing(sb, hpOrbRect, Alpha);
                Mobile.OrnateHudSkin.DrawOrnateOrbRing(sb, mpOrbRect, Alpha);

                if (_font != null)
                {
                    float tagScale = Math.Clamp((orbSize * 0.24f) / MathF.Max(_font.LineSpacing, 1f), 0.26f, 0.72f);
                    DrawCenteredShadowText(sb, _font, "HP", hpOrbRect, tagScale, Color.White * Alpha);
                    DrawCenteredShadowText(sb, _font, "MP", mpOrbRect, tagScale, Color.White * Alpha);
                }

                int rowGap = Math.Max(3, (int)MathF.Round(5f * scaleRef));
                int barH = Math.Max(14, (int)MathF.Round(frameActual.Height * 0.24f));
                int totalInfoH = barH * 3 + rowGap * 2;
                int infoY = frameActual.Y + Math.Max(0, (frameActual.Height - totalInfoH) / 2);

                DrawOrnateMiniReadout(sb, pixel, new Rectangle(infoX, infoY, infoW, barH), _hpText, _hpTextSize, _hpRatio, Theme.HpTop, Theme.HpLabel, scaleRef);
                DrawOrnateMiniReadout(sb, pixel, new Rectangle(infoX, infoY + barH + rowGap, infoW, barH), _mpText, _mpTextSize, _mpRatio, Theme.MpTop, Theme.MpLabel, scaleRef);
                DrawOrnateMiniReadout(sb, pixel, new Rectangle(infoX, infoY + (barH + rowGap) * 2, infoW, barH), _agText, _agTextSize, _agRatio, Theme.AgTop, Theme.AgLabel, scaleRef);
            }
        }

        private void DrawOrnateMiniReadout(SpriteBatch sb, Texture2D pixel, Rectangle rect, string valueText, Vector2 rawSize, float ratio, Color fillColor, Color labelColor, float scaleRef)
        {
            sb.Draw(pixel, rect, Color.FromNonPremultiplied(10, 9, 8, 220) * Alpha);
            int innerPad = 1;
            int fillW = (int)MathF.Round(Math.Max(0, rect.Width - innerPad * 2) * MathHelper.Clamp(ratio, 0f, 1f));
            if (fillW > 0)
            {
                sb.Draw(pixel, new Rectangle(rect.X + innerPad, rect.Y + innerPad, fillW, Math.Max(1, rect.Height - innerPad * 2)), fillColor * (0.78f * Alpha));
            }
            UiDrawHelper.DrawBorder(sb, rect, Mobile.OrnateHudSkin.GoldDim * (0.85f * Alpha), 1);

            if (_font == null)
                return;

            float maxH = Math.Max(8f, rect.Height - 2f);
            float maxW = Math.Max(16f, rect.Width - 10f * scaleRef);
            float s = MathF.Min(maxH / MathF.Max(rawSize.Y, 1f) * 0.85f, maxW / MathF.Max(rawSize.X, 1f));
            s = Math.Clamp(s, 0.22f, 0.88f);
            Vector2 sz = rawSize * s;
            Vector2 pos = new(
                MathF.Round(rect.X + (rect.Width - sz.X) * 0.5f),
                MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));
            sb.DrawString(_font, valueText, pos + Vector2.One, Color.Black * (0.90f * Alpha), 0f, Vector2.Zero, s, SpriteEffects.None, 0f);
            sb.DrawString(_font, valueText, pos, labelColor * Alpha, 0f, Vector2.Zero, s, SpriteEffects.None, 0f);
        }

        private static void DrawCenteredShadowText(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, float scale, Color color)
        {
            Vector2 sz = font.MeasureString(text) * scale;
            Vector2 pos = new(
                MathF.Round(rect.X + (rect.Width - sz.X) * 0.5f),
                MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));
            sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.90f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawMobileAvatarBox(SpriteBatch sb, Texture2D pixel, Rectangle avatarRect)
        {
            sb.Draw(pixel, avatarRect, Mobile.MobileHudTheme.BarTrackNeutral * Alpha);

            if (_portraitTexture != null && !_portraitTexture.IsDisposed)
            {
                sb.Draw(_portraitTexture, avatarRect, Color.White * Alpha);
            }

            if (_avatarPressed)
            {
                sb.Draw(pixel, avatarRect, Mobile.MobileHudTheme.GoldText * (0.20f * Alpha));
            }

            // Mask outer square corners with panel background color so portrait looks cleanly rounded.
            if (_mobileAvatarCutoutTex != null)
            {
                sb.Draw(_mobileAvatarCutoutTex, avatarRect, Mobile.MobileHudTheme.PanelBg * Alpha);
            }
        }

        private void DrawMobileResourceBar(
            SpriteBatch sb,
            Texture2D pixel,
            Rectangle rect,
            float ratio,
            string valueText,
            Vector2 rawValueSize,
            float scaleRef,
            Texture2D? gradientTex)
        {
            if (_mobileBarTrackTex != null)
                sb.Draw(_mobileBarTrackTex, rect, Mobile.MobileHudTheme.BarTrackNeutral * Alpha);
            else
                sb.Draw(pixel, rect, Mobile.MobileHudTheme.BarTrackNeutral * Alpha);

            int fillWidth = (int)MathF.Round(rect.Width * MathHelper.Clamp(ratio, 0f, 1f));
            if (fillWidth > 0 && gradientTex != null)
            {
                sb.Draw(gradientTex, new Rectangle(rect.X, rect.Y, fillWidth, rect.Height), Color.White * Alpha);
            }

            // Mask corners cleanly to match the rounded track, then draw subtle rounded border.
            if (_mobileBarCutoutTex != null)
                sb.Draw(_mobileBarCutoutTex, rect, Mobile.MobileHudTheme.PanelBg * Alpha);
            if (_mobileBarBorderTex != null)
                sb.Draw(_mobileBarBorderTex, rect, MobileBarBorderColor * Alpha);

            if (_font == null)
                return;

            // Compact bar value text (~70% of previous size), sharply centered inside the rounded bar.
            float maxTextW = MathF.Max(14f, rect.Width - 12f * scaleRef);
            float targetTextH = MathF.Max(8f, rect.Height * 0.50f);
            float valueScale = rawValueSize.Y > 0f ? targetTextH / rawValueSize.Y : 0.42f;
            valueScale = Math.Clamp(valueScale, 0.24f, 1.10f);
            Vector2 valueSize = rawValueSize * valueScale;

            if (valueSize.X > maxTextW && valueSize.X > 0f)
            {
                valueScale *= maxTextW / valueSize.X;
                valueSize = rawValueSize * valueScale;
            }

            Vector2 valuePos = new(
                MathF.Round(rect.X + (rect.Width - valueSize.X) * 0.5f),
                MathF.Round(rect.Y + (rect.Height - valueSize.Y) * 0.5f));

            Color textCol = Mobile.MobileHudTheme.White * Alpha;
            Color shadowCol = Color.Black * (0.65f * Alpha);
            float shadowOff = MathF.Max(1f, MathF.Round(1f * scaleRef));
            sb.DrawString(_font, valueText, valuePos + new Vector2(shadowOff, shadowOff), shadowCol, 0f, Vector2.Zero, valueScale, SpriteEffects.None, 0f);
            sb.DrawString(_font, valueText, valuePos, textCol, 0f, Vector2.Zero, valueScale, SpriteEffects.None, 0f);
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

        private void DrawAvatarBox(SpriteBatch sb, Texture2D pixel, Rectangle avatarRect, float uiScale, bool isMobile)
        {
            sb.Draw(pixel, avatarRect, Theme.BorderOuter * Alpha);

            var borderRect = new Rectangle(avatarRect.X + 1, avatarRect.Y + 1, avatarRect.Width - 2, avatarRect.Height - 2);
            sb.Draw(pixel, borderRect, Theme.SlotBg * Alpha);

            var imgRect = new Rectangle(avatarRect.X + 2, avatarRect.Y + 2, Math.Max(1, avatarRect.Width - 4), Math.Max(1, avatarRect.Height - 4));
            if (_portraitTexture != null && !_portraitTexture.IsDisposed)
            {
                sb.Draw(_portraitTexture, imgRect, Color.White * Alpha);
            }

            if (_avatarPressed)
            {
                sb.Draw(pixel, borderRect, Theme.Accent * (0.28f * Alpha));
            }

            Color borderColor = _avatarPressed
                ? Theme.Accent * Alpha
                : Theme.AccentDim * (0.9f * Alpha);
            UiDrawHelper.DrawBorder(sb, borderRect, borderColor, 1);

            // Level badge anchored along bottom inside edge of avatar box (desktop only).
            if (!isMobile && _font != null)
            {
                int pillH = Math.Max(10, (int)MathF.Round(13f * uiScale));
                var pillRect = new Rectangle(avatarRect.X + 2, avatarRect.Bottom - pillH - 2, Math.Max(1, avatarRect.Width - 4), pillH);
                sb.Draw(pixel, pillRect, Theme.LevelPillBg * Alpha);

                float scale = LEVEL_SCALE * uiScale;
                Vector2 textSize = _levelTextSize * scale;
                float maxTextW = MathF.Max(4f, pillRect.Width - 4f);
                if (textSize.X > maxTextW && textSize.X > 0f)
                {
                    scale *= maxTextW / textSize.X;
                    textSize = _levelTextSize * scale;
                }

                Vector2 pos = new(
                    pillRect.X + (pillRect.Width - textSize.X) * 0.5f,
                    pillRect.Y + (pillRect.Height - textSize.Y) * 0.5f);

                sb.DrawString(_font, _levelText, pos + Vector2.One, Color.Black * (0.9f * Alpha), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                sb.DrawString(_font, _levelText, pos, Theme.TextGold * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private void DrawResourceBar(
            SpriteBatch sb,
            Texture2D pixel,
            Rectangle rect,
            float ratio,
            string valueText,
            Vector2 rawValueSize,
            float uiScale,
            Color trackColor,
            Color fillTop,
            Color fillBottom,
            Color highlight)
        {
            // Outer dark border
            sb.Draw(pixel, rect, Theme.BorderOuter * Alpha);

            var inner = new Rectangle(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2));
            sb.Draw(pixel, inner, trackColor * Alpha);

            int fillWidth = (int)MathF.Round(inner.Width * MathHelper.Clamp(ratio, 0f, 1f));
            if (fillWidth > 0)
            {
                int topH = Math.Max(1, inner.Height / 2);
                int bottomH = Math.Max(0, inner.Height - topH);

                sb.Draw(pixel, new Rectangle(inner.X, inner.Y, fillWidth, topH), fillTop * Alpha);
                if (bottomH > 0)
                    sb.Draw(pixel, new Rectangle(inner.X, inner.Y + topH, fillWidth, bottomH), fillBottom * Alpha);
                sb.Draw(pixel, new Rectangle(inner.X, inner.Y, fillWidth, 1), highlight * Alpha);
            }

            // Subtle inner bottom rim for depth
            sb.Draw(pixel, new Rectangle(inner.X, inner.Bottom - 1, inner.Width, 1), Color.Black * (0.38f * Alpha));

            if (_font == null)
                return;

            // Center "current / max" cleanly across the full bar width with crisp shadow outline.
            float maxTextW = MathF.Max(14f, inner.Width - 6f);
            float maxTextH = MathF.Max(6f, inner.Height - 1f);
            float valueScale = VALUE_SCALE * Math.Max(0.82f, uiScale);
            Vector2 valueSize = rawValueSize * valueScale;

            if (valueSize.X > maxTextW && valueSize.X > 0f)
            {
                valueScale *= maxTextW / valueSize.X;
                valueSize = rawValueSize * valueScale;
            }
            if (valueSize.Y > maxTextH && valueSize.Y > 0f)
            {
                valueScale *= maxTextH / valueSize.Y;
                valueSize = rawValueSize * valueScale;
            }

            Vector2 valuePos = new(
                inner.X + (inner.Width - valueSize.X) * 0.5f,
                inner.Y + (inner.Height - valueSize.Y) * 0.5f);

            Color outline = Color.Black * (0.88f * Alpha);
            sb.DrawString(_font, valueText, valuePos + new Vector2(-1f, 0f), outline, 0f, Vector2.Zero, valueScale, SpriteEffects.None, 0f);
            sb.DrawString(_font, valueText, valuePos + new Vector2(1f, 0f), outline, 0f, Vector2.Zero, valueScale, SpriteEffects.None, 0f);
            sb.DrawString(_font, valueText, valuePos + new Vector2(0f, -1f), outline, 0f, Vector2.Zero, valueScale, SpriteEffects.None, 0f);
            sb.DrawString(_font, valueText, valuePos + new Vector2(0f, 1f), outline, 0f, Vector2.Zero, valueScale, SpriteEffects.None, 0f);
            sb.DrawString(_font, valueText, valuePos, Theme.TextWhite * Alpha, 0f, Vector2.Zero, valueScale, SpriteEffects.None, 0f);
        }

        private void EnsurePortraitTexture(GraphicsDevice gd, CharacterClassNumber charClass, GameTime gameTime)
        {
            ResetPortraitCacheIfDeviceChanged(gd);

            int classKey = (int)charClass;
            if (_portraitDevice != gd || !_hasPortraitClass || _lastClass != charClass)
            {
                _portraitDevice = gd;
                _lastClass = charClass;
                _hasPortraitClass = true;
                _usingStaticHeadPortrait = false;
                _nextHeadCaptureAttemptTime = 0;
                _portraitTexture = null;
            }

            if (_staticHeadPortraits.TryGetValue(classKey, out var staticHead) && staticHead != null && !staticHead.IsDisposed)
            {
                _portraitTexture = staticHead;
                _usingStaticHeadPortrait = true;
                return;
            }

            double now = gameTime?.TotalGameTime.TotalSeconds ?? 0;
            if (!_usingStaticHeadPortrait && now >= _nextHeadCaptureAttemptTime)
            {
                _nextHeadCaptureAttemptTime = now + HeadCaptureRetryIntervalSeconds;
                var hero = (MuGame.Instance?.ActiveScene as GameScene)?.Hero;
                var captured = TryCaptureStaticHeadPortrait(gd, hero, charClass);
                if (captured != null)
                {
                    _portraitTexture = captured;
                    _usingStaticHeadPortrait = true;
                    return;
                }
            }

            if (_portraitTexture == null || _portraitTexture.IsDisposed)
            {
                _portraitTexture = GetOrCreatePortraitTexture(gd, charClass, PortraitCacheSize);
            }
        }

        private static bool HasAnyReadyMesh(ModelObject? part)
            => part != null && !part.Hidden && part.Visible && part.Model?.Meshes != null && part.Model.Meshes.Length > 0;

        private static void ResetPortraitCacheIfDeviceChanged(GraphicsDevice gd)
        {
            if (_portraitCacheDevice == gd)
                return;

            foreach (var tex in _portraitCache.Values)
            {
                if (tex != null && !tex.IsDisposed)
                    tex.Dispose();
            }
            _portraitCache.Clear();

            foreach (var rt in _staticHeadPortraits.Values)
            {
                if (rt != null && !rt.IsDisposed)
                    rt.Dispose();
            }
            _staticHeadPortraits.Clear();
            _lastHeadFailureReasons.Clear();

            _portraitCacheDevice = gd;
        }

        private static void LogPortraitFailure(int classKey, CharacterClassNumber charClass, string reason)
        {
            if (_lastHeadFailureReasons.TryGetValue(classKey, out var prev) && prev == reason)
                return;

            _lastHeadFailureReasons[classKey] = reason;
            MuGame.DiagnosticLog?.Invoke($"[AvatarPortrait] Failed for {charClass} (key {classKey}): {reason}");
        }

        private static string DescribePart(string name, ModelObject? part)
        {
            if (part == null)
                return $"{name}:null";

            return $"{name}:(vis={part.Visible},hid={part.Hidden},mdl={part.Model != null},meshes={part.Model?.Meshes?.Length ?? 0},status={part.Status})";
        }

        private static RenderTarget2D? CreateHeadRenderTarget(GraphicsDevice gd, int size, int classKey, CharacterClassNumber charClass)
        {
            DepthFormat[] formats = { DepthFormat.Depth24, DepthFormat.Depth24Stencil8, DepthFormat.Depth16 };
            Exception? lastEx = null;
            for (int i = 0; i < formats.Length; i++)
            {
                try
                {
                    return new RenderTarget2D(gd, size, size, false, SurfaceFormat.Color, formats[i]);
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    LogPortraitFailure(classKey, charClass, $"RenderTarget2D({size}x{size}, {formats[i]}) threw {ex.GetType().Name}: {ex.Message}");
                }
            }

            if (lastEx != null)
            {
                LogPortraitFailure(classKey, charClass, $"All RenderTarget2D depth formats failed: {lastEx.GetType().Name}: {lastEx.Message}");
            }
            return null;
        }

        private static RenderTarget2D? TryCaptureStaticHeadPortrait(GraphicsDevice gd, HeroObject? hero, CharacterClassNumber charClass)
        {
            int classKey = (int)charClass;
            if (_staticHeadPortraits.TryGetValue(classKey, out var existing) && existing != null && !existing.IsDisposed)
                return existing;

            if (gd == null || gd.IsDisposed)
            {
                LogPortraitFailure(classKey, charClass, "GraphicsDevice is null or disposed.");
                return null;
            }

            if (hero == null)
            {
                LogPortraitFailure(classKey, charClass, "Hero is null.");
                return null;
            }

            if (hero.Status != GameControlStatus.Ready)
            {
                LogPortraitFailure(classKey, charClass, $"Hero status is {hero.Status} (waiting for Ready).");
                return null;
            }

            // Player.bmd is a skeleton whose visible meshes live in Helm, HelmMask, and Armor.
            // Check readiness across all head/upper-body parts instead of requiring hero.Model.Meshes.Length > 0.
            bool anyPartReady =
                HasAnyReadyMesh(hero) ||
                HasAnyReadyMesh(hero.Helm) ||
                HasAnyReadyMesh(hero.HelmMask) ||
                HasAnyReadyMesh(hero.Armor);
            if (!anyPartReady)
            {
                LogPortraitFailure(
                    classKey,
                    charClass,
                    $"No ready head/body meshes yet. {DescribePart("hero", hero)}, {DescribePart("helm", hero.Helm)}, {DescribePart("mask", hero.HelmMask)}, {DescribePart("armor", hero.Armor)}");
                return null;
            }

            var gm = GraphicsManager.Instance;
            var alphaEffect = gm?.AlphaTestEffect3D;
            var basicEffect = gm?.BasicEffect3D;
            if (alphaEffect == null && basicEffect == null)
            {
                LogPortraitFailure(classKey, charClass, "AlphaTestEffect3D and BasicEffect3D are both null.");
                return null;
            }

            float det = hero.WorldPosition.Determinant();
            if (float.IsNaN(det) || float.IsInfinity(det) || MathF.Abs(det) < 1e-6f)
            {
                LogPortraitFailure(classKey, charClass, $"Hero.WorldPosition is not invertible (det={det}).");
                return null;
            }

            var rt = CreateHeadRenderTarget(gd, StaticHeadPortraitSize, classKey, charClass);
            if (rt == null)
                return null;

            var sb = gm?.Sprite;
            var prevTargets = gd.GetRenderTargets();
            var prevBlend = gd.BlendState;
            var prevDepth = gd.DepthStencilState;
            var prevRaster = gd.RasterizerState;
            var prevSampler = gd.SamplerStates[0];
            Matrix prevAlphaW = alphaEffect != null ? alphaEffect.World : Matrix.Identity;
            Matrix prevAlphaV = alphaEffect != null ? alphaEffect.View : Matrix.Identity;
            Matrix prevAlphaP = alphaEffect != null ? alphaEffect.Projection : Matrix.Identity;
            Matrix prevBasicW = basicEffect != null ? basicEffect.World : Matrix.Identity;
            Matrix prevBasicV = basicEffect != null ? basicEffect.View : Matrix.Identity;
            Matrix prevBasicP = basicEffect != null ? basicEffect.Projection : Matrix.Identity;

            bool wasInBatch = SpriteBatchScope.BatchIsBegun;
            if (wasInBatch && sb != null)
            {
                sb.End();
            }

            bool drawnAny = false;
            Vector3 headLocal = new(0f, 0f, 130f);
            bool drewHero = false, drewArmor = false, drewHelm = false, drewHelmMask = false;
            Exception? renderException = null;

            try
            {
                gd.SetRenderTarget(rt);
                GetClassPalette(charClass, out Color bgCenter, out _, out _);
                gd.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, bgCenter * 0.55f, 1f, 0);
                gd.SamplerStates[0] = GraphicsManager.GetQualityLinearSamplerState();

                var bones = hero.GetBoneTransforms();
                int headIdx = hero.HeadBoneIndex;
                if (bones != null && headIdx >= 0 && headIdx < bones.Length)
                {
                    Vector3 candidate = bones[headIdx].Translation;
                    if (!float.IsNaN(candidate.X) && !float.IsNaN(candidate.Y) && !float.IsNaN(candidate.Z) &&
                        !float.IsInfinity(candidate.X) && !float.IsInfinity(candidate.Y) && !float.IsInfinity(candidate.Z) &&
                        candidate.LengthSquared() > 1f)
                    {
                        headLocal = candidate;
                    }
                }

                Vector3 target = headLocal + new Vector3(0f, 0f, 8f);
                const float dist = 108f;
                Matrix view = Matrix.CreateLookAt(
                    target + new Vector3(0f, -dist, 4f),
                    target,
                    Vector3.UnitZ);
                Matrix projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(26f), 1f, 10f, 600f);

                if (alphaEffect != null)
                {
                    alphaEffect.View = view;
                    alphaEffect.Projection = projection;
                }
                if (basicEffect != null)
                {
                    basicEffect.View = view;
                    basicEffect.Projection = projection;
                }

                Matrix invHeroWorld = Matrix.Invert(hero.WorldPosition);
                drewHero = DrawPreviewPart(gd, alphaEffect, basicEffect, hero, invHeroWorld);
                drewArmor = DrawPreviewPart(gd, alphaEffect, basicEffect, hero.Armor, invHeroWorld);
                drewHelm = DrawPreviewPart(gd, alphaEffect, basicEffect, hero.Helm, invHeroWorld);
                drewHelmMask = DrawPreviewPart(gd, alphaEffect, basicEffect, hero.HelmMask, invHeroWorld);
                drawnAny = drewHero || drewArmor || drewHelm || drewHelmMask;
            }
            catch (Exception ex)
            {
                renderException = ex;
                drawnAny = false;
            }
            finally
            {
                if (alphaEffect != null)
                {
                    alphaEffect.World = prevAlphaW;
                    alphaEffect.View = prevAlphaV;
                    alphaEffect.Projection = prevAlphaP;
                }
                if (basicEffect != null)
                {
                    basicEffect.World = prevBasicW;
                    basicEffect.View = prevBasicV;
                    basicEffect.Projection = prevBasicP;
                }

                gd.SetRenderTargets(prevTargets);
                gd.BlendState = prevBlend;
                gd.DepthStencilState = prevDepth;
                gd.RasterizerState = prevRaster;
                gd.SamplerStates[0] = prevSampler;

                if (wasInBatch && sb != null)
                {
                    sb.Begin(
                        SpriteSortMode.Deferred,
                        BlendState.AlphaBlend,
                        SamplerState.LinearClamp,
                        DepthStencilState.None,
                        RasterizerState.CullNone,
                        null,
                        UiScaler.SpriteTransform);
                }
            }

            if (renderException != null)
            {
                rt.Dispose();
                LogPortraitFailure(classKey, charClass, $"3D head render threw {renderException.GetType().Name}: {renderException.Message}");
                return null;
            }

            if (!drawnAny)
            {
                rt.Dispose();
                LogPortraitFailure(
                    classKey,
                    charClass,
                    $"DrawForPreview drew 0 meshes. headLocal={headLocal}, " +
                    $"{DescribePart("hero", hero)}, {DescribePart("armor", hero.Armor)}, " +
                    $"{DescribePart("helm", hero.Helm)}, {DescribePart("helmMask", hero.HelmMask)}");
                return null;
            }

            _staticHeadPortraits[classKey] = rt;
            _lastHeadFailureReasons.Remove(classKey);
            MuGame.DiagnosticLog?.Invoke(
                $"[AvatarPortrait] Cached static 3D head for {charClass} (key {classKey}, {StaticHeadPortraitSize}x{StaticHeadPortraitSize}), " +
                $"headLocal={headLocal}, parts=(hero:{drewHero}, armor:{drewArmor}, helm:{drewHelm}, mask:{drewHelmMask})");
            return rt;
        }

        private static bool DrawPreviewPart(
            GraphicsDevice gd,
            AlphaTestEffect? alphaEffect,
            BasicEffect? basicEffect,
            ModelObject? part,
            in Matrix invHeroWorld)
        {
            if (part == null || part.Hidden || !part.Visible)
                return false;

            Matrix relWorld = part.WorldPosition * invHeroWorld;
            return part.DrawForPreview(gd, alphaEffect, basicEffect, relWorld);
        }

        /// <summary>
        /// Returns a cached static portrait texture for the given class (created once per GraphicsDevice).
        /// Prefers the captured static 3D head portrait when available.
        /// </summary>
        internal static Texture2D GetOrCreatePortraitTexture(GraphicsDevice gd, CharacterClassNumber charClass, int size = PortraitCacheSize)
        {
            ResetPortraitCacheIfDeviceChanged(gd);

            int classKey = (int)charClass;
            if (_staticHeadPortraits.TryGetValue(classKey, out var staticHead) && staticHead != null && !staticHead.IsDisposed)
                return staticHead;

            int archetype = GetClassArchetype(charClass);
            int key = (archetype << 16) | Math.Clamp(size, 16, 512);
            if (_portraitCache.TryGetValue(key, out var cached) && cached != null && !cached.IsDisposed)
                return cached;

            var created = CreatePortraitTexture(gd, charClass, size);
            _portraitCache[key] = created;
            return created;
        }

        internal static Texture2D CreatePortraitTexture(GraphicsDevice gd, CharacterClassNumber charClass, int size = AVATAR_INNER_SIZE)
        {
            GetClassPalette(charClass, out Color bgCenter, out Color bgEdge, out Color accent);
            int archetype = GetClassArchetype(charClass);

            size = Math.Max(16, size);
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f; // -1..1
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f; // -1..1
                    float ax = MathF.Abs(nx);

                    // Radial vignette backdrop tinted by class
                    float dist = MathHelper.Clamp(MathF.Sqrt(nx * nx + (ny + 0.16f) * (ny + 0.16f)) / 1.25f, 0f, 1f);
                    Color color = Color.Lerp(bgCenter, bgEdge, dist);

                    bool inSilhouette = false;
                    bool inAccent = false;
                    bool inEyes = false;
                    float shade = 0.25f;

                    // Base head & neck coordinates tuned per class
                    float headCy = -0.24f;
                    float headRx = archetype == 2 ? 0.28f : 0.30f; // Elf slightly slimmer
                    float headRy = 0.34f;
                    float hd = (nx * nx) / (headRx * headRx) + ((ny - headCy) * (ny - headCy)) / (headRy * headRy);
                    bool inHead = hd <= 1f;
                    bool inNeck = ax <= 0.13f && ny >= 0.02f && ny <= 0.26f;

                    // Shoulders
                    float shRx = archetype == 6 ? 0.88f : (archetype == 2 ? 0.64f : 0.76f);
                    float shCy = 0.72f;
                    float shRy = 0.54f;
                    float sd = (nx * nx) / (shRx * shRx) + ((ny - shCy) * (ny - shCy)) / (shRy * shRy);
                    bool inShoulders = sd <= 1f && ny >= 0.16f;

                    // Class-distinct headgear / ears / crown / horns / pauldrons
                    switch (archetype)
                    {
                        case 0: // Dark Knight: horned winged helmet + angular pauldrons + visor slit
                        {
                            bool leftHorn = nx < -0.18f && ny < -0.34f && ny > -0.82f &&
                                MathF.Abs(ny - (-0.34f + (nx + 0.18f) * 1.15f)) < 0.09f;
                            bool rightHorn = nx > 0.18f && ny < -0.34f && ny > -0.82f &&
                                MathF.Abs(ny - (-0.34f - (nx - 0.18f) * 1.15f)) < 0.09f;
                            bool crest = ax < 0.09f && ny < -0.45f && ny > -0.86f;
                            bool pauldron = ax > 0.38f && ax < 0.88f && ny > 0.12f && ny < 0.44f - (ax - 0.45f) * 0.25f;
                            bool visor = ax < 0.19f && MathF.Abs(ny + 0.20f) < 0.045f;
                            inSilhouette = inHead || inNeck || inShoulders || pauldron;
                            inAccent = leftHorn || rightHorn || crest;
                            inEyes = visor && ax > 0.04f;
                            break;
                        }

                        case 1: // Dark Wizard: pointed mystic hood/hat + arcane halo + glowing cyan eyes
                        {
                            float hatT = MathHelper.Clamp((ny + 0.90f) / 0.62f, 0f, 1f);
                            bool hatCone = ny >= -0.90f && ny <= -0.28f && ax <= hatT * 0.44f;
                            bool hatBrim = ny >= -0.34f && ny <= -0.24f && ax <= 0.56f;
                            float haloR = MathF.Sqrt(nx * nx + (ny + 0.28f) * (ny + 0.28f));
                            bool halo = haloR > 0.56f && haloR < 0.62f && ny < 0.10f;
                            bool eyes = MathF.Abs(ax - 0.11f) < 0.048f && MathF.Abs(ny + 0.16f) < 0.036f;
                            inSilhouette = inHead || inNeck || inShoulders || hatCone || hatBrim;
                            inAccent = halo;
                            inEyes = eyes;
                            break;
                        }

                        case 2: // Fairy Elf: pointed elf ears + tiara + flowing hair
                        {
                            bool ears = ax >= 0.24f && ax <= 0.62f && ny >= -0.36f && ny <= -0.10f &&
                                MathF.Abs((ny + 0.20f) + (ax - 0.26f) * 0.42f) < (0.11f * (1f - (ax - 0.24f) / 0.42f));
                            bool hair = ax < 0.42f && ny >= -0.58f && ny <= 0.36f && !inHead && ny > -0.15f && ax > 0.18f;
                            bool tiara = ax < 0.24f && ny >= -0.54f && ny <= -0.45f && MathF.Abs(ny - (-0.48f - (0.20f - ax) * 0.35f)) < 0.04f;
                            bool eyes = MathF.Abs(ax - 0.10f) < 0.042f && MathF.Abs(ny + 0.20f) < 0.032f;
                            inSilhouette = inHead || inNeck || inShoulders || ears || hair;
                            inAccent = tiara;
                            inEyes = eyes;
                            break;
                        }

                        case 3: // Magic Gladiator: spiky asymmetric hair crest + battle mantle
                        {
                            bool spikes = ny >= -0.82f && ny <= -0.40f && ax <= 0.46f &&
                                MathF.Abs(MathF.Sin((nx + 0.15f) * 9.5f)) > 0.52f && ny > -0.80f + ax * 0.62f;
                            bool collar = ax > 0.24f && ax < 0.72f && ny > 0.05f && ny < 0.36f && ny < 0.12f + ax * 0.35f;
                            bool eyes = MathF.Abs(ax - 0.11f) < 0.045f && MathF.Abs(ny + 0.22f) < 0.034f;
                            inSilhouette = inHead || inNeck || inShoulders || collar;
                            inAccent = spikes;
                            inEyes = eyes;
                            break;
                        }

                        case 4: // Dark Lord: imperial spiked crown + high royal cape collar
                        {
                            bool crownBand = ax <= 0.30f && ny >= -0.56f && ny <= -0.42f;
                            bool crownSpikes = ax <= 0.32f && ny >= -0.84f && ny <= -0.54f &&
                                (ax < 0.06f || MathF.Abs(ax - 0.22f) < 0.06f);
                            bool highCollar = ax >= 0.26f && ax <= 0.70f && ny >= -0.06f && ny <= 0.34f;
                            bool eyes = MathF.Abs(ax - 0.11f) < 0.045f && MathF.Abs(ny + 0.21f) < 0.032f;
                            inSilhouette = inHead || inNeck || inShoulders || highCollar;
                            inAccent = crownBand || crownSpikes;
                            inEyes = eyes;
                            break;
                        }

                        case 5: // Summoner: twin curved crescent headdress + mystic collar
                        {
                            float cr = MathF.Sqrt((ax - 0.24f) * (ax - 0.24f) + (ny + 0.56f) * (ny + 0.56f));
                            bool crescent = cr >= 0.11f && cr <= 0.20f && ny <= -0.42f && ax >= 0.08f;
                            bool gem = ax < 0.07f && MathF.Abs(ny + 0.52f) < 0.07f;
                            bool eyes = MathF.Abs(ax - 0.10f) < 0.044f && MathF.Abs(ny + 0.21f) < 0.034f;
                            inSilhouette = inHead || inNeck || inShoulders;
                            inAccent = crescent || gem;
                            inEyes = eyes;
                            break;
                        }

                        default: // Rage Fighter: heavy broad shoulders + war headband & crest
                        {
                            bool headband = ax <= 0.32f && ny >= -0.44f && ny <= -0.34f;
                            bool mohawk = ax <= 0.11f && ny >= -0.82f && ny <= -0.42f;
                            bool straps = ny >= 0.22f && MathF.Abs(ax - 0.34f) < 0.08f;
                            bool eyes = MathF.Abs(ax - 0.11f) < 0.050f && MathF.Abs(ny + 0.21f) < 0.032f;
                            inSilhouette = inHead || inNeck || inShoulders;
                            inAccent = headband || mohawk || straps;
                            inEyes = eyes;
                            break;
                        }
                    }

                    if (inEyes)
                    {
                        color = Color.Lerp(accent, Color.White, 0.58f);
                    }
                    else if (inAccent)
                    {
                        float glow = MathHelper.Clamp(0.65f - ny * 0.35f, 0.35f, 1f);
                        color = Color.Lerp(new Color(40, 32, 28), accent, glow);
                    }
                    else if (inSilhouette)
                    {
                        float rim = 0f;
                        if (inHead && hd > 0.66f) rim = (hd - 0.66f) / 0.34f;
                        else if (inShoulders && sd > 0.72f) rim = (sd - 0.72f) / 0.28f;
                        shade = MathHelper.Clamp(0.42f - nx * 0.35f - ny * 0.25f, 0f, 0.62f);
                        color = Color.Lerp(new Color(18, 22, 30), accent, rim * 0.72f + shade * 0.30f);
                    }
                    else
                    {
                        float aura = MathF.Exp(-hd * 0.52f) * 0.28f;
                        color = Color.Lerp(color, accent, aura);
                    }

                    pixels[y * size + x] = color;
                }
            }

            return Mobile.MobileHudTheme.CreateMipmappedTexture(gd, size, size, pixels);
        }

        private static int GetClassArchetype(CharacterClassNumber charClass)
        {
            return charClass switch
            {
                CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster => 0,
                CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster => 1,
                CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf => 2,
                CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster => 3,
                CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor => 4,
                CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster => 5,
                _ => 6
            };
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
            _portraitTexture = null;
            _portraitDevice = null;
            base.Dispose();
        }
    }
}
