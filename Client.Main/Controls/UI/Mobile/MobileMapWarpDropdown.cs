#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Core.Client;
using Client.Main.Data;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Networking;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Mobile map warp dropdown styled after the 2778x1284 reference mockup (anh-map.png).
    /// Replaces the docked minimap body below the header when expanded, scrolls smoothly over
    /// the combat button cluster, and sources all map entries dynamically from MoveCommandDataManager.
    /// </summary>
    public sealed class MobileMapWarpDropdown : GameControl
    {
        private static readonly CultureInfo ViNumberFormat = new("vi-VN");
        private static readonly RasterizerState ScissorRasterizer = new() { CullMode = CullMode.None, ScissorTestEnable = true };

        private static readonly Color PanelBg = Color.FromNonPremultiplied(10, 11, 13, 228);
        private static readonly Color PanelBorder = Color.FromNonPremultiplied(54, 58, 66, 210);
        private static readonly Color RowBg = Color.FromNonPremultiplied(14, 15, 18, 228);
        private static readonly Color RowBgPressed = Color.FromNonPremultiplied(38, 34, 24, 240);
        private static readonly Color RowBgDisabled = Color.FromNonPremultiplied(12, 12, 14, 185);
        private static readonly Color RowBorder = Color.FromNonPremultiplied(62, 66, 74, 175);
        private static readonly Color RowNameEnabled = Color.FromNonPremultiplied(245, 245, 248, 255);
        private static readonly Color RowSubEnabled = Color.FromNonPremultiplied(198, 202, 210, 235);
        private static readonly Color RowNameDisabled = Color.FromNonPremultiplied(118, 122, 128, 190);
        private static readonly Color RowSubDisabled = Color.FromNonPremultiplied(98, 102, 108, 175);
        private static readonly Color ScrollTrackColor = Color.FromNonPremultiplied(255, 255, 255, 24);
        private static readonly Color ScrollThumbColor = Color.FromNonPremultiplied(235, 194, 93, 150);

        private sealed class MapRow
        {
            public MoveCommandInfo Info;
            public int EffectiveLevel;
            public bool CanMove;
            public string Subtitle = string.Empty;
            public string? BlockedReason;
        }

        private readonly List<MapRow> _rows = new();
        private float _scrollY;
        private float _maxScrollY;
        private int _pressedRowIndex = -1;
        private int? _activeTouchId;
        private bool _touchStartedInside;
        private bool _isDragging;
        private float _dragStartY;
        private float _dragLastY;
        private bool _prevMouseLeftDown;
        private int _prevScrollWheel;

        private GraphicsDevice? _texDevice;
        private Texture2D? _panelFillTex;
        private Texture2D? _rowFillTex;

        private Func<Rectangle>? _headerRectProvider;

        public event Action<MoveCommandInfo>? MapSelected;
        public event Action<string>? MapBlocked;
        public event Action? Closed;

        public bool IsOpen => Visible;

        public MobileMapWarpDropdown()
        {
            Interactive = true;
            Visible = false;
            Align = ControlAlign.None;
            AutoViewSize = false;
        }

        public void SetHeaderRectProvider(Func<Rectangle> provider)
        {
            _headerRectProvider = provider;
        }

        public static Rectangle ComputePanelBounds(Point virtualSize)
        {
            Vector2 vs = virtualSize.ToVector2();
            var safe = MobileHudMetrics.GetSafeInsets(vs);
            Rectangle r = MobileHudMetrics.RefRect(
                vs,
                MobileHudMetrics.MapWarpRefX,
                MobileHudMetrics.MapWarpRefY,
                MobileHudMetrics.MapWarpRefWidth,
                MobileHudMetrics.MapWarpRefHeight);

            int minX = (int)MathF.Ceiling(safe.Left);
            int minY = (int)MathF.Ceiling(MathF.Max(safe.Top, vs.Y * 0.02f));
            int maxRight = virtualSize.X - (int)MathF.Ceiling(safe.Right);
            float bottomBarH = Game.Hud.ExperienceBarControl.GetBarHeight(vs) + MobileHudMetrics.RefY(vs, MobileHudMetrics.BottomInfoStripRefHeight);
            int maxBottom = virtualSize.Y - (int)MathF.Ceiling(MathF.Max(safe.Bottom, bottomBarH) + vs.Y * 0.02f);
            int x = Math.Clamp(r.X, minX, Math.Max(minX, maxRight - r.Width));
            int y = Math.Clamp(r.Y, minY, Math.Max(minY, maxBottom - r.Height));
            int h = Math.Min(r.Height, Math.Max(80, maxBottom - y));
            return new Rectangle(x, y, r.Width, h);
        }

        public bool ContainsScreenPoint(Vector2 screenPoint)
        {
            if (!Visible)
                return false;

            Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
            Rectangle bounds = ComputePanelBounds(UiScaler.VirtualSize);
            return bounds.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y));
        }

        public void Open()
        {
            RefreshMaps();
            _scrollY = 0f;
            _pressedRowIndex = -1;
            _activeTouchId = null;
            _touchStartedInside = false;
            _isDragging = false;
            _prevMouseLeftDown = Mouse.GetState().LeftButton == ButtonState.Pressed;
            _prevScrollWheel = MuGame.Instance?.UiMouseState.ScrollWheelValue ?? 0;
            SyncBounds();
            Visible = true;
            BringToFront();
            MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
        }

        public void Close()
        {
            if (!Visible)
                return;

            Visible = false;
            _pressedRowIndex = -1;
            _activeTouchId = null;
            _touchStartedInside = false;
            _isDragging = false;
            MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
            Closed?.Invoke();
        }

        public void Toggle()
        {
            if (Visible)
                Close();
            else
                Open();
        }

        public void RefreshMaps()
        {
            _rows.Clear();
            var list = MoveCommandDataManager.Instance.GetMoveCommandDataList();
            list.Sort((a, b) => a.Index.CompareTo(b.Index));
            var state = MuGame.Network?.GetCharacterState();

            for (int i = 0; i < list.Count; i++)
            {
                var info = list[i];
                int reqLv = GetEffectiveRequiredLevel(info, state);
                bool canMove = true;
                string? reason = null;

                if (state != null)
                {
                    if (state.Level < reqLv)
                    {
                        canMove = false;
                        reason = $"Cần tối thiểu Lv {reqLv} (hiện tại Lv {state.Level}).";
                    }
                    else if (state.InventoryZen < info.RequiredZen)
                    {
                        canMove = false;
                        reason = $"Không đủ Zen: cần {FormatZen(info.RequiredZen)}z (hiện có {FormatZen(state.InventoryZen)}z).";
                    }
                    else if (state.HeroState == CharacterHeroState.PlayerKiller1stStage ||
                             state.HeroState == CharacterHeroState.PlayerKiller2ndStage)
                    {
                        canMove = false;
                        reason = "Không thể dịch chuyển khi đang ở trạng thái PK.";
                    }
                }

                _rows.Add(new MapRow
                {
                    Info = info,
                    EffectiveLevel = reqLv,
                    CanMove = canMove,
                    Subtitle = $"Min.Lv {reqLv}  |  {FormatZen(info.RequiredZen)}z",
                    BlockedReason = reason
                });
            }

            UpdateScrollBounds();
        }

        private static string FormatZen(long amount) => amount.ToString("#,##0", ViNumberFormat);

        public static int GetEffectiveRequiredLevel(MoveCommandInfo info, CharacterState? state)
        {
            if (state == null || info.RequiredLevel == 400)
                return info.RequiredLevel;

            var cls = state.Class;
            if (cls == CharacterClassNumber.MagicGladiator || cls == CharacterClassNumber.DuelMaster ||
                cls == CharacterClassNumber.DarkLord || cls == CharacterClassNumber.LordEmperor ||
                cls == CharacterClassNumber.RageFighter || cls == CharacterClassNumber.FistMaster)
            {
                return (int)(info.RequiredLevel * 2.0f / 3.0f);
            }

            return info.RequiredLevel;
        }

        private void SyncBounds()
        {
            Rectangle b = ComputePanelBounds(UiScaler.VirtualSize);
            X = b.X;
            Y = b.Y;
            ViewSize = new Point(b.Width, b.Height);
            ControlSize = ViewSize;
            UpdateScrollBounds();
        }

        private void UpdateScrollBounds()
        {
            Vector2 vs = UiScaler.VirtualSize.ToVector2();
            Rectangle panel = ComputePanelBounds(UiScaler.VirtualSize);
            float headerH = MobileHudMetrics.RefY(vs, MobileHudMetrics.MapWarpHeaderRefHeight);
            float rowH = MobileHudMetrics.RefY(vs, MobileHudMetrics.MapWarpRowRefHeight);
            float rowGap = MathF.Max(1f, MobileHudMetrics.RefY(vs, 2f));
            float listH = MathF.Max(20f, panel.Height - headerH - 4f);
            float totalH = _rows.Count * (rowH + rowGap);
            _maxScrollY = MathF.Max(0f, totalH - listH);
            _scrollY = Math.Clamp(_scrollY, 0f, _maxScrollY);
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            SyncBounds();
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible)
                return;

            if (TextFieldControl.ShouldBlockGameTouch)
            {
                _activeTouchId = null;
                _pressedRowIndex = -1;
                _isDragging = false;
                return;
            }

            SyncBounds();
            // Always swallow input while dropdown is open so taps never reach combat buttons or world.
            MobileInputGuard.ConsumeFrame(Scene);

            Vector2 vs = UiScaler.VirtualSize.ToVector2();
            Rectangle panel = ComputePanelBounds(UiScaler.VirtualSize);
            Rectangle headerRect = _headerRectProvider?.Invoke() ?? Rectangle.Empty;
            float headerH = MobileHudMetrics.RefY(vs, MobileHudMetrics.MapWarpHeaderRefHeight);
            float rowH = MobileHudMetrics.RefY(vs, MobileHudMetrics.MapWarpRowRefHeight);
            float rowGap = MathF.Max(1f, MobileHudMetrics.RefY(vs, 2f));
            Rectangle listRect = new(
                panel.X + 2,
                (int)MathF.Round(panel.Y + headerH),
                Math.Max(10, panel.Width - 4),
                Math.Max(10, panel.Height - (int)MathF.Round(headerH) - 2));

            float dragThreshold = MathF.Max(4f, MobileHudMetrics.RefY(vs, 14f));

            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            MouseState mouse = Mouse.GetState();
            bool mouseLeft = mouse.LeftButton == ButtonState.Pressed;

            if (touches.Count > 0)
            {
                if (_activeTouchId.HasValue)
                {
                    if (MobileInputGuard.TryFindActiveTouch(touches, _activeTouchId.Value, out TouchLocation activeTouch))
                    {
                        Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(activeTouch.Position);
                        if (_touchStartedInside)
                        {
                            float deltaTotal = MathF.Abs(vPos.Y - _dragStartY);
                            if (!_isDragging && deltaTotal > dragThreshold)
                            {
                                _isDragging = true;
                                _pressedRowIndex = -1;
                            }

                            if (_isDragging)
                            {
                                float dy = vPos.Y - _dragLastY;
                                _scrollY = Math.Clamp(_scrollY - dy, 0f, _maxScrollY);
                            }
                            _dragLastY = vPos.Y;
                        }
                    }
                    else
                    {
                        Vector2 relPos = Vector2.Zero;
                        bool haveRel = false;
                        for (int i = 0; i < touches.Count; i++)
                        {
                            if (touches[i].Id == _activeTouchId.Value)
                            {
                                relPos = VirtualJoystickControl.ScreenToVirtual(touches[i].Position);
                                haveRel = true;
                                break;
                            }
                        }

                        if (!_touchStartedInside)
                        {
                            // Tapping outside (or tapping header again) closes the dropdown.
                            Close();
                        }
                        else if (!_isDragging && _pressedRowIndex >= 0)
                        {
                            int hit = haveRel ? HitTestRow(relPos, listRect, rowH, rowGap) : _pressedRowIndex;
                            if (hit == _pressedRowIndex)
                            {
                                ActivateRow(_pressedRowIndex);
                            }
                        }

                        MobileInputGuard.ConsumeTouchUntilRelease(_activeTouchId.Value, Scene);
                        _activeTouchId = null;
                        _pressedRowIndex = -1;
                        _isDragging = false;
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

                        Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(touch.Position);
                        int px = (int)MathF.Round(vPos.X);
                        int py = (int)MathF.Round(vPos.Y);
                        _activeTouchId = touch.Id;
                        _dragStartY = vPos.Y;
                        _dragLastY = vPos.Y;
                        _isDragging = false;

                        if (panel.Contains(px, py))
                        {
                            _touchStartedInside = true;
                            _pressedRowIndex = HitTestRow(vPos, listRect, rowH, rowGap);
                        }
                        else
                        {
                            _touchStartedInside = false;
                            _pressedRowIndex = -1;
                            // Header or outside tap will close on release without passing through.
                            _ = headerRect;
                        }
                        break;
                    }
                }

                _prevMouseLeftDown = false;
            }
            else
            {
                if (_activeTouchId.HasValue)
                {
                    MobileInputGuard.ConsumeTouchUntilRelease(_activeTouchId.Value, Scene);
                    _activeTouchId = null;
                    _pressedRowIndex = -1;
                    _isDragging = false;
                    _touchStartedInside = false;
                }

                // Mouse wheel scrolling
                int wheel = MuGame.Instance?.UiMouseState.ScrollWheelValue ?? mouse.ScrollWheelValue;
                int wheelDelta = wheel - _prevScrollWheel;
                _prevScrollWheel = wheel;
                if (wheelDelta != 0)
                {
                    Vector2 wheelPos = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                    if (panel.Contains((int)MathF.Round(wheelPos.X), (int)MathF.Round(wheelPos.Y)))
                    {
                        float step = (rowH + rowGap) * (wheelDelta > 0 ? -1f : 1f);
                        _scrollY = Math.Clamp(_scrollY + step, 0f, _maxScrollY);
                    }
                }

                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                int px = (int)MathF.Round(vPos.X);
                int py = (int)MathF.Round(vPos.Y);

                if (mouseLeft)
                {
                    if (!_prevMouseLeftDown)
                    {
                        _dragStartY = vPos.Y;
                        _dragLastY = vPos.Y;
                        _isDragging = false;
                        if (panel.Contains(px, py))
                        {
                            _touchStartedInside = true;
                            _pressedRowIndex = HitTestRow(vPos, listRect, rowH, rowGap);
                        }
                        else
                        {
                            _touchStartedInside = false;
                            _pressedRowIndex = -1;
                        }
                    }
                    else if (_touchStartedInside)
                    {
                        if (!_isDragging && MathF.Abs(vPos.Y - _dragStartY) > dragThreshold)
                        {
                            _isDragging = true;
                            _pressedRowIndex = -1;
                        }
                        if (_isDragging)
                        {
                            float dy = vPos.Y - _dragLastY;
                            _scrollY = Math.Clamp(_scrollY - dy, 0f, _maxScrollY);
                        }
                        _dragLastY = vPos.Y;
                    }
                }
                else if (_prevMouseLeftDown)
                {
                    if (!_touchStartedInside)
                    {
                        Close();
                    }
                    else if (!_isDragging && _pressedRowIndex >= 0)
                    {
                        int hit = HitTestRow(vPos, listRect, rowH, rowGap);
                        if (hit == _pressedRowIndex)
                            ActivateRow(_pressedRowIndex);
                    }

                    MobileInputGuard.ConsumeMouseUntilRelease(Scene);
                    _pressedRowIndex = -1;
                    _isDragging = false;
                    _touchStartedInside = false;
                }

                _prevMouseLeftDown = mouseLeft;
            }
        }

        private int HitTestRow(Vector2 vPos, Rectangle listRect, float rowH, float rowGap)
        {
            int px = (int)MathF.Round(vPos.X);
            int py = (int)MathF.Round(vPos.Y);
            if (!listRect.Contains(px, py))
                return -1;

            float step = rowH + rowGap;
            if (step <= 0.01f)
                return -1;

            int idx = (int)MathF.Floor((vPos.Y - listRect.Y + _scrollY) / step);
            return (idx >= 0 && idx < _rows.Count) ? idx : -1;
        }

        private void ActivateRow(int index)
        {
            if (index < 0 || index >= _rows.Count)
                return;

            var row = _rows[index];
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            if (!row.CanMove)
            {
                MapBlocked?.Invoke(row.BlockedReason ?? $"Không thể dịch chuyển đến {row.Info.DisplayName}.");
                return;
            }

            MapSelected?.Invoke(row.Info);
            Close();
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

            EnsureTextures(gd);

            // Convert panel rect to native back-buffer pixel space for crisp Retina text & borders.
            Point vs = UiScaler.VirtualSize;
            Rectangle vPanel = ComputePanelBounds(vs);
            Rectangle pPanel = UiScaler.ToActual(vPanel);

            float sx = pPanel.Width / MathF.Max(MobileHudMetrics.MapWarpRefWidth, 1f);
            float sy = pPanel.Height / MathF.Max(MobileHudMetrics.MapWarpRefHeight, 1f);
            float scaleUniform = MathF.Min(sx, sy);

            int headerH = Math.Max(18, (int)MathF.Round(MobileHudMetrics.MapWarpHeaderRefHeight * sy));
            int rowH = Math.Max(34, (int)MathF.Round(MobileHudMetrics.MapWarpRowRefHeight * sy));
            int rowGap = Math.Max(1, (int)MathF.Round(2f * sy));
            int listPadX = Math.Max(2, (int)MathF.Round(3f * sx));
            float scrollRatio = vPanel.Height > 0 ? pPanel.Height / (float)vPanel.Height : 1f;
            float pScrollY = _scrollY * scrollRatio;

            Rectangle pList = new(
                pPanel.X + listPadX,
                pPanel.Y + headerH,
                Math.Max(10, pPanel.Width - listPadX * 2),
                Math.Max(10, pPanel.Height - headerH - Math.Max(2, (int)MathF.Round(3f * sy))));

            // End any parent SpriteBatch cleanly and draw in native pixel space with Scissor clipping.
            bool wasInBatch = SpriteBatchScope.BatchIsBegun;
            if (wasInBatch)
                sb.End();

            Rectangle prevScissor = gd.ScissorRectangle;
            try
            {
                sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, Matrix.Identity);

                // Outer panel background + thin border
                if (_panelFillTex != null && !_panelFillTex.IsDisposed)
                    sb.Draw(_panelFillTex, pPanel, PanelBg);
                else
                    sb.Draw(pixel, pPanel, PanelBg);
                UiDrawHelper.DrawBorder(sb, pPanel, PanelBorder, Math.Max(1, (int)MathF.Round(scaleUniform)));

                // Gold title "Di chuyển đến"
                if (font != null)
                {
                    const string title = "Di chuyển đến";
                    float titleScale = Math.Clamp(23f * scaleUniform / MathF.Max(font.LineSpacing, 1f), 0.35f, 1.4f);
                    Vector2 titleSize = font.MeasureString(title) * titleScale;
                    Vector2 titlePos = new(
                        MathF.Round(pPanel.X + (pPanel.Width - titleSize.X) * 0.5f),
                        MathF.Round(pPanel.Y + (headerH - titleSize.Y) * 0.5f));
                    sb.DrawString(font, title, titlePos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
                    sb.DrawString(font, title, titlePos, MobileHudTheme.GoldText, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
                }

                sb.End();

                // Clipped scrollable rows
                Rectangle vpBounds = gd.Viewport.Bounds;
                Rectangle clippedScissor = Rectangle.Intersect(pList, vpBounds);
                if (clippedScissor.Width > 0 && clippedScissor.Height > 0)
                {
                    gd.ScissorRectangle = clippedScissor;
                    sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, ScissorRasterizer, null, Matrix.Identity);

                    int borderThick = Math.Max(1, (int)MathF.Round(scaleUniform));
                    int step = rowH + rowGap;
                    int firstIdx = Math.Max(0, (int)MathF.Floor(pScrollY / Math.Max(1, step)));
                    int lastIdx = Math.Min(_rows.Count - 1, firstIdx + (int)MathF.Ceiling(pList.Height / (float)Math.Max(1, step)) + 1);

                    float nameScale = font != null ? Math.Clamp(29f * scaleUniform / MathF.Max(font.LineSpacing, 1f), 0.38f, 1.6f) : 1f;
                    float subScale = font != null ? Math.Clamp(22f * scaleUniform / MathF.Max(font.LineSpacing, 1f), 0.30f, 1.3f) : 1f;

                    bool showScrollBar = _maxScrollY > 1f;
                    int rowW = showScrollBar ? Math.Max(10, pList.Width - Math.Max(5, (int)MathF.Round(7f * sx))) : pList.Width;

                    for (int i = firstIdx; i <= lastIdx; i++)
                    {
                        var row = _rows[i];
                        int ry = pList.Y + (int)MathF.Round(i * step - pScrollY);
                        var rowRect = new Rectangle(pList.X, ry, rowW, rowH);

                        Color bg = i == _pressedRowIndex
                            ? RowBgPressed
                            : (row.CanMove ? RowBg : RowBgDisabled);

                        if (_rowFillTex != null && !_rowFillTex.IsDisposed)
                            sb.Draw(_rowFillTex, rowRect, bg);
                        else
                            sb.Draw(pixel, rowRect, bg);
                        UiDrawHelper.DrawBorder(sb, rowRect, RowBorder, borderThick);

                        if (font != null)
                        {
                            string mapName = row.Info.DisplayName;
                            Vector2 nameSize = font.MeasureString(mapName) * nameScale;
                            Vector2 subSize = font.MeasureString(row.Subtitle) * subScale;
                            float lineGap = MathF.Max(1f, 3f * sy);
                            float totalTextH = nameSize.Y + lineGap + subSize.Y;
                            float startY = ry + (rowH - totalTextH) * 0.5f;

                            Color nameCol = row.CanMove ? RowNameEnabled : RowNameDisabled;
                            Color subCol = row.CanMove ? RowSubEnabled : RowSubDisabled;

                            Vector2 namePos = new(MathF.Round(rowRect.X + (rowRect.Width - nameSize.X) * 0.5f), MathF.Round(startY));
                            Vector2 subPos = new(MathF.Round(rowRect.X + (rowRect.Width - subSize.X) * 0.5f), MathF.Round(startY + nameSize.Y + lineGap));

                            // Bold map name (subtle 0.6px horizontal thicken + shadow)
                            sb.DrawString(font, mapName, namePos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, nameScale, SpriteEffects.None, 0f);
                            sb.DrawString(font, mapName, namePos, nameCol, 0f, Vector2.Zero, nameScale, SpriteEffects.None, 0f);
                            sb.DrawString(font, mapName, namePos + new Vector2(0.6f, 0f), nameCol, 0f, Vector2.Zero, nameScale, SpriteEffects.None, 0f);

                            sb.DrawString(font, row.Subtitle, subPos + Vector2.One, Color.Black * 0.8f, 0f, Vector2.Zero, subScale, SpriteEffects.None, 0f);
                            sb.DrawString(font, row.Subtitle, subPos, subCol, 0f, Vector2.Zero, subScale, SpriteEffects.None, 0f);
                        }
                    }

                    // Slim scrollbar indicator on the right when scrollable
                    if (showScrollBar)
                    {
                        int trackW = Math.Max(3, (int)MathF.Round(4f * sx));
                        int trackX = pList.Right - trackW;
                        var trackRect = new Rectangle(trackX, pList.Y, trackW, pList.Height);
                        sb.Draw(pixel, trackRect, ScrollTrackColor);

                        float totalContentH = _rows.Count * step;
                        float viewFrac = Math.Clamp(pList.Height / MathF.Max(totalContentH, 1f), 0.12f, 1f);
                        int thumbH = Math.Max(18, (int)MathF.Round(pList.Height * viewFrac));
                        float scrollFrac = _maxScrollY > 0.01f ? Math.Clamp(_scrollY / _maxScrollY, 0f, 1f) : 0f;
                        int thumbY = pList.Y + (int)MathF.Round((pList.Height - thumbH) * scrollFrac);
                        sb.Draw(pixel, new Rectangle(trackX, thumbY, trackW, thumbH), ScrollThumbColor);
                    }

                    sb.End();
                }
            }
            finally
            {
                gd.ScissorRectangle = prevScissor;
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

        private void EnsureTextures(GraphicsDevice gd)
        {
            if (ReferenceEquals(_texDevice, gd) &&
                _panelFillTex != null && !_panelFillTex.IsDisposed &&
                _rowFillTex != null && !_rowFillTex.IsDisposed)
            {
                return;
            }

            _panelFillTex?.Dispose();
            _rowFillTex?.Dispose();
            _texDevice = gd;
            _panelFillTex = MobileHudTheme.CreateRoundedRectTexture(gd, 128, 128, 24f);
            _rowFillTex = MobileHudTheme.CreateRoundedRectTexture(gd, 128, 128, 21f);
        }

        public override void Dispose()
        {
            _panelFillTex?.Dispose();
            _panelFillTex = null;
            _rowFillTex?.Dispose();
            _rowFillTex = null;
            _texDevice = null;
            base.Dispose();
        }
    }
}
