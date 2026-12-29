using System;
using Client.Main.Controllers;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Client.Main.Controls.UI.Common;
using Client.Main.Helpers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Multi-touch virtual joystick control for mobile platforms (iOS/Android).
    /// Procedurally creates and caches circle/arrow textures once to avoid per-frame allocations.
    /// </summary>
    public sealed class VirtualJoystickControl : GameControl
    {
        private const float KnobSizeRatio = MobileHudMetrics.JoystickKnobRefDiameter / MobileHudMetrics.JoystickRefDiameter;

        private const int BaseTextureSize = 512;
        private const int KnobTextureSize = 256;

        public readonly struct JoystickLayout
        {
            public readonly Vector2 Center;
            public readonly float RadiusX;
            public readonly float RadiusY;
            public readonly float KnobRadiusX;
            public readonly float KnobRadiusY;

            public JoystickLayout(Vector2 center, float radiusX, float radiusY, float knobRadiusX, float knobRadiusY)
            {
                Center = center;
                RadiusX = radiusX;
                RadiusY = radiusY;
                KnobRadiusX = knobRadiusX;
                KnobRadiusY = knobRadiusY;
            }

            public float Top => Center.Y - RadiusY;
            public float Right => Center.X + RadiusX;
            public float Left => Center.X - RadiusX;
            public float Bottom => Center.Y + RadiusY;
        }

        private static Texture2D _cachedBaseTexture;
        private static Texture2D _cachedActiveGlowTexture;
        private static Texture2D _cachedKnobTexture;
        private static GraphicsDevice _cachedGraphicsDevice;

        private int? _activeTouchId;
        private bool _activeMouseFallback;
        private bool _prevMouseLeftDown;
        private Vector2 _knobOffset;
        private bool _lastTouchStartedInside;
        private float _activeGlowBlend;

        // Temporary debug overlay state
        private int _debugTouchCount;
        private Vector2 _debugPtrVirtual;

        /// <summary>
        /// Unit movement direction in virtual UI space (+X right, -Y up).
        /// Always length 1.0 outside the deadzone, or <see cref="Vector2.Zero"/> inside the deadzone or inactive.
        /// </summary>
        public Vector2 Direction { get; private set; }

        /// <summary>
        /// Normalized raw stick deflection radius (0..1), used solely for diagnostic logging — never scales speed.
        /// </summary>
        public float RawMagnitude { get; private set; }

        /// <summary>
        /// True while a finger or fallback pointer is actively captured by this joystick.
        /// </summary>
        public bool IsActive => _activeTouchId.HasValue || _activeMouseFallback;

        /// <summary>
        /// The active touch pointer ID owned by this joystick, if any.
        /// </summary>
        public int? ActiveTouchId => _activeTouchId;

        /// <summary>
        /// True if any touch/pointer this frame started inside the joystick hit area or is currently owned by it.
        /// </summary>
        public bool IsConsumingInput => _activeTouchId.HasValue || _activeMouseFallback || _lastTouchStartedInside;

        /// <summary>
        /// Single source of truth for joystick rendering, hit-testing, and anchoring adjacent HUD elements.
        /// Diameter is 460px, knob diameter is 155px, center is (415, 933) on the 2778x1284 reference screen,
        /// aspect-corrected so it remains circular under Stretch scaling.
        /// </summary>
        public static JoystickLayout ComputeLayout(Vector2 viewSize)
        {
            float scale = Math.Clamp(Configuration.GameSettingsStore.Current.JoystickScalePercent / 100f, 0.7f, 1.3f);
            Vector2 radii = MobileHudMetrics.RefCircleRadii(viewSize, MobileHudMetrics.JoystickRefDiameter * scale);
            Vector2 knobRadii = MobileHudMetrics.RefCircleRadii(viewSize, MobileHudMetrics.JoystickKnobRefDiameter * scale);
            float centerX = MobileHudMetrics.RefX(viewSize, MobileHudMetrics.JoystickRefCenterX);
            float centerY = MobileHudMetrics.RefY(viewSize, MobileHudMetrics.JoystickRefCenterY);

            MobileHudMetrics.SafeInsets safe = MobileHudMetrics.GetSafeInsets(viewSize);
            float bottomReserve = global::Client.Main.Controls.UI.Game.Hud.ExperienceBarControl.GetBarHeight(viewSize) + 6f;
            float minX = safe.Left + radii.X + 4f;
            float maxX = MathF.Max(minX, viewSize.X - safe.Right - radii.X - 4f);
            float minY = safe.Top + radii.Y + 4f;
            float maxY = MathF.Max(minY, viewSize.Y - bottomReserve - radii.Y);
            centerX = Math.Clamp(centerX, minX, maxX);
            centerY = Math.Clamp(centerY, minY, maxY);

            return new JoystickLayout(
                new Vector2(centerX, centerY),
                radii.X,
                radii.Y,
                knobRadii.X,
                knobRadii.Y);
        }

        public Vector2 CenterVirtual => ComputeLayout(UiScaler.VirtualSize.ToVector2()).Center;

        public static bool IsSupportedPlatform => OperatingSystem.IsIOS() || OperatingSystem.IsAndroid();

        public VirtualJoystickControl()
        {
            Interactive = true;
            Visible = IsSupportedPlatform;
            UpdateBounds();
        }

        private void UpdateBounds()
        {
            JoystickLayout layout = ComputeLayout(UiScaler.VirtualSize.ToVector2());
            X = (int)MathF.Round(layout.Center.X - layout.RadiusX);
            Y = (int)MathF.Round(layout.Center.Y - layout.RadiusY);
            ViewSize = new Point(
                (int)MathF.Ceiling(layout.RadiusX * 2f),
                (int)MathF.Ceiling(layout.RadiusY * 2f));
        }

        /// <summary>
        /// Returns true if the given virtual UI coordinate falls within the drawn joystick circle.
        /// </summary>
        public bool IsPointInside(Vector2 virtualPoint)
        {
            JoystickLayout layout = ComputeLayout(UiScaler.VirtualSize.ToVector2());
            return IsPointInside(virtualPoint, in layout);
        }

        private static bool IsPointInside(Vector2 virtualPoint, in JoystickLayout layout)
        {
            return MobileHudMetrics.ContainsEllipse(virtualPoint, layout.Center, layout.RadiusX, layout.RadiusY);
        }

        /// <summary>
        /// Converts a raw touch/display coordinate into virtual UI coordinates matching <see cref="UiScaler.SpriteTransform"/>.
        /// Normalizes TouchPanel.DisplayWidth/Height to BackBufferWidth/Height when Retina/content scaling differs.
        /// </summary>
        public static Vector2 ScreenToVirtual(Vector2 screenPoint)
        {
            Vector2 backBufferPoint = screenPoint;
            var device = GraphicsManager.Instance?.GraphicsDevice;
            if (device != null && !device.IsDisposed)
            {
                int bbW = device.PresentationParameters.BackBufferWidth;
                int bbH = device.PresentationParameters.BackBufferHeight;
                int dispW = TouchPanel.DisplayWidth;
                int dispH = TouchPanel.DisplayHeight;

                if (dispW > 0 && dispH > 0 && bbW > 0 && bbH > 0 && (dispW != bbW || dispH != bbH))
                {
                    backBufferPoint = new Vector2(
                        screenPoint.X * ((float)bbW / dispW),
                        screenPoint.Y * ((float)bbH / dispH));
                }
            }

            return UiScaler.ToVirtual(backBufferPoint);
        }

        /// <summary>
        /// Optional guard returning true when a modal window should block joystick input.
        /// </summary>
        public Func<bool> InputBlocked { get; set; }

        /// <summary>
        /// Updates multi-touch state using <see cref="TouchPanel.GetState"/> and tracks the owning <see cref="TouchLocation.Id"/>.
        /// </summary>
        public void ProcessTouchInput()
        {
            _lastTouchStartedInside = false;

            if (!Visible || !IsSupportedPlatform || TextFieldControl.ShouldBlockGameTouch || InputBlocked?.Invoke() == true)
            {
                Reset();
                return;
            }

            UpdateBounds();

            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            _debugTouchCount = touches.Count;
            JoystickLayout layout = ComputeLayout(UiScaler.VirtualSize.ToVector2());
            Vector2 center = layout.Center;

            MouseState mouse = Mouse.GetState();
            bool mouseLeftDown = mouse.LeftButton == ButtonState.Pressed;
            Vector2 mouseVirtual = ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
            if (mouse.X == 0 && mouse.Y == 0 && MuGame.Instance != null)
            {
                Point uiPos = MuGame.Instance.UiMousePosition;
                if (uiPos.X != 0 || uiPos.Y != 0)
                    mouseVirtual = new Vector2(uiPos.X, uiPos.Y);
            }

            if (touches.Count > 0)
            {
                // Multi-touch takes priority: release any mouse fallback immediately.
                _activeMouseFallback = false;
                _debugPtrVirtual = ScreenToVirtual(touches[0].Position);

                if (_activeTouchId.HasValue)
                {
                    bool foundActive = false;
                    for (int i = 0; i < touches.Count; i++)
                    {
                        TouchLocation touch = touches[i];
                        if (touch.Id != _activeTouchId.Value)
                            continue;

                        if (touch.State == TouchLocationState.Pressed || touch.State == TouchLocationState.Moved)
                        {
                            foundActive = true;
                            Vector2 virtualPos = ScreenToVirtual(touch.Position);
                            _debugPtrVirtual = virtualPos;
                            ApplyOffset(virtualPos - center, in layout);
                        }
                        break;
                    }

                    if (!foundActive)
                    {
                        ReleaseTouch();
                    }
                }
                else
                {
                    for (int i = 0; i < touches.Count; i++)
                    {
                        TouchLocation touch = touches[i];
                        if (touch.State != TouchLocationState.Pressed && touch.State != TouchLocationState.Moved)
                            continue;
                        if (MobileInputGuard.IsTouchBlocked(touch.Id))
                            continue;

                        Vector2 virtualPos = ScreenToVirtual(touch.Position);
                        if (IsPointInside(virtualPos, in layout))
                        {
                            _activeTouchId = touch.Id;
                            _lastTouchStartedInside = true;
                            _debugPtrVirtual = virtualPos;
                            ApplyOffset(virtualPos - center, in layout);
                            break;
                        }
                    }
                }
            }
            else
            {
                // Release stale touch ID if TouchPanel emptied.
                if (_activeTouchId.HasValue)
                    ReleaseTouch();

                _debugPtrVirtual = mouseVirtual;

                // Single-finger fallback via Mouse.GetState() / UiMousePosition when TouchPanel reports 0 touches.
                if (_activeMouseFallback)
                {
                    if (mouseLeftDown)
                    {
                        ApplyOffset(mouseVirtual - center, in layout);
                    }
                    else
                    {
                        ReleaseTouch();
                    }
                }
                else if (mouseLeftDown && !_prevMouseLeftDown && IsPointInside(mouseVirtual, in layout))
                {
                    _activeMouseFallback = true;
                    _lastTouchStartedInside = true;
                    ApplyOffset(mouseVirtual - center, in layout);
                }
            }

            _prevMouseLeftDown = mouseLeftDown;

            // Keep IsMouseOver in sync so BaseScene treats active/hovered joystick as consuming pointer input.
            IsMouseOver = IsActive || _lastTouchStartedInside || IsPointInside(mouseVirtual, in layout);
        }

        /// <summary>
        /// Returns true if the given raw screen coordinate should be blocked from triggering world tap-to-move.
        /// </summary>
        public bool ShouldConsumeScreenPoint(Vector2 screenPoint)
        {
            if (!Visible || !IsSupportedPlatform)
                return false;

            if (IsActive || _lastTouchStartedInside)
                return true;

            return IsPointInside(ScreenToVirtual(screenPoint));
        }

        public void Reset()
        {
            _activeTouchId = null;
            _activeMouseFallback = false;
            _prevMouseLeftDown = false;
            _lastTouchStartedInside = false;
            _knobOffset = Vector2.Zero;
            Direction = Vector2.Zero;
            RawMagnitude = 0f;
            IsMouseOver = false;
        }

        private void ReleaseTouch()
        {
            _activeTouchId = null;
            _activeMouseFallback = false;
            _knobOffset = Vector2.Zero;
            Direction = Vector2.Zero;
            RawMagnitude = 0f;
        }

        private void ApplyOffset(Vector2 rawOffset, in JoystickLayout layout)
        {
            float rx = MathF.Max(layout.RadiusX, 0.0001f);
            float ry = MathF.Max(layout.RadiusY, 0.0001f);
            float normX = rawOffset.X / rx;
            float normY = rawOffset.Y / ry;
            float normalizedDist = MathF.Sqrt(normX * normX + normY * normY);

            if (normalizedDist > 1f)
            {
                normX /= normalizedDist;
                normY /= normalizedDist;
            }

            _knobOffset = new Vector2(normX * rx, normY * ry);

            bool wasActive = Direction.LengthSquared() > 0.0001f;
            Direction = MovementSpeedConfig.NormalizeJoystickBinary(new Vector2(normX, normY), wasActive, out float rawMag);
            RawMagnitude = rawMag;
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible || !IsSupportedPlatform)
                return;

            float dt = MathF.Min(MathF.Max((float)gameTime.ElapsedGameTime.TotalSeconds, 0f), 0.1f);
            float targetGlow = IsActive ? 1f : 0f;
            float glowSpeed = IsActive ? 22f : 8f;
            _activeGlowBlend = MathHelper.Lerp(_activeGlowBlend, targetGlow, Math.Clamp(glowSpeed * dt, 0f, 1f));
            if (MathF.Abs(_activeGlowBlend - targetGlow) < 0.005f)
                _activeGlowBlend = targetGlow;

            // Smoothly ease knob back to center when released.
            if (!IsActive && _knobOffset.LengthSquared() > 0.01f)
            {
                float lerp = Math.Clamp(16f * dt, 0f, 1f);
                _knobOffset = Vector2.Lerp(_knobOffset, Vector2.Zero, lerp);
                if (_knobOffset.LengthSquared() <= 0.25f)
                    _knobOffset = Vector2.Zero;
            }

            base.Update(gameTime);
            if (IsActive || _lastTouchStartedInside)
                IsMouseOver = true;
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || !IsSupportedPlatform)
                return;

            GraphicsDevice device = GraphicsManager.Instance.GraphicsDevice;
            if (device == null || device.IsDisposed)
                return;

            EnsureTextures(device);

            SpriteBatch sb = GraphicsManager.Instance.Sprite;
            JoystickLayout layout = ComputeLayout(UiScaler.VirtualSize.ToVector2());
            Vector2 centerActual = UiScaler.ToActual(layout.Center);
            Vector2 baseActual = UiScaler.ToActual(new Vector2(layout.RadiusX * 2f, layout.RadiusY * 2f)) - UiScaler.Offset;
            float baseDiameter = MathF.Max(16f, MathF.Min(baseActual.X, baseActual.Y));
            float baseHalf = baseDiameter * 0.5f;

            Vector2 knobCenterActual = UiScaler.ToActual(layout.Center + _knobOffset);
            Vector2 knobActual = UiScaler.ToActual(new Vector2(layout.KnobRadiusX * 2f, layout.KnobRadiusY * 2f)) - UiScaler.Offset;
            float knobDiameter = MathF.Max(12f, MathF.Min(knobActual.X, knobActual.Y));
            float knobHalf = knobDiameter * 0.5f;

            var baseRect = new Rectangle(
                (int)MathF.Round(centerActual.X - baseHalf),
                (int)MathF.Round(centerActual.Y - baseHalf),
                Math.Max(1, (int)MathF.Round(baseDiameter)),
                Math.Max(1, (int)MathF.Round(baseDiameter)));

            var knobRect = new Rectangle(
                (int)MathF.Round(knobCenterActual.X - knobHalf),
                (int)MathF.Round(knobCenterActual.Y - knobHalf),
                Math.Max(1, (int)MathF.Round(knobDiameter)),
                Math.Max(1, (int)MathF.Round(knobDiameter)));

            // Nearly transparent when idle so the world shows through; bright & glowing on all 4 sides when used.
            float g = _activeGlowBlend;
            float baseAlpha = MathHelper.Lerp(0.32f, 1.0f, g);
            float knobAlpha = MathHelper.Lerp(0.36f, 1.0f, g);

            // Always draw joystick with LinearClamp + mipmaps in native actual pixels so rings and chevrons stay razor-sharp.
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
                if (g > 0.01f && _cachedActiveGlowTexture != null)
                {
                    int pad = Math.Max(4, (int)MathF.Round(baseDiameter * 0.04f));
                    var glowRect = new Rectangle(baseRect.X - pad, baseRect.Y - pad, baseRect.Width + pad * 2, baseRect.Height + pad * 2);
                    sb.Draw(_cachedActiveGlowTexture, glowRect, Color.White * g);
                }

                sb.Draw(_cachedBaseTexture, baseRect, Color.White * baseAlpha);
                sb.Draw(_cachedKnobTexture, knobRect, Color.White * knobAlpha);
            }
        }

        private static void EnsureTextures(GraphicsDevice device)
        {
            if (_cachedGraphicsDevice == device &&
                _cachedBaseTexture != null && !_cachedBaseTexture.IsDisposed &&
                _cachedActiveGlowTexture != null && !_cachedActiveGlowTexture.IsDisposed &&
                _cachedKnobTexture != null && !_cachedKnobTexture.IsDisposed)
            {
                return;
            }

            _cachedBaseTexture?.Dispose();
            _cachedActiveGlowTexture?.Dispose();
            _cachedKnobTexture?.Dispose();

            _cachedBaseTexture = CreateBaseTexture(device, BaseTextureSize);
            _cachedActiveGlowTexture = CreateActiveGlowTexture(device, BaseTextureSize);
            _cachedKnobTexture = CreateKnobTexture(device, KnobTextureSize);
            _cachedGraphicsDevice = device;
        }

        private static Texture2D CreateActiveGlowTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float ringR = half * 0.92f;
            float haloSpan = size * 0.075f;
            const float glowR = 255f;
            const float glowG = 236f;
            const float glowB = 165f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist > half)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    // Soft bright halo around all 4 sides of the circular border
                    float dRing = MathF.Abs(dist - ringR);
                    float ringHalo = Math.Clamp(1f - dRing / haloSpan, 0f, 1f);
                    ringHalo *= ringHalo;

                    // Crisp glowing 4-way chevrons
                    float normX = dx / ringR;
                    float normY = dy / ringR;
                    float dChev = GetChevronDistance(normX, normY);
                    float chevHalo = Math.Clamp(1f - dChev / 0.095f, 0f, 1f);
                    chevHalo = chevHalo * chevHalo * 0.95f;

                    float a = Math.Clamp(MathF.Max(ringHalo * 0.85f, chevHalo), 0f, 1f);
                    if (a <= 0.002f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    pixels[y * size + x] = new Color(
                        (byte)Math.Clamp(MathF.Round(glowR * a), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(glowG * a), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(glowB * a), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(a * 255f), 0f, 255f));
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static float DistanceToSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float abx = bx - ax;
            float aby = by - ay;
            float apx = px - ax;
            float apy = py - ay;
            float abLenSq = abx * abx + aby * aby;
            float t = abLenSq > 0.000001f ? Math.Clamp((apx * abx + apy * aby) / abLenSq, 0f, 1f) : 0f;
            float cx = ax + abx * t;
            float cy = ay + aby * t;
            float dx = px - cx;
            float dy = py - cy;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        private static float GetChevronDistance(float nx, float ny)
        {
            const float apex = 0.855f;
            const float wingPos = 0.705f;
            const float halfWidth = 0.145f;

            // Up (^)
            float dUp = MathF.Min(
                DistanceToSegment(nx, ny, -halfWidth, -wingPos, 0f, -apex),
                DistanceToSegment(nx, ny, 0f, -apex, halfWidth, -wingPos));
            // Down (v)
            float dDown = MathF.Min(
                DistanceToSegment(nx, ny, -halfWidth, wingPos, 0f, apex),
                DistanceToSegment(nx, ny, 0f, apex, halfWidth, wingPos));
            // Left (<)
            float dLeft = MathF.Min(
                DistanceToSegment(nx, ny, -wingPos, -halfWidth, -apex, 0f),
                DistanceToSegment(nx, ny, -apex, 0f, -wingPos, halfWidth));
            // Right (>)
            float dRight = MathF.Min(
                DistanceToSegment(nx, ny, wingPos, -halfWidth, apex, 0f),
                DistanceToSegment(nx, ny, apex, 0f, wingPos, halfWidth));

            return MathF.Min(MathF.Min(dUp, dDown), MathF.Min(dLeft, dRight));
        }

        private static Texture2D CreateBaseTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];

            float half = (size - 1) * 0.5f;
            float outerR = half - 2.0f;
            float ringThickness = size * 0.011f;   // Thin faint outer ring

            // Nearly transparent neutral white-silver styling (no orange/gold).
            const float neutralR = 240f;
            const float neutralG = 244f;
            const float neutralB = 250f;
            const float baseFillAlpha = 0.04f;
            const float ringTargetA = 0.16f;       // ~10-20% alpha

            const float arrowStrokeHalf = 0.032f;
            const float arrowTargetA = 0.18f;      // ~10-20% alpha
            float aa = MathF.Max(1.1f / MathF.Max(outerR, 1f), 0.003f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);

                    if (dist > outerR + 2.0f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float edgeAlpha = Math.Clamp(outerR + 0.8f - dist, 0f, 1f);
                    float outA = baseFillAlpha * edgeAlpha;
                    float outR = neutralR * outA;
                    float outG = neutralG * outA;
                    float outB = neutralB * outA;

                    // Faint thin neutral outer ring border.
                    float innerRingR = outerR - ringThickness;
                    float ringMask = Math.Clamp(dist - innerRingR + 0.6f, 0f, 1f) * edgeAlpha;
                    if (ringMask > 0f)
                    {
                        float srcA = ringTargetA * ringMask;
                        outR = neutralR * srcA + outR * (1f - srcA);
                        outG = neutralG * srcA + outG * (1f - srcA);
                        outB = neutralB * srcA + outB * (1f - srcA);
                        outA = srcA + outA * (1f - srcA);
                    }
                    else
                    {
                        // Faint 4-way neutral chevrons around the outer ring only (never over center knob).
                        float normX = dx / outerR;
                        float normY = dy / outerR;
                        float dChev = GetChevronDistance(normX, normY);

                        float chevMask = Math.Clamp((arrowStrokeHalf + aa * 0.5f - dChev) / aa, 0f, 1f);
                        if (chevMask > 0f)
                        {
                            float srcA = arrowTargetA * chevMask * edgeAlpha;
                            outR = neutralR * srcA + outR * (1f - srcA);
                            outG = neutralG * srcA + outG * (1f - srcA);
                            outB = neutralB * srcA + outB * (1f - srcA);
                            outA = srcA + outA * (1f - srcA);
                        }
                    }

                    pixels[y * size + x] = new Color(
                        (byte)Math.Clamp(MathF.Round(outR), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(outG), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(outB), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(outA * 255f), 0f, 255f));
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateKnobTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];

            float half = (size - 1) * 0.5f;
            float radius = half - 2.0f;
            // Translucent neutral circle with thin light bright ring (30-40% alpha), NOT solid filled, NO arrows.
            float ringWidth = MathF.Max(3.0f, radius * 0.055f);
            float innerR = radius - ringWidth;
            const float fillR = 240f;
            const float fillG = 244f;
            const float fillB = 250f;
            const float fillAlpha = 0.11f;
            const float borderR = 246f;
            const float borderG = 248f;
            const float borderB = 255f;
            const float borderAlpha = 0.36f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);

                    if (dist > radius + 2.0f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float edgeAlpha = Math.Clamp(radius + 0.8f - dist, 0f, 1f);
                    float outA = fillAlpha * edgeAlpha;
                    float outR = fillR * outA;
                    float outG = fillG * outA;
                    float outB = fillB * outA;

                    // Thin translucent bright-light outer ring.
                    float ringMask = Math.Clamp(dist - innerR + 0.6f, 0f, 1f) * edgeAlpha;
                    if (ringMask > 0f)
                    {
                        float sA = borderAlpha * ringMask;
                        outR = borderR * sA + outR * (1f - sA);
                        outG = borderG * sA + outG * (1f - sA);
                        outB = borderB * sA + outB * (1f - sA);
                        outA = sA + outA * (1f - sA);
                    }

                    pixels[y * size + x] = new Color(
                        (byte)Math.Clamp(MathF.Round(outR), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(outG), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(outB), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(outA * 255f), 0f, 255f));
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        public static void DrawCircle(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;
            Rectangle rect = new Rectangle((int)(center.X - radius), (int)(center.Y - radius), (int)(radius * 2f), (int)(radius * 2f));
            sb.Draw(pixel, rect, color);
        }

        public static void DrawCircleBorder(SpriteBatch sb, Vector2 center, float radius, Color color, float thickness)
        {
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;
            UiDrawHelper.DrawBorder(sb, new Rectangle((int)(center.X - radius), (int)(center.Y - radius), (int)(radius * 2f), (int)(radius * 2f)), color, (int)thickness);
        }
    }
}
