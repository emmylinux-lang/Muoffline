#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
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

namespace Client.Main.Controls.UI.Game.Skills
{
    /// <summary>
    /// Popup panel displaying all available skills in a clean spaced grid with icons and a right-hand detail pane.
    /// Styled with MobileHudTheme dark rounded panels (no bright gold border), fully localized in Vietnamese.
    /// Selecting a skill assigns it to the active slot and closes the panel immediately.
    /// </summary>
    public class SkillSelectionPanel : UIControl
    {
        private const int MAX_COLUMNS = 5;
        private const int MIN_COLUMNS = 3;
        private const int PADDING = 12;
        private const int HEADER_HEIGHT = 46;
        private const int SLOT_BAR_HEIGHT = 38;
        private const int DETAIL_WIDTH = 260;
        private const int DETAIL_PADDING = 14;
        private const int ASSIGN_SLOT_COUNT = 4;

        private readonly List<SkillSlotControl> _skillSlots = new();
        private readonly LabelControl[] _assignSlotButtons = new LabelControl[ASSIGN_SLOT_COUNT];
        private readonly string[] _assignSlotLabels = new string[ASSIGN_SLOT_COUNT];
        private readonly LabelControl _titleLabel;
        private readonly LabelControl _closeButton;
        private readonly UIControl _detailPanel;
        private readonly LabelControl _detailNameLabel;
        private readonly LabelControl _detailTypeLabel;
        private readonly LabelControl _detailStatsLabel;
        private ushort? _selectedSkillId;
        private bool _slotSelectorEnabled;
        private int _activeAssignSlotIndex;
        private string _slotBarTitlePrefix = string.Empty;

        private GraphicsDevice? _texDevice;
        private Texture2D? _windowGradTex;
        private Texture2D? _windowFillTex;
        private Texture2D? _windowBorderTex;
        private Texture2D? _panelFillTex;
        private Texture2D? _panelBorderTex;
        private Texture2D? _btnFillTex;
        private Texture2D? _btnBorderTex;

        private sealed class PanelControl : UIControl { }

        public event Action<SkillEntryState>? SkillSelected;
        public event Action<int, SkillEntryState>? SkillAssignedToSlot;
        public event Action<int>? TargetSlotChanged;
        public event Action? Closed;

        public SkillSelectionPanel()
        {
            Interactive = true;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;
            Visible = false;
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;

            _titleLabel = new LabelControl
            {
                Text = "Chọn kỹ năng",
                TextColor = MobileHudTheme.WindowTabActiveText,
                FontSize = 16f,
                X = PADDING,
                Y = 10,
                ViewSize = new Point(360, 28),
                Interactive = false
            };
            Controls.Add(_titleLabel);

            _closeButton = new LabelControl
            {
                Text = "X",
                TextColor = MobileHudTheme.WhiteSoft,
                BackgroundColor = MobileHudTheme.WindowCloseBg,
                BorderColor = MobileHudTheme.WindowCloseBorder,
                BorderThickness = 1,
                AutoViewSize = false,
                ControlSize = new Point(36, 32),
                ViewSize = new Point(36, 32),
                Interactive = true,
                TextAlign = HorizontalAlign.Center,
                FontSize = 14f,
                Y = 7
            };
            _closeButton.Click += (_, _) =>
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                Close();
            };
            Controls.Add(_closeButton);

            for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
            {
                int slotIndex = i;
                var slotBtn = new LabelControl
                {
                    Text = $"Ô {i + 1}",
                    TextColor = Color.White,
                    BackgroundColor = MobileHudTheme.WindowTabInactiveBg,
                    BorderColor = MobileHudTheme.WindowTabInactiveBorder,
                    BorderThickness = 1,
                    AutoViewSize = false,
                    ControlSize = new Point(110, SLOT_BAR_HEIGHT - 6),
                    ViewSize = new Point(110, SLOT_BAR_HEIGHT - 6),
                    Interactive = true,
                    TextAlign = HorizontalAlign.Center,
                    FontSize = 11f,
                    Visible = false
                };
                slotBtn.Click += (_, _) =>
                {
                    _activeAssignSlotIndex = slotIndex;
                    UpdateAssignSlotButtonsVisuals();
                    TargetSlotChanged?.Invoke(slotIndex);
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                };
                _assignSlotButtons[i] = slotBtn;
                Controls.Add(slotBtn);
            }

