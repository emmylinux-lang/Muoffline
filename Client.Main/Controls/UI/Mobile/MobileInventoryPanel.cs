#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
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
    /// Replaces the centered bag tab so "Túi" opens this dedicated panel while the portrait opens Character/Stats.
    /// Features:
    /// - 3-row equipment layout (Pet/Helm/Wings; Weapon/Pendant/Armor/Shield; Gloves/Ring/Pants/Ring/Boots)
    /// - 8x8 inventory grid (x=2191..2672, y=593..1071, cell ~58px) with teal filled cells
    /// - Zen bar with coin icon
    /// - 4 bottom buttons: X (close), Hammer (self-repair mode), Chest (Vault), + (extended bag page)
    /// - Inline item detail popup with Equip / Unequip / Use actions on item tap
    /// </summary>
    public sealed class MobileInventoryPanel : GameControl
    {
        private static readonly CultureInfo ViNumberFormat = new("vi-VN");

        // MU Online carved-stone silver equipment slot icons from local Data/Interface/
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
            PopupClose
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

            // Item detail popup (drawn to the left of the panel)
            public Rectangle PopupRect;
            public Rectangle PopupActionBtn;
            public Rectangle PopupCloseBtn;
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

        // Transient status feedback
        private string _statusMessage = string.Empty;
        private bool _statusIsError;
        private double _statusTimer;

        // Pointer release tracking
        private int? _activeTouchId;
        private HitResult _pressedHit;
        private bool _touchStartedInside;
        private bool _prevMouseLeftDown;
        private GameTime? _lastGameTime;

        // Cached MU textures & procedural SDF assets
        private readonly Dictionary<byte, Texture2D?> _equipSlotTextures = new();
        private Texture2D? _stoneBackTexture;
        private bool _texturesRequested;
        private GraphicsDevice? _texDevice;
        private Texture2D? _frameGradTex;
        private Texture2D? _roundRectTex;
        private Texture2D? _coinIconTex;
        private Texture2D? _closeIconTex;
        private Texture2D? _hammerIconTex;
        private Texture2D? _chestIconTex;
        private Texture2D? _plusIconTex;

        public event Action? Closed;
        public event Action<string, Color>? NoticeRequested;

        public bool IsExtendedPage => _extendedPage;
        public bool IsRepairMode => _repairMode;

        public MobileInventoryPanel(InventoryControl? inventoryControl = null)
        {
            _inventoryControl = inventoryControl;
            Interactive = true;
            Visible = false;
            Align = ControlAlign.None;
            AutoViewSize = false;
            SyncBounds();
        }

        public static Rectangle ComputeVirtualBounds(Point virtualSize)
        {
            Vector2 vs = virtualSize.ToVector2();
            var safe = MobileHudMetrics.GetSafeInsets(vs);
            Rectangle r = MobileHudMetrics.RefRect(
                vs,
                MobileHudMetrics.BagPanelRefX,
                MobileHudMetrics.BagPanelRefY,
                MobileHudMetrics.BagPanelRefWidth,
                MobileHudMetrics.BagPanelRefHeight);

            int minX = (int)MathF.Ceiling(safe.Left);
            int minY = (int)MathF.Ceiling(safe.Top);
            int maxRight = virtualSize.X - (int)MathF.Ceiling(safe.Right);
            int maxBottom = virtualSize.Y - (int)MathF.Ceiling(safe.Bottom);

            int w = Math.Min(r.Width, Math.Max(180, maxRight - minX));
            int h = Math.Min(r.Height, Math.Max(260, maxBottom - minY));
            int x = Math.Clamp(r.X, minX, Math.Max(minX, maxRight - w));
            int y = Math.Clamp(r.Y, minY, Math.Max(minY, maxBottom - h));
            return new Rectangle(x, y, w, h);
        }

        public bool ContainsScreenPoint(Vector2 screenPoint)
        {
            if (!Visible)
                return false;

            Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
            int px = (int)MathF.Round(vPos.X);
            int py = (int)MathF.Round(vPos.Y);
            Rectangle vPanel = ComputeVirtualBounds(UiScaler.VirtualSize);
            if (vPanel.Contains(px, py))
                return true;

            if (_selectedItem != null)
            {
                Rectangle pPanel = UiScaler.ToActual(vPanel);
                PanelLayout layout = ComputePixelLayout(pPanel);
                Vector2 actualPt = UiScaler.ToActual(vPos);
                if (layout.PopupRect.Contains((int)MathF.Round(actualPt.X), (int)MathF.Round(actualPt.Y)))
                    return true;
            }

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
            ClearSelection();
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
            ClearSelection();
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
            MuGame.ScheduleOnMainThread(() => _inventoryDirty = true);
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

            foreach (var kvp in allItems)
            {
                byte slot = kvp.Key;
                byte[]? raw = kvp.Value;
                if (raw == null || raw.Length == 0)
                    continue;

                var def = ItemDatabase.GetItemDefinition(raw)
                          ?? new ItemDefinition(0, ItemDatabase.GetItemName(raw) ?? "Vật phẩm", 1, 1, InventoryControl.DefaultItemIconTexturePath);
                var details = ItemDatabase.ParseItemDetails(raw);
                byte dur = raw.Length > 2 ? raw[2] : (byte)0;

                if (slot < InventoryControl.InventorySlotOffsetConstant)
                {
                    var eqItem = new InventoryItem(def, Point.Zero, raw, dur, details.Level);
                    _equippedItems[slot] = eqItem;
                }
                else if (slot >= pageOffset && slot < pageEnd)
                {
                    int rel = slot - pageOffset;
                    int gx = rel % InventoryControl.Columns;
                    int gy = rel / InventoryControl.Columns;
                    var bagItem = new InventoryItem(def, new Point(gx, gy), raw, dur, details.Level);
                    _bagItems.Add(bagItem);

                    int iw = Math.Max(1, def.Width);
                    int ih = Math.Max(1, def.Height);
                    for (int dy = 0; dy < ih; dy++)
                    {
                        for (int dx = 0; dx < iw; dx++)
                        {
                            int cx = gx + dx;
                            int cy = gy + dy;
                            if (cx < InventoryControl.Columns && cy < InventoryControl.Rows)
                                _bagGrid[cx, cy] = bagItem;
                        }
                    }
                }
            }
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

            // Exact 3-row equipment layout matching anh-tui.png (2155..2712, y=15..1272):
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

            // Row 2: Weapon (0, tall), Pendant (9, small), Armor (3), Shield (1, tall)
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

            // Zen bar with coin icon below grid
            l.ZenBar = new Rectangle(gridX, Ry(1110f), l.GridRect.Width, Rh(50f));
            int coinSize = Math.Max(18, Math.Min(l.ZenBar.Height - 4, Rw(48f)));
            l.ZenCoin = new Rectangle(l.ZenBar.X + Rw(6f), l.ZenBar.Y + (l.ZenBar.Height - coinSize) / 2, coinSize, coinSize);

            // Transient status message strip just above grid
            l.StatusRect = new Rectangle(gridX, Ry(564f), l.GridRect.Width, Rh(28f));

            // 4 bottom buttons: X (close), Hammer (repair), Chest (vault), + (extended bag)
            int btnY = Ry(1176f);
            int btnH = Rh(74f);
            int btnW = Rw(92f);
            int totalGap = Math.Max(0, l.GridRect.Width - btnW * 4);
            int btnGap = totalGap / 3;
            l.BtnClose = new Rectangle(gridX, btnY, btnW, btnH);
            l.BtnRepair = new Rectangle(gridX + (btnW + btnGap) * 1, btnY, btnW, btnH);
            l.BtnVault = new Rectangle(gridX + (btnW + btnGap) * 2, btnY, btnW, btnH);
            l.BtnExpand = new Rectangle(gridX + (btnW + btnGap) * 3, btnY, btnW, btnH);

            // Item detail popup positioned to the LEFT of the inventory panel
            int popW = Math.Max(220, Rw(420f));
            int popH = Math.Max(200, Rh(520f));
            int popX = Math.Max(12, pPanel.X - popW - Math.Max(8, Rw(18f)));
            int popY = Math.Clamp(pPanel.Center.Y - popH / 2, pPanel.Y + Rh(20f), Math.Max(pPanel.Y + Rh(20f), pPanel.Bottom - popH - Rh(20f)));
            l.PopupRect = new Rectangle(popX, popY, popW, popH);

            int popPad = Math.Max(10, Rw(20f));
            int popBtnH = Math.Max(34, Rh(64f));
            int popBtnGap = Math.Max(8, Rw(14f));
            int popBtnY = l.PopupRect.Bottom - popPad - popBtnH;
            int halfBtnW = (l.PopupRect.Width - popPad * 2 - popBtnGap) / 2;
            l.PopupActionBtn = new Rectangle(l.PopupRect.X + popPad, popBtnY, halfBtnW, popBtnH);
            l.PopupCloseBtn = new Rectangle(l.PopupActionBtn.Right + popBtnGap, popBtnY, l.PopupRect.Width - popPad * 2 - halfBtnW - popBtnGap, popBtnH);

            return l;
        }

        private HitResult HitTestPixel(Point p, in PanelLayout l)
        {
            if (_selectedItem != null && l.PopupRect.Contains(p))
            {
                if (l.PopupCloseBtn.Contains(p))
                    return new HitResult(HitKind.PopupClose);
                if ((_selectedCanUse || _selectedCanEquipToggle) && l.PopupActionBtn.Contains(p))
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

        public override void Update(GameTime gameTime)
        {
            if (!Visible)
                return;

            _lastGameTime = gameTime;
            SyncBounds();

            if (_statusTimer > 0)
            {
                _statusTimer -= gameTime.ElapsedGameTime.TotalSeconds;
                if (_statusTimer <= 0)
                    _statusMessage = string.Empty;
            }

            if (_inventoryDirty)
                RefreshInventoryCache();

            if (TextFieldControl.ShouldBlockGameTouch)
            {
                _activeTouchId = null;
                _pressedHit = default;
                _touchStartedInside = false;
                return;
            }

            Rectangle pPanel = UiScaler.ToActual(ComputeVirtualBounds(UiScaler.VirtualSize));
            PanelLayout layout = ComputePixelLayout(pPanel);

            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            MouseState mouse = Mouse.GetState();
            bool mouseLeft = mouse.LeftButton == ButtonState.Pressed;

            if (touches.Count > 0)
            {
                if (_activeTouchId.HasValue)
                {
                    if (_touchStartedInside)
                        MobileInputGuard.ConsumeFrame(Scene);

                    if (!MobileInputGuard.TryFindActiveTouch(touches, _activeTouchId.Value, out _))
                    {
                        bool haveRel = false;
                        Point relPt = Point.Zero;
                        for (int i = 0; i < touches.Count; i++)
                        {
                            if (touches[i].Id == _activeTouchId.Value)
                            {
                                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touches[i].Position);
                                Vector2 aPos = UiScaler.ToActual(vPos);
                                relPt = new Point((int)MathF.Round(aPos.X), (int)MathF.Round(aPos.Y));
                                haveRel = true;
                                break;
                            }
                        }

                        if (_touchStartedInside && haveRel)
                        {
                            HandleReleaseAt(relPt, in layout);
                            MobileInputGuard.ConsumeTouchUntilRelease(_activeTouchId.Value, Scene);
                        }
                        else if (_selectedItem != null && haveRel && !layout.PopupRect.Contains(relPt) && !pPanel.Contains(relPt))
                        {
                            ClearSelection();
                            MobileInputGuard.ConsumeTouchUntilRelease(_activeTouchId.Value, Scene);
                        }

                        _activeTouchId = null;
                        _pressedHit = default;
                        _touchStartedInside = false;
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

                        if (insidePanel || insidePopup)
                        {
                            _activeTouchId = touch.Id;
                            _touchStartedInside = true;
                            _pressedHit = HitTestPixel(pt, in layout);
                            MobileInputGuard.ConsumeFrame(Scene);
                            break;
                        }
                        else if (_selectedItem != null)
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
                }

                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                Vector2 aPos = UiScaler.ToActual(vPos);
                Point pt = new((int)MathF.Round(aPos.X), (int)MathF.Round(aPos.Y));
                bool insidePanel = pPanel.Contains(pt);
                bool insidePopup = _selectedItem != null && layout.PopupRect.Contains(pt);

                if (insidePanel || insidePopup)
                {
                    MobileInputGuard.ConsumeFrame(Scene);
                }

                if (mouseLeft && !_prevMouseLeftDown)
                {
                    if (insidePanel || insidePopup)
                    {
                        _touchStartedInside = true;
                        _pressedHit = HitTestPixel(pt, in layout);
                    }
                    else if (_selectedItem != null)
                    {
                        _touchStartedInside = false;
                        _pressedHit = default;
                    }
                }
                else if (!mouseLeft && _prevMouseLeftDown)
                {
                    if (_touchStartedInside)
                    {
                        HandleReleaseAt(pt, in layout);
                        MobileInputGuard.ConsumeMouseUntilRelease(Scene);
                    }
                    else if (_selectedItem != null && !insidePanel && !insidePopup)
                    {
                        ClearSelection();
                        MobileInputGuard.ConsumeMouseUntilRelease(Scene);
                    }
                    _pressedHit = default;
                    _touchStartedInside = false;
                }

                _prevMouseLeftDown = mouseLeft;
            }
        }

        private void HandleReleaseAt(Point pt, in PanelLayout l)
        {
            HitResult released = HitTestPixel(pt, in l);
            if (released.Kind != _pressedHit.Kind || released.Value != _pressedHit.Value)
                return;

            switch (released.Kind)
            {
                case HitKind.BtnClose:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    HidePanel();
                    break;

                case HitKind.BtnRepair:
                    _repairMode = !_repairMode;
                    ClearSelection();
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    SetStatus(_repairMode ? "Chế độ sửa đồ: chạm vào vật phẩm." : "Đã tắt chế độ sửa đồ.", isError: false);
                    break;

                case HitKind.BtnVault:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    HidePanel();
                    VaultControl.Instance?.ToggleWindow();
                    break;

                case HitKind.BtnExpand:
                    _extendedPage = !_extendedPage;
                    ClearSelection();
                    _inventoryDirty = true;
                    RefreshInventoryCache();
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    SetStatus(_extendedPage ? "Túi mở rộng" : "Túi chính", isError: false);
                    break;

                case HitKind.EquipSlot:
                    {
                        byte slotId = (byte)released.Value;
                        if (_equippedItems.TryGetValue(slotId, out var eqItem))
                        {
                            if (_repairMode)
                                TryRepairItem(slotId, eqItem);
                            else
                                SelectItem(eqItem, slotId, isEquipped: true);
                        }
                        else
                        {
                            ClearSelection();
                        }
                        break;
                    }

                case HitKind.GridCell:
                    {
                        int cellSlot = released.Value;
                        int pageOffset = GetActivePageOffset();
                        int rel = cellSlot - pageOffset;
                        int col = rel % InventoryControl.Columns;
                        int row = rel / InventoryControl.Columns;
                        if (col >= 0 && col < InventoryControl.Columns && row >= 0 && row < InventoryControl.Rows)
                        {
                            var item = _bagGrid[col, row];
                            if (item != null)
                            {
                                byte actualSlot = (byte)(pageOffset + item.GridPosition.Y * InventoryControl.Columns + item.GridPosition.X);
                                if (_repairMode)
                                    TryRepairItem(actualSlot, item);
                                else
                                    SelectItem(item, actualSlot, isEquipped: false);
                            }
                            else
                            {
                                ClearSelection();
                            }
                        }
                        break;
                    }

                case HitKind.PopupClose:
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    ClearSelection();
                    break;

                case HitKind.PopupAction:
                    ExecuteSelectedItemAction();
                    break;
            }
        }

        private void SelectItem(InventoryItem item, byte slotIndex, bool isEquipped)
        {
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            _selectedItem = item;
            _selectedSlot = slotIndex;
            _selectedIsEquipped = isEquipped;
            _selectedTooltipLines = ItemUiHelper.BuildTooltipLines(item);

            bool isConsumable = !isEquipped && item.Definition?.IsConsumable() == true && item.Definition.IsJewel() == false;
            _selectedCanUse = isConsumable;
            _selectedCanEquipToggle = !isConsumable;

            if (isEquipped)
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

            var inv = _inventoryControl ?? InventoryControl.Instance;
            if (inv == null)
            {
                SetStatus("Chưa sẵn sàng dữ liệu túi đồ.", isError: true);
                return;
            }

            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");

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

        private void TryRepairItem(byte slotIndex, InventoryItem item)
        {
            SoundController.Instance?.PlayBuffer("Sound/iButton.wav");
            if (!ItemPriceCalculator.IsRepairable(item))
            {
                SetStatus("Vật phẩm này không thể sửa.", isError: true);
                return;
            }

            bool isOffline = MuGame.AppSettings?.OfflineMode == true;
            if (!isOffline)
            {
                var svc = (_networkManager ?? MuGame.Network)?.GetCharacterService();
                if (svc != null)
                {
                    _ = svc.SendRepairItemRequestAsync(slotIndex, isSelfRepair: true);
                    SetStatus($"Đã gửi yêu cầu sửa: {item.Definition.Name}", isError: false);
                }
                else
                {
                    SetStatus("Chưa kết nối máy chủ.", isError: true);
                }
                return;
            }

            // Offline self-repair: restore durability if damaged and player has enough Zen
            int maxDur = ItemUiHelper.CalculateMaxDurability(item.Definition, item.Details, item.Definition.Group == 5);
            if (item.Durability >= maxDur)
            {
                SetStatus("Độ bền đã đầy.", isError: false);
                return;
            }

            var state = (_networkManager ?? MuGame.Network)?.GetCharacterState();
            if (state == null)
                return;

            var repairedRaw = (byte[])item.RawData.Clone();
            if (repairedRaw.Length > 2)
                repairedRaw[2] = (byte)Math.Clamp(maxDur, 0, 255);
            state.AddOrUpdateInventoryItem(slotIndex, repairedRaw);
            MuGame.OfflineSaveService?.RequestAutoSave(state);
            _inventoryDirty = true;
            RefreshInventoryCache();
            SetStatus($"Đã sửa: {item.Definition.Name}", isError: false);
        }

        private void SetStatus(string? message, bool isError)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            _statusMessage = message;
            _statusIsError = isError;
            _statusTimer = 2.6;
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

            Rectangle pPanel = UiScaler.ToActual(ComputeVirtualBounds(UiScaler.VirtualSize));
            PanelLayout l = ComputePixelLayout(pPanel);
            float scale = pPanel.Height / MobileHudMetrics.BagPanelRefHeight;
            var inv = _inventoryControl ?? InventoryControl.Instance;

            bool wasInBatch = SpriteBatchScope.BatchIsBegun;
            if (wasInBatch)
                sb.End();

            try
            {
                sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, Matrix.Identity);

                // 1. Carved dark-stone panel shell with silver trim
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
                DrawSilverCornerAccents(sb, pixel, pPanel, Math.Max(10, (int)MathF.Round(22f * scale)), Math.Max(2, (int)MathF.Round(2.5f * scale)));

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

                    sb.Draw(pixel, itemRect, SlotFilledBg);
                    UiDrawHelper.DrawBorder(sb, itemRect, selected ? SlotSelectedBorder : SlotFilledBorder, selected ? Math.Max(2, borderThick + 1) : borderThick);

                    int pad = Math.Max(2, Math.Min(itemRect.Width, itemRect.Height) / 14);
                    var iconRect = new Rectangle(itemRect.X + pad, itemRect.Y + pad, Math.Max(4, itemRect.Width - pad * 2), Math.Max(4, itemRect.Height - pad * 2));
                    Texture2D? itemTex = inv?.ResolveItemTextureForUi(item, iconRect.Width, iconRect.Height, _lastGameTime);
                    if (itemTex != null && !itemTex.IsDisposed)
                    {
                        sb.Draw(itemTex, iconRect, Color.White);
                        if (JewelShineOverlay.ShouldShine(item))
                            _jewelShineScratch.Add((item, iconRect));
                    }
                    else if (font != null)
                    {
                        ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, iconRect, item, SlotFilledBg, MobileHudTheme.MutedGray);
                    }

                    if (font != null && item.Definition.BaseDurability == 0 && item.Definition.MagicDurability == 0 && item.Durability > 1)
                        ItemGridRenderHelper.DrawItemStackCount(sb, font, itemRect, item.Durability, MobileHudTheme.WhiteSoft, 1f);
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

                // 5. Zen bar with coin icon
                sb.Draw(pixel, l.ZenBar, SlotEmptyBg);
                UiDrawHelper.DrawBorder(sb, l.ZenBar, SilverInnerBorder, borderThick);
                if (_coinIconTex != null && !_coinIconTex.IsDisposed)
                    sb.Draw(_coinIconTex, l.ZenCoin, Color.White);
                if (font != null)
                {
                    float zScale = Math.Clamp(25f * scale / MathF.Max(font.LineSpacing, 1f), 0.35f, 1.3f);
                    Vector2 zSize = font.MeasureString(_zenText) * zScale;
                    Vector2 zPos = new(MathF.Round(l.ZenCoin.Right + 10f * scale), MathF.Round(l.ZenBar.Y + (l.ZenBar.Height - zSize.Y) * 0.5f));
                    sb.DrawString(font, _zenText, zPos + Vector2.One, Color.Black * 0.9f, 0f, Vector2.Zero, zScale, SpriteEffects.None, 0f);
                    sb.DrawString(font, _zenText, zPos, MobileHudTheme.GoldTextActive, 0f, Vector2.Zero, zScale, SpriteEffects.None, 0f);
                }

                // 6. Bottom 4 buttons: X, Hammer (Repair), Chest (Vault), + (Expand)
                DrawFooterButton(sb, pixel, l.BtnClose, _closeIconTex, MobileHudTheme.GoldText, active: false, pressed: _pressedHit.Kind == HitKind.BtnClose, scale);
                DrawFooterButton(sb, pixel, l.BtnRepair, _hammerIconTex, _repairMode ? MobileHudTheme.GoldTextActive : MobileHudTheme.GoldText, active: _repairMode, pressed: _pressedHit.Kind == HitKind.BtnRepair, scale);
                DrawFooterButton(sb, pixel, l.BtnVault, _chestIconTex, MobileHudTheme.GoldText, active: false, pressed: _pressedHit.Kind == HitKind.BtnVault, scale);
                DrawFooterButton(sb, pixel, l.BtnExpand, _plusIconTex, _extendedPage ? MobileHudTheme.GoldTextActive : MobileHudTheme.GoldText, active: _extendedPage, pressed: _pressedHit.Kind == HitKind.BtnExpand, scale);

                // 7. Inline item detail popup (left of panel)
                if (_selectedItem != null && font != null)
                {
                    DrawItemDetailPopup(sb, pixel, font, in l, scale);
                }
            }
            finally
            {
                sb.End();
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
        }

        private void DrawEquipSlot(SpriteBatch sb, Texture2D pixel, SpriteFont? font, Rectangle rect, byte slotId, InventoryControl? inv, float scale)
        {
            bool hasItem = _equippedItems.TryGetValue(slotId, out var item) && item != null;
            bool selected = _selectedItem != null && _selectedIsEquipped && _selectedSlot == slotId;

            sb.Draw(pixel, rect, hasItem ? SlotFilledBg : SlotEmptyBg);
            UiDrawHelper.DrawBorder(sb, rect, selected ? SlotSelectedBorder : (hasItem ? SlotFilledBorder : SilverInnerBorder), Math.Max(1, (int)MathF.Round((selected ? 2.2f : 1.5f) * scale)));

            if (_equipSlotTextures.TryGetValue(slotId, out var slotTex) && slotTex != null && !slotTex.IsDisposed)
            {
                var bgRect = new Rectangle(rect.X + 3, rect.Y + 3, Math.Max(4, rect.Width - 6), Math.Max(4, rect.Height - 6));
                sb.Draw(slotTex, bgRect, Color.White * (hasItem ? 0.30f : 0.90f));
            }
            else if (!hasItem && font != null)
            {
                string lbl = GetSlotShortLabel(slotId);
                float ls = Math.Clamp(16f * scale / MathF.Max(font.LineSpacing, 1f), 0.25f, 0.95f);
                Vector2 sz = font.MeasureString(lbl) * ls;
                Vector2 pos = new(MathF.Round(rect.X + (rect.Width - sz.X) * 0.5f), MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));
                sb.DrawString(font, lbl, pos, MobileHudTheme.MutedGray * 0.72f, 0f, Vector2.Zero, ls, SpriteEffects.None, 0f);
            }

            if (hasItem && item != null)
            {
                int pad = Math.Max(2, Math.Min(rect.Width, rect.Height) / 14);
                var itemRect = new Rectangle(rect.X + pad, rect.Y + pad, Math.Max(4, rect.Width - pad * 2), Math.Max(4, rect.Height - pad * 2));
                Texture2D? itemTex = inv?.ResolveItemTextureForUi(item, itemRect.Width, itemRect.Height, _lastGameTime);
                if (itemTex != null && !itemTex.IsDisposed)
                    sb.Draw(itemTex, itemRect, Color.White);
                else if (font != null)
                    ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, itemRect, item, SlotFilledBg, MobileHudTheme.MutedGray);

                if (font != null && item.Details.Level > 0)
                    ItemGridRenderHelper.DrawItemLevelBadge(sb, pixel, font, rect, item.Details.Level, InventoryControl.GetLevelBadgeColor, new Color(0, 0, 0, 195));
            }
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
            if (_roundRectTex != null && !_roundRectTex.IsDisposed)
                sb.Draw(_roundRectTex, rect, bg);
            else
                sb.Draw(pixel, rect, bg);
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
            sb.Draw(pixel, new Rectangle(pop.X + 4, pop.Y + 6, pop.Width, pop.Height), new Color(0, 0, 0, 140));
            sb.Draw(pixel, pop, PopupBg);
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

            if (_selectedCanUse || _selectedCanEquipToggle)
            {
                bool pressed = _pressedHit.Kind == HitKind.PopupAction;
                sb.Draw(pixel, l.PopupActionBtn, pressed ? ActionBtnBgPressed : ActionBtnBg);
                UiDrawHelper.DrawBorder(sb, l.PopupActionBtn, ActionBtnBorder, Math.Max(1, (int)MathF.Round(1.5f * scale)));
                DrawCenteredText(sb, font, _selectedActionLabel, l.PopupActionBtn, lineScale * 1.05f, MobileHudTheme.White);
            }

            sb.Draw(pixel, l.PopupCloseBtn, _pressedHit.Kind == HitKind.PopupClose ? FooterBtnBgPressed : CloseBtnBg);
            UiDrawHelper.DrawBorder(sb, l.PopupCloseBtn, CloseBtnBorder, Math.Max(1, (int)MathF.Round(1.5f * scale)));
            DrawCenteredText(sb, font, "Đóng", l.PopupCloseBtn, lineScale * 1.05f, MobileHudTheme.WhiteSoft);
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
            // TL, TR, BL, BR carved silver corner flourishes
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
                _ = LoadOptionalTextureAsync(tl, path, tex => _equipSlotTextures[slotId] = tex);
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
            _roundRectTex = MobileHudTheme.CreateRoundedRectTexture(gd, 32, 32, 6f);
            _coinIconTex = CreateCoinIconTexture(gd, 64);
            _closeIconTex = CreateCloseIconTexture(gd, 64);
            _hammerIconTex = CreateHammerIconTexture(gd, 64);
            _chestIconTex = CreateChestIconTexture(gd, 64);
            _plusIconTex = CreatePlusIconTexture(gd, 64);
        }

        private void DisposeProceduralTextures()
        {
            _frameGradTex?.Dispose(); _frameGradTex = null;
            _roundRectTex?.Dispose(); _roundRectTex = null;
            _coinIconTex?.Dispose(); _coinIconTex = null;
            _closeIconTex?.Dispose(); _closeIconTex = null;
            _hammerIconTex?.Dispose(); _hammerIconTex = null;
            _chestIconTex?.Dispose(); _chestIconTex = null;
            _plusIconTex?.Dispose(); _plusIconTex = null;
            _texDevice = null;
        }

        private static Texture2D CreateCoinIconTexture(GraphicsDevice gd, int size)
        {
            var tex = new Texture2D(gd, size, size, false, SurfaceFormat.Color);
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
            tex.SetData(px);
            return tex;
        }

        private static Texture2D CreateCloseIconTexture(GraphicsDevice gd, int size)
        {
            var tex = new Texture2D(gd, size, size, false, SurfaceFormat.Color);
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
            tex.SetData(px);
            return tex;
        }

        private static Texture2D CreateHammerIconTexture(GraphicsDevice gd, int size)
        {
            var tex = new Texture2D(gd, size, size, false, SurfaceFormat.Color);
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
            tex.SetData(px);
            return tex;
        }

        private static Texture2D CreateChestIconTexture(GraphicsDevice gd, int size)
        {
            var tex = new Texture2D(gd, size, size, false, SurfaceFormat.Color);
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
            tex.SetData(px);
            return tex;
        }

        private static Texture2D CreatePlusIconTexture(GraphicsDevice gd, int size)
        {
            var tex = new Texture2D(gd, size, size, false, SurfaceFormat.Color);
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
            tex.SetData(px);
            return tex;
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
