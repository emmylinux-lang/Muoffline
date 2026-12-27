#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Client.Data.BMD;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Models;
using Microsoft.Xna.Framework;

namespace Client.Main.Controls.UI.Game.Skills
{
    /// <summary>
    /// Popup panel displaying all available skills in a grid layout.
    /// Allows player to select a skill or assign skills directly into the 4 mobile quick slots.
    /// </summary>
    public class SkillSelectionPanel : UIControl
    {
        private const int COLUMNS = 5;
        private const int PADDING = 8;
        private const int HEADER_HEIGHT = 36;
        private const int SLOT_BAR_HEIGHT = 34;
        private const int DETAIL_WIDTH = 220;
        private const int DETAIL_PADDING = 12;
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

        private sealed class PanelControl : UIControl { }

        /// <summary>
        /// Fired when a skill is selected from the panel (single-slot picker mode).
        /// </summary>
        public event Action<SkillEntryState>? SkillSelected;

        /// <summary>
        /// Fired when a skill is assigned to one of the 4 quick slots (assignment bar mode).
        /// </summary>
        public event Action<int, SkillEntryState>? SkillAssignedToSlot;

        /// <summary>
        /// Fired when the user picks a different target slot inside the assignment bar.
        /// </summary>
        public event Action<int>? TargetSlotChanged;

        /// <summary>
        /// Fired when the panel is closed (with or without selecting a skill).
        /// </summary>
        public event Action? Closed;

