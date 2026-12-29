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
        private const float ChatBottomMarginAboveExp = 0f;

        // Bottom-right cluster button centers expressed as (fromRight, fromBottom) fractions of screen height H.
        // ATK and Skill 1-4 have diameter 10% H; Sword and PageToggle (1/2) have diameter 7% H; TargetLock is d90 on 2778x1284.
        private static readonly Vector2 AtkFromBottomRight = new(0.23f, 0.25f);
        private static readonly Vector2 Skill0FromBottomRight = new(0.39f, 0.16f);
        private static readonly Vector2 Skill1FromBottomRight = new(0.38f, 0.31f);
        private static readonly Vector2 Skill2FromBottomRight = new(0.29f, 0.41f);
        private static readonly Vector2 Skill3FromBottomRight = new(0.14f, 0.395f);
        private static readonly Vector2 SwordFromBottomRight = new(0.06f, 0.27f);
        private static readonly Vector2 PageToggleFromBottomRight = new(0.25f, 0.08f);
        private static readonly Vector2 TargetLockFromBottomRight = new(0.11f, 0.13f);

        private const int CircleTextureSize = 256;
        private const int IconTextureSize = 128;
        private const int ChatIconTextureSize = 128;
        private const int ClusterArcTextureSize = 512;
        private const float ClusterArcRefRadius = 220f;

        // Precomputed theme colors from shared MobileHudTheme.
        private static Color BtnFillNormal => MobileHudTheme.ActionBtnBg;
        private static Color BtnFillAtkNormal => MobileHudTheme.ActionBtnBg;
        private static Color BtnFillPressed => MobileHudTheme.ActionBtnBgPressed;
        private static Color BtnFillLockActive => MobileHudTheme.TargetLockActiveBg;
        private static Color BtnBorderGray => MobileHudTheme.ActionBtnRing;
        private static Color BtnBorderPressed => MobileHudTheme.ActionBtnRingPressed;
        private static Color BtnBorderLockActive => MobileHudTheme.TargetLockActiveRing;
        private static Color PlusLabelColor => MobileHudTheme.WhiteSoft;
        private static Color IconColorNormal => MobileHudTheme.WhiteSoft;
        private static Color IconColorPressed => MobileHudTheme.White;
        private static Color CrosshairGold => MobileHudTheme.TargetLockIcon;
        private static Color CrosshairGoldActive => MobileHudTheme.TargetLockIconActive;
        private static Color ChatBubbleShadow => MobileHudTheme.PanelShadow;

        public enum QuickSlotIconType
        {
            None = 0,
            HealthPotion = 1,
            ManaPotion = 2,
            Antidote = 3,
            TownPortal = 4
        }

        public enum DaggerMode
        {
            Peace = 0,
            Pk = 1,
            AutoPotion = 2
        }

        private static Texture2D _cachedSlotFillTexture;
        private static Texture2D _cachedSlotBorderTexture;
        private static Texture2D _cachedCircleTexture;
        private static Texture2D _cachedThickRingTexture;
        private static Texture2D _cachedThinRingTexture;
        private static Texture2D _cachedClusterArcTexture;
        private static Texture2D _cachedSwordTexture;
        private static Texture2D _cachedCrosshairTexture;
        private static Texture2D _cachedChatIconTexture;
        private static Texture2D _cachedAntidoteIcon;
        private static Texture2D _cachedTownPortalIcon;
        private static GraphicsDevice _cachedGraphicsDevice;

        public event Action AtkPressed;
        public event Action<int> SkillSlotPressed;
        public event Action<int> SkillSlotEditRequested;
        public event Action SwordPressed;
        public event Action PageTogglePressed;
        public event Action TargetLockPressed;
        public event Action ChatPressed;
        public event Action<int> LeftQuickSlotPressed;

        private const int MouseFallbackTouchId = int.MinValue;
        private const double SkillSlotLongPressSeconds = 0.45;

        private struct SkillSlotDisplayState
        {
            public ushort SkillId;
            public ushort MagicIcon;
            public byte SkillUseType;
            public bool IsUsable;
            public float CooldownRemaining;
            public float CooldownTotal;
            public string FallbackLabel;
        }

        private VirtualJoystickControl _joystick;
        private int _skillPageIndex;
        private bool _targetLockActive;
        private bool _chatActive;
        private bool _isAttacking;
        private bool _prevMouseLeftDown;
        private int? _activeAtkTouchId;
        private readonly int?[] _activeSkillTouchIds = new int?[4];
        private readonly double[] _skillHoldElapsed = new double[4];
        private readonly bool[] _skillLongPressTriggered = new bool[4];
        private readonly SkillSlotDisplayState[] _skillSlots = new SkillSlotDisplayState[4];
        private readonly string[] _skillSlotLabels = new string[4];
        private readonly string[] _quickSlotLabels = new string[4];
        private readonly QuickSlotIconType[] _quickSlotIcons = new QuickSlotIconType[4];
        private readonly Texture2D[] _quickSlotItemTextures = new Texture2D[4];
        private readonly int[] _quickSlotCounts = new int[4];
        private readonly string[] _quickSlotCountTexts = { "0", "0", "0", "0" };
        private int? _activeSwordTouchId;
        private int? _activePageTouchId;
        private int? _activeLockTouchId;
        private int? _activeChatTouchId;
        private readonly int?[] _activeQuickTouchIds = new int?[4];
        private int[] _prevActiveTouchIds = new int[16];
        private int _prevActiveTouchCount;
        private int[] _currActiveTouchIds = new int[16];
        private int _currActiveTouchCount;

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
        public DaggerMode CurrentDaggerMode { get; set; } = DaggerMode.Peace;
        public Func<int, QuickSlotIconType, int, int, GameTime, Texture2D> QuickSlotItemTextureResolver { get; set; }
        public bool ChatActive
        {
            get => _chatActive;
            set => _chatActive = value;
        }
        public bool CombatClusterVisible { get; set; } = true;

        public void SetTargetLockActive(bool active)
        {
            _targetLockActive = active;
        }

        public void SetSkillSlotLabel(int slotIndex, string label)
        {
            if ((uint)slotIndex < 4)
            {
                _skillSlotLabels[slotIndex] = label;
                _skillSlots[slotIndex].FallbackLabel = label;
            }
        }

        public void SetSkillSlot(
            int slotIndex,
            ushort skillId,
            ushort magicIcon,
            byte skillUseType,
            bool isUsable,
            float cooldownRemaining,
            float cooldownTotal,
            string fallbackLabel = null)
        {
            if ((uint)slotIndex >= 4)
                return;

            _skillSlots[slotIndex] = new SkillSlotDisplayState
            {
                SkillId = skillId,
                MagicIcon = magicIcon,
                SkillUseType = skillUseType,
                IsUsable = isUsable,
                CooldownRemaining = MathF.Max(0f, cooldownRemaining),
                CooldownTotal = MathF.Max(0f, cooldownTotal),
                FallbackLabel = fallbackLabel
            };
            _skillSlotLabels[slotIndex] = fallbackLabel;
        }

        public void SetQuickSlotLabel(int slotIndex, string label)
        {
            if ((uint)slotIndex < 4)
                _quickSlotLabels[slotIndex] = label;
        }

        public void SetQuickSlotItem(int slotIndex, QuickSlotIconType iconType, int count)
        {
            if ((uint)slotIndex >= 4)
                return;

            int clamped = Math.Max(0, count);
            _quickSlotIcons[slotIndex] = iconType;
            if (_quickSlotCounts[slotIndex] != clamped || string.IsNullOrEmpty(_quickSlotCountTexts[slotIndex]))
            {
                _quickSlotCounts[slotIndex] = clamped;
                _quickSlotCountTexts[slotIndex] = clamped.ToString();
            }
        }

        public int HighlightQuickSlotIndex { get; set; } = -1;

        public static Color GetQuickSlotBorderColor(QuickSlotIconType iconType, int count)
        {
            if (count <= 0)
                return Color.White;

            return iconType switch
            {
                QuickSlotIconType.HealthPotion => new Color(0xC9, 0x40, 0x4A), // #C9404A
                QuickSlotIconType.ManaPotion => new Color(0x2E, 0x7B, 0xFF),   // #2E7BFF
                QuickSlotIconType.Antidote => new Color(0x2F, 0xA8, 0x4F),     // #2FA84F
                QuickSlotIconType.TownPortal => new Color(0xEB, 0xC2, 0x5D),   // #EBC25D
                _ => Color.White
            };
        }

        public bool TryHitTestQuickSlotActualPoint(Point actualPt, out int slotIndex)
        {
            slotIndex = -1;
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return false;

            HudLayout layout = ComputeLayout(UiScaler.VirtualSize.ToVector2());
            for (int i = 0; i < 4; i++)
            {
                Rectangle actualRect = UiScaler.ToActual(layout.GetQuickSlot(i));
                if (actualRect.Contains(actualPt))
                {
                    slotIndex = i;
                    return true;
                }
            }

            return false;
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

        private static void ExtendClusterBounds(
            Vector2 fromBottomRightH,
            float radiusH,
            ref float minFromRightH,
            ref float maxFromRightH,
            ref float minFromBottomH,
            ref float maxFromBottomH)
        {
            minFromRightH = MathF.Min(minFromRightH, fromBottomRightH.X - radiusH);
            maxFromRightH = MathF.Max(maxFromRightH, fromBottomRightH.X + radiusH);
            minFromBottomH = MathF.Min(minFromBottomH, fromBottomRightH.Y - radiusH);
            maxFromBottomH = MathF.Max(maxFromBottomH, fromBottomRightH.Y + radiusH);
        }

        /// <summary>
        /// Single source of truth for both rendering (Draw) and hit-testing (Update).
        /// Computes proportional mobile sizes (ATK and Skill 1-4 10% H, Sword/1-2/TargetLock 7% H,
        /// quick slots 7% H, chat 21% W x 17% H) anchored from the bottom-right corner in % H,
        /// shifted minimally inward to respect safe-area insets with zero chat overlap.
        /// </summary>
        private static HudLayout ComputeLayout(Vector2 viewSize)
        {
            MobileHudMetrics.SafeInsets safe = MobileHudMetrics.GetSafeInsets(viewSize);
            var gs = Configuration.GameSettingsStore.Current;
            float skillScale = Math.Clamp(gs.SkillButtonScalePercent / 100f, 0.7f, 1.3f);
            float quickScale = Math.Clamp(gs.QuickSlotScalePercent / 100f, 0.7f, 1.3f);
            int activeQuickCount = Math.Clamp(gs.QuickSlotCount, Configuration.GameSettings.MinQuickSlotCount, Configuration.GameSettings.MaxQuickSlotCount);
            bool swapPotionChat = gs.SwapPotionChat;

            Vector2 atkAnchor = new(
                MobileHudMetrics.RefX(viewSize, MobileHudMetrics.AtkRefCenterX),
                MobileHudMetrics.RefY(viewSize, MobileHudMetrics.AtkRefCenterY));

            static CircleButton MakeScaledRefButton(Vector2 vs, float cx, float cy, float diameter, float radiusScale, float offsetScale, Vector2 anchor, ref float maxRight, ref float maxBottom, ref float minLeft, ref float minTop)
            {
                Vector2 radii = MobileHudMetrics.RefCircleRadii(vs, diameter * radiusScale);
                Vector2 baseCenter = new(MobileHudMetrics.RefX(vs, cx), MobileHudMetrics.RefY(vs, cy));
                Vector2 center = anchor + (baseCenter - anchor) * offsetScale;
                minLeft = MathF.Min(minLeft, center.X - radii.X);
                maxRight = MathF.Max(maxRight, center.X + radii.X);
                minTop = MathF.Min(minTop, center.Y - radii.Y);
                maxBottom = MathF.Max(maxBottom, center.Y + radii.Y);
                return new CircleButton(center, radii.X, radii.Y);
            }

            float minLeft = float.MaxValue, maxRight = float.MinValue;
            float minTop = float.MaxValue, maxBottom = float.MinValue;
            float utilityOffsetScale = MathF.Max(1.0f, skillScale);

            var atk = MakeScaledRefButton(viewSize, MobileHudMetrics.AtkRefCenterX, MobileHudMetrics.AtkRefCenterY, MobileHudMetrics.AtkRefDiameter, skillScale, skillScale, atkAnchor, ref maxRight, ref maxBottom, ref minLeft, ref minTop);
            var skill0 = MakeScaledRefButton(viewSize, MobileHudMetrics.Skill0RefCenterX, MobileHudMetrics.Skill0RefCenterY, MobileHudMetrics.SkillRefDiameter, skillScale, skillScale, atkAnchor, ref maxRight, ref maxBottom, ref minLeft, ref minTop);
            var skill1 = MakeScaledRefButton(viewSize, MobileHudMetrics.Skill1RefCenterX, MobileHudMetrics.Skill1RefCenterY, MobileHudMetrics.SkillRefDiameter, skillScale, skillScale, atkAnchor, ref maxRight, ref maxBottom, ref minLeft, ref minTop);
            var skill2 = MakeScaledRefButton(viewSize, MobileHudMetrics.Skill2RefCenterX, MobileHudMetrics.Skill2RefCenterY, MobileHudMetrics.SkillRefDiameter, skillScale, skillScale, atkAnchor, ref maxRight, ref maxBottom, ref minLeft, ref minTop);
            var skill3 = MakeScaledRefButton(viewSize, MobileHudMetrics.Skill3RefCenterX, MobileHudMetrics.Skill3RefCenterY, MobileHudMetrics.SkillRefDiameter, skillScale, skillScale, atkAnchor, ref maxRight, ref maxBottom, ref minLeft, ref minTop);
            var sword = MakeScaledRefButton(viewSize, MobileHudMetrics.SwordRefCenterX, MobileHudMetrics.SwordRefCenterY, MobileHudMetrics.SwordRefDiameter, 1f, utilityOffsetScale, atkAnchor, ref maxRight, ref maxBottom, ref minLeft, ref minTop);
            var pageToggle = MakeScaledRefButton(viewSize, MobileHudMetrics.PageToggleRefCenterX, MobileHudMetrics.PageToggleRefCenterY, MobileHudMetrics.PageToggleRefDiameter, 1f, utilityOffsetScale, atkAnchor, ref maxRight, ref maxBottom, ref minLeft, ref minTop);
            var targetLock = MakeScaledRefButton(viewSize, MobileHudMetrics.TargetLockRefCenterX, MobileHudMetrics.TargetLockRefCenterY, MobileHudMetrics.TargetLockRefDiameter, 1f, utilityOffsetScale, atkAnchor, ref maxRight, ref maxBottom, ref minLeft, ref minTop);

            // Shift minimally inward only when real TitleSafeArea / edge margin would clip any button.
            int expBarH = ExperienceBarControl.GetBarHeight(viewSize);
            float bottomSafeEdge = MathF.Max(safe.Bottom, expBarH + 4f);
            float shiftX = MathF.Min(0f, (viewSize.X - safe.Right) - maxRight);
            float shiftY = MathF.Min(0f, (viewSize.Y - bottomSafeEdge) - maxBottom);
            if (minLeft + shiftX < safe.Left)
                shiftX += safe.Left - (minLeft + shiftX);
            if (minTop + shiftY < safe.Top)
                shiftY += safe.Top - (minTop + shiftY);

            if (shiftX != 0f || shiftY != 0f)
            {
                Vector2 delta = new(shiftX, shiftY);
                atk = new CircleButton(atk.Center + delta, atk.RadiusX, atk.RadiusY);
                skill0 = new CircleButton(skill0.Center + delta, skill0.RadiusX, skill0.RadiusY);
                skill1 = new CircleButton(skill1.Center + delta, skill1.RadiusX, skill1.RadiusY);
                skill2 = new CircleButton(skill2.Center + delta, skill2.RadiusX, skill2.RadiusY);
                skill3 = new CircleButton(skill3.Center + delta, skill3.RadiusX, skill3.RadiusY);
                sword = new CircleButton(sword.Center + delta, sword.RadiusX, sword.RadiusY);
                pageToggle = new CircleButton(pageToggle.Center + delta, pageToggle.RadiusX, pageToggle.RadiusY);
                targetLock = new CircleButton(targetLock.Center + delta, targetLock.RadiusX, targetLock.RadiusY);
            }

            // Default chat box bounds (bottom-center above EXP bar).
            int defaultChatX = (int)MathF.Round(MobileHudMetrics.RefX(viewSize, MobileHudMetrics.ChatRefX));
            int defaultChatRight = (int)MathF.Round(MobileHudMetrics.RefX(viewSize, MobileHudMetrics.ChatRefRight));
            int defaultChatW = Math.Max(60, defaultChatRight - defaultChatX);
            int defaultChatTop = (int)MathF.Round(MobileHudMetrics.RefY(viewSize, MobileHudMetrics.ChatRefY));
            int bottomY = (int)MathF.Round(viewSize.Y - expBarH - ChatBottomMarginAboveExp);
            int defaultChatH = Math.Max(32, bottomY - defaultChatTop);

            // Quick-slot sizing & spacing (1..4 active slots).
            Vector2 slotRadii = MobileHudMetrics.RefCircleRadii(viewSize, MobileHudMetrics.QuickSlotRefSize * quickScale);
            int slotW = Math.Max(20, (int)MathF.Round(slotRadii.X * 2f));
            int slotH = Math.Max(20, (int)MathF.Round(slotRadii.Y * 2f));
            int slotHalfW = slotW / 2;
            float basePitch = MathF.Max(
                slotW + 8f,
                MobileHudMetrics.RefX(viewSize, MobileHudMetrics.QuickSlotRefCentersX[1] - MobileHudMetrics.QuickSlotRefCentersX[0]) * quickScale);

            var joyLayout = VirtualJoystickControl.ComputeLayout(viewSize);
            float joyTop = joyLayout.Center.Y - joyLayout.RadiusY;

            Rectangle quick0 = Rectangle.Empty, quick1 = Rectangle.Empty, quick2 = Rectangle.Empty, quick3 = Rectangle.Empty;
            MobileChatLayout chatArea;

            if (!swapPotionChat)
            {
                int maxSlotBottom = (int)MathF.Floor(joyTop - 8f);
                int slotTop = Math.Clamp(
                    (int)MathF.Round(MobileHudMetrics.RefY(viewSize, MobileHudMetrics.QuickSlotRefCenterY)) - slotH / 2,
                    (int)MathF.Ceiling(safe.Top + 4f),
                    Math.Max((int)MathF.Ceiling(safe.Top + 4f), maxSlotBottom - slotH));
                float startCenterX = MathF.Max(
                    safe.Left + slotHalfW + 6f,
                    MobileHudMetrics.RefX(viewSize, MobileHudMetrics.QuickSlotRefCentersX[0]));

                for (int i = 0; i < activeQuickCount; i++)
                {
                    var r = new Rectangle((int)MathF.Round(startCenterX + i * basePitch) - slotHalfW, slotTop, slotW, slotH);
                    switch (i)
                    {
                        case 0: quick0 = r; break;
                        case 1: quick1 = r; break;
                        case 2: quick2 = r; break;
                        case 3: quick3 = r; break;
                    }
                }

                chatArea = new MobileChatLayout(defaultChatX, defaultChatW, defaultChatH, bottomY);
            }
            else
            {
                // Swapped: potion slots move to bottom-center above EXP bar; chat log moves above left joystick.
                float centerAreaX = defaultChatX + defaultChatW * 0.5f;
                float totalSpanW = (activeQuickCount - 1) * basePitch;
                float firstCenterX = centerAreaX - totalSpanW * 0.5f;
                int slotTop = Math.Max((int)MathF.Ceiling(safe.Top + 4f), bottomY - slotH - 4);

                for (int i = 0; i < activeQuickCount; i++)
                {
                    var r = new Rectangle((int)MathF.Round(firstCenterX + i * basePitch) - slotHalfW, slotTop, slotW, slotH);
                    switch (i)
                    {
                        case 0: quick0 = r; break;
                        case 1: quick1 = r; break;
                        case 2: quick2 = r; break;
                        case 3: quick3 = r; break;
                    }
                }

                int swappedChatX = Math.Max(
                    (int)MathF.Ceiling(safe.Left + 10f),
                    (int)MathF.Round(MobileHudMetrics.RefX(viewSize, MobileHudMetrics.QuickSlotRefCentersX[0]) -
                                     MobileHudMetrics.RefX(viewSize, MobileHudMetrics.QuickSlotRefSize * 0.5f)));
                int maxSwappedW = Math.Max(200, (int)MathF.Round(MathF.Min(defaultChatW * 0.85f, viewSize.X * 0.34f)));
                int swappedBottomY = Math.Max(140, (int)MathF.Floor(joyTop - 10f));
                int topSafeFloor = (int)MathF.Ceiling(safe.Top + 140f * (viewSize.Y / MobileHudMetrics.HudReferenceHeight));
                int swappedChatH = Math.Clamp(defaultChatH, 90, Math.Max(90, swappedBottomY - topSafeFloor));
                chatArea = new MobileChatLayout(swappedChatX, maxSwappedW, swappedChatH, swappedBottomY);
            }

            // Floating chat button: 2 white speech bubbles, d=110 at (2606, 569) on 2778x1284.
            Vector2 chatBtnRadii = MobileHudMetrics.RefCircleRadii(viewSize, MobileHudMetrics.ChatBtnRefDiameter);
            var chatBtn = new CircleButton(
                new Vector2(
                    MobileHudMetrics.RefX(viewSize, MobileHudMetrics.ChatBtnRefCenterX),
                    MobileHudMetrics.RefY(viewSize, MobileHudMetrics.ChatBtnRefCenterY)),
                chatBtnRadii.X,
                chatBtnRadii.Y);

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

            if (CombatClusterVisible && (atkHit || swordHit || pageHit || lockHit || chatHit))
                return true;

            for (int i = 0; i < 4; i++)
            {
                if ((CombatClusterVisible && skillHits[i]) || quickHits[i])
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

            int px = (int)MathF.Round(vPos.X);
            int py = (int)MathF.Round(vPos.Y);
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
            ref bool swordPressed,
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
                    swordPressed = true;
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

            int px = (int)MathF.Round(vPos.X);
            int py = (int)MathF.Round(vPos.Y);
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

        /// <summary>
        /// Optional guard returning true when a modal window should block mobile HUD buttons.
        /// </summary>
        public Func<bool> InputBlocked { get; set; }

        private bool WasTouchSeenLastFrame(int touchId)
        {
            for (int i = 0; i < _prevActiveTouchCount; i++)
            {
                if (_prevActiveTouchIds[i] == touchId)
                    return true;
            }
            return false;
        }

        private void RecordCurrentTouchId(int touchId)
        {
            for (int i = 0; i < _currActiveTouchCount; i++)
            {
                if (_currActiveTouchIds[i] == touchId)
                    return;
            }
            if (_currActiveTouchCount < _currActiveTouchIds.Length)
                _currActiveTouchIds[_currActiveTouchCount++] = touchId;
        }

        private void CommitCurrentTouchIds()
        {
            (_prevActiveTouchIds, _currActiveTouchIds) = (_currActiveTouchIds, _prevActiveTouchIds);
            _prevActiveTouchCount = _currActiveTouchCount;
            _currActiveTouchCount = 0;
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Update(gameTime);

            Vector2 viewSize = UiScaler.VirtualSize.ToVector2();
            HudLayout layout = ComputeLayout(viewSize);
            Rectangle chatRect = layout.Chat.GetBounds();

            bool shouldBlock = TextFieldControl.ShouldBlockGameTouch || MobileInputGuard.IsFrameConsumed;
            bool inputBlocked = InputBlocked?.Invoke() == true;

            TouchCollection rawTouches = MuGame.Instance != null ? MuGame.Instance.RawTouch : default;
            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            MouseState mouse = Mouse.GetState();
            bool mouseLeft = mouse.LeftButton == ButtonState.Pressed;

            _currActiveTouchCount = 0;
            if (rawTouches.Count > 0)
            {
                for (int t = 0; t < rawTouches.Count; t++)
                {
                    TouchLocation touch = rawTouches[t];
                    if (touch.State != TouchLocationState.Pressed && touch.State != TouchLocationState.Moved)
                        continue;

                    RecordCurrentTouchId(touch.Id);
#if DEBUG
                    bool isNewTouch = touch.State == TouchLocationState.Pressed || !WasTouchSeenLastFrame(touch.Id);
                    if (isNewTouch && MuGame.DiagnosticLog != null)
                    {
                        Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);
                        bool chatHit = layout.Chat.Contains(vPos);
                        var gd = GraphicsManager.Instance?.GraphicsDevice;
                        int bbW = gd != null && !gd.IsDisposed ? gd.PresentationParameters.BackBufferWidth : 0;
                        int bbH = gd != null && !gd.IsDisposed ? gd.PresentationParameters.BackBufferHeight : 0;
                        MuGame.DiagnosticLog(
                            $"[ChatFlow] MobileHudControl.Update newTouch: id={touch.Id}, state={touch.State}, " +
                            $"raw=({touch.Position.X:F1},{touch.Position.Y:F1}), vPos=({vPos.X:F1},{vPos.Y:F1}), " +
                            $"disp={TouchPanel.DisplayWidth}x{TouchPanel.DisplayHeight}, bb={bbW}x{bbH}, virt={viewSize.X:F0}x{viewSize.Y:F0}, " +
                            $"chatRect=({chatRect.X},{chatRect.Y},{chatRect.Width},{chatRect.Height}), chatHit={chatHit}, " +
                            $"ShouldBlockGameTouch={shouldBlock}, InputBlocked={inputBlocked}");
                    }
#endif
                }
            }
#if DEBUG
            else if (mouseLeft && !_prevMouseLeftDown && MuGame.DiagnosticLog != null)
            {
                Vector2 mouseVirt = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                bool chatHit = layout.Chat.Contains(mouseVirt);
                MuGame.DiagnosticLog(
                    $"[ChatFlow] MobileHudControl.Update newMouse: raw=({mouse.X},{mouse.Y}), vPos=({mouseVirt.X:F1},{mouseVirt.Y:F1}), " +
                    $"virt={viewSize.X:F0}x{viewSize.Y:F0}, " +
                    $"chatRect=({chatRect.X},{chatRect.Y},{chatRect.Width},{chatRect.Height}), chatHit={chatHit}, " +
                    $"ShouldBlockGameTouch={shouldBlock}, InputBlocked={inputBlocked}");
            }
#endif

            if (shouldBlock || inputBlocked)
            {
                _activeAtkTouchId = null;
                _isAttacking = false;
                for (int i = 0; i < 4; i++)
                {
                    _activeSkillTouchIds[i] = null;
                    _skillHoldElapsed[i] = 0;
                    _skillLongPressTriggered[i] = false;
                    _activeQuickTouchIds[i] = null;
                }
                _activeSwordTouchId = null;
                _activePageTouchId = null;
                _activeLockTouchId = null;
                _activeChatTouchId = null;
                _prevMouseLeftDown = mouseLeft;
                CommitCurrentTouchIds();
                return;
            }

            int? joystickTouchId = _joystick?.ActiveTouchId;

            bool atkHeld = false;
            bool swordHeld = false;
            bool pageHeld = false;
            bool lockHeld = false;
            bool chatHeld = false;
            Span<bool> skillHeld = stackalloc bool[4];
            Span<bool> quickHeld = stackalloc bool[4];

            bool pagePressed = false;
            bool swordPressed = false;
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
                    if (MobileInputGuard.IsTouchBlocked(touch.Id))
                        continue;

                    // Ignore the finger currently owning the virtual joystick so dragging it never triggers buttons.
                    if (joystickTouchId.HasValue && touch.Id == joystickTouchId.Value)
                        continue;

                    bool isPressed = touch.State == TouchLocationState.Pressed || !WasTouchSeenLastFrame(touch.Id);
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
                        ref swordPressed,
                        ref pagePressed,
                        ref lockPressed,
                        ref chatPressed,
                        skillPressed,
                        quickPressed);
                }
            }
            else if (mouseLeft && !MobileInputGuard.IsMouseBlocked)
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
                    ref swordPressed,
                    ref pagePressed,
                    ref lockPressed,
                    ref chatPressed,
                    skillPressed,
                    quickPressed);
            }

            if (!CombatClusterVisible)
            {
                atkHeld = false;
                swordHeld = false;
                pageHeld = false;
                lockHeld = false;
                chatHeld = false;
                swordPressed = false;
                pagePressed = false;
                lockPressed = false;
                chatPressed = false;
                for (int i = 0; i < 4; i++)
                {
                    skillHeld[i] = false;
                    skillPressed[i] = false;
                }
            }

            _prevMouseLeftDown = mouseLeft;
            CommitCurrentTouchIds();

            if (!atkHeld)
                _activeAtkTouchId = null;
            _isAttacking = atkHeld;
            if (atkHeld)
                AtkPressed?.Invoke();

            double dt = gameTime.ElapsedGameTime.TotalSeconds;
            for (int i = 0; i < 4; i++)
            {
                bool hasSkill = _skillSlots[i].SkillId != 0;
                if (skillPressed[i])
                {
                    _skillHoldElapsed[i] = 0;
                    _skillLongPressTriggered[i] = false;

                    if (!hasSkill)
                    {
                        // Empty "+" slot opens Choose Skill dialog immediately on tap.
                        SkillSlotEditRequested?.Invoke(i);
                    }
                }

                if (skillHeld[i] && hasSkill && !_skillLongPressTriggered[i])
                {
                    _skillHoldElapsed[i] += dt;
                    if (_skillHoldElapsed[i] >= SkillSlotLongPressSeconds)
                    {
                        _skillLongPressTriggered[i] = true;
                        SkillSlotEditRequested?.Invoke(i);
                    }
                }

                if (!skillHeld[i])
                {
                    // Short tap release on an assigned skill casts it (never opens dialog accidentally in combat).
                    bool wasActive = _activeSkillTouchIds[i] != null;
                    bool longPressed = _skillLongPressTriggered[i];
                    _activeSkillTouchIds[i] = null;
                    _skillHoldElapsed[i] = 0;
                    _skillLongPressTriggered[i] = false;
                    if (wasActive && hasSkill && !longPressed)
                    {
                        SkillSlotPressed?.Invoke(i);
                    }
                }
            }

            if (!swordHeld)
                _activeSwordTouchId = null;
            if (swordPressed)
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
            {
#if DEBUG
                MuGame.DiagnosticLog?.Invoke($"[ChatFlow] MobileHudControl: chatPressed=true, hasSubscriber={ChatPressed != null}");
#endif
                ChatPressed?.Invoke();
            }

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
                _cachedSlotFillTexture != null && !_cachedSlotFillTexture.IsDisposed &&
                _cachedSlotBorderTexture != null && !_cachedSlotBorderTexture.IsDisposed &&
                _cachedCircleTexture != null && !_cachedCircleTexture.IsDisposed &&
                _cachedThickRingTexture != null && !_cachedThickRingTexture.IsDisposed &&
                _cachedThinRingTexture != null && !_cachedThinRingTexture.IsDisposed &&
                _cachedClusterArcTexture != null && !_cachedClusterArcTexture.IsDisposed &&
                _cachedSwordTexture != null && !_cachedSwordTexture.IsDisposed &&
                _cachedCrosshairTexture != null && !_cachedCrosshairTexture.IsDisposed &&
                _cachedChatIconTexture != null && !_cachedChatIconTexture.IsDisposed &&
                _cachedAntidoteIcon != null && !_cachedAntidoteIcon.IsDisposed &&
                _cachedTownPortalIcon != null && !_cachedTownPortalIcon.IsDisposed)
            {
                return;
            }

            _cachedSlotFillTexture?.Dispose();
            _cachedSlotBorderTexture?.Dispose();
            _cachedCircleTexture?.Dispose();
            _cachedThickRingTexture?.Dispose();
            _cachedThinRingTexture?.Dispose();
            _cachedClusterArcTexture?.Dispose();
            _cachedSwordTexture?.Dispose();
            _cachedCrosshairTexture?.Dispose();
            _cachedChatIconTexture?.Dispose();
            _cachedAntidoteIcon?.Dispose();
            _cachedTownPortalIcon?.Dispose();

            _cachedSlotFillTexture = CreateRoundedSlotFillTexture(device);
            _cachedSlotBorderTexture = CreateRoundedSlotBorderTexture(device);
            _cachedCircleTexture = CreateCircleFillTexture(device, CircleTextureSize);
            // Brighter, thicker rings (256px mipmapped): ~4.5px physical on large ATK/Skill buttons, ~3.8px on small buttons.
            _cachedThickRingTexture = CreateCircleRingTexture(device, CircleTextureSize, 9.0f);
            _cachedThinRingTexture = CreateCircleRingTexture(device, CircleTextureSize, 10.5f);
            _cachedClusterArcTexture = CreateClusterArcTexture(device, ClusterArcTextureSize);
            _cachedSwordTexture = CreateSwordIconTexture(device, IconTextureSize);
            _cachedCrosshairTexture = CreateCrosshairIconTexture(device, IconTextureSize);
            _cachedChatIconTexture = CreateChatIconTexture(device, ChatIconTextureSize);
            _cachedAntidoteIcon = CreatePotionIconTexture(
                device, IconTextureSize,
                new Color(58, 208, 96), new Color(18, 108, 44), new Color(220, 255, 225), isSlimVial: true, drawCross: true);
            _cachedTownPortalIcon = CreateTownPortalScrollTexture(device, IconTextureSize);
            _cachedGraphicsDevice = device;
        }

        private static Texture2D GetQuickSlotIconTexture(QuickSlotIconType iconType)
        {
            return iconType switch
            {
                QuickSlotIconType.Antidote => _cachedAntidoteIcon,
                QuickSlotIconType.TownPortal => _cachedTownPortalIcon,
                _ => null
            };
        }

        private static Texture2D CreatePotionIconTexture(
            GraphicsDevice device,
            int size,
            Color liquidLight,
            Color liquidDark,
            Color highlightColor,
            bool isSlimVial,
            bool drawCross)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.65f;
            Color corkColor = new Color(168, 122, 72);
            Color rimColor = new Color(235, 222, 198);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Bottle body.
                    float bodyRx = isSlimVial ? 0.42f : 0.54f;
                    float bodyRy = isSlimVial ? 0.48f : 0.44f;
                    float bodyCy = isSlimVial ? 0.24f : 0.22f;
                    float bx = nx / bodyRx;
                    float by = (ny - bodyCy) / bodyRy;
                    float bodyDist = (MathF.Sqrt(bx * bx + by * by) - 1f) * MathF.Min(bodyRx, bodyRy);

                    // Flat base trim so flask feels grounded.
                    bodyDist = MathF.Max(bodyDist, ny - 0.72f);

                    // Neck & lip.
                    float neckDist = SdBox(nx, ny + 0.30f, isSlimVial ? 0.14f : 0.17f, 0.22f);
                    float lipDist = SdBox(nx, ny + 0.48f, isSlimVial ? 0.21f : 0.25f, 0.065f);
                    float corkDist = SdBox(nx, ny + 0.60f, isSlimVial ? 0.14f : 0.16f, 0.10f);

                    float glassDist = MathF.Min(bodyDist, MathF.Min(neckDist, lipDist));
                    float glassAlpha = Math.Clamp(0.5f - glassDist * aa, 0f, 1f);
                    float corkAlpha = Math.Clamp(0.5f - corkDist * aa, 0f, 1f);

                    if (glassAlpha <= 0f && corkAlpha <= 0f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    Color finalColor;
                    float alpha;

                    if (corkAlpha >= glassAlpha && ny < -0.50f)
                    {
                        float shade = 0.85f + (nx < 0f ? 0.15f : -0.10f);
                        finalColor = new Color(
                            (byte)Math.Clamp(corkColor.R * shade, 0, 255),
                            (byte)Math.Clamp(corkColor.G * shade, 0, 255),
                            (byte)Math.Clamp(corkColor.B * shade, 0, 255));
                        alpha = corkAlpha;
                    }
                    else
                    {
                        // Inner liquid slightly inset from glass silhouette.
                        float innerGlassDist = glassDist + 0.07f;
                        bool inLiquid = innerGlassDist < 0f && ny > -0.16f;
                        float gradT = Math.Clamp((ny - 0.0f) / 0.72f, 0f, 1f);

                        if (inLiquid)
                        {
                            finalColor = Color.Lerp(liquidLight, liquidDark, gradT);
                            // Specular highlight streak on upper-left of flask.
                            float hlDist = MathF.Sqrt((nx + bodyRx * 0.42f) * (nx + bodyRx * 0.42f) + (ny - 0.08f) * (ny - 0.08f));
                            float hl = Math.Clamp(1f - hlDist / 0.18f, 0f, 1f);
                            finalColor = Color.Lerp(finalColor, highlightColor, hl * 0.85f);

                            if (drawCross)
                            {
                                float crossV = SdBox(nx, ny - 0.25f, 0.07f, 0.21f);
                                float crossH = SdBox(nx, ny - 0.25f, 0.21f, 0.07f);
                                float crossA = Math.Clamp(0.5f - MathF.Min(crossV, crossH) * aa, 0f, 1f);
                                finalColor = Color.Lerp(finalColor, Color.White, crossA * 0.90f);
                            }
                        }
                        else if (lipDist < 0.02f && ny > -0.56f && ny < -0.40f)
                        {
                            finalColor = rimColor;
                        }
                        else
                        {
                            // Subtle dark glass rim/neck.
                            finalColor = new Color(62, 68, 82);
                        }

                        // Dark outline right at the outer glass boundary for crisp separation.
                        if (glassDist > -0.05f)
                        {
                            finalColor = Color.Lerp(finalColor, new Color(20, 22, 30), 0.75f);
                        }

                        alpha = glassAlpha;
                    }

                    // Premultiply alpha for AlphaBlend SpriteBatch.
                    pixels[y * size + x] = new Color(
                        (byte)(finalColor.R * alpha),
                        (byte)(finalColor.G * alpha),
                        (byte)(finalColor.B * alpha),
                        (byte)(alpha * 255f));
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateTownPortalScrollTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.65f;

            Color parchmentLight = new Color(246, 226, 172);
            Color parchmentDark = new Color(196, 158, 96);
            Color rollerColor = new Color(148, 98, 52);
            Color rollerGold = new Color(224, 184, 88);
            Color sealGlow = new Color(72, 198, 255);
            Color sealCore = new Color(220, 248, 255);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Slightly angled parchment sheet.
                    float sheetDist = SdBox(nx, ny, 0.48f, 0.50f);
                    float topRoller = SdBox(nx, ny + 0.52f, 0.64f, 0.13f);
                    float botRoller = SdBox(nx, ny - 0.52f, 0.64f, 0.13f);
                    float rollersDist = MathF.Min(topRoller, botRoller);

                    float totalDist = MathF.Min(sheetDist, rollersDist);
                    float alpha = Math.Clamp(0.5f - totalDist * aa, 0f, 1f);
                    if (alpha <= 0f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    Color finalColor;
                    if (rollersDist <= sheetDist)
                    {
                        bool isCap = MathF.Abs(nx) > 0.48f;
                        float highlight = 1f - Math.Clamp(MathF.Abs(ny + (ny < 0 ? 0.54f : -0.50f)) / 0.14f, 0f, 1f) * 0.3f;
                        Color baseCol = isCap ? rollerGold : rollerColor;
                        finalColor = new Color(
                            (byte)Math.Clamp(baseCol.R * highlight, 0, 255),
                            (byte)Math.Clamp(baseCol.G * highlight, 0, 255),
                            (byte)Math.Clamp(baseCol.B * highlight, 0, 255));
                    }
                    else
                    {
                        float gradT = Math.Clamp((ny + 0.5f), 0f, 1f);
                        finalColor = Color.Lerp(parchmentLight, parchmentDark, gradT * 0.7f + MathF.Abs(nx) * 0.3f);

                        // Glowing portal ring rune in the center of the scroll.
                        float r = MathF.Sqrt(nx * nx + ny * ny);
                        float ring = MathF.Abs(r - 0.24f) - 0.055f;
                        float ringA = Math.Clamp(0.5f - ring * aa, 0f, 1f);
                        float coreA = Math.Clamp(0.5f - (r - 0.10f) * aa, 0f, 1f);
                        finalColor = Color.Lerp(finalColor, sealGlow, ringA * 0.95f);
                        finalColor = Color.Lerp(finalColor, sealCore, coreA * 0.95f);
                    }

                    // Crisp dark outline along edges.
                    if (totalDist > -0.045f)
                    {
                        finalColor = Color.Lerp(finalColor, new Color(28, 22, 18), 0.75f);
                    }

                    pixels[y * size + x] = new Color(
                        (byte)(finalColor.R * alpha),
                        (byte)(finalColor.G * alpha),
                        (byte)(finalColor.B * alpha),
                        (byte)(alpha * 255f));
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateChatIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.85f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;

                    // Front speech bubble (lower-left, larger, tail pointing down-left).
                    float frontBody = SdBox(nx + 0.16f, ny - 0.08f, 0.36f, 0.24f) - 0.22f;
                    float frontTail = float.MaxValue;
                    if (ny >= 0.38f && ny <= 0.72f)
                    {
                        float t = (ny - 0.38f) / 0.34f;
                        float left = MathHelper.Lerp(-0.46f, -0.58f, t);
                        float right = MathHelper.Lerp(-0.18f, -0.58f, t);
                        float dx = MathF.Max(left - nx, nx - right);
                        frontTail = MathF.Max(dx, MathF.Max(0.38f - ny, ny - 0.72f));
                    }
                    float frontDist = MathF.Min(frontBody, frontTail);

                    // Back speech bubble (upper-right, slightly smaller, tail pointing down-right).
                    float backBody = SdBox(nx - 0.22f, ny + 0.26f, 0.30f, 0.20f) - 0.18f;
                    float backTail = float.MaxValue;
                    if (ny >= -0.02f && ny <= 0.24f)
                    {
                        float t = (ny + 0.02f) / 0.26f;
                        float left = MathHelper.Lerp(0.30f, 0.60f, t);
                        float right = MathHelper.Lerp(0.52f, 0.60f, t);
                        float dx = MathF.Max(left - nx, nx - right);
                        backTail = MathF.Max(dx, MathF.Max(-0.02f - ny, ny - 0.24f));
                    }
                    float backDist = MathF.Min(backBody, backTail);

                    // Carve a crisp gap around the front bubble so both bubbles read clearly.
                    float backCutout = backDist;
                    float frontAlpha = Math.Clamp(0.5f - frontDist * aa, 0f, 1f);
                    float backAlpha = Math.Clamp(0.5f - backCutout * aa, 0f, 1f);
                    float gapMask = Math.Clamp((frontDist - 0.08f) * aa + 0.5f, 0f, 1f);
                    backAlpha *= gapMask;

                    // Three subtle dots inside the front bubble for extra readability.
                    float d0 = MathF.Sqrt((nx + 0.36f) * (nx + 0.36f) + (ny - 0.08f) * (ny - 0.08f)) - 0.072f;
                    float d1 = MathF.Sqrt((nx + 0.16f) * (nx + 0.16f) + (ny - 0.08f) * (ny - 0.08f)) - 0.072f;
                    float d2 = MathF.Sqrt((nx - 0.04f) * (nx - 0.04f) + (ny - 0.08f) * (ny - 0.08f)) - 0.072f;
                    float dotsDist = MathF.Min(d0, MathF.Min(d1, d2));
                    float dotCutout = Math.Clamp(0.5f - dotsDist * aa, 0f, 1f);
                    frontAlpha *= (1f - dotCutout);

                    float alpha = MathF.Max(frontAlpha, backAlpha);
                    byte v = (byte)(alpha * 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateRoundedSlotFillTexture(GraphicsDevice device)
        {
            const int size = 128;
            const float radius = 21f;
            float half = (size - 1) * 0.5f;
            float innerHalf = half - radius;

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = MathF.Max(MathF.Abs(x - half) - innerHalf, 0f);
                    float dy = MathF.Max(MathF.Abs(y - half) - innerHalf, 0f);
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    float inside = Math.Clamp(radius - dist + 0.5f, 0f, 1f);
                    if (inside <= 0f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    const float fillA = 148f / 255f;
                    byte a = (byte)Math.Clamp(MathF.Round(fillA * inside * 255f), 0f, 255f);
                    pixels[y * size + x] = new Color((byte)0, (byte)0, (byte)0, a);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateRoundedSlotBorderTexture(GraphicsDevice device)
        {
            const int size = 128;
            const float radius = 21f;
            const float borderWidth = 7f;
            float half = (size - 1) * 0.5f;
            float innerHalf = half - radius;

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = MathF.Max(MathF.Abs(x - half) - innerHalf, 0f);
                    float dy = MathF.Max(MathF.Abs(y - half) - innerHalf, 0f);
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    float inside = Math.Clamp(radius - dist + 0.5f, 0f, 1f);
                    if (inside <= 0f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float borderMask = Math.Clamp(borderWidth - (radius - dist) + 0.5f, 0f, 1f);
                    float outA = borderMask * inside;
                    byte v = (byte)Math.Clamp(MathF.Round(outA * 255f), 0f, 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateCircleFillTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float radius = size * 0.5f - 2.5f;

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

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateCircleRingTexture(GraphicsDevice device, int size, float thickness)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float outerR = size * 0.5f - 2f;
            float innerR = outerR - thickness;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = MathF.Sqrt((x - half) * (x - half) + (y - half) * (y - half));
                    float outerAlpha = Math.Clamp(outerR - dist + 0.85f, 0f, 1f);
                    float innerAlpha = Math.Clamp(dist - innerR + 0.85f, 0f, 1f);
                    float alpha = outerAlpha * innerAlpha;
                    byte v = (byte)(alpha * 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateClusterArcTexture(GraphicsDevice device, int size)
        {
            // Subtle connecting ring drawn behind the action cluster buttons orbiting ATK.
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float ringR = size * 0.455f;
            float coreHalf = size * 0.008f;
            float haloHalf = size * 0.032f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = MathF.Sqrt((x - half) * (x - half) + (y - half) * (y - half));
                    float dRing = MathF.Abs(dist - ringR);
                    float core = Math.Clamp(coreHalf - dRing + 1.0f, 0f, 1f);
                    float halo = Math.Clamp(1f - dRing / haloHalf, 0f, 1f);
                    halo = halo * halo * 0.34f;
                    float alpha = Math.Clamp(MathF.Max(core, halo), 0f, 1f);
                    byte v = (byte)MathF.Round(alpha * 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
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

                    // Bold thick blade body + crisp tapered tip.
                    float bladeDist = float.MaxValue;
                    if (v >= -0.10f && v <= 0.90f)
                    {
                        float halfW = v <= 0.50f
                            ? 0.21f
                            : 0.21f * Math.Clamp((0.88f - v) / 0.38f, 0f, 1f);
                        bladeDist = MathF.Max(MathF.Abs(u) - halfW, MathF.Max(-0.08f - v, v - 0.88f));
                    }

                    // Bold crossguard.
                    float guardDist = SdBox(u, v + 0.14f, 0.47f, 0.115f);

                    // Thick grip / hilt.
                    float gripDist = SdBox(u, v + 0.42f, 0.12f, 0.23f);

                    // Prominent pommel.
                    float pommelDist = MathF.Sqrt(u * u + (v + 0.68f) * (v + 0.68f)) - 0.165f;

                    float dist = MathF.Min(MathF.Min(bladeDist, guardDist), MathF.Min(gripDist, pommelDist));
                    float alpha = Math.Clamp(0.5f - dist * (half * 0.74f), 0f, 1f);
                    if (alpha <= 0f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    // Crisp metallic ridge shading along the blade centerline.
                    float shade = 1f;
                    if (bladeDist <= guardDist && bladeDist <= gripDist && bladeDist <= pommelDist)
                    {
                        shade = u >= 0f ? 1f : 0.78f;
                    }

                    byte rgb = (byte)(alpha * shade * 255f);
                    byte a = (byte)(alpha * 255f);
                    pixels[y * size + x] = new Color(rgb, rgb, rgb, a);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateCrosshairIconTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = MathF.Sqrt(nx * nx + ny * ny);

                    // Bold concentric rings + 4 cardinal ticks matching reference HUD (no dark disc behind it).
                    float outerRing = MathF.Abs(r - 0.64f) - 0.072f;
                    float innerRing = MathF.Abs(r - 0.31f) - 0.064f;

                    float tickH = SdBox(MathF.Abs(nx) - 0.66f, ny, 0.24f, 0.064f);
                    float tickV = SdBox(nx, MathF.Abs(ny) - 0.66f, 0.064f, 0.24f);

                    float dist = MathF.Min(MathF.Min(outerRing, innerRing), MathF.Min(tickH, tickV));
                    float alpha = Math.Clamp(0.5f - dist * (half * 0.78f), 0f, 1f);
                    byte v = (byte)(alpha * 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            return MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static CircleButton ToActualCircle(in CircleButton btn)
        {
            Vector2 center = UiScaler.ToActual(btn.Center);
            Vector2 size = UiScaler.ToActual(new Vector2(btn.RadiusX * 2f, btn.RadiusY * 2f)) - UiScaler.Offset;
            float r = MathF.Max(8f, MathF.Min(size.X, size.Y) * 0.5f);
            return new CircleButton(center, r, r);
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

        private static SpriteFont _cachedMeasureFont;
        private static readonly System.Collections.Generic.Dictionary<string, Vector2> _labelSizeCache = new(32, StringComparer.Ordinal);

        private static Vector2 MeasureLabelCached(SpriteFont font, string label)
        {
            if (!ReferenceEquals(_cachedMeasureFont, font))
            {
                _cachedMeasureFont = font;
                _labelSizeCache.Clear();
            }
            else if (_labelSizeCache.Count > 128)
            {
                _labelSizeCache.Clear();
            }

            if (!_labelSizeCache.TryGetValue(label, out Vector2 size))
            {
                size = font.MeasureString(label);
                _labelSizeCache[label] = size;
            }

            return size;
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

            Vector2 rawSize = MeasureLabelCached(font, label);
            float maxWidth = btn.RadiusX * 1.48f;
            float maxHeight = btn.RadiusY * 1.15f;
            float scale = MathF.Min(
                preferredScale,
                MathF.Min(maxWidth / MathF.Max(rawSize.X, 1f), maxHeight / MathF.Max(rawSize.Y, 1f)));
            Vector2 scaledSize = rawSize * scale;
            Vector2 pos = new Vector2(
                MathF.Round(btn.Center.X - scaledSize.X * 0.5f),
                MathF.Round(btn.Center.Y - scaledSize.Y * 0.5f + yOffset));
            sb.DrawString(font, label, pos + new Vector2(1f, 1f), Color.Black * 0.65f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, label, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawCenteredIcon(SpriteBatch sb, Texture2D icon, in CircleButton btn, float sizeRatio, Color color, bool drawShadow = false, float scaleRef = 1f)
        {
            if (icon == null)
                return;

            int sz = Math.Max(12, (int)MathF.Round(btn.RadiusX * 2f * sizeRatio));
            var rect = new Rectangle(
                (int)MathF.Round(btn.Center.X - sz * 0.5f),
                (int)MathF.Round(btn.Center.Y - sz * 0.5f),
                sz,
                sz);
            if (drawShadow)
            {
                int off = Math.Max(1, (int)MathF.Round(2f * scaleRef));
                sb.Draw(icon, new Rectangle(rect.X + off, rect.Y + off, rect.Width, rect.Height), Color.Black * 0.72f);
            }
            sb.Draw(icon, rect, color);
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || !VirtualJoystickControl.IsSupportedPlatform)
                return;

            base.Draw(gameTime);

            GraphicsDevice device = GraphicsManager.Instance.GraphicsDevice;
            EnsureTextures(device);

            Vector2 viewSize = UiScaler.VirtualSize.ToVector2();
            HudLayout layout = ComputeLayout(viewSize);
            float scaleRef = MathF.Max(0.4f, UiScaler.ActualSize.Y / MobileHudMetrics.HudReferenceHeight);

            // Resolve real game item icons (BMD previews) before opening SpriteBatch so render target switches stay clean.
            for (int i = 0; i < 4; i++)
            {
                if (layout.GetQuickSlot(i).Width <= 0)
                {
                    _quickSlotItemTextures[i] = null;
                    continue;
                }

                QuickSlotIconType iconType = _quickSlotIcons[i];
                int count = _quickSlotCounts[i];
                if (count > 0 &&
                    (iconType == QuickSlotIconType.HealthPotion || iconType == QuickSlotIconType.ManaPotion) &&
                    QuickSlotItemTextureResolver != null)
                {
                    Rectangle rawRect = UiScaler.ToActual(layout.GetQuickSlot(i));
                    int side = Math.Max(24, Math.Min(rawRect.Width, rawRect.Height));
                    int iconSize = Math.Max(16, (int)MathF.Round(side * 0.74f));
                    _quickSlotItemTextures[i] = QuickSlotItemTextureResolver(i, iconType, iconSize, iconSize, gameTime);
                }
                else
                {
                    _quickSlotItemTextures[i] = null;
                }
            }

            // Render in native back-buffer pixels (LinearClamp + mipmaps) so rings, icons, and labels
            // stay razor-sharp with zero non-integer virtual->actual stretching.
            using var scope = new SpriteBatchScope(
                GraphicsManager.Instance.Sprite,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                UiScaler.GetNativeUiTransform(device));
            SpriteBatch sb = GraphicsManager.Instance.Sprite;
            SpriteFont font = GraphicsManager.Instance.Font;
            Texture2D pixel = GraphicsManager.Instance.Pixel;

            bool joystickActive = _joystick?.IsActive == true;
            float hudFontMul = Math.Clamp(Configuration.GameSettingsStore.Current.HudFontSizePercent / 100f, 0.75f, 1.4f);

            // Left quick-slot bar (translucent when idle; brightens & glows when pressed or while using joystick)
            for (int i = 0; i < 4; i++)
            {
                Rectangle vSlotRect = layout.GetQuickSlot(i);
                if (vSlotRect.Width <= 0)
                    continue;

                Rectangle rawRect = UiScaler.ToActual(vSlotRect);
                int side = Math.Max(24, Math.Min(rawRect.Width, rawRect.Height));
                var rect = new Rectangle(
                    rawRect.X + (rawRect.Width - side) / 2,
                    rawRect.Y + (rawRect.Height - side) / 2,
                    side,
                    side);
                bool quickPressed = _activeQuickTouchIds[i] != null;
                bool lit = quickPressed || joystickActive || HighlightQuickSlotIndex == i;
                float frameAlpha = lit ? 1.0f : 0.34f;
                float contentAlpha = lit ? 1.0f : 0.56f;

                QuickSlotIconType iconType = _quickSlotIcons[i];
                bool isRealItemSlot = iconType == QuickSlotIconType.HealthPotion || iconType == QuickSlotIconType.ManaPotion;
                Texture2D itemIcon = isRealItemSlot ? _quickSlotItemTextures[i] : GetQuickSlotIconTexture(iconType);
                int count = _quickSlotCounts[i];
                Color borderColor = HighlightQuickSlotIndex == i
                    ? new Color(110, 240, 145)
                    : (lit && joystickActive && !quickPressed ? new Color(255, 236, 170) : GetQuickSlotBorderColor(iconType, count));
                Color fillTint = quickPressed ? new Color(220, 220, 220) : Color.White;

                if (lit && pixel != null)
                {
                    // Soft glow around all 4 edges when active / joystick engaged
                    var outerGlow = rect;
                    outerGlow.Inflate(Math.Max(2, (int)MathF.Round(3f * scaleRef)), Math.Max(2, (int)MathF.Round(3f * scaleRef)));
                    UiDrawHelper.DrawBorder(sb, outerGlow, new Color(255, 236, 165) * 0.55f, Math.Max(2, (int)MathF.Round(2f * scaleRef)));
                }

                bool modern = OrnateHudSkin.IsModernEnabled;
                if (modern)
                {
                    OrnateHudSkin.Preload();
                    OrnateHudSkin.DrawOrnateSlot(sb, rect, quickPressed || HighlightQuickSlotIndex == i);
                    if (HighlightQuickSlotIndex == i && pixel != null)
                        UiDrawHelper.DrawBorder(sb, rect, new Color(110, 240, 145), Math.Max(2, (int)MathF.Round(3f * scaleRef)));
                }
                else if (_cachedSlotFillTexture != null && _cachedSlotBorderTexture != null)
                {
                    sb.Draw(_cachedSlotFillTexture, rect, fillTint * frameAlpha);
                    sb.Draw(_cachedSlotBorderTexture, rect, borderColor * frameAlpha);
                }
                else if (pixel != null)
                {
                    sb.Draw(pixel, rect, (quickPressed ? BtnFillPressed : Color.Black * (140f / 255f)) * frameAlpha);
                    UiDrawHelper.DrawBorder(sb, rect, borderColor * frameAlpha, Math.Max(2, (int)MathF.Round(4f * scaleRef)));
                }

                if (count > 0 && (itemIcon != null || isRealItemSlot))
                {
                    if (itemIcon != null && !itemIcon.IsDisposed)
                    {
                        int iconSize = Math.Max(16, (int)MathF.Round(rect.Width * 0.74f));
                        var iconRect = new Rectangle(
                            rect.X + (rect.Width - iconSize) / 2,
                            rect.Y + (rect.Height - iconSize) / 2 - (int)MathF.Round(1f * scaleRef),
                            iconSize,
                            iconSize);
                        if (isRealItemSlot && itemIcon.Width > 0 && itemIcon.Height > 0)
                        {
                            float fit = MathF.Min((float)iconRect.Width / itemIcon.Width, (float)iconRect.Height / itemIcon.Height);
                            int dw = Math.Max(1, (int)MathF.Round(itemIcon.Width * fit));
                            int dh = Math.Max(1, (int)MathF.Round(itemIcon.Height * fit));
                            var fittedRect = new Rectangle(
                                iconRect.X + (iconRect.Width - dw) / 2,
                                iconRect.Y + (iconRect.Height - dh) / 2,
                                dw,
                                dh);
                            sb.Draw(itemIcon, fittedRect, Color.White * contentAlpha);
                        }
                        else
                        {
                            sb.Draw(itemIcon, iconRect, Color.White * contentAlpha);
                        }
                    }

                    if (font != null)
                    {
                        string countText = _quickSlotCountTexts[i];
                        float countScale = Math.Clamp(((rect.Height * 0.28f) * hudFontMul) / MathF.Max(font.LineSpacing, 1f), 0.28f, 1.35f);
                        Vector2 countSize = MeasureLabelCached(font, countText) * countScale;
                        float padX = MathF.Max(5f, rect.Width * 0.10f);
                        float padY = MathF.Max(4f, rect.Height * 0.08f);
                        Vector2 countPos = new Vector2(
                            MathF.Round(rect.Right - countSize.X - padX),
                            MathF.Round(rect.Bottom - countSize.Y - padY));
                        sb.DrawString(font, countText, countPos + new Vector2(1f, 1f), Color.Black * (0.95f * contentAlpha), 0f, Vector2.Zero, countScale, SpriteEffects.None, 0f);
                        sb.DrawString(font, countText, countPos, IconColorPressed * contentAlpha, 0f, Vector2.Zero, countScale, SpriteEffects.None, 0f);
                    }
                }
                else if (font != null)
                {
                    string qLabel = _quickSlotLabels[i];
                    if (string.IsNullOrEmpty(qLabel))
                    {
                        const string plusLabel = "+";
                        float plusScale = Math.Clamp(((rect.Height * 0.42f) * hudFontMul) / MathF.Max(font.LineSpacing, 1f), 0.30f, 1.65f);
                        Vector2 textSize = MeasureLabelCached(font, plusLabel) * plusScale;
                        Vector2 textPos = new Vector2(
                            MathF.Round(rect.X + (rect.Width - textSize.X) * 0.5f),
                            MathF.Round(rect.Y + (rect.Height - textSize.Y) * 0.5f - 1f * scaleRef));
                        sb.DrawString(font, plusLabel, textPos, PlusLabelColor * contentAlpha, 0f, Vector2.Zero, plusScale, SpriteEffects.None, 0f);
                    }
                    else
                    {
                        Vector2 rawSize = MeasureLabelCached(font, qLabel);
                        float maxW = rect.Width - 10f * scaleRef;
                        float maxH = rect.Height - 10f * scaleRef;
                        float pref = Math.Clamp(((rect.Height * 0.30f) * hudFontMul) / MathF.Max(font.LineSpacing, 1f), 0.28f, 1.35f);
                        float labelScale = MathF.Min(
                            pref,
                            MathF.Min(maxW / MathF.Max(rawSize.X, 1f), maxH / MathF.Max(rawSize.Y, 1f)));
                        Vector2 textSize = rawSize * labelScale;
                        Vector2 textPos = new Vector2(
                            MathF.Round(rect.X + (rect.Width - textSize.X) * 0.5f),
                            MathF.Round(rect.Y + (rect.Height - textSize.Y) * 0.5f));
                        sb.DrawString(font, qLabel, textPos, IconColorNormal * contentAlpha, 0f, Vector2.Zero, labelScale, SpriteEffects.None, 0f);
                    }
                }
            }

            if (!CombatClusterVisible)
                return;

            CircleButton atkBtn = ToActualCircle(in layout.Atk);
            CircleButton swordBtn = ToActualCircle(in layout.Sword);
            CircleButton pageBtn = ToActualCircle(in layout.PageToggle);
            CircleButton lockBtn = ToActualCircle(in layout.TargetLock);
            CircleButton chatBtn = ToActualCircle(in layout.Chat);

            bool modernHud = OrnateHudSkin.IsModernEnabled;

            // Large ATK button (d128 at 2481,964 on 2778x1284)
            float atkRawHeight = font != null ? MathF.Max(MeasureLabelCached(font, "ATK").Y, 1f) : 1f;
            float atkLabelScale = (MobileHudMetrics.AtkLabelRefHeight * scaleRef * hudFontMul) / atkRawHeight;
            Color atkBorder = _isAttacking ? BtnBorderPressed : (modernHud ? OrnateHudSkin.GoldRim : BtnBorderGray);
            DrawRoundButton(sb, in atkBtn, _isAttacking ? BtnFillPressed : (modernHud ? OrnateHudSkin.PanelTint : BtnFillAtkNormal), atkBorder, useThickRing: true);
            DrawCenteredLabel(sb, font, in atkBtn, "ATK", _isAttacking ? Color.White : (modernHud ? MobileHudTheme.GoldTextActive : IconColorNormal), atkLabelScale);

            // 4 Skill buttons (d128 on 2778x1284) arranged in an arc left and above ATK
            for (int i = 0; i < 4; i++)
            {
                CircleButton skBtn = ToActualCircle(layout.GetSkill(i));
                bool activeSkill = _activeSkillTouchIds[i] != null;
                float lineH = font != null ? MathF.Max(font.LineSpacing, 1f) : 20f;
                ref readonly var slotState = ref _skillSlots[i];
                bool hasSkill = slotState.SkillId != 0;
                bool isOnCooldown = hasSkill && slotState.CooldownRemaining > 0.01f;
                bool isUsable = hasSkill && slotState.IsUsable && !isOnCooldown;

                Color ringColor = activeSkill
                    ? BtnBorderPressed
                    : (hasSkill && !isUsable ? new Color(130, 134, 142, 220) : (modernHud ? OrnateHudSkin.GoldRim : BtnBorderGray));
                if (hasSkill && activeSkill && _skillHoldElapsed[i] > 0.12)
                {
                    ringColor = MobileHudTheme.GoldTextActive;
                }

                DrawRoundButton(sb, in skBtn, activeSkill ? BtnFillPressed : (modernHud ? OrnateHudSkin.PanelTint : BtnFillNormal), ringColor, useThickRing: true);

                if (!hasSkill)
                {
                    DrawCenteredLabel(sb, font, in skBtn, "+", activeSkill ? IconColorPressed : (modernHud ? OrnateHudSkin.GoldDim : PlusLabelColor), (skBtn.RadiusY * 0.96f) / lineH, -1f * scaleRef);
                    continue;
                }

                var iconBounds = skBtn.GetBounds();
                if (Client.Main.Controls.UI.Game.Skills.SkillIconAtlas.TryGetSkillIcon(
                        device,
                        slotState.SkillId,
                        slotState.MagicIcon,
                        slotState.SkillUseType,
                        isUsable,
                        out var sprite,
                        out _))
                {
                    Rectangle fitRect = Client.Main.Controls.UI.Game.Skills.SkillIconAtlas.ComputeAspectFitRect(
                        iconBounds,
                        sprite.SourceRect.Width,
                        sprite.SourceRect.Height,
                        0.72f);
                    Color tint = isUsable ? Color.White : new Color(150, 150, 160);
                    sb.Draw(sprite.Texture, fitRect, sprite.SourceRect, tint);
                }
                else
                {
                    string fallback = string.IsNullOrEmpty(slotState.FallbackLabel) ? $"#{slotState.SkillId}" : slotState.FallbackLabel;
                    DrawCenteredLabel(sb, font, in skBtn, fallback, isUsable ? IconColorNormal : MobileHudTheme.MutedGray, (skBtn.RadiusY * 0.50f * hudFontMul) / lineH);
                }

                if (isOnCooldown)
                {
                    if (_cachedCircleTexture != null)
                        sb.Draw(_cachedCircleTexture, iconBounds, Color.Black * 0.62f);

                    if (font != null)
                    {
                        string cdText = slotState.CooldownRemaining >= 1f
                            ? $"{slotState.CooldownRemaining:F1}s"
                            : $"{slotState.CooldownRemaining:F1}";
                        DrawCenteredLabel(sb, font, in skBtn, cdText, MobileHudTheme.GoldTextActive, (skBtn.RadiusY * 0.52f * hudFontMul) / lineH);
                    }
                }
            }

            // Sword / Dagger mode button (d91 at 2699,938 on 2778x1284): Peace / PK / AutoPotion
            bool swordActive = _activeSwordTouchId != null;
            Color swordFill = CurrentDaggerMode switch
            {
                DaggerMode.Pk => MobileHudTheme.TargetLockActiveBg,
                DaggerMode.AutoPotion => MobileHudTheme.UtilityBatteryBg,
                _ => modernHud ? OrnateHudSkin.PanelTint : BtnFillNormal
            };
            Color swordBorder = CurrentDaggerMode switch
            {
                DaggerMode.Pk => MobileHudTheme.HpTop,
                DaggerMode.AutoPotion => MobileHudTheme.StatusGood,
                _ => modernHud ? OrnateHudSkin.GoldDim : BtnBorderGray
            };
            Color swordIconColor = CurrentDaggerMode switch
            {
                DaggerMode.Pk => Color.White,
                DaggerMode.AutoPotion => Color.White,
                _ => IconColorNormal
            };
            DrawRoundButton(sb, in swordBtn, swordActive ? BtnFillPressed : swordFill, swordActive ? BtnBorderPressed : swordBorder, useThickRing: false);
            DrawCenteredIcon(sb, _cachedSwordTexture, in swordBtn, 0.76f, swordActive ? IconColorPressed : swordIconColor);

            // Page toggle button (d90 at 2456,1183 on 2778x1284, "1/2" / "2/2") below ATK
            bool pageActive = _activePageTouchId != null;
            float pageLineH = font != null ? MathF.Max(font.LineSpacing, 1f) : 20f;
            DrawRoundButton(sb, in pageBtn, pageActive ? BtnFillPressed : (modernHud ? OrnateHudSkin.PanelTint : BtnFillNormal), pageActive ? BtnBorderPressed : (modernHud ? OrnateHudSkin.GoldDim : BtnBorderGray), useThickRing: false);
            DrawCenteredLabel(sb, font, in pageBtn, _skillPageIndex == 0 ? "1/2" : "2/2", pageActive ? IconColorPressed : (modernHud ? MobileHudTheme.GoldText : IconColorNormal), (pageBtn.RadiusY * 0.62f * hudFontMul) / pageLineH);

            // Target lock button (d91 at 2638,1119 on 2778x1284): NO dark disc behind crosshair icon.
            // Subtle drop shadow keeps it crisp over bright terrain; active state shows a glowing ring only.
            if (_targetLockActive && _cachedThinRingTexture != null)
            {
                sb.Draw(_cachedThinRingTexture, lockBtn.GetBounds(), BtnBorderLockActive);
            }
            DrawCenteredIcon(sb, _cachedCrosshairTexture, in lockBtn, 0.88f, _targetLockActive ? CrosshairGoldActive : CrosshairGold, drawShadow: true, scaleRef: scaleRef);

            // Borderless floating chat icon (2 white speech bubbles, d110 at 2606,569 on 2778x1284)
            bool chatPressedOrActive = _activeChatTouchId != null || _chatActive;
            if (_cachedChatIconTexture != null)
            {
                int sz = Math.Max(16, (int)MathF.Round(chatBtn.RadiusX * 2f * 0.88f));
                var iconRect = new Rectangle(
                    (int)MathF.Round(chatBtn.Center.X - sz * 0.5f),
                    (int)MathF.Round(chatBtn.Center.Y - sz * 0.5f),
                    sz,
                    sz);
                int shOffX = Math.Max(1, (int)MathF.Round(1.5f * scaleRef));
                int shOffY = Math.Max(2, (int)MathF.Round(2.5f * scaleRef));
                var shadowRect = new Rectangle(iconRect.X + shOffX, iconRect.Y + shOffY, iconRect.Width, iconRect.Height);
                sb.Draw(_cachedChatIconTexture, shadowRect, ChatBubbleShadow);
                sb.Draw(_cachedChatIconTexture, iconRect, chatPressedOrActive ? Color.White * 0.78f : Color.White);
            }
        }
    }
}
