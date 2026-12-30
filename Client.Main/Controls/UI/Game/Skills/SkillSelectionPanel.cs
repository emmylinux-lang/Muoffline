#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using Client.Data.BMD;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Mobile;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Game.Skills
{
    /// <summary>
    /// Mobile-friendly, touch-scrollable "Choose skill — slot N" modal dialog matching the MU mobile reference.
    /// - Strictly filters skills via <see cref="SkillEligibilityService.GetEligibleSkillsForPicker"/>
    ///   (only learned skills permitted for the current CharacterClassNumber ID with static requirements met).
    /// - Displays authentic MU Online skill icons from Data/Interface atlases via <see cref="SkillIconAtlas"/>
    ///   preserving exact native aspect ratio (never uses fake procedural icons).
    /// - Supports slot tab switching (Ô 1–4), instant assignment on tap, "Xóa ô" clear button,
    ///   and smooth touch-drag / wheel scrolling for iPhone.
    /// </summary>
    public sealed class SkillSelectionPanel : UIControl
    {
        public Func<ushort, string> HotbarKeyOf { get; set; }
        public string TargetSlotLabel { get; set; }
        private const int ASSIGN_SLOT_COUNT = 4;
        private const float DragThresholdPx = 10f;

        private readonly List<SkillEntryState> _eligibleSkills = new();
        private readonly List<SkillEligibilityResult> _runtimeStatuses = new();
        private readonly string[] _assignSlotLabels = new string[ASSIGN_SLOT_COUNT];
        private readonly ushort[] _assignedSlotSkillIds = new ushort[ASSIGN_SLOT_COUNT];

        private CharacterState? _characterState;
        private bool _slotSelectorEnabled;
        private int _activeAssignSlotIndex;
        private string _pageLabel = string.Empty;
        private bool _isInSafeZone;
        private bool _hasParty;
        private ushort? _selectedSkillId;

        // Touch & mouse scroll state (native back-buffer pixels for crisp iOS Retina rendering)
        private float _scrollOffset;
        private float _maxScroll;
        private bool _prevMouseLeft;
        private int _prevScrollWheel;
        private int? _activeTouchId;
        private Vector2 _pressStartPos;
        private float _pressStartScroll;
        private bool _isDragging;

        // Cached layout rectangles in native back-buffer pixels
        private Rectangle _winRect;
        private Rectangle _closeRect;
        private readonly Rectangle[] _slotTabRects = new Rectangle[ASSIGN_SLOT_COUNT];
        private Rectangle _listClipRect;
        private readonly List<Rectangle> _rowRects = new();
        private Rectangle _clearBtnRect;
        private Rectangle _scrollbarTrackRect;
        private Rectangle _scrollbarThumbRect;

        private GraphicsDevice? _texDevice;
        private Texture2D? _windowGradTex;

        public event Action<SkillEntryState>? SkillSelected;
        public event Action<int, SkillEntryState>? SkillAssignedToSlot;
        public event Action<int>? SkillCleared;
        public event Action<int>? TargetSlotChanged;
        public event Action? Closed;

        public int ActiveAssignSlotIndex => _activeAssignSlotIndex;

        public SkillSelectionPanel()
        {
            Interactive = true;
            Visible = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
        }

        public void Open(CharacterState characterState)
        {
            _slotSelectorEnabled = false;
            _activeAssignSlotIndex = 0;
            _pageLabel = string.Empty;
            OpenInternal(characterState);
        }

        public void OpenForSlotAssignment(
            CharacterState characterState,
            int activeSlotIndex,
            string?[] slotLabels,
            string? pageLabel = null,
            ushort[]? assignedSkillIds = null,
            bool isInSafeZone = false,
            bool hasParty = false)
        {
            _slotSelectorEnabled = true;
            _activeAssignSlotIndex = Math.Clamp(activeSlotIndex, 0, ASSIGN_SLOT_COUNT - 1);
            _pageLabel = string.IsNullOrWhiteSpace(pageLabel) ? string.Empty : pageLabel.Trim();
            _isInSafeZone = isInSafeZone;
            _hasParty = hasParty;
            UpdateAssignedSlotLabels(slotLabels, assignedSkillIds);
            OpenInternal(characterState);
        }

        public void UpdateAssignedSlotLabels(string?[]? slotLabels, ushort[]? assignedSkillIds = null)
        {
            for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
            {
                string? label = slotLabels != null && i < slotLabels.Length ? slotLabels[i] : null;
                _assignSlotLabels[i] = string.IsNullOrWhiteSpace(label) ? "Trống" : label.Trim();
                _assignedSlotSkillIds[i] = assignedSkillIds != null && i < assignedSkillIds.Length ? assignedSkillIds[i] : (ushort)0;
            }
        }

        private void OpenInternal(CharacterState? characterState)
        {
            if (characterState == null)
                return;

            _characterState = characterState;
            _scrollOffset = 0f;
            _isDragging = false;
            _activeTouchId = null;
            _prevScrollWheel = Mouse.GetState().ScrollWheelValue;
            _prevMouseLeft = Mouse.GetState().LeftButton == ButtonState.Pressed;

            SkillIconAtlas.PreloadAtlases();
            RefreshEligibleList();

            Visible = true;
            BringToFront();
            if (Scene != null)
            {
                Scene.FocusControl = this;
                Scene.SetMouseInputConsumed();
            }
        }

        public void RefreshEligibleList()
        {
            _eligibleSkills.Clear();
            _runtimeStatuses.Clear();

            if (_characterState == null)
                return;

            var eligible = SkillEligibilityService.GetEligibleSkillsForPicker(_characterState);
            for (int i = 0; i < eligible.Count; i++)
            {
                var entry = eligible[i];
                _eligibleSkills.Add(entry);

                var status = SkillEligibilityService.CanUseSkillNow(
                    _characterState,
                    entry.SkillId,
                    isInSafeZone: _isInSafeZone,
                    isHeroDead: false,
                    isOnCooldown: false,
                    hasParty: _hasParty,
                    checkResources: true);
                _runtimeStatuses.Add(status);
            }
        }

        public void HighlightSkill(ushort skillId)
        {
            _selectedSkillId = skillId;
        }

        public void Close()
        {
            if (!Visible)
                return;

            _slotSelectorEnabled = false;
            _activeTouchId = null;
            _isDragging = false;
            Visible = false;
            MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
            if (Scene != null && Scene.FocusControl == this)
            {
                Scene.FocusControl = null;
            }
            Closed?.Invoke();
        }

        private void ComputeLayout(Point actualSize)
        {
            float sRef = MathF.Max(0.45f, actualSize.Y / MobileHudMetrics.HudReferenceHeight);
            int pad = Math.Max(10, (int)MathF.Round(18f * sRef));
            int gap = Math.Max(6, (int)MathF.Round(10f * sRef));

            int maxWinW = Math.Max(300, actualSize.X - pad * 4);
            int maxWinH = Math.Max(220, actualSize.Y - pad * 4);

            // Compact centered modal matching IMG_0166 reference proportions, guaranteed never to overflow iPhone screen.
            int winW = Math.Clamp((int)MathF.Round(760f * sRef), 320, maxWinW);
            int headerH = Math.Max(40, (int)MathF.Round(66f * sRef));
            int tabBarH = _slotSelectorEnabled ? Math.Max(32, (int)MathF.Round(48f * sRef)) : 0;
            int footerH = _slotSelectorEnabled ? Math.Max(44, (int)MathF.Round(72f * sRef)) : Math.Max(10, pad);
            int rowH = Math.Max(54, (int)MathF.Round(96f * sRef));

            int desiredListH = _eligibleSkills.Count == 0
                ? rowH
                : Math.Min(Math.Max(rowH, _eligibleSkills.Count * (rowH + gap) - gap), (int)MathF.Round(rowH * 4.15f + gap * 3));
            int winH = Math.Clamp(headerH + tabBarH + (tabBarH > 0 ? gap : 0) + desiredListH + footerH + pad * 2, 220, maxWinH);

            _winRect = new Rectangle(
                (actualSize.X - winW) / 2,
                (actualSize.Y - winH) / 2,
                winW,
                winH);

            int closeSz = Math.Max(28, (int)MathF.Round(44f * sRef));
            _closeRect = new Rectangle(
                _winRect.Right - pad - closeSz,
                _winRect.Y + (headerH - closeSz) / 2,
                closeSz,
                closeSz);

            int cursorY = _winRect.Y + headerH;
            if (_slotSelectorEnabled)
            {
                int availW = _winRect.Width - pad * 2 - gap * (ASSIGN_SLOT_COUNT - 1);
                int tabW = Math.Max(48, availW / ASSIGN_SLOT_COUNT);
                for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
                {
                    _slotTabRects[i] = new Rectangle(
                        _winRect.X + pad + i * (tabW + gap),
                        cursorY,
                        tabW,
                        tabBarH);
                }
                cursorY += tabBarH + gap;
            }
            else
            {
                for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
                    _slotTabRects[i] = Rectangle.Empty;
            }

            if (_slotSelectorEnabled)
            {
                int clearH = Math.Max(36, (int)MathF.Round(56f * sRef));
                _clearBtnRect = new Rectangle(
                    _winRect.X + pad,
                    _winRect.Bottom - pad - clearH,
                    _winRect.Width - pad * 2,
                    clearH);
            }
            else
            {
                _clearBtnRect = Rectangle.Empty;
            }

            int listBottom = _slotSelectorEnabled ? _clearBtnRect.Y - gap : _winRect.Bottom - pad;
            int listH = Math.Max(rowH, listBottom - cursorY);
            _listClipRect = new Rectangle(
                _winRect.X + pad,
                cursorY,
                _winRect.Width - pad * 2,
                listH);

            // Row layout & scrollbar
            int contentH = _eligibleSkills.Count == 0
                ? 0
                : _eligibleSkills.Count * rowH + Math.Max(0, _eligibleSkills.Count - 1) * gap;
            _maxScroll = MathF.Max(0f, contentH - _listClipRect.Height);
            _scrollOffset = Math.Clamp(_scrollOffset, 0f, _maxScroll);

            int sbW = _maxScroll > 0.5f ? Math.Max(5, (int)MathF.Round(8f * sRef)) : 0;
            int rowW = _listClipRect.Width - (sbW > 0 ? sbW + Math.Max(4, gap / 2) : 0);

            _rowRects.Clear();
            int y = _listClipRect.Y - (int)MathF.Round(_scrollOffset);
            for (int i = 0; i < _eligibleSkills.Count; i++)
            {
                _rowRects.Add(new Rectangle(_listClipRect.X, y, rowW, rowH));
                y += rowH + gap;
            }

            if (sbW > 0)
            {
                _scrollbarTrackRect = new Rectangle(_listClipRect.Right - sbW, _listClipRect.Y, sbW, _listClipRect.Height);
                float ratio = Math.Clamp(_listClipRect.Height / MathF.Max(contentH, 1f), 0.14f, 1f);
                int thumbH = Math.Max(18, (int)MathF.Round(_scrollbarTrackRect.Height * ratio));
                float t = _maxScroll > 0.5f ? _scrollOffset / _maxScroll : 0f;
                int thumbY = _scrollbarTrackRect.Y + (int)MathF.Round((_scrollbarTrackRect.Height - thumbH) * t);
                _scrollbarThumbRect = new Rectangle(_scrollbarTrackRect.X, thumbY, sbW, thumbH);
            }
            else
            {
                _scrollbarTrackRect = Rectangle.Empty;
                _scrollbarThumbRect = Rectangle.Empty;
            }
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible)
                return;

            Scene?.SetMouseInputConsumed();

            var gd = GraphicsManager.Instance?.GraphicsDevice;
            if (gd != null && !gd.IsDisposed)
            {
                ComputeLayout(new Point(gd.PresentationParameters.BackBufferWidth, gd.PresentationParameters.BackBufferHeight));
            }
            else
            {
                ComputeLayout(UiScaler.ActualSize);
            }

            HandleInput();

            MobileInputGuard.ConsumeFrame(Scene);
        }

        private void HandleInput()
        {
            var touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            var mouse = Mouse.GetState();

            if (touches.Count > 0)
            {
                for (int t = 0; t < touches.Count; t++)
                {
                    var touch = touches[t];
                    if (touch.State == TouchLocationState.Pressed && _activeTouchId == null)
                    {
                        _activeTouchId = touch.Id;
                        _pressStartPos = touch.Position;
                        _pressStartScroll = _scrollOffset;
                        _isDragging = false;
                    }
                    else if (_activeTouchId == touch.Id)
                    {
                        if (touch.State == TouchLocationState.Moved)
                        {
                            float dy = touch.Position.Y - _pressStartPos.Y;
                            if (!_isDragging && MathF.Abs(dy) > DragThresholdPx && _listClipRect.Contains(ToPoint(_pressStartPos)))
                                _isDragging = true;

                            if (_isDragging)
                                _scrollOffset = Math.Clamp(_pressStartScroll - dy, 0f, _maxScroll);
                        }
                        else if (touch.State == TouchLocationState.Released || touch.State == TouchLocationState.Invalid)
                        {
                            if (!_isDragging)
                                HandleTap(ToPoint(touch.Position));
                            _activeTouchId = null;
                            _isDragging = false;
                        }
                    }
                }
                _prevMouseLeft = mouse.LeftButton == ButtonState.Pressed;
                _prevScrollWheel = mouse.ScrollWheelValue;
                return;
            }

            // Mouse wheel scrolling
            int wheelDelta = mouse.ScrollWheelValue - _prevScrollWheel;
            _prevScrollWheel = mouse.ScrollWheelValue;
            if (wheelDelta != 0 && _maxScroll > 0.5f && _winRect.Contains(mouse.Position))
            {
                _scrollOffset = Math.Clamp(_scrollOffset - wheelDelta * 0.45f, 0f, _maxScroll);
            }

            bool mouseLeft = mouse.LeftButton == ButtonState.Pressed;
            if (mouseLeft && !_prevMouseLeft)
            {
                _pressStartPos = mouse.Position.ToVector2();
                _pressStartScroll = _scrollOffset;
                _isDragging = false;
            }
            else if (mouseLeft && _prevMouseLeft)
            {
                float dy = mouse.Position.Y - _pressStartPos.Y;
                if (!_isDragging && MathF.Abs(dy) > DragThresholdPx && _listClipRect.Contains(ToPoint(_pressStartPos)))
                    _isDragging = true;

                if (_isDragging)
                    _scrollOffset = Math.Clamp(_pressStartScroll - dy, 0f, _maxScroll);
            }
            else if (!mouseLeft && _prevMouseLeft)
            {
                if (!_isDragging)
                    HandleTap(mouse.Position);
                _isDragging = false;
            }

            _prevMouseLeft = mouseLeft;
        }

        private static Point ToPoint(Vector2 v) => new((int)MathF.Round(v.X), (int)MathF.Round(v.Y));

        private void HandleTap(Point pt)
        {
            if (!_winRect.Contains(pt))
            {
                // Tap outside modal closes cleanly without altering assigned skills.
                Close();
                return;
            }

            if (_closeRect.Contains(pt))
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                Close();
                return;
            }

            if (_slotSelectorEnabled)
            {
                for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
                {
                    if (_slotTabRects[i].Contains(pt))
                    {
                        _activeAssignSlotIndex = i;
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        TargetSlotChanged?.Invoke(i);
                        return;
                    }
                }

                if (_clearBtnRect.Contains(pt))
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    SkillCleared?.Invoke(_activeAssignSlotIndex);
                    Close();
                    return;
                }
            }

            if (!_listClipRect.Contains(pt))
                return;

            for (int i = 0; i < _rowRects.Count && i < _eligibleSkills.Count; i++)
            {
                if (!_rowRects[i].Contains(pt))
                    continue;

                var entry = _eligibleSkills[i];
                // Re-validate immediately before assigning to guarantee invalid skills can never slip through.
                if (_characterState == null || SkillEligibilityService.CheckAssignable(_characterState, entry.SkillId) != SkillEligibilityResult.Ok)
                {
                    RefreshEligibleList();
                    return;
                }

                _selectedSkillId = entry.SkillId;
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");

                if (_slotSelectorEnabled)
                {
                    SkillAssignedToSlot?.Invoke(_activeAssignSlotIndex, entry);
                    Close();
                    return;
                }

                SkillSelected?.Invoke(entry);
                Close();
                return;
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            var gm = GraphicsManager.Instance;
            var sb = gm?.Sprite;
            var pixel = gm?.Pixel;
            var gd = gm?.GraphicsDevice;
            var font = gm?.Font;
            if (sb == null || pixel == null || gd == null || gd.IsDisposed)
                return;

            EnsureTextures(gd);
            Point actualSize = new(gd.PresentationParameters.BackBufferWidth, gd.PresentationParameters.BackBufferHeight);
            ComputeLayout(actualSize);
            float sRef = MathF.Max(0.45f, actualSize.Y / MobileHudMetrics.HudReferenceHeight);

            using var scope = new SpriteBatchScope(
                sb,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                effect: null,
                transform: Matrix.Identity);

            // Full-screen translucent dim backdrop
            sb.Draw(pixel, new Rectangle(0, 0, actualSize.X, actualSize.Y), MobileHudTheme.WindowBackdropDim * Alpha);

            int winR = Math.Clamp((int)MathF.Round(10f * sRef), 4, 14);
            int cardR = Math.Clamp((int)MathF.Round(6f * sRef), 3, 10);

            var shadow = new Rectangle(_winRect.X + 2, _winRect.Y + 4, _winRect.Width, _winRect.Height);
            MobileHudTheme.DrawRoundedRect(sb, gd, pixel, shadow, winR, MobileHudTheme.PanelShadow * Alpha);
            MobileHudTheme.DrawRoundedVerticalGradient(
                sb, gd, pixel, _winRect, winR, _windowGradTex,
                MobileHudTheme.WindowBgTop, MobileHudTheme.WindowBgBottom, Alpha);
            MobileHudTheme.DrawRoundedRectBorder(
                sb, gd, pixel, _winRect, winR, Math.Max(1, (int)MathF.Round(2f * sRef)),
                MobileHudTheme.GoldDim * Alpha);

            // Header title: "Chọn kỹ năng — Ô [N]"
            if (font != null)
            {
                string title = _slotSelectorEnabled
                    ? (string.IsNullOrEmpty(_pageLabel)
                        ? $"Chọn kỹ năng — Ô {_activeAssignSlotIndex + 1}"
                        : $"{_pageLabel} · Chọn kỹ năng — Ô {_activeAssignSlotIndex + 1}")
                    : $"Chọn kỹ năng ({_eligibleSkills.Count})";

                var titleBounds = new Rectangle(
                    _winRect.X + 18,
                    _winRect.Y,
                    Math.Max(60, _closeRect.X - _winRect.X - 24),
                    Math.Max(36, (int)MathF.Round(66f * sRef)));
                DrawFittedTextLeft(sb, font, title, titleBounds, MobileHudTheme.WindowTabActiveText * Alpha, 0.78f * sRef, 1.0f);
            }

            // Close button "X"
            MobileHudTheme.DrawRoundedPanel(
                sb, gd, pixel, _closeRect, cardR, 1,
                MobileHudTheme.WindowCloseBg * Alpha,
                MobileHudTheme.WindowCloseBorder * Alpha);
            if (font != null)
            {
                DrawCenteredText(sb, font, "X", _closeRect, MobileHudTheme.WhiteSoft * Alpha, 0.65f * sRef, 0.9f);
            }

            // Slot selector bar (Ô 1–4)
            if (_slotSelectorEnabled)
            {
                for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
                {
                    bool active = i == _activeAssignSlotIndex;
                    MobileHudTheme.DrawRoundedPanel(
                        sb, gd, pixel, _slotTabRects[i], cardR, 1,
                        (active ? MobileHudTheme.WindowTabActiveBg : MobileHudTheme.WindowTabInactiveBg) * Alpha,
                        (active ? MobileHudTheme.WindowTabActiveText : MobileHudTheme.WindowTabInactiveBorder) * Alpha);
                    if (font != null)
                    {
                        string lbl = $"Ô {i + 1}: {_assignSlotLabels[i]}";
                        DrawCenteredText(
                            sb, font, lbl, _slotTabRects[i],
                            (active ? MobileHudTheme.WindowTabActiveText : MobileHudTheme.WhiteSoft) * Alpha,
                            0.50f * sRef, 0.75f);
                    }
                }
            }

            // Scrollable skill list (clipped cleanly to _listClipRect)
            sb.End();
            var prevScissor = gd.ScissorRectangle;
            var prevRaster = gd.RasterizerState;
            var scissorRaster = new RasterizerState { CullMode = CullMode.None, ScissorTestEnable = true };
            var clipped = Rectangle.Intersect(_listClipRect, gd.Viewport.Bounds);
            gd.ScissorRectangle = clipped;

            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, scissorRaster, null, Matrix.Identity);

            if (_eligibleSkills.Count == 0 && font != null)
            {
                string className = _characterState != null ? CharacterClassDatabase.GetClassName(_characterState.Class) : "";
                string emptyMsg = string.IsNullOrEmpty(className)
                    ? "Không có kỹ năng hợp lệ nào để gán."
                    : $"Không có kỹ năng hợp lệ nào cho {className}.";
                DrawCenteredText(sb, font, emptyMsg, _listClipRect, MobileHudTheme.MutedGray * Alpha, 0.56f * sRef, 0.8f);
            }
            else
            {
                for (int i = 0; i < _eligibleSkills.Count && i < _rowRects.Count; i++)
                {
                    var rowRect = _rowRects[i];
                    if (rowRect.Bottom < _listClipRect.Y || rowRect.Top > _listClipRect.Bottom)
                        continue;

                    DrawSkillRow(sb, gd, pixel, font, rowRect, _eligibleSkills[i], _runtimeStatuses[i], cardR, sRef);
                }
            }

            sb.End();
            gd.ScissorRectangle = prevScissor;
            gd.RasterizerState = prevRaster;
            scissorRaster.Dispose();

            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, Matrix.Identity);

            // Scrollbar
            if (_scrollbarTrackRect.Width > 0)
            {
                MobileHudTheme.DrawRoundedRect(sb, gd, pixel, _scrollbarTrackRect, 3, new Color(255, 255, 255, 28) * Alpha);
                MobileHudTheme.DrawRoundedRect(sb, gd, pixel, _scrollbarThumbRect, 3, MobileHudTheme.GoldDim * Alpha);
            }

            // "Xóa ô" clear button (matches IMG_0166 bottom golden-brown bar)
            if (_slotSelectorEnabled)
            {
                Color clearBg = new Color(112, 88, 38, 240);
                Color clearBorder = MobileHudTheme.GoldDim;
                MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, _clearBtnRect, cardR, 1, clearBg * Alpha, clearBorder * Alpha);
                if (font != null)
                {
                    DrawCenteredText(sb, font, "Xóa ô", _clearBtnRect, MobileHudTheme.WhiteSoft * Alpha, 0.68f * sRef, 0.92f);
                }
            }
        }

        private void DrawSkillRow(
            SpriteBatch sb,
            GraphicsDevice gd,
            Texture2D pixel,
            SpriteFont? font,
            Rectangle rowRect,
            SkillEntryState entry,
            SkillEligibilityResult runtimeStatus,
            int cardR,
            float sRef)
        {
            var def = SkillDatabase.GetSkillDefinition(entry.SkillId);
            bool isUsableNow = runtimeStatus == SkillEligibilityResult.Ok;
            bool isSelected = _selectedSkillId.HasValue && _selectedSkillId.Value == entry.SkillId;
            int assignedSlotIdx = FindAssignedSlotIndex(entry.SkillId);

            Color bg = isSelected
                ? new Color(56, 48, 32, 238)
                : MobileHudTheme.WindowPanelBg;
            Color border = isSelected
                ? MobileHudTheme.WindowTabActiveText
                : (assignedSlotIdx >= 0 ? MobileHudTheme.GoldDim : MobileHudTheme.WindowPanelBorder);

            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, rowRect, cardR, 1, bg * Alpha, border * Alpha);

            // Skill icon frame (circular-friendly rounded box, authentic 20:28 aspect fit!)
            int pad = Math.Max(6, (int)MathF.Round(10f * sRef));
            int iconBoxSz = Math.Max(32, rowRect.Height - pad * 2);
            var iconBox = new Rectangle(rowRect.X + pad, rowRect.Y + (rowRect.Height - iconBoxSz) / 2, iconBoxSz, iconBoxSz);
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, iconBox, cardR, 1, MobileHudTheme.WindowSlotEmptyBg * Alpha, MobileHudTheme.WindowPanelBorder * Alpha);

            if (SkillIconAtlas.TryGetSkillIcon(
                    gd,
                    entry.SkillId,
                    def?.MagicIcon ?? 0,
                    def?.SkillUseType ?? 0,
                    isUsableNow,
                    out var sprite,
                    out _))
            {
                var fit = SkillIconAtlas.ComputeAspectFitRect(iconBox, sprite.SourceRect.Width, sprite.SourceRect.Height, 0.88f);
                Color tint = isUsableNow ? Color.White * Alpha : new Color(160, 160, 170) * Alpha;
                sb.Draw(sprite.Texture, fit, sprite.SourceRect, tint);
            }
            else if (font != null)
            {
                // Honest missing-atlas indicator (never draws fake icon).
                DrawCenteredText(sb, font, $"#{entry.SkillId}", iconBox, MobileHudTheme.MutedGray * Alpha, 0.42f * sRef, 0.65f);
            }

            if (font == null)
                return;

            // Badge width reserved on right if already assigned to another slot
            int badgeW = assignedSlotIdx >= 0 ? Math.Max(54, (int)MathF.Round(98f * sRef)) : 0;
            int textX = iconBox.Right + Math.Max(8, (int)MathF.Round(14f * sRef));
            int textW = Math.Max(60, rowRect.Right - textX - pad - badgeW - (badgeW > 0 ? 6 : 0));

            string name = $"{SkillDatabase.GetSkillName(entry.SkillId)} (Lv.{entry.SkillLevel})";
            var nameRect = new Rectangle(textX, rowRect.Y + pad / 2, textW, (int)(rowRect.Height * 0.46f));
            DrawFittedTextLeft(
                sb, font, name, nameRect,
                (isUsableNow ? MobileHudTheme.WhiteSoft : MobileHudTheme.MutedGray) * Alpha,
                0.62f * sRef, 0.86f);

            string statsLine = BuildStatsSummary(entry.SkillId, def, runtimeStatus);
            var statsRect = new Rectangle(textX, rowRect.Y + (int)(rowRect.Height * 0.46f), textW, (int)(rowRect.Height * 0.48f));
            Color statsColor = isUsableNow ? MobileHudTheme.MutedGray : MobileHudTheme.StatusWarn;
            DrawFittedTextLeft(sb, font, statsLine, statsRect, statsColor * Alpha, 0.46f * sRef, 0.70f);

            if (assignedSlotIdx >= 0)
            {
                int badgeH = Math.Max(22, (int)MathF.Round(30f * sRef));
                var badgeRect = new Rectangle(
                    rowRect.Right - pad - badgeW,
                    rowRect.Y + (rowRect.Height - badgeH) / 2,
                    badgeW,
                    badgeH);
                MobileHudTheme.DrawRoundedPanel(
                    sb, gd, pixel, badgeRect, 4, 1,
                    new Color(62, 50, 26, 225) * Alpha,
                    MobileHudTheme.GoldDim * Alpha);
                DrawCenteredText(sb, font, $"Ô {assignedSlotIdx + 1}", badgeRect, MobileHudTheme.GoldText * Alpha, 0.46f * sRef, 0.68f);
            }
        }

        private int FindAssignedSlotIndex(ushort skillId)
        {
            if (!_slotSelectorEnabled || skillId == 0)
                return -1;

            for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
            {
                if (_assignedSlotSkillIds[i] == skillId)
                    return i;
            }
            return -1;
        }

        private static string BuildStatsSummary(ushort skillId, SkillBMD? def, SkillEligibilityResult runtimeStatus)
        {
            var sb = new StringBuilder(96);
            if (def != null)
            {
                if (def.Damage > 0)
                    sb.Append($"ST: {def.Damage}");
                if (def.Distance > 0)
                {
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append($"Tầm: {def.Distance}");
                }
                if (def.ManaCost > 0)
                {
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append($"MP: {def.ManaCost}");
                }
                if (def.AbilityGaugeCost > 0)
                {
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append($"AG: {def.AbilityGaugeCost}");
                }
                if (def.Delay > 0)
                {
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append($"CD: {def.Delay / 1000f:F1}s");
                }
            }
            else
            {
                sb.Append($"ID: {skillId}");
            }

            if (runtimeStatus != SkillEligibilityResult.Ok && runtimeStatus != SkillEligibilityResult.InSafeZone)
            {
                string reason = SkillEligibilityService.FormatFailureMessage(runtimeStatus, skillId);
                if (!string.IsNullOrEmpty(reason))
                {
                    if (sb.Length > 0) sb.Append(" — ");
                    sb.Append(reason);
                }
            }

            return sb.ToString();
        }

        private static void DrawFittedTextLeft(SpriteBatch sb, SpriteFont font, string text, Rectangle bounds, Color color, float preferredScale, float maxScale)
        {
            if (string.IsNullOrEmpty(text))
                return;

            Vector2 raw = font.MeasureString(text);
            float scale = MathF.Min(preferredScale, MathF.Min(maxScale, (bounds.Width - 2f) / MathF.Max(raw.X, 1f)));
            scale = MathF.Min(scale, (bounds.Height - 2f) / MathF.Max(raw.Y, 1f));
            scale = MathF.Max(0.24f, scale);
            Vector2 pos = new(
                MathF.Round(bounds.X),
                MathF.Round(bounds.Y + (bounds.Height - raw.Y * scale) * 0.5f));
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawCenteredText(SpriteBatch sb, SpriteFont font, string text, Rectangle bounds, Color color, float preferredScale, float maxScale)
        {
            if (string.IsNullOrEmpty(text))
                return;

            Vector2 raw = font.MeasureString(text);
            float scale = MathF.Min(preferredScale, MathF.Min(maxScale, (bounds.Width - 6f) / MathF.Max(raw.X, 1f)));
            scale = MathF.Min(scale, (bounds.Height - 4f) / MathF.Max(raw.Y, 1f));
            scale = MathF.Max(0.24f, scale);
            Vector2 pos = new(
                MathF.Round(bounds.X + (bounds.Width - raw.X * scale) * 0.5f),
                MathF.Round(bounds.Y + (bounds.Height - raw.Y * scale) * 0.5f));
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void EnsureTextures(GraphicsDevice gd)
        {
            if (ReferenceEquals(_texDevice, gd) && _windowGradTex != null && !_windowGradTex.IsDisposed)
                return;

            DisposeTextures();
            _texDevice = gd;
            _windowGradTex = MobileHudTheme.CreateVerticalGradientTexture(gd, 64, MobileHudTheme.WindowBgTop, MobileHudTheme.WindowBgBottom);
        }

        private void DisposeTextures()
        {
            _windowGradTex?.Dispose();
            _windowGradTex = null;
            _texDevice = null;
        }

        public override void Dispose()
        {
            DisposeTextures();
            base.Dispose();
        }
    }
}
