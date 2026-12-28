#nullable enable
using System;
using Client.Data.BMD;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Mobile;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Skills
{
    /// <summary>
    /// Single skill slot display - shows the authentic MU Online skill icon loaded from Data/Interface
    /// atlases via <see cref="SkillIconAtlas"/> with preserved aspect ratio and a level badge.
    /// Never draws fake or procedural icons.
    /// </summary>
    public class SkillSlotControl : UIControl
    {
        private SkillEntryState? _skill;
        private readonly LabelControl _skillLevelLabel;
        private readonly LabelControl _tooltipLabel;
        private bool _isSelected;
        private bool _isUsable = true;
        private bool _wasHovered;

        public const int SLOT_WIDTH = 108;
        public const int SLOT_HEIGHT = 108;

        public SkillEntryState? Skill
        {
            get => _skill;
            set
            {
                _skill = value;
                UpdateDisplay();
            }
        }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                _isSelected = value;
                UpdateDisplay();
            }
        }

        public bool IsUsable
        {
            get => _isUsable;
            set => _isUsable = value;
        }

        public bool IsTooltipEnabled { get; set; } = true;

        public event Action<SkillEntryState?>? HoverChanged;

        public SkillSlotControl()
        {
            AutoViewSize = false;
            ControlSize = new Point(SLOT_WIDTH, SLOT_HEIGHT);
            ViewSize = ControlSize;
            Interactive = true;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            _skillLevelLabel = new LabelControl
            {
                Text = "",
                TextColor = MobileHudTheme.WindowTabActiveText,
                AutoViewSize = false,
                X = 6,
                Y = SLOT_HEIGHT - 24,
                ViewSize = new Point(SLOT_WIDTH - 12, 20),
                TextAlign = HorizontalAlign.Right,
                Scale = 0.48f,
                Interactive = false
            };
            Controls.Add(_skillLevelLabel);

            _tooltipLabel = new LabelControl
            {
                Text = "",
                TextColor = Color.White,
                BackgroundColor = MobileHudTheme.WindowPanelBg,
                BorderColor = MobileHudTheme.WindowPanelBorder,
                BorderThickness = 1,
                X = SLOT_WIDTH + 5,
                Y = 0,
                ViewSize = new Point(200, 80),
                Visible = false,
                Scale = 0.72f,
                Interactive = false
            };
            Controls.Add(_tooltipLabel);

            UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            if (_skill != null)
            {
                _skillLevelLabel.Text = $"Lv.{_skill.SkillLevel}";
                _skillLevelLabel.Visible = true;
            }
            else
            {
                _skillLevelLabel.Text = string.Empty;
                _skillLevelLabel.Visible = false;
            }
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            bool isHovered = IsMouseOver;

            if (!IsTooltipEnabled)
            {
                _tooltipLabel.Visible = false;
            }

            if (isHovered && !_isSelected)
            {
                if (IsTooltipEnabled && _skill != null)
                {
                    RenderTooltip();
                }
            }
            else if (IsTooltipEnabled)
            {
                _tooltipLabel.Visible = false;
            }

            if (_wasHovered != isHovered)
            {
                _wasHovered = isHovered;
                HoverChanged?.Invoke(isHovered ? _skill : null);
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
            if (sb == null || pixel == null || gd == null || gd.IsDisposed)
                return;

            Rectangle rect = DisplayRectangle;

            Color bg = _isSelected
                ? new Color(54, 48, 34, 240)
                : (IsMouseOver ? new Color(30, 36, 48, 235) : MobileHudTheme.WindowSlotEmptyBg);
            Color border = _isSelected
                ? MobileHudTheme.WindowTabActiveText
                : (IsMouseOver ? MobileHudTheme.WindowTabActiveBg : MobileHudTheme.WindowPanelBorder);

            int slotR = Math.Clamp((int)MathF.Round(Math.Min(rect.Width, rect.Height) * 0.06f), 3, 6);
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, rect, slotR, _isSelected ? 2 : 1, bg * Alpha, border * Alpha);

            if (_skill != null)
            {
                var skillDef = SkillDatabase.GetSkillDefinition(_skill.SkillId);
                var iconBounds = new Rectangle(
                    rect.X + 8,
                    rect.Y + 6,
                    Math.Max(16, rect.Width - 16),
                    Math.Max(16, rect.Height - 28));

                if (SkillIconAtlas.TryGetSkillIcon(
                        gd,
                        _skill.SkillId,
                        skillDef?.MagicIcon ?? 0,
                        skillDef?.SkillUseType ?? 0,
                        _isUsable,
                        out var sprite,
                        out _))
                {
                    Rectangle drawRect = SkillIconAtlas.ComputeAspectFitRect(iconBounds, sprite.SourceRect.Width, sprite.SourceRect.Height, 1f);
                    Color tint = _isUsable ? Color.White * Alpha : new Color(165, 165, 175) * Alpha;
                    sb.Draw(sprite.Texture, drawRect, sprite.SourceRect, tint);
                }
                else if (gm?.Font != null)
                {
                    // Honest missing-atlas indicator (never draws a fake procedural icon).
                    string idText = $"#{_skill.SkillId}";
                    Vector2 sz = gm.Font.MeasureString(idText);
                    float sc = MathF.Min((iconBounds.Width - 6f) / MathF.Max(sz.X, 1f), 0.55f);
                    Vector2 pos = new(
                        MathF.Round(iconBounds.X + (iconBounds.Width - sz.X * sc) * 0.5f),
                        MathF.Round(iconBounds.Y + (iconBounds.Height - sz.Y * sc) * 0.5f));
                    sb.DrawString(gm.Font, idText, pos, MobileHudTheme.MutedGray * Alpha, 0f, Vector2.Zero, sc, SpriteEffects.None, 0f);
                }

                var lvBand = new Rectangle(rect.X + 4, rect.Bottom - 24, Math.Max(12, rect.Width - 8), 20);
                sb.Draw(pixel, lvBand, new Color(0, 0, 0, 155) * Alpha);
            }

            base.Draw(gameTime);
        }

        /// <summary>
        /// Attempts to return the authentic MU skill icon texture for external UI callers (e.g. MU Helper modal).
        /// Returns null if the original Data/Interface atlas is unavailable (never creates fake icons).
        /// </summary>
        internal static Texture2D? GetSkillIcon(GraphicsDevice gd, ushort skillId, ushort magicIcon, SkillType type, bool usable = true)
        {
            byte useType = SkillDatabase.GetSkillUseType(skillId);
            if (SkillIconAtlas.TryGetSkillIcon(gd, skillId, magicIcon, useType, usable, out var sprite, out _))
                return sprite.Texture;

            return null;
        }

        /// <summary>
        /// Attempts to return the authentic MU skill icon sprite (texture + source rect).
        /// </summary>
        internal static bool TryGetSkillIconSprite(
            GraphicsDevice gd,
            ushort skillId,
            ushort magicIcon,
            bool usable,
            out SkillIconSprite sprite,
            out string missingAtlasPath)
        {
            byte useType = SkillDatabase.GetSkillUseType(skillId);
            return SkillIconAtlas.TryGetSkillIcon(gd, skillId, magicIcon, useType, usable, out sprite, out missingAtlasPath);
        }

        private void RenderTooltip()
        {
            if (_skill == null)
            {
                _tooltipLabel.Visible = false;
                return;
            }

            var skillDef = SkillDatabase.GetSkillDefinition(_skill.SkillId);
            string skillName = SkillDatabase.GetSkillName(_skill.SkillId);
            ushort manaCost = SkillDatabase.GetSkillManaCost(_skill.SkillId);
            ushort agCost = SkillDatabase.GetSkillAGCost(_skill.SkillId);
            var skillType = SkillDatabase.GetSkillType(_skill.SkillId);

            string typeText = skillType switch
            {
                SkillType.Area => "[Khu vực]",
                SkillType.Self => "[Bản thân]",
                _ => "[Mục tiêu]"
            };

            var tooltip = $"{skillName} {typeText}\nCấp: {_skill.SkillLevel}";

            if (manaCost > 0 || agCost > 0)
            {
                tooltip += $"\nMana: {manaCost}";
                if (agCost > 0)
                {
                    tooltip += $" | AG: {agCost}";
                }
            }

            if (skillDef != null)
            {
                if (skillDef.Damage > 0)
                {
                    tooltip += $"\nSát thương: {skillDef.Damage}";
                }

                if (skillDef.RequiredLevel > 0)
                {
                    tooltip += $"\nYêu cầu Lv: {skillDef.RequiredLevel}";
                }
            }

            _tooltipLabel.Text = tooltip;
            _tooltipLabel.Visible = true;
        }
    }
}
