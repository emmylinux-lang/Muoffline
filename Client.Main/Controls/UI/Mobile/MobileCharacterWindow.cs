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
            // 5 background depth levels + warm gold accent (#D4AF55)
            public static readonly Color BgDarkest = new(8, 10, 14, 248);
            public static readonly Color BgDark = new(16, 20, 28, 246);
            public static readonly Color BgMid = new(24, 30, 42, 242);
            public static readonly Color BgLight = new(34, 42, 56, 240);
            public static readonly Color BgLightest = new(48, 58, 76, 242);

            public static readonly Color BackdropDim = new(0, 0, 0, 148);
            public static readonly Color BorderOuter = new(5, 6, 8, 255);
            public static readonly Color BorderInner = new(70, 82, 102, 195);
            public static readonly Color Divider = new(56, 66, 84, 175);

            public static readonly Color Accent = new(212, 175, 85);       // #D4AF55
            public static readonly Color AccentDim = new(140, 115, 55);
            public static readonly Color AccentFill = new(54, 44, 22, 245);

            public static readonly Color TextPrimary = new(245, 242, 234);
            public static readonly Color TextMuted = new(168, 176, 192);
            public static readonly Color TextGold = new(255, 222, 138);
            public static readonly Color TextValue = new(232, 238, 248);
            public static readonly Color TextBonus = new(104, 182, 255);
            public static readonly Color TextPoints = new(255, 178, 62);

            public static readonly Color HpTrack = new(34, 12, 14, 235);
            public static readonly Color HpFillTop = new(224, 62, 62);
            public static readonly Color HpFillBottom = new(146, 26, 26);

            public static readonly Color MpTrack = new(10, 22, 40, 235);
            public static readonly Color MpFillTop = new(48, 144, 255);
            public static readonly Color MpFillBottom = new(22, 78, 172);

            public static readonly Color SdTrack = new(38, 30, 10, 235);
            public static readonly Color SdFillTop = new(238, 192, 62);
            public static readonly Color SdFillBottom = new(156, 114, 24);

            public static readonly Color AgTrack = new(28, 12, 44, 235);
            public static readonly Color AgFillTop = new(170, 82, 255);
            public static readonly Color AgFillBottom = new(96, 34, 172);

            public static readonly Color ExpTrack = new(18, 22, 30, 240);
            public static readonly Color ExpFill = new(212, 175, 85);

            public static readonly Color PlusFill = new(34, 108, 56, 245);
            public static readonly Color PlusFillPressed = new(56, 152, 82, 255);
            public static readonly Color PlusBorder = new(118, 224, 138, 235);

            public static readonly Color CloseFill = new(106, 30, 34, 240);
            public static readonly Color CloseFillPressed = new(156, 44, 48, 255);
            public static readonly Color CloseBorder = new(220, 108, 108, 235);
        }

        private const int StatCount = 5;
        private const float WidthRatio = 0.76f;
        private const float HeightRatio = 0.92f;
        private const float RepeatInitialDelay = 0.40f;
        private const float RepeatInterval = 0.08f;

        private static readonly string[] StatNames =
        {
            "Sức mạnh",
            "Nhanh nhẹn",
            "Thể lực",
            "Năng lượng",
            "Mệnh lệnh"
        };

        private static readonly string[] StatShortCodes =
        {
            "STR", "AGI", "VIT", "ENE", "CMD"
        };

        // Left column: 6 slots (nón, áo, quần, găng, giày, cánh)
        private static readonly byte[] LeftEquipSlotIds = { 2, 3, 4, 5, 6, 7 };
        private static readonly string[] LeftEquipSlotLabels = { "NÓN", "ÁO", "QUẦN", "GĂNG", "GIÀY", "CÁNH" };

        // Right column: 6 slots (pet, vũ khí, khiên, dây chuyền, 2 nhẫn)
        private static readonly byte[] RightEquipSlotIds = { 8, 0, 1, 9, 10, 11 };
        private static readonly string[] RightEquipSlotLabels = { "PET", "VŨ KHÍ", "KHIÊN", "DÂY", "NHẪN", "NHẪN" };

        private static readonly Color SlotBgColor = new(12, 15, 20, 236);
        private static readonly Color SlotBorderColor = new(52, 62, 78, 195);
        private static readonly Color LockedOverlayColor = new(6, 8, 12, 185);
        private static readonly Color DangerColor = new(220, 80, 80);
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
            StatPlus4 = 14
        }

        private struct WindowLayout
        {
            public Rectangle Window;
            public Rectangle Header;
            public Rectangle Body;

            public Rectangle TabCharacterRect;
            public Rectangle TabStatsRect;
            public Rectangle PointsBadgeRect;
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

            // Tab NHÂN VẬT (left: 6 equip | 3D model | 6 equip, right: CHÍNH/MỞ RỘNG + 8x8 bag)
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
            public int EquipColLeftX;
            public int EquipColRightX;
            public int EquipSlotStartY;
            public int EquipSlotW;
            public int EquipSlotH;
            public int EquipSlotGapY;

            public Rectangle GetPlusRect(int index) => index switch
            {
                0 => PlusBtn0,
                1 => PlusBtn1,
                2 => PlusBtn2,
                3 => PlusBtn3,
                _ => PlusBtn4
            };

            public Rectangle GetEquipSlotRect(bool isRightCol, int rowIndex)
                => new(
                    isRightCol ? EquipColRightX : EquipColLeftX,
                    EquipSlotStartY + rowIndex * (EquipSlotH + EquipSlotGapY),
                    EquipSlotW,
                    EquipSlotH);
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

        private Texture2D? _portraitTexture;
        private GraphicsDevice? _portraitDevice;
        private CharacterClassNumber _lastPortraitClass;
        private bool _hasPortrait;

        // 3D live hero preview surface
        private RenderTarget2D? _charPreviewTarget;
        private Point _charPreviewSize;
        private float _previewYawOffset = 0.25f;
        private bool _draggingModel;
        private float _lastDragX;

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

        private int? _activeTouchId;
        private HitTarget _pressedTarget = HitTarget.None;
        private bool _prevMouseLeftDown;
        private double _holdTimer;
        private double _repeatAccum;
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
        private bool _isDarkLordFamily;

        private string _nameText = string.Empty;
        private string _levelSubtitleText = string.Empty;
        private string _classText = string.Empty;
        private string _levelOnlyText = string.Empty;
        private string _pointsText = "Điểm: 0";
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
            int w = (int)MathF.Round(virtualSize.X * WidthRatio);
            int h = (int)MathF.Round(virtualSize.Y * HeightRatio);
            w = Math.Clamp(w, Math.Min(420, virtualSize.X), virtualSize.X);
            h = Math.Clamp(h, Math.Min(280, virtualSize.Y), virtualSize.Y);
            int x = (virtualSize.X - w) / 2;
            int y = (virtualSize.Y - h) / 2;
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
            _prevMouseLeftDown = Mouse.GetState().LeftButton == ButtonState.Pressed;
            _holdTimer = 0;
            _repeatAccum = 0;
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

            Visible = false;
            _activeTouchId = null;
            _pressedTarget = HitTarget.None;
            _draggingModel = false;
            _holdTimer = 0;
            _repeatAccum = 0;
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
            }

            _subscribedState = _characterState;
            if (_subscribedState != null)
            {
                _subscribedState.InventoryChanged += OnInventoryChangedFromState;
            }
        }

        private void OnInventoryChangedFromState()
        {
            MuGame.ScheduleOnMainThread(() => _inventoryDirty = true);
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

            float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);
            int padX = Math.Clamp((int)MathF.Round(win.Width * 0.018f), 8, 18);
            int padY = Math.Clamp((int)MathF.Round(win.Height * 0.020f), 6, 14);
            int headerH = Math.Clamp((int)MathF.Round(win.Height * 0.125f), 42, 66);

            layout.Header = new Rectangle(win.X + 2, win.Y + 2, Math.Max(10, win.Width - 4), headerH);
            int bodyTop = layout.Header.Bottom + 2;
            int bodyH = Math.Max(40, win.Bottom - bodyTop - padY);
            layout.Body = new Rectangle(win.X + padX, bodyTop + Math.Max(4, padY / 2), Math.Max(40, win.Width - padX * 2), bodyH - Math.Max(4, padY / 2));

            // Header controls: close button on far right, points badge next to it, 2 tabs centered-right
            int closeH = Math.Clamp(headerH - 14, 28, 44);
            int closeW = Math.Clamp((int)MathF.Round(closeH * y2x), 28, 52);
            layout.CloseRect = new Rectangle(
                win.Right - padX - closeW,
                layout.Header.Y + (headerH - closeH) / 2,
                closeW,
                closeH);

            int badgeGap = Math.Max(6, (int)MathF.Round(8 * y2x));
            int badgeH = closeH;
            int badgeW = Math.Clamp((int)MathF.Round(win.Width * 0.145f), 82, 138);
            layout.PointsBadgeRect = new Rectangle(
                layout.CloseRect.X - badgeGap - badgeW,
                layout.Header.Y + (headerH - badgeH) / 2,
                badgeW,
                badgeH);

            // Tabs placed cleanly in center area between name block and points badge
            int tabH = closeH;
            int tabGap = Math.Max(4, (int)MathF.Round(6 * y2x));
            int tabW = Math.Clamp((int)MathF.Round(win.Width * 0.165f), 86, 156);
            int totalTabsW = tabW * 2 + tabGap;
            int minTabsLeft = win.X + padX + Math.Clamp((int)MathF.Round(win.Width * 0.25f), 110, 210);
            int maxTabsRight = layout.PointsBadgeRect.X - badgeGap;
            int availableTabsW = maxTabsRight - minTabsLeft;
            if (availableTabsW < totalTabsW && availableTabsW > 100)
            {
                tabW = Math.Max(50, (availableTabsW - tabGap) / 2);
                totalTabsW = tabW * 2 + tabGap;
            }
            int tabsStartX = minTabsLeft + Math.Max(0, (availableTabsW - totalTabsW) / 2);
            int tabsY = layout.Header.Y + (headerH - tabH) / 2;
            layout.TabCharacterRect = new Rectangle(tabsStartX, tabsY, tabW, tabH);
            layout.TabStatsRect = new Rectangle(tabsStartX + tabW + tabGap, tabsY, tabW, tabH);

            // Tab CHỈ SỐ: 3 columns
            int colGap = Math.Clamp((int)MathF.Round(layout.Body.Width * 0.015f), 6, 14);
            int colW = Math.Max(60, (layout.Body.Width - colGap * 2) / 3);
            int col1X = layout.Body.X;
            int col2X = col1X + colW + colGap;
            int col3X = col2X + colW + colGap;
            int col3W = Math.Max(60, layout.Body.Right - col3X);
            int cardGap = Math.Clamp((int)MathF.Round(layout.Body.Height * 0.025f), 6, 12);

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

            // Stat + button hitboxes inside Col1Attributes
            int cardPadX = Math.Clamp((int)MathF.Round(colW * 0.045f), 6, 14);
            int cardHeaderH = Math.Clamp((int)MathF.Round(layout.Col1Attributes.Height * 0.14f), 22, 34);
            int visibleStatCount = isDarkLordFamily ? StatCount : StatCount - 1;
            int rowsTop = layout.Col1Attributes.Y + cardHeaderH + 4;
            int rowsH = Math.Max(40, layout.Col1Attributes.Bottom - rowsTop - 6);
            int rowGap = 4;
            int rowH = Math.Max(18, (rowsH - rowGap * (visibleStatCount - 1)) / visibleStatCount);
            int plusH = Math.Clamp(rowH - 6, 20, 36);
            int plusW = Math.Clamp((int)MathF.Round(plusH * y2x), 20, 44);
            int plusX = layout.Col1Attributes.Right - cardPadX - plusW;

            for (int i = 0; i < StatCount; i++)
            {
                int rowY = rowsTop + i * (rowH + rowGap);
                var rect = new Rectangle(plusX, rowY + (rowH - plusH) / 2, plusW, plusH);
                switch (i)
                {
                    case 0: layout.PlusBtn0 = rect; break;
                    case 1: layout.PlusBtn1 = rect; break;
                    case 2: layout.PlusBtn2 = rect; break;
                    case 3: layout.PlusBtn3 = rect; break;
                    case 4: layout.PlusBtn4 = rect; break;
                }
            }

            // Tab NHÂN VẬT: 2 panels (left: 6 equip | 3D model | 6 equip, right: CHÍNH/MỞ RỘNG + 8x8 bag)
            int leftW = Math.Clamp((int)MathF.Round(layout.Body.Width * 0.495f), 220, Math.Max(220, layout.Body.Width - 220));
            layout.OverviewLeft = new Rectangle(layout.Body.X, layout.Body.Y, leftW, layout.Body.Height);
            layout.OverviewRight = new Rectangle(
                layout.OverviewLeft.Right + colGap,
                layout.Body.Y,
                Math.Max(180, layout.Body.Right - (layout.OverviewLeft.Right + colGap)),
                layout.Body.Height);

            // Left panel content: 6 equip slots on left | 3D character preview center | 6 equip slots on right
            Rectangle leftContent = GetCardContentRect(layout.OverviewLeft);
            int bottomRowH = Math.Clamp((int)MathF.Round(leftContent.Height * 0.085f), 26, 36);
            int bottomGap = 6;
            int equipAreaH = Math.Max(140, leftContent.Height - bottomRowH - bottomGap);
            int slotGapY = Math.Clamp((int)MathF.Round(equipAreaH * 0.014f), 3, 7);
            int slotH = Math.Max(24, (equipAreaH - slotGapY * 5) / 6);
            int slotW = Math.Clamp((int)MathF.Round(slotH * y2x), 30, Math.Max(30, leftContent.Width / 4));
            int totalSlotsH = slotH * 6 + slotGapY * 5;
            int slotStartY = leftContent.Y + Math.Max(0, (equipAreaH - totalSlotsH) / 2);

            layout.EquipColLeftX = leftContent.X;
            layout.EquipColRightX = leftContent.Right - slotW;
            layout.EquipSlotStartY = slotStartY;
            layout.EquipSlotW = slotW;
            layout.EquipSlotH = slotH;
            layout.EquipSlotGapY = slotGapY;

            int modelGapX = Math.Clamp((int)MathF.Round(leftContent.Width * 0.02f), 4, 10);
            int modelX = layout.EquipColLeftX + slotW + modelGapX;
            int modelW = Math.Max(60, layout.EquipColRightX - modelGapX - modelX);
            layout.ModelPreviewRect = new Rectangle(modelX, leftContent.Y, modelW, equipAreaH);

            int bottomY = leftContent.Bottom - bottomRowH;
            int skillBtnW = Math.Clamp((int)MathF.Round(leftContent.Width * 0.34f), 74, 128);
            layout.SkillButtonRect = new Rectangle(leftContent.Right - skillBtnW, bottomY, skillBtnW, bottomRowH);
            layout.ZenBarRect = new Rectangle(
                leftContent.X,
                bottomY,
                Math.Max(60, layout.SkillButtonRect.X - leftContent.X - 8),
                bottomRowH);

            // Right panel content: CHÍNH / MỞ RỘNG tabs + 8x8 inventory grid + status line
            Rectangle rightContent = GetCardContentRect(layout.OverviewRight);
            int subTabH = Math.Clamp((int)MathF.Round(rightContent.Height * 0.082f), 26, 36);
            int subTabGap = Math.Max(4, (int)MathF.Round(6 * y2x));
            int subTabW = Math.Max(60, (rightContent.Width - subTabGap) / 2);
            layout.BagTabMainRect = new Rectangle(rightContent.X, rightContent.Y, subTabW, subTabH);
            layout.BagTabExtendedRect = new Rectangle(rightContent.X + subTabW + subTabGap, rightContent.Y, rightContent.Width - subTabW - subTabGap, subTabH);

            int statusH = Math.Clamp((int)MathF.Round(rightContent.Height * 0.062f), 20, 28);
            int gridTop = layout.BagTabMainRect.Bottom + 6;
            int gridAvailH = Math.Max(80, rightContent.Bottom - statusH - 4 - gridTop);
            int gridAvailW = rightContent.Width;

            int maxCellHByHeight = gridAvailH / InventoryControl.Rows;
            int maxCellHByWidth = (int)MathF.Floor((gridAvailW / (float)InventoryControl.Columns) / y2x);
            int cellH = Math.Max(16, Math.Min(maxCellHByHeight, maxCellHByWidth));
            int cellW = Math.Max(16, (int)MathF.Round(cellH * y2x));
            while (cellW * InventoryControl.Columns > gridAvailW && cellW > 12)
            {
                cellW--;
            }

            int gridTotalW = cellW * InventoryControl.Columns;
            int gridTotalH = cellH * InventoryControl.Rows;
            int gridX = rightContent.X + (gridAvailW - gridTotalW) / 2;
            int gridY = gridTop + (gridAvailH - gridTotalH) / 2;

            layout.BagCellW = cellW;
            layout.BagCellH = cellH;
            layout.BagGridRect = new Rectangle(gridX, gridY, gridTotalW, gridTotalH);
            layout.BagStatusRect = new Rectangle(rightContent.X, rightContent.Bottom - statusH, rightContent.Width, statusH);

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

        private void HandlePointerInput(GameTime gameTime)
        {
            if (TextFieldControl.ShouldBlockGameTouch)
            {
                _activeTouchId = null;
                _pressedTarget = HitTarget.None;
                _draggingModel = false;
                _prevMouseLeftDown = false;
                _holdTimer = 0;
                _repeatAccum = 0;
                return;
            }

            WindowLayout layout = ComputeLayout(DisplayRectangle, _isDarkLordFamily);
            bool hasPoints = _lastPoints > 0;
            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            MouseState mouse = Mouse.GetState();
            bool mouseLeft = mouse.LeftButton == ButtonState.Pressed;

            double dt = gameTime.ElapsedGameTime.TotalSeconds;
            bool held = false;
            HitTarget firedTarget = HitTarget.None;
            Vector2 firedPos = Vector2.Zero;

            if (touches.Count > 0)
            {
                for (int i = 0; i < touches.Count; i++)
                {
                    TouchLocation touch = touches[i];
                    if (touch.State != TouchLocationState.Pressed && touch.State != TouchLocationState.Moved)
                        continue;

                    Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);
                    HitTarget target = HitTest(vPos, in layout, hasPoints);

                    if (_activeTouchId == touch.Id)
                    {
                        if (_draggingModel)
                        {
                            float dx = vPos.X - _lastDragX;
                            _lastDragX = vPos.X;
                            _previewYawOffset -= dx * 0.015f;
                            held = true;
                        }
                        else if (target == _pressedTarget && target != HitTarget.None)
                        {
                            held = true;
                        }
                        break;
                    }

                    if (!_activeTouchId.HasValue && touch.State == TouchLocationState.Pressed)
                    {
                        _activeTouchId = touch.Id;
                        _pressedTarget = target;
                        held = target != HitTarget.None;
                        firedTarget = target;
                        firedPos = vPos;
                        _holdTimer = 0;
                        _repeatAccum = 0;
                        if (target == HitTarget.ModelPreview)
                        {
                            _draggingModel = true;
                            _lastDragX = vPos.X;
                        }
                        else if (target == HitTarget.None && _activeTab == CharacterTab.Character)
                        {
                            TryHandleItemTap(vPos, in layout);
                        }
                        break;
                    }
                }

                if (!held)
                {
                    _activeTouchId = null;
                    _pressedTarget = HitTarget.None;
                    _draggingModel = false;
                    _holdTimer = 0;
                    _repeatAccum = 0;
                }

                _prevMouseLeftDown = false;
            }
            else
            {
                if (_activeTouchId.HasValue)
                    _activeTouchId = null;

                if (mouseLeft)
                {
                    Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                    HitTarget target = HitTest(vPos, in layout, hasPoints);

                    if (!_prevMouseLeftDown)
                    {
                        _pressedTarget = target;
                        held = target != HitTarget.None;
                        firedTarget = target;
                        firedPos = vPos;
                        _holdTimer = 0;
                        _repeatAccum = 0;
                        if (target == HitTarget.ModelPreview)
                        {
                            _draggingModel = true;
                            _lastDragX = vPos.X;
                        }
                        else if (target == HitTarget.None && _activeTab == CharacterTab.Character)
                        {
                            TryHandleItemTap(vPos, in layout);
                        }
                    }
                    else if (_draggingModel)
                    {
                        float dx = vPos.X - _lastDragX;
                        _lastDragX = vPos.X;
                        _previewYawOffset -= dx * 0.015f;
                        held = true;
                    }
                    else if (_pressedTarget != HitTarget.None && target == _pressedTarget)
                    {
                        held = true;
                    }
                }
                else
                {
                    _pressedTarget = HitTarget.None;
                    _draggingModel = false;
                    _holdTimer = 0;
                    _repeatAccum = 0;
                }

                _prevMouseLeftDown = mouseLeft;
            }

            if (firedTarget != HitTarget.None && firedTarget != HitTarget.ModelPreview)
            {
                ExecuteTarget(firedTarget);
            }
            else if (held && IsStatPlusTarget(_pressedTarget) && hasPoints)
            {
                _holdTimer += dt;
                if (_holdTimer >= RepeatInitialDelay)
                {
                    _repeatAccum += dt;
                    while (_repeatAccum >= RepeatInterval && _lastPoints > 0)
                    {
                        _repeatAccum -= RepeatInterval;
                        ExecuteTarget(_pressedTarget);
                        SyncFromState();
                    }
                }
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

            // Check 8x8 inventory grid -> tap item to equip
            if (layout.BagGridRect.Contains(px, py) && layout.BagCellW > 0 && layout.BagCellH > 0)
            {
                int col = (px - layout.BagGridRect.X) / layout.BagCellW;
                int row = (py - layout.BagGridRect.Y) / layout.BagCellH;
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

        private static bool IsStatPlusTarget(HitTarget target)
            => target >= HitTarget.StatPlus0 && target <= HitTarget.StatPlus4;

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

            if (_activeTab == CharacterTab.Stats && hasPoints)
            {
                int visibleStatCount = _isDarkLordFamily ? StatCount : StatCount - 1;
                for (int i = 0; i < visibleStatCount; i++)
                {
                    Rectangle r = layout.GetPlusRect(i);
                    // Slightly expand touch hit area for comfortable mobile tapping
                    var hitRect = new Rectangle(r.X - 4, r.Y - 4, r.Width + 8, r.Height + 8);
                    if (hitRect.Contains(px, py))
                        return (HitTarget)((int)HitTarget.StatPlus0 + i);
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
                    OnStatPlusPressed((int)target - (int)HitTarget.StatPlus0);
                    break;
            }
        }

        private void OnStatPlusPressed(int statIndex)
        {
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");

            _networkManager ??= MuGame.Network;
            _characterState ??= _networkManager?.GetCharacterState();
            if (_characterState == null || _characterState.LevelUpPoints == 0)
                return;

            bool isOffline = MuGame.AppSettings?.OfflineMode == true;
            if (!isOffline && (_networkManager == null || !_networkManager.IsConnected || _networkManager.CurrentState < ClientConnectionState.InGame))
            {
                MessageWindow.Show("Không thể cộng điểm: chưa kết nối máy chủ.");
                return;
            }

            CharacterStatAttribute attribute = statIndex switch
            {
                0 => CharacterStatAttribute.Strength,
                1 => CharacterStatAttribute.Agility,
                2 => CharacterStatAttribute.Vitality,
                3 => CharacterStatAttribute.Energy,
                4 => CharacterStatAttribute.Leadership,
                _ => CharacterStatAttribute.Strength
            };

            if (attribute == CharacterStatAttribute.Leadership && !_isDarkLordFamily)
                return;

            var service = _networkManager?.GetCharacterService();
            if (service != null)
            {
                _ = service.SendIncreaseCharacterStatPointRequestAsync(attribute);
                if (isOffline)
                {
                    _hasSnapshot = false;
                    SyncFromState();
                }
            }
            else if (isOffline)
            {
                // Direct offline fallback if service is unavailable
                _characterState.LevelUpPoints--;
                switch (attribute)
                {
                    case CharacterStatAttribute.Strength:
                        _characterState.Strength++;
                        break;
                    case CharacterStatAttribute.Agility:
                        _characterState.Agility++;
                        break;
                    case CharacterStatAttribute.Vitality:
                        _characterState.Vitality++;
                        _characterState.UpdateMaximumHealthShield(_characterState.MaximumHealth + 3, _characterState.MaximumShield);
                        break;
                    case CharacterStatAttribute.Energy:
                        _characterState.Energy++;
                        _characterState.UpdateMaximumManaAbility(_characterState.MaximumMana + 2, _characterState.MaximumAbility + 1);
                        break;
                    case CharacterStatAttribute.Leadership:
                        _characterState.Leadership++;
                        break;
                }
                MuGame.OfflineSaveService?.RequestAutoSave(_characterState);
                _hasSnapshot = false;
                SyncFromState();
            }
        }

        private void SyncFromState()
        {
            var s = _characterState;
            if (s == null)
                return;

            bool isDarkLord = s.Class == CharacterClassNumber.DarkLord || s.Class == CharacterClassNumber.LordEmperor;
            string name = s.Name ?? string.Empty;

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
                _isDarkLordFamily == isDarkLord)
            {
                return;
            }

            if (_isDarkLordFamily != isDarkLord)
            {
                _staticSurfaceDirty = true;
            }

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
            _isDarkLordFamily = isDarkLord;

            _nameText = string.IsNullOrWhiteSpace(name) ? "Nhân vật" : name;
            _classText = CharacterClassDatabase.GetClassName(s.Class);
            _levelOnlyText = s.MasterLevel > 0 ? $"MLv.{s.MasterLevel}" : $"Lv.{s.Level}";
            _levelSubtitleText = $"{_levelOnlyText} · {_classText}";
            _pointsText = $"Điểm: {s.LevelUpPoints}";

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

            var phys = CharacterInfoWindowControl.GetPhysicalDamage(s);
            var magic = CharacterInfoWindowControl.GetMagicalDamage(s);
            int pvmAtk = CharacterInfoWindowControl.GetPvMAttackRate(s);
            int defense = CharacterInfoWindowControl.GetDefense(s);
            int pvmDef = CharacterInfoWindowControl.GetPvMDefenseRate(s);
            int pvpAtk = CharacterInfoWindowControl.GetPvPAttackRate(s);
            int pvpDef = CharacterInfoWindowControl.GetPvPDefenseRate(s);

            _physDmgText = $"{phys.min} ~ {phys.max}";
            _magicDmgText = $"{magic.min} ~ {magic.max}";
            _pvmAtkText = $"{pvmAtk}";
            _atkSpeedText = $"{s.AttackSpeed}";
            _magicSpeedText = $"{s.MagicSpeed}";
            _defenseText = $"{defense}";
            _pvmDefText = $"{pvmDef}";
            _pvpAtkText = $"{pvpAtk}";
            _pvpDefText = $"{pvpDef}";
        }

        private void UpdateStatEntry(int index, ushort baseVal, ushort addedVal)
        {
            _statHasBonus[index] = addedVal > 0;
            _statValueTexts[index] = addedVal > 0 ? $"{baseVal} (+{addedVal})" : $"{baseVal}";
        }

        private void EnsurePortrait(GraphicsDevice gd)
        {
            CharacterClassNumber cls = _lastClass;
            if (_portraitTexture != null && !_portraitTexture.IsDisposed &&
                _portraitDevice == gd && _hasPortrait && _lastPortraitClass == cls)
            {
                return;
            }

            _portraitTexture = PlayerStatusHudControl.GetOrCreatePortraitTexture(gd, cls, 96);
            _portraitDevice = gd;
            _lastPortraitClass = cls;
            _hasPortrait = true;
        }

        private void EnsureStaticSurface(GraphicsDevice gd, Rectangle win)
        {
            if (!_staticSurfaceDirty &&
                _staticSurface != null &&
                !_staticSurface.IsDisposed &&
                _staticSurfaceSize.X == win.Width &&
                _staticSurfaceSize.Y == win.Height &&
                _staticSurfaceTab == _activeTab &&
                _staticSurfaceDarkLord == _isDarkLordFamily)
            {
                return;
            }

            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null || gd.IsDisposed || win.Width <= 0 || win.Height <= 0)
                return;

            _staticSurface?.Dispose();
            _staticSurface = new RenderTarget2D(gd, win.Width, win.Height, false, SurfaceFormat.Color, DepthFormat.None);
            _staticSurfaceSize = new Point(win.Width, win.Height);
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

                sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None);
                DrawStaticShell(sb, pixel, new Rectangle(0, 0, win.Width, win.Height));
                sb.End();
            }
            finally
            {
                gd.SetRenderTargets(previousTargets);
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

        private void DrawStaticShell(SpriteBatch sb, Texture2D pixel, Rectangle localWin)
        {
            WindowLayout layout = ComputeLayout(localWin, _isDarkLordFamily);

            // Outer frame & dark body
            sb.Draw(pixel, localWin, Theme.BorderOuter);
            var inner = new Rectangle(localWin.X + 2, localWin.Y + 2, Math.Max(1, localWin.Width - 4), Math.Max(1, localWin.Height - 4));
            UiDrawHelper.DrawVerticalGradient(sb, inner, Theme.BgDark, Theme.BgDarkest);
            UiDrawHelper.DrawBorder(sb, inner, Theme.BorderInner, 1);

            // Header band
            UiDrawHelper.DrawVerticalGradient(sb, layout.Header, Theme.BgLight, Theme.BgMid);
            sb.Draw(pixel, new Rectangle(layout.Header.X, layout.Header.Bottom, layout.Header.Width, 2), Theme.AccentDim);

            // Cards for active tab
            if (_activeTab == CharacterTab.Stats)
            {
                DrawCardShell(sb, pixel, layout.Col1Survival);
                DrawCardShell(sb, pixel, layout.Col1Attributes);
                DrawCardShell(sb, pixel, layout.Col2Attack);
                DrawCardShell(sb, pixel, layout.Col3Defense);
                DrawCardShell(sb, pixel, layout.Col3Pvp);
            }
            else
            {
                DrawCardShell(sb, pixel, layout.OverviewLeft);
                DrawCardShell(sb, pixel, layout.OverviewRight);
            }

            // Gold corner accents
            int cornerSize = Math.Clamp(localWin.Height / 28, 10, 18);
            UiDrawHelper.DrawCornerAccents(sb, localWin, Theme.Accent, cornerSize, 2);
        }

        private static void DrawCardShell(SpriteBatch sb, Texture2D pixel, Rectangle rect)
        {
            sb.Draw(pixel, rect, Theme.BorderOuter);
            var inner = new Rectangle(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2));
            UiDrawHelper.DrawVerticalGradient(sb, inner, Theme.BgMid, Theme.BgDark);
            UiDrawHelper.DrawBorder(sb, inner, Theme.BorderInner * 0.7f, 1);

            int headerH = Math.Clamp((int)MathF.Round(rect.Height * 0.14f), 22, 32);
            headerH = Math.Min(headerH, Math.Max(18, rect.Height / 3));
            var headerBand = new Rectangle(inner.X, inner.Y, inner.Width, headerH);
            sb.Draw(pixel, headerBand, Theme.BgLight * 0.75f);
            sb.Draw(pixel, new Rectangle(inner.X + 6, headerBand.Bottom, Math.Max(1, inner.Width - 12), 1), Theme.AccentDim * 0.8f);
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

            Rectangle win = DisplayRectangle;
            WindowLayout layout = ComputeLayout(win, _isDarkLordFamily);

            bool has3DPreview = false;
            if (_activeTab == CharacterTab.Character)
            {
                has3DPreview = RenderCharacterPreview(gd, in layout);
                if (!has3DPreview)
                {
                    EnsurePortrait(gd);
                }
            }

            // Build/refresh cached static shell before beginning the modal draw sequence.
            EnsureStaticSurface(gd, win);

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
                // Dim entire virtual screen behind modal
                Point vs = UiScaler.VirtualSize;
                sb.Draw(pixel, new Rectangle(0, 0, vs.X, vs.Y), Theme.BackdropDim * Alpha);

                // Draw cached static shell (fallback directly if surface unavailable)
                if (_staticSurface != null && !_staticSurface.IsDisposed)
                {
                    sb.Draw(_staticSurface, win, Color.White * Alpha);
                }
                else
                {
                    DrawStaticShell(sb, pixel, win);
                }

                DrawHeader(sb, pixel, font, in layout);

                if (_activeTab == CharacterTab.Stats)
                {
                    DrawStatsTab(sb, pixel, font, in layout);
                }
                else
                {
                    DrawCharacterTab(sb, pixel, font, in layout, has3DPreview);
                }
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void DrawHeader(SpriteBatch sb, Texture2D pixel, SpriteFont font, in WindowLayout layout)
        {
            int padX = Math.Clamp((int)MathF.Round(layout.Window.Width * 0.018f), 8, 18);
            int nameMaxW = Math.Max(40, layout.TabCharacterRect.X - (layout.Header.X + padX) - 10);

            // Name & Level/Class
            int halfH = layout.Header.Height / 2;
            DrawTextFitLeft(
                sb, font, _nameText,
                new Rectangle(layout.Header.X + padX, layout.Header.Y + 4, nameMaxW, halfH - 2),
                0.76f, Theme.TextGold * Alpha, shadow: true);

            DrawTextFitLeft(
                sb, font, _levelSubtitleText,
                new Rectangle(layout.Header.X + padX, layout.Header.Y + halfH - 2, nameMaxW, halfH - 2),
                0.50f, Theme.TextMuted * Alpha, shadow: true);

            // Tabs
            DrawTabButton(sb, pixel, font, layout.TabCharacterRect, "NHÂN VẬT", _activeTab == CharacterTab.Character, _pressedTarget == HitTarget.TabCharacter);
            DrawTabButton(sb, pixel, font, layout.TabStatsRect, "CHỈ SỐ", _activeTab == CharacterTab.Stats, _pressedTarget == HitTarget.TabStats);

            // Points badge
            bool hasPoints = _lastPoints > 0;
            Color badgeFill = hasPoints ? Theme.AccentFill : Theme.BgDark;
            Color badgeBorder = hasPoints ? Theme.Accent : Theme.BorderInner;
            Color badgeText = hasPoints ? Theme.TextPoints : Theme.TextMuted;
            sb.Draw(pixel, layout.PointsBadgeRect, badgeFill * Alpha);
            UiDrawHelper.DrawBorder(sb, layout.PointsBadgeRect, badgeBorder * Alpha, hasPoints ? 2 : 1);
            DrawTextFitCenter(sb, font, _pointsText, layout.PointsBadgeRect, 0.56f, badgeText * Alpha, padX: 6, shadow: true);

            // Close button X
            bool closePressed = _pressedTarget == HitTarget.Close;
            sb.Draw(pixel, layout.CloseRect, (closePressed ? Theme.CloseFillPressed : Theme.CloseFill) * Alpha);
            UiDrawHelper.DrawBorder(sb, layout.CloseRect, Theme.CloseBorder * Alpha, 1);
            DrawTextFitCenter(sb, font, "X", layout.CloseRect, 0.72f, Theme.TextPrimary * Alpha, padX: 4, shadow: true);
        }

        private void DrawTabButton(SpriteBatch sb, Texture2D pixel, SpriteFont font, Rectangle rect, string label, bool active, bool pressed)
        {
            Color fill = active
                ? Theme.AccentFill
                : (pressed ? Theme.BgLightest : Theme.BgMid);
            Color border = active ? Theme.Accent : Theme.BorderInner;
            Color textColor = active ? Theme.TextGold : Theme.TextMuted;

            sb.Draw(pixel, rect, fill * Alpha);
            UiDrawHelper.DrawBorder(sb, rect, border * Alpha, active ? 2 : 1);
            if (active)
            {
                sb.Draw(pixel, new Rectangle(rect.X + 4, rect.Bottom - 3, Math.Max(1, rect.Width - 8), 2), Theme.Accent * Alpha);
            }
            DrawTextFitCenter(sb, font, label, rect, 0.56f, textColor * Alpha, padX: 6, shadow: true);
        }

        private void DrawStatsTab(SpriteBatch sb, Texture2D pixel, SpriteFont font, in WindowLayout layout)
        {
            // Column 1 Top: SINH TỒN (HP, Mana, SD, AG)
            DrawCardTitle(sb, font, layout.Col1Survival, "SINH TỒN", null);
            {
                var content = GetCardContentRect(layout.Col1Survival);
                int rowGap = 6;
                int rowH = Math.Max(18, (content.Height - rowGap * 3) / 4);
                uint maxHp = Math.Max(1u, _lastMaxHp);
                uint maxMp = Math.Max(1u, _lastMaxMp);
                uint maxSd = Math.Max(1u, _lastMaxSd);
                uint maxAg = Math.Max(1u, _lastMaxAg);

                DrawBarStatRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 0, content.Width, rowH),
                    "HP", _hpText, _lastHp / (float)maxHp, Theme.HpTrack, Theme.HpFillTop, Theme.HpFillBottom);
                DrawBarStatRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 1, content.Width, rowH),
                    "Mana", _mpText, _lastMp / (float)maxMp, Theme.MpTrack, Theme.MpFillTop, Theme.MpFillBottom);
                DrawBarStatRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 2, content.Width, rowH),
                    "SD", _sdText, _lastMaxSd > 0 ? _lastSd / (float)maxSd : 0f, Theme.SdTrack, Theme.SdFillTop, Theme.SdFillBottom);
                DrawBarStatRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 3, content.Width, rowH),
                    "AG", _agText, _lastMaxAg > 0 ? _lastAg / (float)maxAg : 0f, Theme.AgTrack, Theme.AgFillTop, Theme.AgFillBottom);
            }

            // Column 1 Bottom: THUỘC TÍNH (with + buttons when points remain)
            bool hasPoints = _lastPoints > 0;
            DrawCardTitle(sb, font, layout.Col1Attributes, "THUỘC TÍNH", hasPoints ? $"+{_lastPoints}" : null);
            {
                var content = GetCardContentRect(layout.Col1Attributes);
                int visibleCount = _isDarkLordFamily ? StatCount : StatCount - 1;
                int rowGap = 4;
                int rowH = Math.Max(18, (content.Height - rowGap * (visibleCount - 1)) / visibleCount);

                for (int i = 0; i < visibleCount; i++)
                {
                    var rowRect = new Rectangle(content.X, content.Y + i * (rowH + rowGap), content.Width, rowH);
                    sb.Draw(pixel, rowRect, Theme.BgDarkest * (0.65f * Alpha));
                    UiDrawHelper.DrawBorder(sb, rowRect, Theme.Divider * 0.6f, 1);

                    Rectangle plusRect = layout.GetPlusRect(i);
                    int valueRight = hasPoints ? plusRect.X - 6 : rowRect.Right - 8;
                    int labelW = Math.Clamp((int)MathF.Round(rowRect.Width * 0.44f), 64, 130);

                    DrawTextFitLeft(
                        sb, font, StatNames[i],
                        new Rectangle(rowRect.X + 8, rowRect.Y, labelW, rowRect.Height),
                        0.50f, Theme.TextPrimary * Alpha, shadow: true);

                    Color valColor = _statHasBonus[i] ? Theme.TextBonus : Theme.TextGold;
                    int valX = rowRect.X + 8 + labelW + 4;
                    DrawTextFitRight(
                        sb, font, _statValueTexts[i],
                        new Rectangle(valX, rowRect.Y, Math.Max(20, valueRight - valX), rowRect.Height),
                        0.52f, valColor * Alpha, shadow: true);

                    if (hasPoints)
                    {
                        bool isPressed = _pressedTarget == (HitTarget)((int)HitTarget.StatPlus0 + i);
                        sb.Draw(pixel, plusRect, (isPressed ? Theme.PlusFillPressed : Theme.PlusFill) * Alpha);
                        UiDrawHelper.DrawBorder(sb, plusRect, Theme.PlusBorder * Alpha, 1);
                        DrawTextFitCenter(sb, font, "+", plusRect, 0.78f, Color.White * Alpha, padX: 2, shadow: true);
                    }
                }
            }

            // Column 2: TẤN CÔNG
            DrawCardTitle(sb, font, layout.Col2Attack, "TẤN CÔNG", null);
            {
                var content = GetCardContentRect(layout.Col2Attack);
                int rowGap = 6;
                int rowCount = 5;
                int rowH = Math.Clamp((content.Height - rowGap * (rowCount - 1)) / 7, 26, 44);

                DrawKeyValueRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 0, content.Width, rowH),
                    "ST vật lý", _physDmgText, Theme.TextGold);
                DrawKeyValueRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 1, content.Width, rowH),
                    "ST phép", _magicDmgText, Theme.TextBonus);
                DrawKeyValueRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 2, content.Width, rowH),
                    "Chính xác", _pvmAtkText, Theme.TextValue);
                DrawKeyValueRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 3, content.Width, rowH),
                    "Tốc đánh", _atkSpeedText, Theme.TextValue);
                DrawKeyValueRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 4, content.Width, rowH),
                    "Tốc phép", _magicSpeedText, Theme.TextValue);

                // Subtle hint panel in remaining space of TẤN CÔNG column
                int noteY = content.Y + (rowH + rowGap) * rowCount + 8;
                int noteH = content.Bottom - noteY;
                if (noteH >= 48)
                {
                    var noteRect = new Rectangle(content.X, noteY, content.Width, noteH);
                    sb.Draw(pixel, noteRect, Theme.BgDarkest * (0.5f * Alpha));
                    UiDrawHelper.DrawBorder(sb, noteRect, Theme.Divider * 0.45f, 1);
                    int lineH = Math.Clamp(noteH / 3, 16, 26);
                    DrawTextFitLeft(sb, font, "Gợi ý chỉ số", new Rectangle(noteRect.X + 8, noteRect.Y + 4, noteRect.Width - 16, lineH), 0.46f, Theme.TextGold * Alpha, shadow: false);
                    DrawTextFitLeft(sb, font, "STR/AGI: ST vật lý, tốc đánh", new Rectangle(noteRect.X + 8, noteRect.Y + 4 + lineH, noteRect.Width - 16, lineH), 0.42f, Theme.TextMuted * Alpha, shadow: false);
                    if (noteH >= lineH * 3 + 6)
                    {
                        DrawTextFitLeft(sb, font, "ENE: ST phép, mana, AG", new Rectangle(noteRect.X + 8, noteRect.Y + 4 + lineH * 2, noteRect.Width - 16, lineH), 0.42f, Theme.TextMuted * Alpha, shadow: false);
                    }
                }
            }

            // Column 3 Top: PHÒNG THỦ
            DrawCardTitle(sb, font, layout.Col3Defense, "PHÒNG THỦ", null);
            {
                var content = GetCardContentRect(layout.Col3Defense);
                int rowGap = 6;
                int rowH = Math.Clamp((content.Height - rowGap * 2) / 3, 26, 44);

                DrawKeyValueRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 0, content.Width, rowH),
                    "Phòng thủ", _defenseText, Theme.TextGold);
                DrawKeyValueRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 1, content.Width, rowH),
                    "Né tránh", _pvmDefText, Theme.TextValue);
                DrawKeyValueRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 2, content.Width, rowH),
                    "Giáp SD", _sdText, Theme.SdFillTop);
            }

            // Column 3 Bottom: PVP
            DrawCardTitle(sb, font, layout.Col3Pvp, "PVP", null);
            {
                var content = GetCardContentRect(layout.Col3Pvp);
                int rowGap = 6;
                int rowH = Math.Clamp((content.Height - rowGap) / 2, 26, 44);

                DrawKeyValueRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 0, content.Width, rowH),
                    "Tấn công PvP", _pvpAtkText, Theme.TextGold);
                DrawKeyValueRow(sb, pixel, font, new Rectangle(content.X, content.Y + (rowH + rowGap) * 1, content.Width, rowH),
                    "Phòng thủ PvP", _pvpDefText, Theme.TextValue);
            }
        }

        private bool RenderCharacterPreview(GraphicsDevice gd, in WindowLayout layout)
        {
            var gameScene = Scene as GameScene;
            var hero = gameScene?.Hero;
            var gm = GraphicsManager.Instance;
            if (hero == null || gm == null || gd.IsDisposed || layout.ModelPreviewRect.Width <= 8 || layout.ModelPreviewRect.Height <= 8)
                return false;

            float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);
            int rtW = Math.Clamp((int)MathF.Round(layout.ModelPreviewRect.Width / y2x), 128, 384);
            int rtH = Math.Clamp(layout.ModelPreviewRect.Height, 128, 440);

            if (_charPreviewTarget == null || _charPreviewTarget.IsDisposed || _charPreviewSize.X != rtW || _charPreviewSize.Y != rtH)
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
                gd.SamplerStates[0] = GraphicsManager.GetQualityLinearSamplerState();

                bool hasWings = hero.EquippedWings != null && !hero.EquippedWings.Hidden;
                float dist = hasWings ? 470f : 395f;
                float targetZ = hasWings ? 90f : 82f;
                float physicalAspect = Math.Max(0.3f, (layout.ModelPreviewRect.Width / y2x) / Math.Max(1f, layout.ModelPreviewRect.Height));

                Matrix view = Matrix.CreateLookAt(new Vector3(0f, -dist, targetZ + 12f), new Vector3(0f, 0f, targetZ), Vector3.UnitZ);
                Matrix projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(30f), physicalAspect, 10f, 1400f);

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
                Matrix invHeroWorld = Matrix.Invert(hero.WorldPosition);

                drawnAny |= DrawPreviewPart(gd, alphaEffect, basicEffect, hero, invHeroWorld, rootRot);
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
                        SamplerState.PointClamp,
                        DepthStencilState.None,
                        RasterizerState.CullNone,
                        null,
                        UiScaler.SpriteTransform);
                }
            }

            return drawnAny;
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

        private void DrawCharacterTab(SpriteBatch sb, Texture2D pixel, SpriteFont font, in WindowLayout layout, bool has3DPreview)
        {
            var inv = _inventoryControl ?? InventoryControl.Instance;
            Texture2D? slotBoxTex = inv?.SlotBoxTexture;
            var glowPalette = InventoryControl.SharedGlowPalette;

            // Left panel: TRANG BỊ (6 slots left | 3D model center | 6 slots right)
            DrawCardTitle(sb, font, layout.OverviewLeft, "TRANG BỊ", _levelOnlyText);
            {
                // Center 3D character preview stage
                Rectangle modelRect = layout.ModelPreviewRect;
                sb.Draw(pixel, modelRect, Theme.BgDarkest * (0.72f * Alpha));
                UiDrawHelper.DrawBorder(sb, modelRect, Theme.Divider * (0.55f * Alpha), 1);

                // Subtle pedestal glow under character feet
                int pedH = Math.Clamp(modelRect.Height / 10, 12, 24);
                var pedRect = new Rectangle(modelRect.X + 8, modelRect.Bottom - pedH - 18, Math.Max(10, modelRect.Width - 16), pedH);
                sb.Draw(pixel, pedRect, Theme.AccentDim * (0.28f * Alpha));
                sb.Draw(pixel, new Rectangle(pedRect.X + 6, pedRect.Bottom - 2, Math.Max(4, pedRect.Width - 12), 2), Theme.Accent * (0.55f * Alpha));

                if (has3DPreview && _charPreviewTarget != null && !_charPreviewTarget.IsDisposed)
                {
                    sb.Draw(_charPreviewTarget, modelRect, Color.White * Alpha);
                }
                else if (_portraitTexture != null && !_portraitTexture.IsDisposed)
                {
                    float y2x = MathF.Max(0.25f, MobileHudMetrics.HeightToWidthAspectFactor);
                    int ph = Math.Clamp((int)MathF.Round(modelRect.Height * 0.45f), 64, 140);
                    int pw = Math.Clamp((int)MathF.Round(ph * y2x), 64, Math.Max(64, modelRect.Width - 16));
                    var pr = new Rectangle(modelRect.X + (modelRect.Width - pw) / 2, modelRect.Y + (modelRect.Height - ph) / 2, pw, ph);
                    sb.Draw(_portraitTexture, pr, Color.White * Alpha);
                }

                // Subtle rotate hint at bottom of model stage
                DrawTextFitCenter(
                    sb, font, "Kéo để xoay",
                    new Rectangle(modelRect.X, modelRect.Bottom - 18, modelRect.Width, 16),
                    0.34f, Theme.TextMuted * (0.65f * Alpha), padX: 4, shadow: true);

                // Draw 6 left equipment slots + 6 right equipment slots
                for (int i = 0; i < 6; i++)
                {
                    DrawEquipSlot(sb, pixel, font, layout.GetEquipSlotRect(false, i), LeftEquipSlotIds[i], LeftEquipSlotLabels[i], inv, slotBoxTex, in glowPalette);
                    DrawEquipSlot(sb, pixel, font, layout.GetEquipSlotRect(true, i), RightEquipSlotIds[i], RightEquipSlotLabels[i], inv, slotBoxTex, in glowPalette);
                }

                // Bottom row: Zen bar + KỸ NĂNG button
                sb.Draw(pixel, layout.ZenBarRect, Theme.BgDarkest * (0.85f * Alpha));
                UiDrawHelper.DrawBorder(sb, layout.ZenBarRect, Theme.Divider * (0.75f * Alpha), 1);
                int coinSize = Math.Clamp(layout.ZenBarRect.Height - 10, 12, 20);
                var coinRect = new Rectangle(layout.ZenBarRect.X + 6, layout.ZenBarRect.Y + (layout.ZenBarRect.Height - coinSize) / 2, coinSize, coinSize);
                sb.Draw(pixel, coinRect, Theme.Accent * Alpha);
                UiDrawHelper.DrawBorder(sb, coinRect, Theme.AccentDim * Alpha, 1);
                int zenTextX = coinRect.Right + 6;
                DrawTextFitLeft(
                    sb, font, $"Zen: {_zenText}",
                    new Rectangle(zenTextX, layout.ZenBarRect.Y, Math.Max(20, layout.ZenBarRect.Right - zenTextX - 4), layout.ZenBarRect.Height),
                    0.46f, Theme.TextGold * Alpha, shadow: true);

                bool skillPressed = _pressedTarget == HitTarget.SkillButton;
                sb.Draw(pixel, layout.SkillButtonRect, (skillPressed ? Theme.BgLightest : Theme.AccentFill) * Alpha);
                UiDrawHelper.DrawBorder(sb, layout.SkillButtonRect, Theme.Accent * Alpha, 1);
                DrawTextFitCenter(sb, font, "KỸ NĂNG", layout.SkillButtonRect, 0.46f, Theme.TextGold * Alpha, padX: 4, shadow: true);
            }

            // Right panel: TÚI ĐỒ (CHÍNH / MỞ RỘNG tabs + 8x8 grid + tap status)
            DrawCardTitle(sb, font, layout.OverviewRight, "TÚI ĐỒ", $"{_bagItems.Count}");
            {
                DrawTabButton(sb, pixel, font, layout.BagTabMainRect, "CHÍNH", _activeBagTab == InventoryPageTab.Main, _pressedTarget == HitTarget.BagTabMain);
                DrawTabButton(sb, pixel, font, layout.BagTabExtendedRect, "MỞ RỘNG", _activeBagTab == InventoryPageTab.Extended, _pressedTarget == HitTarget.BagTabExtended);

                Rectangle gridRect = layout.BagGridRect;
                int cellW = layout.BagCellW;
                int cellH = layout.BagCellH;

                // Grid frame & slot background (reusing InventoryControl's newui_item_box.tga texture when loaded)
                var frameRect = new Rectangle(gridRect.X - 3, gridRect.Y - 3, gridRect.Width + 6, gridRect.Height + 6);
                sb.Draw(pixel, frameRect, Theme.BorderOuter * Alpha);
                sb.Draw(pixel, gridRect, SlotBgColor * Alpha);
                UiDrawHelper.DrawBorder(sb, frameRect, Theme.BorderInner * (0.85f * Alpha), 1);

                for (int r = 0; r < InventoryControl.Rows; r++)
                {
                    for (int c = 0; c < InventoryControl.Columns; c++)
                    {
                        var cellRect = new Rectangle(gridRect.X + c * cellW, gridRect.Y + r * cellH, cellW, cellH);
                        if (slotBoxTex != null && !slotBoxTex.IsDisposed)
                        {
                            sb.Draw(slotBoxTex, cellRect, new Color(115, 128, 150, 72) * Alpha);
                        }
                    }
                }

                // Grid divider lines matching InventoryControl
                Color gridLine = new(42, 50, 64, 115);
                Color gridLineMajor = new(68, 80, 98, 145);
                for (int x = 1; x < InventoryControl.Columns; x++)
                {
                    int lx = gridRect.X + x * cellW;
                    sb.Draw(pixel, new Rectangle(lx, gridRect.Y, 1, gridRect.Height), (x == InventoryControl.Columns / 2 ? gridLineMajor : gridLine) * Alpha);
                }
                for (int y = 1; y < InventoryControl.Rows; y++)
                {
                    int ly = gridRect.Y + y * cellH;
                    sb.Draw(pixel, new Rectangle(gridRect.X, ly, gridRect.Width, 1), (y == InventoryControl.Rows / 2 ? gridLineMajor : gridLine) * Alpha);
                }

                // Draw items in the active 8x8 page
                _jewelShineScratch.Clear();
                for (int i = 0; i < _bagItems.Count; i++)
                {
                    var item = _bagItems[i];
                    int iw = Math.Max(1, item.Definition.Width);
                    int ih = Math.Max(1, item.Definition.Height);
                    var itemRect = new Rectangle(
                        gridRect.X + item.GridPosition.X * cellW,
                        gridRect.Y + item.GridPosition.Y * cellH,
                        iw * cellW,
                        ih * cellH);

                    Color glowColor = ItemUiHelper.GetItemGlowColor(item, glowPalette);
                    if (glowColor.A > 0)
                    {
                        ItemUiHelper.DrawItemGlow(sb, pixel, itemRect, glowColor);
                    }

                    Texture2D? itemTex = inv?.ResolveItemTextureForUi(item, itemRect.Width, itemRect.Height, _lastGameTime);
                    if (itemTex != null && !itemTex.IsDisposed)
                    {
                        sb.Draw(itemTex, itemRect, Color.White * Alpha);
                        if (JewelShineOverlay.ShouldShine(item))
                        {
                            _jewelShineScratch.Add((item, itemRect));
                        }
                    }
                    else
                    {
                        ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, itemRect, item, Theme.BgLightest, Theme.TextMuted);
                    }

                    if (item.Definition.BaseDurability == 0 && item.Definition.MagicDurability == 0 && item.Durability > 1)
                    {
                        ItemGridRenderHelper.DrawItemStackCount(sb, font, itemRect, item.Durability, Theme.TextGold, Alpha);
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
                    JewelShineOverlay.DrawBatch(sb, _jewelShineScratch, _lastGameTime, Alpha, UiScaler.SpriteTransform);
                }

                // Dim locked rows on MỞ RỘNG tab based on InventoryExpansionState
                if (_activeBagTab == InventoryPageTab.Extended)
                {
                    int unlockedRows = Math.Clamp(_lastExpansionState * 4, 0, InventoryControl.Rows);
                    if (unlockedRows < InventoryControl.Rows)
                    {
                        int lockY = gridRect.Y + unlockedRows * cellH;
                        var lockRect = new Rectangle(gridRect.X, lockY, gridRect.Width, gridRect.Bottom - lockY);
                        sb.Draw(pixel, lockRect, LockedOverlayColor * Alpha);
                        UiDrawHelper.DrawBorder(sb, lockRect, Theme.Divider * (0.6f * Alpha), 1);
                        DrawTextFitCenter(sb, font, "Chưa mở khóa", lockRect, 0.48f, Theme.TextMuted * Alpha, padX: 8, shadow: true);
                    }
                }

                // Status / feedback line below 8x8 grid
                if (!string.IsNullOrEmpty(_statusMessage))
                {
                    Color c = _statusIsError ? StatusErrColor : StatusOkColor;
                    DrawTextFitCenter(sb, font, _statusMessage, layout.BagStatusRect, 0.44f, c * Alpha, padX: 4, shadow: true);
                }
                else
                {
                    DrawTextFitCenter(sb, font, "Chạm vật phẩm để mặc / tháo", layout.BagStatusRect, 0.40f, Theme.TextMuted * (0.85f * Alpha), padX: 4, shadow: true);
                }
            }
        }

        private void DrawEquipSlot(
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont font,
            Rectangle rect,
            byte slotId,
            string label,
            InventoryControl? inv,
            Texture2D? slotBoxTex,
            in ItemGlowPalette glowPalette)
        {
            bool hasItem = _equippedItems.TryGetValue(slotId, out var item) && item != null;

            sb.Draw(pixel, rect, (hasItem ? Theme.BgLight : SlotBgColor) * Alpha);
            if (slotBoxTex != null && !slotBoxTex.IsDisposed)
            {
                sb.Draw(slotBoxTex, rect, new Color(115, 128, 150, hasItem ? 52 : 76) * Alpha);
            }
            UiDrawHelper.DrawBorder(sb, rect, (hasItem ? Theme.AccentDim : SlotBorderColor) * Alpha, 1);

            if (hasItem && item != null)
            {
                Color glowColor = ItemUiHelper.GetItemGlowColor(item, glowPalette);
                if (glowColor.A > 0)
                {
                    ItemUiHelper.DrawItemGlow(sb, pixel, rect, glowColor);
                }

                Texture2D? tex = inv?.ResolveItemTextureForUi(item, rect.Width, rect.Height, _lastGameTime);
                if (tex != null && !tex.IsDisposed)
                {
                    sb.Draw(tex, rect, Color.White * Alpha);
                }
                else
                {
                    ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, rect, item, Theme.BgLightest, Theme.TextMuted);
                }

                if (item.Details.Level > 0)
                {
                    ItemGridRenderHelper.DrawItemLevelBadge(
                        sb, pixel, font, rect, item.Details.Level,
                        InventoryControl.GetLevelBadgeColor,
                        new Color(0, 0, 0, 185));
                }
            }
            else
            {
                DrawTextFitCenter(sb, font, label, rect, 0.36f, Theme.TextMuted * (0.65f * Alpha), padX: 2, shadow: true);
            }
        }

        private static Rectangle GetCardContentRect(Rectangle card)
        {
            int headerH = Math.Clamp((int)MathF.Round(card.Height * 0.14f), 22, 32);
            headerH = Math.Min(headerH, Math.Max(18, card.Height / 3));
            int padX = Math.Clamp((int)MathF.Round(card.Width * 0.045f), 6, 14);
            int padY = 8;
            return new Rectangle(
                card.X + padX,
                card.Y + headerH + padY,
                Math.Max(20, card.Width - padX * 2),
                Math.Max(20, card.Height - headerH - padY * 2));
        }

        private void DrawCardTitle(SpriteBatch sb, SpriteFont font, Rectangle card, string title, string? rightBadge)
        {
            int headerH = Math.Clamp((int)MathF.Round(card.Height * 0.14f), 22, 32);
            headerH = Math.Min(headerH, Math.Max(18, card.Height / 3));
            int padX = Math.Clamp((int)MathF.Round(card.Width * 0.045f), 6, 14);

            DrawTextFitLeft(
                sb, font, title,
                new Rectangle(card.X + padX, card.Y + 1, Math.Max(20, card.Width - padX * 2), headerH),
                0.52f, Theme.TextGold * Alpha, shadow: true);

            if (!string.IsNullOrEmpty(rightBadge))
            {
                DrawTextFitRight(
                    sb, font, rightBadge,
                    new Rectangle(card.X + padX, card.Y + 1, Math.Max(20, card.Width - padX * 2), headerH),
                    0.48f, Theme.TextPoints * Alpha, shadow: true);
            }
        }

        private void DrawBarStatRow(
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont font,
            Rectangle rect,
            string label,
            string valueText,
            float ratio,
            Color track,
            Color fillTop,
            Color fillBottom)
        {
            int labelW = Math.Clamp((int)MathF.Round(rect.Width * 0.24f), 36, 56);
            DrawTextFitLeft(sb, font, label, new Rectangle(rect.X, rect.Y, labelW, rect.Height), 0.50f, Theme.TextPrimary * Alpha, shadow: true);

            var barRect = new Rectangle(rect.X + labelW + 4, rect.Y + 2, Math.Max(20, rect.Width - labelW - 4), Math.Max(12, rect.Height - 4));
            sb.Draw(pixel, barRect, Theme.BorderOuter * Alpha);
            var inner = new Rectangle(barRect.X + 1, barRect.Y + 1, Math.Max(1, barRect.Width - 2), Math.Max(1, barRect.Height - 2));
            sb.Draw(pixel, inner, track * Alpha);

            int fillW = (int)MathF.Round(inner.Width * MathHelper.Clamp(ratio, 0f, 1f));
            if (fillW > 0)
            {
                int topH = Math.Max(1, inner.Height / 2);
                sb.Draw(pixel, new Rectangle(inner.X, inner.Y, fillW, topH), fillTop * Alpha);
                if (inner.Height - topH > 0)
                    sb.Draw(pixel, new Rectangle(inner.X, inner.Y + topH, fillW, inner.Height - topH), fillBottom * Alpha);
            }

            DrawTextFitCenter(sb, font, valueText, inner, 0.48f, Theme.TextPrimary * Alpha, padX: 4, shadow: true);
        }

        private void DrawKeyValueRow(
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont font,
            Rectangle rect,
            string label,
            string valueText,
            Color valueColor)
        {
            sb.Draw(pixel, rect, Theme.BgDarkest * (0.62f * Alpha));
            UiDrawHelper.DrawBorder(sb, rect, Theme.Divider * 0.55f, 1);

            int padX = 8;
            int innerW = Math.Max(20, rect.Width - padX * 2);
            int labelW = (int)MathF.Round(innerW * 0.56f);
            int valW = Math.Max(20, innerW - labelW - 4);

            DrawTextFitLeft(sb, font, label, new Rectangle(rect.X + padX, rect.Y, labelW, rect.Height), 0.49f, Theme.TextMuted * Alpha, shadow: true);
            DrawTextFitRight(sb, font, valueText, new Rectangle(rect.X + padX + labelW + 4, rect.Y, valW, rect.Height), 0.52f, valueColor * Alpha, shadow: true);
        }

        private static void DrawTextFitLeft(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, float baseScale, Color color, bool shadow)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 4 || rect.Height <= 4)
                return;

            float scale = FitScale(font, text, rect.Width, rect.Height, baseScale, out Vector2 size);
            Vector2 pos = new(rect.X, rect.Y + (rect.Height - size.Y) * 0.5f);
            if (shadow)
                sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawTextFitRight(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, float baseScale, Color color, bool shadow)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 4 || rect.Height <= 4)
                return;

            float scale = FitScale(font, text, rect.Width, rect.Height, baseScale, out Vector2 size);
            Vector2 pos = new(rect.Right - size.X, rect.Y + (rect.Height - size.Y) * 0.5f);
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
                rect.X + (rect.Width - size.X) * 0.5f,
                rect.Y + (rect.Height - size.Y) * 0.5f);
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
                _subscribedState = null;
            }
            _charPreviewTarget?.Dispose();
            _charPreviewTarget = null;
            _staticSurface?.Dispose();
            _staticSurface = null;
            _portraitTexture = null;
            _portraitDevice = null;
            base.Dispose();
        }
    }
}
