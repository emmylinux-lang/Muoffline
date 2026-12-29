#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Character;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Networking;
using Client.Main.Objects;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Centered dark-gold modal character window for mobile (76% width x 92% height).
    /// Header: name, level, NHÂN VẬT / CHỈ SỐ tabs, remaining stat points, and X close button.
    /// Tab NHÂN VẬT:
    ///   Left: live 3D character model flanked by 6 equipment slots per side (12 total), Zen, and Skill button.
    ///   Right: 8x8 inventory grid with CHÍNH / MỞ RỘNG tabs; tap item to equip or unequip.
    ///   Reuses InventoryControl textures, preview caching, and move/equip logic.
    /// Tab CHỈ SỐ uses a 3-column layout:
    ///   1) SINH TỒN (HP, Mana, SD, AG) + THUỘC TÍNH (with + buttons when points remain)
    ///   2) TẤN CÔNG (physical dmg, magic dmg, accuracy, attack speed)
    ///   3) PHÒNG THỦ & PVP
    /// Blocks all world and HUD touches while open. Supports offline stat allocation and equip/unequip.
    /// </summary>
    public sealed class MobileCharacterWindow : GameControl
    {
        public enum CharacterTab
        {
            Character = 0,
            Stats = 1
        }

        private enum InventoryPageTab
        {
            Main = 0,
            Extended = 1
        }

        private static class Theme
        {
            // Shared mobile HUD tokens (single source of truth: MobileHudTheme)
            public static Color BgDarkest => MobileHudTheme.WindowSlotEmptyBg;        // #060606
            public static Color BgDark => MobileHudTheme.WindowPanelBg;               // #0A0A0A
            public static Color BgMid => MobileHudTheme.WindowTabInactiveBg;          // #1A1A1E
            public static Color BgLight => MobileHudTheme.WindowBgTop;                // #1A222E
            public static Color BgLightest => new(44, 52, 66, 255);

            public static Color BackdropDim => MobileHudTheme.WindowBackdropDim;
            public static Color WindowGradTop => MobileHudTheme.WindowBgTop;          // #1A222E
            public static Color WindowGradBottom => MobileHudTheme.WindowBgBottom;    // #0A0E14
            public static Color BorderOuter => MobileHudTheme.WindowOuterBorder;
            public static Color BorderInner => MobileHudTheme.WindowPanelBorder;      // #2E3236
            public static Color Divider => MobileHudTheme.WindowPanelBorder;

            public static Color Accent => MobileHudTheme.WindowTabActiveText;         // #EACE82
            public static Color AccentDim => MobileHudTheme.WindowTabActiveBg;        // #8E7A52
            public static Color AccentFill => MobileHudTheme.WindowTabActiveBg;       // #8E7A52

            public static Color NameText => MobileHudTheme.WindowNameText;            // #CADEFE
            public static Color TextPrimary => MobileHudTheme.WhiteSoft;
            public static Color TextMuted => MobileHudTheme.MutedGray;
            public static Color TextGold => MobileHudTheme.WindowTabActiveText;       // #EACE82
            public static Color TextValue => MobileHudTheme.WindowNameText;
            public static Color TextBonus => new(104, 182, 255);
            public static Color TextPoints => MobileHudTheme.GoldText;

            public static Color TabActiveBg => MobileHudTheme.WindowTabActiveBg;      // #8E7A52
            public static Color TabActiveText => MobileHudTheme.WindowTabActiveText;  // #EACE82
            public static Color TabInactiveBg => MobileHudTheme.WindowTabInactiveBg;  // #1A1A1E
            public static Color TabInactiveBorder => MobileHudTheme.WindowTabInactiveBorder;

            public static Color SlotEmptyBg => MobileHudTheme.WindowSlotEmptyBg;      // #060606
            public static Color SlotEmptyBorder => MobileHudTheme.WindowSlotEmptyBorder; // #161616
            public static Color SlotFilledBg => MobileHudTheme.WindowSlotFilledBg;    // #1E2E2E

            public static readonly Color HpTrack = new(34, 12, 14, 235);
            public static Color HpFillTop => MobileHudTheme.HpTop;
            public static Color HpFillBottom => MobileHudTheme.HpBottom;

            public static readonly Color MpTrack = new(10, 22, 40, 235);
            public static Color MpFillTop => MobileHudTheme.MpTop;
            public static Color MpFillBottom => MobileHudTheme.MpBottom;

            public static readonly Color SdTrack = new(38, 30, 10, 235);
            public static readonly Color SdFillTop = new(238, 192, 62);
            public static readonly Color SdFillBottom = new(156, 114, 24);

            public static readonly Color AgTrack = new(28, 12, 44, 235);
            public static Color AgFillTop => MobileHudTheme.SpTop;
            public static Color AgFillBottom => MobileHudTheme.SpBottom;

            public static readonly Color ExpTrack = new(28, 34, 44, 230);
            public static Color ExpFill => MobileHudTheme.WindowNameText;

            public static readonly Color PlusFill = new(30, 92, 52, 245);
            public static readonly Color PlusFillPressed = new(48, 134, 74, 255);
            public static readonly Color PlusBorder = new(96, 198, 118, 220);

            public static readonly Color MinusFill = new(96, 46, 38, 245);
            public static readonly Color MinusFillPressed = new(142, 68, 56, 255);
            public static readonly Color MinusBorder = new(210, 120, 104, 220);

            public static readonly Color BtnDisabledFill = new(28, 30, 34, 200);
            public static readonly Color BtnDisabledBorder = new(62, 66, 72, 180);
            public static readonly Color BtnDisabledText = new(102, 108, 116, 190);

            public static Color CloseFill => MobileHudTheme.WindowCloseBg;
            public static Color CloseFillPressed => MobileHudTheme.WindowCloseBgPressed;
            public static Color CloseBorder => MobileHudTheme.WindowCloseBorder;
        }

        private const int StatCount = 5;

        private static readonly string[] StatNames =
        {
            "Sức mạnh",
            "Nhanh nhẹn",
            "Thể lực",
            "Năng lượng",
            "Mệnh lệnh"
        };

        // Left column: 6 slots (nón, áo, quần, găng, giày, cánh)
        private static readonly byte[] LeftEquipSlotIds = { 2, 3, 4, 5, 6, 7 };
        private static readonly string[] LeftEquipSlotLabels = { "NÓN", "ÁO", "QUẦN", "GĂNG", "GIÀY", "CÁNH" };

        // Right column: 6 slots (pet, vũ khí, khiên, dây chuyền, 2 nhẫn)
        private static readonly byte[] RightEquipSlotIds = { 8, 0, 1, 9, 10, 11 };
        private static readonly string[] RightEquipSlotLabels = { "PET", "VŨ KHÍ", "KHIÊN", "DÂY", "NHẪN", "NHẪN" };

        // Standard MU Online carved-stone silver equipment slot icons loaded from local Data/Interface/
        private static readonly Dictionary<byte, string> EquipSlotTexturePaths = new()
        {
            [0] = "Interface/newui_item_weapon(R).tga",
            [1] = "Interface/newui_item_weapon(L).tga",
            [2] = "Interface/newui_item_cap.tga",
            [3] = "Interface/newui_item_upper.tga",
            [4] = "Interface/newui_item_lower.tga",
            [5] = "Interface/newui_item_gloves.tga",
            [6] = "Interface/newui_item_boots.tga",
            [7] = "Interface/newui_item_wing.tga",
            [8] = "Interface/newui_item_fairy.tga",
            [9] = "Interface/newui_item_necklace.tga",
            [10] = "Interface/newui_item_ring.tga",
            [11] = "Interface/newui_item_ring.tga"
        };

        private static readonly Color LockedOverlayColor = new(6, 8, 12, 185);
        private static readonly Color StatusOkColor = new(134, 226, 150);
        private static readonly Color StatusErrColor = new(255, 134, 120);

        private enum HitTarget
        {
            None = -1,
            TabCharacter = 0,
            TabStats = 1,
            Close = 2,
            SkillButton = 3,
            BagTabMain = 4,
            BagTabExtended = 5,
            ModelPreview = 6,
            StatPlus0 = 10,
            StatPlus1 = 11,
            StatPlus2 = 12,
            StatPlus3 = 13,
            StatPlus4 = 14,
            StatMinus0 = 20,
            StatMinus1 = 21,
            StatMinus2 = 22,
            StatMinus3 = 23,
            StatMinus4 = 24
        }

        private struct WindowLayout
        {
            public Rectangle Window;
            public Rectangle Header;
            public Rectangle Body;
            public Rectangle ExpBarRect;

            public Rectangle TabCharacterRect;
            public Rectangle TabStatsRect;
            public Rectangle CloseRect;

            // Tab CHỈ SỐ (3 columns)
            public Rectangle Col1Survival;
            public Rectangle Col1Attributes;
            public Rectangle Col2Attack;
            public Rectangle Col3Defense;
            public Rectangle Col3Pvp;
            public Rectangle PlusBtn0;
            public Rectangle PlusBtn1;
            public Rectangle PlusBtn2;
            public Rectangle PlusBtn3;
            public Rectangle PlusBtn4;
            public Rectangle MinusBtn0;
            public Rectangle MinusBtn1;
            public Rectangle MinusBtn2;
            public Rectangle MinusBtn3;
            public Rectangle MinusBtn4;

            // Tab NHÂN VẬT (left: 6 equip | 3D model | 6 equip, right: CHÍNH/MỞ RỘNG + 8x8 stepped bag)
            public Rectangle OverviewLeft;
            public Rectangle OverviewRight;
            public Rectangle ModelPreviewRect;
            public Rectangle ZenBarRect;
            public Rectangle SkillButtonRect;
            public Rectangle BagTabMainRect;
            public Rectangle BagTabExtendedRect;
            public Rectangle BagGridRect;
            public Rectangle BagStatusRect;
            public int BagCellW;
            public int BagCellH;
            public int BagStepX;
            public int BagStepY;
            public int BagGapX;
            public int BagGapY;

            // Explicit per-slot rects (supports tall weapon/shield and low pendant/ring slots)
            public Rectangle LeftSlot0, LeftSlot1, LeftSlot2, LeftSlot3, LeftSlot4, LeftSlot5;
            public Rectangle RightSlot0, RightSlot1, RightSlot2, RightSlot3, RightSlot4, RightSlot5;

            public Rectangle GetPlusRect(int index) => index switch
            {
                0 => PlusBtn0,
                1 => PlusBtn1,
                2 => PlusBtn2,
                3 => PlusBtn3,
                _ => PlusBtn4
            };

            public Rectangle GetMinusRect(int index) => index switch
            {
                0 => MinusBtn0,
                1 => MinusBtn1,
                2 => MinusBtn2,
                3 => MinusBtn3,
                _ => MinusBtn4
            };

            public Rectangle GetEquipSlotRect(bool isRightCol, int rowIndex)
            {
                if (!isRightCol)
                {
                    return rowIndex switch
                    {
                        0 => LeftSlot0,
                        1 => LeftSlot1,
                        2 => LeftSlot2,
                        3 => LeftSlot3,
                        4 => LeftSlot4,
                        _ => LeftSlot5
                    };
                }

                return rowIndex switch
                {
                    0 => RightSlot0,
                    1 => RightSlot1,
                    2 => RightSlot2,
                    3 => RightSlot3,
                    4 => RightSlot4,
                    _ => RightSlot5
                };
            }
        }

        private CharacterState? _characterState;
        private CharacterState? _subscribedState;
        private NetworkManager? _networkManager;
        private InventoryControl? _inventoryControl;

        private CharacterTab _activeTab = CharacterTab.Character;
        private InventoryPageTab _activeBagTab = InventoryPageTab.Main;
        private RenderTarget2D? _staticSurface;
        private Point _staticSurfaceSize;
        private CharacterTab _staticSurfaceTab;
        private bool _staticSurfaceDarkLord;
        private bool _staticSurfaceDirty = true;

        // Cached vertical gradient for the outer window body (corner masks are cached globally in MobileHudTheme).
        private GraphicsDevice? _cachedTexDevice;
        private Texture2D? _windowGradTex;

        // Cached MU equipment slot icons (loaded lazily from local Data/Interface/)
        private readonly Dictionary<byte, Texture2D?> _equipSlotTextures = new();
        private readonly Dictionary<byte, Rectangle> _equipSlotSourceRects = new();
        private bool _equipSlotTexturesRequested;

        private Texture2D? _portraitTexture;
        private GraphicsDevice? _portraitDevice;
        private CharacterClassNumber _lastPortraitClass;
        private bool _hasPortrait;

        // 3D live hero preview surface (rendered in PrepareFrameTargets before MainRenderTarget is bound)
        private RenderTarget2D? _charPreviewTarget;
        private Point _charPreviewSize;
        private bool _has3DPreview;
        private float _previewYawOffset = 0.25f;
        private float _previewTargetYaw = 0.25f;
        private bool _draggingModel;
        private float _lastDragX;
        private bool _startedOnItemArea;

        // Cached inventory/equipment state (rebuilt only when InventoryChanged or bag tab changes)
        private readonly Dictionary<byte, InventoryItem> _equippedItems = new();
        private readonly List<InventoryItem> _bagItems = new(64);
        private readonly InventoryItem?[,] _bagGrid = new InventoryItem?[InventoryControl.Columns, InventoryControl.Rows];
        private readonly List<(InventoryItem Item, Rectangle Rect)> _jewelShineScratch = new(16);
        private bool _inventoryDirty = true;
        private byte _lastExpansionState;
        private int _lastInventoryItemCount = -1;

        // Transient status feedback after tap equip/unequip
        private string _statusMessage = string.Empty;
        private bool _statusIsError;
        private double _statusTimer;
        private readonly MobileStatKeypadModal _statKeypad = new();

        private int? _activeTouchId;
        private HitTarget _pressedTarget = HitTarget.None;
        private bool _prevMouseLeftDown;
        private GameTime? _lastGameTime;

        // Cached display snapshot to avoid per-frame string allocations.
        private bool _hasSnapshot;
        private string _lastName = string.Empty;
        private CharacterClassNumber _lastClass;
        private ushort _lastLevel;
        private ushort _lastMasterLevel;
        private ulong _lastExp;
        private ulong _lastNextExp;
        private ushort _lastPoints;
        private ushort _lastMasterPoints;
        private uint _lastZen;
        private uint _lastHp;
        private uint _lastMaxHp;
        private uint _lastMp;
        private uint _lastMaxMp;
        private uint _lastSd;
        private uint _lastMaxSd;
        private uint _lastAg;
        private uint _lastMaxAg;
        private ushort _lastStr, _lastAddStr;
        private ushort _lastAgi, _lastAddAgi;
        private ushort _lastVit, _lastAddVit;
        private ushort _lastEne, _lastAddEne;
        private ushort _lastCmd, _lastAddCmd;
        private ushort _lastAtkSpeed;
        private ushort _lastMagicSpeed;
        private int _lastPhysMin, _lastPhysMax;
        private int _lastMagicMin, _lastMagicMax;
        private int _lastDefense;
        private bool _isDarkLordFamily;

        private string _nameText = string.Empty;
        private string _levelSubtitleText = string.Empty;
        private string _classText = string.Empty;
        private string _levelOnlyText = string.Empty;
        private string _expText = "0 / 1";
        private string _zenText = "0";
        private string _hpText = "0 / 0";
        private string _mpText = "0 / 0";
        private string _sdText = "0 / 0";
        private string _agText = "0 / 0";
        private readonly string[] _statValueTexts = { "0", "0", "0", "0", "0" };
        private readonly bool[] _statHasBonus = new bool[StatCount];
        private string _physDmgText = "0 ~ 0";
        private string _magicDmgText = "0 ~ 0";
        private string _pvmAtkText = "0";
        private string _atkSpeedText = "0";
        private string _magicSpeedText = "0";
        private string _defenseText = "0";
        private string _pvmDefText = "0";
        private string _pvpAtkText = "0";
        private string _pvpDefText = "0";
        private string _pointsBadgeText = string.Empty;
        private string[] _hintLines = Array.Empty<string>();

        public event Action? SkillPanelRequested;
        public event Action? Closed;

        public CharacterTab ActiveTab
        {
            get => _activeTab;
            set
            {
                if (_activeTab != value)
                {
                    _activeTab = value;
                    _staticSurfaceDirty = true;
                    if (value == CharacterTab.Character)
                    {
                        _inventoryDirty = true;
                    }
                }
            }
        }

        public MobileCharacterWindow(InventoryControl? inventoryControl = null)
        {
            _inventoryControl = inventoryControl;
            Interactive = true;
            Visible = false;
            Align = ControlAlign.None;
            AutoViewSize = false;
            SyncBounds();
        }

        public static Rectangle ComputeBounds(Point virtualSize)
        {
            Vector2 vs = virtualSize.ToVector2();
            var safe = MobileHudMetrics.GetSafeInsets(vs);

            float expBarVirtH = Game.Hud.ExperienceBarControl.GetBarHeight(vs);
            float stripVirtH = MobileHudMetrics.RefY(vs, MobileHudMetrics.BottomInfoStripRefHeight);
            float marginY = vs.Y * 0.02f;

            float minX = safe.Left;
            float minY = MathF.Max(safe.Top, marginY);
            float maxRight = vs.X - safe.Right;
            float maxBottom = vs.Y - MathF.Max(safe.Bottom, expBarVirtH + stripVirtH) - marginY;

            float availW = MathF.Max(420f, maxRight - minX);
            float availH = MathF.Max(280f, maxBottom - minY);

            // Preserve reference aspect ratio uniformly in physical pixels (no distortion).
            float y2x = MobileHudMetrics.HeightToWidthAspectFactor;
            float refW = MobileHudMetrics.CharWinRefWidth;
            float refH = MobileHudMetrics.CharWinRefHeight;
            float refAspect = refW / MathF.Max(refH, 1f);

            float targetH = availH;
            float targetW = targetH * refAspect * y2x;
            if (targetW > availW)
            {
                targetW = availW;
                targetH = targetW / MathF.Max(refAspect * y2x, 0.01f);
            }

            int w = Math.Max(320, (int)MathF.Round(targetW));
            int h = Math.Max(240, (int)MathF.Round(targetH));
            int x = (int)MathF.Round(minX + (availW - w) * 0.5f);
            int y = (int)MathF.Round(minY + (availH - h) * 0.5f);
            return new Rectangle(x, y, w, h);
        }

        public void ShowWindow()
        {
            _networkManager = MuGame.Network;
            _characterState = _networkManager?.GetCharacterState();
            _inventoryControl ??= (Scene as GameScene)?.InventoryControl ?? InventoryControl.Instance;
            EnsureStateSubscription();
            SyncBounds();
            _hasSnapshot = false;
            _inventoryDirty = true;
            _staticSurfaceDirty = true;
            _activeTouchId = null;
            _pressedTarget = HitTarget.None;
            _draggingModel = false;
            _startedOnItemArea = false;
            _previewYawOffset = MathHelper.WrapAngle(_previewTargetYaw);
            _previewTargetYaw = _previewYawOffset;
            _prevMouseLeftDown = Mouse.GetState().LeftButton == ButtonState.Pressed;
            _statusMessage = string.Empty;
            _statusTimer = 0;
            SyncFromState();
            RefreshInventoryCache();
            Visible = true;
            BringToFront();
            SoundController.Instance?.PlayBuffer("Sound/iCreateWindow.wav");
            if (Scene != null)
            {
                Scene.FocusControl = this;
                Scene.SetMouseInputConsumed();
            }
        }

        public void OpenTab(CharacterTab tab)
        {
            ActiveTab = tab;
            if (!Visible)
            {
                ShowWindow();
            }
            else
            {
                _inventoryDirty = true;
                _staticSurfaceDirty = true;
                BringToFront();
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            }
        }

        public void ToggleTab(CharacterTab tab)
        {
            if (Visible && _activeTab == tab)
            {
                HideWindow();
            }
            else
            {
                OpenTab(tab);
            }
        }

        public void HideWindow()
        {
            if (!Visible)
                return;

            _statKeypad.Close();
            Visible = false;
            _has3DPreview = false;
            _activeTouchId = null;
            _pressedTarget = HitTarget.None;
            _draggingModel = false;
            _startedOnItemArea = false;
            _previewYawOffset = MathHelper.WrapAngle(_previewTargetYaw);
            _previewTargetYaw = _previewYawOffset;
            MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
            if (Scene != null && Scene.FocusControl == this)
            {
                Scene.FocusControl = null;
            }
            Closed?.Invoke();
        }

        public void Toggle()
        {
            if (Visible)
                HideWindow();
            else
                ShowWindow();
        }

        private void EnsureStateSubscription()
        {
            if (ReferenceEquals(_subscribedState, _characterState))
                return;

            if (_subscribedState != null)
            {
                _subscribedState.InventoryChanged -= OnInventoryChangedFromState;
                _subscribedState.EquipmentChanged -= OnStatsSourceChangedFromState;
                _subscribedState.AttackSpeedsChanged -= OnStatsSourceChangedFromState;
            }

            _subscribedState = _characterState;
            if (_subscribedState != null)
            {
                _subscribedState.InventoryChanged += OnInventoryChangedFromState;
                _subscribedState.EquipmentChanged += OnStatsSourceChangedFromState;
                _subscribedState.AttackSpeedsChanged += OnStatsSourceChangedFromState;
            }
        }

        private void OnInventoryChangedFromState()
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                _inventoryDirty = true;
                _hasSnapshot = false;
            });
        }

        private void OnStatsSourceChangedFromState()
        {
            MuGame.ScheduleOnMainThread(() => _hasSnapshot = false);
        }

        private void SyncBounds()
        {
            Rectangle bounds = ComputeBounds(UiScaler.VirtualSize);
            if (X != bounds.X || Y != bounds.Y || ViewSize.X != bounds.Width || ViewSize.Y != bounds.Height)
            {
                X = bounds.X;
                Y = bounds.Y;
                ViewSize = new Point(bounds.Width, bounds.Height);
                ControlSize = ViewSize;
                _staticSurfaceDirty = true;
            }
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            SyncBounds();
        }

        private WindowLayout ComputeLayout(Rectangle win, bool isDarkLordFamily)
        {
            WindowLayout layout = default;
            layout.Window = win;

            float sx = win.Width / MobileHudMetrics.CharWinRefWidth;
            float sy = win.Height / MobileHudMetrics.CharWinRefHeight;

            int RefToWinX(float refX) => win.X + (int)MathF.Round((refX - MobileHudMetrics.CharWinRefX) * sx);
            int RefToWinY(float refY) => win.Y + (int)MathF.Round((refY - MobileHudMetrics.CharWinRefY) * sy);
            int RefW(float w) => Math.Max(1, (int)MathF.Round(w * sx));
            int RefH(float h) => Math.Max(1, (int)MathF.Round(h * sy));

            float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);
            int padX = Math.Clamp(RefW(24f), 8, 22);
            int padY = Math.Clamp(RefH(20f), 6, 16);
            int headerH = Math.Clamp(RefH(132f), 44, 78);

            layout.Header = new Rectangle(win.X, win.Y, win.Width, headerH);
            int bodyTop = RefToWinY(188f);
            int bodyBottom = win.Bottom - padY;
            layout.Body = new Rectangle(win.X + padX, bodyTop, Math.Max(40, win.Width - padX * 2), Math.Max(40, bodyBottom - bodyTop));

            // Header controls: close button (rounded square) and centered rounded tabs (points badge moved solely to THUỘC TÍNH header)
            int closeH = Math.Clamp(RefH(78f), 28, 46);
            int closeW = Math.Clamp((int)MathF.Round(closeH * y2x), 28, 52);
            layout.CloseRect = new Rectangle(
                win.Right - padX - closeW,
                layout.Header.Y + (headerH - closeH) / 2,
                closeW,
                closeH);

            int badgeGap = Math.Max(6, RefW(20f));
            int tabH = Math.Clamp(RefH(78f), 28, 46);
            int tabGap = Math.Max(6, RefW(34f));
            int tabW = Math.Clamp(RefW(272f), 86, 178);
            int totalTabsW = tabW * 2 + tabGap;
            int tabsStartX = win.X + (win.Width - totalTabsW) / 2;
            int minTabsLeft = win.X + padX + Math.Clamp(RefW(460f), 115, 290);
            int maxTabsRight = layout.CloseRect.X - badgeGap;
            if (tabsStartX < minTabsLeft)
                tabsStartX = minTabsLeft;
            if (tabsStartX + totalTabsW > maxTabsRight)
            {
                int avail = Math.Max(100, maxTabsRight - minTabsLeft);
                tabW = Math.Max(52, (avail - tabGap) / 2);
                totalTabsW = tabW * 2 + tabGap;
                tabsStartX = minTabsLeft + Math.Max(0, (avail - totalTabsW) / 2);
            }
            int tabsY = layout.Header.Y + (headerH - tabH) / 2;
            layout.TabCharacterRect = new Rectangle(tabsStartX, tabsY, tabW, tabH);
            layout.TabStatsRect = new Rectangle(tabsStartX + tabW + tabGap, tabsY, tabW, tabH);

            // Thin EXP bar underneath level subtitle inside header
            int expBarW = Math.Max(60, Math.Min(RefW(460f), layout.TabCharacterRect.X - (win.X + padX) - 12));
            int expBarH = Math.Clamp(RefH(8f), 3, 5);
            layout.ExpBarRect = new Rectangle(
                win.X + padX,
                layout.Header.Bottom - Math.Clamp(RefH(16f), 6, 12),
                expBarW,
                expBarH);

            // Tab CHỈ SỐ: 3 columns
            int colGap = Math.Clamp(RefW(20f), 6, 16);
            int colW = Math.Max(60, (layout.Body.Width - colGap * 2) / 3);
            int col1X = layout.Body.X;
            int col2X = col1X + colW + colGap;
            int col3X = col2X + colW + colGap;
            int col3W = Math.Max(60, layout.Body.Right - col3X);
            int cardGap = Math.Clamp(RefH(18f), 6, 12);

            int survivalH = Math.Clamp((int)MathF.Round(layout.Body.Height * 0.38f), 92, 195);
            layout.Col1Survival = new Rectangle(col1X, layout.Body.Y, colW, survivalH);
            layout.Col1Attributes = new Rectangle(
                col1X,
                layout.Col1Survival.Bottom + cardGap,
                colW,
                Math.Max(60, layout.Body.Bottom - (layout.Col1Survival.Bottom + cardGap)));

            layout.Col2Attack = new Rectangle(col2X, layout.Body.Y, colW, layout.Body.Height);

            int defenseH = Math.Clamp((int)MathF.Round(layout.Body.Height * 0.56f), 96, 290);
            layout.Col3Defense = new Rectangle(col3X, layout.Body.Y, col3W, defenseH);
            layout.Col3Pvp = new Rectangle(
                col3X,
                layout.Col3Defense.Bottom + cardGap,
                col3W,
                Math.Max(60, layout.Body.Bottom - (layout.Col3Defense.Bottom + cardGap)));

            int cardPadX = Math.Clamp((int)MathF.Round(colW * 0.045f), 6, 14);
            int cardHeaderH = Math.Clamp((int)MathF.Round(layout.Col1Attributes.Height * 0.14f), 22, 34);
            int visibleStatCount = isDarkLordFamily ? StatCount : StatCount - 1;
            int rowsTop = layout.Col1Attributes.Y + cardHeaderH + 4;
            int rowsH = Math.Max(40, layout.Col1Attributes.Bottom - rowsTop - 6);
            int rowGap = 4;
            int rowH = Math.Max(18, (rowsH - rowGap * (visibleStatCount - 1)) / visibleStatCount);
            int btnGap = 5;
            int plusH = Math.Clamp(rowH - 6, 20, 36);
            int plusW = Math.Clamp((int)MathF.Round(plusH * y2x), 20, 40);
            int plusX = layout.Col1Attributes.Right - cardPadX - plusW;
            int minusX = plusX - btnGap - plusW;

            for (int i = 0; i < StatCount; i++)
            {
                int rowY = rowsTop + i * (rowH + rowGap);
                int by = rowY + (rowH - plusH) / 2;
                var plusRect = new Rectangle(plusX, by, plusW, plusH);
                var minusRect = new Rectangle(minusX, by, plusW, plusH);
                switch (i)
                {
                    case 0: layout.PlusBtn0 = plusRect; layout.MinusBtn0 = minusRect; break;
                    case 1: layout.PlusBtn1 = plusRect; layout.MinusBtn1 = minusRect; break;
                    case 2: layout.PlusBtn2 = plusRect; layout.MinusBtn2 = minusRect; break;
                    case 3: layout.PlusBtn3 = plusRect; layout.MinusBtn3 = minusRect; break;
                    case 4: layout.PlusBtn4 = plusRect; layout.MinusBtn4 = minusRect; break;
                }
            }

            // Tab NHÂN VẬT: 2 clean #0A0A0A panels
            int leftPanelRight = RefToWinX(1352f);
            int leftPanelW = Math.Max(200, leftPanelRight - layout.Body.X);
            layout.OverviewLeft = new Rectangle(layout.Body.X, layout.Body.Y, leftPanelW, layout.Body.Height);
            int rightPanelX = layout.OverviewLeft.Right + Math.Clamp(RefW(16f), 6, 14);
            layout.OverviewRight = new Rectangle(
                rightPanelX,
                layout.Body.Y,
                Math.Max(180, layout.Body.Right - rightPanelX),
                layout.Body.Height);

            // Left column equipment slots (6 square slots: x=380, 127x127, start y=262, step=151)
            int rawEquipSlotW = RefW(MobileHudMetrics.CharWinEquipSlotSize);
            int equipLeftX = RefToWinX(MobileHudMetrics.CharWinEquipLeftX);
            int rightColAnchor = Math.Min(layout.OverviewLeft.Right - padX / 2, RefToWinX(MobileHudMetrics.CharWinEquipRightX) + rawEquipSlotW);
            int slotSqH = RefH(MobileHudMetrics.CharWinEquipSlotSize);

            // Reserve compact room at bottom of left panel for Zen + KỸ NĂNG without overlapping slots
            int bottomRowH = Math.Clamp(RefH(42f), 20, 28);
            int bottomBarY = layout.OverviewLeft.Bottom - bottomRowH - Math.Clamp(RefH(10f), 4, 8);
            int maxSlotBottom = bottomBarY - Math.Clamp(RefH(10f), 4, 8);

            int leftStartY = RefToWinY(MobileHudMetrics.CharWinEquipStartY);
            int leftStepY = RefH(MobileHudMetrics.CharWinEquipStepY);
            int rightPetY = leftStartY;
            int rightPetH = slotSqH;
            int weaponY = RefToWinY(MobileHudMetrics.CharWinWeaponTopY);
            int weaponH = RefH(MobileHudMetrics.CharWinWeaponHeight);
            int shieldY = RefToWinY(MobileHudMetrics.CharWinShieldTopY);
            int shieldH = RefH(MobileHudMetrics.CharWinShieldHeight);
            int pendantY = RefToWinY(MobileHudMetrics.CharWinPendantY);
            int ring1Y = RefToWinY(MobileHudMetrics.CharWinRing1Y);
            int ring2Y = RefToWinY(MobileHudMetrics.CharWinRing2Y);
            int accH = RefH(MobileHudMetrics.CharWinAccessoryHeight);

            float maxSlotSpan = MathF.Max(1f, maxSlotBottom - leftStartY);
            float leftSpan = MathF.Max(1f, 5f * leftStepY + slotSqH);
            float rightSpan = MathF.Max(1f, ring2Y + accH - rightPetY);
            float compress = MathF.Min(1f, MathF.Min(maxSlotSpan / leftSpan, maxSlotSpan / rightSpan));
            compress = MathF.Max(0.55f, compress);

            // Scale slot width and heights uniformly when compressing vertically so square slots stay square.
            int equipSlotW = Math.Max(16, (int)MathF.Round(rawEquipSlotW * compress));
            int equipRightX = rightColAnchor - equipSlotW;

            if (compress < 0.999f)
            {
                int MapC(int y) => rightPetY + (int)MathF.Round((y - rightPetY) * compress);
                leftStepY = Math.Max(18, (int)MathF.Round(leftStepY * compress));
                slotSqH = Math.Max(16, (int)MathF.Round(slotSqH * compress));
                rightPetH = Math.Max(16, (int)MathF.Round(rightPetH * compress));
                weaponY = MapC(weaponY);
                weaponH = Math.Max(22, (int)MathF.Round(weaponH * compress));
                shieldY = MapC(shieldY);
                shieldH = Math.Max(22, (int)MathF.Round(shieldH * compress));
                pendantY = MapC(pendantY);
                ring1Y = MapC(ring1Y);
                ring2Y = MapC(ring2Y);
                accH = Math.Max(14, (int)MathF.Round(accH * compress));
            }

            layout.LeftSlot0 = new Rectangle(equipLeftX, leftStartY + leftStepY * 0, equipSlotW, slotSqH);
            layout.LeftSlot1 = new Rectangle(equipLeftX, leftStartY + leftStepY * 1, equipSlotW, slotSqH);
            layout.LeftSlot2 = new Rectangle(equipLeftX, leftStartY + leftStepY * 2, equipSlotW, slotSqH);
            layout.LeftSlot3 = new Rectangle(equipLeftX, leftStartY + leftStepY * 3, equipSlotW, slotSqH);
            layout.LeftSlot4 = new Rectangle(equipLeftX, leftStartY + leftStepY * 4, equipSlotW, slotSqH);
            layout.LeftSlot5 = new Rectangle(equipLeftX, leftStartY + leftStepY * 5, equipSlotW, slotSqH);

            // Right column slots: Pet (127x127), Weapon (127x178), Shield (127x178), Pendant + 2 Rings (127x95)
            layout.RightSlot0 = new Rectangle(equipRightX, rightPetY, equipSlotW, rightPetH);
            layout.RightSlot1 = new Rectangle(equipRightX, weaponY, equipSlotW, weaponH);
            layout.RightSlot2 = new Rectangle(equipRightX, shieldY, equipSlotW, shieldH);
            layout.RightSlot3 = new Rectangle(equipRightX, pendantY, equipSlotW, accH);
            layout.RightSlot4 = new Rectangle(equipRightX, ring1Y, equipSlotW, accH);
            layout.RightSlot5 = new Rectangle(equipRightX, ring2Y, equipSlotW, accH);

            // Free-standing 3D character model stage (no border, full height between left/right slots)
            int modelX = equipLeftX + equipSlotW + Math.Max(4, RefW(8f));
            int modelRight = equipRightX - Math.Max(4, RefW(8f));
            layout.ModelPreviewRect = new Rectangle(
                modelX,
                layout.OverviewLeft.Y + Math.Clamp(RefH(16f), 6, 12),
                Math.Max(60, modelRight - modelX),
                Math.Max(80, bottomBarY - (layout.OverviewLeft.Y + Math.Clamp(RefH(20f), 8, 16))));

            // Bottom row of left panel: Zen + KỸ NĂNG button
            int skillBtnW = Math.Clamp(RefW(196f), 64, 120);
            int barInnerPad = Math.Max(8, RefW(24f));
            layout.SkillButtonRect = new Rectangle(
                layout.OverviewLeft.Right - barInnerPad - skillBtnW,
                bottomBarY,
                skillBtnW,
                bottomRowH);
            layout.ZenBarRect = new Rectangle(
                layout.OverviewLeft.X + barInnerPad,
                bottomBarY,
                Math.Max(60, layout.SkillButtonRect.X - (layout.OverviewLeft.X + barInnerPad) - Math.Max(6, RefW(16f))),
                bottomRowH);

            // Right panel: compact top-left CHÍNH / MỞ RỘNG tabs (180x37 ref) + 8x8 stepped grid (110 cell, 116 step)
            int rightPadX = Math.Clamp(RefW(36f), 10, 24);
            int rightPadTop = Math.Clamp(RefH(18f), 6, 14);
            int subTabW = Math.Clamp(RefW(MobileHudMetrics.CharWinBagTabWidth), 58, 116);
            int subTabH = Math.Clamp(RefH(MobileHudMetrics.CharWinBagTabHeight), 18, 28);
            int subTabGap = Math.Max(4, RefW(14f));
            layout.BagTabMainRect = new Rectangle(layout.OverviewRight.X + rightPadX, layout.OverviewRight.Y + rightPadTop, subTabW, subTabH);
            layout.BagTabExtendedRect = new Rectangle(layout.BagTabMainRect.Right + subTabGap, layout.OverviewRight.Y + rightPadTop, subTabW, subTabH);

            int gridTopTarget = Math.Max(layout.BagTabMainRect.Bottom + Math.Clamp(RefH(16f), 6, 12), RefToWinY(MobileHudMetrics.CharWinEquipStartY));
            int gridAvailH = Math.Max(80, layout.OverviewRight.Bottom - gridTopTarget - Math.Clamp(RefH(24f), 8, 18));
            int gridAvailW = Math.Max(80, layout.OverviewRight.Width - Math.Clamp(RefW(40f), 12, 24));

            int desiredCellW = RefW(MobileHudMetrics.CharWinBagCellSize);
            int desiredStepW = RefW(MobileHudMetrics.CharWinBagCellStep);
            int desiredGapW = Math.Max(2, desiredStepW - desiredCellW);

            int desiredCellH = RefH(MobileHudMetrics.CharWinBagCellSize);
            int desiredStepH = RefH(MobileHudMetrics.CharWinBagCellStep);
            int desiredGapH = Math.Max(2, desiredStepH - desiredCellH);

            int totalDesiredW = (InventoryControl.Columns - 1) * desiredStepW + desiredCellW;
            int totalDesiredH = (InventoryControl.Rows - 1) * desiredStepH + desiredCellH;

            float fitScale = 1f;
            if (totalDesiredW > gridAvailW)
                fitScale = MathF.Min(fitScale, gridAvailW / (float)Math.Max(1, totalDesiredW));
            if (totalDesiredH > gridAvailH)
                fitScale = MathF.Min(fitScale, gridAvailH / (float)Math.Max(1, totalDesiredH));

            int gapX = Math.Max(2, (int)MathF.Round(desiredGapW * fitScale));
            int gapY = Math.Max(2, (int)MathF.Round(desiredGapH * fitScale));
            int cellW = Math.Max(14, (int)MathF.Round(desiredCellW * fitScale));
            int cellH = Math.Max(14, (int)MathF.Round(desiredCellH * fitScale));
            int stepX = cellW + gapX;
            int stepY = cellH + gapY;

            // Keep slots visually square even on 16:9 screens.
            int physCell = Math.Min((int)MathF.Round(cellW / y2x), cellH);
            if (physCell >= 14)
            {
                cellH = physCell;
                cellW = Math.Max(14, (int)MathF.Round(physCell * y2x));
                stepX = cellW + gapX;
                stepY = cellH + gapY;
            }

            int gridTotalW = (InventoryControl.Columns - 1) * stepX + cellW;
            int gridTotalH = (InventoryControl.Rows - 1) * stepY + cellH;
            int gridX = layout.OverviewRight.X + (layout.OverviewRight.Width - gridTotalW) / 2;
            int gridY = gridTopTarget + Math.Max(0, (gridAvailH - gridTotalH) / 2);

            layout.BagCellW = cellW;
            layout.BagCellH = cellH;
            layout.BagGapX = gapX;
            layout.BagGapY = gapY;
            layout.BagStepX = stepX;
            layout.BagStepY = stepY;
            layout.BagGridRect = new Rectangle(gridX, gridY, gridTotalW, gridTotalH);
            layout.BagStatusRect = new Rectangle(layout.OverviewRight.X + 10, layout.OverviewRight.Bottom - Math.Clamp(RefH(30f), 16, 22), Math.Max(40, layout.OverviewRight.Width - 20), Math.Clamp(RefH(26f), 14, 20));

            return layout;
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible)
                return;

            _lastGameTime = gameTime;
            SyncBounds();
            base.Update(gameTime);

            // Always consume scene mouse input while modal is open so clicks never leak to the world.
            Scene?.SetMouseInputConsumed();

            _networkManager ??= MuGame.Network;
            _characterState ??= _networkManager?.GetCharacterState();
            _inventoryControl ??= (Scene as GameScene)?.InventoryControl ?? InventoryControl.Instance;
            EnsureStateSubscription();

            if (_statusTimer > 0)
            {
                _statusTimer -= gameTime.ElapsedGameTime.TotalSeconds;
                if (_statusTimer <= 0)
                {
                    _statusTimer = 0;
                    _statusMessage = string.Empty;
                }
            }

            SyncFromState();
            if (_activeTab == CharacterTab.Character)
            {
                var state = _characterState;
                if (state != null)
                {
                    int count = state.GetInventoryItems().Count;
                    if (count != _lastInventoryItemCount || state.InventoryExpansionState != _lastExpansionState)
                    {
                        _inventoryDirty = true;
                    }
                }
                if (_inventoryDirty)
                {
                    RefreshInventoryCache();
                }
            }

            HandlePointerInput(gameTime);
        }

        private void RefreshInventoryCache()
        {
            var state = _characterState ?? _networkManager?.GetCharacterState();
            if (state == null)
            {
                _equippedItems.Clear();
                _bagItems.Clear();
                Array.Clear(_bagGrid, 0, _bagGrid.Length);
                _inventoryDirty = false;
                return;
            }

            var allItems = state.GetInventoryItems();
            int pageOffset = GetActiveBagPageOffset();
            InventoryControl.BuildEquippedMap(allItems, _equippedItems);
            InventoryControl.BuildInventoryPageGrid(allItems, pageOffset, _bagItems, _bagGrid);
            _lastInventoryItemCount = allItems.Count;
            _lastExpansionState = state.InventoryExpansionState;
            _inventoryDirty = false;
        }

        private int GetActiveBagPageOffset()
            => _activeBagTab == InventoryPageTab.Extended
                ? InventoryControl.ExtendedSlotOffsetConstant
                : InventoryControl.InventorySlotOffsetConstant;

        private void ApplyPreviewHorizontalDrag(float currentX, float previewWidth)
        {
            float dx = currentX - _lastDragX;
            _lastDragX = currentX;

            if (MathF.Abs(dx) < 0.01f)
                return;

            float dragSpan = MathF.Max(80f, previewWidth);
            float deltaYaw = Math.Clamp(-(dx / dragSpan) * (MathF.PI * 1.6f), -0.5f, 0.5f);
            _previewTargetYaw = MathHelper.WrapAngle(_previewTargetYaw + deltaYaw);
        }

        private void UpdatePreviewYawSmoothing(GameTime gameTime)
        {
            float diff = MathHelper.WrapAngle(_previewTargetYaw - _previewYawOffset);
            if (MathF.Abs(diff) < 0.0005f)
            {
                _previewYawOffset = _previewTargetYaw;
                return;
            }

            float dt = Math.Clamp((float)gameTime.ElapsedGameTime.TotalSeconds, 0f, 0.1f);
            float blend = 1f - MathF.Exp(-22f * dt);
            _previewYawOffset = MathHelper.WrapAngle(_previewYawOffset + diff * blend);
        }

        private void HandlePointerInput(GameTime gameTime)
        {
            UpdatePreviewYawSmoothing(gameTime);

            if (_statKeypad.Visible)
            {
                _activeTouchId = null;
                _pressedTarget = HitTarget.None;
                _draggingModel = false;
                _startedOnItemArea = false;
                _prevMouseLeftDown = Mouse.GetState().LeftButton == ButtonState.Pressed;
                _statKeypad.HandleInput();
                return;
            }

            if (TextFieldControl.ShouldBlockGameTouch)
            {
                _activeTouchId = null;
                _pressedTarget = HitTarget.None;
                _draggingModel = false;
                _startedOnItemArea = false;
                _prevMouseLeftDown = false;
                return;
            }

            // Modal swallows every touch/mouse event while open so nothing reaches HUD or world.
            MobileInputGuard.ConsumeFrame(Scene);

            WindowLayout layout = ComputeLayout(DisplayRectangle, _isDarkLordFamily);
            bool hasPoints = _lastPoints > 0;
            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            MouseState mouse = Mouse.GetState();
            bool mouseLeft = mouse.LeftButton == ButtonState.Pressed;

            bool held = false;
            HitTarget firedTarget = HitTarget.None;

            if (touches.Count > 0)
            {
                if (_activeTouchId.HasValue)
                {
                    if (MobileInputGuard.TryFindActiveTouch(touches, _activeTouchId.Value, out TouchLocation activeTouch))
                    {
                        Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(activeTouch.Position);
                        HitTarget target = HitTest(vPos, in layout, hasPoints);
                        if (_draggingModel)
                        {
                            // Horizontal-only rotation: intentionally ignore vertical Y delta.
                            ApplyPreviewHorizontalDrag(vPos.X, layout.ModelPreviewRect.Width);
                            held = true;
                        }
                        else if (target == _pressedTarget && target != HitTarget.None)
                        {
                            held = true;
                        }
                        else
                        {
                            // Keep touch claimed so dragging off button never triggers background.
                            held = true;
                            _pressedTarget = HitTarget.None;
                        }
                    }
                    else
                    {
                        // Finger released! Fire only if released inside the same button that was pressed.
                        Vector2 releasePos = VirtualJoystickControl.ScreenToVirtual(Vector2.Zero);
                        bool haveReleasePos = false;
                        for (int i = 0; i < touches.Count; i++)
                        {
                            if (touches[i].Id == _activeTouchId.Value)
                            {
                                releasePos = VirtualJoystickControl.ScreenToVirtual(touches[i].Position);
                                haveReleasePos = true;
                                break;
                            }
                        }

                        if (_pressedTarget != HitTarget.None && _pressedTarget != HitTarget.ModelPreview)
                        {
                            if (!haveReleasePos || HitTest(releasePos, in layout, hasPoints) == _pressedTarget)
                            {
                                firedTarget = _pressedTarget;
                            }
                        }
                        else if (haveReleasePos && !_draggingModel && _startedOnItemArea && _activeTab == CharacterTab.Character)
                        {
                            TryHandleItemTap(releasePos, in layout);
                        }

                        MobileInputGuard.ConsumeTouchUntilRelease(_activeTouchId.Value, Scene);
                        _activeTouchId = null;
                        _pressedTarget = HitTarget.None;
                        _draggingModel = false;
                        _startedOnItemArea = false;
                    }
                }
                else
                {
                    for (int i = 0; i < touches.Count; i++)
                    {
                        TouchLocation touch = touches[i];
                        if (touch.State != TouchLocationState.Pressed)
                            continue;

                        Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);
                        HitTarget target = HitTest(vPos, in layout, hasPoints);
                        _activeTouchId = touch.Id;
                        _pressedTarget = target;
                        _startedOnItemArea = target == HitTarget.None;
                        held = true;
                        if (target == HitTarget.ModelPreview)
                        {
                            _draggingModel = true;
                            _lastDragX = vPos.X;
                        }
                        break;
                    }
                }

                if (!held && _activeTouchId.HasValue)
                {
                    _activeTouchId = null;
                    _pressedTarget = HitTarget.None;
                    _draggingModel = false;
                    _startedOnItemArea = false;
                }

                _prevMouseLeftDown = false;
            }
            else
            {
                if (_activeTouchId.HasValue)
                {
                    // Touch vanished between frames (quick tap release): fire pending button safely.
                    if (_pressedTarget != HitTarget.None && _pressedTarget != HitTarget.ModelPreview)
                    {
                        firedTarget = _pressedTarget;
                    }
                    MobileInputGuard.ConsumeTouchUntilRelease(_activeTouchId.Value, Scene);
                    _activeTouchId = null;
                    _pressedTarget = HitTarget.None;
                    _draggingModel = false;
                    _startedOnItemArea = false;
                }

                Vector2 mouseVirt = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                HitTarget target = HitTest(mouseVirt, in layout, hasPoints);

                if (mouseLeft)
                {
                    if (!_prevMouseLeftDown)
                    {
                        _pressedTarget = target;
                        _startedOnItemArea = target == HitTarget.None;
                        held = true;
                        if (target == HitTarget.ModelPreview)
                        {
                            _draggingModel = true;
                            _lastDragX = mouseVirt.X;
                        }
                    }
                    else if (_draggingModel)
                    {
                        // Horizontal-only rotation: intentionally ignore vertical Y delta.
                        ApplyPreviewHorizontalDrag(mouseVirt.X, layout.ModelPreviewRect.Width);
                        held = true;
                    }
                    else if (_pressedTarget != HitTarget.None && target != _pressedTarget)
                    {
                        _pressedTarget = HitTarget.None;
                    }
                }
                else if (_prevMouseLeftDown)
                {
                    // Mouse released inside the same button -> activate!
                    if (_pressedTarget != HitTarget.None && _pressedTarget != HitTarget.ModelPreview && target == _pressedTarget)
                    {
                        firedTarget = _pressedTarget;
                    }
                    else if (!_draggingModel && _startedOnItemArea && _activeTab == CharacterTab.Character && target == HitTarget.None)
                    {
                        TryHandleItemTap(mouseVirt, in layout);
                    }
                    MobileInputGuard.ConsumeMouseUntilRelease(Scene);
                    _pressedTarget = HitTarget.None;
                    _draggingModel = false;
                    _startedOnItemArea = false;
                }
                else
                {
                    _pressedTarget = HitTarget.None;
                    _draggingModel = false;
                    _startedOnItemArea = false;
                }

                _prevMouseLeftDown = mouseLeft;
            }

            if (firedTarget != HitTarget.None && firedTarget != HitTarget.ModelPreview)
            {
                ExecuteTarget(firedTarget);
            }
        }

        private void TryHandleItemTap(Vector2 vPos, in WindowLayout layout)
        {
            int px = (int)MathF.Round(vPos.X);
            int py = (int)MathF.Round(vPos.Y);
            var inv = _inventoryControl ?? InventoryControl.Instance;
            if (inv == null)
                return;

            int preferredPageOffset = GetActiveBagPageOffset();

            // Check 12 equipped slots (6 left, 6 right) -> tap to unequip
            for (int i = 0; i < 6; i++)
            {
                if (layout.GetEquipSlotRect(isRightCol: false, i).Contains(px, py))
                {
                    byte slotId = LeftEquipSlotIds[i];
                    if (_equippedItems.ContainsKey(slotId))
                    {
                        bool ok = inv.TryToggleEquipItem(slotId, preferredPageOffset, out string msg);
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        SetStatusFeedback(msg, !ok);
                        _inventoryDirty = true;
                        RefreshInventoryCache();
                    }
                    return;
                }

                if (layout.GetEquipSlotRect(isRightCol: true, i).Contains(px, py))
                {
                    byte slotId = RightEquipSlotIds[i];
                    if (_equippedItems.ContainsKey(slotId))
                    {
                        bool ok = inv.TryToggleEquipItem(slotId, preferredPageOffset, out string msg);
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        SetStatusFeedback(msg, !ok);
                        _inventoryDirty = true;
                        RefreshInventoryCache();
                    }
                    return;
                }
            }

            // Check 8x8 stepped inventory grid -> tap item to equip
            if (layout.BagGridRect.Contains(px, py) && layout.BagStepX > 0 && layout.BagStepY > 0)
            {
                int relX = px - layout.BagGridRect.X;
                int relY = py - layout.BagGridRect.Y;
                int col = relX / layout.BagStepX;
                int row = relY / layout.BagStepY;
                if (col >= 0 && col < InventoryControl.Columns && row >= 0 && row < InventoryControl.Rows)
                {
                    var item = _bagGrid[col, row];
                    if (item != null)
                    {
                        byte slotIndex = (byte)(preferredPageOffset + item.GridPosition.Y * InventoryControl.Columns + item.GridPosition.X);
                        bool ok = inv.TryToggleEquipItem(slotIndex, preferredPageOffset, out string msg);
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        SetStatusFeedback(msg, !ok);
                        _inventoryDirty = true;
                        RefreshInventoryCache();
                    }
                }
            }
        }

        private void SetStatusFeedback(string? message, bool isError)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            _statusMessage = message;
            _statusIsError = isError;
            _statusTimer = 2.6;
        }

        private HitTarget HitTest(Vector2 vPos, in WindowLayout layout, bool hasPoints)
        {
            int px = (int)MathF.Round(vPos.X);
            int py = (int)MathF.Round(vPos.Y);

            if (layout.CloseRect.Contains(px, py))
                return HitTarget.Close;

            if (layout.TabCharacterRect.Contains(px, py))
                return HitTarget.TabCharacter;

            if (layout.TabStatsRect.Contains(px, py))
                return HitTarget.TabStats;

            if (_activeTab == CharacterTab.Stats)
            {
                int visibleStatCount = _isDarkLordFamily ? StatCount : StatCount - 1;
                var state = _characterState;
                for (int i = 0; i < visibleStatCount; i++)
                {
                    var attr = IndexToAttribute(i);
                    bool canAdd = hasPoints && state != null && CharacterStatCalculator.GetMaxAddablePoints(state, attr) > 0;
                    if (canAdd)
                    {
                        Rectangle r = layout.GetPlusRect(i);
                        var hitRect = new Rectangle(r.X - 3, r.Y - 4, r.Width + 6, r.Height + 8);
                        if (hitRect.Contains(px, py))
                            return (HitTarget)((int)HitTarget.StatPlus0 + i);
                    }

                    bool canSub = state != null && CharacterStatCalculator.GetMaxSubtractablePoints(state, attr) > 0;
                    if (canSub)
                    {
                        Rectangle m = layout.GetMinusRect(i);
                        var hitRect = new Rectangle(m.X - 3, m.Y - 4, m.Width + 6, m.Height + 8);
                        if (hitRect.Contains(px, py))
                            return (HitTarget)((int)HitTarget.StatMinus0 + i);
                    }
                }
            }
            else if (_activeTab == CharacterTab.Character)
            {
                if (layout.SkillButtonRect.Contains(px, py))
                    return HitTarget.SkillButton;

                if (layout.BagTabMainRect.Contains(px, py))
                    return HitTarget.BagTabMain;

                if (layout.BagTabExtendedRect.Contains(px, py))
                    return HitTarget.BagTabExtended;

                if (layout.ModelPreviewRect.Contains(px, py))
                    return HitTarget.ModelPreview;
            }

            return HitTarget.None;
        }

        private void ExecuteTarget(HitTarget target)
        {
            switch (target)
            {
                case HitTarget.Close:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    HideWindow();
                    break;

                case HitTarget.TabCharacter:
                    if (_activeTab != CharacterTab.Character)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        ActiveTab = CharacterTab.Character;
                    }
                    break;

                case HitTarget.TabStats:
                    if (_activeTab != CharacterTab.Stats)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        ActiveTab = CharacterTab.Stats;
                    }
                    break;

                case HitTarget.BagTabMain:
                    if (_activeBagTab != InventoryPageTab.Main)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        _activeBagTab = InventoryPageTab.Main;
                        _inventoryDirty = true;
                        RefreshInventoryCache();
                    }
                    break;

                case HitTarget.BagTabExtended:
                    if (_activeBagTab != InventoryPageTab.Extended)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        _activeBagTab = InventoryPageTab.Extended;
                        _inventoryDirty = true;
                        RefreshInventoryCache();
                    }
                    break;

                case HitTarget.SkillButton:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    HideWindow();
                    SkillPanelRequested?.Invoke();
                    break;

                case HitTarget.StatPlus0:
                case HitTarget.StatPlus1:
                case HitTarget.StatPlus2:
                case HitTarget.StatPlus3:
                case HitTarget.StatPlus4:
                    OpenStatKeypad((int)target - (int)HitTarget.StatPlus0, isAdd: true);
                    break;

                case HitTarget.StatMinus0:
                case HitTarget.StatMinus1:
                case HitTarget.StatMinus2:
                case HitTarget.StatMinus3:
                case HitTarget.StatMinus4:
                    OpenStatKeypad((int)target - (int)HitTarget.StatMinus0, isAdd: false);
                    break;
            }
        }

        private static CharacterStatAttribute IndexToAttribute(int statIndex) => statIndex switch
        {
            0 => CharacterStatAttribute.Strength,
            1 => CharacterStatAttribute.Agility,
            2 => CharacterStatAttribute.Vitality,
            3 => CharacterStatAttribute.Energy,
            4 => CharacterStatAttribute.Leadership,
            _ => CharacterStatAttribute.Strength
        };

        private void OpenStatKeypad(int statIndex, bool isAdd)
        {
            _networkManager ??= MuGame.Network;
            _characterState ??= _networkManager?.GetCharacterState();
            if (_characterState == null)
                return;

            bool isOffline = MuGame.AppSettings?.OfflineMode == true;
            if (!isOffline)
            {
                if (_networkManager == null || !_networkManager.IsConnected || _networkManager.CurrentState < ClientConnectionState.InGame)
                {
                    MessageWindow.Show("Không thể thay đổi điểm: chưa kết nối máy chủ.");
                    return;
                }

                if (!isAdd)
                {
                    // Season 6 OpenMU protocol has no client-to-server stat subtraction packet.
                    // Never fake subtraction only on client when online.
                    MessageWindow.Show("Máy chủ chưa hỗ trợ trừ điểm chỉ số (thiếu API server).");
                    return;
                }
            }

            CharacterStatAttribute attr = IndexToAttribute(statIndex);
            if (attr == CharacterStatAttribute.Leadership && !_isDarkLordFamily)
                return;

            int currentVal = CharacterStatCalculator.GetStatValue(_characterState, attr);
            int maxAmount = isAdd
                ? CharacterStatCalculator.GetMaxAddablePoints(_characterState, attr)
                : CharacterStatCalculator.GetMaxSubtractablePoints(_characterState, attr);

            if (maxAmount <= 0)
                return;

            _statKeypad.Open(statIndex, StatNames[statIndex], isAdd, currentVal, maxAmount, OnStatKeypadConfirmed);
        }

        private void OnStatKeypadConfirmed(int statIndex, bool isAdd, int amount)
        {
            if (amount <= 0)
                return;

            _networkManager ??= MuGame.Network;
            _characterState ??= _networkManager?.GetCharacterState();
            if (_characterState == null)
                return;

            CharacterStatAttribute attribute = IndexToAttribute(statIndex);
            if (attribute == CharacterStatAttribute.Leadership && !_isDarkLordFamily)
                return;

            bool isOffline = MuGame.AppSettings?.OfflineMode == true;
            if (isOffline)
            {
                int delta = isAdd ? amount : -amount;
                if (CharacterStatCalculator.TryApplyStatDelta(_characterState, attribute, delta, out string err))
                {
                    MuGame.OfflineSaveService?.RequestAutoSave(_characterState);
                    _hasSnapshot = false;
                    SyncFromState();
                    SetStatusFeedback(isAdd ? $"Đã cộng {amount} {StatNames[statIndex]}." : $"Đã trừ {amount} {StatNames[statIndex]}.", isError: false);
                }
                else
                {
                    SetStatusFeedback(err, isError: true);
                }
                return;
            }

            if (_networkManager == null || !_networkManager.IsConnected || _networkManager.CurrentState < ClientConnectionState.InGame)
            {
                MessageWindow.Show("Mất kết nối máy chủ.");
                return;
            }

            if (!isAdd)
            {
                MessageWindow.Show("Máy chủ chưa hỗ trợ trừ điểm chỉ số (thiếu API server).");
                return;
            }

            var service = _networkManager.GetCharacterService();
            if (service == null)
            {
                MessageWindow.Show("Không tìm thấy dịch vụ gửi yêu cầu cộng điểm.");
                return;
            }

            // Standard MU S6 protocol only supports +1 per packet (0xF3 0x06).
            // Cap batch sends to prevent flooding the server; note missing bulk-add API in report.
            if (amount > 100)
            {
                MessageWindow.Show("Online giao thức gốc S6 chỉ gửi +1/gói tin. Vui lòng cộng tối đa 100 điểm/lần (hoặc thêm API cộng nhanh ở server).");
                return;
            }

            _ = SendOnlineStatIncreasesAsync(service, attribute, amount);
        }

        private async System.Threading.Tasks.Task SendOnlineStatIncreasesAsync(
            Networking.Services.CharacterService service,
            CharacterStatAttribute attribute,
            int amount)
        {
            for (int i = 0; i < amount; i++)
            {
                if (_networkManager == null || !_networkManager.IsConnected)
                    break;

                await service.SendIncreaseCharacterStatPointRequestAsync(attribute).ConfigureAwait(false);
            }
        }

        private void SyncFromState()
        {
            var s = _characterState;
            if (s == null)
                return;

            bool isDarkLord = CharacterStatCalculator.IsDarkLordFamily(s.Class);
            string name = s.Name ?? string.Empty;

            var phys = CharacterStatCalculator.GetPhysicalDamage(s);
            var magic = CharacterStatCalculator.GetMagicalDamage(s);
            int defense = CharacterStatCalculator.GetDefense(s);

            if (_hasSnapshot &&
                string.Equals(_lastName, name, StringComparison.Ordinal) &&
                _lastClass == s.Class &&
                _lastLevel == s.Level &&
                _lastMasterLevel == s.MasterLevel &&
                _lastExp == s.Experience &&
                _lastNextExp == s.ExperienceForNextLevel &&
                _lastPoints == s.LevelUpPoints &&
                _lastMasterPoints == s.MasterLevelUpPoints &&
                _lastZen == s.InventoryZen &&
                _lastHp == s.CurrentHealth &&
                _lastMaxHp == s.MaximumHealth &&
                _lastMp == s.CurrentMana &&
                _lastMaxMp == s.MaximumMana &&
                _lastSd == s.CurrentShield &&
                _lastMaxSd == s.MaximumShield &&
                _lastAg == s.CurrentAbility &&
                _lastMaxAg == s.MaximumAbility &&
                _lastStr == s.Strength && _lastAddStr == s.AddedStrength &&
                _lastAgi == s.Agility && _lastAddAgi == s.AddedAgility &&
                _lastVit == s.Vitality && _lastAddVit == s.AddedVitality &&
                _lastEne == s.Energy && _lastAddEne == s.AddedEnergy &&
                _lastCmd == s.Leadership && _lastAddCmd == s.AddedLeadership &&
                _lastAtkSpeed == s.AttackSpeed &&
                _lastMagicSpeed == s.MagicSpeed &&
                _lastPhysMin == phys.min && _lastPhysMax == phys.max &&
                _lastMagicMin == magic.min && _lastMagicMax == magic.max &&
                _lastDefense == defense &&
                _isDarkLordFamily == isDarkLord)
            {
                return;
            }

            if (_isDarkLordFamily != isDarkLord)
            {
                _staticSurfaceDirty = true;
            }

            bool classChanged = !_hasSnapshot || _lastClass != s.Class;

            _hasSnapshot = true;
            _lastName = name;
            _lastClass = s.Class;
            _lastLevel = s.Level;
            _lastMasterLevel = s.MasterLevel;
            _lastExp = s.Experience;
            _lastNextExp = s.ExperienceForNextLevel;
            _lastPoints = s.LevelUpPoints;
            _lastMasterPoints = s.MasterLevelUpPoints;
            _lastZen = s.InventoryZen;
            _lastHp = s.CurrentHealth;
            _lastMaxHp = s.MaximumHealth;
            _lastMp = s.CurrentMana;
            _lastMaxMp = s.MaximumMana;
            _lastSd = s.CurrentShield;
            _lastMaxSd = s.MaximumShield;
            _lastAg = s.CurrentAbility;
            _lastMaxAg = s.MaximumAbility;
            _lastStr = s.Strength; _lastAddStr = s.AddedStrength;
            _lastAgi = s.Agility; _lastAddAgi = s.AddedAgility;
            _lastVit = s.Vitality; _lastAddVit = s.AddedVitality;
            _lastEne = s.Energy; _lastAddEne = s.AddedEnergy;
            _lastCmd = s.Leadership; _lastAddCmd = s.AddedLeadership;
            _lastAtkSpeed = s.AttackSpeed;
            _lastMagicSpeed = s.MagicSpeed;
            _lastPhysMin = phys.min; _lastPhysMax = phys.max;
            _lastMagicMin = magic.min; _lastMagicMax = magic.max;
            _lastDefense = defense;
            _isDarkLordFamily = isDarkLord;

            if (classChanged)
            {
                _hintLines = CharacterStatCalculator.GetStatHintLines(s.Class);
            }

            _nameText = string.IsNullOrWhiteSpace(name) ? "Nhân vật" : name;
            _classText = CharacterClassDatabase.GetClassName(s.Class);
            _levelOnlyText = s.MasterLevel > 0 ? $"MLv.{s.MasterLevel}" : $"Lv.{s.Level}";
            _levelSubtitleText = $"{_levelOnlyText} - {_classText}";

            ulong nextExp = s.ExperienceForNextLevel > 1UL
                ? s.ExperienceForNextLevel
                : CharacterState.CalculateExperienceForNextLevel(Math.Max((ushort)1, s.Level));
            _expText = $"{s.Experience:N0} / {nextExp:N0}";
            _zenText = $"{s.InventoryZen:N0}";

            _hpText = $"{s.CurrentHealth} / {s.MaximumHealth}";
            _mpText = $"{s.CurrentMana} / {s.MaximumMana}";
            _sdText = $"{s.CurrentShield} / {s.MaximumShield}";
            _agText = $"{s.CurrentAbility} / {s.MaximumAbility}";

            UpdateStatEntry(0, s.Strength, s.AddedStrength);
            UpdateStatEntry(1, s.Agility, s.AddedAgility);
            UpdateStatEntry(2, s.Vitality, s.AddedVitality);
            UpdateStatEntry(3, s.Energy, s.AddedEnergy);
            UpdateStatEntry(4, s.Leadership, s.AddedLeadership);

            int pvmAtk = CharacterStatCalculator.GetPvMAttackRate(s);
            int pvmDef = CharacterStatCalculator.GetPvMDefenseRate(s);
            int pvpAtk = CharacterStatCalculator.GetPvPAttackRate(s);
            int pvpDef = CharacterStatCalculator.GetPvPDefenseRate(s);

            _physDmgText = $"{phys.min} ~ {phys.max}";
            _magicDmgText = $"{magic.min} ~ {magic.max}";
            _pvmAtkText = $"{pvmAtk}";
            _atkSpeedText = $"{s.AttackSpeed}";
            _magicSpeedText = $"{s.MagicSpeed}";
            _defenseText = $"{defense}";
            _pvmDefText = $"{pvmDef}";
            _pvpAtkText = $"{pvpAtk}";
            _pvpDefText = $"{pvpDef}";
            _pointsBadgeText = s.LevelUpPoints > 0 ? s.LevelUpPoints.ToString() : string.Empty;
        }

        private void UpdateStatEntry(int index, ushort baseVal, ushort addedVal)
        {
            _statHasBonus[index] = addedVal > 0;
            _statValueTexts[index] = addedVal > 0 ? $"{baseVal} (+{addedVal})" : $"{baseVal}";
        }

        private void EnsurePortrait(GraphicsDevice gd)
        {
            CharacterClassNumber cls = _lastClass;
            _portraitTexture = PlayerStatusHudControl.GetOrCreatePortraitTexture(gd, cls, 96);
            _portraitDevice = gd;
            _lastPortraitClass = cls;
            _hasPortrait = _portraitTexture != null && !_portraitTexture.IsDisposed;
        }

        private readonly struct FrameStyle
        {
            public readonly int WindowRadius;
            public readonly int CardRadius;
            public readonly int ElementRadius;
            public readonly int OuterBorder;
            public readonly int ThinBorder;
            public readonly float FontScale;

            public FrameStyle(Rectangle pWin, float scaleX, float scaleY)
            {
                WindowRadius = Math.Clamp((int)MathF.Round(pWin.Width * 0.005f), 4, 12);
                CardRadius = Math.Clamp((int)MathF.Round(pWin.Width * 0.003f), 3, 7);
                ElementRadius = Math.Clamp((int)MathF.Round(pWin.Width * 0.0022f), 2, 5);
                float minScale = MathF.Max(0.5f, MathF.Min(scaleX, scaleY));
                OuterBorder = Math.Clamp((int)MathF.Round(minScale * 0.9f), 1, 2);
                ThinBorder = 1;
                FontScale = MathF.Max(0.5f, scaleY);
            }
        }

        private static Rectangle ToPhys(Rectangle vr, float scaleX, float scaleY)
        {
            int x = (int)MathF.Round(vr.X * scaleX);
            int y = (int)MathF.Round(vr.Y * scaleY);
            int right = (int)MathF.Round(vr.Right * scaleX);
            int bottom = (int)MathF.Round(vr.Bottom * scaleY);
            return new Rectangle(x, y, Math.Max(1, right - x), Math.Max(1, bottom - y));
        }

        private static Rectangle ToPhysLocal(Rectangle vr, int originPhysX, int originPhysY, float scaleX, float scaleY)
        {
            Rectangle p = ToPhys(vr, scaleX, scaleY);
            return new Rectangle(p.X - originPhysX, p.Y - originPhysY, p.Width, p.Height);
        }

        private static int ScalePx(float virtualPx, float scaleY, int min = 1)
            => Math.Max(min, (int)MathF.Round(virtualPx * scaleY));

        private void EnsureStaticSurface(GraphicsDevice gd, Rectangle win, Rectangle pWin, float scaleX, float scaleY, in FrameStyle style)
        {
            if (!_staticSurfaceDirty &&
                _staticSurface != null &&
                !_staticSurface.IsDisposed &&
                _staticSurfaceSize.X == pWin.Width &&
                _staticSurfaceSize.Y == pWin.Height &&
                _staticSurfaceTab == _activeTab &&
                _staticSurfaceDarkLord == _isDarkLordFamily)
            {
                return;
            }

            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null || gd.IsDisposed || pWin.Width <= 0 || pWin.Height <= 0)
                return;

            _staticSurface?.Dispose();
            _staticSurface = new RenderTarget2D(gd, pWin.Width, pWin.Height, false, SurfaceFormat.Color, DepthFormat.None);
            _staticSurfaceSize = new Point(pWin.Width, pWin.Height);
            _staticSurfaceTab = _activeTab;
            _staticSurfaceDarkLord = _isDarkLordFamily;

            var previousTargets = gd.GetRenderTargets();
            bool wasInBatch = SpriteBatchScope.BatchIsBegun;
            if (wasInBatch)
                sb.End();

            try
            {
                gd.SetRenderTarget(_staticSurface);
                gd.Clear(Color.Transparent);

                sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None);
                DrawStaticShell(gd, sb, pixel, win, pWin, scaleX, scaleY, in style, useLocalOrigin: true);
                sb.End();
            }
            finally
            {
                if (previousTargets != null && previousTargets.Length > 0)
                    gd.SetRenderTargets(previousTargets);
                else
                    gd.SetRenderTarget(null);
                if (wasInBatch)
                {
                    sb.Begin(
                        SpriteSortMode.Deferred,
                        BlendState.AlphaBlend,
                        SamplerState.PointClamp,
                        DepthStencilState.None,
                        RasterizerState.CullNone,
                        null,
                        UiScaler.SpriteTransform);
                }
            }

            _staticSurfaceDirty = false;
        }

        private void EnsureRoundedTextures(GraphicsDevice gd)
        {
            if (ReferenceEquals(_cachedTexDevice, gd) &&
                _windowGradTex != null && !_windowGradTex.IsDisposed)
            {
                return;
            }

            DisposeRoundedTextures();
            _cachedTexDevice = gd;
            _windowGradTex = MobileHudTheme.CreateVerticalGradientTexture(gd, 64, Theme.WindowGradTop, Theme.WindowGradBottom);
        }

        private void DisposeRoundedTextures()
        {
            _windowGradTex?.Dispose();
            _windowGradTex = null;
            _cachedTexDevice = null;
        }

        private void EnsureEquipSlotTexturesRequested()
        {
            if (_equipSlotTexturesRequested)
                return;
            _equipSlotTexturesRequested = true;

            var tl = Content.TextureLoader.Instance;
            if (tl == null)
                return;

            foreach (var kvp in EquipSlotTexturePaths)
            {
                byte slotId = kvp.Key;
                string path = kvp.Value;
                _ = LoadEquipSlotTextureAsync(tl, slotId, path);
            }
        }

        private async System.Threading.Tasks.Task LoadEquipSlotTextureAsync(Content.TextureLoader tl, byte slotId, string path)
        {
            try
            {
                var tex = await tl.PrepareAndGetTexture(path).ConfigureAwait(false);
                if (tex != null && !tex.IsDisposed)
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        if (tex.IsDisposed)
                            return;

                        _equipSlotTextures[slotId] = tex;
                        _equipSlotSourceRects[slotId] = MuClassicSkin.ComputeOpaqueBounds(tex);
                    });
                }
            }
            catch
            {
                // Missing optional MU icon texture falls back gracefully to text label.
            }
        }

        private void DrawStaticShell(
            GraphicsDevice gd,
            SpriteBatch sb,
            Texture2D pixel,
            Rectangle win,
            Rectangle pWin,
            float scaleX,
            float scaleY,
            in FrameStyle style,
            bool useLocalOrigin)
        {
            WindowLayout layout = ComputeLayout(win, _isDarkLordFamily);
            Rectangle targetWin = useLocalOrigin ? new Rectangle(0, 0, pWin.Width, pWin.Height) : pWin;
            int originX = useLocalOrigin ? pWin.X : 0;
            int originY = useLocalOrigin ? pWin.Y : 0;

            // Flat rounded gradient window body (#1A222E -> #0A0E14) + crisp 1-2px outer border.
            MobileHudTheme.DrawRoundedVerticalGradient(
                sb, gd, pixel, targetWin, style.WindowRadius, _windowGradTex, Theme.WindowGradTop, Theme.WindowGradBottom);
            MobileHudTheme.DrawRoundedRectBorder(
                sb, gd, pixel, targetWin, style.WindowRadius, style.OuterBorder, Theme.BorderOuter);

            if (_activeTab == CharacterTab.Stats)
            {
                DrawCardShell(gd, sb, pixel, ToPhysLocal(layout.Col1Survival, originX, originY, scaleX, scaleY), in style, includeHeaderBand: true);
                DrawCardShell(gd, sb, pixel, ToPhysLocal(layout.Col1Attributes, originX, originY, scaleX, scaleY), in style, includeHeaderBand: true);
                DrawCardShell(gd, sb, pixel, ToPhysLocal(layout.Col2Attack, originX, originY, scaleX, scaleY), in style, includeHeaderBand: true);
                DrawCardShell(gd, sb, pixel, ToPhysLocal(layout.Col3Defense, originX, originY, scaleX, scaleY), in style, includeHeaderBand: true);
                DrawCardShell(gd, sb, pixel, ToPhysLocal(layout.Col3Pvp, originX, originY, scaleX, scaleY), in style, includeHeaderBand: true);
            }
            else
            {
                // Clean #0A0A0A flat rounded panels with 1px #2E3236 border (no header band/title/divider)
                DrawCardShell(gd, sb, pixel, ToPhysLocal(layout.OverviewLeft, originX, originY, scaleX, scaleY), in style, includeHeaderBand: false);
                DrawCardShell(gd, sb, pixel, ToPhysLocal(layout.OverviewRight, originX, originY, scaleX, scaleY), in style, includeHeaderBand: false);
            }
        }

        private static void DrawCardShell(
            GraphicsDevice gd,
            SpriteBatch sb,
            Texture2D pixel,
            Rectangle rect,
            in FrameStyle style,
            bool includeHeaderBand)
        {
            int t = style.ThinBorder;
            if (includeHeaderBand)
            {
                MobileHudTheme.DrawRoundedRect(sb, gd, pixel, rect, style.CardRadius, Theme.BgDark);

                int headerH = Math.Clamp((int)MathF.Round(rect.Height * 0.14f), 22, 64);
                headerH = Math.Min(headerH, Math.Max(18, rect.Height / 3));
                int innerR = Math.Max(0, style.CardRadius - t);
                var headerBand = new Rectangle(rect.X + t, rect.Y + t, Math.Max(1, rect.Width - t * 2), Math.Max(1, headerH - t));
                MobileHudTheme.DrawRoundedRect(sb, gd, pixel, headerBand, innerR, Theme.TabInactiveBg * 0.9f, roundTop: true, roundBottom: false);
                sb.Draw(pixel, new Rectangle(rect.X + t, headerBand.Bottom, Math.Max(1, rect.Width - t * 2), t), Theme.BorderInner);

                MobileHudTheme.DrawRoundedRectBorder(sb, gd, pixel, rect, style.CardRadius, t, Theme.BorderInner);
            }
            else
            {
                MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, rect, style.CardRadius, t, Theme.BgDark, Theme.BorderInner);
            }
        }

        /// <summary>
        /// Builds/refreshes offscreen render targets (static window shell, live 3D hero preview,
        /// fallback portrait, and uncached BMD item icons) BEFORE MainRenderTarget (DiscardContents)
        /// is bound. Prevents iOS Metal/GLES from discarding the game scene behind Tab NHÂN VẬT.
        /// </summary>
        public void PrepareFrameTargets(GameTime gameTime)
        {
            if (!Visible)
                return;

            _lastGameTime = gameTime;
            SyncBounds();

            var gm = GraphicsManager.Instance;
            var gd = gm?.GraphicsDevice;
            if (gd == null || gd.IsDisposed)
                return;

            EnsureRoundedTextures(gd);
            EnsureEquipSlotTexturesRequested();

            float scaleX = UiScaler.IsConfigured && UiScaler.ScaleX > 0.001f ? UiScaler.ScaleX : 1f;
            float scaleY = UiScaler.IsConfigured && UiScaler.ScaleY > 0.001f ? UiScaler.ScaleY : 1f;

            Rectangle win = DisplayRectangle;
            Rectangle pWin = ToPhys(win, scaleX, scaleY);
            var style = new FrameStyle(pWin, scaleX, scaleY);
            WindowLayout layout = ComputeLayout(win, _isDarkLordFamily);

            EnsureStaticSurface(gd, win, pWin, scaleX, scaleY, in style);

            if (_activeTab == CharacterTab.Character)
            {
                if (_inventoryDirty)
                {
                    RefreshInventoryCache();
                }

                _has3DPreview = RenderCharacterPreview(gd, in layout);
                if (!_has3DPreview)
                {
                    EnsurePortrait(gd);
                }

                PrewarmVisibleItemPreviews(in layout, scaleX, scaleY, gameTime);
            }
            else
            {
                _has3DPreview = false;
            }
        }

        private void PrewarmVisibleItemPreviews(in WindowLayout layout, float scaleX, float scaleY, GameTime gameTime)
        {
            var inv = _inventoryControl ?? InventoryControl.Instance;
            if (inv == null)
                return;

            for (int i = 0; i < 6; i++)
            {
                PrewarmEquipSlotPreview(inv, LeftEquipSlotIds[i], ToPhys(layout.GetEquipSlotRect(false, i), scaleX, scaleY), gameTime);
                PrewarmEquipSlotPreview(inv, RightEquipSlotIds[i], ToPhys(layout.GetEquipSlotRect(true, i), scaleX, scaleY), gameTime);
            }

            Rectangle gridRect = layout.BagGridRect;
            for (int i = 0; i < _bagItems.Count; i++)
            {
                var item = _bagItems[i];
                Rectangle itemRect = ComputeBagItemPhysRect(item, gridRect, layout.BagCellW, layout.BagCellH, layout.BagStepX, layout.BagStepY, scaleX, scaleY);
                Rectangle iconRect = ComputeSlotIconRect(itemRect);
                inv.ResolveItemTextureForUi(item, iconRect.Width, iconRect.Height, gameTime);
            }
        }

        private void PrewarmEquipSlotPreview(InventoryControl inv, byte slotId, Rectangle slotRect, GameTime gameTime)
        {
            if (_equippedItems.TryGetValue(slotId, out var item) && item != null)
            {
                Rectangle iconRect = ComputeSlotIconRect(slotRect);
                inv.ResolveItemTextureForUi(item, iconRect.Width, iconRect.Height, gameTime);
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            var gm = GraphicsManager.Instance;
            var sb = gm?.Sprite;
            var pixel = gm?.Pixel;
            var font = gm?.Font;
            var gd = gm?.GraphicsDevice;
            if (sb == null || pixel == null || font == null || gd == null || gd.IsDisposed)
                return;

            EnsureRoundedTextures(gd);
            EnsureEquipSlotTexturesRequested();

            float scaleX = UiScaler.IsConfigured && UiScaler.ScaleX > 0.001f ? UiScaler.ScaleX : 1f;
            float scaleY = UiScaler.IsConfigured && UiScaler.ScaleY > 0.001f ? UiScaler.ScaleY : 1f;

            Rectangle win = DisplayRectangle;
            Rectangle pWin = ToPhys(win, scaleX, scaleY);
            var style = new FrameStyle(pWin, scaleX, scaleY);
            WindowLayout layout = ComputeLayout(win, _isDarkLordFamily);

            bool has3DPreview = _activeTab == CharacterTab.Character &&
                                _has3DPreview &&
                                _charPreviewTarget != null &&
                                !_charPreviewTarget.IsDisposed;

            bool staticSurfaceReady = !_staticSurfaceDirty &&
                                      _staticSurface != null &&
                                      !_staticSurface.IsDisposed &&
                                      _staticSurfaceSize.X == pWin.Width &&
                                      _staticSurfaceSize.Y == pWin.Height &&
                                      _staticSurfaceTab == _activeTab &&
                                      _staticSurfaceDarkLord == _isDarkLordFamily;

            // Always open a dedicated LinearClamp native-pixel batch so we never inherit BaseScene's PointClamp
            // or Stretch-mode non-uniform scaling on borders, rounded corners, and text.
            // Never switch RenderTarget inside Draw so DiscardContents MainRenderTarget stays intact on iOS.
            Matrix uiTransform = UiScaler.GetNativeUiTransform(gd);
            using var scope = new SpriteBatchScope(
                sb,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                effect: null,
                transform: uiTransform);

            // Soft dim so game world remains clearly visible behind window (identical for both tabs)
            Rectangle pScreen = new(0, 0, Math.Max(1, UiScaler.ActualSize.X), Math.Max(1, UiScaler.ActualSize.Y));
            sb.Draw(pixel, pScreen, Theme.BackdropDim * Alpha);

            // Soft outer drop shadow under rounded window
            int shX = ScalePx(2f, scaleX);
            int shY = ScalePx(4f, scaleY);
            var shadowRect = new Rectangle(pWin.X + shX, pWin.Y + shY, pWin.Width, pWin.Height);
            MobileHudTheme.DrawRoundedRect(sb, gd, pixel, shadowRect, style.WindowRadius, MobileHudTheme.PanelShadow * Alpha);

            // Draw cached static shell 1:1 in physical pixels (or draw directly at pWin with zero RT switch if not ready yet)
            if (staticSurfaceReady)
            {
                sb.Draw(_staticSurface!, pWin, Color.White * Alpha);
            }
            else
            {
                DrawStaticShell(gd, sb, pixel, win, pWin, scaleX, scaleY, in style, useLocalOrigin: false);
            }

            if (OrnateHudSkin.IsModernEnabled)
            {
                OrnateHudSkin.Preload();
                OrnateHudSkin.DrawOrnateFrameOverlay(sb, pWin, MathF.Min(scaleX, scaleY), Alpha);
            }

            DrawHeader(gd, sb, pixel, font, in layout, scaleX, scaleY, in style);

            if (_activeTab == CharacterTab.Stats)
            {
                DrawStatsTab(gd, sb, pixel, font, in layout, scaleX, scaleY, in style);
            }
            else
            {
                DrawCharacterTab(gd, sb, pixel, font, in layout, has3DPreview, scaleX, scaleY, in style);
            }

            if (_statKeypad.Visible)
            {
                _statKeypad.Draw(gd, sb, pixel, font, Alpha);
            }
        }

        private void DrawHeader(
            GraphicsDevice gd,
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont font,
            in WindowLayout layout,
            float scaleX,
            float scaleY,
            in FrameStyle style)
        {
            Rectangle pWin = ToPhys(layout.Window, scaleX, scaleY);
            Rectangle pHeader = ToPhys(layout.Header, scaleX, scaleY);
            Rectangle pTabChar = ToPhys(layout.TabCharacterRect, scaleX, scaleY);
            Rectangle pTabStats = ToPhys(layout.TabStatsRect, scaleX, scaleY);
            Rectangle pExpBar = ToPhys(layout.ExpBarRect, scaleX, scaleY);
            Rectangle pClose = ToPhys(layout.CloseRect, scaleX, scaleY);

            int padX = Math.Clamp((int)MathF.Round(pWin.Width * 0.015f), 8, 40);
            int nameMaxW = Math.Max(40, pTabChar.X - (pHeader.X + padX) - ScalePx(10f, scaleX));

            // Name (#CADEFE), small gray level line, and thin EXP bar
            int nameY = pHeader.Y + Math.Clamp(pHeader.Height / 10, 4, 16);
            int nameH = Math.Clamp((int)MathF.Round(pHeader.Height * 0.42f), 18, 60);
            var nameRect = new Rectangle(pHeader.X + padX, nameY, nameMaxW, nameH);
            DrawTextFitLeft(sb, font, _nameText, nameRect, 0.80f * style.FontScale, Theme.NameText * Alpha, shadow: true);

            int levelY = nameRect.Bottom - ScalePx(2f, scaleY);
            int levelH = Math.Max(12, pExpBar.Y - levelY - ScalePx(2f, scaleY));
            var levelRect = new Rectangle(pHeader.X + padX, levelY, nameMaxW, levelH);
            DrawTextFitLeft(sb, font, _levelSubtitleText, levelRect, 0.44f * style.FontScale, Theme.TextMuted * Alpha, shadow: true);

            // Thin rounded EXP bar directly below level subtitle
            int expR = Math.Min(style.ElementRadius, pExpBar.Height / 2);
            MobileHudTheme.DrawRoundedRect(sb, gd, pixel, pExpBar, expR, Theme.ExpTrack * Alpha);
            ulong nextExp = _lastNextExp > 1UL ? _lastNextExp : CharacterState.CalculateExperienceForNextLevel(Math.Max((ushort)1, _lastLevel));
            float expRatio = nextExp > 0 ? Math.Clamp(_lastExp / (float)nextExp, 0f, 1f) : 0f;
            int fillW = (int)MathF.Round(pExpBar.Width * expRatio);
            if (fillW > 0)
            {
                var fillRect = new Rectangle(pExpBar.X, pExpBar.Y, fillW, pExpBar.Height);
                MobileHudTheme.DrawRoundedRect(sb, gd, pixel, fillRect, Math.Min(expR, fillW / 2), Theme.ExpFill * (0.85f * Alpha));
            }

            // Flat rounded tabs (active: #8E7A52 fill, #EACE82 text; inactive: #1A1A1E fill, 1px gray border, white text)
            DrawTabButton(gd, sb, pixel, font, pTabChar, "NHÂN VẬT", _activeTab == CharacterTab.Character, _pressedTarget == HitTarget.TabCharacter, 0.54f * style.FontScale, in style);
            DrawTabButton(gd, sb, pixel, font, pTabStats, "CHỈ SỐ", _activeTab == CharacterTab.Stats, _pressedTarget == HitTarget.TabStats, 0.54f * style.FontScale, in style);

            // Close button X: dark flat rounded square with crisp 1px gray border
            bool closePressed = _pressedTarget == HitTarget.Close;
            Color closeFill = (closePressed ? Theme.CloseFillPressed : Theme.CloseFill) * Alpha;
            Color closeBorder = Theme.CloseBorder * Alpha;
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, pClose, style.ElementRadius, style.ThinBorder, closeFill, closeBorder);
            DrawTextFitCenter(sb, font, "X", pClose, 0.68f * style.FontScale, Theme.TextPrimary * Alpha, padX: ScalePx(4f, scaleX), shadow: false);
        }

        private void DrawTabButton(
            GraphicsDevice gd,
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont font,
            Rectangle pRect,
            string label,
            bool active,
            bool pressed,
            float fontScale,
            in FrameStyle style)
        {
            Color fill = active
                ? Theme.TabActiveBg
                : (pressed ? Theme.BgLightest : Theme.TabInactiveBg);
            Color textColor = active ? Theme.TabActiveText : Color.White;

            MobileHudTheme.DrawRoundedPanel(
                sb, gd, pixel, pRect, style.ElementRadius,
                active ? 0 : style.ThinBorder,
                fill * Alpha,
                active ? Color.Transparent : Theme.TabInactiveBorder * Alpha);

            DrawTextFitCenter(sb, font, label, pRect, fontScale, textColor * Alpha, padX: Math.Max(4, pRect.Height / 6), shadow: false);
        }

        private void DrawStatsTab(
            GraphicsDevice gd,
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont font,
            in WindowLayout layout,
            float scaleX,
            float scaleY,
            in FrameStyle style)
        {
            Rectangle pSurvival = ToPhys(layout.Col1Survival, scaleX, scaleY);
            Rectangle pAttributes = ToPhys(layout.Col1Attributes, scaleX, scaleY);
            Rectangle pAttack = ToPhys(layout.Col2Attack, scaleX, scaleY);
            Rectangle pDefense = ToPhys(layout.Col3Defense, scaleX, scaleY);
            Rectangle pPvp = ToPhys(layout.Col3Pvp, scaleX, scaleY);

            // Column 1 Top: SINH TỒN (HP, Mana, SD, AG)
            DrawCardTitle(sb, font, pSurvival, "SINH TỒN", null, in style);
            {
                var content = GetCardContentRect(pSurvival, scaleY);
                int rowGap = ScalePx(6f, scaleY);
                int rowH = Math.Max(18, (content.Height - rowGap * 3) / 4);
                uint maxHp = Math.Max(1u, _lastMaxHp);
                uint maxMp = Math.Max(1u, _lastMaxMp);
                uint maxSd = Math.Max(1u, _lastMaxSd);
                uint maxAg = Math.Max(1u, _lastMaxAg);

                DrawBarStatRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 0, content.Width, rowH),
                    "HP", _hpText, _lastHp / (float)maxHp, Theme.HpTrack, Theme.HpFillTop, Theme.HpFillBottom, scaleX, scaleY, in style);
                DrawBarStatRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 1, content.Width, rowH),
                    "Mana", _mpText, _lastMp / (float)maxMp, Theme.MpTrack, Theme.MpFillTop, Theme.MpFillBottom, scaleX, scaleY, in style);
                DrawBarStatRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 2, content.Width, rowH),
                    "SD", _sdText, _lastMaxSd > 0 ? _lastSd / (float)maxSd : 0f, Theme.SdTrack, Theme.SdFillTop, Theme.SdFillBottom, scaleX, scaleY, in style);
                DrawBarStatRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 3, content.Width, rowH),
                    "AG", _agText, _lastMaxAg > 0 ? _lastAg / (float)maxAg : 0f, Theme.AgTrack, Theme.AgFillTop, Theme.AgFillBottom, scaleX, scaleY, in style);
            }

            // Column 1 Bottom: THUỘC TÍNH (shows [value] [−] [+] and raw point count without leading '+')
            bool hasPoints = _lastPoints > 0;
            DrawCardTitle(sb, font, pAttributes, "THUỘC TÍNH", hasPoints ? _pointsBadgeText : null, in style);
            {
                var content = GetCardContentRect(pAttributes, scaleY);
                int visibleCount = _isDarkLordFamily ? StatCount : StatCount - 1;
                int rowGap = ScalePx(4f, scaleY);
                int rowH = Math.Max(18, (content.Height - rowGap * (visibleCount - 1)) / visibleCount);
                var state = _characterState;
                int rowPadX = ScalePx(8f, scaleX);

                for (int i = 0; i < visibleCount; i++)
                {
                    var rowRect = new Rectangle(content.X, content.Y + i * (rowH + rowGap), content.Width, rowH);
                    MobileHudTheme.DrawRoundedPanel(
                        sb, gd, pixel, rowRect, style.ElementRadius, style.ThinBorder,
                        Theme.BgDarkest * (0.65f * Alpha), Theme.Divider * (0.60f * Alpha));

                    Rectangle minusRect = ToPhys(layout.GetMinusRect(i), scaleX, scaleY);
                    Rectangle plusRect = ToPhys(layout.GetPlusRect(i), scaleX, scaleY);
                    int valueRight = minusRect.X - ScalePx(6f, scaleX);
                    int labelW = Math.Clamp((int)MathF.Round(rowRect.Width * 0.36f), ScalePx(58f, scaleX), ScalePx(118f, scaleX));

                    DrawTextFitLeft(
                        sb, font, StatNames[i],
                        new Rectangle(rowRect.X + rowPadX, rowRect.Y, labelW, rowRect.Height),
                        0.48f * style.FontScale, Theme.TextPrimary * Alpha, shadow: true);

                    Color valColor = _statHasBonus[i] ? Theme.TextBonus : Theme.TextGold;
                    int valX = rowRect.X + rowPadX + labelW + ScalePx(4f, scaleX);
                    DrawTextFitRight(
                        sb, font, _statValueTexts[i],
                        new Rectangle(valX, rowRect.Y, Math.Max(18, valueRight - valX), rowRect.Height),
                        0.50f * style.FontScale, valColor * Alpha, shadow: true);

                    var attr = IndexToAttribute(i);
                    bool canSub = state != null && CharacterStatCalculator.GetMaxSubtractablePoints(state, attr) > 0;
                    bool canAdd = hasPoints && state != null && CharacterStatCalculator.GetMaxAddablePoints(state, attr) > 0;

                    bool minusPressed = canSub && _pressedTarget == (HitTarget)((int)HitTarget.StatMinus0 + i);
                    Color minusFill = canSub ? (minusPressed ? Theme.MinusFillPressed : Theme.MinusFill) : Theme.BtnDisabledFill;
                    Color minusBorder = canSub ? Theme.MinusBorder : Theme.BtnDisabledBorder;
                    Color minusText = canSub ? Color.White : Theme.BtnDisabledText;
                    MobileHudTheme.DrawRoundedPanel(
                        sb, gd, pixel, minusRect, style.ElementRadius, style.ThinBorder,
                        minusFill * Alpha, minusBorder * Alpha);
                    DrawTextFitCenter(sb, font, "-", minusRect, 0.78f * style.FontScale, minusText * Alpha, padX: 2, shadow: canSub);

                    bool plusPressed = canAdd && _pressedTarget == (HitTarget)((int)HitTarget.StatPlus0 + i);
                    Color plusFill = canAdd ? (plusPressed ? Theme.PlusFillPressed : Theme.PlusFill) : Theme.BtnDisabledFill;
                    Color plusBorder = canAdd ? Theme.PlusBorder : Theme.BtnDisabledBorder;
                    Color plusText = canAdd ? Color.White : Theme.BtnDisabledText;
                    MobileHudTheme.DrawRoundedPanel(
                        sb, gd, pixel, plusRect, style.ElementRadius, style.ThinBorder,
                        plusFill * Alpha, plusBorder * Alpha);
                    DrawTextFitCenter(sb, font, "+", plusRect, 0.78f * style.FontScale, plusText * Alpha, padX: 2, shadow: canAdd);
                }
            }

            // Column 2: TẤN CÔNG
            DrawCardTitle(sb, font, pAttack, "TẤN CÔNG", null, in style);
            {
                var content = GetCardContentRect(pAttack, scaleY);
                int rowGap = ScalePx(6f, scaleY);
                int rowCount = 5;
                int rowH = Math.Clamp((content.Height - rowGap * (rowCount - 1)) / 7, ScalePx(26f, scaleY), ScalePx(44f, scaleY));

                DrawKeyValueRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 0, content.Width, rowH),
                    "ST vật lý", _physDmgText, Theme.TextGold, scaleX, in style);
                DrawKeyValueRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 1, content.Width, rowH),
                    "ST phép", _magicDmgText, Theme.TextBonus, scaleX, in style);
                DrawKeyValueRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 2, content.Width, rowH),
                    "Chính xác", _pvmAtkText, Theme.TextValue, scaleX, in style);
                DrawKeyValueRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 3, content.Width, rowH),
                    "Tốc đánh", _atkSpeedText, Theme.TextValue, scaleX, in style);
                DrawKeyValueRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 4, content.Width, rowH),
                    "Tốc phép", _magicSpeedText, Theme.TextValue, scaleX, in style);

                // Per-class accurate hint panel in remaining space of TẤN CÔNG column
                int noteY = content.Y + (rowH + rowGap) * rowCount + ScalePx(8f, scaleY);
                int noteH = content.Bottom - noteY;
                if (noteH >= ScalePx(48f, scaleY))
                {
                    var noteRect = new Rectangle(content.X, noteY, content.Width, noteH);
                    MobileHudTheme.DrawRoundedPanel(
                        sb, gd, pixel, noteRect, style.ElementRadius, style.ThinBorder,
                        Theme.BgDarkest * (0.50f * Alpha), Theme.Divider * (0.45f * Alpha));
                    int maxLines = Math.Max(1, _hintLines.Length) + 1;
                    int notePadX = ScalePx(8f, scaleX);
                    int notePadY = ScalePx(4f, scaleY);
                    int lineH = Math.Clamp((noteH - notePadY * 2) / maxLines, ScalePx(14f, scaleY), ScalePx(24f, scaleY));
                    DrawTextFitLeft(sb, font, "Gợi ý chỉ số", new Rectangle(noteRect.X + notePadX, noteRect.Y + notePadY, noteRect.Width - notePadX * 2, lineH), 0.46f * style.FontScale, Theme.TextGold * Alpha, shadow: false);
                    for (int h = 0; h < _hintLines.Length; h++)
                    {
                        int ly = noteRect.Y + notePadY + lineH * (h + 1);
                        if (ly + lineH > noteRect.Bottom - 2)
                            break;
                        DrawTextFitLeft(sb, font, _hintLines[h], new Rectangle(noteRect.X + notePadX, ly, noteRect.Width - notePadX * 2, lineH), 0.40f * style.FontScale, Theme.TextMuted * Alpha, shadow: false);
                    }
                }
            }

            // Column 3 Top: PHÒNG THỦ
            DrawCardTitle(sb, font, pDefense, "PHÒNG THỦ", null, in style);
            {
                var content = GetCardContentRect(pDefense, scaleY);
                int rowGap = ScalePx(6f, scaleY);
                int rowH = Math.Clamp((content.Height - rowGap * 2) / 3, ScalePx(26f, scaleY), ScalePx(44f, scaleY));

                DrawKeyValueRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 0, content.Width, rowH),
                    "Phòng thủ", _defenseText, Theme.TextGold, scaleX, in style);
                DrawKeyValueRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 1, content.Width, rowH),
                    "Né tránh", _pvmDefText, Theme.TextValue, scaleX, in style);
                DrawKeyValueRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 2, content.Width, rowH),
                    "Giáp SD", _sdText, Theme.SdFillTop, scaleX, in style);
            }

            // Column 3 Bottom: PVP
            DrawCardTitle(sb, font, pPvp, "PVP", null, in style);
            {
                var content = GetCardContentRect(pPvp, scaleY);
                int rowGap = ScalePx(6f, scaleY);
                int rowH = Math.Clamp((content.Height - rowGap) / 2, ScalePx(26f, scaleY), ScalePx(44f, scaleY));

                DrawKeyValueRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 0, content.Width, rowH),
                    "Tấn công PvP", _pvpAtkText, Theme.TextGold, scaleX, in style);
                DrawKeyValueRow(gd, sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 1, content.Width, rowH),
                    "Phòng thủ PvP", _pvpDefText, Theme.TextValue, scaleX, in style);
            }
        }

        private bool RenderCharacterPreview(GraphicsDevice gd, in WindowLayout layout)
        {
            var gameScene = Scene as GameScene;
            var hero = gameScene?.Hero;
            var gm = GraphicsManager.Instance;
            if (hero == null || gm == null || gd.IsDisposed || layout.ModelPreviewRect.Width <= 8 || layout.ModelPreviewRect.Height <= 8)
                return false;

            float det = hero.WorldPosition.Determinant();
            if (float.IsNaN(det) || float.IsInfinity(det) || MathF.Abs(det) < 1e-6f)
                return false;

            float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);
            int rtW = Math.Clamp((int)MathF.Round(layout.ModelPreviewRect.Width / y2x), 128, 384);
            int rtH = Math.Clamp(layout.ModelPreviewRect.Height, 128, 440);

            if (_charPreviewTarget == null || _charPreviewTarget.IsDisposed ||
                !ReferenceEquals(_charPreviewTarget.GraphicsDevice, gd) ||
                _charPreviewSize.X != rtW || _charPreviewSize.Y != rtH)
            {
                _charPreviewTarget?.Dispose();
                _charPreviewTarget = new RenderTarget2D(gd, rtW, rtH, false, SurfaceFormat.Color, DepthFormat.Depth24);
                _charPreviewSize = new Point(rtW, rtH);
            }

            var sb = gm.Sprite;
            var alphaEffect = gm.AlphaTestEffect3D;
            var basicEffect = gm.BasicEffect3D;
            if (alphaEffect == null && basicEffect == null)
                return false;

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
            try
            {
                gd.SetRenderTarget(_charPreviewTarget);
                gd.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
                Client.Main.Graphics.WorldFog.SetOnSharedEffects(false);
                gd.DepthStencilState = DepthStencilState.Default;
                gd.SamplerStates[0] = GraphicsManager.GetQualityLinearSamplerState();

                Matrix invHeroWorld = Matrix.Invert(hero.WorldPosition);
                bool hasWings = hero.HasEquippedWings;
                float physicalAspect = Math.Max(0.3f, (layout.ModelPreviewRect.Width / y2x) / Math.Max(1f, layout.ModelPreviewRect.Height));

                // Preserve default camera angle and scale while ensuring head, feet, wings, mounts, and weapons never clip.
                float fovY = MathHelper.ToRadians(30f);
                float tanHalfY = MathF.Tan(fovY * 0.5f);
                float tanHalfX = tanHalfY * physicalAspect;

                float minZ = 0f;
                float maxZ = hasWings ? 190f : 168f;
                float maxRadiusXY = hasWings ? 95f : 60f;
                bool hasBounds = false;

                AccumulatePreviewBounds(hero, invHeroWorld, ref minZ, ref maxZ, ref maxRadiusXY, ref hasBounds);
                AccumulatePreviewBounds(hero.Vehicle, invHeroWorld, ref minZ, ref maxZ, ref maxRadiusXY, ref hasBounds);
                AccumulatePreviewBounds(hero.EquippedWings, invHeroWorld, ref minZ, ref maxZ, ref maxRadiusXY, ref hasBounds);
                AccumulatePreviewBounds(hero.Boots, invHeroWorld, ref minZ, ref maxZ, ref maxRadiusXY, ref hasBounds);
                AccumulatePreviewBounds(hero.Gloves, invHeroWorld, ref minZ, ref maxZ, ref maxRadiusXY, ref hasBounds);
                AccumulatePreviewBounds(hero.Pants, invHeroWorld, ref minZ, ref maxZ, ref maxRadiusXY, ref hasBounds);
                AccumulatePreviewBounds(hero.Armor, invHeroWorld, ref minZ, ref maxZ, ref maxRadiusXY, ref hasBounds);
                AccumulatePreviewBounds(hero.Helm, invHeroWorld, ref minZ, ref maxZ, ref maxRadiusXY, ref hasBounds);
                AccumulatePreviewBounds(hero.HelmMask, invHeroWorld, ref minZ, ref maxZ, ref maxRadiusXY, ref hasBounds);
                AccumulatePreviewBounds(hero.Weapon1, invHeroWorld, ref minZ, ref maxZ, ref maxRadiusXY, ref hasBounds);
                AccumulatePreviewBounds(hero.Weapon2, invHeroWorld, ref minZ, ref maxZ, ref maxRadiusXY, ref hasBounds);

                float defaultDist = hasWings ? 470f : 395f;
                float defaultTargetZ = hasWings ? 90f : 82f;
                float targetZ = defaultTargetZ;
                float dist = defaultDist;

                if (hasBounds)
                {
                    // Guard against outlier/uninitialized bounds while fitting real weapon/wing/mount extents.
                    minZ = Math.Clamp(minZ, -180f, 60f);
                    maxZ = Math.Clamp(maxZ, 120f, 340f);
                    maxRadiusXY = Math.Clamp(maxRadiusXY, 45f, 240f);

                    float halfHeight = (maxZ - minZ) * 0.5f * 1.08f;
                    float paddedRadius = maxRadiusXY * 1.08f;
                    float distForHeight = halfHeight / MathF.Max(0.05f, tanHalfY);
                    float distForWidth = paddedRadius / MathF.Max(0.05f, tanHalfX);
                    float fitDist = MathF.Max(distForHeight, distForWidth);

                    if (fitDist > dist)
                    {
                        dist = fitDist;
                        targetZ = (minZ + maxZ) * 0.5f;
                    }
                }

                dist = Math.Clamp(dist, defaultDist, 1100f);
                float farPlane = MathF.Max(1400f, dist * 3.5f);

                Matrix view = Matrix.CreateLookAt(new Vector3(0f, -dist, targetZ + 12f), new Vector3(0f, 0f, targetZ), Vector3.UnitZ);
                Matrix projection = Matrix.CreatePerspectiveFieldOfView(fovY, physicalAspect, 10f, farPlane);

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

                Matrix rootRot = Matrix.CreateRotationZ(_previewYawOffset);

                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero, invHeroWorld, rootRot);
                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero.Vehicle, invHeroWorld, rootRot);
                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero.EquippedWings, invHeroWorld, rootRot);
                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero.Boots, invHeroWorld, rootRot);
                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero.Gloves, invHeroWorld, rootRot);
                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero.Pants, invHeroWorld, rootRot);
                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero.Armor, invHeroWorld, rootRot);
                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero.Helm, invHeroWorld, rootRot);
                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero.HelmMask, invHeroWorld, rootRot);
                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero.Weapon1, invHeroWorld, rootRot);
                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero.Weapon2, invHeroWorld, rootRot);
            }
            catch
            {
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

                if (prevTargets != null && prevTargets.Length > 0)
                    gd.SetRenderTargets(prevTargets);
                else
                    gd.SetRenderTarget(null);
                gd.BlendState = prevBlend;
                gd.DepthStencilState = prevDepth;
                gd.RasterizerState = prevRaster;
                gd.SamplerStates[0] = prevSampler;
                Client.Main.Graphics.WorldFog.SetOnSharedEffects(true);

                if (wasInBatch && sb != null)
                {
                    sb.Begin(
                        SpriteSortMode.Deferred,
                        BlendState.AlphaBlend,
                        SamplerState.PointClamp,
                        DepthStencilState.None,
                        RasterizerState.CullNone,
                        null,
                        UiScaler.SpriteTransform);
                }
            }

            return drawnAny;
        }

        private static void AccumulatePreviewBounds(
            ModelObject? part,
            in Matrix invHeroWorld,
            ref float minZ,
            ref float maxZ,
            ref float maxRadiusXY,
            ref bool hasBounds)
        {
            if (part == null || part.Hidden || !part.Visible || part.Model == null)
                return;

            BoundingBox bb = part.BoundingBoxLocal;
            Vector3 size = bb.Max - bb.Min;
            if (size.X <= 0.001f && size.Y <= 0.001f && size.Z <= 0.001f)
                return;

            Matrix rel = part.WorldPosition * invHeroWorld;
            float bx0 = bb.Min.X, bx1 = bb.Max.X;
            float by0 = bb.Min.Y, by1 = bb.Max.Y;
            float bz0 = bb.Min.Z, bz1 = bb.Max.Z;

            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = new(
                    (c & 1) == 0 ? bx0 : bx1,
                    (c & 2) == 0 ? by0 : by1,
                    (c & 4) == 0 ? bz0 : bz1);
                Vector3 p = Vector3.Transform(corner, rel);
                if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z))
                    continue;

                if (p.Z < minZ) minZ = p.Z;
                if (p.Z > maxZ) maxZ = p.Z;

                float r = MathF.Sqrt(p.X * p.X + p.Y * p.Y);
                if (r > maxRadiusXY) maxRadiusXY = r;
                hasBounds = true;
            }
        }

        private static bool DrawPreviewPart(
            GraphicsDevice gd,
            AlphaTestEffect? alphaEffect,
            BasicEffect? basicEffect,
            ModelObject? part,
            in Matrix invHeroWorld,
            in Matrix rootRot)
        {
            if (part == null || part.Hidden || !part.Visible)
                return false;

            Matrix relWorld = part.WorldPosition * invHeroWorld * rootRot;
            return part.DrawForPreview(gd, alphaEffect, basicEffect, relWorld);
        }

        private void DrawCharacterTab(
            GraphicsDevice gd,
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont font,
            in WindowLayout layout,
            bool has3DPreview,
            float scaleX,
            float scaleY,
            in FrameStyle style)
        {
            var inv = _inventoryControl ?? InventoryControl.Instance;

            // Left panel: free-standing 3D character model flanked by 6 carved-stone equipment slots per side
            Rectangle modelRect = ToPhys(layout.ModelPreviewRect, scaleX, scaleY);
            if (has3DPreview && _charPreviewTarget != null && !_charPreviewTarget.IsDisposed)
            {
                sb.Draw(_charPreviewTarget, modelRect, Color.White * Alpha);
            }
            else if (_portraitTexture != null && !_portraitTexture.IsDisposed)
            {
                int ph = Math.Clamp((int)MathF.Round(modelRect.Height * 0.45f), 64, 280);
                int pw = Math.Clamp(ph, 64, Math.Max(64, modelRect.Width - 16));
                var pr = new Rectangle(modelRect.X + (modelRect.Width - pw) / 2, modelRect.Y + (modelRect.Height - ph) / 2, pw, ph);
                sb.Draw(_portraitTexture, pr, Color.White * Alpha);
            }

            // 6 left equipment slots + 6 right equipment slots (tall weapon/shield, low pendant/rings)
            for (int i = 0; i < 6; i++)
            {
                DrawEquipSlot(gd, sb, pixel, font, ToPhys(layout.GetEquipSlotRect(false, i), scaleX, scaleY), LeftEquipSlotIds[i], LeftEquipSlotLabels[i], inv, in style);
                DrawEquipSlot(gd, sb, pixel, font, ToPhys(layout.GetEquipSlotRect(true, i), scaleX, scaleY), RightEquipSlotIds[i], RightEquipSlotLabels[i], inv, in style);
            }

            // Bottom of left panel: compact Zen display + KỸ NĂNG button (kept cleanly below slots, no overlap)
            Rectangle pZen = ToPhys(layout.ZenBarRect, scaleX, scaleY);
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, pZen, style.ElementRadius, style.ThinBorder, Theme.SlotEmptyBg * Alpha, Theme.BorderInner * Alpha);
            int coinSize = Math.Clamp(pZen.Height - ScalePx(10f, scaleY), 10, 28);
            var coinRect = new Rectangle(pZen.X + ScalePx(6f, scaleX), pZen.Y + (pZen.Height - coinSize) / 2, coinSize, coinSize);
            MobileHudTheme.DrawRoundedRect(sb, gd, pixel, coinRect, coinSize / 2, Theme.TextPoints * Alpha);
            int zenTextX = coinRect.Right + ScalePx(6f, scaleX);
            DrawTextFitLeft(
                sb, font, $"Zen: {_zenText}",
                new Rectangle(zenTextX, pZen.Y, Math.Max(20, pZen.Right - zenTextX - ScalePx(4f, scaleX)), pZen.Height),
                0.42f * style.FontScale, Theme.TabActiveText * Alpha, shadow: false);

            Rectangle pSkill = ToPhys(layout.SkillButtonRect, scaleX, scaleY);
            bool skillPressed = _pressedTarget == HitTarget.SkillButton;
            MobileHudTheme.DrawRoundedPanel(
                sb, gd, pixel, pSkill, style.ElementRadius, style.ThinBorder,
                (skillPressed ? Theme.BgLightest : Theme.TabInactiveBg) * Alpha, Theme.BorderInner * Alpha);
            DrawTextFitCenter(sb, font, "KỸ NĂNG", pSkill, 0.40f * style.FontScale, Theme.TabActiveText * Alpha, padX: ScalePx(4f, scaleX), shadow: false);

            // Right panel: compact top-left CHÍNH / MỞ RỘNG tabs
            DrawTabButton(gd, sb, pixel, font, ToPhys(layout.BagTabMainRect, scaleX, scaleY), "CHÍNH", _activeBagTab == InventoryPageTab.Main, _pressedTarget == HitTarget.BagTabMain, 0.36f * style.FontScale, in style);
            DrawTabButton(gd, sb, pixel, font, ToPhys(layout.BagTabExtendedRect, scaleX, scaleY), "MỞ RỘNG", _activeBagTab == InventoryPageTab.Extended, _pressedTarget == HitTarget.BagTabExtended, 0.36f * style.FontScale, in style);

            Rectangle gridRect = layout.BagGridRect;
            int cellW = layout.BagCellW;
            int cellH = layout.BagCellH;
            int stepX = layout.BagStepX;
            int stepY = layout.BagStepY;

            // 8x8 stepped grid: flat rounded #060606 cells with crisp 1px #161616 border
            int slotR = Math.Min(style.ElementRadius, 4);
            for (int r = 0; r < InventoryControl.Rows; r++)
            {
                for (int c = 0; c < InventoryControl.Columns; c++)
                {
                    var cellRect = ToPhys(new Rectangle(gridRect.X + c * stepX, gridRect.Y + r * stepY, cellW, cellH), scaleX, scaleY);
                    MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, cellRect, slotR, style.ThinBorder, Theme.SlotEmptyBg * Alpha, Theme.SlotEmptyBorder * Alpha);
                }
            }

            // Draw items in the active 8x8 page with teal #1E2E2E background covering exact multi-slot footprint
            _jewelShineScratch.Clear();
            for (int i = 0; i < _bagItems.Count; i++)
            {
                var item = _bagItems[i];
                Rectangle itemRect = ComputeBagItemPhysRect(item, gridRect, cellW, cellH, stepX, stepY, scaleX, scaleY);

                MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, itemRect, slotR, style.ThinBorder, Theme.SlotFilledBg * Alpha, Theme.BorderInner * (0.65f * Alpha));

                Rectangle iconRect = ComputeSlotIconRect(itemRect);
                Texture2D? itemTex = inv?.TryGetCachedItemTextureForUi(item, iconRect.Width, iconRect.Height, _lastGameTime);
                if (itemTex != null && !itemTex.IsDisposed)
                {
                    Rectangle fittedRect = ComputeFittedRect(itemTex.Width, itemTex.Height, iconRect);
                    sb.Draw(itemTex, fittedRect, Color.White * Alpha);
                    if (JewelShineOverlay.ShouldShine(item))
                    {
                        _jewelShineScratch.Add((item, fittedRect));
                    }
                }
                else
                {
                    ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, iconRect, item, Theme.SlotFilledBg, Theme.TextMuted);
                }

                if (item.Definition.BaseDurability == 0 && item.Definition.MagicDurability == 0 && item.Durability > 1)
                {
                    ItemGridRenderHelper.DrawItemStackCount(sb, font, itemRect, item.Durability, Theme.TextPrimary, Alpha);
                }

                if (item.Details.Level > 0)
                {
                    ItemGridRenderHelper.DrawItemLevelBadge(
                        sb, pixel, font, itemRect, item.Details.Level,
                        InventoryControl.GetLevelBadgeColor,
                        new Color(0, 0, 0, 185));
                }
            }

            if (_jewelShineScratch.Count > 0)
            {
                JewelShineOverlay.DrawBatch(sb, _jewelShineScratch, _lastGameTime, Alpha, UiScaler.GetNativeUiTransform(GraphicsManager.Instance?.GraphicsDevice));
            }

            // Dim locked rows on MỞ RỘNG tab based on InventoryExpansionState
            if (_activeBagTab == InventoryPageTab.Extended)
            {
                int unlockedRows = Math.Clamp(_lastExpansionState * 4, 0, InventoryControl.Rows);
                if (unlockedRows < InventoryControl.Rows)
                {
                    int lockY = gridRect.Y + unlockedRows * stepY;
                    var lockRect = ToPhys(new Rectangle(gridRect.X, lockY, gridRect.Width, gridRect.Bottom - lockY), scaleX, scaleY);
                    MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, lockRect, slotR, style.ThinBorder, LockedOverlayColor * Alpha, Theme.Divider * (0.6f * Alpha));
                    DrawTextFitCenter(sb, font, "Chưa mở khóa", lockRect, 0.48f * style.FontScale, Theme.TextMuted * Alpha, padX: ScalePx(8f, scaleX), shadow: true);
                }
            }

            // Show transient feedback only when an action succeeded/errored (e.g., "Túi đồ đã đầy.")
            if (!string.IsNullOrEmpty(_statusMessage))
            {
                Color c = _statusIsError ? StatusErrColor : StatusOkColor;
                DrawTextFitCenter(sb, font, _statusMessage, ToPhys(layout.BagStatusRect, scaleX, scaleY), 0.42f * style.FontScale, c * Alpha, padX: ScalePx(4f, scaleX), shadow: true);
            }
        }

        private void DrawEquipSlot(
            GraphicsDevice gd,
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont font,
            Rectangle rect,
            byte slotId,
            string label,
            InventoryControl? inv,
            in FrameStyle style)
        {
            bool hasItem = _equippedItems.TryGetValue(slotId, out var item) && item != null;

            Color bgColor = hasItem ? Theme.SlotFilledBg : Theme.SlotEmptyBg;
            Color borderColor = hasItem ? Theme.TabActiveBg : Theme.BorderInner;
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, rect, Math.Min(style.ElementRadius, 5), style.ThinBorder, bgColor * Alpha, borderColor * Alpha);

            // Standard MU carved-stone silver equipment slot icon cropped to its opaque bounds and fit-centered
            if (_equipSlotTextures.TryGetValue(slotId, out var iconTex) && iconTex != null && !iconTex.IsDisposed)
            {
                int bgPad = Math.Max(3, Math.Min(rect.Width, rect.Height) / 12);
                var bgIconRect = new Rectangle(
                    rect.X + bgPad,
                    rect.Y + bgPad,
                    Math.Max(4, rect.Width - bgPad * 2),
                    Math.Max(4, rect.Height - bgPad * 2));
                Rectangle? src = _equipSlotSourceRects.TryGetValue(slotId, out var trimmed) ? trimmed : null;
                DrawTextureFitCentered(sb, iconTex, src, bgIconRect, Color.White * (hasItem ? 0.40f * Alpha : 0.92f * Alpha));
            }
            else if (!hasItem)
            {
                DrawTextFitCenter(sb, font, label, rect, 0.34f * style.FontScale, Theme.TextMuted * (0.65f * Alpha), padX: 2, shadow: false);
            }

            if (hasItem && item != null)
            {
                Rectangle itemRect = ComputeSlotIconRect(rect);
                Texture2D? tex = inv?.TryGetCachedItemTextureForUi(item, itemRect.Width, itemRect.Height, _lastGameTime);
                if (tex != null && !tex.IsDisposed)
                {
                    DrawTextureFitCentered(sb, tex, null, itemRect, Color.White * Alpha);
                }
                else
                {
                    ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, itemRect, item, Theme.SlotFilledBg, Theme.TextMuted);
                }

                if (item.Details.Level > 0)
                {
                    ItemGridRenderHelper.DrawItemLevelBadge(
                        sb, pixel, font, rect, item.Details.Level,
                        InventoryControl.GetLevelBadgeColor,
                        new Color(0, 0, 0, 185));
                }
            }
        }

        private static Rectangle ComputeBagItemPhysRect(
            InventoryItem item,
            Rectangle gridRect,
            int cellW,
            int cellH,
            int stepX,
            int stepY,
            float scaleX,
            float scaleY)
        {
            int iw = Math.Max(1, item.Definition.Width);
            int ih = Math.Max(1, item.Definition.Height);
            return ToPhys(new Rectangle(
                gridRect.X + item.GridPosition.X * stepX,
                gridRect.Y + item.GridPosition.Y * stepY,
                (iw - 1) * stepX + cellW,
                (ih - 1) * stepY + cellH), scaleX, scaleY);
        }

        private static Rectangle ComputeSlotIconRect(Rectangle slotRect)
        {
            int pad = Math.Max(2, Math.Min(slotRect.Width, slotRect.Height) / 14);
            return new Rectangle(
                slotRect.X + pad,
                slotRect.Y + pad,
                Math.Max(4, slotRect.Width - pad * 2),
                Math.Max(4, slotRect.Height - pad * 2));
        }

        private static Rectangle ComputeFittedRect(int srcW, int srcH, Rectangle destBounds)
        {
            if (srcW <= 0 || srcH <= 0 || destBounds.Width <= 0 || destBounds.Height <= 0)
                return destBounds;

            float fit = MathF.Min((float)destBounds.Width / srcW, (float)destBounds.Height / srcH);
            int dw = Math.Max(1, (int)MathF.Round(srcW * fit));
            int dh = Math.Max(1, (int)MathF.Round(srcH * fit));
            return new Rectangle(
                destBounds.X + (destBounds.Width - dw) / 2,
                destBounds.Y + (destBounds.Height - dh) / 2,
                dw,
                dh);
        }

        private static void DrawTextureFitCentered(SpriteBatch sb, Texture2D tex, Rectangle? sourceRect, Rectangle destBounds, Color tint)
        {
            int sw = sourceRect?.Width ?? tex.Width;
            int sh = sourceRect?.Height ?? tex.Height;
            if (sw <= 0 || sh <= 0 || destBounds.Width <= 0 || destBounds.Height <= 0)
                return;

            Rectangle fitted = ComputeFittedRect(sw, sh, destBounds);
            sb.Draw(tex, fitted, sourceRect, tint);
        }

        private static Rectangle GetCardContentRect(Rectangle card, float scaleY)
        {
            int headerH = Math.Clamp((int)MathF.Round(card.Height * 0.14f), 22, 64);
            headerH = Math.Min(headerH, Math.Max(18, card.Height / 3));
            int padX = Math.Clamp((int)MathF.Round(card.Width * 0.045f), 8, 28);
            int padY = ScalePx(8f, scaleY);
            return new Rectangle(
                card.X + padX,
                card.Y + headerH + padY,
                Math.Max(20, card.Width - padX * 2),
                Math.Max(20, card.Height - headerH - padY * 2));
        }

        private void DrawCardTitle(SpriteBatch sb, SpriteFont font, Rectangle card, string title, string? rightBadge, in FrameStyle style)
        {
            int headerH = Math.Clamp((int)MathF.Round(card.Height * 0.14f), 22, 64);
            headerH = Math.Min(headerH, Math.Max(18, card.Height / 3));
            int padX = Math.Clamp((int)MathF.Round(card.Width * 0.045f), 8, 28);

            DrawTextFitLeft(
                sb, font, title,
                new Rectangle(card.X + padX, card.Y + 1, Math.Max(20, card.Width - padX * 2), headerH),
                0.52f * style.FontScale, Theme.TextGold * Alpha, shadow: true);

            if (!string.IsNullOrEmpty(rightBadge))
            {
                DrawTextFitRight(
                    sb, font, rightBadge,
                    new Rectangle(card.X + padX, card.Y + 1, Math.Max(20, card.Width - padX * 2), headerH),
                    0.48f * style.FontScale, Theme.TextPoints * Alpha, shadow: true);
            }
        }

        private void DrawBarStatRow(
            GraphicsDevice gd,
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont font,
            Rectangle rect,
            string label,
            string valueText,
            float ratio,
            Color track,
            Color fillTop,
            Color fillBottom,
            float scaleX,
            float scaleY,
            in FrameStyle style)
        {
            int labelW = Math.Clamp((int)MathF.Round(rect.Width * 0.24f), ScalePx(36f, scaleX), ScalePx(56f, scaleX));
            DrawTextFitLeft(sb, font, label, new Rectangle(rect.X, rect.Y, labelW, rect.Height), 0.50f * style.FontScale, Theme.TextPrimary * Alpha, shadow: true);

            int padY = ScalePx(2f, scaleY);
            int barX = rect.X + labelW + ScalePx(4f, scaleX);
            var barRect = new Rectangle(barX, rect.Y + padY, Math.Max(20, rect.Right - barX), Math.Max(12, rect.Height - padY * 2));
            int t = style.ThinBorder;
            int barR = Math.Min(style.ElementRadius, barRect.Height / 2);

            MobileHudTheme.DrawRoundedRect(sb, gd, pixel, barRect, barR, track * Alpha);

            var inner = new Rectangle(barRect.X + t, barRect.Y + t, Math.Max(1, barRect.Width - t * 2), Math.Max(1, barRect.Height - t * 2));
            int fillW = (int)MathF.Round(inner.Width * MathHelper.Clamp(ratio, 0f, 1f));
            if (fillW > 0)
            {
                int innerR = Math.Clamp(barR - t, 0, Math.Min(fillW, inner.Height) / 2);
                int topH = Math.Max(1, inner.Height / 2);
                MobileHudTheme.DrawRoundedRect(sb, gd, pixel, new Rectangle(inner.X, inner.Y, fillW, topH), innerR, fillTop * Alpha, roundTop: true, roundBottom: false);
                if (inner.Height - topH > 0)
                {
                    MobileHudTheme.DrawRoundedRect(sb, gd, pixel, new Rectangle(inner.X, inner.Y + topH, fillW, inner.Height - topH), innerR, fillBottom * Alpha, roundTop: false, roundBottom: true);
                }
            }

            MobileHudTheme.DrawRoundedRectBorder(sb, gd, pixel, barRect, barR, t, Theme.BorderOuter * Alpha);
            DrawTextFitCenter(sb, font, valueText, inner, 0.48f * style.FontScale, Theme.TextPrimary * Alpha, padX: ScalePx(4f, scaleX), shadow: true);
        }

        private void DrawKeyValueRow(
            GraphicsDevice gd,
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont font,
            Rectangle rect,
            string label,
            string valueText,
            Color valueColor,
            float scaleX,
            in FrameStyle style)
        {
            MobileHudTheme.DrawRoundedPanel(
                sb, gd, pixel, rect, style.ElementRadius, style.ThinBorder,
                Theme.BgDarkest * (0.62f * Alpha), Theme.Divider * (0.55f * Alpha));

            int padX = ScalePx(8f, scaleX);
            int gap = ScalePx(4f, scaleX);
            int innerW = Math.Max(20, rect.Width - padX * 2);
            int labelW = (int)MathF.Round(innerW * 0.56f);
            int valW = Math.Max(20, innerW - labelW - gap);

            DrawTextFitLeft(sb, font, label, new Rectangle(rect.X + padX, rect.Y, labelW, rect.Height), 0.49f * style.FontScale, Theme.TextMuted * Alpha, shadow: true);
            DrawTextFitRight(sb, font, valueText, new Rectangle(rect.X + padX + labelW + gap, rect.Y, valW, rect.Height), 0.52f * style.FontScale, valueColor * Alpha, shadow: true);
        }

        private static void DrawTextFitLeft(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, float baseScale, Color color, bool shadow)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 4 || rect.Height <= 4)
                return;

            float scale = FitScale(font, text, rect.Width, rect.Height, baseScale, out Vector2 size);
            Vector2 pos = new(MathF.Round(rect.X), MathF.Round(rect.Y + (rect.Height - size.Y) * 0.5f));
            if (shadow)
                sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawTextFitRight(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, float baseScale, Color color, bool shadow)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 4 || rect.Height <= 4)
                return;

            float scale = FitScale(font, text, rect.Width, rect.Height, baseScale, out Vector2 size);
            Vector2 pos = new(MathF.Round(rect.Right - size.X), MathF.Round(rect.Y + (rect.Height - size.Y) * 0.5f));
            if (shadow)
                sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawTextFitCenter(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, float baseScale, Color color, int padX, bool shadow)
        {
            int availW = Math.Max(4, rect.Width - padX * 2);
            if (string.IsNullOrEmpty(text) || availW <= 4 || rect.Height <= 4)
                return;

            float scale = FitScale(font, text, availW, rect.Height, baseScale, out Vector2 size);
            Vector2 pos = new(
                MathF.Round(rect.X + (rect.Width - size.X) * 0.5f),
                MathF.Round(rect.Y + (rect.Height - size.Y) * 0.5f));
            if (shadow)
                sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.88f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static float FitScale(SpriteFont font, string text, float maxW, float maxH, float baseScale, out Vector2 size)
        {
            float scale = baseScale;
            size = font.MeasureString(text) * scale;
            if (size.X > maxW && size.X > 0.001f)
            {
                scale *= maxW / size.X;
                size = font.MeasureString(text) * scale;
            }
            float hLimit = MathF.Max(8f, maxH - 2f);
            if (size.Y > hLimit && size.Y > 0.001f)
            {
                scale *= hLimit / size.Y;
                size = font.MeasureString(text) * scale;
            }
            return scale;
        }

        public override void Dispose()
        {
            if (_subscribedState != null)
            {
                _subscribedState.InventoryChanged -= OnInventoryChangedFromState;
                _subscribedState.EquipmentChanged -= OnStatsSourceChangedFromState;
                _subscribedState.AttackSpeedsChanged -= OnStatsSourceChangedFromState;
                _subscribedState = null;
            }
            _statKeypad.Dispose();
            DisposeRoundedTextures();
            _equipSlotTextures.Clear();
            _equipSlotSourceRects.Clear();
            _charPreviewTarget?.Dispose();
            _charPreviewTarget = null;
            _has3DPreview = false;
            _staticSurface?.Dispose();
            _staticSurface = null;
            _portraitTexture = null;
            _portraitDevice = null;
            base.Dispose();
        }
    }
}
