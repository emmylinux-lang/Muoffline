using System;
using Client.Main.Controllers;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Mobile HUD action buttons, skill slots, page toggle, target lock, and left quick-slot bar.
    /// </summary>
    public sealed class MobileHudControl : GameControl
    {
        private const float AtkRadius = 52f;
        private const float SkillRadius = 26f;
        private const float MiniRadius = 20f;
        private const float QuickSlotSize = 44f;
        private const float QuickSlotSpacing = 8f;

        private static Texture2D _cachedCircleTexture;
        private static GraphicsDevice _cachedGraphicsDevice;

        public event Action AtkPressed;
        public event Action<int> SkillSlotPressed;
        public event Action PageTogglePressed;
        public event Action TargetLockPressed;
        public event Action<int> LeftQuickSlotPressed;

        private int _skillPageIndex;
        private bool _targetLockActive;
        private bool _isAttacking;
        private int?[] _activeSkillTouchIds = new int?[4];
        private int? _activePageTouchId;
        private int? _activeLockTouchId;
        private int?[] _activeQuickTouchIds = new int?[4];

        public bool TargetLockActive => _targetLockActive;
        public int SkillPageIndex => _skillPageIndex;

        public MobileHudControl()
        {
            Interactive = true;
            Visible = VirtualJoystickControl.IsSupportedPlatform;
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Update(gameTime);

            TouchCollection touches = TouchPanel.GetState();
            Vector2 viewSize = UiScaler.VirtualSize;

            float brX = viewSize.X - 90f;
            float brY = viewSize.Y - 90f;
            Vector2 atkCenter = new Vector2(brX, brY);

            Vector2[] skillCenters = new Vector2[4];
            float skillArcRadius = 74f;
            for (int i = 0; i < 4; i++)
            {
                float angle = MathHelper.ToRadians(-135f + i * 26f);
                skillCenters[i] = atkCenter + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * skillArcRadius;
            }

            Vector2 pageToggleCenter = atkCenter + new Vector2(-78f, 24f);
            Vector2 lockCenter = atkCenter + new Vector2(52f, 38f);

            float joystickCenterX = 56f + 78f;
            float joystickTopY = viewSize.Y - 56f - (78f * 2f);
            float quickBarY = joystickTopY - QuickSlotSize - 14f;
            float quickBarStartX = joystickCenterX - ((QuickSlotSize * 4f + QuickSlotSpacing * 3f) / 2f) + (QuickSlotSize / 2f);

            Rectangle[] quickRects = new Rectangle[4];
            for (int i = 0; i < 4; i++)
            {
                float qx = quickBarStartX + i * (QuickSlotSize + QuickSlotSpacing);
                quickRects[i] = new Rectangle((int)(qx - QuickSlotSize / 2f), (int)(quickBarY - QuickSlotSize / 2f), (int)QuickSlotSize, (int)QuickSlotSize);
            }

            MouseState mouse = Mouse.GetState();
            bool mouseLeft = mouse.LeftButton == ButtonState.Pressed;
            Vector2 mouseVirt = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));

            bool atkHitThisFrame = false;
            bool[] skillHits = new bool[4];
            bool pageHitThisFrame = false;
            bool lockHitThisFrame = false;
            bool[] quickHits = new bool[4];

            foreach (var touch in touches)
            {
                if (touch.State != TouchLocationState.Pressed && touch.State != TouchLocationState.Moved)
                    continue;

                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);
                if (Vector2.DistanceSquared(vPos, atkCenter) <= AtkRadius * AtkRadius)
                    atkHitThisFrame = true;

                for (int i = 0; i < 4; i++)
                {
                    if (Vector2.DistanceSquared(vPos, skillCenters[i]) <= (SkillRadius * 1.3f) * (SkillRadius * 1.3f))
                        skillHits[i] = true;
                }

                if (Vector2.DistanceSquared(vPos, pageToggleCenter) <= (MiniRadius * 1.4f) * (MiniRadius * 1.4f))
                    pageHitThisFrame = true;

                if (Vector2.DistanceSquared(vPos, lockCenter) <= (MiniRadius * 1.4f) * (MiniRadius * 1.4f))
                    lockHitThisFrame = true;

                for (int i = 0; i < 4; i++)
                {
                    if (quickRects[i].Contains((int)vPos.X, (int)vPos.Y))
                        quickHits[i] = true;
                }
            }

            if (touches.Count == 0 && mouseLeft)
            {
                if (Vector2.DistanceSquared(mouseVirt, atkCenter) <= AtkRadius * AtkRadius)
                    atkHitThisFrame = true;

                for (int i = 0; i < 4; i++)
                {
                    if (Vector2.DistanceSquared(mouseVirt, skillCenters[i]) <= (SkillRadius * 1.3f) * (SkillRadius * 1.3f))
                        skillHits[i] = true;
                }

                if (Vector2.DistanceSquared(mouseVirt, pageToggleCenter) <= (MiniRadius * 1.4f) * (MiniRadius * 1.4f))
                    pageHitThisFrame = true;

                if (Vector2.DistanceSquared(mouseVirt, lockCenter) <= (MiniRadius * 1.4f) * (MiniRadius * 1.4f))
                    lockHitThisFrame = true;

                for (int i = 0; i < 4; i++)
                {
                    if (quickRects[i].Contains((int)mouseVirt.X, (int)mouseVirt.Y))
                        quickHits[i] = true;
                }
            }

            _isAttacking = atkHitThisFrame;
            if (atkHitThisFrame)
                AtkPressed?.Invoke();

            for (int i = 0; i < 4; i++)
            {
                if (skillHits[i] && _activeSkillTouchIds[i] == null)
                {
                    _activeSkillTouchIds[i] = 1;
                    SkillSlotPressed?.Invoke(i);
                }
                else if (!skillHits[i])
                {
                    _activeSkillTouchIds[i] = null;
                }
            }

            if (pageHitThisFrame && _activePageTouchId == null)
            {
                _activePageTouchId = 1;
                _skillPageIndex = 1 - _skillPageIndex;
                PageTogglePressed?.Invoke();
            }
            else if (!pageHitThisFrame)
            {
                _activePageTouchId = null;
            }

            if (lockHitThisFrame && _activeLockTouchId == null)
            {
                _activeLockTouchId = 1;
                _targetLockActive = !_targetLockActive;
                TargetLockPressed?.Invoke();
            }
            else if (!lockHitThisFrame)
            {
                _activeLockTouchId = null;
            }

            for (int i = 0; i < 4; i++)
            {
                if (quickHits[i] && _activeQuickTouchIds[i] == null)
                {
                    _activeQuickTouchIds[i] = 1;
                    LeftQuickSlotPressed?.Invoke(i);
                }
                else if (!quickHits[i])
                {
                    _activeQuickTouchIds[i] = null;
                }
            }
        }

        public override void Draw(SpriteBatch sb, SpriteFont font)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Draw(sb, font);

            Vector2 viewSize = UiScaler.VirtualSize;
            float joystickTopY = viewSize.Y - 56f - (78f * 2f);
            float quickBarY = joystickTopY - QuickSlotSize - 14f;
            float quickBarStartX = joystickCenterX - ((QuickSlotSize * 4f + QuickSlotSpacing * 3f) / 2f) + (QuickSlotSize / 2f);

            Texture2D pixel = GraphicsManager.Instance.Pixel;
            for (int i = 0; i < 4; i++)
            {
                float qx = quickBarStartX + i * (QuickSlotSize + QuickSlotSpacing);
                var rect = new Rectangle((int)(qx - QuickSlotSize / 2f), (int)(quickBarY - QuickSlotSize / 2f), (int)QuickSlotSize, (int)QuickSlotSize);

                if (pixel != null)
                {
                    sb.Draw(pixel, rect, new Color(20, 22, 30, 180));
                    UiDrawHelper.DrawBorder(sb, rect, new Color(212, 175, 85, 200), 1f);
                }

                if (font != null)
                {
                    string qLabel = $"Q{i + 1}";
                    Vector2 textSize = font.MeasureString(qLabel) * 0.38f;
                    Vector2 textPos = new Vector2(rect.X + (rect.Width - textSize.X) / 2f, rect.Y + (rect.Height - textSize.Y) / 2f);
                    sb.DrawString(font, qLabel, textPos, Color.White, 0f, Vector2.Zero, 0.38f, SpriteEffects.None, 0f);
                }
            }
        }

        private static void DrawCircleButton(SpriteBatch sb, SpriteFont font, Vector2 center, float radius, string label, Color baseColor, float alpha)
        {
            var rect = new Rectangle((int)(center.X - radius), (int)(center.Y - radius), (int)(radius * 2f), (int)(radius * 2f));
            Texture2D tex = _cachedCircleTexture;
            if (tex != null)
                sb.Draw(tex, rect, baseColor * alpha);

            if (font != null && !string.IsNullOrEmpty(label))
            {
                float scale = radius > 40f ? 0.55f : 0.40f;
                Vector2 size = font.MeasureString(label) * scale;
                Vector2 pos = center - size / 2f;
                sb.DrawString(font, label, pos, Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private static void EnsureTexture(GraphicsDevice device)
        {
            if (_cachedGraphicsDevice == device && _cachedCircleTexture != null && !_cachedCircleTexture.IsDisposed)
                return;

            _cachedCircleTexture?.Dispose();
            const int size = 128;
            var texture = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float r = size * 0.46f;
            float border = size * 0.06f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist > r + 1f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float edge = Math.Clamp(r + 1f - dist, 0f, 1f);
                    if (dist >= r - border)
                        pixels[y * size + x] = new Color(212, 175, 85, (byte)(255f * edge));
                    else
                        pixels[y * size + x] = new Color(25, 28, 38, (byte)(200f * edge));
                }
            }

            texture.SetData(pixels);
            _cachedCircleTexture = texture;
            _cachedGraphicsDevice = device;
        }

            if (pageHitThisFrame && _activePageTouchId == null)
            {
                _activePageTouchId = 1;
                _skillPageIndex = 1 - _skillPageIndex;
                PageTogglePressed?.Invoke();
            }
            else if (!pageHitThisFrame)
            {
                _activePageTouchId = null;
            }
            {
                _activePageTouchId = 1;
                _skillPageIndex = 1 - _skillPageIndex;
                PageTogglePressed?.Invoke();
            }
            else if (!pageHitThisFrame)
            {
                _activePageTouchId = null;
            }

            if (lockHitThisFrame && _activeLockTouchId == null)
            {
                _activeLockTouchId = 1;
                _targetLockActive = !_targetLockActive;
                TargetLockPressed?.Invoke();
            }
            else if (!lockHitThisFrame)
            {
                _activeLockTouchId = null;
            }

            for (int i = 0; i < 4; i++)
            {
                if (quickHits[i] && _activeQuickTouchIds[i] == null)
                {
                    _activeQuickTouchIds[i] = 1;
                    LeftQuickSlotPressed?.Invoke(i);
                }
                else if (!quickHits[i])
                {
                    _activeQuickTouchIds[i] = null;
                }
            }
        }
