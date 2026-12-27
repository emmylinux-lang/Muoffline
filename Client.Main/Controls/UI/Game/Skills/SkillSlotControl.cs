#nullable enable
using System;
using System.Collections.Generic;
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
    /// Single skill slot display - shows a cached skill icon and level badge inside a dark rounded cell.
    /// Full skill name and details are displayed in the right-hand detail panel (never overflowing the slot).
    /// </summary>
    public class SkillSlotControl : UIControl
    {
        private SkillEntryState? _skill;
        private readonly LabelControl _skillLevelLabel;
        private readonly LabelControl _tooltipLabel;
        private bool _isSelected;
        private bool _wasHovered;

        public const int SLOT_WIDTH = 108;
        public const int SLOT_HEIGHT = 108;

        private static GraphicsDevice? _iconCacheDevice;
        private static Texture2D? _slotFillTex;
        private static Texture2D? _slotBorderTex;
        private static readonly Dictionary<int, Texture2D> _skillIconCache = new();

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

            // Skill level badge label anchored bottom-right inside cell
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

            // Tooltip (desktop hover only, hidden by default)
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

            EnsureCache(gd);
            Rectangle rect = DisplayRectangle;

            Color bg = _isSelected
                ? new Color(54, 48, 34, 240)
                : (IsMouseOver ? new Color(30, 36, 48, 235) : MobileHudTheme.WindowSlotEmptyBg);
            Color border = _isSelected
                ? MobileHudTheme.WindowTabActiveText
                : (IsMouseOver ? MobileHudTheme.WindowTabActiveBg : MobileHudTheme.WindowPanelBorder);

            if (_slotFillTex != null && !_slotFillTex.IsDisposed)
            {
                DrawNineSlice(sb, _slotFillTex, rect, 8, bg * Alpha);
                DrawNineSlice(sb, _slotBorderTex, rect, 8, border * Alpha);
            }
            else
            {
                sb.Draw(pixel, rect, bg * Alpha);
                UiDrawHelper.DrawBorder(sb, rect, border * Alpha, _isSelected ? 2 : 1);
            }

            if (_skill != null)
            {
                var skillDef = SkillDatabase.GetSkillDefinition(_skill.SkillId);
                var skillType = SkillDatabase.GetSkillType(_skill.SkillId);
                int iconKey = BuildIconKey(_skill.SkillId, skillDef?.MagicIcon ?? 0, skillType);
                Texture2D iconTex = GetOrCreateSkillIcon(gd, iconKey, _skill.SkillId, skillDef?.MagicIcon ?? 0, skillType);

                int iconPad = Math.Max(8, Math.Min(rect.Width, rect.Height) / 8);
                int iconSize = Math.Max(16, Math.Min(rect.Width - iconPad * 2, rect.Height - iconPad * 2 - 12));
                var iconRect = new Rectangle(
                    rect.X + (rect.Width - iconSize) / 2,
                    rect.Y + Math.Max(6, (rect.Height - iconSize - 14) / 2),
                    iconSize,
                    iconSize);

                sb.Draw(iconTex, iconRect, Color.White * Alpha);

                // Subtle bottom pill behind level text for crisp readability
                var lvBand = new Rectangle(rect.X + 4, rect.Bottom - 24, Math.Max(12, rect.Width - 8), 20);
                sb.Draw(pixel, lvBand, new Color(0, 0, 0, 155) * Alpha);
            }

            // Draw child labels (Lv badge and optional desktop tooltip)
            base.Draw(gameTime);
        }

        private static int BuildIconKey(ushort skillId, ushort magicIcon, SkillType type)
            => ((int)type << 24) | ((magicIcon & 0xFF) << 16) | skillId;

        private static void EnsureCache(GraphicsDevice gd)
        {
            if (ReferenceEquals(_iconCacheDevice, gd) &&
                _slotFillTex != null && !_slotFillTex.IsDisposed &&
                _slotBorderTex != null && !_slotBorderTex.IsDisposed)
            {
                return;
            }

            foreach (var tex in _skillIconCache.Values)
            {
                if (tex != null && !tex.IsDisposed)
                    tex.Dispose();
            }
            _skillIconCache.Clear();

            _slotFillTex?.Dispose();
            _slotBorderTex?.Dispose();
            _slotFillTex = MobileHudTheme.CreateRoundedRectTexture(gd, 32, 32, 8f);
            _slotBorderTex = MobileHudTheme.CreateRoundedRectBorderTexture(gd, 32, 32, 8f, 1.5f);
            _iconCacheDevice = gd;
        }

        private static Texture2D GetOrCreateSkillIcon(GraphicsDevice gd, int key, ushort skillId, ushort magicIcon, SkillType type)
        {
            if (_skillIconCache.TryGetValue(key, out var existing) && existing != null && !existing.IsDisposed)
                return existing;

            var created = CreateSkillIconTexture(gd, skillId, magicIcon, type, 72);
            _skillIconCache[key] = created;
            return created;
        }

        /// <summary>
        /// Generates a crisp static icon per skill using its SkillType and ID-derived color palette
        /// (cached once per GraphicsDevice; never allocated per frame).
        /// </summary>
        private static Texture2D CreateSkillIconTexture(GraphicsDevice gd, ushort skillId, ushort magicIcon, SkillType type, int size)
        {
            var tex = new Texture2D(gd, size, size, false, SurfaceFormat.Color);
            var pixels = new Color[size * size];

            int seed = (magicIcon > 0 ? magicIcon * 31 : 0) + skillId * 17;
            Color primary = type switch
            {
                SkillType.Area => Color.Lerp(new Color(224, 96, 56), new Color(116, 156, 255), ((seed % 5) / 4f)),
                SkillType.Self => Color.Lerp(new Color(72, 206, 148), new Color(228, 194, 88), ((seed % 4) / 3f)),
                _ => Color.Lerp(new Color(98, 178, 248), new Color(232, 134, 86), ((seed % 6) / 5f))
            };
            Color darkBg = new Color(
                (byte)(primary.R * 0.20f + 10),
                (byte)(primary.G * 0.20f + 12),
                (byte)(primary.B * 0.20f + 18));
            Color brightCore = Color.Lerp(primary, Color.White, 0.55f);

            float half = (size - 1) * 0.5f;
            int glyphVariant = skillId % 4;

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float boxD = MobileHudTheme.SdRoundedBox(nx, ny, 0.90f, 0.90f, 0.22f);
                    float mask = Math.Clamp((0.02f - boxD) * (half * 0.7f), 0f, 1f);
                    if (mask <= 0f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float r = MathF.Sqrt(nx * nx + ny * ny);
                    Color col = Color.Lerp(darkBg, primary * 0.45f, Math.Clamp(1f - r * 0.9f, 0f, 1f));

                    // Subtle inner frame line
                    if (boxD > -0.10f)
                    {
                        col = Color.Lerp(col, primary, 0.65f);
                    }

                    float shapeAlpha = 0f;
                    switch (type)
                    {
                        case SkillType.Area:
                        {
                            // Expanding shockwave rings + radiant center
                            float ring1 = Math.Clamp(1f - MathF.Abs(r - 0.54f) / 0.11f, 0f, 1f);
                            float ring2 = Math.Clamp(1f - MathF.Abs(r - 0.28f) / 0.10f, 0f, 1f);
                            float core = Math.Clamp(1f - r / 0.18f, 0f, 1f);
                            shapeAlpha = MathF.Max(MathF.Max(ring1 * 0.85f, ring2), core);
                            break;
                        }
                        case SkillType.Self:
                        {
                            // Protective shield / aura diamond with vertical beam
                            float diamond = MathF.Abs(nx) + MathF.Abs(ny);
                            float border = Math.Clamp(1f - MathF.Abs(diamond - 0.58f) / 0.12f, 0f, 1f);
                            float crossV = Math.Clamp(1f - MathF.Abs(nx) / 0.11f, 0f, 1f) * (MathF.Abs(ny) < 0.46f ? 1f : 0f);
                            float crossH = Math.Clamp(1f - MathF.Abs(ny) / 0.11f, 0f, 1f) * (MathF.Abs(nx) < 0.46f ? 1f : 0f);
                            shapeAlpha = MathF.Max(border, MathF.Max(crossV, crossH) * 0.9f);
                            break;
                        }
                        default:
                        {
                            // Target strike: angled blade/bolt/star glyph varied deterministically by skillId
                            float angle = (glyphVariant - 1.5f) * 0.22f + 0.785398f;
                            float c = MathF.Cos(angle), s = MathF.Sin(angle);
                            float u = nx * c + ny * s;
                            float v = -nx * s + ny * c;
                            float blade = Math.Clamp(1f - MathF.Abs(u) / (0.14f * Math.Clamp(1.1f - MathF.Abs(v), 0.2f, 1f)), 0f, 1f)
                                * (v > -0.62f && v < 0.62f ? 1f : 0f);
                            float guard = Math.Clamp(1f - MathF.Abs(v + 0.22f) / 0.08f, 0f, 1f)
                                * (MathF.Abs(u) < 0.36f ? 1f : 0f);
                            float burst = Math.Clamp(1f - MathF.Abs(r - 0.42f) / 0.08f, 0f, 1f) * 0.35f;
                            shapeAlpha = MathF.Max(MathF.Max(blade, guard), burst);
                            break;
                        }
                    }

                    if (shapeAlpha > 0f)
                    {
                        Color glyphCol = shapeAlpha > 0.75f ? brightCore : primary;
                        col = Color.Lerp(col, glyphCol, shapeAlpha);
                    }

                    pixels[y * size + x] = new Color(
                        (byte)(col.R * mask),
                        (byte)(col.G * mask),
                        (byte)(col.B * mask),
                        (byte)(mask * 255f));
                }
            }

            tex.SetData(pixels);
            return tex;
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