            _detailPanel = new PanelControl
            {
                AutoViewSize = false,
                ControlSize = new Point(DETAIL_WIDTH, 240),
                ViewSize = new Point(DETAIL_WIDTH, 240),
                BackgroundColor = MobileHudTheme.WindowPanelBg,
                BorderColor = MobileHudTheme.WindowPanelBorder,
                BorderThickness = 1,
                Interactive = false
            };
            Controls.Add(_detailPanel);

            _detailNameLabel = new LabelControl
            {
                Text = "Thông tin kỹ năng",
                TextColor = MobileHudTheme.WindowNameText,
                FontSize = 15f,
                X = DETAIL_PADDING,
                Y = DETAIL_PADDING,
                ViewSize = new Point(DETAIL_WIDTH - DETAIL_PADDING * 2, 26),
                Interactive = false
            };
            _detailPanel.Controls.Add(_detailNameLabel);

            _detailTypeLabel = new LabelControl
            {
                Text = string.Empty,
                TextColor = MobileHudTheme.WindowTabActiveText,
                FontSize = 12f,
                X = DETAIL_PADDING,
                Y = DETAIL_PADDING + 28,
                ViewSize = new Point(DETAIL_WIDTH - DETAIL_PADDING * 2, 22),
                Interactive = false
            };
            _detailPanel.Controls.Add(_detailTypeLabel);

            _detailStatsLabel = new LabelControl
            {
                Text = "Chạm một kỹ năng để xem và chọn.",
                TextColor = MobileHudTheme.MutedGray,
                X = DETAIL_PADDING,
                Y = DETAIL_PADDING + 54,
                ViewSize = new Point(DETAIL_WIDTH - DETAIL_PADDING * 2, 160),
                Scale = 0.85f,
                Interactive = false
            };
            _detailPanel.Controls.Add(_detailStatsLabel);
        }

        public void Open(CharacterState characterState)
        {
            _slotSelectorEnabled = false;
            OpenInternal(characterState);
        }

        public void OpenForSlotAssignment(CharacterState characterState, int activeSlotIndex, string?[] slotLabels, string? pageLabel = null)
        {
            _slotSelectorEnabled = true;
            _activeAssignSlotIndex = Math.Clamp(activeSlotIndex, 0, ASSIGN_SLOT_COUNT - 1);
            _slotBarTitlePrefix = string.IsNullOrWhiteSpace(pageLabel) ? string.Empty : $"{pageLabel} | ";
            UpdateAssignedSlotLabels(slotLabels);
            OpenInternal(characterState);
        }

        public void UpdateAssignedSlotLabels(string?[]? slotLabels)
        {
            for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
            {
                string? label = slotLabels != null && i < slotLabels.Length ? slotLabels[i] : null;
                _assignSlotLabels[i] = string.IsNullOrWhiteSpace(label) ? "Trống" : label.Trim();
            }

            UpdateAssignSlotButtonsVisuals();
        }