        public SkillSelectionPanel()
        {
            Interactive = true;
            BackgroundColor = new Color(20, 20, 30) * 0.95f;
            BorderColor = Color.Gold;
            BorderThickness = 2;
            Visible = false;

            // Center on screen
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;

            // Title
            _titleLabel = new LabelControl
            {
                Text = "Select Skill",
                TextColor = Color.Gold,
                X = PADDING,
                Y = PADDING,
                ViewSize = new Point(320, 22),
                Align = ControlAlign.HorizontalCenter
            };
            Controls.Add(_titleLabel);

            _closeButton = new LabelControl
            {
                Text = "X",
                TextColor = Color.Gold,
                BackgroundColor = new Color(40, 20, 20, 220),
                BorderColor = Color.Gold,
                BorderThickness = 1,
                AutoViewSize = false,
                ControlSize = new Point(26, 24),
                ViewSize = new Point(26, 24),
                Interactive = true,
                TextAlign = HorizontalAlign.Center,
                Y = 6
            };
            _closeButton.Click += (_, _) => Close();
            Controls.Add(_closeButton);

            for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
            {
                int slotIndex = i;
                var slotBtn = new LabelControl
                {
                    Text = $"Ô {i + 1}",
                    TextColor = Color.White,
                    BackgroundColor = new Color(24, 28, 42, 235),
                    BorderColor = new Color(110, 95, 62),
                    BorderThickness = 1,
                    AutoViewSize = false,
                    ControlSize = new Point(92, SLOT_BAR_HEIGHT - 6),
                    ViewSize = new Point(92, SLOT_BAR_HEIGHT - 6),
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
                ControlSize = new Point(DETAIL_WIDTH, 220),
                ViewSize = new Point(DETAIL_WIDTH, 220),
                BackgroundColor = new Color(12, 16, 28) * 0.95f,
                BorderColor = new Color(70, 70, 110),
                BorderThickness = 1,
                Interactive = false
            };
            Controls.Add(_detailPanel);

            _detailNameLabel = new LabelControl
            {
                Text = "Skill Info",
                TextColor = Color.White,
                FontSize = 14f,
                X = DETAIL_PADDING,
                Y = DETAIL_PADDING,
                ViewSize = new Point(DETAIL_WIDTH - DETAIL_PADDING * 2, 24)
            };
            _detailPanel.Controls.Add(_detailNameLabel);

            _detailTypeLabel = new LabelControl
            {
                Text = string.Empty,
                TextColor = Color.Gold,
                FontSize = 12f,
                X = DETAIL_PADDING,
                Y = DETAIL_PADDING + 24,
                ViewSize = new Point(DETAIL_WIDTH - DETAIL_PADDING * 2, 20)
            };
            _detailPanel.Controls.Add(_detailTypeLabel);

            _detailStatsLabel = new LabelControl
            {
                Text = (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid()) ? "Tap a skill to select." : "Hover a skill to see details.",
                TextColor = Color.Silver,
                X = DETAIL_PADDING,
                Y = DETAIL_PADDING + 46,
                ViewSize = new Point(DETAIL_WIDTH - DETAIL_PADDING * 2, 150),
                Scale = 0.85f
            };
            _detailPanel.Controls.Add(_detailStatsLabel);
        }

        /// <summary>
        /// Opens the panel in single-slot selection mode.
        /// </summary>
        public void Open(CharacterState characterState)
        {
            _slotSelectorEnabled = false;
            OpenInternal(characterState);
        }

        /// <summary>
        /// Opens the panel with a 4-slot assignment bar so the player can assign skills into the 4 HUD skill slots.
        /// </summary>
        public void OpenForSlotAssignment(CharacterState characterState, int activeSlotIndex, string?[] slotLabels, string? pageLabel = null)
        {
            _slotSelectorEnabled = true;
            _activeAssignSlotIndex = Math.Clamp(activeSlotIndex, 0, ASSIGN_SLOT_COUNT - 1);
            _slotBarTitlePrefix = string.IsNullOrWhiteSpace(pageLabel) ? string.Empty : $"{pageLabel} • ";
            UpdateAssignedSlotLabels(slotLabels);
            OpenInternal(characterState);
        }

        /// <summary>
        /// Updates the labels shown inside the 4-slot assignment bar.
        /// </summary>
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

            // Update title with skill count
            _titleLabel.Text = _slotSelectorEnabled
                ? $"{_slotBarTitlePrefix}Chọn kỹ năng ({skills.Count})"
                : $"Select Skill ({skills.Count} available)";

            // Clear existing skill slots
            foreach (var slot in _skillSlots)
            {
                slot.HoverChanged -= OnSkillSlotHover;
                Controls.Remove(slot);
            }
            _skillSlots.Clear();

            // Calculate panel size
            int rows = (int)Math.Ceiling(skills.Count / (float)COLUMNS);
            if (rows == 0) rows = 1; // At least one row even if no skills

            int contentTop = HEADER_HEIGHT + (_slotSelectorEnabled ? SLOT_BAR_HEIGHT + 4 : 0);
            int gridWidth = (COLUMNS * SkillSlotControl.SLOT_WIDTH) + ((COLUMNS + 1) * PADDING);
            int gridHeight = contentTop + PADDING + (rows * (SkillSlotControl.SLOT_HEIGHT + PADDING)) + PADDING;

            int totalWidth = gridWidth + DETAIL_WIDTH + (PADDING * 3);
            int totalHeight = gridHeight + PADDING;

            ViewSize = new Point(totalWidth, totalHeight);
            ControlSize = ViewSize;

            _titleLabel.ViewSize = new Point(totalWidth - (PADDING * 2) - 32, 24);
            _titleLabel.X = PADDING;
            _closeButton.X = totalWidth - PADDING - _closeButton.ViewSize.X;
            _closeButton.Y = 6;
            _closeButton.BringToFront();

            // Layout 4-slot assignment bar when enabled.
            if (_slotSelectorEnabled)
            {
                const int barGap = 6;
                int availW = totalWidth - PADDING * 2 - barGap * (ASSIGN_SLOT_COUNT - 1);
                int btnW = Math.Max(60, availW / ASSIGN_SLOT_COUNT);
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

            // Create skill slots in grid
            for (int i = 0; i < skills.Count; i++)
            {
                int row = i / COLUMNS;
                int col = i % COLUMNS;

                var slot = new SkillSlotControl
                {
                    Skill = skills[i],
                    X = PADDING + (col * (SkillSlotControl.SLOT_WIDTH + PADDING)),
                    Y = contentTop + PADDING + (row * (SkillSlotControl.SLOT_HEIGHT + PADDING)),
                    IsTooltipEnabled = false
                };

                slot.Click += (sender, args) => OnSkillSlotClicked(slot);
                slot.HoverChanged += OnSkillSlotHover;
                slot.IsSelected = _selectedSkillId.HasValue && slot.Skill?.SkillId == _selectedSkillId.Value;
                _skillSlots.Add(slot);
                Controls.Add(slot);
            }

            // Position detail panel
            int detailHeight = Math.Max(gridHeight - contentTop - (PADDING * 2), 160);
            _detailPanel.X = gridWidth + (PADDING * 2);
            _detailPanel.Y = contentTop;
            _detailPanel.ControlSize = new Point(DETAIL_WIDTH, detailHeight);
            _detailPanel.ViewSize = _detailPanel.ControlSize;

            int statsHeight = Math.Max(detailHeight - (DETAIL_PADDING + 46), 40);
            _detailStatsLabel.ViewSize = new Point(DETAIL_WIDTH - DETAIL_PADDING * 2, statsHeight);

            if (skills.Count == 0)
            {
                _detailNameLabel.Text = "Kỹ năng";
                _detailTypeLabel.Text = string.Empty;
                _detailStatsLabel.Text = "Chưa có kỹ năng nào.";
                _detailStatsLabel.TextColor = Color.Silver;
            }
            else if (_selectedSkillId.HasValue)
            {
                HighlightSkill(_selectedSkillId.Value);
            }
            else
            {
                UpdateDetail(skills.FirstOrDefault());
            }

            Visible = true;
            BringToFront();
        }

        private void UpdateAssignSlotButtonsVisuals()
        {
            for (int i = 0; i < ASSIGN_SLOT_COUNT; i++)
            {
                var btn = _assignSlotButtons[i];
                bool isActive = i == _activeAssignSlotIndex;
                string label = string.IsNullOrEmpty(_assignSlotLabels[i]) ? "Trống" : _assignSlotLabels[i];
                btn.Text = $"Ô {i + 1}: {label}";
                btn.BackgroundColor = isActive ? new Color(168, 132, 52, 235) : new Color(24, 28, 42, 235);
                btn.BorderColor = isActive ? Color.Gold : new Color(110, 95, 62);
                btn.BorderThickness = isActive ? 2 : 1;
                btn.TextColor = isActive ? Color.White : new Color(228, 218, 190);
            }
        }

        /// <summary>
        /// Closes the panel.
        /// </summary>
        public void Close()
        {
            if (!Visible)
                return;

            _slotSelectorEnabled = false;
            Visible = false;
            Closed?.Invoke();
        }

        private void OnSkillSlotClicked(SkillSlotControl slot)
        {
            if (slot.Skill == null)
                return;

            _selectedSkillId = slot.Skill.SkillId;
            HighlightSkill(slot.Skill.SkillId);

            if (_slotSelectorEnabled)
            {
                SkillAssignedToSlot?.Invoke(_activeAssignSlotIndex, slot.Skill);
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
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
                _detailNameLabel.Text = "Skill Info";
                _detailTypeLabel.Text = string.Empty;
                _detailStatsLabel.Text = (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid()) ? "Tap a skill to select." : "Hover a skill to see details.";
                _detailStatsLabel.TextColor = Color.Silver;
                return;
            }

            var definition = SkillDatabase.GetSkillDefinition(skill.SkillId);
            var type = SkillDatabase.GetSkillType(skill.SkillId);

            string typeText = type switch
            {
                SkillType.Area => "Area",
                SkillType.Self => "Self",
                _ => "Target"
            };

            _detailNameLabel.Text = SkillDatabase.GetSkillName(skill.SkillId);
            _detailTypeLabel.Text = $"Type: {typeText}  •  Level {skill.SkillLevel}";

            var sb = new StringBuilder();
            sb.AppendLine($"Skill ID: {skill.SkillId}");

            if (definition != null)
            {
                if (definition.RequiredLevel > 0)
                {
                    sb.AppendLine($"Required Level: {definition.RequiredLevel}");
                }
                if (definition.RequiredStrength > 0)
                {
                    sb.AppendLine($"Required Strength: {definition.RequiredStrength}");
                }
                if (definition.RequiredDexterity > 0)
                {
                    sb.AppendLine($"Required Dexterity: {definition.RequiredDexterity}");
                }
                if (definition.RequiredEnergy > 0)
                {
                    sb.AppendLine($"Required Energy: {definition.RequiredEnergy}");
                }
                if (definition.RequiredLeadership > 0)
                {
                    sb.AppendLine($"Required Command: {definition.RequiredLeadership}");
                }

                if (definition.ManaCost > 0 || definition.AbilityGaugeCost > 0)
                {
                    sb.Append("Cost: ");
                    if (definition.ManaCost > 0)
                    {
                        sb.Append($"Mana {definition.ManaCost}");
                    }
                    if (definition.AbilityGaugeCost > 0)
                    {
                        if (definition.ManaCost > 0)
                        {
                            sb.Append(" | ");
                        }
                        sb.Append($"AG {definition.AbilityGaugeCost}");
                    }
                    sb.AppendLine();
                }

                if (definition.Damage > 0)
                {
                    sb.AppendLine($"Base Damage: {definition.Damage}");
                }
                if (definition.Distance > 0)
                {
                    sb.AppendLine($"Range: {definition.Distance}");
                }
                if (definition.Delay > 0)
                {
                    sb.AppendLine($"Cooldown: {definition.Delay} ms");
                }
            }

            if (sb.Length == 0)
            {
                sb.Append("No additional data available.");
            }

            _detailStatsLabel.Text = sb.ToString();
            _detailStatsLabel.TextColor = Color.WhiteSmoke;
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
        }
    }
}
