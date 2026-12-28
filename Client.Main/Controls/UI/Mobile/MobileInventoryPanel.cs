#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Networking;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Right-side vertical mobile inventory panel styled after anh-tui.png (2778x1284: x=2155..2712, y=15..1272).
    /// Supports single-tap info popup, double-tap quick equip/unequip/use/jewel-upgrade mode,
    /// hold/threshold drag-and-drop (move, swap, equip, unequip, jewel upgrade, assign quick slot),
    /// self-repair fee confirmation, Zen bar, and 4 footer buttons.
    /// </summary>
    public sealed class MobileInventoryPanel : GameControl
    {
        private static readonly CultureInfo ViNumberFormat = new("vi-VN");

        private const double DoubleTapWindowSeconds = 0.30;
        private const double DragHoldSeconds = 0.20;
        private const float DragStartThresholdRefPx = 14f;
        private const double OnlineUpgradeTimeoutSeconds = 3.5;

        // MU Online carved-stone silver equipment slot icons from local Data/Interface/.
        // MU UI convention: weapon(L) is the LEFT UI slot (weapon / sword & bow, slot 0);
        // weapon(R) is the RIGHT UI slot (shield, slot 1). Dual-wielding DK still uses slots 0 & 1.
        private static readonly Dictionary<byte, string> EquipSlotTexturePaths = new()
        {
            [0] = "Interface/newui_item_weapon(L).tga",
            [1] = "Interface/newui_item_weapon(R).tga",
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

        private static readonly Color StoneBgTop = Color.FromNonPremultiplied(28, 30, 34, 246);
        private static readonly Color StoneBgBottom = Color.FromNonPremultiplied(16, 17, 20, 250);
        private static readonly Color SilverOuterBorder = Color.FromNonPremultiplied(146, 150, 156, 235);
        private static readonly Color SilverInnerBorder = Color.FromNonPremultiplied(84, 88, 96, 215);
        private static readonly Color SilverOrnament = Color.FromNonPremultiplied(186, 190, 198, 225);
        private static readonly Color SlotEmptyBg = Color.FromNonPremultiplied(6, 6, 8, 250);
        private static readonly Color SlotEmptyBorder = Color.FromNonPremultiplied(38, 40, 46, 235);
        private static readonly Color SlotFilledBg = MobileHudTheme.WindowSlotFilledBg; // #1E2E2E
        private static readonly Color SlotFilledBorder = Color.FromNonPremultiplied(72, 114, 114, 220);
        private static readonly Color SlotSelectedBorder = MobileHudTheme.GoldTextActive;
        private static readonly Color DropValidFill = Color.FromNonPremultiplied(48, 180, 96, 105);
        private static readonly Color DropValidBorder = Color.FromNonPremultiplied(98, 238, 146, 240);
        private static readonly Color DropInvalidFill = Color.FromNonPremultiplied(204, 52, 62, 110);
        private static readonly Color DropInvalidBorder = Color.FromNonPremultiplied(255, 110, 116, 240);
        private static readonly Color UpgradeEligibleBorder = Color.FromNonPremultiplied(235, 194, 93, 235);
        private static readonly Color UpgradeEligibleFill = Color.FromNonPremultiplied(140, 108, 28, 70);
        private static readonly Color FooterBtnBg = Color.FromNonPremultiplied(30, 32, 36, 245);
        private static readonly Color FooterBtnBgActive = Color.FromNonPremultiplied(92, 70, 28, 248);
        private static readonly Color FooterBtnBgPressed = Color.FromNonPremultiplied(54, 58, 66, 250);
        private static readonly Color FooterBtnBorder = Color.FromNonPremultiplied(128, 132, 140, 225);
        private static readonly Color LockedOverlayColor = Color.FromNonPremultiplied(6, 8, 12, 190);
        private static readonly Color PopupBg = Color.FromNonPremultiplied(18, 22, 28, 248);
        private static readonly Color PopupBorder = Color.FromNonPremultiplied(120, 128, 140, 240);
        private static readonly Color ActionBtnBg = Color.FromNonPremultiplied(36, 88, 62, 245);
        private static readonly Color ActionBtnBgPressed = Color.FromNonPremultiplied(52, 124, 86, 255);
        private static readonly Color ActionBtnBorder = Color.FromNonPremultiplied(108, 198, 146, 225);
        private static readonly Color CloseBtnBg = Color.FromNonPremultiplied(42, 46, 54, 245);
        private static readonly Color CloseBtnBorder = Color.FromNonPremultiplied(110, 118, 130, 225);
        private static readonly Color StatusOkColor = new(134, 226, 150);
        private static readonly Color StatusErrColor = new(255, 134, 120);

        private enum HitKind
        {
            None = 0,
            BtnClose,
            BtnRepair,
            BtnVault,
            BtnExpand,
            EquipSlot,
            GridCell,
            PopupAction,
            PopupClose,
            ConfirmOk,
            ConfirmCancel
        }

        private enum ConfirmKind
        {
            None = 0,
            Repair,
            JewelUpgrade
        }

        private readonly struct HitResult
        {
            public readonly HitKind Kind;
            public readonly int Value; // slotId for EquipSlot, slotIndex for GridCell

            public HitResult(HitKind kind, int value = -1)
            {
                Kind = kind;
                Value = value;
            }
        }

        private struct PanelLayout
        {
            public Rectangle Panel;
            public Rectangle Header;
            public Rectangle GridRect;
            public int CellW;
            public int CellH;
            public int StepX;
            public int StepY;
            public Rectangle ZenBar;
            public Rectangle ZenCoin;
            public Rectangle StatusRect;
            public Rectangle BtnClose;
            public Rectangle BtnRepair;
            public Rectangle BtnVault;
            public Rectangle BtnExpand;

            // 12 equipment slots indexed by MU slot ID (0..11)
            public Rectangle Slot0Weapon;
            public Rectangle Slot1Shield;
            public Rectangle Slot2Helm;
            public Rectangle Slot3Armor;
            public Rectangle Slot4Pants;
            public Rectangle Slot5Gloves;
            public Rectangle Slot6Boots;
            public Rectangle Slot7Wings;
            public Rectangle Slot8Pet;
            public Rectangle Slot9Pendant;
            public Rectangle Slot10RingL;
            public Rectangle Slot11RingR;

            public Rectangle GetEquipSlot(byte slotId) => slotId switch
            {
                0 => Slot0Weapon,
                1 => Slot1Shield,
                2 => Slot2Helm,
                3 => Slot3Armor,
                4 => Slot4Pants,
                5 => Slot5Gloves,
                6 => Slot6Boots,
                7 => Slot7Wings,
                8 => Slot8Pet,
                9 => Slot9Pendant,
                10 => Slot10RingL,
                _ => Slot11RingR
            };

            // Item detail popup (drawn to the left of the panel, clamped to screen)
            public Rectangle PopupRect;
            public Rectangle PopupActionBtn;
            public Rectangle PopupCloseBtn;

            // Confirmation dialog (repair / online jewel upgrade)
            public Rectangle ConfirmRect;
            public Rectangle ConfirmOkBtn;
            public Rectangle ConfirmCancelBtn;
        }

        private static readonly byte[] AllEquipSlots = { 8, 2, 7, 0, 9, 3, 1, 5, 10, 4, 11, 6 };

        private InventoryControl? _inventoryControl;
        private CharacterState? _characterState;
        private CharacterState? _subscribedState;
        private NetworkManager? _networkManager;

        private readonly Dictionary<byte, InventoryItem> _equippedItems = new();
        private readonly List<InventoryItem> _bagItems = new(64);
        private readonly InventoryItem?[,] _bagGrid = new InventoryItem?[InventoryControl.Columns, InventoryControl.Rows];
        private readonly List<(InventoryItem Item, Rectangle Rect)> _jewelShineScratch = new(16);
        private readonly List<KeyValuePair<byte, (int Width, int Height)>> _bagSizesScratch = new(64);
        private bool _inventoryDirty = true;
        private bool _extendedPage;
        private bool _repairMode;
        private byte _lastExpansionState;
        private uint _lastZen;
        private string _zenText = "0";

        // Selected item detail popup state
        private InventoryItem? _selectedItem;
        private byte _selectedSlot;
        private bool _selectedIsEquipped;
        private List<(string text, Color color)> _selectedTooltipLines = new();
        private string _selectedActionLabel = string.Empty;
        private bool _selectedCanUse;
        private bool _selectedCanEquipToggle;
        private bool _selectedIsJewel;

        // Upgrade jewel mode state
        private byte? _upgradeJewelSlot;
        private InventoryItem? _upgradeJewelItem;
        private bool _upgradeInFlight;
        private double _upgradeInFlightTimer;

        // Confirm dialog state (repair / jewel upgrade)
        private ConfirmKind _confirmKind;
        private string _confirmTitle = string.Empty;
        private string _confirmBody = string.Empty;
        private byte _confirmTargetSlot;
        private byte _confirmJewelSlot;
        private int _confirmRepairCost;
        private int _confirmRepairMaxDur;

        // Transient status feedback
        private string _statusMessage = string.Empty;
        private bool _statusIsError;
        private double _statusTimer;

        // Pointer / gesture tracking (tap, double-tap, hold/drag)
        private int? _activeTouchId;
        private HitResult _pressedHit;
        private bool _touchStartedInside;
        private bool _prevMouseLeftDown;
        private Point _pressStartPt;
        private Point _currentPointerPt;
        private double _pressElapsed;
        private bool _isDragging;
        private InventoryItem? _dragItem;
        private byte _dragSourceSlot;
        private bool _dragFromEquipped;
        private bool _dragQuickSlotCandidate;
        private int _hoverQuickSlotIndex = -1;

        // Double-tap tracking
        private double _totalSeconds;
        private double _lastTapTime = -10.0;
        private byte _lastTapSlot = 0xFF;
        private bool _lastTapEquipped;

        private GameTime? _lastGameTime;

        // Cached MU textures & tight opaque bounds (fixes OZT power-of-two padding!)
        private readonly Dictionary<byte, Texture2D?> _equipSlotTextures = new();
        private readonly Dictionary<byte, Rectangle> _equipSlotSourceRects = new();
        private Texture2D? _stoneBackTexture;
        private bool _texturesRequested;
        private GraphicsDevice? _texDevice;
        private Texture2D? _frameGradTex;
        private Texture2D? _panelFillTex;
        private Texture2D? _panelBorderTex;
        private Texture2D? _roundRectTex;
        private Texture2D? _roundBorderTex;
        private Texture2D? _coinIconTex;
        private Texture2D? _closeIconTex;
        private Texture2D? _hammerIconTex;
        private Texture2D? _chestIconTex;
        private Texture2D? _plusIconTex;

        public event Action? Closed;
        public event Action<string, Color>? NoticeRequested;
        public Func<Point, int>? QuickSlotHitTestProvider;
        public Action<int, byte, InventoryItem>? QuickSlotAssignRequested;
        public Action<int>? QuickSlotHighlightChanged;

        public bool IsExtendedPage => _extendedPage;
        public bool IsRepairMode => _repairMode;
        public bool IsUpgradeMode => _upgradeJewelSlot.HasValue;

        public MobileInventoryPanel(InventoryControl? inventoryControl = null)
        {
            _inventoryControl = inventoryControl;
            Interactive = true;
            Visible = false;
            Align = ControlAlign.None;
            AutoViewSize = false;
            SyncBounds();
        }

        /// <summary>
        /// Computes the exact native-pixel panel bounds scaled UNIFORMLY (no distortion) so the entire
        /// inventory panel — including header, equipment slots, 8x8 grid, Zen bar, and footer buttons —
        /// fits cleanly inside safe area insets with ~2% top/bottom margins, clearing the EXP bar,
        /// bottom info strip, and iPhone home indicator.
        /// </summary>
        public static Rectangle ComputeActualBounds(Point virtualSize)
        {
            Vector2 vs = virtualSize.ToVector2();
            var safe = MobileHudMetrics.GetSafeInsets(vs);

            float actualW = UiScaler.IsConfigured && UiScaler.ActualSize.X > 0 ? UiScaler.ActualSize.X : MathF.Max(1f, vs.X);
            float actualH = UiScaler.IsConfigured && UiScaler.ActualSize.Y > 0 ? UiScaler.ActualSize.Y : MathF.Max(1f, vs.Y);
            float scaleX = UiScaler.IsConfigured && UiScaler.ScaleX > 0.001f ? UiScaler.ScaleX : 1f;
            float scaleY = UiScaler.IsConfigured && UiScaler.ScaleY > 0.001f ? UiScaler.ScaleY : 1f;
            Vector2 offset = UiScaler.IsConfigured ? UiScaler.Offset : Vector2.Zero;

            float safeLeftActual = offset.X + safe.Left * scaleX;
            float safeRightActual = (offset.X + vs.X * scaleX) - safe.Right * scaleX;
            float safeTopActual = offset.Y + safe.Top * scaleY;
            float safeBottomActual = (offset.Y + vs.Y * scaleY) - safe.Bottom * scaleY;

            // Reserve bottom EXP bar + info strip height (in actual pixels), plus 2% top/bottom margins.
            float expBarVirtH = Game.Hud.ExperienceBarControl.GetBarHeight(vs);
            float stripVirtH = MobileHudMetrics.RefY(vs, MobileHudMetrics.BottomInfoStripRefHeight);
            float bottomBarActualTop = (offset.Y + vs.Y * scaleY) - (expBarVirtH + stripVirtH) * scaleY;
            float marginY = actualH * 0.02f;

            float minX = MathF.Max(0f, safeLeftActual);
            float maxRight = MathF.Min(actualW, safeRightActual);
            float minY = MathF.Max(0f, MathF.Max(safeTopActual, marginY));
            float maxBottom = MathF.Min(actualH - marginY, MathF.Min(safeBottomActual, bottomBarActualTop) - marginY);

            float availW = MathF.Max(180f, maxRight - minX);
            float availH = MathF.Max(260f, maxBottom - minY);

            // Uniform scale preserving exact BagPanelRefWidth : BagPanelRefHeight aspect ratio.
            float refW = MobileHudMetrics.BagPanelRefWidth;
            float refH = MobileHudMetrics.BagPanelRefHeight;
            float uniformScale = MathF.Min(availW / refW, availH / refH);
            if (uniformScale <= 0f || !float.IsFinite(uniformScale))
                uniformScale = 0.5f;

            int w = Math.Max(140, (int)MathF.Round(refW * uniformScale));
            int h = Math.Max(220, (int)MathF.Round(refH * uniformScale));

            // Anchor right edge inside safe area (matching reference), vertically centered in safe band.
            int x = (int)MathF.Round(maxRight - w);
            int y = (int)MathF.Round(minY + (availH - h) * 0.5f);
            x = Math.Clamp(x, (int)MathF.Round(minX), Math.Max((int)MathF.Round(minX), (int)MathF.Round(maxRight - w)));
            y = Math.Clamp(y, (int)MathF.Round(minY), Math.Max((int)MathF.Round(minY), (int)MathF.Round(maxBottom - h)));
            return new Rectangle(x, y, w, h);
        }

        public static Rectangle ComputeVirtualBounds(Point virtualSize)
        {
            Rectangle actual = ComputeActualBounds(virtualSize);
            if (!UiScaler.IsConfigured || UiScaler.ScaleX <= 0.001f || UiScaler.ScaleY <= 0.001f)
                return actual;

            Vector2 tl = UiScaler.ToVirtual(new Vector2(actual.X, actual.Y));
            Vector2 br = UiScaler.ToVirtual(new Vector2(actual.Right, actual.Bottom));
            int vx = (int)MathF.Round(tl.X);
            int vy = (int)MathF.Round(tl.Y);
            int vw = Math.Max(1, (int)MathF.Round(br.X) - vx);
            int vh = Math.Max(1, (int)MathF.Round(br.Y) - vy);
            return new Rectangle(vx, vy, vw, vh);
        }

        public bool ContainsScreenPoint(Vector2 screenPoint)
        {
            if (!Visible)
                return false;

            Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
            Vector2 actualPt = UiScaler.ToActual(vPos);
            Point aPt = new((int)MathF.Round(actualPt.X), (int)MathF.Round(actualPt.Y));
            Rectangle pPanel = ComputeActualBounds(UiScaler.VirtualSize);
            if (pPanel.Contains(aPt))
                return true;

            PanelLayout layout = ComputePixelLayout(pPanel);

            if (_confirmKind != ConfirmKind.None && layout.ConfirmRect.Contains(aPt))
                return true;

            if (_selectedItem != null && layout.PopupRect.Contains(aPt))
                return true;

            return false;
        }

        public void ShowPanel()
        {
            _networkManager = MuGame.Network;
            _characterState = _networkManager?.GetCharacterState();
            _inventoryControl ??= (Scene as GameScene)?.InventoryControl ?? InventoryControl.Instance;
            EnsureStateSubscription();
            EnsureMuTexturesRequested();
            SyncBounds();
            _inventoryDirty = true;
            _repairMode = false;
            ExitUpgradeMode();
            ClearConfirm();
            ClearSelection();
            CancelDrag();
            _statusMessage = string.Empty;
            _statusTimer = 0;
            _activeTouchId = null;
            _pressedHit = default;
            _touchStartedInside = false;
            _prevMouseLeftDown = Mouse.GetState().LeftButton == ButtonState.Pressed;
            RefreshInventoryCache();
            Visible = true;
            BringToFront();
            SoundController.Instance?.PlayBuffer("Sound/iCreateWindow.wav");
            MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
        }

        public void HidePanel()
        {
            if (!Visible)
                return;

            Visible = false;
            _repairMode = false;
            ExitUpgradeMode();
            ClearConfirm();
            ClearSelection();
            CancelDrag();
            _activeTouchId = null;
            _pressedHit = default;
            _touchStartedInside = false;
            MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
            if (Scene != null && Scene.FocusControl == this)
                Scene.FocusControl = null;
            Closed?.Invoke();
        }

        public void Toggle()
        {
            if (Visible)
                HidePanel();
            else
                ShowPanel();
        }

        private void ClearSelection()
        {
            _selectedItem = null;
            _selectedSlot = 0;
            _selectedIsEquipped = false;
            _selectedTooltipLines.Clear();
            _selectedActionLabel = string.Empty;
            _selectedCanUse = false;
            _selectedCanEquipToggle = false;
            _selectedIsJewel = false;
        }

        private void ExitUpgradeMode()
        {
            _upgradeJewelSlot = null;
            _upgradeJewelItem = null;
        }

        private void ClearConfirm()
        {
            _confirmKind = ConfirmKind.None;
            _confirmTitle = string.Empty;
            _confirmBody = string.Empty;
            _confirmTargetSlot = 0;
            _confirmJewelSlot = 0;
            _confirmRepairCost = 0;
            _confirmRepairMaxDur = 0;
        }

        private void CancelDrag()
        {
            _isDragging = false;
            _dragItem = null;
            _dragSourceSlot = 0;
            _dragFromEquipped = false;
            _dragQuickSlotCandidate = false;
            SetHoverQuickSlot(-1);
        }

        private void SetHoverQuickSlot(int index)
        {
            if (_hoverQuickSlotIndex == index)
                return;
            _hoverQuickSlotIndex = index;
            QuickSlotHighlightChanged?.Invoke(index);
        }

        private void EnsureStateSubscription()
        {
            if (ReferenceEquals(_subscribedState, _characterState))
                return;

            if (_subscribedState != null)
            {
                _subscribedState.InventoryChanged -= OnInventoryChanged;
                _subscribedState.EquipmentChanged -= OnInventoryChanged;
                _subscribedState.MoneyChanged -= OnMoneyChanged;
            }

            _subscribedState = _characterState;
            if (_subscribedState != null)
            {
                _subscribedState.InventoryChanged += OnInventoryChanged;
                _subscribedState.EquipmentChanged += OnInventoryChanged;
                _subscribedState.MoneyChanged += OnMoneyChanged;
            }
        }

        private void OnInventoryChanged()
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                _inventoryDirty = true;
                if (_upgradeInFlight)
                {
                    _upgradeInFlight = false;
                    _upgradeInFlightTimer = 0;
                }
            });
        }

        private void OnMoneyChanged()
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                if (_characterState != null)
                {
                    _lastZen = _characterState.InventoryZen;
                    _zenText = _lastZen.ToString("#,##0", ViNumberFormat);
                }
            });
        }

        private int GetActivePageOffset()
            => _extendedPage ? InventoryControl.ExtendedSlotOffsetConstant : InventoryControl.InventorySlotOffsetConstant;

        private void RefreshInventoryCache()
        {
            _inventoryDirty = false;
            _equippedItems.Clear();
            _bagItems.Clear();
            Array.Clear(_bagGrid, 0, _bagGrid.Length);

            _characterState = (_networkManager ?? MuGame.Network)?.GetCharacterState();
            if (_characterState == null)
            {
                _lastZen = 0;
                _zenText = "0";
                _lastExpansionState = 0;
                return;
            }

            _lastExpansionState = _characterState.InventoryExpansionState;
            _lastZen = _characterState.InventoryZen;
            _zenText = _lastZen.ToString("#,##0", ViNumberFormat);

            var allItems = _characterState.GetInventoryItems();
            int pageOffset = GetActivePageOffset();
            int pageEnd = pageOffset + InventoryControl.MainInventorySlotCount;
            bool hadOverlap = false;

            var pendingBag = new List<(byte Slot, byte[] Raw, ItemDefinition Def, ItemDatabase.ItemDetails Details, byte Dur)>(64);

            foreach (var kvp in allItems)
            {
                byte slot = kvp.Key;
                byte[]? raw = kvp.Value;
                if (raw == null || raw.Length == 0)
                    continue;

                var def = ItemDatabase.GetItemDefinition(raw)
                          ?? new ItemDefinition(0, ItemDatabase.GetItemName(raw) ?? "Vật phẩm", 1, 1, InventoryControl.DefaultItemIconTexturePath);
                var details = ItemDatabase.ParseItemDetails(raw);
                // Always parse durability via ItemDatabase (extended format stores level in byte[2], durability in byte[3]!).
                byte dur = ItemDatabase.GetItemDurability(raw);

                if (slot < InventoryControl.InventorySlotOffsetConstant)
                {
                    var eqItem = new InventoryItem(def, Point.Zero, raw, dur, details.Level);
                    _equippedItems[slot] = eqItem;
                }
                else if (slot >= pageOffset && slot < pageEnd)
                {
                    pendingBag.Add((slot, raw, def, details, dur));
                }
            }

            // Place larger items first so multi-cell weapons never get buried under colliding 1×1 potions.
            pendingBag.Sort((a, b) =>
            {
                int areaA = Math.Max(1, a.Def.Width) * Math.Max(1, a.Def.Height);
                int areaB = Math.Max(1, b.Def.Width) * Math.Max(1, b.Def.Height);
                int cmp = areaB.CompareTo(areaA);
                return cmp != 0 ? cmp : a.Slot.CompareTo(b.Slot);
            });

            var unplaced = new List<(byte Slot, byte[] Raw, ItemDefinition Def, ItemDatabase.ItemDetails Details, byte Dur)>();
            for (int i = 0; i < pendingBag.Count; i++)
            {
                var entry = pendingBag[i];
                if (!InventoryGridHelper.TrySlotToGrid(entry.Slot, pageOffset, out int gx, out int gy))
                    continue;

                int iw = Math.Max(1, entry.Def.Width);
                int ih = Math.Max(1, entry.Def.Height);
                if (CanPlaceInBagGrid(gx, gy, iw, ih))
                {
                    PlaceInBagGrid(entry.Raw, entry.Def, entry.Dur, entry.Details.Level, gx, gy, iw, ih);
                }
                else
                {
                    hadOverlap = true;
                    unplaced.Add(entry);
                }
            }

            // Never drop overlapping items: relocate them into the first free slot on screen.
            for (int i = 0; i < unplaced.Count; i++)
            {
                var entry = unplaced[i];
                int iw = Math.Max(1, entry.Def.Width);
                int ih = Math.Max(1, entry.Def.Height);
                if (TryFindFreeInBagGrid(iw, ih, out int fx, out int fy))
                {
                    PlaceInBagGrid(entry.Raw, entry.Def, entry.Dur, entry.Details.Level, fx, fy, iw, ih);
                    if (MuGame.AppSettings?.OfflineMode == true &&
                        InventoryGridHelper.TryGridToSlot(fx, fy, pageOffset, out byte newSlot))
                    {
                        _characterState.RemoveInventoryItem(entry.Slot);
                        _characterState.AddOrUpdateInventoryItem(newSlot, entry.Raw);
                        MuGame.OfflineSaveService?.RequestAutoSave(_characterState);
                    }
                }
                else
                {
                    SetStatus($"Túi đồ bị chồng ô: không đủ chỗ trống cho {entry.Def.Name}.", isError: true);
                }
            }

            if (hadOverlap && string.IsNullOrEmpty(_statusMessage))
                SetStatus("Đã tự sắp xếp vật phẩm bị chồng ô.", isError: false);

            // Cancel upgrade mode if the jewel is no longer in the bag.
            if (_upgradeJewelSlot.HasValue && !allItems.ContainsKey(_upgradeJewelSlot.Value))
                ExitUpgradeMode();
        }

        private bool CanPlaceInBagGrid(int gx, int gy, int iw, int ih)
        {
            if (gx < 0 || gy < 0 || gx + iw > InventoryControl.Columns || gy + ih > InventoryControl.Rows)
                return false;

            for (int dy = 0; dy < ih; dy++)
                for (int dx = 0; dx < iw; dx++)
                    if (_bagGrid[gx + dx, gy + dy] != null)
                        return false;

            return true;
        }

        private bool TryFindFreeInBagGrid(int iw, int ih, out int fx, out int fy)
        {
            for (int y = 0; y <= InventoryControl.Rows - ih; y++)
            {
                for (int x = 0; x <= InventoryControl.Columns - iw; x++)
                {
                    if (CanPlaceInBagGrid(x, y, iw, ih))
                    {
                        fx = x;
                        fy = y;
                        return true;
                    }
                }
            }

            fx = -1;
            fy = -1;
            return false;
        }

        private void PlaceInBagGrid(byte[] raw, ItemDefinition def, byte dur, int level, int gx, int gy, int iw, int ih)
        {
            var bagItem = new InventoryItem(def, new Point(gx, gy), raw, dur, level);
            _bagItems.Add(bagItem);
            for (int dy = 0; dy < ih; dy++)
                for (int dx = 0; dx < iw; dx++)
                    _bagGrid[gx + dx, gy + dy] = bagItem;
        }

        private void SyncBounds()
        {
            Rectangle b = ComputeVirtualBounds(UiScaler.VirtualSize);
            X = b.X;
            Y = b.Y;
            ViewSize = new Point(b.Width, b.Height);
            ControlSize = ViewSize;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            SyncBounds();
        }

        private PanelLayout ComputePixelLayout(Rectangle pPanel)
        {
            PanelLayout l = default;
            l.Panel = pPanel;

            float sx = pPanel.Width / MobileHudMetrics.BagPanelRefWidth;
            float sy = pPanel.Height / MobileHudMetrics.BagPanelRefHeight;

            int Rx(float refX) => pPanel.X + (int)MathF.Round((refX - MobileHudMetrics.BagPanelRefX) * sx);
            int Ry(float refY) => pPanel.Y + (int)MathF.Round((refY - MobileHudMetrics.BagPanelRefY) * sy);
            int Rw(float w) => Math.Max(8, (int)MathF.Round(w * sx));
            int Rh(float h) => Math.Max(8, (int)MathF.Round(h * sy));

            l.Header = new Rectangle(pPanel.X, pPanel.Y, pPanel.Width, Rh(82f));

            // 3-row equipment layout matching anh-tui.png (2155..2712, y=15..1272):
            // Row 1: Pet (8), Helm (2), Wings (7)
            int sq = Rw(104f);
            int sqH = Rh(104f);
            int wingW = Rw(152f);
            int petX = Rx(2204f);
            int helmX = Rx(2382f);
            int wingX = Rx(2512f);
            int row1Y = Ry(112f);
            l.Slot8Pet = new Rectangle(petX, row1Y, sq, sqH);
            l.Slot2Helm = new Rectangle(helmX, row1Y, sq, sqH);
            l.Slot7Wings = new Rectangle(wingX, row1Y, wingW, sqH);

            // Row 2: Weapon (0, tall left), Pendant (9, small), Armor (3), Shield (1, tall right)
            int tallW = Rw(112f);
            int tallH = Rh(196f);
            int smallW = Rw(56f);
            int smallH = Rh(56f);
            int row2Y = Ry(240f);
            int armorW = Rw(112f);
            int armorH = Rh(162f);
            int row2CenterX = pPanel.Center.X;
            l.Slot3Armor = new Rectangle(row2CenterX - armorW / 2, row2Y + Rh(12f), armorW, armorH);
            l.Slot9Pendant = new Rectangle(l.Slot3Armor.X - Rw(10f) - smallW, row2Y + Rh(14f), smallW, smallH);
            l.Slot0Weapon = new Rectangle(petX - Rw(8f), row2Y, tallW, tallH);
            l.Slot1Shield = new Rectangle(pPanel.Right - Rw(40f) - tallW, row2Y, tallW, tallH);

            // Row 3: Gloves (5), Ring L (10, small), Pants (4), Ring R (11, small), Boots (6)
            int row3Y = Ry(458f);
            int botBoxW = Rw(100f);
            int botBoxH = Rh(106f);
            l.Slot4Pants = new Rectangle(row2CenterX - botBoxW / 2, row3Y, botBoxW, botBoxH);
            l.Slot10RingL = new Rectangle(l.Slot4Pants.X - Rw(8f) - smallW, row3Y + Rh(6f), smallW, smallH);
            l.Slot11RingR = new Rectangle(l.Slot4Pants.Right + Rw(8f), row3Y + Rh(6f), smallW, smallH);
            l.Slot5Gloves = new Rectangle(petX - Rw(6f), row3Y, botBoxW, botBoxH);
            l.Slot6Boots = new Rectangle(pPanel.Right - Rw(42f) - botBoxW, row3Y, botBoxW, botBoxH);

            // 8x8 inventory grid (x=2191..2672, y=593..1071, cell ~58px)
            int gridX = Rx(MobileHudMetrics.BagPanelGridRefX);
            int gridY = Ry(MobileHudMetrics.BagPanelGridRefY);
            int gridW = Rw(MobileHudMetrics.BagPanelGridRefRight - MobileHudMetrics.BagPanelGridRefX);
            int gridH = Rh(MobileHudMetrics.BagPanelGridRefBottom - MobileHudMetrics.BagPanelGridRefY);
            l.StepX = Math.Max(10, gridW / InventoryControl.Columns);
            l.StepY = Math.Max(10, gridH / InventoryControl.Rows);
            int gapX = Math.Max(1, (int)MathF.Round(2f * sx));
            int gapY = Math.Max(1, (int)MathF.Round(2f * sy));
            l.CellW = Math.Max(8, l.StepX - gapX);
            l.CellH = Math.Max(8, l.StepY - gapY);
            l.GridRect = new Rectangle(
                gridX,
                gridY,
                l.StepX * InventoryControl.Columns - gapX,
                l.StepY * InventoryControl.Rows - gapY);

            // Zen bar with coin icon: y=1084..1145 (2778x1284 reference)
            int zenTop = Ry(1084f);
            int zenH = Rh(1145f - 1084f);
            l.ZenBar = new Rectangle(gridX, zenTop, l.GridRect.Width, zenH);
            int coinSize = Math.Max(18, Math.Min(l.ZenBar.Height - 6, Rw(48f)));
            l.ZenCoin = new Rectangle(l.ZenBar.X + Rw(8f), l.ZenBar.Y + (l.ZenBar.Height - coinSize) / 2, coinSize, coinSize);

            // Transient status message strip just above grid
            l.StatusRect = new Rectangle(gridX, Ry(564f), l.GridRect.Width, Rh(28f));

            // 4 bottom buttons: y=1163..1236, exact reference X coordinates:
            // X: 2197..2289 | Hammer: 2305..2397 | Chest: 2416..2505 | +: 2526..2615
            int btnY = Ry(1163f);
            int btnH = Rh(1236f - 1163f);
            l.BtnClose = new Rectangle(Rx(2197f), btnY, Rw(2289f - 2197f), btnH);
            l.BtnRepair = new Rectangle(Rx(2305f), btnY, Rw(2397f - 2305f), btnH);
            l.BtnVault = new Rectangle(Rx(2416f), btnY, Rw(2505f - 2416f), btnH);
            l.BtnExpand = new Rectangle(Rx(2526f), btnY, Rw(2615f - 2526f), btnH);

            // Item detail popup positioned to the LEFT of the panel and clamped to viewport
            int screenW = Math.Max(1, (int)MathF.Round(UiScaler.ActualSize.X));
            int screenH = Math.Max(1, (int)MathF.Round(UiScaler.ActualSize.Y));
            int popW = Math.Min(Math.Max(220, Rw(430f)), Math.Max(200, pPanel.X - 24));
            int popH = Math.Min(Math.Max(220, Rh(560f)), Math.Max(200, screenH - 32));
            int popX = Math.Clamp(pPanel.X - popW - Math.Max(8, Rw(18f)), 8, Math.Max(8, screenW - popW - 8));
            int popY = Math.Clamp(pPanel.Center.Y - popH / 2, 12, Math.Max(12, screenH - popH - 12));
            l.PopupRect = new Rectangle(popX, popY, popW, popH);

            int popPad = Math.Max(10, Rw(20f));
            int popBtnH = Math.Max(34, Rh(64f));
            int popBtnGap = Math.Max(8, Rw(14f));
            int popBtnY = l.PopupRect.Bottom - popPad - popBtnH;
            int halfBtnW = (l.PopupRect.Width - popPad * 2 - popBtnGap) / 2;
            l.PopupActionBtn = new Rectangle(l.PopupRect.X + popPad, popBtnY, halfBtnW, popBtnH);
            l.PopupCloseBtn = new Rectangle(l.PopupActionBtn.Right + popBtnGap, popBtnY, l.PopupRect.Width - popPad * 2 - halfBtnW - popBtnGap, popBtnH);

            // Confirmation dialog centered left of panel (or viewport center if narrow)
            int cfW = Math.Min(Math.Max(260, Rw(480f)), Math.Max(220, screenW - 24));
            int cfH = Math.Min(Math.Max(170, Rh(260f)), Math.Max(150, screenH - 24));
            int cfX = pPanel.X > cfW + 30 ? pPanel.X - cfW - Rw(20f) : (screenW - cfW) / 2;
            cfX = Math.Clamp(cfX, 8, Math.Max(8, screenW - cfW - 8));
            int cfY = Math.Clamp((screenH - cfH) / 2, 12, Math.Max(12, screenH - cfH - 12));
            l.ConfirmRect = new Rectangle(cfX, cfY, cfW, cfH);
            int cfBtnH = Math.Max(34, Rh(60f));
            int cfBtnY = l.ConfirmRect.Bottom - popPad - cfBtnH;
            int cfHalfW = (l.ConfirmRect.Width - popPad * 2 - popBtnGap) / 2;
            l.ConfirmOkBtn = new Rectangle(l.ConfirmRect.X + popPad, cfBtnY, cfHalfW, cfBtnH);
            l.ConfirmCancelBtn = new Rectangle(l.ConfirmOkBtn.Right + popBtnGap, cfBtnY, l.ConfirmRect.Width - popPad * 2 - cfHalfW - popBtnGap, cfBtnH);

            return l;
        }

        private HitResult HitTestPixel(Point p, in PanelLayout l)
        {
            if (_confirmKind != ConfirmKind.None)
            {
                if (l.ConfirmOkBtn.Contains(p))
                    return new HitResult(HitKind.ConfirmOk);
                if (l.ConfirmCancelBtn.Contains(p))
                    return new HitResult(HitKind.ConfirmCancel);
                return new HitResult(HitKind.None);
            }

            if (_selectedItem != null && l.PopupRect.Contains(p))
            {
                if (l.PopupCloseBtn.Contains(p))
                    return new HitResult(HitKind.PopupClose);
                if ((_selectedCanUse || _selectedCanEquipToggle || _selectedIsJewel) && l.PopupActionBtn.Contains(p))
                    return new HitResult(HitKind.PopupAction);
                return new HitResult(HitKind.None);
            }

            if (l.BtnClose.Contains(p))
                return new HitResult(HitKind.BtnClose);
            if (l.BtnRepair.Contains(p))
                return new HitResult(HitKind.BtnRepair);
            if (l.BtnVault.Contains(p))
                return new HitResult(HitKind.BtnVault);
            if (l.BtnExpand.Contains(p))
                return new HitResult(HitKind.BtnExpand);

            for (int i = 0; i < AllEquipSlots.Length; i++)
            {
                byte slotId = AllEquipSlots[i];
                if (l.GetEquipSlot(slotId).Contains(p))
                    return new HitResult(HitKind.EquipSlot, slotId);
            }

            if (l.GridRect.Contains(p) && l.StepX > 0 && l.StepY > 0)
            {
                int col = (p.X - l.GridRect.X) / l.StepX;
                int row = (p.Y - l.GridRect.Y) / l.StepY;
                if (col >= 0 && col < InventoryControl.Columns && row >= 0 && row < InventoryControl.Rows)
                {
                    int cellSlot = GetActivePageOffset() + row * InventoryControl.Columns + col;
                    return new HitResult(HitKind.GridCell, cellSlot);
                }
            }

            return new HitResult(HitKind.None);
        }

        private bool IsDraggableHit(HitResult hit, out InventoryItem? item, out byte slot, out bool fromEquip)
        {
            item = null;
            slot = 0;
            fromEquip = false;
            if (_confirmKind != ConfirmKind.None || _repairMode || _upgradeJewelSlot.HasValue)
                return false;

            if (hit.Kind == HitKind.EquipSlot)
            {
                byte s = (byte)hit.Value;
                if (_equippedItems.TryGetValue(s, out var eq) && eq != null)
                {
                    item = eq;
                    slot = s;
                    fromEquip = true;
                    return true;
                }
            }
            else if (hit.Kind == HitKind.GridCell)
            {
                int pageOffset = GetActivePageOffset();
                if (InventoryGridHelper.TrySlotToGrid(hit.Value, pageOffset, out int col, out int row))
                {
                    var bag = _bagGrid[col, row];
                    if (bag != null && InventoryGridHelper.TryGridToSlot(bag.GridPosition.X, bag.GridPosition.Y, pageOffset, out byte actualSlot))
                    {
                        item = bag;
                        slot = actualSlot;
                        fromEquip = false;
                        return true;
                    }
                }
            }

            return false;
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible)
                return;

            _lastGameTime = gameTime;
            double dt = gameTime.ElapsedGameTime.TotalSeconds;
            _totalSeconds += dt;
            SyncBounds();

            if (_statusTimer > 0)
            {
                _statusTimer -= dt;
                if (_statusTimer <= 0)
                    _statusMessage = string.Empty;
            }

            if (_upgradeInFlight)
            {
                _upgradeInFlightTimer -= dt;
                if (_upgradeInFlightTimer <= 0)
                {
                    _upgradeInFlight = false;
                    SetStatus("Hết thời gian chờ phản hồi từ máy chủ.", isError: true);
                }
            }

            if (_inventoryDirty)
                RefreshInventoryCache();

            if (TextFieldControl.ShouldBlockGameTouch)
            {
                _activeTouchId = null;
                _pressedHit = default;
                _touchStartedInside = false;
                CancelDrag();
                return;
            }

            Rectangle pPanel = ComputeActualBounds(UiScaler.VirtualSize);
            PanelLayout layout = ComputePixelLayout(pPanel);
            float scale = pPanel.Height / MobileHudMetrics.BagPanelRefHeight;
            float dragThreshold = MathF.Max(8f, DragStartThresholdRefPx * scale);

            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            MouseState mouse = Mouse.GetState();
            bool mouseLeft = mouse.LeftButton == ButtonState.Pressed;

            if (touches.Count > 0)
            {
                if (_activeTouchId.HasValue)
                {
                    if (_touchStartedInside)
                        MobileInputGuard.ConsumeFrame(Scene);

                    bool foundActive = false;
                    Point activePt = _currentPointerPt;
                    for (int i = 0; i < touches.Count; i++)
                    {
                        if (touches[i].Id == _activeTouchId.Value)
                        {
                            Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touches[i].Position);
                            Vector2 aPos = UiScaler.ToActual(vPos);
                            activePt = new Point((int)MathF.Round(aPos.X), (int)MathF.Round(aPos.Y));
                            foundActive = touches[i].State is TouchLocationState.Pressed or TouchLocationState.Moved;
                            break;
                        }
                    }

                    if (foundActive)
                    {
                        _currentPointerPt = activePt;
                        if (_touchStartedInside)
                            UpdatePointerHold(dt, dragThreshold, in layout);
                    }
                    else
                    {
                        _currentPointerPt = activePt;
                        if (_touchStartedInside)
                        {
                            HandlePointerUp(activePt, in layout);
                            MobileInputGuard.ConsumeTouchUntilRelease(_activeTouchId.Value, Scene);
                        }
                        else if ((_selectedItem != null || _upgradeJewelSlot.HasValue) &&
                                 !layout.PopupRect.Contains(activePt) &&
                                 !layout.ConfirmRect.Contains(activePt) &&
                                 !pPanel.Contains(activePt))
                        {
                            ClearSelection();
                            ExitUpgradeMode();
                            MobileInputGuard.ConsumeTouchUntilRelease(_activeTouchId.Value, Scene);
                        }

                        _activeTouchId = null;
                        _pressedHit = default;
                        _touchStartedInside = false;
                        CancelDrag();
                    }
                }
                else
                {
                    for (int i = 0; i < touches.Count; i++)
                    {
                        TouchLocation touch = touches[i];
                        if (touch.State != TouchLocationState.Pressed)
                            continue;
                        if (MobileInputGuard.IsTouchBlocked(touch.Id))
                            continue;

                        Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);
                        Vector2 aPos = UiScaler.ToActual(vPos);
                        Point pt = new((int)MathF.Round(aPos.X), (int)MathF.Round(aPos.Y));
                        bool insidePanel = pPanel.Contains(pt);
                        bool insidePopup = _selectedItem != null && layout.PopupRect.Contains(pt);
                        bool insideConfirm = _confirmKind != ConfirmKind.None && layout.ConfirmRect.Contains(pt);

                        if (insidePanel || insidePopup || insideConfirm)
                        {
                            _activeTouchId = touch.Id;
                            _touchStartedInside = true;
                            _pressStartPt = pt;
                            _currentPointerPt = pt;
                            _pressElapsed = 0;
                            _pressedHit = HitTestPixel(pt, in layout);
                            MobileInputGuard.ConsumeFrame(Scene);
                            break;
                        }
                        else if (_selectedItem != null || _upgradeJewelSlot.HasValue || _confirmKind != ConfirmKind.None)
                        {
                            _activeTouchId = touch.Id;
                            _touchStartedInside = false;
                            _pressedHit = default;
                            MobileInputGuard.ConsumeFrame(Scene);
                            break;
                        }
                    }
                }

                _prevMouseLeftDown = false;
            }
            else
            {
                if (_activeTouchId.HasValue)
                {
                    _activeTouchId = null;
                    _pressedHit = default;
                    _touchStartedInside = false;
                    CancelDrag();
                }

                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                Vector2 aPos = UiScaler.ToActual(vPos);
                Point pt = new((int)MathF.Round(aPos.X), (int)MathF.Round(aPos.Y));
                bool insidePanel = pPanel.Contains(pt);
                bool insidePopup = _selectedItem != null && layout.PopupRect.Contains(pt);
                bool insideConfirm = _confirmKind != ConfirmKind.None && layout.ConfirmRect.Contains(pt);

                if (insidePanel || insidePopup || insideConfirm || _isDragging)
                    MobileInputGuard.ConsumeFrame(Scene);

                if (mouseLeft && !_prevMouseLeftDown)
                {
                    if (insidePanel || insidePopup || insideConfirm)
                    {
                        _touchStartedInside = true;
                        _pressStartPt = pt;
                        _currentPointerPt = pt;
                        _pressElapsed = 0;
                        _pressedHit = HitTestPixel(pt, in layout);
                    }
                    else if (_selectedItem != null || _upgradeJewelSlot.HasValue || _confirmKind != ConfirmKind.None)
                    {
                        _touchStartedInside = false;
                        _pressedHit = default;
                    }
                }
                else if (mouseLeft && _prevMouseLeftDown && _touchStartedInside)
                {
                    _currentPointerPt = pt;
                    UpdatePointerHold(dt, dragThreshold, in layout);
                }
                else if (!mouseLeft && _prevMouseLeftDown)
                {
                    if (_touchStartedInside)
                    {
                        HandlePointerUp(pt, in layout);
                        MobileInputGuard.ConsumeMouseUntilRelease(Scene);
                    }
                    else if ((_selectedItem != null || _upgradeJewelSlot.HasValue) &&
                             !insidePanel && !insidePopup && !insideConfirm)
                    {
                        ClearSelection();
                        ExitUpgradeMode();
                        MobileInputGuard.ConsumeMouseUntilRelease(Scene);
                    }
                    _pressedHit = default;
                    _touchStartedInside = false;
                    CancelDrag();
                }

                _prevMouseLeftDown = mouseLeft;
            }
        }

        private void UpdatePointerHold(double dt, float dragThreshold, in PanelLayout l)
        {
            _pressElapsed += dt;
            if (!_isDragging)
            {
                float dist = Vector2.Distance(_pressStartPt.ToVector2(), _currentPointerPt.ToVector2());
                if ((_pressElapsed >= DragHoldSeconds || dist >= dragThreshold) &&
                    IsDraggableHit(_pressedHit, out var item, out byte slot, out bool fromEquip) &&
                    item != null)
                {
                    _isDragging = true;
                    _dragItem = item;
                    _dragSourceSlot = slot;
                    _dragFromEquipped = fromEquip;
                    _dragQuickSlotCandidate = !fromEquip && item.Definition?.IsConsumable() == true && !item.Definition.IsJewel();
                    ClearSelection();
                }
            }

            if (_isDragging && _dragQuickSlotCandidate && QuickSlotHitTestProvider != null)
            {
                SetHoverQuickSlot(QuickSlotHitTestProvider(_currentPointerPt));
            }
            else
            {
                SetHoverQuickSlot(-1);
            }
        }

        private void HandlePointerUp(Point pt, in PanelLayout l)
        {
            if (_isDragging && _dragItem != null)
            {
                HandleDragDrop(pt, in l);
                CancelDrag();
                return;
            }

            HandleReleaseAt(pt, in l);
        }

        private void HandleDragDrop(Point pt, in PanelLayout l)
        {
            var item = _dragItem;
            if (item == null)
                return;

            // 1. Check drop onto one of the 4 left potion quick slots.
            if (_dragQuickSlotCandidate && QuickSlotHitTestProvider != null)
            {
                int quickIdx = QuickSlotHitTestProvider(pt);
                if (quickIdx >= 0)
                {
                    QuickSlotAssignRequested?.Invoke(quickIdx, _dragSourceSlot, item);
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    SetStatus($"Đã gán {item.Definition.Name} vào ô nhanh {quickIdx + 1}.", isError: false);
                    return;
                }
            }

            var state = (_networkManager ?? MuGame.Network)?.GetCharacterState();
            if (state == null)
                return;

            bool isUpgradeJewel = item.Definition?.IsUpgradeJewel() == true;
            bool isChaosOnlyJewel = item.Definition != null && item.Definition.IsJewel() && !isUpgradeJewel;

            // 2. Drop onto an equipment slot (equip or jewel upgrade).
            for (int i = 0; i < AllEquipSlots.Length; i++)
            {
                byte targetEquipSlot = AllEquipSlots[i];
                if (!l.GetEquipSlot(targetEquipSlot).Contains(pt))
                    continue;

                if (isUpgradeJewel || isChaosOnlyJewel)
                {
                    if (_equippedItems.TryGetValue(targetEquipSlot, out var eqTarget) && eqTarget != null)
                        AttemptJewelUpgrade(_dragSourceSlot, item, targetEquipSlot, eqTarget);
                    return;
                }

                if (_dragFromEquipped && _dragSourceSlot == targetEquipSlot)
                    return;

                TryEquipToSpecificSlot(_dragSourceSlot, item, targetEquipSlot);
                return;
            }

            // 3. Drop onto the 8x8 bag grid (move / swap / unequip / jewel upgrade).
            if (l.GridRect.Contains(pt) && l.StepX > 0 && l.StepY > 0)
            {
                int col = (pt.X - l.GridRect.X) / l.StepX;
                int row = (pt.Y - l.GridRect.Y) / l.StepY;
                int pageOffset = GetActivePageOffset();
                if (!InventoryGridHelper.TryGridToSlot(col, row, pageOffset, out byte targetSlot))
                    return;

                // If dropping a jewel directly onto another item in the bag, trigger upgrade flow.
                if (isUpgradeJewel || isChaosOnlyJewel)
                {
                    var targetItem = _bagGrid[col, row];
                    if (targetItem != null &&
                        InventoryGridHelper.TryGridToSlot(targetItem.GridPosition.X, targetItem.GridPosition.Y, pageOffset, out byte tSlot) &&
                        tSlot != _dragSourceSlot)
                    {
                        AttemptJewelUpgrade(_dragSourceSlot, item, tSlot, targetItem);
                        return;
                    }
                }

                if (_dragFromEquipped)
                {
                    TryUnequipToSpecificSlot(_dragSourceSlot, item, targetSlot, pageOffset);
                }
                else
                {
                    TryMoveOrSwapBagItem(_dragSourceSlot, item, targetSlot, pageOffset);
                }
            }

            // Any drop outside valid targets simply returns item to its original slot (never destroys/drops!).
        }

        private void HandleReleaseAt(Point pt, in PanelLayout l)
        {
            HitResult released = HitTestPixel(pt, in l);
            if (released.Kind != _pressedHit.Kind || released.Value != _pressedHit.Value)
                return;

            switch (released.Kind)
            {
                case HitKind.ConfirmOk:
                    ExecuteConfirmOk();
                    return;

                case HitKind.ConfirmCancel:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    ClearConfirm();
                    return;

                case HitKind.BtnClose:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    HidePanel();
                    return;

                case HitKind.BtnRepair:
                    _repairMode = !_repairMode;
                    ExitUpgradeMode();
                    ClearSelection();
                    ClearConfirm();
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    SetStatus(_repairMode ? "Chế độ sửa đồ: chạm vào vật phẩm hỏng." : "Đã tắt chế độ sửa đồ.", isError: false);
                    return;

                case HitKind.BtnVault:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    if (MuGame.AppSettings?.OfflineMode == true)
                    {
                        SetStatus("Kho đồ chưa khả dụng ở chế độ offline.", isError: true);
                        return;
                    }
                    HidePanel();
                    VaultControl.Instance?.ToggleWindow();
                    return;

                case HitKind.BtnExpand:
                    _extendedPage = !_extendedPage;
                    ExitUpgradeMode();
                    ClearSelection();
                    ClearConfirm();
                    _inventoryDirty = true;
                    RefreshInventoryCache();
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    SetStatus(_extendedPage ? "Túi mở rộng" : "Túi chính", isError: false);
                    return;

                case HitKind.EquipSlot:
                    {
                        byte slotId = (byte)released.Value;
                        if (_equippedItems.TryGetValue(slotId, out var eqItem))
                        {
                            if (_repairMode)
                            {
                                PromptRepairItem(slotId, eqItem);
                                return;
                            }

                            if (_upgradeJewelSlot.HasValue && _upgradeJewelItem != null)
                            {
                                AttemptJewelUpgrade(_upgradeJewelSlot.Value, _upgradeJewelItem, slotId, eqItem);
                                ExitUpgradeMode();
                                return;
                            }

                            HandleItemTap(eqItem, slotId, isEquipped: true);
                        }
                        else
                        {
                            ClearSelection();
                            ExitUpgradeMode();
                        }
                        return;
                    }

                case HitKind.GridCell:
                    {
                        int cellSlot = released.Value;
                        int pageOffset = GetActivePageOffset();
                        if (InventoryGridHelper.TrySlotToGrid(cellSlot, pageOffset, out int col, out int row))
                        {
                            var item = _bagGrid[col, row];
                            if (item != null &&
                                InventoryGridHelper.TryGridToSlot(item.GridPosition.X, item.GridPosition.Y, pageOffset, out byte actualSlot))
                            {
                                if (_repairMode)
                                {
                                    PromptRepairItem(actualSlot, item);
                                    return;
                                }

                                if (_upgradeJewelSlot.HasValue && _upgradeJewelItem != null)
                                {
                                    if (actualSlot != _upgradeJewelSlot.Value)
                                        AttemptJewelUpgrade(_upgradeJewelSlot.Value, _upgradeJewelItem, actualSlot, item);
                                    ExitUpgradeMode();
                                    return;
                                }

                                HandleItemTap(item, actualSlot, isEquipped: false);
                            }
                            else
                            {
                                ClearSelection();
                                ExitUpgradeMode();
                            }
                        }
                        return;
                    }

                case HitKind.PopupClose:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    ClearSelection();
                    return;

                case HitKind.PopupAction:
                    ExecuteSelectedItemAction();
                    return;
            }
        }

        private void HandleItemTap(InventoryItem item, byte slotIndex, bool isEquipped)
        {
            bool isDoubleTap = slotIndex == _lastTapSlot &&
                               isEquipped == _lastTapEquipped &&
                               (_totalSeconds - _lastTapTime) <= DoubleTapWindowSeconds;

            _lastTapTime = _totalSeconds;
            _lastTapSlot = slotIndex;
            _lastTapEquipped = isEquipped;

            if (!isDoubleTap)
            {
                // Single tap: immediately show info popup.
                SelectItem(item, slotIndex, isEquipped);
                return;
            }

            // Double tap within 300ms: close popup and execute primary action.
            _lastTapTime = -10.0;
            ClearSelection();

            bool isJewel = item.Definition?.IsJewel() == true;
            if (isJewel)
            {
                BeginJewelUpgradeMode(slotIndex, item);
                return;
            }

            var def = item.Definition;
            bool isConsumable = !isEquipped && def != null && def.IsConsumable();
            if (isConsumable)
            {
                var inv = _inventoryControl ?? InventoryControl.Instance;
                if (inv != null)
                {
                    inv.ConsumeInventorySlot(slotIndex, def);
                    SetStatus($"Đã dùng: {def!.Name}", isError: false);
                    _inventoryDirty = true;
                    RefreshInventoryCache();
                }
                return;
            }

            var invCtrl = _inventoryControl ?? InventoryControl.Instance;
            if (invCtrl == null)
            {
                SetStatus("Chưa sẵn sàng dữ liệu túi đồ.", isError: true);
                return;
            }

            bool ok = invCtrl.TryToggleEquipItem(slotIndex, GetActivePageOffset(), out string msg);
            SetStatus(msg, !ok);
            _inventoryDirty = true;
            RefreshInventoryCache();
        }

        private void BeginJewelUpgradeMode(byte jewelSlot, InventoryItem jewelItem)
        {
            if (jewelItem.Definition?.IsUpgradeJewel() != true)
            {
                SetStatus("Ngọc này chỉ dùng ở máy Chaos, không thể nâng cấp trực tiếp.", isError: true);
                return;
            }

            if (MuGame.AppSettings?.OfflineMode == true)
            {
                SetStatus("Nâng cấp bằng ngọc chưa khả dụng ở chế độ offline (chưa có bảng tỉ lệ từ server).", isError: true);
                return;
            }

            _upgradeJewelSlot = jewelSlot;
            _upgradeJewelItem = jewelItem;
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            SetStatus($"Chế độ nâng cấp ({jewelItem.Definition.Name}): chạm vật phẩm đích.", isError: false);
        }

        private void AttemptJewelUpgrade(byte jewelSlot, InventoryItem jewelItem, byte targetSlot, InventoryItem targetItem)
        {
            if (jewelItem.Definition?.IsUpgradeJewel() != true)
            {
                SetStatus("Ngọc này chỉ dùng ở máy Chaos, không thể nâng cấp trực tiếp.", isError: true);
                return;
            }

            if (!IsEligibleUpgradeTarget(jewelItem, targetItem))
            {
                SetStatus("Vật phẩm này không thể nâng cấp bằng ngọc đã chọn.", isError: true);
                return;
            }

            if (MuGame.AppSettings?.OfflineMode == true)
            {
                SetStatus("Nâng cấp bằng ngọc chưa khả dụng ở chế độ offline (chưa có bảng tỉ lệ từ server).", isError: true);
                return;
            }

            if (_upgradeInFlight)
            {
                SetStatus("Đang chờ phản hồi nâng cấp từ máy chủ...", isError: true);
                return;
            }

            // Online mode: ask confirmation before sending (server decides actual rate/outcome/downgrade).
            _confirmKind = ConfirmKind.JewelUpgrade;
            _confirmJewelSlot = jewelSlot;
            _confirmTargetSlot = targetSlot;
            _confirmTitle = $"Dùng {jewelItem.Definition.Name}?";
            _confirmBody = $"Áp dụng lên {targetItem.Definition.Name} +{targetItem.Details.Level}.\nMáy chủ quyết định tỉ lệ & kết quả (có thể thất bại/tụt cấp).";
        }

        private static bool IsEligibleUpgradeTarget(InventoryItem jewelItem, InventoryItem? target)
        {
            if (target?.Definition == null)
                return false;

            if (target.Definition.IsJewel() || target.Definition.IsConsumable())
                return false;

            // Equippable gear / weapons / armor / shields / wings (groups 0..12 non-consumable)
            return target.Definition.Group is >= 0 and <= 12;
        }

        private void TryEquipToSpecificSlot(byte sourceSlot, InventoryItem item, byte targetEquipSlot)
        {
            var network = _networkManager ?? MuGame.Network;
            var state = network?.GetCharacterState();
            if (state == null)
                return;

            var def = item.Definition;
            if (def == null)
                return;

            if (!ItemUiHelper.CanEquipItem(def, item.Details, state, out string reqReason))
            {
                SetStatus(reqReason, isError: true);
                return;
            }

            bool isValidSlot = InventoryControl.TryResolveEquipSlot(def, _equippedItems, state.Class, out byte resolvedSlot) &&
                               (resolvedSlot == targetEquipSlot ||
                                (def.Group is >= 0 and <= 3 && !def.TwoHanded && InventoryControl.CanClassDualWield(state.Class) && targetEquipSlot is 0 or 1) ||
                                (targetEquipSlot is 10 or 11 && resolvedSlot is 10 or 11));
            if (!isValidSlot)
            {
                SetStatus("Không thể mặc vật phẩm vào ô này.", isError: true);
                return;
            }

            bool isOffline = MuGame.AppSettings?.OfflineMode == true;
            var allItems = state.GetInventoryItems();
            if (isOffline)
            {
                if (allItems.TryGetValue(targetEquipSlot, out var existingRaw) && existingRaw != null)
                {
                    var (ew, eh) = InventoryGridHelper.GetItemSize(existingRaw);
                    int srcPage = sourceSlot >= InventoryControl.ExtendedSlotOffsetConstant
                        ? InventoryControl.ExtendedSlotOffsetConstant
                        : InventoryControl.InventorySlotOffsetConstant;
                    int srcMaxRows = InventoryGridHelper.GetUnlockedRowsForPage(srcPage, state.InventoryExpansionState);
                    var sizeList = BuildSizeEntries(allItems);

                    byte destForOld = sourceSlot;
                    if (!InventoryGridHelper.CanPlaceItem(sizeList, srcPage, srcMaxRows, sourceSlot, ew, eh, sourceSlot))
                    {
                        int mainRows = InventoryGridHelper.GetUnlockedRowsForPage(InventoryGridHelper.MainOffset, state.InventoryExpansionState);
                        int extRows = InventoryGridHelper.GetUnlockedRowsForPage(InventoryGridHelper.ExtendedOffset, state.InventoryExpansionState);
                        if (!InventoryGridHelper.TryFindFirstFreeSlot(sizeList, InventoryGridHelper.MainOffset, mainRows, ew, eh, sourceSlot, out destForOld) &&
                            !InventoryGridHelper.TryFindFirstFreeSlot(sizeList, InventoryGridHelper.ExtendedOffset, extRows, ew, eh, sourceSlot, out destForOld))
                        {
                            SetStatus("Túi đồ không đủ chỗ để đổi.", isError: true);
                            return;
                        }
                    }

                    state.RemoveInventoryItem(sourceSlot);
                    state.RemoveInventoryItem(targetEquipSlot);
                    state.AddOrUpdateInventoryItem(targetEquipSlot, item.RawData);
                    state.AddOrUpdateInventoryItem(destForOld, existingRaw);
                }
                else
                {
                    state.RemoveInventoryItem(sourceSlot);
                    state.AddOrUpdateInventoryItem(targetEquipSlot, item.RawData);
                }

                MuGame.OfflineSaveService?.RequestAutoSave(state);
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _inventoryDirty = true;
                RefreshInventoryCache();
                SetStatus($"Đã mặc: {def.Name}", isError: false);
                return;
            }

            SendOnlineItemMove(network, state, sourceSlot, targetEquipSlot, item.RawData);
            SetStatus($"Đã gửi yêu cầu mặc: {def.Name}", isError: false);
        }

        private void TryUnequipToSpecificSlot(byte sourceEquipSlot, InventoryItem item, byte targetBagSlot, int pageOffset)
        {
            var network = _networkManager ?? MuGame.Network;
            var state = network?.GetCharacterState();
            if (state == null)
                return;

            var allItems = state.GetInventoryItems();
            int maxRows = InventoryGridHelper.GetUnlockedRowsForPage(pageOffset, state.InventoryExpansionState);
            var sizeList = BuildSizeEntries(allItems);
            int iw = Math.Max(1, item.Definition.Width);
            int ih = Math.Max(1, item.Definition.Height);

            if (!InventoryGridHelper.CanPlaceItem(sizeList, pageOffset, maxRows, targetBagSlot, iw, ih, sourceEquipSlot))
            {
                if (!InventoryGridHelper.TryFindFirstFreeSlot(sizeList, pageOffset, maxRows, iw, ih, sourceEquipSlot, out targetBagSlot))
                {
                    SetStatus("Túi đồ đã đầy.", isError: true);
                    return;
                }
            }

            if (MuGame.AppSettings?.OfflineMode == true)
            {
                state.RemoveInventoryItem(sourceEquipSlot);
                state.AddOrUpdateInventoryItem(targetBagSlot, item.RawData);
                MuGame.OfflineSaveService?.RequestAutoSave(state);
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _inventoryDirty = true;
                RefreshInventoryCache();
                SetStatus($"Đã tháo: {item.Definition.Name}", isError: false);
                return;
            }

            SendOnlineItemMove(network, state, sourceEquipSlot, targetBagSlot, item.RawData);
            SetStatus($"Đã gửi yêu cầu tháo: {item.Definition.Name}", isError: false);
        }

        private void TryMoveOrSwapBagItem(byte sourceSlot, InventoryItem item, byte targetSlot, int pageOffset)
        {
            var network = _networkManager ?? MuGame.Network;
            var state = network?.GetCharacterState();
            if (state == null)
                return;

            var allItems = state.GetInventoryItems();
            int maxRows = InventoryGridHelper.GetUnlockedRowsForPage(pageOffset, state.InventoryExpansionState);
            var sizeList = BuildSizeEntries(allItems);
            var plan = InventoryGridHelper.PlanMoveOrSwap(sizeList, sourceSlot, targetSlot, pageOffset, maxRows);

            if (plan.Kind == InventoryMoveKind.SameSlot)
                return;

            if (plan.Kind == InventoryMoveKind.Invalid)
            {
                SetStatus("Không thể đặt vật phẩm vào vị trí này.", isError: true);
                return;
            }

            if (MuGame.AppSettings?.OfflineMode == true)
            {
                if (plan.Kind == InventoryMoveKind.Move)
                {
                    state.RemoveInventoryItem(sourceSlot);
                    state.AddOrUpdateInventoryItem(targetSlot, item.RawData);
                }
                else if (plan.Kind == InventoryMoveKind.Swap &&
                         allItems.TryGetValue(plan.SwapItemSlot, out var swapRaw) &&
                         swapRaw != null)
                {
                    state.RemoveInventoryItem(sourceSlot);
                    state.RemoveInventoryItem(plan.SwapItemSlot);
                    state.AddOrUpdateInventoryItem(targetSlot, item.RawData);
                    state.AddOrUpdateInventoryItem(plan.SwapItemDestSlot, swapRaw);
                }

                MuGame.OfflineSaveService?.RequestAutoSave(state);
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _inventoryDirty = true;
                RefreshInventoryCache();
                return;
            }

            if (plan.Kind == InventoryMoveKind.Swap)
            {
                SetStatus("Hoán đổi trực tiếp cần ô trống khi chơi online.", isError: true);
                return;
            }

            SendOnlineItemMove(network, state, sourceSlot, targetSlot, item.RawData);
        }

        private static void SendOnlineItemMove(NetworkManager? network, CharacterState state, byte fromSlot, byte toSlot, byte[] rawData)
        {
            var svc = network?.GetCharacterService();
            if (svc == null || network == null)
                return;

            var version = network.TargetVersion;
            var raw = rawData ?? Array.Empty<byte>();
            state.StashPendingInventoryMove(fromSlot, toSlot);
            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                await svc.SendItemMoveRequestAsync(fromSlot, toSlot, version, raw);
                await System.Threading.Tasks.Task.Delay(1200);
                if (state.IsInventoryMovePending(fromSlot, toSlot))
                    MuGame.ScheduleOnMainThread(state.RaiseInventoryChanged);
            });
        }

        private List<KeyValuePair<byte, (int Width, int Height)>> BuildSizeEntries(IReadOnlyDictionary<byte, byte[]> allItems)
        {
            _bagSizesScratch.Clear();
            foreach (var kvp in allItems)
            {
                if (kvp.Value == null) continue;
                _bagSizesScratch.Add(new KeyValuePair<byte, (int, int)>(kvp.Key, InventoryGridHelper.GetItemSize(kvp.Value)));
            }
            return _bagSizesScratch;
        }

        private void SelectItem(InventoryItem item, byte slotIndex, bool isEquipped)
        {
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            _selectedItem = item;
            _selectedSlot = slotIndex;
            _selectedIsEquipped = isEquipped;
            _selectedTooltipLines = ItemUiHelper.BuildTooltipLines(item);

            bool isJewel = item.Definition?.IsJewel() == true;
            bool isConsumable = !isEquipped && item.Definition?.IsConsumable() == true && !isJewel;
            _selectedIsJewel = isJewel;
            _selectedCanUse = isConsumable;
            _selectedCanEquipToggle = !isConsumable && !isJewel;

            if (isJewel)
                _selectedActionLabel = item.Definition?.IsUpgradeJewel() == true ? "Nâng cấp" : "Máy Chaos";
            else if (isEquipped)
                _selectedActionLabel = "Tháo";
            else if (isConsumable)
                _selectedActionLabel = "Dùng";
            else
                _selectedActionLabel = "Mặc";
        }

        private void ExecuteSelectedItemAction()
        {
            if (_selectedItem == null)
                return;

            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");

            if (_selectedIsJewel)
            {
                byte jSlot = _selectedSlot;
                var jItem = _selectedItem;
                ClearSelection();
                BeginJewelUpgradeMode(jSlot, jItem);
                return;
            }

            var inv = _inventoryControl ?? InventoryControl.Instance;
            if (inv == null)
            {
                SetStatus("Chưa sẵn sàng dữ liệu túi đồ.", isError: true);
                return;
            }

            if (_selectedCanUse)
            {
                inv.ConsumeInventorySlot(_selectedSlot, _selectedItem.Definition);
                SetStatus($"Đã dùng: {_selectedItem.Definition.Name}", isError: false);
                ClearSelection();
                _inventoryDirty = true;
                RefreshInventoryCache();
                return;
            }

            bool ok = inv.TryToggleEquipItem(_selectedSlot, GetActivePageOffset(), out string msg);
            SetStatus(msg, !ok);
            ClearSelection();
            _inventoryDirty = true;
            RefreshInventoryCache();
        }

        private void PromptRepairItem(byte slotIndex, InventoryItem item)
        {
            SoundController.Instance?.PlayBuffer("Sound/iButton.wav");
            if (!ItemPriceCalculator.IsRepairable(item))
            {
                SetStatus("Vật phẩm này không thể sửa.", isError: true);
                return;
            }

            int maxDur = ItemUiHelper.CalculateMaxDurability(item.Definition, item.Details, item.Definition.Group == 5);
            if (item.Durability >= maxDur)
            {
                SetStatus("Độ bền đã đầy.", isError: false);
                return;
            }

            // Note: npcDiscount=false already includes the 2.5x self-repair multiplier.
            int repairCost = Math.Max(1, ItemPriceCalculator.CalculateRepairPrice(item, npcDiscount: false));
            _confirmKind = ConfirmKind.Repair;
            _confirmTargetSlot = slotIndex;
            _confirmRepairCost = repairCost;
            _confirmRepairMaxDur = maxDur;
            _confirmTitle = "Xác nhận sửa đồ";
            _confirmBody = $"{item.Definition.Name} ({item.Durability}/{maxDur})\nChi phí: {repairCost.ToString("#,##0", ViNumberFormat)} Zen";
        }

        private void ExecuteConfirmOk()
        {
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            var kind = _confirmKind;
            byte targetSlot = _confirmTargetSlot;
            byte jewelSlot = _confirmJewelSlot;
            int repairCost = _confirmRepairCost;
            int maxDur = _confirmRepairMaxDur;
            ClearConfirm();

            if (kind == ConfirmKind.Repair)
            {
                ExecuteRepairConfirmed(targetSlot, repairCost, maxDur);
            }
            else if (kind == ConfirmKind.JewelUpgrade)
            {
                ExecuteOnlineJewelUpgrade(jewelSlot, targetSlot);
            }
        }

        private void ExecuteRepairConfirmed(byte slotIndex, int repairCost, int maxDur)
        {
            var state = (_networkManager ?? MuGame.Network)?.GetCharacterState();
            if (state == null)
                return;

            bool isOffline = MuGame.AppSettings?.OfflineMode == true;
            if (!isOffline)
            {
                if (state.InventoryZen < (uint)Math.Max(0, repairCost))
                {
                    SetStatus("Không đủ Zen để sửa đồ.", isError: true);
                    return;
                }

                var svc = (_networkManager ?? MuGame.Network)?.GetCharacterService();
                if (svc != null)
                {
                    _ = svc.SendRepairItemRequestAsync(slotIndex, isSelfRepair: true);
                    SetStatus("Đã gửi yêu cầu sửa đồ.", isError: false);
                }
                else
                {
                    SetStatus("Chưa kết nối máy chủ.", isError: true);
                }
                return;
            }

            bool ok = ItemPriceCalculator.TryRepairItemOffline(state, slotIndex, isSelfRepair: true, out _, out string message);
            if (ok)
            {
                MuGame.OfflineSaveService?.RequestAutoSave(state);
                _inventoryDirty = true;
                RefreshInventoryCache();
            }
            SetStatus(message, isError: !ok);
        }

        private void ExecuteOnlineJewelUpgrade(byte jewelSlot, byte targetSlot)
        {
            var network = _networkManager ?? MuGame.Network;
            var svc = network?.GetCharacterService();
            if (svc == null)
            {
                SetStatus("Chưa kết nối máy chủ.", isError: true);
                return;
            }

            if (_upgradeInFlight)
                return;

            _upgradeInFlight = true;
            _upgradeInFlightTimer = OnlineUpgradeTimeoutSeconds;
            SetStatus("Đang gửi yêu cầu nâng cấp...", isError: false);

            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    await svc.SendConsumeItemRequestAsync(jewelSlot, targetSlot);
                }
                catch
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        _upgradeInFlight = false;
                        SetStatus("Lỗi gửi yêu cầu nâng cấp (đã giữ nguyên vật phẩm).", isError: true);
                    });
                }
            });
        }

        private void SetStatus(string? message, bool isError)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            _statusMessage = message;
            _statusIsError = isError;
            _statusTimer = 2.8;
            if (isError)
                NoticeRequested?.Invoke(message, StatusErrColor);
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            var gm = GraphicsManager.Instance;
            var gd = gm?.GraphicsDevice;
            var sb = gm?.Sprite;
            var pixel = gm?.Pixel;
            var font = gm?.Font;
            if (gd == null || gd.IsDisposed || sb == null || pixel == null)
                return;

            EnsureProceduralTextures(gd);
            EnsureMuTexturesRequested();
            if (_inventoryDirty)
                RefreshInventoryCache();

            Rectangle pPanel = ComputeActualBounds(UiScaler.VirtualSize);
            PanelLayout l = ComputePixelLayout(pPanel);
            float scale = pPanel.Height / MobileHudMetrics.BagPanelRefHeight;
            var inv = _inventoryControl ?? InventoryControl.Instance;

            // Use SpriteBatchScope so nested JewelShineOverlay.DrawBatch safely pauses & restores this batch
            // instead of throwing InvalidOperationException and hiding the Zen bar & footer buttons!
            using var scope = new SpriteBatchScope(
                sb,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                effect: null,
                transform: Matrix.Identity);

            // 1. Rounded carved dark-stone panel shell (corner radius ~1% of panel width) with silver trim
            int cornerR = Math.Clamp((int)MathF.Round(pPanel.Width * 0.01f), 4, 14);
            if (_panelFillTex != null && !_panelFillTex.IsDisposed)
            {
                int capH = Math.Min(cornerR * 2, pPanel.Height / 2);
                MobileHudTheme.DrawNineSlice(sb, _panelFillTex, new Rectangle(pPanel.X, pPanel.Y, pPanel.Width, capH), 24, cornerR, StoneBgTop);
                MobileHudTheme.DrawNineSlice(sb, _panelFillTex, new Rectangle(pPanel.X, pPanel.Bottom - capH, pPanel.Width, capH), 24, cornerR, StoneBgBottom);
                if (_frameGradTex != null && !_frameGradTex.IsDisposed && pPanel.Height > cornerR * 2)
                {
                    sb.Draw(_frameGradTex, new Rectangle(pPanel.X, pPanel.Y + cornerR, pPanel.Width, pPanel.Height - cornerR * 2), Color.White);
                }
                else
                {
                    MobileHudTheme.DrawNineSlice(sb, _panelFillTex, pPanel, 24, cornerR, StoneBgTop);
                }
                if (_stoneBackTexture != null && !_stoneBackTexture.IsDisposed && pPanel.Height > cornerR * 2)
                {
                    int inset = Math.Max(2, cornerR / 2);
                    var stoneRect = new Rectangle(pPanel.X + inset, pPanel.Y + cornerR, Math.Max(1, pPanel.Width - inset * 2), Math.Max(1, pPanel.Height - cornerR * 2));
                    sb.Draw(_stoneBackTexture, stoneRect, new Color(110, 114, 120, 72));
                }
                if (_panelBorderTex != null && !_panelBorderTex.IsDisposed)
                {
                    MobileHudTheme.DrawNineSlice(sb, _panelBorderTex, pPanel, 24, cornerR, SilverOuterBorder);
                    int innerInset = Math.Max(3, (int)MathF.Round(5f * scale));
                    var innerRect = new Rectangle(pPanel.X + innerInset, pPanel.Y + innerInset, Math.Max(1, pPanel.Width - innerInset * 2), Math.Max(1, pPanel.Height - innerInset * 2));
                    MobileHudTheme.DrawNineSlice(sb, _panelBorderTex, innerRect, 24, Math.Max(2, cornerR - 1), SilverInnerBorder);
                }
            }
            else
            {
                if (_stoneBackTexture != null && !_stoneBackTexture.IsDisposed)
                    sb.Draw(_stoneBackTexture, pPanel, new Color(110, 114, 120, 245));
                else if (_frameGradTex != null && !_frameGradTex.IsDisposed)
                    sb.Draw(_frameGradTex, pPanel, Color.White);
                else
                    sb.Draw(pixel, pPanel, StoneBgTop);

                int outerThick = Math.Max(2, (int)MathF.Round(3f * scale));
                int innerInset = Math.Max(4, (int)MathF.Round(6f * scale));
                UiDrawHelper.DrawBorder(sb, pPanel, SilverOuterBorder, outerThick);
                UiDrawHelper.DrawBorder(sb, new Rectangle(pPanel.X + innerInset, pPanel.Y + innerInset, pPanel.Width - innerInset * 2, pPanel.Height - innerInset * 2), SilverInnerBorder, Math.Max(1, (int)MathF.Round(1.5f * scale)));
            }

            // Header band + centered "Túi đồ" title
            if (font != null)
            {
                string title = _extendedPage ? "Túi đồ (Mở rộng)" : "Túi đồ";
                float titleScale = Math.Clamp(28f * scale / MathF.Max(font.LineSpacing, 1f), 0.42f, 1.5f);
                Vector2 ts = font.MeasureString(title) * titleScale;
                Vector2 tPos = new(MathF.Round(l.Header.X + (l.Header.Width - ts.X) * 0.5f), MathF.Round(l.Header.Y + (l.Header.Height - ts.Y) * 0.5f + 2f * scale));
                sb.DrawString(font, title, tPos + Vector2.One, Color.Black * 0.9f, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
                sb.DrawString(font, title, tPos, MobileHudTheme.WhiteSoft, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
            }

            // 2. 3-row equipment slots
            for (int i = 0; i < AllEquipSlots.Length; i++)
            {
                byte slotId = AllEquipSlots[i];
                DrawEquipSlot(sb, pixel, font, l.GetEquipSlot(slotId), slotId, inv, scale);
            }

            // 3. Status message strip
            if (!string.IsNullOrEmpty(_statusMessage) && font != null)
            {
                float sScale = Math.Clamp(19f * scale / MathF.Max(font.LineSpacing, 1f), 0.28f, 1.1f);
                Vector2 sSize = font.MeasureString(_statusMessage) * sScale;
                if (sSize.X > l.StatusRect.Width)
                    sScale *= l.StatusRect.Width / sSize.X;
                sSize = font.MeasureString(_statusMessage) * sScale;
                Vector2 sPos = new(MathF.Round(l.StatusRect.X + (l.StatusRect.Width - sSize.X) * 0.5f), MathF.Round(l.StatusRect.Y + (l.StatusRect.Height - sSize.Y) * 0.5f));
                sb.DrawString(font, _statusMessage, sPos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, sScale, SpriteEffects.None, 0f);
                sb.DrawString(font, _statusMessage, sPos, _statusIsError ? StatusErrColor : StatusOkColor, 0f, Vector2.Zero, sScale, SpriteEffects.None, 0f);
            }

            // 4. 8x8 inventory grid
            int borderThick = Math.Max(1, (int)MathF.Round(1.2f * scale));
            for (int y = 0; y < InventoryControl.Rows; y++)
            {
                for (int x = 0; x < InventoryControl.Columns; x++)
                {
                    var cellRect = new Rectangle(
                        l.GridRect.X + x * l.StepX,
                        l.GridRect.Y + y * l.StepY,
                        l.CellW,
                        l.CellH);
                    sb.Draw(pixel, cellRect, SlotEmptyBg);
                    UiDrawHelper.DrawBorder(sb, cellRect, SlotEmptyBorder, borderThick);
                }
            }

            _jewelShineScratch.Clear();
            int pageOffset = GetActivePageOffset();
            for (int i = 0; i < _bagItems.Count; i++)
            {
                var item = _bagItems[i];
                int iw = Math.Max(1, item.Definition.Width);
                int ih = Math.Max(1, item.Definition.Height);
                var itemRect = new Rectangle(
                    l.GridRect.X + item.GridPosition.X * l.StepX,
                    l.GridRect.Y + item.GridPosition.Y * l.StepY,
                    (iw - 1) * l.StepX + l.CellW,
                    (ih - 1) * l.StepY + l.CellH);

                byte slotIdx = (byte)(pageOffset + item.GridPosition.Y * InventoryControl.Columns + item.GridPosition.X);
                bool selected = _selectedItem != null && !_selectedIsEquipped && _selectedSlot == slotIdx;
                bool isBeingDragged = _isDragging && !_dragFromEquipped && _dragSourceSlot == slotIdx;
                bool upgradeHighlight = _upgradeJewelSlot.HasValue && _upgradeJewelItem != null &&
                                        slotIdx != _upgradeJewelSlot.Value &&
                                        IsEligibleUpgradeTarget(_upgradeJewelItem, item);
                bool dimForUpgrade = _upgradeJewelSlot.HasValue && !upgradeHighlight && slotIdx != _upgradeJewelSlot.Value;

                sb.Draw(pixel, itemRect, upgradeHighlight ? UpgradeEligibleFill : SlotFilledBg);
                Color itemBorder = selected ? SlotSelectedBorder
                    : upgradeHighlight ? UpgradeEligibleBorder
                    : SlotFilledBorder;
                UiDrawHelper.DrawBorder(sb, itemRect, itemBorder, (selected || upgradeHighlight) ? Math.Max(2, borderThick + 1) : borderThick);

                float itemAlpha = isBeingDragged ? 0.32f : (dimForUpgrade ? 0.38f : 1f);
                int pad = Math.Max(2, Math.Min(itemRect.Width, itemRect.Height) / 14);
                var iconRect = new Rectangle(itemRect.X + pad, itemRect.Y + pad, Math.Max(4, itemRect.Width - pad * 2), Math.Max(4, itemRect.Height - pad * 2));
                Texture2D? itemTex = inv?.ResolveItemTextureForUi(item, iconRect.Width, iconRect.Height, _lastGameTime);
                if (itemTex != null && !itemTex.IsDisposed)
                {
                    DrawTextureFitCentered(sb, itemTex, null, iconRect, Color.White * itemAlpha);
                    if (!isBeingDragged && JewelShineOverlay.ShouldShine(item))
                        _jewelShineScratch.Add((item, iconRect));
                }
                else if (font != null)
                {
                    ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, iconRect, item, SlotFilledBg, MobileHudTheme.MutedGray * itemAlpha);
                }

                // Stack count for consumables/stackables with durability > 1
                if (font != null && item.Definition.BaseDurability == 0 && item.Definition.MagicDurability == 0 && item.Durability > 1)
                {
                    DrawStackCountBadge(sb, font, itemRect, item.Durability, scale, itemAlpha);
                }

                if (font != null && item.Details.Level > 0)
                    ItemGridRenderHelper.DrawItemLevelBadge(sb, pixel, font, itemRect, item.Details.Level, InventoryControl.GetLevelBadgeColor, new Color(0, 0, 0, 195));
            }

            if (_jewelShineScratch.Count > 0)
            {
                JewelShineOverlay.DrawBatch(sb, _jewelShineScratch, _lastGameTime, 1f, Matrix.Identity);
            }

            // Locked rows overlay on extended bag page
            if (_extendedPage)
            {
                int unlockedRows = Math.Clamp(_lastExpansionState * 4, 0, InventoryControl.Rows);
                if (unlockedRows < InventoryControl.Rows)
                {
                    int lockY = l.GridRect.Y + unlockedRows * l.StepY;
                    var lockRect = new Rectangle(l.GridRect.X, lockY, l.GridRect.Width, l.GridRect.Bottom - lockY);
                    sb.Draw(pixel, lockRect, LockedOverlayColor);
                    UiDrawHelper.DrawBorder(sb, lockRect, SilverInnerBorder, borderThick);
                    if (font != null)
                    {
                        const string lockMsg = "Chưa mở khóa";
                        float ls = Math.Clamp(26f * scale / MathF.Max(font.LineSpacing, 1f), 0.35f, 1.3f);
                        Vector2 sz = font.MeasureString(lockMsg) * ls;
                        Vector2 pos = new(MathF.Round(lockRect.X + (lockRect.Width - sz.X) * 0.5f), MathF.Round(lockRect.Y + (lockRect.Height - sz.Y) * 0.5f));
                        sb.DrawString(font, lockMsg, pos + Vector2.One, Color.Black * 0.9f, 0f, Vector2.Zero, ls, SpriteEffects.None, 0f);
                        sb.DrawString(font, lockMsg, pos, MobileHudTheme.MutedGray, 0f, Vector2.Zero, ls, SpriteEffects.None, 0f);
                    }
                }
            }

            // Drag target highlight (green valid / red invalid)
            if (_isDragging && _dragItem != null)
            {
                DrawDragTargetHighlight(sb, pixel, in l, borderThick);
            }

            // 5. Zen bar with coin icon (y=1084..1145)
            sb.Draw(pixel, l.ZenBar, SlotEmptyBg);
            UiDrawHelper.DrawBorder(sb, l.ZenBar, SilverInnerBorder, borderThick);
            if (_coinIconTex != null && !_coinIconTex.IsDisposed)
                sb.Draw(_coinIconTex, l.ZenCoin, Color.White);
            if (font != null)
            {
                float zScale = Math.Clamp(26f * scale / MathF.Max(font.LineSpacing, 1f), 0.35f, 1.35f);
                Vector2 zSize = font.MeasureString(_zenText) * zScale;
                Vector2 zPos = new(MathF.Round(l.ZenCoin.Right + 10f * scale), MathF.Round(l.ZenBar.Y + (l.ZenBar.Height - zSize.Y) * 0.5f));
                sb.DrawString(font, _zenText, zPos + Vector2.One, Color.Black * 0.9f, 0f, Vector2.Zero, zScale, SpriteEffects.None, 0f);
                sb.DrawString(font, _zenText, zPos, MobileHudTheme.GoldTextActive, 0f, Vector2.Zero, zScale, SpriteEffects.None, 0f);
            }

            // 6. Bottom 4 buttons (y=1163..1236): X, Hammer (Repair), Chest (Vault), + (Expand)
            DrawFooterButton(sb, pixel, l.BtnClose, _closeIconTex, MobileHudTheme.GoldText, active: false, pressed: _pressedHit.Kind == HitKind.BtnClose, scale);
            DrawFooterButton(sb, pixel, l.BtnRepair, _hammerIconTex, _repairMode ? MobileHudTheme.GoldTextActive : MobileHudTheme.GoldText, active: _repairMode, pressed: _pressedHit.Kind == HitKind.BtnRepair, scale);
            DrawFooterButton(sb, pixel, l.BtnVault, _chestIconTex, MobileHudTheme.GoldText, active: false, pressed: _pressedHit.Kind == HitKind.BtnVault, scale);
            DrawFooterButton(sb, pixel, l.BtnExpand, _plusIconTex, _extendedPage ? MobileHudTheme.GoldTextActive : MobileHudTheme.GoldText, active: _extendedPage, pressed: _pressedHit.Kind == HitKind.BtnExpand, scale);

            // 7. Inline item detail popup (left of panel)
            if (_selectedItem != null && font != null && _confirmKind == ConfirmKind.None)
            {
                DrawItemDetailPopup(sb, pixel, font, in l, scale);
            }

            // 8. Repair / Upgrade confirmation dialog
            if (_confirmKind != ConfirmKind.None && font != null)
            {
                DrawConfirmDialog(sb, pixel, font, in l, scale);
            }

            // 9. Dragged item floating icon
            if (_isDragging && _dragItem != null)
            {
                int iw = Math.Max(1, _dragItem.Definition.Width);
                int ih = Math.Max(1, _dragItem.Definition.Height);
                int dw = iw * l.CellW;
                int dh = ih * l.CellH;
                var dragRect = new Rectangle(_currentPointerPt.X - dw / 2, _currentPointerPt.Y - dh / 2, dw, dh);
                Texture2D? tex = inv?.ResolveItemTextureForUi(_dragItem, dw, dh, _lastGameTime);
                if (tex != null && !tex.IsDisposed)
                    DrawTextureFitCentered(sb, tex, null, dragRect, Color.White * 0.92f);
                else if (font != null)
                    ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, dragRect, _dragItem, SlotFilledBg * 0.85f, MobileHudTheme.White);
            }
        }

        private void DrawDragTargetHighlight(SpriteBatch sb, Texture2D pixel, in PanelLayout l, int borderThick)
        {
            var item = _dragItem;
            var def = item?.Definition;
            if (item == null || def == null)
                return;

            var state = (_networkManager ?? MuGame.Network)?.GetCharacterState();
            if (state == null)
                return;

            bool isUpgradeJewel = def.IsUpgradeJewel();

            for (int i = 0; i < AllEquipSlots.Length; i++)
            {
                byte slotId = AllEquipSlots[i];
                Rectangle er = l.GetEquipSlot(slotId);
                if (!er.Contains(_currentPointerPt))
                    continue;

                bool valid;
                if (isUpgradeJewel)
                    valid = _equippedItems.TryGetValue(slotId, out var eqT) && IsEligibleUpgradeTarget(item, eqT);
                else
                    valid = ItemUiHelper.CanEquipItem(def, item.Details, state, out _) &&
                            InventoryControl.TryResolveEquipSlot(def, _equippedItems, state.Class, out byte res) &&
                            (res == slotId ||
                             (def.Group is >= 0 and <= 3 && !def.TwoHanded && InventoryControl.CanClassDualWield(state.Class) && slotId is 0 or 1) ||
                             (slotId is 10 or 11 && res is 10 or 11));

                sb.Draw(pixel, er, valid ? DropValidFill : DropInvalidFill);
                UiDrawHelper.DrawBorder(sb, er, valid ? DropValidBorder : DropInvalidBorder, Math.Max(2, borderThick + 1));
                return;
            }

            if (!l.GridRect.Contains(_currentPointerPt) || l.StepX <= 0 || l.StepY <= 0)
                return;

            int col = (_currentPointerPt.X - l.GridRect.X) / l.StepX;
            int row = (_currentPointerPt.Y - l.GridRect.Y) / l.StepY;
            int pageOffset = GetActivePageOffset();
            if (!InventoryGridHelper.TryGridToSlot(col, row, pageOffset, out byte targetSlot))
                return;

            int iw = Math.Max(1, def.Width);
            int ih = Math.Max(1, def.Height);
            int drawW = Math.Min(iw, InventoryControl.Columns - col);
            int drawH = Math.Min(ih, InventoryControl.Rows - row);
            var hlRect = new Rectangle(
                l.GridRect.X + col * l.StepX,
                l.GridRect.Y + row * l.StepY,
                Math.Max(l.CellW, (drawW - 1) * l.StepX + l.CellW),
                Math.Max(l.CellH, (drawH - 1) * l.StepY + l.CellH));

            bool ok;
            if (isUpgradeJewel && _bagGrid[col, row] != null)
            {
                ok = IsEligibleUpgradeTarget(item, _bagGrid[col, row]);
            }
            else
            {
                var allItems = state.GetInventoryItems();
                int maxRows = InventoryGridHelper.GetUnlockedRowsForPage(pageOffset, state.InventoryExpansionState);
                var sizes = BuildSizeEntries(allItems);
                if (_dragFromEquipped)
                    ok = InventoryGridHelper.CanPlaceItem(sizes, pageOffset, maxRows, targetSlot, iw, ih, _dragSourceSlot);
                else
                    ok = InventoryGridHelper.PlanMoveOrSwap(sizes, _dragSourceSlot, targetSlot, pageOffset, maxRows).Kind is InventoryMoveKind.Move or InventoryMoveKind.Swap;
            }

            sb.Draw(pixel, hlRect, ok ? DropValidFill : DropInvalidFill);
            UiDrawHelper.DrawBorder(sb, hlRect, ok ? DropValidBorder : DropInvalidBorder, Math.Max(2, borderThick + 1));
        }

        private void DrawEquipSlot(SpriteBatch sb, Texture2D pixel, SpriteFont? font, Rectangle rect, byte slotId, InventoryControl? inv, float scale)
        {
            bool hasItem = _equippedItems.TryGetValue(slotId, out var item) && item != null;
            bool selected = _selectedItem != null && _selectedIsEquipped && _selectedSlot == slotId;
            bool upgradeHighlight = _upgradeJewelSlot.HasValue && _upgradeJewelItem != null && hasItem && IsEligibleUpgradeTarget(_upgradeJewelItem, item);
            bool dimForUpgrade = _upgradeJewelSlot.HasValue && hasItem && !upgradeHighlight;
            bool isBeingDragged = _isDragging && _dragFromEquipped && _dragSourceSlot == slotId;

            sb.Draw(pixel, rect, upgradeHighlight ? UpgradeEligibleFill : (hasItem ? SlotFilledBg : SlotEmptyBg));
            Color borderColor = selected ? SlotSelectedBorder
                : upgradeHighlight ? UpgradeEligibleBorder
                : (hasItem ? SlotFilledBorder : SilverInnerBorder);
            UiDrawHelper.DrawBorder(sb, rect, borderColor, Math.Max(1, (int)MathF.Round(((selected || upgradeHighlight) ? 2.2f : 1.5f) * scale)));

            // Hide background slot icon when an item is equipped.
            if (!hasItem)
            {
                if (_equipSlotTextures.TryGetValue(slotId, out var slotTex) && slotTex != null && !slotTex.IsDisposed)
                {
                    Rectangle? src = _equipSlotSourceRects.TryGetValue(slotId, out var sRect) ? sRect : null;
                    int padBg = Math.Max(2, Math.Min(rect.Width, rect.Height) / 16);
                    var bgRect = new Rectangle(rect.X + padBg, rect.Y + padBg, Math.Max(4, rect.Width - padBg * 2), Math.Max(4, rect.Height - padBg * 2));
                    DrawTextureFitCentered(sb, slotTex, src, bgRect, Color.White * 0.90f);
                }
                else if (font != null)
                {
                    string lbl = GetSlotShortLabel(slotId);
                    float ls = Math.Clamp(16f * scale / MathF.Max(font.LineSpacing, 1f), 0.25f, 0.95f);
                    Vector2 sz = font.MeasureString(lbl) * ls;
                    Vector2 pos = new(MathF.Round(rect.X + (rect.Width - sz.X) * 0.5f), MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));
                    sb.DrawString(font, lbl, pos, MobileHudTheme.MutedGray * 0.72f, 0f, Vector2.Zero, ls, SpriteEffects.None, 0f);
                }
            }

            if (hasItem && item != null)
            {
                float alpha = isBeingDragged ? 0.32f : (dimForUpgrade ? 0.38f : 1f);
                int pad = Math.Max(2, Math.Min(rect.Width, rect.Height) / 14);
                var itemRect = new Rectangle(rect.X + pad, rect.Y + pad, Math.Max(4, rect.Width - pad * 2), Math.Max(4, rect.Height - pad * 2));
                Texture2D? itemTex = inv?.ResolveItemTextureForUi(item, itemRect.Width, itemRect.Height, _lastGameTime);
                if (itemTex != null && !itemTex.IsDisposed)
                    DrawTextureFitCentered(sb, itemTex, null, itemRect, Color.White * alpha);
                else if (font != null)
                    ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, itemRect, item, SlotFilledBg, MobileHudTheme.MutedGray * alpha);

                if (font != null && item.Details.Level > 0)
                    ItemGridRenderHelper.DrawItemLevelBadge(sb, pixel, font, rect, item.Details.Level, InventoryControl.GetLevelBadgeColor, new Color(0, 0, 0, 195));
            }
        }

        private static void DrawTextureFitCentered(SpriteBatch sb, Texture2D tex, Rectangle? sourceRect, Rectangle destBounds, Color tint)
        {
            int sw = sourceRect?.Width ?? tex.Width;
            int sh = sourceRect?.Height ?? tex.Height;
            if (sw <= 0 || sh <= 0 || destBounds.Width <= 0 || destBounds.Height <= 0)
                return;

            float fit = MathF.Min((float)destBounds.Width / sw, (float)destBounds.Height / sh);
            int dw = Math.Max(1, (int)MathF.Round(sw * fit));
            int dh = Math.Max(1, (int)MathF.Round(sh * fit));
            var fitted = new Rectangle(
                destBounds.X + (destBounds.Width - dw) / 2,
                destBounds.Y + (destBounds.Height - dh) / 2,
                dw,
                dh);
            sb.Draw(tex, fitted, sourceRect, tint);
        }

        private static void DrawStackCountBadge(SpriteBatch sb, SpriteFont font, Rectangle rect, int count, float scale, float alpha)
        {
            string text = count.ToString();
            float textScale = Math.Clamp(19f * scale / MathF.Max(font.LineSpacing, 1f), 0.28f, 0.95f);
            Vector2 sz = font.MeasureString(text) * textScale;
            Vector2 pos = new(MathF.Round(rect.Right - sz.X - Math.Max(2f, 3f * scale)), MathF.Round(rect.Bottom - sz.Y - Math.Max(1f, 2f * scale)));
            sb.DrawString(font, text, pos + Vector2.One, Color.Black * (0.95f * alpha), 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, MobileHudTheme.WhiteSoft * alpha, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
        }

        private static Rectangle ComputeOpaqueBounds(Texture2D tex)
        {
            var full = new Rectangle(0, 0, tex.Width, tex.Height);
            if (tex.IsDisposed || tex.Width <= 0 || tex.Height <= 0 || tex.Width * tex.Height > 262144)
                return full;

            try
            {
                var px = new Color[tex.Width * tex.Height];
                tex.GetData(px);
                int minX = tex.Width, minY = tex.Height, maxX = -1, maxY = -1;
                for (int y = 0; y < tex.Height; y++)
                {
                    int row = y * tex.Width;
                    for (int x = 0; x < tex.Width; x++)
                    {
                        if (px[row + x].A > 16)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                if (maxX >= minX && maxY >= minY)
                    return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
            }
            catch
            {
                // Fall back to full bounds if texture data isn't readable on the current backend.
            }

            return full;
        }

        private static string GetSlotShortLabel(byte slotId) => slotId switch
        {
            0 => "VK",
            1 => "KHIÊN",
            2 => "NÓN",
            3 => "ÁO",
            4 => "QUẦN",
            5 => "GĂNG",
            6 => "GIÀY",
            7 => "CÁNH",
            8 => "PET",
            9 => "DÂY",
            _ => "NHẪN"
        };

        private void DrawFooterButton(SpriteBatch sb, Texture2D pixel, Rectangle rect, Texture2D? icon, Color tint, bool active, bool pressed, float scale)
        {
            Color bg = active ? FooterBtnBgActive : (pressed ? FooterBtnBgPressed : FooterBtnBg);
            Color border = active ? MobileHudTheme.GoldTextActive : FooterBtnBorder;
            int r = Math.Clamp((int)MathF.Round(Math.Min(rect.Width, rect.Height) * 0.14f), 4, 10);
            if (_roundRectTex != null && !_roundRectTex.IsDisposed)
                MobileHudTheme.DrawNineSlice(sb, _roundRectTex, rect, 24, r, bg);
            else
                sb.Draw(pixel, rect, bg);

            if (_roundBorderTex != null && !_roundBorderTex.IsDisposed)
                MobileHudTheme.DrawNineSlice(sb, _roundBorderTex, rect, 24, r, border);
            else
                UiDrawHelper.DrawBorder(sb, rect, border, Math.Max(1, (int)MathF.Round(1.5f * scale)));

            if (icon != null && !icon.IsDisposed)
            {
                int sz = Math.Max(16, (int)MathF.Round(Math.Min(rect.Width, rect.Height) * 0.60f));
                var ir = new Rectangle(rect.X + (rect.Width - sz) / 2, rect.Y + (rect.Height - sz) / 2, sz, sz);
                sb.Draw(icon, ir, tint);
            }
        }

        private void DrawItemDetailPopup(SpriteBatch sb, Texture2D pixel, SpriteFont font, in PanelLayout l, float scale)
        {
            Rectangle pop = l.PopupRect;
            int popR = Math.Clamp((int)MathF.Round(pop.Width * 0.02f), 5, 12);
            if (_panelFillTex != null && !_panelFillTex.IsDisposed)
            {
                MobileHudTheme.DrawNineSlice(sb, _panelFillTex, new Rectangle(pop.X + 4, pop.Y + 6, pop.Width, pop.Height), 24, popR, new Color(0, 0, 0, 140));
                MobileHudTheme.DrawNineSlice(sb, _panelFillTex, pop, 24, popR, PopupBg);
            }
            else
            {
                sb.Draw(pixel, new Rectangle(pop.X + 4, pop.Y + 6, pop.Width, pop.Height), new Color(0, 0, 0, 140));
                sb.Draw(pixel, pop, PopupBg);
            }
            if (_panelBorderTex != null && !_panelBorderTex.IsDisposed)
                MobileHudTheme.DrawNineSlice(sb, _panelBorderTex, pop, 24, popR, PopupBorder);
            else
                UiDrawHelper.DrawBorder(sb, pop, PopupBorder, Math.Max(2, (int)MathF.Round(2f * scale)));

            int pad = Math.Max(10, (int)MathF.Round(20f * scale));
            float textY = pop.Y + pad;
            float maxY = l.PopupActionBtn.Y - pad * 0.5f;
            float lineScale = Math.Clamp(22f * scale / MathF.Max(font.LineSpacing, 1f), 0.32f, 1.15f);
            float lineH = font.LineSpacing * lineScale + 3f * scale;

            for (int i = 0; i < _selectedTooltipLines.Count && textY + lineH <= maxY; i++)
            {
                var (text, color) = _selectedTooltipLines[i];
                float useScale = i == 0 ? lineScale * 1.12f : lineScale;
                Vector2 sz = font.MeasureString(text) * useScale;
                float fitScale = sz.X > pop.Width - pad * 2 ? useScale * ((pop.Width - pad * 2) / sz.X) : useScale;
                Vector2 pos = new(MathF.Round(pop.X + pad), MathF.Round(textY));
                sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, fitScale, SpriteEffects.None, 0f);
                sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, fitScale, SpriteEffects.None, 0f);
                textY += font.LineSpacing * fitScale + 4f * scale;
            }

            if (_selectedCanUse || _selectedCanEquipToggle || _selectedIsJewel)
            {
                bool pressed = _pressedHit.Kind == HitKind.PopupAction;
                if (_roundRectTex != null && !_roundRectTex.IsDisposed && _roundBorderTex != null && !_roundBorderTex.IsDisposed)
                {
                    MobileHudTheme.DrawNineSlice(sb, _roundRectTex, l.PopupActionBtn, 24, 6, pressed ? ActionBtnBgPressed : ActionBtnBg);
                    MobileHudTheme.DrawNineSlice(sb, _roundBorderTex, l.PopupActionBtn, 24, 6, ActionBtnBorder);
                }
                else
                {
                    sb.Draw(pixel, l.PopupActionBtn, pressed ? ActionBtnBgPressed : ActionBtnBg);
                    UiDrawHelper.DrawBorder(sb, l.PopupActionBtn, ActionBtnBorder, Math.Max(1, (int)MathF.Round(1.5f * scale)));
                }
                DrawCenteredText(sb, font, _selectedActionLabel, l.PopupActionBtn, lineScale * 1.05f, MobileHudTheme.White);
            }

            if (_roundRectTex != null && !_roundRectTex.IsDisposed && _roundBorderTex != null && !_roundBorderTex.IsDisposed)
            {
                MobileHudTheme.DrawNineSlice(sb, _roundRectTex, l.PopupCloseBtn, 24, 6, _pressedHit.Kind == HitKind.PopupClose ? FooterBtnBgPressed : CloseBtnBg);
                MobileHudTheme.DrawNineSlice(sb, _roundBorderTex, l.PopupCloseBtn, 24, 6, CloseBtnBorder);
            }
            else
            {
                sb.Draw(pixel, l.PopupCloseBtn, _pressedHit.Kind == HitKind.PopupClose ? FooterBtnBgPressed : CloseBtnBg);
                UiDrawHelper.DrawBorder(sb, l.PopupCloseBtn, CloseBtnBorder, Math.Max(1, (int)MathF.Round(1.5f * scale)));
            }
            DrawCenteredText(sb, font, "Đóng", l.PopupCloseBtn, lineScale * 1.05f, MobileHudTheme.WhiteSoft);
        }

        private void DrawConfirmDialog(SpriteBatch sb, Texture2D pixel, SpriteFont font, in PanelLayout l, float scale)
        {
            Rectangle cf = l.ConfirmRect;
            int cfR = Math.Clamp((int)MathF.Round(cf.Width * 0.02f), 5, 12);
            if (_panelFillTex != null && !_panelFillTex.IsDisposed)
            {
                MobileHudTheme.DrawNineSlice(sb, _panelFillTex, new Rectangle(cf.X + 4, cf.Y + 6, cf.Width, cf.Height), 24, cfR, new Color(0, 0, 0, 160));
                MobileHudTheme.DrawNineSlice(sb, _panelFillTex, cf, 24, cfR, PopupBg);
            }
            else
            {
                sb.Draw(pixel, new Rectangle(cf.X + 4, cf.Y + 6, cf.Width, cf.Height), new Color(0, 0, 0, 160));
                sb.Draw(pixel, cf, PopupBg);
            }
            if (_panelBorderTex != null && !_panelBorderTex.IsDisposed)
                MobileHudTheme.DrawNineSlice(sb, _panelBorderTex, cf, 24, cfR, MobileHudTheme.GoldTextActive);
            else
                UiDrawHelper.DrawBorder(sb, cf, MobileHudTheme.GoldTextActive, Math.Max(2, (int)MathF.Round(2f * scale)));

            int pad = Math.Max(12, (int)MathF.Round(20f * scale));
            float titleScale = Math.Clamp(26f * scale / MathF.Max(font.LineSpacing, 1f), 0.35f, 1.25f);
            float bodyScale = Math.Clamp(21f * scale / MathF.Max(font.LineSpacing, 1f), 0.30f, 1.05f);

            Vector2 ts = font.MeasureString(_confirmTitle) * titleScale;
            Vector2 tPos = new(MathF.Round(cf.X + (cf.Width - ts.X) * 0.5f), MathF.Round(cf.Y + pad));
            sb.DrawString(font, _confirmTitle, tPos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
            sb.DrawString(font, _confirmTitle, tPos, MobileHudTheme.GoldTextActive, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);

            float textY = tPos.Y + ts.Y + 10f * scale;
            string[] lines = _confirmBody.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                Vector2 sz = font.MeasureString(line) * bodyScale;
                float fit = sz.X > cf.Width - pad * 2 ? bodyScale * ((cf.Width - pad * 2) / sz.X) : bodyScale;
                Vector2 pos = new(MathF.Round(cf.X + (cf.Width - font.MeasureString(line).X * fit) * 0.5f), MathF.Round(textY));
                sb.DrawString(font, line, pos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, fit, SpriteEffects.None, 0f);
                sb.DrawString(font, line, pos, MobileHudTheme.WhiteSoft, 0f, Vector2.Zero, fit, SpriteEffects.None, 0f);
                textY += font.LineSpacing * fit + 4f * scale;
            }

            if (_roundRectTex != null && !_roundRectTex.IsDisposed && _roundBorderTex != null && !_roundBorderTex.IsDisposed)
            {
                MobileHudTheme.DrawNineSlice(sb, _roundRectTex, l.ConfirmOkBtn, 24, 6, _pressedHit.Kind == HitKind.ConfirmOk ? ActionBtnBgPressed : ActionBtnBg);
                MobileHudTheme.DrawNineSlice(sb, _roundBorderTex, l.ConfirmOkBtn, 24, 6, ActionBtnBorder);
                MobileHudTheme.DrawNineSlice(sb, _roundRectTex, l.ConfirmCancelBtn, 24, 6, _pressedHit.Kind == HitKind.ConfirmCancel ? FooterBtnBgPressed : CloseBtnBg);
                MobileHudTheme.DrawNineSlice(sb, _roundBorderTex, l.ConfirmCancelBtn, 24, 6, CloseBtnBorder);
            }
            else
            {
                sb.Draw(pixel, l.ConfirmOkBtn, _pressedHit.Kind == HitKind.ConfirmOk ? ActionBtnBgPressed : ActionBtnBg);
                UiDrawHelper.DrawBorder(sb, l.ConfirmOkBtn, ActionBtnBorder, Math.Max(1, (int)MathF.Round(1.5f * scale)));
                sb.Draw(pixel, l.ConfirmCancelBtn, _pressedHit.Kind == HitKind.ConfirmCancel ? FooterBtnBgPressed : CloseBtnBg);
                UiDrawHelper.DrawBorder(sb, l.ConfirmCancelBtn, CloseBtnBorder, Math.Max(1, (int)MathF.Round(1.5f * scale)));
            }
            DrawCenteredText(sb, font, "Xác nhận", l.ConfirmOkBtn, bodyScale * 1.05f, MobileHudTheme.White);
            DrawCenteredText(sb, font, "Huỷ", l.ConfirmCancelBtn, bodyScale * 1.05f, MobileHudTheme.WhiteSoft);
        }

        private static void DrawCenteredText(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, float scale, Color color)
        {
            Vector2 sz = font.MeasureString(text) * scale;
            Vector2 pos = new(MathF.Round(rect.X + (rect.Width - sz.X) * 0.5f), MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));
            sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.8f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawSilverCornerAccents(SpriteBatch sb, Texture2D pixel, Rectangle r, int len, int thick)
        {
            sb.Draw(pixel, new Rectangle(r.X, r.Y, len, thick), SilverOrnament);
            sb.Draw(pixel, new Rectangle(r.X, r.Y, thick, len), SilverOrnament);
            sb.Draw(pixel, new Rectangle(r.Right - len, r.Y, len, thick), SilverOrnament);
            sb.Draw(pixel, new Rectangle(r.Right - thick, r.Y, thick, len), SilverOrnament);
            sb.Draw(pixel, new Rectangle(r.X, r.Bottom - thick, len, thick), SilverOrnament);
            sb.Draw(pixel, new Rectangle(r.X, r.Bottom - len, thick, len), SilverOrnament);
            sb.Draw(pixel, new Rectangle(r.Right - len, r.Bottom - thick, len, thick), SilverOrnament);
            sb.Draw(pixel, new Rectangle(r.Right - thick, r.Bottom - len, thick, len), SilverOrnament);
        }

        private void EnsureMuTexturesRequested()
        {
            if (_texturesRequested)
                return;
            _texturesRequested = true;

            var tl = Content.TextureLoader.Instance;
            if (tl == null)
                return;

            foreach (var kvp in EquipSlotTexturePaths)
            {
                byte slotId = kvp.Key;
                string path = kvp.Value;
                _ = LoadOptionalTextureAsync(tl, path, tex =>
                {
                    _equipSlotTextures[slotId] = tex;
                    _equipSlotSourceRects[slotId] = ComputeOpaqueBounds(tex);
                });
            }

            _ = LoadOptionalTextureAsync(tl, "Interface/newui_msgbox_back.jpg", tex => _stoneBackTexture = tex);
        }

        private static async System.Threading.Tasks.Task LoadOptionalTextureAsync(Content.TextureLoader tl, string path, Action<Texture2D> onLoaded)
        {
            try
            {
                var tex = await tl.PrepareAndGetTexture(path).ConfigureAwait(false);
                if (tex != null && !tex.IsDisposed)
                {
                    MuGame.ScheduleOnMainThread(() => onLoaded(tex));
                }
            }
            catch
            {
                // Missing optional MU UI asset gracefully falls back to procedural rendering.
            }
        }

        private void EnsureProceduralTextures(GraphicsDevice gd)
        {
            if (ReferenceEquals(_texDevice, gd) && _frameGradTex != null && !_frameGradTex.IsDisposed)
                return;

            DisposeProceduralTextures();
            _texDevice = gd;
            _frameGradTex = MobileHudTheme.CreateVerticalGradientTexture(gd, 64, StoneBgTop, StoneBgBottom);
            _panelFillTex = MobileHudTheme.CreateRoundedRectTexture(gd, 128, 128, 24f);
            _panelBorderTex = MobileHudTheme.CreateRoundedRectBorderTexture(gd, 128, 128, 24f, 4.0f);
            _roundRectTex = MobileHudTheme.CreateRoundedRectTexture(gd, 128, 128, 24f);
            _roundBorderTex = MobileHudTheme.CreateRoundedRectBorderTexture(gd, 128, 128, 24f, 4.5f);
            _coinIconTex = CreateCoinIconTexture(gd, 128);
            _closeIconTex = CreateCloseIconTexture(gd, 128);
            _hammerIconTex = CreateHammerIconTexture(gd, 128);
            _chestIconTex = CreateChestIconTexture(gd, 128);
            _plusIconTex = CreatePlusIconTexture(gd, 128);
        }

        private void DisposeProceduralTextures()
        {
            _frameGradTex?.Dispose(); _frameGradTex = null;
            _panelFillTex?.Dispose(); _panelFillTex = null;
            _panelBorderTex?.Dispose(); _panelBorderTex = null;
            _roundRectTex?.Dispose(); _roundRectTex = null;
            _roundBorderTex?.Dispose(); _roundBorderTex = null;
            _coinIconTex?.Dispose(); _coinIconTex = null;
            _closeIconTex?.Dispose(); _closeIconTex = null;
            _hammerIconTex?.Dispose(); _hammerIconTex = null;
            _chestIconTex?.Dispose(); _chestIconTex = null;
            _plusIconTex?.Dispose(); _plusIconTex = null;
            _texDevice = null;
        }

        private static Texture2D CreateCoinIconTexture(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.7f;
            Color rim = new(176, 128, 36);
            Color face = new(246, 206, 86);
            Color hi = new(255, 240, 178);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float d1 = MathF.Sqrt((nx + 0.16f) * (nx + 0.16f) + (ny - 0.12f) * (ny - 0.12f)) - 0.52f;
                    float d2 = MathF.Sqrt((nx - 0.18f) * (nx - 0.18f) + (ny + 0.10f) * (ny + 0.10f)) - 0.50f;
                    float a2 = Math.Clamp(0.5f - d2 * aa, 0f, 1f);
                    float a1 = Math.Clamp(0.5f - d1 * aa, 0f, 1f);
                    Color c = Color.Transparent;
                    if (a1 > 0f)
                        c = Color.Lerp(face, rim, Math.Clamp(d1 + 0.62f, 0f, 1f)) * a1;
                    if (a2 > 0f)
                    {
                        Color top = d2 > -0.10f ? rim : (ny < -0.14f ? hi : face);
                        c = Color.Lerp(c, top, a2);
                    }
                    px[y * size + x] = c;
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreateCloseIconTexture(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.8f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float d1 = MobileHudTheme.SdSegment(nx, ny, -0.52f, -0.52f, 0.52f, 0.52f) - 0.13f;
                    float d2 = MobileHudTheme.SdSegment(nx, ny, 0.52f, -0.52f, -0.52f, 0.52f) - 0.13f;
                    px[y * size + x] = MobileHudTheme.AlphaPixel(0.5f - MathF.Min(d1, d2) * aa);
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreateHammerIconTexture(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.8f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float handle = MobileHudTheme.SdSegment(nx, ny, -0.50f, 0.54f, 0.24f, -0.20f) - 0.10f;
                    float head = MobileHudTheme.SdSegment(nx, ny, -0.06f, -0.52f, 0.54f, 0.08f) - 0.18f;
                    px[y * size + x] = MobileHudTheme.AlphaPixel(0.5f - MathF.Min(handle, head) * aa);
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreateChestIconTexture(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.8f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float box = MobileHudTheme.SdRoundedBox(nx, ny + 0.08f, 0.58f, 0.42f, 0.08f);
                    float seam = MathF.Abs(ny + 0.06f) - 0.045f;
                    float clasp = MobileHudTheme.SdRoundedBox(nx, ny + 0.06f, 0.11f, 0.14f, 0.03f);
                    float lid = MathF.Max(box, -seam);
                    float d = MathF.Min(lid, clasp);
                    px[y * size + x] = MobileHudTheme.AlphaPixel(0.5f - d * aa);
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        private static Texture2D CreatePlusIconTexture(GraphicsDevice gd, int size)
        {
            var px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float aa = half * 0.8f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float h = MobileHudTheme.SdRoundedBox(nx, ny, 0.56f, 0.14f, 0.05f);
                    float v = MobileHudTheme.SdRoundedBox(nx, ny, 0.14f, 0.56f, 0.05f);
                    px[y * size + x] = MobileHudTheme.AlphaPixel(0.5f - MathF.Min(h, v) * aa);
                }
            }
            return MobileHudTheme.CreateMipmappedTexture(gd, size, size, px);
        }

        public override void Dispose()
        {
            if (_subscribedState != null)
            {
                _subscribedState.InventoryChanged -= OnInventoryChanged;
                _subscribedState.EquipmentChanged -= OnInventoryChanged;
                _subscribedState.MoneyChanged -= OnMoneyChanged;
                _subscribedState = null;
            }

            DisposeProceduralTextures();
            base.Dispose();
        }
    }
}