        private void OpenInternal(CharacterState characterState)
        {
            if (characterState == null)
                return;

            var skills = characterState
                .GetSkills()
                .OrderBy(s => SkillDatabase.GetSkillName(s.SkillId))
                .ThenBy(s => s.SkillId)
                .ToList();

            _titleLabel.Text = _slotSelectorEnabled
                ? $"{_slotBarTitlePrefix}Chọn kỹ năng ({skills.Count})"
                : $"Chọn kỹ năng ({skills.Count})";

            foreach (var slot in _skillSlots)
            {
                slot.HoverChanged -= OnSkillSlotHover;
                Controls.Remove(slot);
            }
            _skillSlots.Clear();

            // Choose column count so grid + detail panel always fits within virtual screen width cleanly
            int maxAllowedWidth = Math.Max(480, UiScaler.VirtualSize.X - 40);
            int columns = MAX_COLUMNS;
            while (columns > MIN_COLUMNS)
            {
                int candGridW = (columns * SkillSlotControl.SLOT_WIDTH) + ((columns + 1) * PADDING);
                if (candGridW + DETAIL_WIDTH + (PADDING * 3) <= maxAllowedWidth)
                    break;
                columns--;
            }

            int rows = Math.Max(1, (int)Math.Ceiling(skills.Count / (float)columns));
            int contentTop = HEADER_HEIGHT + (_slotSelectorEnabled ? SLOT_BAR_HEIGHT + 8 : 4);
            int gridWidth = (columns * SkillSlotControl.SLOT_WIDTH) + ((columns + 1) * PADDING);
            int gridHeight = Math.Max(
                SkillSlotControl.SLOT_HEIGHT + PADDING * 2,
                (rows * (SkillSlotControl.SLOT_HEIGHT + PADDING)) + PADDING);

            int totalWidth = gridWidth + DETAIL_WIDTH + (PADDING * 3);
            int totalHeight = contentTop + gridHeight + PADDING;

            ViewSize = new Point(totalWidth, totalHeight);
            ControlSize = ViewSize;

            _titleLabel.ViewSize = new Point(totalWidth - (PADDING * 2) - 48, 28);
            _titleLabel.X = PADDING + 4;
            _titleLabel.Y = 10;
            _closeButton.X = totalWidth - PADDING - _closeButton.ViewSize.X;
            _closeButton.Y = 7;
            _closeButton.BringToFront();

            if (_slotSelectorEnabled)
            {
                const int barGap = 8;
                int availW = totalWidth - PADDING * 2 - barGap * (ASSIGN_SLOT_COUNT - 1);
                int btnW = Math.Max(72, availW / ASSIGN_SLOT_COUNT);
                int btnH = SLOT_BAR_HEIGHT - 6;
                for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
                {
                    var btn = _assignSlotButtons[i];
                    btn.X = PADDING + i * (btnW + barGap);
                    btn.Y = HEADER_HEIGHT;
                    btn.ControlSize = new Point(btnW, btnH);
                    btn.ViewSize = btn.ControlSize;
                    btn.Visible = true;
                    btn.BringToFront();
                }
                UpdateAssignSlotButtonsVisuals();
            }
            else
            {
                for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
                {
                    _assignSlotButtons[i].Visible = false;
                }
            }

            for (int i = 0; i < skills.Count; i++)
            {
                int row = i / columns;
                int col = i % columns;

                var slot = new SkillSlotControl
                {
                    Skill = skills[i],
                    X = PADDING + PADDING + (col * (SkillSlotControl.SLOT_WIDTH + PADDING)),
                    Y = contentTop + PADDING + (row * (SkillSlotControl.SLOT_HEIGHT + PADDING)),
                    IsTooltipEnabled = false
                };

                slot.Click += (_, _) => OnSkillSlotClicked(slot);
                slot.HoverChanged += OnSkillSlotHover;
                slot.IsSelected = _selectedSkillId.HasValue && slot.Skill?.SkillId == _selectedSkillId.Value;
                _skillSlots.Add(slot);
                Controls.Add(slot);
            }

            int detailHeight = Math.Max(gridHeight, 210);
            _detailPanel.X = gridWidth + (PADDING * 2);
            _detailPanel.Y = contentTop;
            _detailPanel.ControlSize = new Point(DETAIL_WIDTH, detailHeight);
            _detailPanel.ViewSize = _detailPanel.ControlSize;

            int statsHeight = Math.Max(detailHeight - (DETAIL_PADDING + 58), 60);
            _detailStatsLabel.ViewSize = new Point(DETAIL_WIDTH - DETAIL_PADDING * 2, statsHeight);

            if (skills.Count == 0)
            {
                _detailNameLabel.Text = "Kỹ năng";
                _detailTypeLabel.Text = string.Empty;
                _detailStatsLabel.Text = "Chưa có kỹ năng nào.";
                _detailStatsLabel.TextColor = MobileHudTheme.MutedGray;
            }
            else if (_selectedSkillId.HasValue && skills.Any(s => s.SkillId == _selectedSkillId.Value))
            {
                HighlightSkill(_selectedSkillId.Value);
            }
            else
            {
                HighlightSkill(skills[0].SkillId);
            }

            Visible = true;
            BringToFront();
            if (Scene != null)
            {
                Scene.FocusControl = this;
                Scene.SetMouseInputConsumed();
            }
        }

