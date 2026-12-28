using System;
using Client.Main.Controllers;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Client.Main.Controls.UI.Common;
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
        private const float DeadZone = 0.13f;
        private const float ReleaseDeadZone = 0.08f;
        private const float FullSpeedRadius = 0.78f;
        private const float KnobSizeRatio = MobileHudMetrics.JoystickKnobRefDiameter / MobileHudMetrics.JoystickRefDiameter;

        private const int BaseTextureSize = 460;
        private const int KnobTextureSize = 155;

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
        private static Texture2D _cachedKnobTexture;
        private static GraphicsDevice _cachedGraphicsDevice;

        private int? _activeTouchId;
        private bool _activeMouseFallback;
        private bool _prevMouseLeftDown;
        private Vector2 _knobOffset;
        private bool _lastTouchStartedInside;

        // Temporary debug overlay state
        private int _debugTouchCount;
        private Vector2 _debugPtrVirtual;

        /// <summary>
        /// Normalized movement direction in virtual UI space (+X right, -Y up).
        /// Returns <see cref="Vector2.Zero"/> when inside the deadzone or inactive.
        /// </summary>
        public Vector2 Direction { get; private set; }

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
            Vector2 radii = MobileHudMetrics.RefCircleRadii(viewSize, MobileHudMetrics.JoystickRefDiameter);
            Vector2 knobRadii = MobileHudMetrics.RefCircleRadii(viewSize, MobileHudMetrics.JoystickKnobRefDiameter);
            float centerX = MobileHudMetrics.RefX(viewSize, MobileHudMetrics.JoystickRefCenterX);
            float centerY = MobileHudMetrics.RefY(viewSize, MobileHudMetrics.JoystickRefCenterY);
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
            IsMouseOver = false;
        }

        private void ReleaseTouch()
        {
            _activeTouchId = null;
            _activeMouseFallback = false;
            _knobOffset = Vector2.Zero;
            Direction = Vector2.Zero;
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
                normalizedDist = 1f;
            }

            _knobOffset = new Vector2(normX * rx, normY * ry);

            float effectiveDeadZone = Direction.LengthSquared() > 0.0001f ? ReleaseDeadZone : DeadZone;
            if (normalizedDist < effectiveDeadZone)
            {
                Direction = Vector2.Zero;
                return;
            }

            float rescaled = (normalizedDist - effectiveDeadZone) / (FullSpeedRadius - effectiveDeadZone);
            Vector2 dir = new Vector2(normX / normalizedDist, normY / normalizedDist);
            Direction = dir * Math.Clamp(rescaled, 0f, 1f);
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible || !IsSupportedPlatform)
                return;

            // Smoothly ease knob back to center when released.
            if (!IsActive && _knobOffset.LengthSquared() > 0.01f)
            {
                float dt = MathF.Min(MathF.Max((float)gameTime.ElapsedGameTime.TotalSeconds, 0f), 0.1f);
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
            Vector2 center = layout.Center;

            bool active = IsActive;
            var baseRect = new Rectangle(
                (int)MathF.Round(center.X - layout.RadiusX),
                (int)MathF.Round(center.Y - layout.RadiusY),
                (int)MathF.Round(layout.RadiusX * 2f),
                (int)MathF.Round(layout.RadiusY * 2f));

            Vector2 knobCenter = center + _knobOffset;
            var knobRect = new Rectangle(
                (int)MathF.Round(knobCenter.X - layout.KnobRadiusX),
                (int)MathF.Round(knobCenter.Y - layout.KnobRadiusY),
                (int)MathF.Round(layout.KnobRadiusX * 2f),
                (int)MathF.Round(layout.KnobRadiusY * 2f));

            sb.Draw(_cachedBaseTexture, baseRect, Color.White);
            sb.Draw(_cachedKnobTexture, knobRect, Color.White * (active ? 1.0f : 0.90f));
        }

        private static void EnsureTextures(GraphicsDevice device)
        {
            if (_cachedGraphicsDevice == device &&
                _cachedBaseTexture != null && !_cachedBaseTexture.IsDisposed &&
                _cachedKnobTexture != null && !_cachedKnobTexture.IsDisposed)
            {
                return;
            }

            _cachedBaseTexture?.Dispose();
            _cachedKnobTexture?.Dispose();

            _cachedBaseTexture = CreateBaseTexture(device, BaseTextureSize);
            _cachedKnobTexture = CreateKnobTexture(device, KnobTextureSize);
            _cachedGraphicsDevice = device;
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

        private static float GetChevronAlpha(float nx, float ny, float outerR)
        {
            const float apex = 0.84f;
            const float wingPos = 0.72f;
            const float halfWidth = 0.12f;
            const float strokeHalf = 0.017f;
            float aa = MathF.Max(1.0f / MathF.Max(outerR, 1f), 0.004f);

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

            float d = MathF.Min(MathF.Min(dUp, dDown), MathF.Min(dLeft, dRight));
            return Math.Clamp((strokeHalf + aa * 0.5f - d) / aa, 0f, 1f);
        }

        private static Texture2D CreateBaseTexture(GraphicsDevice device, int size)
        {
            var texture = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];

            float half = (size - 1) * 0.5f;
            float outerR = half - 1.5f;
            const float ringThickness = 2.0f;

            // Subtle dark translucent base fill, thin muted ring, crisp 4-way muted-gold chevrons.
            const float baseFillAlpha = 0.10f;
            const float ringGray = 212f;
            const float ringTargetA = 0.30f;
            const float arrowR = 214f;
            const float arrowG = 178f;
            const float arrowB = 104f;
            const float arrowTargetA = 0.78f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);

                    if (dist > outerR + 1.5f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float edgeAlpha = Math.Clamp(outerR + 0.75f - dist, 0f, 1f);
                    float outA = baseFillAlpha * edgeAlpha;
                    float outR = 0f;
                    float outG = 0f;
                    float outB = 0f;

                    // Very faint thin outer ring
                    float innerRingR = outerR - ringThickness;
                    float ringMask = Math.Clamp(dist - innerRingR + 0.5f, 0f, 1f) * edgeAlpha;
                    if (ringMask > 0f)
                    {
                        float srcA = ringTargetA * ringMask;
                        float srcRgb = ringGray * srcA;
                        outR = srcRgb + outR * (1f - srcA);
                        outG = srcRgb + outG * (1f - srcA);
                        outB = srcRgb + outB * (1f - srcA);
                        outA = srcA + outA * (1f - srcA);
                    }
                    else
                    {
                        float normX = dx / outerR;
                        float normY = dy / outerR;
                        float chevMask = GetChevronAlpha(normX, normY, outerR);
                        if (chevMask > 0f)
                        {
                            float srcA = arrowTargetA * chevMask * edgeAlpha;
                            outR = arrowR * srcA + outR * (1f - srcA);
                            outG = arrowG * srcA + outG * (1f - srcA);
                            outB = arrowB * srcA + outB * (1f - srcA);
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

            texture.SetData(pixels);
            return texture;
        }

        private static Texture2D CreateKnobTexture(GraphicsDevice device, int size)
        {
            var texture = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];

            float half = (size - 1) * 0.5f;
            float radius = half - 1.5f;
            const float border = 2.6f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);

                    if (dist > radius + 1.5f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float edgeAlpha = Math.Clamp(radius + 0.75f - dist, 0f, 1f);
                    float radial = Math.Clamp(dist / radius, 0f, 1f);

                    float innerBorderR = radius - border;
                    float borderAlpha = Math.Clamp(dist - innerBorderR + 0.5f, 0f, 1f);

                    // Dark raised charcoal inner disc
                    float shade = 1f - radial * 0.45f;
                    const float fillA = 0.80f;
                    float fillRgb = 48f * shade * fillA;

                    // Crisp neutral gray knob rim
                    float rimA = 0.78f * borderAlpha;
                    float rimRgb = 152f * rimA;

                    float outA = (rimA + fillA * (1f - borderAlpha)) * edgeAlpha;
                    float outRgb = (rimRgb + fillRgb * (1f - borderAlpha)) * edgeAlpha;
                    byte rgb = (byte)Math.Clamp(MathF.Round(outRgb), 0f, 255f);
                    byte a = (byte)Math.Clamp(MathF.Round(outA * 255f), 0f, 255f);
                    pixels[y * size + x] = new Color(rgb, rgb, rgb, a);
                }
            }

            texture.SetData(pixels);
            return texture;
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
