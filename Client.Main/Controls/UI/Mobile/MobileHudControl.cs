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
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Helpers;

    /// <summary>
    /// Mobile HUD action buttons, skill slots, page toggle, target lock, chat button, and left quick-slot bar.
    /// </summary>
    public sealed class MobileHudControl : GameControl
    {
        private const float ChatGapToClusterRatio = 0.012f;
        private const float ChatGapToLogRatio = 0.010f;
        private const float ChatBottomMarginAboveExp = 8f;
        private const float ChatMinWidth = 120f;

        // Bottom-right cluster geometry in screen-height-normalized units relative to ATK center (0, 0).
        // ATK diameter = 10% H (r=5% H), surrounding buttons = 9% H (r=4.5% H).
        // Ring radius = 12.2% H with >= 50° angular step guarantees >= 1.3% H (~9.5px @ 720p) edge gap between all pairs.
        private const float SkillRingRadiusHeightRatio = 0.122f;
        private const float SkillArcStartDeg = -195f;
        private const float SkillArcStepDeg = 50f;
        private const float SwordAngleDeg = 5f;
        private const float LockAngleDeg = 55f;
        private const float PageAngleDeg = 105f;

        // Quick-slot bar (4 square potion slots of 7% H) anchored right above the joystick.
        private const float QuickSlotGapYHeightRatio = 0.014f;
        private const float QuickSlotSpacingHeightRatio = 0.008f;

        private const int CircleTextureSize = 128;
        private const int IconTextureSize = 64;

        // Precomputed theme colors (premultiplied via Color.FromNonPremultiplied).
        private static readonly Color BtnFillNormal = Color.FromNonPremultiplied(22, 26, 36, 190);
        private static readonly Color BtnFillAtkNormal = Color.FromNonPremultiplied(32, 36, 50, 200);
        private static readonly Color BtnFillPressed = Color.FromNonPremultiplied(226, 186, 74, 225);
        private static readonly Color BtnFillLockActive = Color.FromNonPremultiplied(195, 55, 55, 220);
        private static readonly Color BtnBorderGold = Color.FromNonPremultiplied(212, 175, 85, 230);
        private static readonly Color BtnBorderSkill = Color.FromNonPremultiplied(196, 165, 86, 210);
        private static readonly Color BtnBorderLockActive = Color.FromNonPremultiplied(255, 190, 120, 240);
        private static readonly Color PlusLabelColor = Color.FromNonPremultiplied(228, 202, 132, 240);
        private static readonly Color IconColorNormal = Color.FromNonPremultiplied(245, 238, 220, 245);
        private static readonly Color IconColorPressed = Color.FromNonPremultiplied(255, 255, 255, 255);

        private static Texture2D _cachedSlotTexture;
        private static Texture2D _cachedCircleTexture;
        private static Texture2D _cachedThickRingTexture;
        private static Texture2D _cachedThinRingTexture;
        private static Texture2D _cachedSwordTexture;
        private static Texture2D _cachedCrosshairTexture;
        private static Texture2D _cachedChatIconTexture;
        private static GraphicsDevice _cachedGraphicsDevice;

        public event Action AtkPressed;
        public event Action<int> SkillSlotPressed;
        public event Action SwordPressed;
        public event Action PageTogglePressed;
        public event Action TargetLockPressed;
        public event Action ChatPressed;
        public event Action<int> LeftQuickSlotPressed;

        private const int MouseFallbackTouchId = int.MinValue;

        private VirtualJoystickControl _joystick;
        private int _skillPageIndex;
        private bool _targetLockActive;
        private bool _chatActive;
        private bool _isAttacking;
        private bool _prevMouseLeftDown;
        private int? _activeAtkTouchId;
        private readonly int?[] _activeSkillTouchIds = new int?[4];
        private readonly string[] _skillSlotLabels = new string[4];
        private readonly string[] _quickSlotLabels = new string[4];
        private int? _activeSwordTouchId;
        private int? _activePageTouchId;
        private int? _activeLockTouchId;
        private int? _activeChatTouchId;
        private readonly int?[] _activeQuickTouchIds = new int?[4];

        /// <summary>
        /// Associated virtual joystick whose active touch ID must never trigger HUD buttons.
        /// </summary>
        public VirtualJoystickControl Joystick
        {
            get => _joystick;
            set => _joystick = value;
        }

        public bool TargetLockActive => _targetLockActive;
        public int SkillPageIndex => _skillPageIndex;
        public bool ChatActive
        {
            get => _chatActive;
            set => _chatActive = value;
        }

        public void SetTargetLockActive(bool active)
        {
            _targetLockActive = active;
        }

        public void SetSkillSlotLabel(int slotIndex, string label)
        {
            if ((uint)slotIndex < 4)
                _skillSlotLabels[slotIndex] = label;
        }

        public void SetQuickSlotLabel(int slotIndex, string label)
        {
            if ((uint)slotIndex < 4)
                _quickSlotLabels[slotIndex] = label;
        }

        public readonly struct MobileChatLayout
        {
            public readonly int X;
            public readonly int Width;
            public readonly int Height;
            public readonly int BottomY;

            public MobileChatLayout(int x, int width, int height, int bottomY)
            {
                X = x;
                Width = width;
                Height = height;
                BottomY = bottomY;
            }
        }

        private readonly struct CircleButton
        {
            public readonly Vector2 Center;
            public readonly float RadiusX;
            public readonly float RadiusY;

            public CircleButton(Vector2 center, float radiusX, float radiusY)
            {
                Center = center;
                RadiusX = radiusX;
                RadiusY = radiusY;
            }

            public bool Contains(Vector2 point)
            {
                return MobileHudMetrics.ContainsEllipse(point, Center, RadiusX, RadiusY);
            }

            public Rectangle GetBounds()
            {
                return new Rectangle(
                    (int)MathF.Round(Center.X - RadiusX),
                    (int)MathF.Round(Center.Y - RadiusY),
                    (int)MathF.Round(RadiusX * 2f),
                    (int)MathF.Round(RadiusY * 2f));
            }
        }

        private readonly struct HudLayout
        {
            public readonly CircleButton Atk;
            public readonly CircleButton Skill0;
            public readonly CircleButton Skill1;
            public readonly CircleButton Skill2;
            public readonly CircleButton Skill3;
            public readonly CircleButton Sword;
            public readonly CircleButton PageToggle;
            public readonly CircleButton TargetLock;
            public readonly CircleButton Chat;
            public readonly MobileChatLayout ChatArea;
            public readonly Rectangle Quick0;
            public readonly Rectangle Quick1;
            public readonly Rectangle Quick2;
            public readonly Rectangle Quick3;

            public HudLayout(
                CircleButton atk,
                CircleButton skill0,
                CircleButton skill1,
                CircleButton skill2,
                CircleButton skill3,
                CircleButton sword,
                CircleButton pageToggle,
                CircleButton targetLock,
                CircleButton chat,
                MobileChatLayout chatArea,
                Rectangle quick0,
                Rectangle quick1,
                Rectangle quick2,
                Rectangle quick3)
            {
                Atk = atk;
                Skill0 = skill0;
                Skill1 = skill1;
                Skill2 = skill2;
                Skill3 = skill3;
                Sword = sword;
                PageToggle = pageToggle;
                TargetLock = targetLock;
                Chat = chat;
                ChatArea = chatArea;
                Quick0 = quick0;
                Quick1 = quick1;
                Quick2 = quick2;
                Quick3 = quick3;
            }

            public CircleButton GetSkill(int index)
            {
                return index switch
                {
                    0 => Skill0,
                    1 => Skill1,
                    2 => Skill2,
                    _ => Skill3
                };
            }

            public Rectangle GetQuickSlot(int index)
            {
                return index switch
                {
                    0 => Quick0,
                    1 => Quick1,
                    2 => Quick2,
                    _ => Quick3
                };
            }
        }

        public MobileHudControl()
        {
            Interactive = true;
            Visible = VirtualJoystickControl.IsSupportedPlatform;
        }

        private static Vector2 PolarOffset(float distance, float angleDeg)
        {
            float rad = MathHelper.ToRadians(angleDeg);
            return new Vector2(MathF.Cos(rad) * distance, MathF.Sin(rad) * distance);
        }

        /// <summary>
        /// Single source of truth for both rendering (Draw) and hit-testing (Update).
        /// Computes proportional mobile sizes (ATK 10% H, skill/round buttons 9% H, quick slots 7% H,
        /// chat 21% W x 17% H) strictly inside safe-area insets with zero overlap.
        /// </summary>
        private static HudLayout ComputeLayout(Vector2 viewSize)
        {
            MobileHudMetrics.SafeInsets safe = MobileHudMetrics.GetSafeInsets(viewSize);
            float y2x = MobileHudMetrics.HeightToWidthAspectFactor;

            float atkR = viewSize.Y * MobileHudMetrics.AtkDiameterHeightRatio * 0.5f;
            float skillR = viewSize.Y * MobileHudMetrics.SkillDiameterHeightRatio * 0.5f;
            float ringR = viewSize.Y * SkillRingRadiusHeightRatio;

            // Compute offsets in isotropic height-scaled units, then apply y2x to X so circles stay round under Stretch.
            Vector2 s0Rel = PolarOffset(ringR, SkillArcStartDeg);
            Vector2 s1Rel = PolarOffset(ringR, SkillArcStartDeg + SkillArcStepDeg);
            Vector2 s2Rel = PolarOffset(ringR, SkillArcStartDeg + SkillArcStepDeg * 2f);
            Vector2 s3Rel = PolarOffset(ringR, SkillArcStartDeg + SkillArcStepDeg * 3f);
            Vector2 swordRel = PolarOffset(ringR, SwordAngleDeg);
            Vector2 lockRel = PolarOffset(ringR, LockAngleDeg);
            Vector2 pageRel = PolarOffset(ringR, PageAngleDeg);

            float minX = MathF.Min(-atkR,
                MathF.Min(MathF.Min(s0Rel.X - skillR, s1Rel.X - skillR),
                MathF.Min(MathF.Min(s2Rel.X - skillR, s3Rel.X - skillR),
                MathF.Min(swordRel.X - skillR,
                MathF.Min(pageRel.X - skillR, lockRel.X - skillR)))));
            float maxX = MathF.Max(atkR,
                MathF.Max(MathF.Max(s0Rel.X + skillR, s1Rel.X + skillR),
                MathF.Max(MathF.Max(s2Rel.X + skillR, s3Rel.X + skillR),
                MathF.Max(swordRel.X + skillR,
                MathF.Max(pageRel.X + skillR, lockRel.X + skillR)))));
            float minY = MathF.Min(-atkR,
                MathF.Min(MathF.Min(s0Rel.Y - skillR, s1Rel.Y - skillR),
                MathF.Min(MathF.Min(s2Rel.Y - skillR, s3Rel.Y - skillR),
                MathF.Min(swordRel.Y - skillR,
                MathF.Min(pageRel.Y - skillR, lockRel.Y - skillR)))));
            float maxY = MathF.Max(atkR,
                MathF.Max(MathF.Max(s0Rel.Y + skillR, s1Rel.Y + skillR),
                MathF.Max(MathF.Max(s2Rel.Y + skillR, s3Rel.Y + skillR),
                MathF.Max(swordRel.Y + skillR,
                MathF.Max(pageRel.Y + skillR, lockRel.Y + skillR)))));

            float clusterW = (maxX - minX) * y2x;
            float clusterH = maxY - minY;
            float availW = MathF.Max(viewSize.X - safe.Left - safe.Right, 1f);
            float availH = MathF.Max(viewSize.Y - safe.Top - safe.Bottom, 1f);
            float scale = MathF.Min(1f, MathF.Min(availW / MathF.Max(clusterW, 1f), availH / MathF.Max(clusterH, 1f)));

            Vector2 atkCenter = new Vector2(
                viewSize.X - safe.Right - maxX * y2x * scale,
                viewSize.Y - safe.Bottom - maxY * scale);

            static Vector2 ScaleOffset(Vector2 rel, float aspectX, float s) => new Vector2(rel.X * aspectX * s, rel.Y * s);

            float atkRx = atkR * y2x * scale;
            float atkRy = atkR * scale;
            float skillRx = skillR * y2x * scale;
            float skillRy = skillR * scale;

            var atk = new CircleButton(atkCenter, atkRx, atkRy);
            var skill0 = new CircleButton(atkCenter + ScaleOffset(s0Rel, y2x, scale), skillRx, skillRy);
            var skill1 = new CircleButton(atkCenter + ScaleOffset(s1Rel, y2x, scale), skillRx, skillRy);
            var skill2 = new CircleButton(atkCenter + ScaleOffset(s2Rel, y2x, scale), skillRx, skillRy);
            var skill3 = new CircleButton(atkCenter + ScaleOffset(s3Rel, y2x, scale), skillRx, skillRy);
            var sword = new CircleButton(atkCenter + ScaleOffset(swordRel, y2x, scale), skillRx, skillRy);
            var pageToggle = new CircleButton(atkCenter + ScaleOffset(pageRel, y2x, scale), skillRx, skillRy);
            var targetLock = new CircleButton(atkCenter + ScaleOffset(lockRel, y2x, scale), skillRx, skillRy);

            // Left quick-slot bar (4 square potion slots of 7% H) anchored right above the virtual joystick.
            VirtualJoystickControl.JoystickLayout joystick = VirtualJoystickControl.ComputeLayout(viewSize);
            Vector2 slotSize = MobileHudMetrics.SquareSizeFromHeightRatio(viewSize, MobileHudMetrics.QuickSlotSizeHeightRatio);
            int slotW = Math.Max(20, (int)MathF.Round(slotSize.X));
            int slotH = Math.Max(20, (int)MathF.Round(slotSize.Y));
            int slotGap = Math.Max(3, (int)MathF.Round(viewSize.Y * QuickSlotSpacingHeightRatio * y2x));
            int quickBarW = slotW * 4 + slotGap * 3;
            int quickBarLeft = (int)MathF.Round(joystick.Center.X - quickBarW * 0.5f);
            quickBarLeft = Math.Max((int)MathF.Round(safe.Left), quickBarLeft);
            int quickGapY = Math.Max(4, (int)MathF.Round(viewSize.Y * QuickSlotGapYHeightRatio));
            int slotTop = Math.Max((int)MathF.Round(safe.Top), (int)MathF.Round(joystick.Top - quickGapY - slotH));

            var quick0 = new Rectangle(quickBarLeft + 0 * (slotW + slotGap), slotTop, slotW, slotH);
            var quick1 = new Rectangle(quickBarLeft + 1 * (slotW + slotGap), slotTop, slotW, slotH);
            var quick2 = new Rectangle(quickBarLeft + 2 * (slotW + slotGap), slotTop, slotW, slotH);
            var quick3 = new Rectangle(quickBarLeft + 3 * (slotW + slotGap), slotTop, slotW, slotH);

            // Bottom-center chat log (21% W x 17% H) + circular chat button (9% H) on its right,
            // strictly clear of joystick/quick-slots on the left, action cluster on the right, and EXP bar below.
            float chatGapToCluster = viewSize.X * ChatGapToClusterRatio;
            float chatGapToLog = MathF.Max(6f, viewSize.Y * ChatGapToLogRatio * y2x);
            float leftSafe = MathF.Max(joystick.Right, quickBarLeft + quickBarW) + chatGapToCluster;
            float rightClusterLeft = atkCenter.X + minX * y2x * scale;
            float rightSafe = rightClusterLeft - chatGapToCluster;
            float bottomY = MathF.Min(
                viewSize.Y - safe.Bottom,
                viewSize.Y - ExperienceBarControl.BAR_HEIGHT - ChatBottomMarginAboveExp);

            float chatDiameterX = skillRx * 2f;
            float maxChatW = MathF.Max(ChatMinWidth, rightSafe - leftSafe - chatGapToLog - chatDiameterX);
            float desiredChatW = viewSize.X * MobileHudMetrics.ChatWidthRatio;
            float chatW = Math.Clamp(MathF.Round(desiredChatW), MathF.Min(ChatMinWidth, maxChatW), maxChatW);
            float chatH = MathF.Round(viewSize.Y * MobileHudMetrics.ChatHeightRatio);
            float chatX = MathF.Round((viewSize.X - chatW) * 0.5f);
            float maxChatX = rightSafe - chatDiameterX - chatGapToLog - chatW;
            chatX = MathF.Max(leftSafe, MathF.Min(chatX, maxChatX));

            var chatArea = new MobileChatLayout(
                (int)MathF.Round(chatX),
                (int)MathF.Round(chatW),
                (int)MathF.Round(chatH),
                (int)MathF.Round(bottomY));
            var chatBtn = new CircleButton(
                new Vector2(chatArea.X + chatArea.Width + chatGapToLog + skillRx, bottomY - skillRy),
                skillRx,
                skillRy);

            return new HudLayout(
                atk, skill0, skill1, skill2, skill3, sword, pageToggle, targetLock, chatBtn, chatArea,
                quick0, quick1, quick2, quick3);
        }

        /// <summary>
        /// Returns the bottom-center mobile chat log anchor guaranteed clear of the joystick and right button cluster.
        /// </summary>
        public static MobileChatLayout ComputeMobileChatLayout(Vector2 viewSize)
        {
            return ComputeLayout(viewSize).ChatArea;
        }

        /// <summary>
        /// Returns true if the raw screen coordinate hits any mobile HUD button or quick slot.
        /// </summary>
        public bool ShouldConsumeScreenPoint(Vector2 screenPoint)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return false;

            Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
            HudLayout layout = ComputeLayout(UiScaler.VirtualSize.ToVector2());
            bool atkHit = false;
            Span<bool> skillHits = stackalloc bool[4];
            bool swordHit = false;
            bool pageHit = false;
            bool lockHit = false;
            bool chatHit = false;
            Span<bool> quickHits = stackalloc bool[4];

            TestPointerHits(vPos, in layout, ref atkHit, skillHits, ref swordHit, ref pageHit, ref lockHit, ref chatHit, quickHits);

            if (atkHit || swordHit || pageHit || lockHit || chatHit)
                return true;

            for (int i = 0; i < 4; i++)
            {
                if (skillHits[i] || quickHits[i])
                    return true;
            }

            return false;
        }

        private static void TestPointerHits(
            Vector2 vPos,
            in HudLayout layout,
            ref bool atkHit,
            Span<bool> skillHits,
            ref bool swordHit,
            ref bool pageHit,
            ref bool lockHit,
            ref bool chatHit,
            Span<bool> quickHits)
        {
            if (layout.Atk.Contains(vPos))
                atkHit = true;

            for (int i = 0; i < 4; i++)
            {
                if (layout.GetSkill(i).Contains(vPos))
                    skillHits[i] = true;
            }

            if (layout.Sword.Contains(vPos))
                swordHit = true;

            if (layout.PageToggle.Contains(vPos))
                pageHit = true;

            if (layout.TargetLock.Contains(vPos))
                lockHit = true;

            if (layout.Chat.Contains(vPos))
                chatHit = true;

            int px = (int)vPos.X;
            int py = (int)vPos.Y;
            for (int i = 0; i < 4; i++)
            {
                if (layout.GetQuickSlot(i).Contains(px, py))
                    quickHits[i] = true;
            }
        }

        private void ProcessPointer(
            int pointerId,
            bool isNewPress,
            Vector2 vPos,
            in HudLayout layout,
            ref bool atkHeld,
            ref bool swordHeld,
            ref bool pageHeld,
            ref bool lockHeld,
            ref bool chatHeld,
            Span<bool> skillHeld,
            Span<bool> quickHeld,
            ref bool pagePressed,
            ref bool lockPressed,
            ref bool chatPressed,
            Span<bool> skillPressed,
            Span<bool> quickPressed)
        {
            if (layout.Atk.Contains(vPos))
            {
                if (_activeAtkTouchId == pointerId)
                {
                    atkHeld = true;
                }
                else if (isNewPress && _activeAtkTouchId == null)
                {
                    _activeAtkTouchId = pointerId;
                    atkHeld = true;
                }
            }

            for (int i = 0; i < 4; i++)
            {
                if (!layout.GetSkill(i).Contains(vPos))
                    continue;

                if (_activeSkillTouchIds[i] == pointerId)
                {
                    skillHeld[i] = true;
                }
                else if (isNewPress && _activeSkillTouchIds[i] == null)
                {
                    _activeSkillTouchIds[i] = pointerId;
                    skillHeld[i] = true;
                    skillPressed[i] = true;
                }
            }

            if (layout.Sword.Contains(vPos))
            {
                if (_activeSwordTouchId == pointerId)
                {
                    swordHeld = true;
                }
                else if (isNewPress && _activeSwordTouchId == null)
                {
                    _activeSwordTouchId = pointerId;
                    swordHeld = true;
                }
            }

            if (layout.PageToggle.Contains(vPos))
            {
                if (_activePageTouchId == pointerId)
                {
                    pageHeld = true;
                }
                else if (isNewPress && _activePageTouchId == null)
                {
                    _activePageTouchId = pointerId;
                    pageHeld = true;
                    pagePressed = true;
                }
            }

            if (layout.TargetLock.Contains(vPos))
            {
                if (_activeLockTouchId == pointerId)
                {
                    lockHeld = true;
                }
                else if (isNewPress && _activeLockTouchId == null)
                {
                    _activeLockTouchId = pointerId;
                    lockHeld = true;
                    lockPressed = true;
                }
            }

            if (layout.Chat.Contains(vPos))
            {
                if (_activeChatTouchId == pointerId)
                {
                    chatHeld = true;
                }
                else if (isNewPress && _activeChatTouchId == null)
                {
                    _activeChatTouchId = pointerId;
                    chatHeld = true;
                    chatPressed = true;
                }
            }

            int px = (int)vPos.X;
            int py = (int)vPos.Y;
            for (int i = 0; i < 4; i++)
            {
                if (!layout.GetQuickSlot(i).Contains(px, py))
                    continue;

                if (_activeQuickTouchIds[i] == pointerId)
                {
                    quickHeld[i] = true;
                }
                else if (isNewPress && _activeQuickTouchIds[i] == null)
                {
                    _activeQuickTouchIds[i] = pointerId;
                    quickHeld[i] = true;
                    quickPressed[i] = true;
                }
            }
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Update(gameTime);

            Vector2 viewSize = UiScaler.VirtualSize.ToVector2();
            HudLayout layout = ComputeLayout(viewSize);

            TouchCollection touches = TouchPanel.GetState();
            MouseState mouse = Mouse.GetState();
            bool mouseLeft = mouse.LeftButton == ButtonState.Pressed;
            int? joystickTouchId = _joystick?.ActiveTouchId;

            bool atkHeld = false;
            bool swordHeld = false;
            bool pageHeld = false;
            bool lockHeld = false;
            bool chatHeld = false;
            Span<bool> skillHeld = stackalloc bool[4];
            Span<bool> quickHeld = stackalloc bool[4];

            bool pagePressed = false;
            bool lockPressed = false;
            bool chatPressed = false;
            Span<bool> skillPressed = stackalloc bool[4];
            Span<bool> quickPressed = stackalloc bool[4];

            if (touches.Count > 0)
            {
                for (int t = 0; t < touches.Count; t++)
                {
                    TouchLocation touch = touches[t];
                    if (touch.State != TouchLocationState.Pressed && touch.State != TouchLocationState.Moved)
                        continue;

                    // Ignore the finger currently owning the virtual joystick so dragging it never triggers buttons.
                    if (joystickTouchId.HasValue && touch.Id == joystickTouchId.Value)
                        continue;

                    bool isPressed = touch.State == TouchLocationState.Pressed;
                    Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);

                    ProcessPointer(
                        touch.Id,
                        isPressed,
                        vPos,
                        in layout,
                        ref atkHeld,
                        ref swordHeld,
                        ref pageHeld,
                        ref lockHeld,
                        ref chatHeld,
                        skillHeld,
                        quickHeld,
                        ref pagePressed,
                        ref lockPressed,
                        ref chatPressed,
                        skillPressed,
                        quickPressed);
                }
            }
            else if (mouseLeft)
            {
                bool mouseJustPressed = !_prevMouseLeftDown;
                Vector2 mouseVirt = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));

                ProcessPointer(
                    MouseFallbackTouchId,
                    mouseJustPressed,
                    mouseVirt,
                    in layout,
                    ref atkHeld,
                    ref swordHeld,
                    ref pageHeld,
                    ref lockHeld,
                    ref chatHeld,
                    skillHeld,
                    quickHeld,
                    ref pagePressed,
                    ref lockPressed,
                    ref chatPressed,
                    skillPressed,
                    quickPressed);
            }

            _prevMouseLeftDown = mouseLeft;

            if (!atkHeld)
                _activeAtkTouchId = null;
            _isAttacking = atkHeld;
            if (atkHeld)
                AtkPressed?.Invoke();

            for (int i = 0; i < 4; i++)
            {
                if (!skillHeld[i])
                    _activeSkillTouchIds[i] = null;
                if (skillPressed[i])
                    SkillSlotPressed?.Invoke(i);
            }

            if (!swordHeld)
                _activeSwordTouchId = null;
            if (swordHeld)
                SwordPressed?.Invoke();

            if (!pageHeld)
                _activePageTouchId = null;
            if (pagePressed)
            {
                _skillPageIndex = 1 - _skillPageIndex;
                PageTogglePressed?.Invoke();
            }

            if (!lockHeld)
                _activeLockTouchId = null;
            if (lockPressed)
                TargetLockPressed?.Invoke();

            if (!chatHeld)
                _activeChatTouchId = null;
            if (chatPressed)
                ChatPressed?.Invoke();

            for (int i = 0; i < 4; i++)
            {
                if (!quickHeld[i])
                    _activeQuickTouchIds[i] = null;
                if (quickPressed[i])
                    LeftQuickSlotPressed?.Invoke(i);
            }
        }

        private static void EnsureTextures(GraphicsDevice device)
        {
            if (device == null || device.IsDisposed)
                return;

            if (_cachedGraphicsDevice == device &&
                _cachedSlotTexture != null && !_cachedSlotTexture.IsDisposed &&
                _cachedCircleTexture != null && !_cachedCircleTexture.IsDisposed &&
                _cachedThickRingTexture != null && !_cachedThickRingTexture.IsDisposed &&
                _cachedThinRingTexture != null && !_cachedThinRingTexture.IsDisposed &&
                _cachedSwordTexture != null && !_cachedSwordTexture.IsDisposed &&
                _cachedCrosshairTexture != null && !_cachedCrosshairTexture.IsDisposed &&
                _cachedChatIconTexture != null && !_cachedChatIconTexture.IsDisposed)
            {
                return;
            }

            _cachedSlotTexture?.Dispose();
            _cachedCircleTexture?.Dispose();
            _cachedThickRingTexture?.Dispose();
            _cachedThinRingTexture?.Dispose();
            _cachedSwordTexture?.Dispose();
            _cachedCrosshairTexture?.Dispose();
            _cachedChatIconTexture?.Dispose();

            _cachedSlotTexture = CreateRoundedSlotTexture(device);
            _cachedCircleTexture = CreateCircleFillTexture(device, CircleTextureSize);
            _cachedThickRingTexture = CreateCircleRingTexture(device, CircleTextureSize, 6.5f);
            _cachedThinRingTexture = CreateCircleRingTexture(device, CircleTextureSize, 8.5f);
            _cachedSwordTexture = CreateSwordIconTexture(device, IconTextureSize);
            _cachedCrosshairTexture = CreateCrosshairIconTexture(device, IconTextureSize);
            _cachedChatIconTexture = CreateChatIconTexture(device, IconTextureSize);
            _cachedGraphicsDevice = device;
        }

        private static Texture2D CreateChatIconTexture(GraphicsDevice device, int size)
        {
            var texture = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Rounded speech bubble body centered slightly above origin.
                    float bubbleDist = SdBox(nx, ny + 0.08f, 0.44f, 0.30f) - 0.22f;

                    // Simple bottom-left triangular tail pointing down-left.
                    float tailDist = float.MaxValue;
                    if (ny >= 0.28f && ny <= 0.68f)
                    {
                        float t = (ny - 0.28f) / 0.40f;
                        float left = MathHelper.Lerp(-0.36f, -0.44f, t);
                        float right = MathHelper.Lerp(-0.04f, -0.44f, t);
                        float dx = MathF.Max(left - nx, nx - right);
                        tailDist = MathF.Max(dx, MathF.Max(0.28f - ny, ny - 0.68f));
                    }

                    float bodyDist = MathF.Min(bubbleDist, tailDist);

                    // 3 subtle dot cutouts inside the bubble.
                    float d0 = MathF.Sqrt((nx + 0.26f) * (nx + 0.26f) + (ny + 0.08f) * (ny + 0.08f)) - 0.085f;
                    float d1 = MathF.Sqrt(nx * nx + (ny + 0.08f) * (ny + 0.08f)) - 0.085f;
                    float d2 = MathF.Sqrt((nx - 0.26f) * (nx - 0.26f) + (ny + 0.08f) * (ny + 0.08f)) - 0.085f;
                    float dotsDist = MathF.Min(d0, MathF.Min(d1, d2));

                    float alpha = Math.Clamp(0.5f - bodyDist * (half * 0.7f), 0f, 1f);
                    float dotCutout = Math.Clamp(0.5f - dotsDist * (half * 0.7f), 0f, 1f);
                    alpha *= (1f - dotCutout);

                    byte v = (byte)(alpha * 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            texture.SetData(pixels);
            return texture;
        }

        private static Texture2D CreateRoundedSlotTexture(GraphicsDevice device)
        {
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
            return texture;
        }

        private static Texture2D CreateCircleFillTexture(GraphicsDevice device, int size)
        {
            var texture = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float radius = size * 0.5f - 2f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = MathF.Sqrt((x - half) * (x - half) + (y - half) * (y - half));
                    float alpha = Math.Clamp(radius - dist + 0.75f, 0f, 1f);
                    byte v = (byte)(alpha * 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            texture.SetData(pixels);
            return texture;
        }

        private static Texture2D CreateCircleRingTexture(GraphicsDevice device, int size, float thickness)
        {
            var texture = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float outerR = size * 0.5f - 1.5f;
            float innerR = outerR - thickness;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = MathF.Sqrt((x - half) * (x - half) + (y - half) * (y - half));
                    float outerAlpha = Math.Clamp(outerR - dist + 0.75f, 0f, 1f);
                    float innerAlpha = Math.Clamp(dist - innerR + 0.75f, 0f, 1f);
                    float alpha = outerAlpha * innerAlpha;
                    byte v = (byte)(alpha * 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            texture.SetData(pixels);
            return texture;
        }

        private static float SdBox(float px, float py, float halfW, float halfH)
        {
            float dx = MathF.Abs(px) - halfW;
            float dy = MathF.Abs(py) - halfH;
            float ox = MathF.Max(dx, 0f);
            float oy = MathF.Max(dy, 0f);
            return MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(dx, dy), 0f);
        }

        private static Texture2D CreateSwordIconTexture(GraphicsDevice device, int size)
        {
            var texture = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            const float invSqrt2 = 0.70710678f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Normalize to [-1, 1] with +Y up.
                    float nx = (x - half) / half;
                    float ny = (half - y) / half;

                    // Rotate into sword-local space: +v points toward top-right blade tip.
                    float u = (nx - ny) * invSqrt2;
                    float v = (nx + ny) * invSqrt2;

                    // Blade body + tapered tip.
                    float bladeDist = float.MaxValue;
                    if (v >= -0.10f && v <= 0.80f)
                    {
                        float halfW = v <= 0.46f
                            ? 0.115f
                            : 0.115f * Math.Clamp((0.76f - v) / 0.30f, 0f, 1f);
                        bladeDist = MathF.Max(MathF.Abs(u) - halfW, MathF.Max(-0.08f - v, v - 0.76f));
                    }

                    // Crossguard.
                    float guardDist = SdBox(u, v + 0.14f, 0.34f, 0.065f);

                    // Grip / hilt.
                    float gripDist = SdBox(u, v + 0.38f, 0.068f, 0.19f);

                    // Pommel.
                    float pommelDist = MathF.Sqrt(u * u + (v + 0.62f) * (v + 0.62f)) - 0.11f;

                    float dist = MathF.Min(MathF.Min(bladeDist, guardDist), MathF.Min(gripDist, pommelDist));
                    float alpha = Math.Clamp(0.5f - dist * (half * 0.65f), 0f, 1f);
                    if (alpha <= 0f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    // Subtle steel ridge shading along the blade for clarity.
                    float shade = 1f;
                    if (bladeDist <= guardDist && bladeDist <= gripDist && bladeDist <= pommelDist)
                    {
                        shade = u >= 0f ? 1f : 0.80f;
                    }

                    byte rgb = (byte)(alpha * shade * 255f);
                    byte a = (byte)(alpha * 255f);
                    pixels[y * size + x] = new Color(rgb, rgb, rgb, a);
                }
            }

            texture.SetData(pixels);
            return texture;
        }

        private static Texture2D CreateCrosshairIconTexture(GraphicsDevice device, int size)
        {
            var texture = new Texture2D(device, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = MathF.Sqrt(nx * nx + ny * ny);

                    // Outer reticle ring.
                    float ringDist = MathF.Abs(r - 0.52f) - 0.065f;

                    // 4 cardinal ticks.
                    float tickH = SdBox(MathF.Abs(nx) - 0.58f, ny, 0.24f, 0.055f);
                    float tickV = SdBox(nx, MathF.Abs(ny) - 0.58f, 0.055f, 0.24f);

                    // Center dot.
                    float dotDist = r - 0.12f;

                    float dist = MathF.Min(MathF.Min(ringDist, dotDist), MathF.Min(tickH, tickV));
                    float alpha = Math.Clamp(0.5f - dist * (half * 0.7f), 0f, 1f);
                    byte v = (byte)(alpha * 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            texture.SetData(pixels);
            return texture;
        }

        private static void DrawRoundButton(
            SpriteBatch sb,
            in CircleButton btn,
            Color fillColor,
            Color borderColor,
            bool useThickRing)
        {
            Rectangle bounds = btn.GetBounds();
            if (_cachedCircleTexture != null)
                sb.Draw(_cachedCircleTexture, bounds, fillColor);

            Texture2D ring = useThickRing ? _cachedThickRingTexture : _cachedThinRingTexture;
            if (ring != null)
                sb.Draw(ring, bounds, borderColor);
        }

        private static void DrawCenteredLabel(
            SpriteBatch sb,
            SpriteFont font,
            in CircleButton btn,
            string label,
            Color color,
            float preferredScale,
            float yOffset = 0f)
        {
            if (font == null || string.IsNullOrEmpty(label))
                return;

            Vector2 rawSize = font.MeasureString(label);
            float maxWidth = btn.RadiusX * 1.48f;
            float maxHeight = btn.RadiusY * 1.15f;
            float scale = MathF.Min(
                preferredScale,
                MathF.Min(maxWidth / MathF.Max(rawSize.X, 1f), maxHeight / MathF.Max(rawSize.Y, 1f)));
            Vector2 scaledSize = rawSize * scale;
            Vector2 pos = new Vector2(
                btn.Center.X - scaledSize.X * 0.5f,
                btn.Center.Y - scaledSize.Y * 0.5f + yOffset);
            sb.DrawString(font, label, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawCenteredIcon(SpriteBatch sb, Texture2D icon, in CircleButton btn, float sizeRatio, Color color)
        {
            if (icon == null)
                return;

            int szW = (int)MathF.Round(btn.RadiusX * 2f * sizeRatio);
            int szH = (int)MathF.Round(btn.RadiusY * 2f * sizeRatio);
            var rect = new Rectangle(
                (int)MathF.Round(btn.Center.X - szW * 0.5f),
                (int)MathF.Round(btn.Center.Y - szH * 0.5f),
                szW,
                szH);
            sb.Draw(icon, rect, color);
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Draw(gameTime);

            GraphicsDevice device = GraphicsManager.Instance.GraphicsDevice;
            EnsureTextures(device);

            using var scope = new SpriteBatchScope(
                GraphicsManager.Instance.Sprite,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                transform: UiScaler.SpriteTransform);
            SpriteBatch sb = GraphicsManager.Instance.Sprite;
            SpriteFont font = GraphicsManager.Instance.Font;
            Texture2D pixel = GraphicsManager.Instance.Pixel;

            Vector2 viewSize = UiScaler.VirtualSize.ToVector2();
            HudLayout layout = ComputeLayout(viewSize);

            // Left quick-slot bar
            for (int i = 0; i < 4; i++)
            {
                Rectangle rect = layout.GetQuickSlot(i);
                if (_cachedSlotTexture != null)
                {
                    sb.Draw(_cachedSlotTexture, rect, Color.White);
                }
                else if (pixel != null)
                {
                    sb.Draw(pixel, rect, BtnFillNormal);
                    UiDrawHelper.DrawBorder(sb, rect, BtnBorderGold, 1);
                }

                if (font != null)
                {
                    string qLabel = _quickSlotLabels[i];
                    float slotScale = rect.Height / 44f;
                    if (string.IsNullOrEmpty(qLabel))
                    {
                        const string plusLabel = "+";
                        float plusScale = 0.5f * slotScale;
                        Vector2 textSize = font.MeasureString(plusLabel) * plusScale;
                        Vector2 textPos = new Vector2(
                            rect.X + (rect.Width - textSize.X) * 0.5f,
                            rect.Y + (rect.Height - textSize.Y) * 0.5f - 1f);
                        sb.DrawString(font, plusLabel, textPos, PlusLabelColor, 0f, Vector2.Zero, plusScale, SpriteEffects.None, 0f);
                    }
                    else
                    {
                        Vector2 rawSize = font.MeasureString(qLabel);
                        float maxW = rect.Width - 6f;
                        float maxH = rect.Height - 6f;
                        float labelScale = MathF.Min(
                            0.42f * slotScale,
                            MathF.Min(maxW / MathF.Max(rawSize.X, 1f), maxH / MathF.Max(rawSize.Y, 1f)));
                        Vector2 textSize = rawSize * labelScale;
                        Vector2 textPos = new Vector2(
                            rect.X + (rect.Width - textSize.X) * 0.5f,
                            rect.Y + (rect.Height - textSize.Y) * 0.5f);
                        sb.DrawString(font, qLabel, textPos, IconColorNormal, 0f, Vector2.Zero, labelScale, SpriteEffects.None, 0f);
                    }
                }
            }

            // Large ATK button (10% H)
            float atkLabelScale = 0.45f * (layout.Atk.RadiusY / 48f);
            DrawRoundButton(sb, in layout.Atk, _isAttacking ? BtnFillPressed : BtnFillAtkNormal, BtnBorderGold, useThickRing: true);
            DrawCenteredLabel(sb, font, in layout.Atk, "ATK", _isAttacking ? Color.White : IconColorNormal, atkLabelScale);

            // 4 Skill buttons (9% H) arranged in an arc left and above ATK
            for (int i = 0; i < 4; i++)
            {
                CircleButton skBtn = layout.GetSkill(i);
                bool activeSkill = _activeSkillTouchIds[i] != null;
                float skScale = skBtn.RadiusY / 25f;
                DrawRoundButton(sb, in skBtn, activeSkill ? BtnFillPressed : BtnFillNormal, activeSkill ? BtnBorderGold : BtnBorderSkill, useThickRing: false);
                string sLabel = _skillSlotLabels[i];
                if (string.IsNullOrEmpty(sLabel))
                    DrawCenteredLabel(sb, font, in skBtn, "+", activeSkill ? IconColorPressed : PlusLabelColor, 0.52f * skScale, -1f);
                else
                    DrawCenteredLabel(sb, font, in skBtn, sLabel, activeSkill ? IconColorPressed : IconColorNormal, 0.36f * skScale);
            }

            // Sword button to the right of ATK
            bool swordActive = _activeSwordTouchId != null;
            DrawRoundButton(sb, in layout.Sword, swordActive ? BtnFillPressed : BtnFillNormal, BtnBorderGold, useThickRing: false);
            DrawCenteredIcon(sb, _cachedSwordTexture, in layout.Sword, 0.64f, swordActive ? IconColorPressed : IconColorNormal);

            // Page toggle button ("1/2" / "2/2") below ATK
            bool pageActive = _activePageTouchId != null;
            float pageScale = layout.PageToggle.RadiusY / 22f;
            DrawRoundButton(sb, in layout.PageToggle, pageActive ? BtnFillPressed : BtnFillNormal, BtnBorderGold, useThickRing: false);
            DrawCenteredLabel(sb, font, in layout.PageToggle, _skillPageIndex == 0 ? "1/2" : "2/2", pageActive ? IconColorPressed : IconColorNormal, 0.34f * pageScale);

            // Target lock button (crosshair icon) in bottom-right corner
            Color lockFill = _targetLockActive ? BtnFillLockActive : BtnFillNormal;
            Color lockBorder = _targetLockActive ? BtnBorderLockActive : BtnBorderGold;
            DrawRoundButton(sb, in layout.TargetLock, lockFill, lockBorder, useThickRing: false);
            DrawCenteredIcon(sb, _cachedCrosshairTexture, in layout.TargetLock, 0.64f, _targetLockActive ? IconColorPressed : IconColorNormal);

            // Circular chat button on the right side of the bottom-center chat log
            bool chatPressedOrActive = _activeChatTouchId != null || _chatActive;
            DrawRoundButton(sb, in layout.Chat, chatPressedOrActive ? BtnFillPressed : BtnFillNormal, BtnBorderGold, useThickRing: false);
            DrawCenteredIcon(sb, _cachedChatIconTexture, in layout.Chat, 0.60f, chatPressedOrActive ? IconColorPressed : IconColorNormal);
        }
    }
}
