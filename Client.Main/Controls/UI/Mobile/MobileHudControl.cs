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
using Client.Main.Controls.UI.Common;
using Client.Main.Helpers;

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

        private static Texture2D _cachedSlotTexture;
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
            Vector2 viewSize = UiScaler.VirtualSize.ToVector2();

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

        private static Texture2D GetRoundedSlotTexture(GraphicsDevice device)
        {
            if (device == null || device.IsDisposed)
                return null;

            if (_cachedSlotTexture != null && !_cachedSlotTexture.IsDisposed && _cachedGraphicsDevice == device)
                return _cachedSlotTexture;

            _cachedSlotTexture?.Dispose();

            const int size = 48;
            const float radius = 10f;
            const float borderWidth = 2f;
            float half = (size - 1) * 0.5f;
            float inner = half - radius;

            var texture = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = MathF.Max(MathF.Abs(x - half) - inner, 0f);
                    float dy = MathF.Max(MathF.Abs(y - half) - inner, 0f);
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    float inside = Math.Clamp(radius - dist + 0.5f, 0f, 1f);
                    if (inside <= 0f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float alpha;
                    byte r, g, b;
                    if (radius - dist <= borderWidth)
                    {
                        r = 212; g = 175; b = 85;
                        alpha = inside * (200f / 255f);
                    }
                    else
                    {
                        r = 20; g = 22; b = 30;
                        alpha = inside * (180f / 255f);
                    }

                    pixels[y * size + x] = new Color(
                        (byte)(r * alpha),
                        (byte)(g * alpha),
                        (byte)(b * alpha),
                        (byte)(alpha * 255f));
                }
            }

            texture.SetData(pixels);
            _cachedSlotTexture = texture;
            _cachedGraphicsDevice = device;
            return _cachedSlotTexture;
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || !Client.Main.Controls.UI.Mobile.VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Draw(gameTime);

            using var scope = new SpriteBatchScope(GraphicsManager.Instance.Sprite, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, transform: UiScaler.SpriteTransform);
            SpriteBatch sb = GraphicsManager.Instance.Sprite;
            SpriteFont font = GraphicsManager.Instance.Font;

            Vector2 viewSize = UiScaler.VirtualSize.ToVector2();
            float joystickCenterX = 56f + 78f;
            float joystickTopY = viewSize.Y - 56f - (78f * 2f);
            float quickBarY = joystickTopY - QuickSlotSize - 14f;
            float quickBarStartX = joystickCenterX - ((QuickSlotSize * 4f + QuickSlotSpacing * 3f) / 2f) + (QuickSlotSize / 2f);

            Texture2D pixel = GraphicsManager.Instance.Pixel;
            Texture2D slotTexture = GetRoundedSlotTexture(GraphicsManager.Instance.GraphicsDevice);
            for (int i = 0; i < 4; i++)
            {
                float qx = quickBarStartX + i * (QuickSlotSize + QuickSlotSpacing);
                var rect = new Rectangle((int)(qx - QuickSlotSize / 2f), (int)(quickBarY - QuickSlotSize / 2f), (int)QuickSlotSize, (int)QuickSlotSize);

                if (slotTexture != null)
                {
                    sb.Draw(slotTexture, rect, Color.White);
                }
                else if (pixel != null)
                {
                    sb.Draw(pixel, rect, new Color(20, 22, 30, 180));
                    UiDrawHelper.DrawBorder(sb, rect, new Color(212, 175, 85, 200), (int)1f);
                }

                if (font != null)
                {
                    const string plusLabel = "+";
                    const float plusScale = 0.5f;
                    Vector2 textSize = font.MeasureString(plusLabel) * plusScale;
                    Vector2 textPos = new Vector2(
                        rect.X + (rect.Width - textSize.X) * 0.5f,
                        rect.Y + (rect.Height - textSize.Y) * 0.5f - 1f);
                    sb.DrawString(font, plusLabel, textPos, new Color(228, 202, 132, 230), 0f, Vector2.Zero, plusScale, SpriteEffects.None, 0f);
                }
            }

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

            // Draw Attack / Action button background
            Color atkColor = _isAttacking ? new Color(240, 200, 80, 220) : new Color(40, 45, 60, 160);
            VirtualJoystickControl.DrawCircle(sb, atkCenter, AtkRadius, atkColor);
            VirtualJoystickControl.DrawCircleBorder(sb, atkCenter, AtkRadius, new Color(212, 175, 85, 220), 2f);

            if (font != null)
            {
                string atkText = "ATK";
                Vector2 sz = font.MeasureString(atkText) * 0.45f;
                sb.DrawString(font, atkText, atkCenter - sz / 2f, Color.White, 0f, Vector2.Zero, 0.45f, SpriteEffects.None, 0f);
            }

            // Draw Skill buttons
            for (int i = 0; i < 4; i++)
            {
                bool activeSkill = _activeSkillTouchIds[i] != null;
                Color skColor = activeSkill ? new Color(220, 180, 60, 200) : new Color(35, 40, 55, 150);
                VirtualJoystickControl.DrawCircle(sb, skillCenters[i], SkillRadius, skColor);
                VirtualJoystickControl.DrawCircleBorder(sb, skillCenters[i], SkillRadius, new Color(180, 150, 70, 180), 1.5f);

                if (font != null)
                {
                    string sLabel = $"S{i + 1 + (_skillPageIndex * 4)}";
                    Vector2 sz = font.MeasureString(sLabel) * 0.35f;
                    sb.DrawString(font, sLabel, skillCenters[i] - sz / 2f, Color.White, 0f, Vector2.Zero, 0.35f, SpriteEffects.None, 0f);
                }
            }

            // Draw Page Toggle Button
            VirtualJoystickControl.DrawCircle(sb, pageToggleCenter, MiniRadius, new Color(40, 50, 70, 180));
            VirtualJoystickControl.DrawCircleBorder(sb, pageToggleCenter, MiniRadius, new Color(212, 175, 85, 200), 1f);
            if (font != null)
            {
                string pLabel = $"P{_skillPageIndex + 1}";
                Vector2 sz = font.MeasureString(pLabel) * 0.3f;
                sb.DrawString(font, pLabel, pageToggleCenter - sz / 2f, Color.White, 0f, Vector2.Zero, 0.3f, SpriteEffects.None, 0f);
            }

            // Draw Target Lock Button
            Color lockBg = _targetLockActive ? new Color(200, 60, 60, 200) : new Color(40, 50, 70, 180);
            VirtualJoystickControl.DrawCircle(sb, lockCenter, MiniRadius, lockBg);
            VirtualJoystickControl.DrawCircleBorder(sb, lockCenter, MiniRadius, new Color(212, 175, 85, 200), 1f);
            if (font != null)
            {
                string lLabel = "L";
                Vector2 sz = font.MeasureString(lLabel) * 0.4f;
                sb.DrawString(font, lLabel, lockCenter - sz / 2f, Color.White, 0f, Vector2.Zero, 0.4f, SpriteEffects.None, 0f);
            }
        }
    }
}
