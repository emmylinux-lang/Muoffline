#nullable enable
using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Mobile;
using Client.Main.Core.Client;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// Full-width dark 10-segment experience bar anchored flush along the bottom edge of the screen,
    /// with a compact info strip directly above: EXP ("0 / 100") left, "FPS | ms" center-left,
    /// WiFi + battery icons center-right, and "S | Lv | %" right.
    /// </summary>
    public class ExperienceBarControl : UIControl
    {
        public const int BAR_HEIGHT = 12;
        private const int DESKTOP_STRIP_HEIGHT = 16;
        private const int STATUS_ICON_SIZE = 128;
        private const float LERP_SPEED = 6f;
        private const float LABEL_SCALE = 0.42f;
        private const int EDGE_PAD_X = 8;
        private const float MIN_VISIBLE_FILL_ACTUAL_PX = 8f;

        // Dark EXP bar palette (10 equal segments) with bright green fill matching reference.
        private static readonly Color TrackColor = Color.FromNonPremultiplied(8, 14, 12, 240);
        private static readonly Color TopBorderColor = Color.FromNonPremultiplied(0, 0, 0, 245);
        private static readonly Color SubtleRimColor = Color.FromNonPremultiplied(255, 255, 255, 34);
        private static readonly Color FillTopColor = Color.FromNonPremultiplied(88, 236, 98, 255);
        private static readonly Color FillBottomColor = Color.FromNonPremultiplied(32, 162, 52, 255);
        private static readonly Color FillHighlightColor = Color.FromNonPremultiplied(186, 255, 192, 210);
        private static readonly Color FillEdgeGlow = Color.FromNonPremultiplied(228, 255, 232, 245);
        private static readonly Color TickDark = Color.FromNonPremultiplied(0, 0, 0, 225);
        private static readonly Color TickLight = Color.FromNonPremultiplied(255, 255, 255, 48);

        // Info strip text & icon colors from MobileHudTheme.
        private static Color TextGold => MobileHudTheme.GoldText;
        private static Color TextMuted => MobileHudTheme.MutedGray;
        private static readonly Color TextShadow = Color.FromNonPremultiplied(0, 0, 0, 225);
        private static Color FpsGoodColor => MobileHudTheme.StatusGood;
        private static Color FpsWarnColor => Color.Yellow;
        private static Color GoodColor => MobileHudTheme.StatusGood;
        private static Color WarnColor => Color.Yellow;
        private static Color BadColor => MobileHudTheme.StatusBad;
        private static Color OfflineIconColor => MobileHudTheme.StatusOfflineIcon;

        private static Texture2D? _cachedWifiTexture;
        private static Texture2D? _cachedBatteryTexture;
        private static GraphicsDevice? _cachedGraphicsDevice;
        private static long _lastNetPollTick;
        private static bool _lastNetAvailable = true;

        private readonly CharacterState _characterState;
        private float _displayRatio;
        private float _targetRatio;
        private bool _ratioInitialized;

        // Cached strings avoid per-frame allocations.
        private ushort _lastLevel = ushort.MaxValue;
        private int _lastTenths = -1;
        private string _lastServerLabel = string.Empty;
        private ulong _lastCurExp = ulong.MaxValue;
        private ulong _lastNeedExp = ulong.MaxValue;
        private int _lastFps = -1;
        private int _lastPingKey = int.MinValue;
        private int _lastBatteryKey = int.MinValue;
        private int? _pingMs;
        private string? _serverLabelOverride;

        private SpriteFont? _cachedMeasureFont;
        private float _zeroTextHeight;
        private Vector2 _expTextSize;
        private Vector2 _fpsTextSize;
        private Vector2 _sepTextSize;
        private Vector2 _pingTextSize;
        private Vector2 _batteryTextSize;
        private Vector2 _rightStatusTextSize;
        private bool _expSizeDirty = true;
        private bool _fpsSizeDirty = true;
        private bool _pingSizeDirty = true;
        private bool _batterySizeDirty = true;
        private bool _rightStatusSizeDirty = true;

        private string _expText = "0 / 100";
        private string _fpsText = "0FPS";
        private const string SepText = " | ";
        private string _pingText = "--";
        private string _batteryText = string.Empty;
        private string _rightStatusText = "Lv 1 | 0%";

        public ExperienceBarControl(CharacterState characterState)
        {
            _characterState = characterState ?? throw new ArgumentNullException(nameof(characterState));

            Align = ControlAlign.Left | ControlAlign.Bottom;
            Margin = Margin.Empty;
            AutoViewSize = false;
            int width = Math.Max(1, UiScaler.VirtualSize.X);
            int barH = GetBarHeight(UiScaler.VirtualSize.ToVector2());
            ViewSize = new Point(width, barH);
            ControlSize = ViewSize;
            Interactive = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            _targetRatio = ComputeExpValues(out ulong curExp, out ulong needExp);
            _displayRatio = _targetRatio;
            _ratioInitialized = true;
            UpdateCachedTexts(_targetRatio, curExp, needExp, 0);
        }

        /// <summary>
        /// Single source of truth for the EXP bar height in virtual UI pixels (24px on 2778x1284 mobile reference).
        /// </summary>
        public static int GetBarHeight(Vector2 viewSize)
        {
            if (Mobile.VirtualJoystickControl.IsSupportedPlatform)
            {
                if (UiScaler.IsConfigured && UiScaler.ScaleY > 0.01f && UiScaler.ActualSize.Y > 0)
                {
                    float targetActualH = MobileHudMetrics.ExpBarRefHeight * (UiScaler.ActualSize.Y / MobileHudMetrics.HudReferenceHeight);
                    int virtualH = (int)MathF.Round(targetActualH / UiScaler.ScaleY);
                    return Math.Max(6, virtualH);
                }

                return Math.Max(6, (int)MathF.Round(MobileHudMetrics.RefY(viewSize, MobileHudMetrics.ExpBarRefHeight)));
            }

            return BAR_HEIGHT;
        }

        /// <summary>
        /// Updates the live server ping (in milliseconds) displayed next to FPS in the bottom info strip.
        /// </summary>
        public void SetPingMs(int? pingMs)
        {
            _pingMs = pingMs;
        }

        /// <summary>
        /// Updates the server prefix shown on the right of the bottom status strip (e.g., "S16" or "Offline").
        /// </summary>
        public void SetServerLabel(string? serverLabel)
        {
            _serverLabelOverride = serverLabel;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            Vector2 viewSize = UiScaler.VirtualSize.ToVector2();
            int width = Math.Max(1, (int)MathF.Round(viewSize.X));
            int barH = GetBarHeight(viewSize);
            if (ViewSize.X != width || ViewSize.Y != barH)
            {
                ViewSize = new Point(width, barH);
                ControlSize = ViewSize;
            }
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            _targetRatio = ComputeExpValues(out ulong curExp, out ulong needExp);

            double rawFps = FPSCounter.Instance.FPS_AVG > 0
                ? FPSCounter.Instance.FPS_AVG
                : FPSCounter.Instance.FPS;
            if (!double.IsFinite(rawFps))
                rawFps = 0;
            int fps = Math.Clamp((int)Math.Round(rawFps), 0, 999);

            UpdateCachedTexts(_targetRatio, curExp, needExp, fps);

            if (!_ratioInitialized)
            {
                _displayRatio = _targetRatio;
                _ratioInitialized = true;
                return;
            }

            float dt = MathF.Min(MathF.Max((float)gameTime.ElapsedGameTime.TotalSeconds, 0f), 0.1f);
            float t = dt > 0f ? 1f - MathF.Exp(-LERP_SPEED * dt) : 0f;
            _displayRatio = MathF.Abs(_displayRatio - _targetRatio) < 0.0001f
                ? _targetRatio
                : MathHelper.Lerp(_displayRatio, _targetRatio, t);
        }

        private string ResolveServerLabel()
        {
            if (!string.IsNullOrWhiteSpace(_serverLabelOverride))
                return _serverLabelOverride!;

            ushort? serverId = MuGame.Network?.SelectedServerId;
            if (serverId.HasValue)
                return $"S{serverId.Value}";

            return MuGame.AppSettings?.OfflineMode == true ? "Offline" : "S?";
        }

        private void UpdateCachedTexts(float ratio, ulong curExp, ulong needExp, int fps)
        {
            ushort level = _characterState.Level;
            int tenths = Math.Clamp((int)MathF.Floor(MathHelper.Clamp(ratio, 0f, 1f) * 1000f + 0.0001f), 0, 1000);
            string serverLabel = ResolveServerLabel();
            if (level != _lastLevel || tenths != _lastTenths || !string.Equals(serverLabel, _lastServerLabel, StringComparison.Ordinal))
            {
                _lastLevel = level;
                _lastTenths = tenths;
                _lastServerLabel = serverLabel;
                _rightStatusText = $"{serverLabel} | Lv {level} | {tenths / 10}.{tenths % 10}%";
                _rightStatusSizeDirty = true;
            }

            if (curExp != _lastCurExp || needExp != _lastNeedExp)
            {
                _lastCurExp = curExp;
                _lastNeedExp = needExp;
                _expText = $"{curExp} / {needExp}";
                _expSizeDirty = true;
            }

            if (fps != _lastFps)
            {
                _lastFps = fps;
                _fpsText = $"{fps}FPS";
                _fpsSizeDirty = true;
            }

            int pingKey = _pingMs ?? -1;
            if (pingKey != _lastPingKey)
            {
                _lastPingKey = pingKey;
                _pingText = _pingMs.HasValue ? $"{_pingMs.Value}MS" : "--";
                _pingSizeDirty = true;
            }

            int? batteryPct = MuGame.PlatformBatteryLevelProvider?.Invoke();
            int batteryKey = batteryPct.HasValue ? Math.Clamp(batteryPct.Value, 0, 100) : -1;
            if (batteryKey != _lastBatteryKey)
            {
                _lastBatteryKey = batteryKey;
                _batteryText = batteryKey >= 0 ? $"{batteryKey}%" : string.Empty;
                _batterySizeDirty = true;
            }
        }

        private static void EnsureStatusIcons(GraphicsDevice device)
        {
            if (device == null || device.IsDisposed)
                return;

            if (_cachedGraphicsDevice == device &&
                _cachedWifiTexture != null && !_cachedWifiTexture.IsDisposed &&
                _cachedBatteryTexture != null && !_cachedBatteryTexture.IsDisposed)
            {
                return;
            }

            _cachedWifiTexture?.Dispose();
            _cachedBatteryTexture?.Dispose();

            _cachedWifiTexture = CreateWifiIconTexture(device, STATUS_ICON_SIZE);
            _cachedBatteryTexture = CreateBatteryIconTexture(device, STATUS_ICON_SIZE);
            _cachedGraphicsDevice = device;
        }

        private static Texture2D CreateWifiIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.75f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Origin near bottom center; fan arcs upward within +-48 deg cone.
                    float ox = nx;
                    float oy = ny - 0.58f;
                    float r = MathF.Sqrt(ox * ox + oy * oy);
                    float inCone = oy < 0f ? MathF.Abs(ox) / MathF.Max(-oy, 0.001f) : 99f;
                    float coneDist = (inCone - 0.96f) * r * 0.6f;

                    float dot = r - 0.17f;
                    float arc1 = MathF.Max(MathF.Abs(r - 0.46f) - 0.095f, coneDist);
                    float arc2 = MathF.Max(MathF.Abs(r - 0.80f) - 0.095f, coneDist);
                    float arc3 = MathF.Max(MathF.Abs(r - 1.14f) - 0.095f, coneDist);

                    float dist = MathF.Min(MathF.Min(dot, arc1), MathF.Min(arc2, arc3));
                    float alpha = Math.Clamp(0.5f - dist * aa, 0f, 1f);
                    byte v = (byte)(alpha * 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateBatteryIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.75f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Horizontal battery body outline + right positive terminal cap.
                    float bodyOuter = SdRoundedBox(nx + 0.08f, ny, 0.72f, 0.42f, 0.11f);
                    float bodyInner = SdRoundedBox(nx + 0.08f, ny, 0.56f, 0.27f, 0.05f);
                    float outline = Math.Clamp(0.5f - MathF.Max(bodyOuter, -bodyInner) * aa, 0f, 1f);

                    float cap = SdRoundedBox(nx - 0.74f, ny, 0.11f, 0.19f, 0.05f);
                    float capAlpha = Math.Clamp(0.5f - cap * aa, 0f, 1f);

                    // Three charge bars inside the horizontal battery.
                    float bar1 = SdRoundedBox(nx + 0.44f, ny, 0.115f, 0.19f, 0.02f);
                    float bar2 = SdRoundedBox(nx + 0.10f, ny, 0.115f, 0.19f, 0.02f);
                    float bar3 = SdRoundedBox(nx - 0.24f, ny, 0.115f, 0.19f, 0.02f);
                    float bars = Math.Clamp(0.5f - MathF.Min(bar1, MathF.Min(bar2, bar3)) * aa, 0f, 1f);

                    float alpha = MathF.Max(outline, MathF.Max(capAlpha, bars));
                    byte v = (byte)(alpha * 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static float SdRoundedBox(float px, float py, float halfW, float halfH, float radius)
        {
            float dx = MathF.Abs(px) - (halfW - radius);
            float dy = MathF.Abs(py) - (halfH - radius);
            float ox = MathF.Max(dx, 0f);
            float oy = MathF.Max(dy, 0f);
            return MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(dx, dy), 0f) - radius;
        }

        private static void DrawShadowedText(SpriteBatch sb, SpriteFont font, string text, Vector2 pos, Color color, float scale, float alpha)
        {
            sb.DrawString(font, text, pos + Vector2.One, TextShadow * alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color * alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            var gm = GraphicsManager.Instance;
            var sb = gm?.Sprite;
            var pixel = gm?.Pixel;
            var font = gm?.Font;
            var gd = gm?.GraphicsDevice;
            if (sb == null || pixel == null)
                return;

            if (gd != null)
                EnsureStatusIcons(gd);

            Vector2 viewSize = UiScaler.VirtualSize.ToVector2();
            int screenW = Math.Max(1, (int)MathF.Round(viewSize.X));
            int screenH = Math.Max(1, (int)MathF.Round(viewSize.Y));
            int barH = GetBarHeight(viewSize);
            var barRect = new Rectangle(0, screenH - barH, screenW, barH);
            bool isMobile = Mobile.VirtualJoystickControl.IsSupportedPlatform;

            if (isMobile)
            {
                Rectangle pBar = new(
                    0,
                    UiScaler.ToActual(barRect).Y,
                    Math.Max(1, UiScaler.ActualSize.X),
                    Math.Max(6, UiScaler.ActualSize.Y - UiScaler.ToActual(barRect).Y));
                float scaleRef = MathF.Max(0.4f, UiScaler.ActualSize.Y / MobileHudMetrics.HudReferenceHeight);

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
                    // 1. Thick dark 10-segment EXP bar drawn in exact native back-buffer pixels.
                    int topBorderH = Math.Max(1, (int)MathF.Round(2f * scaleRef));
                    int rimH = Math.Max(1, (int)MathF.Round(1.5f * scaleRef));
                    sb.Draw(pixel, pBar, TrackColor * Alpha);
                    sb.Draw(pixel, new Rectangle(pBar.X, pBar.Y, pBar.Width, topBorderH), TopBorderColor * Alpha);
                    if (pBar.Height > topBorderH + rimH)
                        sb.Draw(pixel, new Rectangle(pBar.X, pBar.Y + topBorderH, pBar.Width, rimH), SubtleRimColor * Alpha);

                    int innerY = pBar.Y + topBorderH + rimH;
                    int innerH = Math.Max(2, pBar.Bottom - innerY);
                    float clampedRatio = MathHelper.Clamp(_displayRatio, 0f, 1f);
                    int fillW = (int)MathF.Round(pBar.Width * clampedRatio);
                    if (clampedRatio > 0f)
                    {
                        int minFillW = Math.Max(6, (int)MathF.Ceiling(MIN_VISIBLE_FILL_ACTUAL_PX * scaleRef));
                        fillW = Math.Clamp(Math.Max(fillW, minFillW), 1, pBar.Width);
                    }

                    if (fillW > 0)
                    {
                        int topH = Math.Max(1, innerH / 2);
                        int bottomH = Math.Max(0, innerH - topH);
                        sb.Draw(pixel, new Rectangle(pBar.X, innerY, fillW, topH), FillTopColor * Alpha);
                        if (bottomH > 0)
                            sb.Draw(pixel, new Rectangle(pBar.X, innerY + topH, fillW, bottomH), FillBottomColor * Alpha);
                        sb.Draw(pixel, new Rectangle(pBar.X, innerY, fillW, Math.Max(1, (int)MathF.Round(1.5f * scaleRef))), FillHighlightColor * Alpha);

                        if (fillW < pBar.Width)
                        {
                            int edgeW = Math.Max(2, (int)MathF.Round(2.5f * scaleRef));
                            sb.Draw(pixel, new Rectangle(Math.Max(pBar.X, pBar.X + fillW - edgeW), innerY, edgeW, innerH), FillEdgeGlow * Alpha);
                        }
                    }

                    // 10 equal segment dividers (9 internal vertical ticks), clearly visible on Retina displays.
                    int tickDarkW = Math.Max(2, (int)MathF.Round(2f * scaleRef));
                    int tickLightW = Math.Max(1, (int)MathF.Round(1f * scaleRef));
                    for (int i = 1; i < 10; i++)
                    {
                        int tickX = (pBar.Width * i) / 10;
                        sb.Draw(pixel, new Rectangle(tickX, innerY, tickDarkW, innerH), TickDark * Alpha);
                        if (tickX + tickDarkW < pBar.Right)
                            sb.Draw(pixel, new Rectangle(tickX + tickDarkW, innerY, tickLightW, innerH), TickLight * Alpha);
                    }

                    // 2. Compact status strip directly above the EXP bar (EXP left, FPS|MS, WiFi|Battery%, S|Lv|% right).
                    if (font != null)
                    {
                        if (!ReferenceEquals(_cachedMeasureFont, font))
                        {
                            _cachedMeasureFont = font;
                            _zeroTextHeight = font.MeasureString("0").Y;
                            _sepTextSize = font.MeasureString(SepText);
                            _expSizeDirty = true;
                            _fpsSizeDirty = true;
                            _pingSizeDirty = true;
                            _batterySizeDirty = true;
                            _rightStatusSizeDirty = true;
                        }
                        if (_expSizeDirty) { _expTextSize = font.MeasureString(_expText); _expSizeDirty = false; }
                        if (_fpsSizeDirty) { _fpsTextSize = font.MeasureString(_fpsText); _fpsSizeDirty = false; }
                        if (_pingSizeDirty) { _pingTextSize = font.MeasureString(_pingText); _pingSizeDirty = false; }
                        if (_batterySizeDirty) { _batteryTextSize = string.IsNullOrEmpty(_batteryText) ? Vector2.Zero : font.MeasureString(_batteryText); _batterySizeDirty = false; }
                        if (_rightStatusSizeDirty) { _rightStatusTextSize = font.MeasureString(_rightStatusText); _rightStatusSizeDirty = false; }

                        var chatV = MobileHudControl.ComputeMobileChatLayout(viewSize);
                        Rectangle pChat = UiScaler.ToActual(new Rectangle(chatV.X, chatV.BottomY - 10, chatV.Width, 10));

                        float hudFontMul = Math.Clamp(Configuration.GameSettingsStore.Current.HudFontSizePercent / 100f, 0.75f, 1.4f);
                        float pStripH = MathF.Max(22f, MobileHudMetrics.BottomInfoStripRefHeight * scaleRef * MathHelper.Lerp(0.88f, 1.24f, (hudFontMul - 0.75f) / 0.65f));
                        float pStripTop = pBar.Y - pStripH;
                        float pScale = Math.Clamp((pStripH * 0.76f) / MathF.Max(_zeroTextHeight, 1f), 0.36f, 1.85f);
                        float edgePad = MathF.Round(18f * scaleRef);
                        float chatGap = MathF.Round(14f * scaleRef);
                        float boldOff = MathF.Max(0.6f, 0.75f * scaleRef);

                        // Poll device network availability at most once every 3s (zero per-frame allocs).
                        long nowTick = Environment.TickCount64;
                        if (nowTick - _lastNetPollTick >= 3000)
                        {
                            _lastNetPollTick = nowTick;
                            try
                            {
                                _lastNetAvailable = System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable();
                            }
                            catch
                            {
                                _lastNetAvailable = true;
                            }
                        }

                        // Far left: EXP ("0 / 100") bold gold.
                        Vector2 expSize = _expTextSize * pScale;
                        Vector2 expPos = new(MathF.Round(edgePad), MathF.Round(pStripTop + (pStripH - expSize.Y) * 0.5f));
                        DrawShadowedText(sb, font, _expText, expPos, TextGold, pScale, Alpha);
                        DrawShadowedText(sb, font, _expText, expPos + new Vector2(boldOff, 0f), TextGold, pScale, Alpha);

                        // Right-aligned directly against LEFT edge of chat box: "60FPS | 106MS" (or "--").
                        bool showFps = Configuration.GameSettingsStore.Current.ShowFps;
                        Vector2 fpsSize = _fpsTextSize * pScale;
                        Vector2 sepSize = _sepTextSize * pScale;
                        Vector2 pingSize = _pingTextSize * pScale;
                        float fpsTotalW = showFps ? (fpsSize.X + sepSize.X + pingSize.X) : pingSize.X;
                        float fpsX = MathF.Round(MathF.Max(expPos.X + expSize.X + chatGap, pChat.X - chatGap - fpsTotalW));
                        float fpsY = MathF.Round(pStripTop + (pStripH - (showFps ? fpsSize.Y : pingSize.Y)) * 0.5f);
                        if (showFps)
                        {
                            Color fpsColor = _lastFps >= 50 ? FpsGoodColor : _lastFps >= 30 ? FpsWarnColor : BadColor;
                            DrawShadowedText(sb, font, _fpsText, new Vector2(fpsX, fpsY), fpsColor, pScale, Alpha);
                            DrawShadowedText(sb, font, _fpsText, new Vector2(fpsX + boldOff, fpsY), fpsColor, pScale, Alpha);
                            DrawShadowedText(sb, font, SepText, new Vector2(MathF.Round(fpsX + fpsSize.X), fpsY), TextMuted, pScale, Alpha);
                            float pingX = MathF.Round(fpsX + fpsSize.X + sepSize.X);
                            DrawShadowedText(sb, font, _pingText, new Vector2(pingX, fpsY), TextGold, pScale, Alpha);
                            DrawShadowedText(sb, font, _pingText, new Vector2(pingX + boldOff, fpsY), TextGold, pScale, Alpha);
                        }
                        else
                        {
                            DrawShadowedText(sb, font, _pingText, new Vector2(fpsX, fpsY), TextGold, pScale, Alpha);
                            DrawShadowedText(sb, font, _pingText, new Vector2(fpsX + boldOff, fpsY), TextGold, pScale, Alpha);
                        }

                        // Far right: "Offline | Lv 400 | 0.9%" synchronized height & baseline with FPS/WiFi/Battery.
                        Vector2 rightSize = _rightStatusTextSize * pScale;
                        Vector2 rightPos = new(
                            MathF.Round(MathF.Max(0f, UiScaler.ActualSize.X - edgePad - rightSize.X)),
                            MathF.Round(pStripTop + (pStripH - rightSize.Y) * 0.5f));
                        DrawShadowedText(sb, font, _rightStatusText, rightPos, TextGold, pScale, Alpha);
                        DrawShadowedText(sb, font, _rightStatusText, rightPos + new Vector2(boldOff, 0f), TextGold, pScale, Alpha);

                        // Left-aligned directly against RIGHT edge of chat box: WiFi | Battery %.
                        int iconSz = Math.Max(18, (int)MathF.Round(pStripH * 0.88f));
                        int sepGap = Math.Max(5, (int)MathF.Round(7f * scaleRef));
                        int divW = Math.Max(2, (int)MathF.Round(1.8f * scaleRef));
                        int divH = Math.Max(10, (int)MathF.Round(iconSz * 0.78f));
                        int iconsX = (int)MathF.Round(pChat.Right + chatGap);
                        int iconsY = (int)MathF.Round(pStripTop + (pStripH - iconSz) * 0.5f);

                        // Real-time WiFi/network signal color (Green: strong/connected, Yellow: fair ping, Red: high ping/disconnected).
                        Color wifiTint = !_lastNetAvailable
                            ? BadColor
                            : !_pingMs.HasValue
                                ? GoodColor
                                : _pingMs.Value < 120
                                    ? GoodColor
                                    : _pingMs.Value < 250
                                        ? WarnColor
                                        : BadColor;

                        // Real-time Battery level color (Green >= 50%, Yellow 20..49%, Red < 20%, Gray unknown).
                        Color batteryTint = _lastBatteryKey < 0
                            ? OfflineIconColor
                            : _lastBatteryKey >= 50
                                ? GoodColor
                                : _lastBatteryKey >= 20
                                    ? WarnColor
                                    : BadColor;

                        if (_cachedWifiTexture != null)
                            sb.Draw(_cachedWifiTexture, new Rectangle(iconsX, iconsY, iconSz, iconSz), wifiTint * Alpha);

                        int divX = iconsX + iconSz + sepGap;
                        int divY = (int)MathF.Round(pStripTop + (pStripH - divH) * 0.5f);
                        sb.Draw(pixel, new Rectangle(divX, divY, divW, divH), TextMuted * (0.75f * Alpha));

                        int battX = divX + divW + sepGap;
                        if (_cachedBatteryTexture != null)
                            sb.Draw(_cachedBatteryTexture, new Rectangle(battX, iconsY, iconSz, iconSz), batteryTint * Alpha);

                        if (!string.IsNullOrEmpty(_batteryText))
                        {
                            Vector2 battTextSize = _batteryTextSize * pScale;
                            Vector2 battPos = new(
                                MathF.Round(battX + iconSz + sepGap),
                                MathF.Round(pStripTop + (pStripH - battTextSize.Y) * 0.5f));
                            DrawShadowedText(sb, font, _batteryText, battPos, batteryTint, pScale, Alpha);
                            DrawShadowedText(sb, font, _batteryText, battPos + new Vector2(boldOff, 0f), batteryTint, pScale, Alpha);
                        }
                    }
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
                    SamplerState.LinearClamp,
                    DepthStencilState.None,
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                // Desktop dark EXP bar track + subtle top border.
                sb.Draw(pixel, barRect, TrackColor * Alpha);
                sb.Draw(pixel, new Rectangle(barRect.X, barRect.Y, barRect.Width, 1), TopBorderColor * Alpha);
                if (barRect.Height > 2)
                    sb.Draw(pixel, new Rectangle(barRect.X, barRect.Y + 1, barRect.Width, 1), SubtleRimColor * Alpha);

                int innerY = barRect.Y + (barRect.Height > 2 ? 2 : 1);
                int innerH = Math.Max(1, barRect.Bottom - innerY);
                float clampedRatio = MathHelper.Clamp(_displayRatio, 0f, 1f);
                int fillW = (int)MathF.Round(barRect.Width * clampedRatio);
                if (clampedRatio > 0f)
                {
                    float scaleX = UiScaler.IsConfigured ? MathF.Max(UiScaler.ScaleX, 0.25f) : 1f;
                    int minFillW = Math.Max(3, (int)MathF.Ceiling(MIN_VISIBLE_FILL_ACTUAL_PX / scaleX));
                    fillW = Math.Clamp(Math.Max(fillW, minFillW), 1, barRect.Width);
                }

                if (fillW > 0)
                {
                    int topH = Math.Max(1, innerH / 2);
                    int bottomH = Math.Max(0, innerH - topH);

                    sb.Draw(pixel, new Rectangle(barRect.X, innerY, fillW, topH), FillTopColor * Alpha);
                    if (bottomH > 0)
                        sb.Draw(pixel, new Rectangle(barRect.X, innerY + topH, fillW, bottomH), FillBottomColor * Alpha);
                    sb.Draw(pixel, new Rectangle(barRect.X, innerY, fillW, 1), FillHighlightColor * Alpha);

                    if (fillW < barRect.Width)
                        sb.Draw(pixel, new Rectangle(barRect.X + fillW - 1, innerY, 1, innerH), FillEdgeGlow * Alpha);
                }

                for (int i = 1; i < 10; i++)
                {
                    int tickX = (barRect.Width * i) / 10;
                    sb.Draw(pixel, new Rectangle(tickX, innerY, 1, innerH), TickDark * Alpha);
                    if (tickX + 1 < barRect.Right)
                        sb.Draw(pixel, new Rectangle(tickX + 1, innerY, 1, innerH), TickLight * Alpha);
                }

                if (font != null)
                {
                    if (!ReferenceEquals(_cachedMeasureFont, font))
                    {
                        _cachedMeasureFont = font;
                        _zeroTextHeight = font.MeasureString("0").Y;
                        _sepTextSize = font.MeasureString(SepText);
                        _expSizeDirty = true;
                        _fpsSizeDirty = true;
                        _pingSizeDirty = true;
                        _batterySizeDirty = true;
                        _rightStatusSizeDirty = true;
                    }
                    if (_expSizeDirty) { _expTextSize = font.MeasureString(_expText); _expSizeDirty = false; }
                    if (_fpsSizeDirty) { _fpsTextSize = font.MeasureString(_fpsText); _fpsSizeDirty = false; }
                    if (_pingSizeDirty) { _pingTextSize = font.MeasureString(_pingText); _pingSizeDirty = false; }
                    if (_batterySizeDirty) { _batteryTextSize = string.IsNullOrEmpty(_batteryText) ? Vector2.Zero : font.MeasureString(_batteryText); _batterySizeDirty = false; }
                    if (_rightStatusSizeDirty) { _rightStatusTextSize = font.MeasureString(_rightStatusText); _rightStatusSizeDirty = false; }

                    float stripH = DESKTOP_STRIP_HEIGHT;
                    float stripTop = barRect.Y - stripH;
                    float scale = LABEL_SCALE;
                    float sampleH = _zeroTextHeight * scale;
                    float maxTextH = MathF.Max(8f, stripH - 2f);
                    if (sampleH > maxTextH && sampleH > 0f)
                        scale *= maxTextH / sampleH;

                    float padX = EDGE_PAD_X;
                    Vector2 expSize = _expTextSize * scale;
                    Vector2 expPos = new(padX, stripTop + (stripH - expSize.Y) * 0.5f);
                    DrawShadowedText(sb, font, _expText, expPos, TextGold, scale, Alpha);

                    bool showFps = Configuration.GameSettingsStore.Current.ShowFps;
                    Vector2 fpsSize = _fpsTextSize * scale;
                    Vector2 sepSize = _sepTextSize * scale;
                    Vector2 pingSize = _pingTextSize * scale;
                    float fpsTotalW = showFps ? (fpsSize.X + sepSize.X + pingSize.X) : pingSize.X;
                    float fpsX = MathF.Max(expPos.X + expSize.X + 10f, viewSize.X * 0.25f - fpsTotalW * 0.5f);
                    float fpsY = stripTop + (stripH - (showFps ? fpsSize.Y : pingSize.Y)) * 0.5f;
                    if (showFps)
                    {
                        Color fpsColor = _lastFps >= 50 ? FpsGoodColor : _lastFps >= 30 ? WarnColor : BadColor;
                        DrawShadowedText(sb, font, _fpsText, new Vector2(fpsX, fpsY), fpsColor, scale, Alpha);
                        DrawShadowedText(sb, font, SepText, new Vector2(fpsX + fpsSize.X, fpsY), TextMuted, scale, Alpha);
                        DrawShadowedText(sb, font, _pingText, new Vector2(fpsX + fpsSize.X + sepSize.X, fpsY), TextGold, scale, Alpha);
                    }
                    else
                    {
                        DrawShadowedText(sb, font, _pingText, new Vector2(fpsX, fpsY), TextGold, scale, Alpha);
                    }

                    Vector2 rightSize = _rightStatusTextSize * scale;
                    Vector2 rightPos = new(MathF.Max(0f, viewSize.X - padX - rightSize.X), stripTop + (stripH - rightSize.Y) * 0.5f);
                    DrawShadowedText(sb, font, _rightStatusText, rightPos, TextGold, scale, Alpha);
                }
            }
            finally
            {
                if (SpriteBatchScope.BatchIsBegun && scope != null)
                    scope.Value.Dispose();
            }
        }

        private float ComputeExpValues(out ulong currentInLevel, out ulong neededForLevel)
        {
            ushort currentLevel = Math.Max((ushort)1, _characterState.Level);
            ulong exp = _characterState.Experience;
            ulong nextExp = _characterState.ExperienceForNextLevel;

            ulong prevLevelExp = CharacterState.CalculateCumulativeExpForLevel(currentLevel);
            ulong expectedNextExp = CharacterState.CalculateExperienceForNextLevel(currentLevel);

            // Guard against missing/default ExperienceForNextLevel (0 or 1) or stale level=1 with cumulative EXP.
            if (nextExp <= 1UL || (currentLevel == 1 && nextExp == 100UL && exp >= nextExp))
            {
                int resolvedLevel = currentLevel;
                if (exp >= expectedNextExp)
                {
                    while (resolvedLevel < 400 && exp >= CharacterState.CalculateCumulativeExpForLevel(resolvedLevel + 1))
                        resolvedLevel++;
                }

                prevLevelExp = CharacterState.CalculateCumulativeExpForLevel(resolvedLevel);
                nextExp = CharacterState.CalculateExperienceForNextLevel((ushort)resolvedLevel);
            }

            // Online OpenMU uses cumulative EXP; offline mode stores per-level EXP relative to 0.
            double ratio;
            if (nextExp > prevLevelExp && exp >= prevLevelExp)
            {
                currentInLevel = exp - prevLevelExp;
                neededForLevel = nextExp - prevLevelExp;
                ratio = neededForLevel > 0 ? currentInLevel / (double)neededForLevel : 0.0;
            }
            else if (nextExp > 0)
            {
                currentInLevel = exp;
                neededForLevel = nextExp;
                ratio = exp / (double)nextExp;
            }
            else
            {
                currentInLevel = 0;
                neededForLevel = Math.Max(100UL, expectedNextExp - prevLevelExp);
                ratio = 0.0;
            }

            return MathHelper.Clamp((float)ratio, 0f, 1f);
        }
    }
}