        private void UpdateAssignSlotButtonsVisuals()
        {
            for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
            {
                var btn = _assignSlotButtons[i];
                bool isActive = i == _activeAssignSlotIndex;
                string label = string.IsNullOrEmpty(_assignSlotLabels[i]) ? "Trống" : _assignSlotLabels[i];
                btn.Text = $"Ô {i + 1}: {label}";
                btn.BackgroundColor = isActive ? MobileHudTheme.WindowTabActiveBg : MobileHudTheme.WindowTabInactiveBg;
                btn.BorderColor = isActive ? MobileHudTheme.WindowTabActiveText : MobileHudTheme.WindowTabInactiveBorder;
                btn.BorderThickness = 1;
                btn.TextColor = isActive ? MobileHudTheme.WindowTabActiveText : Color.White;
            }
        }

        public void Close()
        {
            if (!Visible)
                return;

            _slotSelectorEnabled = false;
            Visible = false;
            MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
            if (Scene != null && Scene.FocusControl == this)
            {
                Scene.FocusControl = null;
            }
            Closed?.Invoke();
        }

        private void OnSkillSlotClicked(SkillSlotControl slot)
        {
            if (slot.Skill == null)
                return;

            _selectedSkillId = slot.Skill.SkillId;
            HighlightSkill(slot.Skill.SkillId);
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");

            if (_slotSelectorEnabled)
            {
                SkillAssignedToSlot?.Invoke(_activeAssignSlotIndex, slot.Skill);
                Close();
                return;
            }

            SkillSelected?.Invoke(slot.Skill);
            Close();
        }

        public void HighlightSkill(ushort skillId)
        {
            _selectedSkillId = skillId;

            SkillEntryState? selected = null;
            foreach (var slot in _skillSlots)
            {
                bool isMatch = slot.Skill?.SkillId == skillId;
                slot.IsSelected = isMatch;
                if (isMatch)
                {
                    selected = slot.Skill;
                }
            }

            UpdateDetail(selected);
        }

        private void OnSkillSlotHover(SkillEntryState? skill)
        {
            if (!_selectedSkillId.HasValue)
            {
                UpdateDetail(skill);
                return;
            }

            if (skill != null)
            {
                UpdateDetail(skill);
                return;
            }

            var selectedSlot = _skillSlots.FirstOrDefault(s => s.Skill?.SkillId == _selectedSkillId);
            UpdateDetail(selectedSlot?.Skill);
        }

        private void UpdateDetail(SkillEntryState? skill)
        {
            if (skill == null)
            {
                _detailNameLabel.Text = "Thông tin kỹ năng";
                _detailTypeLabel.Text = string.Empty;
                _detailStatsLabel.Text = "Chạm một kỹ năng để chọn.";
                _detailStatsLabel.TextColor = MobileHudTheme.MutedGray;
                return;
            }

            var definition = SkillDatabase.GetSkillDefinition(skill.SkillId);
            var type = SkillDatabase.GetSkillType(skill.SkillId);

            string typeText = type switch
            {
                SkillType.Area => "Khu vực",
                SkillType.Self => "Bản thân",
                _ => "Mục tiêu"
            };

            _detailNameLabel.Text = SkillDatabase.GetSkillName(skill.SkillId);
            _detailTypeLabel.Text = $"Loại: {typeText} | Cấp {skill.SkillLevel}";

            var sb = new StringBuilder();
            sb.AppendLine($"Mã kỹ năng: {skill.SkillId}");

            if (definition != null)
            {
                if (definition.RequiredLevel > 0)
                    sb.AppendLine($"Yêu cầu cấp: {definition.RequiredLevel}");
                if (definition.RequiredStrength > 0)
                    sb.AppendLine($"Cần Sức mạnh: {definition.RequiredStrength}");
                if (definition.RequiredDexterity > 0)
                    sb.AppendLine($"Cần Nhanh nhẹn: {definition.RequiredDexterity}");
                if (definition.RequiredEnergy > 0)
                    sb.AppendLine($"Cần Năng lượng: {definition.RequiredEnergy}");
                if (definition.RequiredLeadership > 0)
                    sb.AppendLine($"Cần Mệnh lệnh: {definition.RequiredLeadership}");

                if (definition.ManaCost > 0 || definition.AbilityGaugeCost > 0)
                {
                    sb.Append("Tiêu hao: ");
                    if (definition.ManaCost > 0)
                        sb.Append($"Mana {definition.ManaCost}");
                    if (definition.AbilityGaugeCost > 0)
                    {
                        if (definition.ManaCost > 0)
                            sb.Append(" | ");
                        sb.Append($"AG {definition.AbilityGaugeCost}");
                    }
                    sb.AppendLine();
                }

                if (definition.Damage > 0)
                    sb.AppendLine($"Sát thương gốc: {definition.Damage}");
                if (definition.Distance > 0)
                    sb.AppendLine($"Tầm đánh: {definition.Distance}");
                if (definition.Delay > 0)
                    sb.AppendLine($"Hồi chiêu: {definition.Delay} ms");
            }
            else
            {
                sb.AppendLine("Chưa tải được dữ liệu skill.bmd.");
            }

            _detailStatsLabel.Text = sb.ToString();
            _detailStatsLabel.TextColor = MobileHudTheme.WhiteSoft;
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible)
                return;

