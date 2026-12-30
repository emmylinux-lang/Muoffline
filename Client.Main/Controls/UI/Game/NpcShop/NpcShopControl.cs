using System;
using System.Collections.Generic;
using System.Linq;
using Client.Main;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Mobile;
using Client.Main.Controls.UI;
using Client.Main.Models;
using Client.Main.Helpers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Game
{
    public partial class NpcShopControl : UIControl
    {
        // ═══════════════════════════════════════════════════════════════
        // SHOP MODE
        // ═══════════════════════════════════════════════════════════════
        public enum ShopMode
        {
            BuyAndSell = 1,
            Repair = 2
        }

        // ═══════════════════════════════════════════════════════════════
        // WINDOW DIMENSIONS
        // ═══════════════════════════════════════════════════════════════
        private const int SHOP_COLUMNS = 8;
        private const int SHOP_ROWS = 15;
        private const int SHOP_SQUARE_WIDTH = 32;
        private const int SHOP_SQUARE_HEIGHT = 32;

        private const int HEADER_HEIGHT = 46;
        private const int SECTION_HEADER_HEIGHT = 22;
        private const int GRID_PADDING = 10;
        private const int BUTTON_AREA_HEIGHT = 40;
        private const int FOOTER_HEIGHT = 46;
        private const int WINDOW_MARGIN = 12;

        private static readonly int GRID_WIDTH = SHOP_COLUMNS * SHOP_SQUARE_WIDTH;
        private static readonly int GRID_HEIGHT = SHOP_ROWS * SHOP_SQUARE_HEIGHT;
        private static readonly int WINDOW_WIDTH = GRID_WIDTH + GRID_PADDING * 2 + WINDOW_MARGIN * 2;
        private int WindowHeight => HEADER_HEIGHT + SECTION_HEADER_HEIGHT + GRID_PADDING * 2 + GRID_HEIGHT + (_isRepairShop ? BUTTON_AREA_HEIGHT : 0) + FOOTER_HEIGHT + WINDOW_MARGIN;

        // ═══════════════════════════════════════════════════════════════
        // MODERN DARK THEME
        // ═══════════════════════════════════════════════════════════════
        private static class Theme
        {
            public static readonly Color BgDarkest = new(8, 10, 14, 252);
            public static readonly Color BgDark = new(16, 20, 26, 250);
            public static readonly Color BgMid = new(24, 30, 38, 248);
            public static readonly Color BgLight = new(35, 42, 52, 245);

            public static readonly Color Accent = new(212, 175, 85);
            public static readonly Color AccentBright = new(255, 215, 120);
            public static readonly Color AccentDim = new(140, 115, 55);
            public static readonly Color AccentGlow = new(255, 200, 80, 40);

            public static readonly Color BorderOuter = new(5, 6, 8, 255);
            public static readonly Color BorderInner = new(60, 70, 85, 200);
            public static readonly Color BorderHighlight = new(100, 110, 130, 120);

            public static readonly Color SlotBg = new(12, 15, 20, 240);
            public static readonly Color SlotBorder = new(45, 52, 65, 180);
            public static readonly Color SlotHover = new(70, 85, 110, 150);
            public static readonly Color SlotSelected = new(212, 175, 85, 100);

            public static readonly Color GlowNormal = new(150, 150, 150, 25);
            public static readonly Color GlowMagic = new(100, 150, 255, 50);
            public static readonly Color GlowExcellent = new(120, 255, 120, 60);
            public static readonly Color GlowAncient = new(80, 200, 255, 70);
            public static readonly Color GlowLegendary = new(255, 180, 80, 70);

            public static readonly Color TextWhite = new(240, 240, 245);
            public static readonly Color TextGold = new(255, 220, 130);
            public static readonly Color TextGray = new(160, 165, 175);
        }

        private static readonly ItemGlowPalette GlowPalette = new(
            Theme.GlowNormal,
            Theme.GlowMagic,
            Theme.GlowExcellent,
            Theme.GlowAncient,
            Theme.GlowLegendary);

        private static NpcShopControl _instance;

        private readonly List<InventoryItem> _items = new();
        private readonly List<(InventoryItem item, Rectangle rect)> _jewelEntries = new();
        private readonly Dictionary<string, Texture2D> _itemTextureCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(InventoryItem item, int width, int height, bool animated), Texture2D> _bmdPreviewCache = new();

        private Rectangle _headerRect;
        private Rectangle _gridRect;
        private Rectangle _gridFrameRect;
        private Rectangle _buttonAreaRect;
        private Rectangle _footerRect;
        private Rectangle _closeButtonRect;
        private Rectangle _repairButtonRect;
        private Rectangle _repairAllButtonRect;
        private bool _repairButtonHovered;
        private bool _repairAllButtonHovered;

        private RenderTarget2D _staticSurface;
        private bool _staticSurfaceDirty = true;

        private SpriteFont _font;
        private CharacterState _characterState;

        private InventoryItem _hoveredItem;
        private Point _hoveredSlot = new(-1, -1);
        private GameTime _currentGameTime;

        private bool _wasVisible;
        private bool _closeRequestSent;
        private bool _closeHovered;
        private bool _pendingShow;
        private bool _warmupComplete;

        // Drag support
        private bool _isDragging;
        private Point _dragOffset;
        private DateTime _lastClickTime = DateTime.MinValue;

        // Repair mode
        private ShopMode _shopMode = ShopMode.BuyAndSell;
        private bool _isRepairShop = false;

        // Mobile docked ornate mode (matches MobileInventoryPanel side-by-side layout from photo-1.png)
        private bool _mobileDockedMode;
        private InventoryItem _selectedItem;
        private List<(string text, Color color)> _selectedTooltipLines = new();
        private int _selectedBuyPrice;
        private bool _wasTouchPressed;
        private int? _activeTouchId;
        private Point _pressStartActual;
        private bool _buyBtnPressed;
        private bool _closeBtnPressed;
        private bool _repairBtnPressed;
        private bool _repairAllBtnPressed;
        private Rectangle _lastMobileTooltipRect;
        private readonly List<(InventoryItem Item, Rectangle Rect)> _mobileJewelShineScratch = new(16);
        private static Texture2D _cachedCloseCircleTex;
        private static GraphicsDevice _cachedCloseCircleDevice;

        private struct MobileShopLayout
        {
            public Rectangle Panel;
            public Rectangle Header;
            public Rectangle CloseBtn;
            public Rectangle TaxRect;
            public Rectangle GridOuter;
            public Rectangle GridRect;
            public int CellW;
            public int CellH;
            public Rectangle PriceRect;
            public Rectangle BuyBtn;
            public Rectangle RepairBtn;
            public Rectangle RepairAllBtn;
            public Rectangle TooltipRect;
            public float Scale;
        }

        private NpcShopControl()
        {
            BuildLayoutMetrics();

            ControlSize = new Point(WINDOW_WIDTH, WindowHeight);
            ViewSize = ControlSize;
            AutoViewSize = false;
            Interactive = true;
            Visible = false;
            Align = ControlAlign.VerticalCenter | ControlAlign.Left;

            EnsureCharacterState();
        }

        public override bool NonDisposable => true;
        public static NpcShopControl Instance => _instance ??= new NpcShopControl();
        public static bool IsOpen => _instance?.Visible == true;
        public bool MobileDockedMode => _mobileDockedMode;

        public void ConfigureMobileDockedMode()
        {
            _mobileDockedMode = true;
            Align = ControlAlign.None;
            InventoryFrameArt.Preload();
        }

        public void ClearSelection()
        {
            _selectedItem = null;
            _selectedBuyPrice = 0;
            _selectedTooltipLines = new List<(string text, Color color)>();
            _lastMobileTooltipRect = Rectangle.Empty;
        }

        public static Rectangle ComputeMobileActualBounds(Point virtualSize)
        {
            Rectangle bag = MobileInventoryPanel.ComputeActualBounds(virtualSize);
            int gap = Math.Max(4, (int)MathF.Round(bag.Width * 0.016f));
            int x = Math.Max(6, bag.X - bag.Width - gap);
            return new Rectangle(x, bag.Y, bag.Width, bag.Height);
        }

        public bool ContainsScreenPoint(Vector2 screenPoint)
        {
            if (!Visible)
                return false;

            if (_mobileDockedMode)
            {
                Point actualPt = new((int)MathF.Round(screenPoint.X), (int)MathF.Round(screenPoint.Y));
                if (ComputeMobileActualBounds(UiScaler.VirtualSize).Contains(actualPt))
                    return true;
                if (_selectedItem != null && !_lastMobileTooltipRect.IsEmpty && _lastMobileTooltipRect.Contains(actualPt))
                    return true;
                return false;
            }

            Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
            return DisplayRectangle.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y));
        }

        /// <summary>
        /// Forces immediate position calculation based on Align property.
        /// Call this before showing the control to prevent position flickering.
        /// </summary>
        private void ForceAlignNow()
        {
            if (Parent == null || Align == ControlAlign.None)
                return;

            const int padding = 20;

            if (Align.HasFlag(ControlAlign.Top))
                Y = padding;
            else if (Align.HasFlag(ControlAlign.Bottom))
                Y = Parent.DisplaySize.Y - DisplaySize.Y - padding;
            else if (Align.HasFlag(ControlAlign.VerticalCenter))
                Y = (Parent.DisplaySize.Y / 2) - (DisplaySize.Y / 2);

            if (Align.HasFlag(ControlAlign.Left))
                X = padding;
            else if (Align.HasFlag(ControlAlign.Right))
                X = Parent.DisplaySize.X - DisplaySize.X - padding;
            else if (Align.HasFlag(ControlAlign.HorizontalCenter))
                X = (Parent.DisplaySize.X / 2) - (DisplaySize.X / 2);
        }

        private void BuildLayoutMetrics()
        {
            int buttonAreaHeight = _isRepairShop ? BUTTON_AREA_HEIGHT : 0;

            _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, HEADER_HEIGHT);

            int gridFrameX = WINDOW_MARGIN;
            int gridFrameY = HEADER_HEIGHT;
            int gridFrameWidth = GRID_WIDTH + GRID_PADDING * 2;
            int gridFrameHeight = SECTION_HEADER_HEIGHT + GRID_PADDING * 2 + GRID_HEIGHT;
            _gridFrameRect = new Rectangle(gridFrameX, gridFrameY, gridFrameWidth, gridFrameHeight);

            _gridRect = new Rectangle(
                gridFrameX + GRID_PADDING,
                gridFrameY + SECTION_HEADER_HEIGHT + GRID_PADDING,
                GRID_WIDTH,
                GRID_HEIGHT);

            _buttonAreaRect = new Rectangle(WINDOW_MARGIN, _gridFrameRect.Bottom + 2, _gridFrameRect.Width, buttonAreaHeight);
            _footerRect = new Rectangle(WINDOW_MARGIN, _buttonAreaRect.Bottom + 4, _gridFrameRect.Width, FOOTER_HEIGHT - 8);
            _closeButtonRect = new Rectangle(WINDOW_WIDTH - 30, 10, 20, 20);

            // Repair buttons in button area
            int buttonWidth = 100;
            int buttonHeight = 29;
            int buttonSpacing = 10;
            int buttonY = _buttonAreaRect.Y + (_buttonAreaRect.Height - buttonHeight) / 2;
            int startX = _buttonAreaRect.X + 10;

            _repairButtonRect = new Rectangle(startX, buttonY, buttonWidth, buttonHeight);
            _repairAllButtonRect = new Rectangle(startX + buttonWidth + buttonSpacing, buttonY, buttonWidth, buttonHeight);
        }

        public override async System.Threading.Tasks.Task Load()
        {
            await base.Load();
            _font = GraphicsManager.Instance.Font;
            InvalidateStaticSurface();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            EnsureCharacterState();

            // Handle deferred show - wait one frame after warmup to avoid black screen
            if (_pendingShow && !Visible)
            {
                if (_warmupComplete)
                {
                    // Warmup done in previous frame, now safe to show
                    Visible = true;
                    BringToFront();
                    if (Scene != null)
                    {
                        Scene.FocusControl = this;
                    }
                    SoundController.Instance.PlayBuffer("Sound/iCreateWindow.wav");
                    _pendingShow = false;
                    _warmupComplete = false;
                }
                else
                {
                    // Do warmup this frame, show next frame
                    WarmupTexturesSync();
                    if (!_mobileDockedMode)
                    {
                        InvalidateStaticSurface();
                        EnsureStaticSurface();
                    }
                    _warmupComplete = true;
                }
            }

            if (Visible)
            {
                _currentGameTime = gameTime;

                if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                    MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
                {
                    Visible = false;
                    HandleVisibilityLost();
                    _wasVisible = false;
                    return;
                }

                if (_mobileDockedMode)
                {
                    SyncMobileVirtualBounds();
                    HandleMobileShopInput();
                    _wasVisible = Visible;
                    return;
                }

                // Handle 'L' key for repair mode toggle (only if repair shop and no dragged item)
                if (_isRepairShop &&
                    MuGame.Instance.Keyboard.IsKeyDown(Keys.L) &&
                    MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.L))
                {
                    // Only toggle if not dragging an item
                    if (InventoryControl.Instance?.GetDraggedItem() == null)
                    {
                        ToggleRepairMode();
                        SoundController.Instance.PlayBuffer("Sound/iButton.wav");
                    }
                }

                Point mousePos = MuGame.Instance.UiMouseState.Position;
                bool leftPressed = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;
                bool leftJustPressed = leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Released;
                bool leftJustReleased = !leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Pressed;

                UpdateChromeHover(mousePos);

                // Handle close button
                if (leftJustPressed && _closeHovered)
                {
                    Visible = false;
                    HandleVisibilityLost();
                    return;
                }

                // Handle repair buttons (only if repair shop)
                if (_isRepairShop && leftJustPressed)
                {
                    if (_repairButtonHovered)
                    {
                        // Toggle repair mode
                        ToggleRepairMode();
                        SoundController.Instance.PlayBuffer("Sound/iButton.wav");
                        return;
                    }
                    else if (_repairAllButtonHovered)
                    {
                        if (MuGame.AppSettings?.OfflineMode == true)
                        {
                            var state = _characterState ?? MuGame.Network?.GetCharacterState();
                            bool ok = ItemPriceCalculator.TryRepairAllItemsOffline(state, npcDiscount: true, out _, out _, out string msg);
                            if (ok && state != null)
                                MuGame.OfflineSaveService?.RequestAutoSave(state);
                            NotifyPlayer(msg);
                            SoundController.Instance?.PlayBuffer("Sound/iButton.wav");
                            return;
                        }

                        // Repair all items
                        var svc = MuGame.Network?.GetCharacterService();
                        if (svc != null)
                        {
                            _ = svc.SendRepairItemRequestAsync(0xFF, false); // 0xFF = repair all
                            SoundController.Instance.PlayBuffer("Sound/iButton.wav");
                        }
                        return;
                    }
                }

                // Handle window dragging
                if (leftJustPressed && IsMouseOverDragArea(mousePos) && !_isDragging)
                {
                    DateTime now = DateTime.Now;
                    if ((now - _lastClickTime).TotalMilliseconds < 500)
                    {
                        // Double-click to reset position
                        Align = ControlAlign.None;
                        _lastClickTime = DateTime.MinValue;
                    }
                    else
                    {
                        _isDragging = true;
                        _dragOffset = new Point(mousePos.X - X, mousePos.Y - Y);
                        Align = ControlAlign.None;
                        _lastClickTime = now;
                    }
                }
                else if (leftJustReleased && _isDragging)
                {
                    _isDragging = false;
                }
                else if (_isDragging && leftPressed)
                {
                    X = mousePos.X - _dragOffset.X;
                    Y = mousePos.Y - _dragOffset.Y;
                }

                if (!_isDragging)
                {
                    UpdateHoverState();
                    HandleMouseInput();
                }
            }
            else if (_wasVisible)
            {
                HandleVisibilityLost();
            }

            _wasVisible = Visible;
        }

        private bool IsMouseOverDragArea(Point mousePos)
        {
            Rectangle headerScreen = Translate(_headerRect);
            Rectangle closeScreen = Translate(_closeButtonRect);
            return headerScreen.Contains(mousePos) && !closeScreen.Contains(mousePos);
        }

        private void UpdateChromeHover(Point mousePos)
        {
            var closeRect = Translate(_closeButtonRect);
            _closeHovered = closeRect.Contains(mousePos);

            // Handle repair button hover (only show if repair shop)
            if (_isRepairShop)
            {
                var repairRect = Translate(_repairButtonRect);
                var repairAllRect = Translate(_repairAllButtonRect);
                _repairButtonHovered = repairRect.Contains(mousePos);
                _repairAllButtonHovered = repairAllRect.Contains(mousePos);
            }
            else
            {
                _repairButtonHovered = false;
                _repairAllButtonHovered = false;
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible) return;

            if (_mobileDockedMode)
            {
                DrawMobileShop(gameTime);
                return;
            }

            EnsureStaticSurface();

            var gm = GraphicsManager.Instance;
            var spriteBatch = gm?.Sprite;
            if (spriteBatch == null) return;

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend, transform: UiScaler.SpriteTransform);
            }

            try
            {
                if (_staticSurface != null && !_staticSurface.IsDisposed)
                {
                    spriteBatch.Draw(_staticSurface, DisplayRectangle, Color.White * Alpha);
                }

                var pixel = GraphicsManager.Instance.Pixel;
                ItemGridRenderHelper.DrawGridOverlays(spriteBatch, pixel, DisplayRectangle, _gridRect, _hoveredItem, _hoveredSlot,
                                                      SHOP_SQUARE_WIDTH, SHOP_SQUARE_HEIGHT, Theme.SlotHover, Theme.Accent, Alpha);
                DrawShopItems(spriteBatch);
                DrawCloseButton(spriteBatch);
                if (_isRepairShop)
                {
                    DrawRepairButtons(spriteBatch);
                }
            }
            finally
            {
                scope?.Dispose();
            }
        }

        public override void DrawAfter(GameTime gameTime)
        {
            if (!Visible) return;

            if (_mobileDockedMode)
            {
                if (_selectedItem != null && _selectedTooltipLines.Count > 0)
                    DrawMobileShopTooltip();
                return;
            }

            if (_hoveredItem == null) return;

            var gm = GraphicsManager.Instance;
            var spriteBatch = gm?.Sprite;
            if (spriteBatch == null) return;

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend, transform: UiScaler.SpriteTransform);
            }

            try
            {
                DrawTooltip(spriteBatch);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        public override void Dispose()
        {
            base.Dispose();

            if (_characterState != null)
            {
                _characterState.ShopItemsChanged -= RefreshShopContent;
                _characterState = null;
            }

            _staticSurface?.Dispose();
            _staticSurface = null;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            InvalidateStaticSurface();
        }

        // ═══════════════════════════════════════════════════════════════
        // DRAWING PRIMITIVES
        // ═══════════════════════════════════════════════════════════════

        private void DrawWindowBackground(SpriteBatch spriteBatch, Rectangle rect)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            spriteBatch.Draw(pixel, rect, Theme.BorderOuter);

            var innerRect = new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4);
            UiDrawHelper.DrawVerticalGradient(spriteBatch, innerRect, Theme.BgDark, Theme.BgDarkest);

            spriteBatch.Draw(pixel, new Rectangle(innerRect.X, innerRect.Y, innerRect.Width, 1), Theme.BorderInner * 0.5f);
            spriteBatch.Draw(pixel, new Rectangle(innerRect.X, innerRect.Y, 1, innerRect.Height), Theme.BorderInner * 0.3f);

            UiDrawHelper.DrawCornerAccents(spriteBatch, rect, Theme.Accent * 0.4f);
        }

        private void DrawPanel(SpriteBatch spriteBatch, Rectangle rect, Color bgColor, bool withBorder = true)
        {
            UiDrawHelper.DrawPanel(spriteBatch, rect, bgColor,
                withBorder ? Theme.BorderInner * 0.8f : (Color?)null,
                withBorder ? Theme.BorderOuter : (Color?)null,
                withBorder ? Theme.BorderInner * 0.6f : null);
        }

        private void DrawSectionHeader(SpriteBatch spriteBatch, string title, int x, int y, int width)
        {
            if (_font == null) return;

            float scale = 0.32f;
            Vector2 size = _font.MeasureString(title) * scale;
            float textX = x + (width - size.X) / 2;

            spriteBatch.DrawString(_font, title, new Vector2(textX + 1, y + 1), Color.Black * 0.6f,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, title, new Vector2(textX, y), Theme.TextGold,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        // ═══════════════════════════════════════════════════════════════
        // STATIC SURFACE RENDERING
        // ═══════════════════════════════════════════════════════════════

        private void EnsureStaticSurface()
        {
            if (!_staticSurfaceDirty && _staticSurface != null && !_staticSurface.IsDisposed)
                return;

            var gd = GraphicsManager.Instance?.GraphicsDevice;
            if (gd == null) return;

            _staticSurface?.Dispose();
            _staticSurface = new RenderTarget2D(gd, WINDOW_WIDTH, WindowHeight, false, SurfaceFormat.Color, DepthFormat.None);

            var previousTargets = gd.GetRenderTargets();
            gd.SetRenderTarget(_staticSurface);
            gd.Clear(Color.Transparent);

            var spriteBatch = GraphicsManager.Instance.Sprite;
            using (new SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend))
            {
                DrawStaticElements(spriteBatch);
            }

            gd.SetRenderTargets(previousTargets);
            _staticSurfaceDirty = false;
        }

        private void InvalidateStaticSurface() => _staticSurfaceDirty = true;

        private void DrawStaticElements(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var fullRect = new Rectangle(0, 0, WINDOW_WIDTH, WindowHeight);
            DrawWindowBackground(spriteBatch, fullRect);
            DrawModernHeader(spriteBatch);
            DrawModernGridSection(spriteBatch);
            DrawModernButtonArea(spriteBatch);
            DrawModernFooter(spriteBatch);
        }

        private void DrawModernHeader(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var headerBg = new Rectangle(8, 6, WINDOW_WIDTH - 16, HEADER_HEIGHT - 8);
            DrawPanel(spriteBatch, headerBg, Theme.BgMid);

            spriteBatch.Draw(pixel, new Rectangle(20, 8, WINDOW_WIDTH - 40, 2), Theme.Accent * 0.8f);
            spriteBatch.Draw(pixel, new Rectangle(30, 10, WINDOW_WIDTH - 60, 1), Theme.AccentDim * 0.4f);

            if (_font != null)
            {
                string title = "NPC SHOP";
                float scale = 0.50f;
                Vector2 size = _font.MeasureString(title) * scale;
                Vector2 pos = new((WINDOW_WIDTH - size.X) / 2, (HEADER_HEIGHT - size.Y) / 2 + 2);

                spriteBatch.Draw(pixel, new Rectangle((int)pos.X - 20, (int)pos.Y - 4, (int)size.X + 40, (int)size.Y + 8),
                                Theme.AccentGlow * 0.3f);

                spriteBatch.DrawString(_font, title, pos + new Vector2(2, 2), Color.Black * 0.5f,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, title, pos, Theme.TextWhite,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }

            int sepY = HEADER_HEIGHT - 2;
            UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(20, sepY, (WINDOW_WIDTH - 40) / 2, 1),
                                  Color.Transparent, Theme.BorderInner);
            UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(WINDOW_WIDTH / 2, sepY, (WINDOW_WIDTH - 40) / 2, 1),
                                  Theme.BorderInner, Color.Transparent);
        }

        private void DrawModernGridSection(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            DrawSectionHeader(spriteBatch, "ITEMS FOR SALE", _gridFrameRect.X, _gridFrameRect.Y + 4, _gridFrameRect.Width);
            DrawPanel(spriteBatch, _gridFrameRect, Theme.BgMid);

            spriteBatch.Draw(pixel, _gridRect, Theme.SlotBg);

            spriteBatch.Draw(pixel, new Rectangle(_gridRect.X, _gridRect.Y, _gridRect.Width, 2), Color.Black * 0.4f);
            spriteBatch.Draw(pixel, new Rectangle(_gridRect.X, _gridRect.Y, 2, _gridRect.Height), Color.Black * 0.3f);

            Color gridLine = new(40, 48, 60, 100);
            Color gridLineMajor = new(55, 65, 80, 120);

            for (int x = 1; x < SHOP_COLUMNS; x++)
            {
                int lineX = _gridRect.X + x * SHOP_SQUARE_WIDTH;
                bool isMajor = x == SHOP_COLUMNS / 2;
                spriteBatch.Draw(pixel, new Rectangle(lineX, _gridRect.Y, 1, _gridRect.Height), isMajor ? gridLineMajor : gridLine);
            }

            for (int y = 1; y < SHOP_ROWS; y++)
            {
                int lineY = _gridRect.Y + y * SHOP_SQUARE_HEIGHT;
                bool isMajor = y == SHOP_ROWS / 2;
                spriteBatch.Draw(pixel, new Rectangle(_gridRect.X, lineY, _gridRect.Width, 1), isMajor ? gridLineMajor : gridLine);
            }

            spriteBatch.Draw(pixel, new Rectangle(_gridRect.X, _gridRect.Bottom - 1, _gridRect.Width, 1), Theme.BorderHighlight * 0.2f);
            spriteBatch.Draw(pixel, new Rectangle(_gridRect.Right - 1, _gridRect.Y, 1, _gridRect.Height), Theme.BorderHighlight * 0.15f);
        }

        private void DrawModernButtonArea(SpriteBatch spriteBatch)
        {
            if (_buttonAreaRect.Height == 0) return;

            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            DrawPanel(spriteBatch, _buttonAreaRect, Theme.BgMid);
        }

        private void DrawModernFooter(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            int sepY = _footerRect.Y - 4;
            UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(30, sepY, (WINDOW_WIDTH - 60) / 2, 1),
                                  Color.Transparent, Theme.Accent * 0.4f);
            UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(WINDOW_WIDTH / 2, sepY, (WINDOW_WIDTH - 60) / 2, 1),
                                  Theme.Accent * 0.4f, Color.Transparent);

            DrawPanel(spriteBatch, _footerRect, Theme.BgMid);

            if (_font != null)
            {
                string hint = _isRepairShop
                    ? (_shopMode == ShopMode.Repair ? "Repair mode - Click items" : "Buy/Sell - Press 'L' to repair")
                    : "Click item to buy";
                float scale = 0.38f;
                Vector2 size = _font.MeasureString(hint) * scale;
                int hintX = _footerRect.X;
                Vector2 pos = new(hintX + ((_footerRect.Width - (hintX - _footerRect.X)) - size.X) / 2,
                                  _footerRect.Y + (_footerRect.Height - size.Y) / 2);

                spriteBatch.DrawString(_font, hint, pos + Vector2.One, Color.Black * 0.5f,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, hint, pos, Theme.TextGold,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private void DrawRepairButtons(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || _font == null) return;

            // Draw Repair button
            var repairRect = Translate(_repairButtonRect);
            Color repairBg = _shopMode == ShopMode.Repair ? Theme.AccentDim : Theme.BgLight;
            Color repairBorder = _repairButtonHovered ? Theme.Accent : Theme.BorderInner;
            UiDrawHelper.DrawPanel(spriteBatch, repairRect, repairBg, repairBorder, Theme.BorderOuter);

            // Draw "Repair item" text for Repair
            string repairText = "Repair item";
            float scale = 0.4f;
            Vector2 textSize = _font.MeasureString(repairText) * scale;
            Vector2 textPos = new(repairRect.X + (repairRect.Width - textSize.X) / 2,
                                  repairRect.Y + (repairRect.Height - textSize.Y) / 2);
            spriteBatch.DrawString(_font, repairText, textPos + Vector2.One, Color.Black * 0.6f,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, repairText, textPos, Theme.TextWhite,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);

            // Draw Repair All button
            var repairAllRect = Translate(_repairAllButtonRect);
            Color repairAllBorder = _repairAllButtonHovered ? Theme.Accent : Theme.BorderInner;
            UiDrawHelper.DrawPanel(spriteBatch, repairAllRect, Theme.BgLight, repairAllBorder, Theme.BorderOuter);

            // Draw "Repair all" text for Repair All
            string allText = "Repair all";
            scale = 0.4f;
            textSize = _font.MeasureString(allText) * scale;
            textPos = new(repairAllRect.X + (repairAllRect.Width - textSize.X) / 2,
                          repairAllRect.Y + (repairAllRect.Height - textSize.Y) / 2);
            spriteBatch.DrawString(_font, allText, textPos + Vector2.One, Color.Black * 0.6f,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, allText, textPos, Theme.TextWhite,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        // ═══════════════════════════════════════════════════════════════
        // DYNAMIC DRAWING
        // ═══════════════════════════════════════════════════════════════

        private void DrawCloseButton(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var rect = Translate(_closeButtonRect);
            Color btnColor = _closeHovered ? Theme.Accent : Theme.TextGray;

            // Draw X symbol
            int cx = rect.X + rect.Width / 2;
            int cy = rect.Y + rect.Height / 2;
            int halfSize = 6;
            int thickness = 2;

            // Draw diagonal lines for X
            for (int i = -halfSize; i <= halfSize; i++)
            {
                spriteBatch.Draw(pixel, new Rectangle(cx + i - thickness / 2, cy + i - thickness / 2, thickness, thickness), btnColor);
                spriteBatch.Draw(pixel, new Rectangle(cx + i - thickness / 2, cy - i - thickness / 2, thickness, thickness), btnColor);
            }
        }

        private void DrawShopItems(SpriteBatch spriteBatch)
        {
            var font = _font ?? GraphicsManager.Instance.Font;
            Point gridOrigin = new(DisplayRectangle.X + _gridRect.X, DisplayRectangle.Y + _gridRect.Y);
            var pixel = GraphicsManager.Instance.Pixel;
            var jewelEntries = new List<(InventoryItem Item, Rectangle Rect)>();

            foreach (var item in _items)
            {
                var rect = new Rectangle(
                    gridOrigin.X + item.GridPosition.X * SHOP_SQUARE_WIDTH,
                    gridOrigin.Y + item.GridPosition.Y * SHOP_SQUARE_HEIGHT,
                    item.Definition.Width * SHOP_SQUARE_WIDTH,
                    item.Definition.Height * SHOP_SQUARE_HEIGHT);

                bool isHovered = item == _hoveredItem;
                Texture2D texture = ResolveItemTexture(item, rect.Width, rect.Height, isHovered);

                // Glow similar to inventory/vault
                Color glowColor = ItemUiHelper.GetItemGlowColor(item, GlowPalette);
                if (glowColor.A > 0 || isHovered)
                {
                    Color finalGlow = isHovered ? Color.Lerp(glowColor, Theme.Accent, 0.4f) : glowColor;
                    finalGlow.A = (byte)Math.Min(255, finalGlow.A + (isHovered ? 40 : 0));
                    ItemUiHelper.DrawItemGlow(spriteBatch, pixel, rect, finalGlow);
                }

                // Cell background
                if (pixel != null)
                {
                    var bgRect = new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2);
                    spriteBatch.Draw(pixel, bgRect, isHovered ? Theme.SlotHover : Theme.SlotBg);
                }

                if (texture != null)
                {
                    spriteBatch.Draw(texture, rect, Color.White * Alpha);

                    if (JewelShineOverlay.ShouldShine(item))
                    {
                        jewelEntries.Add((item, rect));
                    }
                }
                else if (pixel != null)
                {
                    ItemGridRenderHelper.DrawItemPlaceholder(spriteBatch, pixel, font, rect, item, Theme.BgLight, Theme.TextGray * 0.8f);
                }

                if (font != null && item.Definition.BaseDurability == 0 && item.Definition.MagicDurability == 0 && item.Durability > 1)
                {
                    ItemGridRenderHelper.DrawItemStackCount(spriteBatch, font, rect, item.Durability, Theme.TextGold, Alpha);
                }

                ItemGridRenderHelper.DrawItemLevelBadge(spriteBatch, GraphicsManager.Instance.Pixel, font, rect, item.Details.Level,
               lvl => lvl >= 9 ? Theme.AccentBright :
                      lvl >= 7 ? Theme.Accent :
                      lvl >= 4 ? Theme.AccentDim :
                      Theme.TextGray,
               new Color(0, 0, 0, 180));

                if (jewelEntries.Count > 0)
                {
                    JewelShineOverlay.DrawBatch(spriteBatch, jewelEntries, _currentGameTime, Alpha, UiScaler.SpriteTransform);
                }
            }
        }

        private void DrawTooltip(SpriteBatch spriteBatch)
        {
            if (_hoveredItem == null || _font == null) return;

            var lines = ItemUiHelper.BuildTooltipLines(_hoveredItem);
            int buyPrice = GetEffectiveBuyPrice(_hoveredItem);
            if (buyPrice > 0)
            {
                lines.Add(($"Buy Price: {buyPrice} Zen", Theme.TextGold));
            }
            const float scale = 0.44f;
            const int lineSpacing = 4;
            const int paddingX = 14;
            const int paddingY = 12;

            int maxWidth = 0;
            int totalHeight = 0;
            foreach (var (text, _) in lines)
            {
                Vector2 sz = _font.MeasureString(text) * scale;
                maxWidth = Math.Max(maxWidth, (int)MathF.Ceiling(sz.X));
                totalHeight += (int)MathF.Ceiling(sz.Y) + lineSpacing;
            }
            totalHeight += 6;

            int tooltipWidth = maxWidth + paddingX * 2;
            int tooltipHeight = totalHeight + paddingY * 2;

            Point mouse = MuGame.Instance.UiMouseState.Position;
            var itemRect = new Rectangle(
                DisplayRectangle.X + _gridRect.X + _hoveredItem.GridPosition.X * SHOP_SQUARE_WIDTH,
                DisplayRectangle.Y + _gridRect.Y + _hoveredItem.GridPosition.Y * SHOP_SQUARE_HEIGHT,
                _hoveredItem.Definition.Width * SHOP_SQUARE_WIDTH,
                _hoveredItem.Definition.Height * SHOP_SQUARE_HEIGHT);

            Rectangle tooltipRect = new(mouse.X + 16, mouse.Y + 16, tooltipWidth, tooltipHeight);
            Rectangle screenBounds = new(0, 0, UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y);

            if (tooltipRect.Intersects(itemRect))
            {
                tooltipRect.X = itemRect.X - tooltipWidth - 8;
                tooltipRect.Y = itemRect.Y;

                if (tooltipRect.X < 10 || tooltipRect.Intersects(itemRect))
                {
                    tooltipRect.X = itemRect.X;
                    tooltipRect.Y = itemRect.Y - tooltipHeight - 8;

                    if (tooltipRect.Y < 10)
                    {
                        tooltipRect.X = itemRect.X;
                        tooltipRect.Y = itemRect.Bottom + 8;
                    }
                }
            }

            tooltipRect.X = Math.Clamp(tooltipRect.X, 10, screenBounds.Right - tooltipRect.Width - 10);
            tooltipRect.Y = Math.Clamp(tooltipRect.Y, 10, screenBounds.Bottom - tooltipRect.Height - 10);

            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var shadowRect = new Rectangle(tooltipRect.X + 4, tooltipRect.Y + 4, tooltipRect.Width, tooltipRect.Height);
            spriteBatch.Draw(pixel, shadowRect, Color.Black * 0.5f);

            UiDrawHelper.DrawVerticalGradient(spriteBatch, tooltipRect, new Color(20, 24, 32, 252), new Color(12, 14, 18, 254));

            bool isExcellent = _hoveredItem.Details.IsExcellent;
            bool isAncient = _hoveredItem.Details.IsAncient;
            bool isHighLevel = _hoveredItem.Details.Level >= 7;

            Color borderColor = isExcellent ? Theme.GlowExcellent :
                                isAncient ? Theme.GlowAncient :
                                isHighLevel ? Theme.Accent :
                                Theme.TextWhite;

            const int borderThickness = 2;
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X, tooltipRect.Y, tooltipRect.Width, borderThickness), borderColor);
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X, tooltipRect.Bottom - borderThickness, tooltipRect.Width, borderThickness), borderColor);
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X, tooltipRect.Y, borderThickness, tooltipRect.Height), borderColor);
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.Right - borderThickness, tooltipRect.Y, borderThickness, tooltipRect.Height), borderColor);

            int textY = tooltipRect.Y + paddingY;
            bool firstLine = true;
            foreach (var (text, color) in lines)
            {
                Vector2 textSize = _font.MeasureString(text) * scale;
                int textX = tooltipRect.X + (tooltipRect.Width - (int)textSize.X) / 2;

                spriteBatch.DrawString(_font, text, new Vector2(textX + 1, textY + 1), Color.Black * 0.7f,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                Color lineColor = firstLine ? borderColor : color;
                spriteBatch.DrawString(_font, text, new Vector2(textX, textY), lineColor,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);

                textY += (int)textSize.Y + lineSpacing;

                if (firstLine)
                {
                    textY += 2;
                    spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X + 8, textY, tooltipRect.Width - 16, 1), borderColor * 0.3f);
                    textY += 4;
                    firstLine = false;
                }
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // INPUT HANDLING
        // ═══════════════════════════════════════════════════════════════

        private void HandleMouseInput()
        {
            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;

            bool leftJustPressed = mouse.LeftButton == ButtonState.Pressed &&
                                   prev.LeftButton == ButtonState.Released;

            if (!leftJustPressed) return;

            // Prevent input when a modal dialog is open (e.g., sell confirmation)
            if (IsModalDialogOpen()) return;

            // Ignore shop clicks while dragging an item from inventory/vault (so a sell drop doesn't auto-buy a shop item)
            if (InventoryControl.Instance?.GetDraggedItem() != null || VaultControl.Instance?.GetDraggedItem() != null) return;

            Point mousePos = mouse.Position;

            if (DisplayRectangle.Contains(mousePos))
            {
                Scene?.SetMouseInputConsumed();
                if (Scene != null && Scene.FocusControl != this)
                {
                    Scene.FocusControl = this;
                }
            }

            if (Scene?.FocusControl != this) return;
            if (_hoveredItem == null) return;

            if (MuGame.AppSettings?.OfflineMode == true)
            {
                TryBuyItemOffline(_hoveredItem);
                return;
            }

            byte slot = (byte)(_hoveredItem.GridPosition.Y * SHOP_COLUMNS + _hoveredItem.GridPosition.X);
            var svc = MuGame.Network?.GetCharacterService();
            if (svc != null)
            {
                _ = svc.SendBuyItemFromNpcRequestAsync(slot);
            }
        }

        private void TryBuyItemOffline(InventoryItem shopItem)
        {
            var state = _characterState ?? MuGame.Network?.GetCharacterState();
            if (shopItem == null || state == null)
                return;

            int buyPrice = GetEffectiveBuyPrice(shopItem);
            if (buyPrice < 0) buyPrice = 0;

            if (state.InventoryZen < (uint)buyPrice)
            {
                NotifyPlayer("Không đủ Zen.");
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            var def = shopItem.Definition;
            int itemW = Math.Max(1, def?.Width ?? 1);
            int itemH = Math.Max(1, def?.Height ?? 1);
            if (!TryFindFreeInventorySlot(state, itemW, itemH, out byte targetSlot))
            {
                NotifyPlayer("Túi đồ đã đầy.");
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            byte[] rawCopy = shopItem.RawData != null ? (byte[])shopItem.RawData.Clone() : Array.Empty<byte>();
            state.UpdateInventoryZen(state.InventoryZen - (uint)buyPrice);
            state.AddOrUpdateInventoryItem(targetSlot, rawCopy);
            state.RaiseInventoryChanged();
            MuGame.OfflineSaveService?.RequestAutoSave(state);

            SoundController.Instance?.PlayBuffer("Sound/pGetItem.wav");
            string itemName = def?.Name ?? ItemDatabase.GetItemName(rawCopy) ?? "Vật phẩm";
            NotifyPlayer($"Đã mua {itemName} (-{buyPrice} Zen).");
        }

        private void NotifyPlayer(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            if (Scene is Scenes.GameScene gameScene)
            {
                gameScene.ShowNotificationMessage(MUnique.OpenMU.Network.Packets.ServerToClient.ServerMessage.MessageType.BlueNormal, message);
                gameScene.ChatLog?.AddMessage("Shop", message, MessageType.System);
            }
        }

        private static bool TryFindFreeInventorySlot(CharacterState state, int width, int height, out byte freeSlot)
        {
            freeSlot = 0;
            bool[,] occupied = new bool[InventoryControl.Columns, InventoryControl.Rows];
            int offset = InventoryControl.InventorySlotOffsetConstant;

            foreach (var kv in state.GetInventoryItems())
            {
                if (kv.Key < offset || kv.Value == null)
                    continue;

                int localSlot = kv.Key - offset;
                int startX = localSlot % InventoryControl.Columns;
                int startY = localSlot / InventoryControl.Columns;
                var def = ItemDatabase.GetItemDefinition(kv.Value);
                int w = Math.Max(1, def?.Width ?? 1);
                int h = Math.Max(1, def?.Height ?? 1);

                for (int dy = 0; dy < h; dy++)
                {
                    for (int dx = 0; dx < w; dx++)
                    {
                        int gx = startX + dx;
                        int gy = startY + dy;
                        if (gx >= 0 && gx < InventoryControl.Columns && gy >= 0 && gy < InventoryControl.Rows)
                        {
                            occupied[gx, gy] = true;
                        }
                    }
                }
            }

            for (int y = 0; y <= InventoryControl.Rows - height; y++)
            {
                for (int x = 0; x <= InventoryControl.Columns - width; x++)
                {
                    bool fits = true;
                    for (int dy = 0; dy < height && fits; dy++)
                    {
                        for (int dx = 0; dx < width; dx++)
                        {
                            if (occupied[x + dx, y + dy])
                            {
                                fits = false;
                                break;
                            }
                        }
                    }

                    if (fits)
                    {
                        freeSlot = (byte)(offset + y * InventoryControl.Columns + x);
                        return true;
                    }
                }
            }

            return false;
        }

        private static int GetEffectiveBuyPrice(InventoryItem item)
        {
            if (item == null)
                return 0;

            int price = ItemPriceCalculator.CalculateBuyPrice(item);
            if (price > 0)
                return price;

            if (MuGame.AppSettings?.OfflineMode != true)
                return 0;

            if (item.RawData != null && ItemDataParser.TryGetGroupAndNumber(item.RawData, out byte group, out short number) && group == Core.OfflineItemCodec.GroupPotions)
            {
                return number switch
                {
                    0 => 30,                                              // Apple
                    Core.OfflineItemCodec.ItemSmallHealingPotion => 50,
                    Core.OfflineItemCodec.ItemHealingPotion => 100,
                    Core.OfflineItemCodec.ItemLargeHealingPotion => 250,
                    Core.OfflineItemCodec.ItemSmallManaPotion => 50,
                    Core.OfflineItemCodec.ItemManaPotion => 100,
                    Core.OfflineItemCodec.ItemLargeManaPotion => 250,
                    Core.OfflineItemCodec.ItemAntidote => 80,
                    9 => 150,                                             // Ale
                    Core.OfflineItemCodec.ItemTownPortalScroll => 100,
                    _ => 100
                };
            }

            return 100;
        }

        public void OpenWindow()
        {
            EnsureCharacterState();
            if (MuGame.AppSettings?.OfflineMode == true && _characterState != null && _characterState.GetShopItems().Count == 0)
            {
                PopulateOfflineShopItems();
            }

            if (Visible)
            {
                BringToFront();
                if (Scene != null)
                    Scene.FocusControl = this;
                return;
            }

            ForceAlignNow();
            Align = ControlAlign.None;
            _closeRequestSent = false;
            _isDragging = false;
            _pendingShow = true;
            _warmupComplete = false;
        }

        public void ToggleWindow()
        {
            if (Visible || _pendingShow)
                CloseWindow();
            else
                OpenWindow();
        }

        public void CloseWindow()
        {
            if (!Visible && !_pendingShow) return;
            Visible = false;
            HandleVisibilityLost();
            _wasVisible = false;
        }

        private void PopulateOfflineShopItems()
        {
            if (_characterState == null)
                return;

            _characterState.ClearShopItems();

            // Row 0-1: Potions and Scrolls for offline play.
            (byte slot, byte group, short number, byte dur)[] catalog =
            {
                (0, Core.OfflineItemCodec.GroupPotions, 0, 3),                                          // Apple
                (1, Core.OfflineItemCodec.GroupPotions, Core.OfflineItemCodec.ItemSmallHealingPotion, 3),
                (2, Core.OfflineItemCodec.GroupPotions, Core.OfflineItemCodec.ItemHealingPotion, 3),
                (3, Core.OfflineItemCodec.GroupPotions, Core.OfflineItemCodec.ItemLargeHealingPotion, 3),
                (4, Core.OfflineItemCodec.GroupPotions, Core.OfflineItemCodec.ItemSmallManaPotion, 3),
                (5, Core.OfflineItemCodec.GroupPotions, Core.OfflineItemCodec.ItemManaPotion, 3),
                (6, Core.OfflineItemCodec.GroupPotions, Core.OfflineItemCodec.ItemLargeManaPotion, 3),
                (7, Core.OfflineItemCodec.GroupPotions, Core.OfflineItemCodec.ItemAntidote, 3),
                (8, Core.OfflineItemCodec.GroupPotions, Core.OfflineItemCodec.ItemTownPortalScroll, 3),
                (9, Core.OfflineItemCodec.GroupPotions, 9, 1)                                           // Ale
            };

            foreach (var entry in catalog)
            {
                byte[] encoded = Core.OfflineItemCodec.EncodeExtended(entry.group, entry.number, level: 0, durability: entry.dur);
                _characterState.AddOrUpdateShopItem(entry.slot, encoded);
            }

            _characterState.RaiseShopItemsChanged();
        }

        private void UpdateHoverState()
        {
            var mousePos = MuGame.Instance.UiMouseState.Position;
            _hoveredSlot = ItemGridRenderHelper.GetSlotAtScreenPosition(DisplayRectangle, _gridRect, SHOP_COLUMNS, SHOP_ROWS, SHOP_SQUARE_WIDTH, SHOP_SQUARE_HEIGHT, mousePos);
            _hoveredItem = GetItemAt(mousePos);
        }

        // ═══════════════════════════════════════════════════════════════
        // HELPERS
        // ═══════════════════════════════════════════════════════════════

        private Rectangle Translate(Rectangle rect)
            => new(DisplayRectangle.X + rect.X, DisplayRectangle.Y + rect.Y, rect.Width, rect.Height);

        private InventoryItem GetItemAt(Point mousePos)
        {
            if (!DisplayRectangle.Contains(mousePos)) return null;

            Point gridOrigin = new(DisplayRectangle.X + _gridRect.X, DisplayRectangle.Y + _gridRect.Y);

            foreach (var item in _items)
            {
                var rect = new Rectangle(
                    gridOrigin.X + item.GridPosition.X * SHOP_SQUARE_WIDTH,
                    gridOrigin.Y + item.GridPosition.Y * SHOP_SQUARE_HEIGHT,
                    item.Definition.Width * SHOP_SQUARE_WIDTH,
                    item.Definition.Height * SHOP_SQUARE_HEIGHT);

                if (rect.Contains(mousePos)) return item;
            }

            return null;
        }

        private void HandleVisibilityLost()
        {
            if (MuGame.AppSettings?.OfflineMode != true)
            {
                SendCloseNpcRequest();
            }
            _characterState?.ClearShopItems();
            _items.Clear();
            _itemTextureCache.Clear();
            _bmdPreviewCache.Clear();
            _hoveredItem = null;
            _hoveredSlot = new Point(-1, -1);
            ClearSelection();
            _wasTouchPressed = false;
            _activeTouchId = null;
            _buyBtnPressed = false;
            _closeBtnPressed = false;
            _repairBtnPressed = false;
            _repairAllBtnPressed = false;
            _isDragging = false;
            _pendingShow = false;

            // Reset repair mode when closing shop
            _shopMode = ShopMode.BuyAndSell;
            _warmupComplete = false;
            if (Scene?.FocusControl == this)
            {
                Scene.FocusControl = null;
            }
        }

        private bool IsModalDialogOpen()
        {
            var scene = Scene;
            if (scene == null) return false;

            for (int i = scene.Controls.Count - 1; i >= 0; i--)
            {
                if (scene.Controls[i] is DialogControl dialog && dialog.Visible)
                {
                    return true;
                }
            }

            return false;
        }

        private void SendCloseNpcRequest()
        {
            if (MuGame.AppSettings?.OfflineMode == true) return;
            if (_closeRequestSent) return;
            _closeRequestSent = true;
            var svc = MuGame.Network?.GetCharacterService();
            if (svc != null)
            {
                _ = svc.SendCloseNpcRequestAsync();
            }
        }

        private void EnsureCharacterState()
        {
            if (_characterState != null) return;

            _characterState = MuGame.Network?.GetCharacterState();
            if (_characterState != null)
            {
                _characterState.ShopItemsChanged += RefreshShopContent;
            }
        }

        private void RefreshShopContent()
        {
            if (_characterState == null) return;

            _items.Clear();
            _itemTextureCache.Clear();
            _bmdPreviewCache.Clear();

            var shopItems = _characterState.GetShopItems();
            int maxSlots = SHOP_COLUMNS * SHOP_ROWS;
            foreach (var kv in shopItems)
            {
                byte slot = kv.Key;
                if (slot >= maxSlots)
                    continue;

                byte[] data = kv.Value;

                int gridX = slot % SHOP_COLUMNS;
                int gridY = slot / SHOP_COLUMNS;

                var def = ItemDatabase.GetItemDefinition(data)
                    ?? new ItemDefinition(0, ItemDatabase.GetItemName(data) ?? "Unknown Item", 1, 1, "Interface/newui_item_box.tga");

                var item = new InventoryItem(def, new Point(gridX, gridY), data);
                byte dur = ItemDatabase.GetItemDurability(data);
                if (dur > 0)
                {
                    item.Durability = dur;
                }
                else if (data.Length > 2)
                {
                    item.Durability = data[2];
                }

                _items.Add(item);
            }

            foreach (var item in _items)
            {
                if (!string.IsNullOrEmpty(item.Definition.TexturePath) &&
                    !item.Definition.TexturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
                {
                    _ = TextureLoader.Instance.Prepare(item.Definition.TexturePath);
                }
            }

            if (_items.Count > 0)
            {
                if (_mobileDockedMode)
                {
                    ClearSelection();
                    SyncMobileVirtualBounds();
                }
                else
                {
                    // Align left with padding before showing, then freeze position to avoid auto realignment
                    ForceAlignNow();
                }
                Align = ControlAlign.None;
                // Use deferred show - warmup happens in Update(), window shows one frame later
                // to avoid black screen flicker from render target switches during Draw().
                _pendingShow = true;
                _warmupComplete = false;
                _closeRequestSent = false;
                _isDragging = false;
            }
        }

        private void WarmupTexturesSync()
        {
            if (GraphicsManager.Instance?.Sprite == null)
                return;

            foreach (var item in _items)
            {
                int w = item.Definition.Width * SHOP_SQUARE_WIDTH;
                int h = item.Definition.Height * SHOP_SQUARE_HEIGHT;
                _ = ResolveItemTexture(item, w, h, animated: false);
            }
        }

        private Texture2D ResolveItemTexture(InventoryItem item, int width, int height, bool animated)
        {
            if (item?.Definition == null) return null;

            string texturePath = item.Definition.TexturePath;
            if (string.IsNullOrEmpty(texturePath)) return null;

            bool isBmd = texturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase);

            if (!isBmd)
            {
                if (_itemTextureCache.TryGetValue(texturePath, out var cached) && cached != null)
                    return cached;

                var tex = TextureLoader.Instance.GetTexture2D(texturePath);
                if (tex != null) _itemTextureCache[texturePath] = tex;
                return tex;
            }

            bool isHovered = animated;

            // Material animation for non-hovered items (if enabled)
            if (!isHovered && Constants.ENABLE_ITEM_MATERIAL_ANIMATION)
            {
                try
                {
                    var mat = BmdPreviewRenderer.GetMaterialAnimatedPreview(item, width, height, _currentGameTime);
                    if (mat != null)
                    {
                        return mat;
                    }
                }
                catch { }
            }

            if (isHovered)
            {
                try
                {
                    return BmdPreviewRenderer.GetSmoothAnimatedPreview(item, width, height, _currentGameTime);
                }
                catch { return null; }
            }

            var cacheKey = (item, width, height, false);
            if (_bmdPreviewCache.TryGetValue(cacheKey, out var cachedPreview) && cachedPreview != null)
                return cachedPreview;

            try
            {
                var preview = BmdPreviewRenderer.GetPreview(item, width, height);
                if (preview != null)
                {
                    _bmdPreviewCache[cacheKey] = preview;
                }
                return preview;
            }
            catch { return null; }
        }

        // ═══════════════════════════════════════════════════════════════
        // REPAIR MODE
        // ═══════════════════════════════════════════════════════════════

        public ShopMode GetShopMode() => _shopMode;
        public bool IsRepairShop => _isRepairShop;
        public bool IsRepairMode => _shopMode == ShopMode.Repair;

        public void SetRepairShop(bool canRepair)
        {
            _isRepairShop = canRepair;
            if (!canRepair && _shopMode == ShopMode.Repair)
            {
                // If NPC can't repair, reset to buy/sell mode
                _shopMode = ShopMode.BuyAndSell;
            }
            BuildLayoutMetrics();
            var newSize = new Point(WINDOW_WIDTH, WindowHeight);
            ControlSize = newSize;
            ViewSize = newSize;              // <-- KLUCZ: utrzymuj ViewSize = ControlSize gdy AutoViewSize=false
            InvalidateStaticSurface();
        }

        public void ToggleRepairMode()
        {
            if (!_isRepairShop) return;

            if (_shopMode == ShopMode.BuyAndSell)
            {
                _shopMode = ShopMode.Repair;
            }
            else
            {
                _shopMode = ShopMode.BuyAndSell;
            }

            InvalidateStaticSurface();

            // TODO: Notify inventory control of mode change
            // InventoryControl.Instance?.SetRepairMode(_shopMode == ShopMode.Repair);
        }

        // ═══════════════════════════════════════════════════════════════
        // MOBILE DOCKED ORNATE MODE (matches MobileInventoryPanel & photo-1.png)
        // ═══════════════════════════════════════════════════════════════

        private void SyncMobileVirtualBounds()
        {
            Rectangle actual = ComputeMobileActualBounds(UiScaler.VirtualSize);
            if (!UiScaler.IsConfigured || UiScaler.ScaleX <= 0.001f || UiScaler.ScaleY <= 0.001f)
            {
                X = actual.X;
                Y = actual.Y;
                ViewSize = new Point(actual.Width, actual.Height);
                ControlSize = ViewSize;
                return;
            }

            Vector2 tl = UiScaler.ToVirtual(new Vector2(actual.X, actual.Y));
            Vector2 br = UiScaler.ToVirtual(new Vector2(actual.Right, actual.Bottom));
            X = (int)MathF.Round(tl.X);
            Y = (int)MathF.Round(tl.Y);
            ViewSize = new Point(Math.Max(1, (int)MathF.Round(br.X) - X), Math.Max(1, (int)MathF.Round(br.Y) - Y));
            ControlSize = ViewSize;
        }

        private MobileShopLayout ComputeMobileShopLayout(Rectangle pPanel)
        {
            MobileShopLayout l = default;
            l.Panel = pPanel;

            float sx = pPanel.Width / MobileHudMetrics.BagPanelRefWidth;
            float sy = pPanel.Height / MobileHudMetrics.BagPanelRefHeight;
            l.Scale = sy;

            int Rw(float w) => Math.Max(6, (int)MathF.Round(w * sx));
            int Rh(float h) => Math.Max(6, (int)MathF.Round(h * sy));

            l.Header = new Rectangle(pPanel.X, pPanel.Y, pPanel.Width, Rh(82f));

            // Circular yellow-rimmed close button at top-right of the shop header (matching photo-1.png)
            int closeSize = Math.Max(22, Math.Min(l.Header.Height - Rh(18f), Rw(54f)));
            l.CloseBtn = new Rectangle(
                pPanel.Right - Rw(20f) - closeSize,
                l.Header.Y + (l.Header.Height - closeSize) / 2 + Rh(2f),
                closeSize,
                closeSize);

            // Tax line centered below header
            int taxTop = l.Header.Bottom + Rh(6f);
            int taxH = Rh(28f);
            int sidePad = Rw(34f);
            l.TaxRect = new Rectangle(pPanel.X + sidePad, taxTop, Math.Max(40, pPanel.Width - sidePad * 2), taxH);

            // Footer space for price label + wide centered "Mua" button (and repair buttons when applicable)
            int footerH = _isRepairShop ? Rh(220f) : Rh(168f);
            int gridOuterPad = Math.Clamp((int)MathF.Round(5f * sy), 3, 7);
            int gridAvailX = pPanel.X + sidePad;
            int gridAvailY = l.TaxRect.Bottom + Rh(6f);
            int gridAvailW = Math.Max(80, pPanel.Width - sidePad * 2);
            int gridAvailH = Math.Max(120, pPanel.Bottom - Rh(34f) - footerH - gridAvailY);

            int cellW = Math.Max(8, (gridAvailW - gridOuterPad * 2) / SHOP_COLUMNS);
            int cellH = Math.Max(8, (gridAvailH - gridOuterPad * 2) / SHOP_ROWS);
            l.CellW = cellW;
            l.CellH = cellH;

            int gridW = cellW * SHOP_COLUMNS;
            int gridH = cellH * SHOP_ROWS;
            int gridX = pPanel.X + (pPanel.Width - gridW) / 2;
            int gridY = gridAvailY + Math.Max(0, (gridAvailH - gridH - gridOuterPad * 2) / 2) + gridOuterPad;
            l.GridRect = new Rectangle(gridX, gridY, gridW, gridH);
            l.GridOuter = new Rectangle(gridX - gridOuterPad, gridY - gridOuterPad, gridW + gridOuterPad * 2, gridH + gridOuterPad * 2);

            int bottomTop = l.GridOuter.Bottom + Rh(12f);
            int btnH = Math.Max(30, Rh(66f));
            int buyW = Math.Max(120, (int)MathF.Round(gridW * 0.56f));

            if (_isRepairShop)
            {
                int repGap = Rw(12f);
                int repBtnW = (gridW - repGap) / 2;
                int repH = Math.Max(26, Rh(50f));
                l.RepairBtn = new Rectangle(gridX, bottomTop, repBtnW, repH);
                l.RepairAllBtn = new Rectangle(l.RepairBtn.Right + repGap, bottomTop, gridW - repBtnW - repGap, repH);
                l.PriceRect = new Rectangle(gridX, l.RepairBtn.Bottom + Rh(10f), gridW, Rh(30f));
                l.BuyBtn = new Rectangle(pPanel.X + (pPanel.Width - buyW) / 2, l.PriceRect.Bottom + Rh(8f), buyW, btnH);
            }
            else
            {
                l.PriceRect = new Rectangle(gridX, bottomTop + Rh(6f), gridW, Rh(34f));
                l.BuyBtn = new Rectangle(pPanel.X + (pPanel.Width - buyW) / 2, l.PriceRect.Bottom + Rh(10f), buyW, btnH);
            }

            // Floating compact tooltip card to the LEFT of the shop header (matching photo-1.png)
            if (_selectedItem != null && _selectedTooltipLines.Count > 0)
            {
                int screenW = Math.Max(1, (int)MathF.Round(UiScaler.ActualSize.X));
                int screenH = Math.Max(1, (int)MathF.Round(UiScaler.ActualSize.Y));
                int padX = Math.Max(10, Rw(16f));
                int padY = Math.Max(8, Rh(12f));
                int gapX = Math.Max(8, Rw(12f));
                int maxW = Math.Min(Math.Max(210, Rw(380f)), Math.Max(160, pPanel.X - gapX - 8));
                int maxH = Math.Min(Math.Max(160, Rh(660f)), Math.Max(130, screenH - 24));
                SpriteFont tipFont = GraphicsManager.Instance?.Font;
                float tipScale = Math.Clamp(18.5f * sy / MathF.Max(tipFont?.LineSpacing ?? 20f, 1f), 0.28f, 1.0f);

                Point tipSz = MobileItemTooltipHelper.MeasureTooltipCardSize(
                    tipFont,
                    _selectedTooltipLines,
                    tipScale,
                    padX,
                    padY,
                    Math.Max(175, Rw(240f)),
                    maxW,
                    Math.Max(70, Rh(90f)),
                    maxH,
                    reservedBottomHeight: 0);

                int tipX = Math.Clamp(pPanel.X - tipSz.X - gapX, 8, Math.Max(8, screenW - tipSz.X - 8));
                int tipY = Math.Clamp(pPanel.Y + Rh(6f), 8, Math.Max(8, screenH - tipSz.Y - 12));
                l.TooltipRect = new Rectangle(tipX, tipY, tipSz.X, tipSz.Y);
            }
            else
            {
                l.TooltipRect = Rectangle.Empty;
            }

            return l;
        }

        private InventoryItem GetMobileShopItemAt(Point actualPt, in MobileShopLayout l)
        {
            if (!l.GridRect.Contains(actualPt) || l.CellW <= 0 || l.CellH <= 0)
                return null;

            for (int i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                if (item?.Definition == null) continue;
                var rect = new Rectangle(
                    l.GridRect.X + item.GridPosition.X * l.CellW,
                    l.GridRect.Y + item.GridPosition.Y * l.CellH,
                    Math.Max(1, item.Definition.Width) * l.CellW,
                    Math.Max(1, item.Definition.Height) * l.CellH);
                if (rect.Contains(actualPt))
                    return item;
            }

            return null;
        }

        private void SelectShopItem(InventoryItem item)
        {
            if (item == null)
            {
                ClearSelection();
                return;
            }

            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            if (Scene is Scenes.GameScene gs)
                gs.ClearMobileInventorySelection();

            _selectedItem = item;
            _selectedBuyPrice = GetEffectiveBuyPrice(item);
            _selectedTooltipLines = MobileItemTooltipHelper.BuildVietnameseTooltipLines(
                item,
                _characterState ?? MuGame.Network?.GetCharacterState(),
                buyPrice: _selectedBuyPrice,
                isRepairMode: false,
                isShopItem: true);
        }

        private void BuySelectedMobileItem()
        {
            if (_selectedItem == null)
                return;

            if (MuGame.AppSettings?.OfflineMode == true)
            {
                TryBuyItemOffline(_selectedItem);
                // Refresh tooltip price affordability tint after Zen changes
                SelectShopItem(_selectedItem);
                return;
            }

            byte slot = (byte)(_selectedItem.GridPosition.Y * SHOP_COLUMNS + _selectedItem.GridPosition.X);
            var svc = MuGame.Network?.GetCharacterService();
            if (svc != null)
            {
                _ = svc.SendBuyItemFromNpcRequestAsync(slot);
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            }
        }

        private void HandleMobileShopInput()
        {
            if (IsModalDialogOpen() || TextFieldControl.ShouldBlockGameTouch)
            {
                _wasTouchPressed = false;
                _activeTouchId = null;
                _buyBtnPressed = false;
                _closeBtnPressed = false;
                _repairBtnPressed = false;
                _repairAllBtnPressed = false;
                return;
            }

            MobileShopLayout l = ComputeMobileShopLayout(ComputeMobileActualBounds(UiScaler.VirtualSize));
            _lastMobileTooltipRect = l.TooltipRect;

            bool pressed = false;
            Point pointerActual = Point.Zero;
            int? touchId = null;

            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            if (touches.Count > 0)
            {
                for (int i = 0; i < touches.Count; i++)
                {
                    TouchLocation t = touches[i];
                    if (t.State != TouchLocationState.Pressed && t.State != TouchLocationState.Moved)
                        continue;
                    if (MobileInputGuard.IsTouchBlocked(t.Id))
                        continue;

                    Point pt = new((int)MathF.Round(t.Position.X), (int)MathF.Round(t.Position.Y));
                    if (_activeTouchId == t.Id || l.Panel.Contains(pt) || (_selectedItem != null && l.TooltipRect.Contains(pt)))
                    {
                        pressed = true;
                        pointerActual = pt;
                        touchId = t.Id;
                        break;
                    }
                }
            }
            else if (!MobileInputGuard.IsMouseBlocked)
            {
                MouseState mouse = Mouse.GetState();
                if (mouse.LeftButton == ButtonState.Pressed)
                {
                    Point pt = new(mouse.X, mouse.Y);
                    if (_wasTouchPressed || l.Panel.Contains(pt) || (_selectedItem != null && l.TooltipRect.Contains(pt)))
                    {
                        pressed = true;
                        pointerActual = pt;
                    }
                }
            }

            if (pressed && !_wasTouchPressed)
            {
                _activeTouchId = touchId;
                _pressStartActual = pointerActual;
                _closeBtnPressed = l.CloseBtn.Contains(pointerActual);
                _buyBtnPressed = _selectedItem != null && l.BuyBtn.Contains(pointerActual);
                _repairBtnPressed = _isRepairShop && l.RepairBtn.Contains(pointerActual);
                _repairAllBtnPressed = _isRepairShop && l.RepairAllBtn.Contains(pointerActual);
            }
            else if (pressed && _wasTouchPressed)
            {
                _closeBtnPressed = l.CloseBtn.Contains(pointerActual) && l.CloseBtn.Contains(_pressStartActual);
                _buyBtnPressed = _selectedItem != null && l.BuyBtn.Contains(pointerActual) && l.BuyBtn.Contains(_pressStartActual);
                _repairBtnPressed = _isRepairShop && l.RepairBtn.Contains(pointerActual) && l.RepairBtn.Contains(_pressStartActual);
                _repairAllBtnPressed = _isRepairShop && l.RepairAllBtn.Contains(pointerActual) && l.RepairAllBtn.Contains(_pressStartActual);
            }
            else if (!pressed && _wasTouchPressed)
            {
                if (_activeTouchId.HasValue)
                    MobileInputGuard.ConsumeTouchUntilRelease(_activeTouchId.Value, Scene);
                else
                    MobileInputGuard.ConsumeFrame(Scene);

                if (_closeBtnPressed)
                {
                    CloseWindow();
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                }
                else if (_buyBtnPressed && _selectedItem != null)
                {
                    BuySelectedMobileItem();
                }
                else if (_repairBtnPressed && _isRepairShop)
                {
                    ToggleRepairMode();
                    SoundController.Instance?.PlayBuffer("Sound/iButton.wav");
                }
                else if (_repairAllBtnPressed && _isRepairShop)
                {
                    if (MuGame.AppSettings?.OfflineMode == true)
                    {
                        var state = _characterState ?? MuGame.Network?.GetCharacterState();
                        bool ok = ItemPriceCalculator.TryRepairAllItemsOffline(state, npcDiscount: true, out _, out _, out string msg);
                        if (ok && state != null)
                            MuGame.OfflineSaveService?.RequestAutoSave(state);
                        NotifyPlayer(msg);
                    }
                    else
                    {
                        var svc = MuGame.Network?.GetCharacterService();
                        if (svc != null)
                            _ = svc.SendRepairItemRequestAsync(0xFF, false);
                    }
                    SoundController.Instance?.PlayBuffer("Sound/iButton.wav");
                }
                else if (l.GridRect.Contains(_pressStartActual))
                {
                    InventoryItem hitItem = GetMobileShopItemAt(_pressStartActual, in l);
                    if (hitItem != null)
                        SelectShopItem(hitItem);
                    else
                        ClearSelection();
                }

                _activeTouchId = null;
                _closeBtnPressed = false;
                _buyBtnPressed = false;
                _repairBtnPressed = false;
                _repairAllBtnPressed = false;
            }

            _wasTouchPressed = pressed;
        }

        private static void EnsureCloseCircleTexture(GraphicsDevice device)
        {
            if (device == null || device.IsDisposed)
                return;
            if (_cachedCloseCircleDevice == device && _cachedCloseCircleTex != null && !_cachedCloseCircleTex.IsDisposed)
                return;

            _cachedCloseCircleTex?.Dispose();
            const int sz = 64;
            var pixels = new Color[sz * sz];
            float half = (sz - 1) * 0.5f;
            float outerR = half - 1f;
            float ringInner = outerR - 5f;
            Color bg = Color.FromNonPremultiplied(54, 42, 22, 245);
            Color rim = Color.FromNonPremultiplied(228, 186, 76, 255);

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist > outerR + 1f)
                    {
                        pixels[y * sz + x] = Color.Transparent;
                        continue;
                    }

                    float aa = Math.Clamp(outerR + 0.6f - dist, 0f, 1f);
                    Color c = dist >= ringInner ? rim : bg;
                    pixels[y * sz + x] = new Color(
                        (byte)(c.R * aa),
                        (byte)(c.G * aa),
                        (byte)(c.B * aa),
                        (byte)(255 * aa));
                }
            }

            _cachedCloseCircleTex = MobileHudTheme.CreateMipmappedTexture(device, sz, sz, pixels);
            _cachedCloseCircleDevice = device;
        }

        private void DrawMobileShop(GameTime gameTime)
        {
            var gd = GraphicsManager.Instance?.GraphicsDevice;
            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            var font = _font ?? GraphicsManager.Instance?.Font;
            if (gd == null || sb == null || pixel == null)
                return;

            InventoryFrameArt.Preload();
            EnsureCloseCircleTexture(gd);

            Rectangle pPanel = ComputeMobileActualBounds(UiScaler.VirtualSize);
            MobileShopLayout l = ComputeMobileShopLayout(pPanel);
            _lastMobileTooltipRect = l.TooltipRect;
            float scale = l.Scale;

            using var scope = new SpriteBatchScope(
                sb,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                effect: null,
                transform: UiScaler.GetNativeUiTransform(gd));

            // 1. Ornate gothic dark-iron frame matching MobileInventoryPanel (photo-1.png)
            var invPanelTex = InventoryFrameArt.Panel;
            var invTitleTex = InventoryFrameArt.Title;
            var invRectTex = InventoryFrameArt.Rect;
            const string title = "Cửa hàng";

            if (invPanelTex != null)
            {
                sb.Draw(pixel, new Rectangle(pPanel.X + 4, pPanel.Y + 6, pPanel.Width, pPanel.Height), Color.Black * 0.42f);
                sb.Draw(invPanelTex, pPanel, Color.White);
                if (invTitleTex != null)
                {
                    int titlePadX = Math.Max(6, (int)MathF.Round(16f * scale));
                    var titleRect = new Rectangle(
                        pPanel.X + titlePadX,
                        l.Header.Y + Math.Max(2, (int)MathF.Round(8f * scale)),
                        Math.Max(20, pPanel.Width - titlePadX * 2),
                        Math.Max(20, l.Header.Height - Math.Max(2, (int)MathF.Round(6f * scale))));
                    sb.Draw(invTitleTex, titleRect, Color.White);
                }
                if (font != null)
                {
                    float tScale = Math.Clamp(22f * scale / MathF.Max(font.LineSpacing, 1f), 0.34f, 1.15f);
                    Vector2 tSz = font.MeasureString(title) * tScale;
                    Vector2 tPos = new(
                        MathF.Round(l.Header.X + (l.Header.Width - tSz.X) * 0.5f),
                        MathF.Round(l.Header.Y + (l.Header.Height - tSz.Y) * 0.5f + 2f * scale));
                    sb.DrawString(font, title, tPos + Vector2.One, Color.Black * 0.92f, 0f, Vector2.Zero, tScale, SpriteEffects.None, 0f);
                    sb.DrawString(font, title, tPos, Color.FromNonPremultiplied(238, 232, 218, 255), 0f, Vector2.Zero, tScale, SpriteEffects.None, 0f);
                }
            }
            else
            {
                MuClassicSkin.DrawClassicWindowFrame(sb, pixel, font, pPanel, l.Header, title, scale, drawHeaderRibbon: true, drawShadow: true);
            }

            // 2. Circular yellow-rimmed close button (matching photo-1.png)
            if (_cachedCloseCircleTex != null)
                sb.Draw(_cachedCloseCircleTex, l.CloseBtn, _closeBtnPressed ? new Color(210, 210, 210) : Color.White);
            if (font != null)
            {
                float xScale = Math.Clamp(20f * scale / MathF.Max(font.LineSpacing, 1f), 0.32f, 1.0f);
                Vector2 xSz = font.MeasureString("X") * xScale;
                Vector2 xPos = new(MathF.Round(l.CloseBtn.X + (l.CloseBtn.Width - xSz.X) * 0.5f), MathF.Round(l.CloseBtn.Y + (l.CloseBtn.Height - xSz.Y) * 0.5f));
                sb.DrawString(font, "X", xPos + Vector2.One, Color.Black * 0.9f, 0f, Vector2.Zero, xScale, SpriteEffects.None, 0f);
                sb.DrawString(font, "X", xPos, Color.FromNonPremultiplied(255, 224, 118, 255), 0f, Vector2.Zero, xScale, SpriteEffects.None, 0f);
            }

            // 3. Subtle Tax line below header
            if (font != null)
            {
                const string taxText = "Tax: 0%";
                float taxScale = Math.Clamp(16.5f * scale / MathF.Max(font.LineSpacing, 1f), 0.28f, 0.92f);
                Vector2 taxSz = font.MeasureString(taxText) * taxScale;
                Vector2 taxPos = new(MathF.Round(l.TaxRect.X + (l.TaxRect.Width - taxSz.X) * 0.5f), MathF.Round(l.TaxRect.Y + (l.TaxRect.Height - taxSz.Y) * 0.5f));
                sb.DrawString(font, taxText, taxPos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, taxScale, SpriteEffects.None, 0f);
                sb.DrawString(font, taxText, taxPos, MobileItemTooltipHelper.TextMuted, 0f, Vector2.Zero, taxScale, SpriteEffects.None, 0f);
            }

            // 4. Recessed 8x15 shop item grid (exact inv_rect border + crisp cell lines)
            sb.Draw(pixel, l.GridOuter, Color.FromNonPremultiplied(8, 9, 12, 244));
            if (invRectTex != null)
                InventoryFrameArt.DrawNineSlice(sb, invRectTex, l.GridOuter, 14, Color.White);
            else
                MuClassicSkin.DrawRecessedTrough(sb, pixel, l.GridOuter, Color.FromNonPremultiplied(7, 8, 11, 255), 3, drawCornerRivets: true);

            Color gridLine = Color.FromNonPremultiplied(48, 52, 60, 155);
            for (int x = 1; x < SHOP_COLUMNS; x++)
                sb.Draw(pixel, new Rectangle(l.GridRect.X + x * l.CellW, l.GridRect.Y, 1, l.GridRect.Height), gridLine);
            for (int y = 1; y < SHOP_ROWS; y++)
                sb.Draw(pixel, new Rectangle(l.GridRect.X, l.GridRect.Y + y * l.CellH, l.GridRect.Width, 1), gridLine);

            // 5. Shop items with selection highlight matching photo-1.png
            _mobileJewelShineScratch.Clear();
            for (int i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                if (item?.Definition == null) continue;
                int iw = Math.Max(1, item.Definition.Width);
                int ih = Math.Max(1, item.Definition.Height);
                var rect = new Rectangle(
                    l.GridRect.X + item.GridPosition.X * l.CellW,
                    l.GridRect.Y + item.GridPosition.Y * l.CellH,
                    iw * l.CellW,
                    ih * l.CellH);

                bool isSelected = ReferenceEquals(item, _selectedItem);
                if (isSelected)
                {
                    sb.Draw(pixel, rect, Color.FromNonPremultiplied(195, 172, 92, 95));
                    UiDrawHelper.DrawBorder(sb, rect, Color.FromNonPremultiplied(228, 200, 112, 225), Math.Max(1, (int)MathF.Round(1.5f * scale)));
                }
                else
                {
                    Color glowColor = ItemUiHelper.GetItemGlowColor(item, GlowPalette);
                    if (glowColor.A > 0)
                        ItemUiHelper.DrawItemGlow(sb, pixel, rect, glowColor, 2);
                }

                Texture2D tex = ResolveItemTexture(item, rect.Width, rect.Height, isSelected);
                if (tex != null && !tex.IsDisposed)
                {
                    int pad = Math.Max(1, (int)MathF.Round(1.5f * scale));
                    var dest = new Rectangle(rect.X + pad, rect.Y + pad, Math.Max(1, rect.Width - pad * 2), Math.Max(1, rect.Height - pad * 2));
                    float fit = MathF.Min((float)dest.Width / Math.Max(1, tex.Width), (float)dest.Height / Math.Max(1, tex.Height));
                    int dw = Math.Max(1, (int)MathF.Round(tex.Width * fit));
                    int dh = Math.Max(1, (int)MathF.Round(tex.Height * fit));
                    var fitted = new Rectangle(dest.X + (dest.Width - dw) / 2, dest.Y + (dest.Height - dh) / 2, dw, dh);
                    sb.Draw(tex, fitted, Color.White);

                    if (JewelShineOverlay.ShouldShine(item))
                        _mobileJewelShineScratch.Add((item, fitted));
                }
                else
                {
                    ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, rect, item, Theme.BgLight, Theme.TextGray * 0.8f);
                }

                if (font != null && item.Definition.BaseDurability == 0 && item.Definition.MagicDurability == 0 && item.Durability > 1)
                {
                    string cnt = item.Durability.ToString();
                    float cScale = Math.Clamp(16f * scale / MathF.Max(font.LineSpacing, 1f), 0.25f, 0.82f);
                    Vector2 cSz = font.MeasureString(cnt) * cScale;
                    Vector2 cPos = new(MathF.Round(rect.Right - cSz.X - 2f), MathF.Round(rect.Top + 1f));
                    sb.DrawString(font, cnt, cPos + Vector2.One, Color.Black * 0.92f, 0f, Vector2.Zero, cScale, SpriteEffects.None, 0f);
                    sb.DrawString(font, cnt, cPos, MobileItemTooltipHelper.TextGold, 0f, Vector2.Zero, cScale, SpriteEffects.None, 0f);
                }

                if (item.Details.Level > 0)
                {
                    ItemGridRenderHelper.DrawItemLevelBadge(
                        sb, pixel, font, rect, item.Details.Level,
                        lvl => lvl >= 9 ? Theme.AccentBright : lvl >= 7 ? Theme.Accent : lvl >= 4 ? Theme.AccentDim : Theme.TextGray,
                        new Color(0, 0, 0, 180));
                }
            }

            if (_mobileJewelShineScratch.Count > 0)
                JewelShineOverlay.DrawBatch(sb, _mobileJewelShineScratch, gameTime, Alpha, UiScaler.GetNativeUiTransform(gd));

            // 6. Footer price label + wide centered "Mua" button (matching photo-1.png)
            float btnTextScale = Math.Clamp(22f * scale / MathF.Max(font?.LineSpacing ?? 20f, 1f), 0.34f, 1.15f);
            if (_isRepairShop)
            {
                MobileItemTooltipHelper.DrawFlatButton(
                    sb, pixel, font, l.RepairBtn, _shopMode == ShopMode.Repair ? "Đang sửa" : "Sửa đồ",
                    _repairBtnPressed, btnTextScale * 0.85f, enabled: true, isPrimary: _shopMode == ShopMode.Repair);
                MobileItemTooltipHelper.DrawFlatButton(
                    sb, pixel, font, l.RepairAllBtn, "Sửa hết",
                    _repairAllBtnPressed, btnTextScale * 0.85f, enabled: true, isPrimary: false);
            }

            if (font != null && _selectedItem != null && _selectedBuyPrice > 0)
            {
                var state = _characterState ?? MuGame.Network?.GetCharacterState();
                bool canAfford = state == null || state.InventoryZen >= (uint)_selectedBuyPrice;
                string priceText = $"Buy Price: {_selectedBuyPrice:N0} Zen";
                float pScale = Math.Clamp(18.5f * scale / MathF.Max(font.LineSpacing, 1f), 0.28f, 1.0f);
                Vector2 pSz = font.MeasureString(priceText) * pScale;
                Vector2 pPos = new(MathF.Round(l.PriceRect.X + (l.PriceRect.Width - pSz.X) * 0.5f), MathF.Round(l.PriceRect.Y + (l.PriceRect.Height - pSz.Y) * 0.5f));
                sb.DrawString(font, priceText, pPos + Vector2.One, Color.Black * 0.9f, 0f, Vector2.Zero, pScale, SpriteEffects.None, 0f);
                sb.DrawString(font, priceText, pPos, canAfford ? MobileItemTooltipHelper.TextGold : MobileItemTooltipHelper.TextRed, 0f, Vector2.Zero, pScale, SpriteEffects.None, 0f);
            }

            bool buyEnabled = _selectedItem != null;
            Texture2D buyBtnTex = _buyBtnPressed ? InventoryFrameArt.ButtonGold : InventoryFrameArt.ButtonDark;
            if (buyBtnTex != null && buyEnabled)
            {
                InventoryFrameArt.DrawNineSlice(sb, buyBtnTex, l.BuyBtn, 10, _buyBtnPressed ? Color.White : new Color(235, 235, 235));
                if (font != null)
                {
                    Vector2 sz = font.MeasureString("Mua") * btnTextScale;
                    Vector2 pos = new(MathF.Round(l.BuyBtn.X + (l.BuyBtn.Width - sz.X) * 0.5f), MathF.Round(l.BuyBtn.Y + (l.BuyBtn.Height - sz.Y) * 0.5f));
                    sb.DrawString(font, "Mua", pos + Vector2.One, Color.Black * 0.9f, 0f, Vector2.Zero, btnTextScale, SpriteEffects.None, 0f);
                    sb.DrawString(font, "Mua", pos, MobileItemTooltipHelper.TextWhite, 0f, Vector2.Zero, btnTextScale, SpriteEffects.None, 0f);
                }
            }
            else
            {
                MobileItemTooltipHelper.DrawFlatButton(
                    sb, pixel, font, l.BuyBtn, "Mua", _buyBtnPressed, btnTextScale, enabled: buyEnabled, isPrimary: false);
            }
        }

        private void DrawMobileShopTooltip()
        {
            var gd = GraphicsManager.Instance?.GraphicsDevice;
            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            var font = _font ?? GraphicsManager.Instance?.Font;
            if (gd == null || sb == null || pixel == null || _selectedItem == null || _selectedTooltipLines.Count == 0)
                return;

            MobileShopLayout l = ComputeMobileShopLayout(ComputeMobileActualBounds(UiScaler.VirtualSize));
            _lastMobileTooltipRect = l.TooltipRect;
            if (l.TooltipRect.IsEmpty)
                return;

            int padX = Math.Max(10, (int)MathF.Round(16f * l.Scale));
            int padY = Math.Max(8, (int)MathF.Round(12f * l.Scale));
            float tipScale = Math.Clamp(18.5f * l.Scale / MathF.Max(font?.LineSpacing ?? 20f, 1f), 0.28f, 1.0f);

            using var scope = new SpriteBatchScope(
                sb,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                effect: null,
                transform: UiScaler.GetNativeUiTransform(gd));

            MobileItemTooltipHelper.DrawTooltipCard(
                sb, pixel, font, l.TooltipRect, _selectedTooltipLines, tipScale, padX, padY, reservedBottomHeight: 0);
        }

    }
}