            // Update child controls first so clicks inside the panel work, then lock the frame via MobileInputGuard.
            Scene?.SetMouseInputConsumed();
            base.Update(gameTime);
            MobileInputGuard.ConsumeFrame(Scene);
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            var gm = GraphicsManager.Instance;
            var sb = gm?.Sprite;
            var pixel = gm?.Pixel;
            var gd = gm?.GraphicsDevice;
            if (sb == null || pixel == null || gd == null || gd.IsDisposed)
                return;

            EnsureTextures(gd);

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(
                    sb,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.LinearClamp,
                    DepthStencilState.None,
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                // Dim full-screen backdrop
                Point vs = UiScaler.VirtualSize;
                sb.Draw(pixel, new Rectangle(0, 0, vs.X, vs.Y), MobileHudTheme.WindowBackdropDim * Alpha);

                Rectangle win = DisplayRectangle;
                var shadow = new Rectangle(win.X + 2, win.Y + 5, win.Width, win.Height);
                DrawNineSlice(sb, _windowFillTex, shadow, 12, MobileHudTheme.PanelShadow * Alpha);

                const int r = 12;
                int capH = Math.Min(r * 2, win.Height / 2);
                DrawNineSlice(sb, _windowFillTex, new Rectangle(win.X, win.Y, win.Width, capH), r, MobileHudTheme.WindowBgTop * Alpha);
                DrawNineSlice(sb, _windowFillTex, new Rectangle(win.X, win.Bottom - capH, win.Width, capH), r, MobileHudTheme.WindowBgBottom * Alpha);
                if (_windowGradTex != null && !_windowGradTex.IsDisposed && win.Height > r * 2)
                {
                    sb.Draw(_windowGradTex, new Rectangle(win.X, win.Y + r, win.Width, win.Height - r * 2), Color.White * Alpha);
                }
                DrawNineSlice(sb, _windowBorderTex, win, r, MobileHudTheme.WindowOuterBorder * Alpha);

                // Grid container background (#0A0A0A rounded)
                int contentTop = HEADER_HEIGHT + (_slotSelectorEnabled ? SLOT_BAR_HEIGHT + 8 : 4);
                int gridBgW = Math.Max(40, _detailPanel.X - PADDING * 2);
                int gridBgH = Math.Max(40, _detailPanel.ViewSize.Y);
                var gridBg = new Rectangle(win.X + PADDING, win.Y + contentTop, gridBgW, gridBgH);
                DrawNineSlice(sb, _panelFillTex, gridBg, 8, MobileHudTheme.WindowPanelBg * Alpha);
                DrawNineSlice(sb, _panelBorderTex, gridBg, 8, MobileHudTheme.WindowPanelBorder * Alpha);

                // Draw child controls (title, close button, slot bar, skill tiles, detail panel)
                base.Draw(gameTime);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void EnsureTextures(GraphicsDevice gd)
        {
            if (ReferenceEquals(_texDevice, gd) &&
                _windowGradTex != null && !_windowGradTex.IsDisposed &&
                _windowFillTex != null && !_windowFillTex.IsDisposed &&
                _windowBorderTex != null && !_windowBorderTex.IsDisposed &&
                _panelFillTex != null && !_panelFillTex.IsDisposed &&
                _panelBorderTex != null && !_panelBorderTex.IsDisposed &&
                _btnFillTex != null && !_btnFillTex.IsDisposed &&
                _btnBorderTex != null && !_btnBorderTex.IsDisposed)
            {
                return;
            }

            DisposeTextures();
            _texDevice = gd;
            _windowGradTex = MobileHudTheme.CreateVerticalGradientTexture(gd, 64, MobileHudTheme.WindowBgTop, MobileHudTheme.WindowBgBottom);
            _windowFillTex = MobileHudTheme.CreateRoundedRectTexture(gd, 48, 48, 12f);
            _windowBorderTex = MobileHudTheme.CreateRoundedRectBorderTexture(gd, 48, 48, 12f, 1.5f);
            _panelFillTex = MobileHudTheme.CreateRoundedRectTexture(gd, 32, 32, 8f);
            _panelBorderTex = MobileHudTheme.CreateRoundedRectBorderTexture(gd, 32, 32, 8f, 1f);
            _btnFillTex = MobileHudTheme.CreateRoundedRectTexture(gd, 32, 32, 6f);
            _btnBorderTex = MobileHudTheme.CreateRoundedRectBorderTexture(gd, 32, 32, 6f, 1f);
        }

        private void DisposeTextures()
        {
            _windowGradTex?.Dispose(); _windowGradTex = null;
            _windowFillTex?.Dispose(); _windowFillTex = null;
            _windowBorderTex?.Dispose(); _windowBorderTex = null;
            _panelFillTex?.Dispose(); _panelFillTex = null;
            _panelBorderTex?.Dispose(); _panelBorderTex = null;
            _btnFillTex?.Dispose(); _btnFillTex = null;
            _btnBorderTex?.Dispose(); _btnBorderTex = null;
            _texDevice = null;
        }

        private static void DrawNineSlice(SpriteBatch sb, Texture2D? tex, Rectangle dest, int corner, Color color)
        {
            if (tex == null || tex.IsDisposed || dest.Width <= 0 || dest.Height <= 0)
                return;

            int tw = tex.Width;
            int th = tex.Height;
            int c = Math.Min(corner, Math.Min(tw / 2, th / 2));
            int dc = Math.Min(c, Math.Min(dest.Width / 2, dest.Height / 2));
            if (dc <= 0)
            {
                sb.Draw(tex, dest, color);
                return;
            }

            int srcMidW = tw - c * 2;
            int srcMidH = th - c * 2;
            int dstMidW = dest.Width - dc * 2;
            int dstMidH = dest.Height - dc * 2;

            sb.Draw(tex, new Rectangle(dest.X, dest.Y, dc, dc), new Rectangle(0, 0, c, c), color);
            sb.Draw(tex, new Rectangle(dest.Right - dc, dest.Y, dc, dc), new Rectangle(tw - c, 0, c, c), color);
            sb.Draw(tex, new Rectangle(dest.X, dest.Bottom - dc, dc, dc), new Rectangle(0, th - c, c, c), color);
            sb.Draw(tex, new Rectangle(dest.Right - dc, dest.Bottom - dc, dc, dc), new Rectangle(tw - c, th - c, c, c), color);

            if (dstMidW > 0)
            {
                sb.Draw(tex, new Rectangle(dest.X + dc, dest.Y, dstMidW, dc), new Rectangle(c, 0, srcMidW, c), color);
                sb.Draw(tex, new Rectangle(dest.X + dc, dest.Bottom - dc, dstMidW, dc), new Rectangle(c, th - c, srcMidW, c), color);
            }
            if (dstMidH > 0)
            {
                sb.Draw(tex, new Rectangle(dest.X, dest.Y + dc, dc, dstMidH), new Rectangle(0, c, c, srcMidH), color);
                sb.Draw(tex, new Rectangle(dest.Right - dc, dest.Y + dc, dc, dstMidH), new Rectangle(tw - c, c, c, srcMidH), color);
            }
            if (dstMidW > 0 && dstMidH > 0)
            {
                sb.Draw(tex, new Rectangle(dest.X + dc, dest.Y + dc, dstMidW, dstMidH), new Rectangle(c, c, srcMidW, srcMidH), color);
            }
        }

        public override void Dispose()
        {
            DisposeTextures();
            base.Dispose();
        }
    }
}
