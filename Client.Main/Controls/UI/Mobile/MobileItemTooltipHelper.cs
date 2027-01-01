#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controls.UI.Game;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Shared compact dark-translucent item tooltip card builder and renderer matching the
    /// reference MU mobile style: centered Vietnamese stats calculated from real game formulas,
    /// missing-stat warnings in red, blue MU options, and sleek dark action buttons.
    /// </summary>
    internal static class MobileItemTooltipHelper
    {
        public static readonly Color CardBg = Color.FromNonPremultiplied(16, 18, 28, 224);
        public static readonly Color CardBorder = Color.FromNonPremultiplied(72, 80, 102, 165);
        public static readonly Color CardHighlightTop = Color.FromNonPremultiplied(130, 142, 174, 90);
        public static readonly Color TextGold = Color.FromNonPremultiplied(255, 214, 104, 255);
        public static readonly Color TextWhite = Color.FromNonPremultiplied(240, 242, 246, 255);
        public static readonly Color TextMuted = Color.FromNonPremultiplied(192, 198, 210, 255);
        public static readonly Color TextBlueOption = Color.FromNonPremultiplied(116, 174, 255, 255);
        public static readonly Color TextExcellent = Color.FromNonPremultiplied(98, 255, 118, 255);
        public static readonly Color TextAncient = Color.FromNonPremultiplied(48, 236, 210, 255);
        public static readonly Color TextRed = Color.FromNonPremultiplied(255, 92, 92, 255);
        public static readonly Color TextOrange = Color.FromNonPremultiplied(255, 178, 86, 255);

        public static readonly Color ButtonBg = Color.FromNonPremultiplied(34, 36, 44, 238);
        public static readonly Color ButtonBgPressed = Color.FromNonPremultiplied(58, 62, 76, 245);
        public static readonly Color ButtonBgDisabled = Color.FromNonPremultiplied(22, 24, 30, 190);
        public static readonly Color ButtonBorder = Color.FromNonPremultiplied(94, 102, 120, 210);
        public static readonly Color ButtonBorderPrimary = Color.FromNonPremultiplied(192, 166, 98, 230);

        public static Color GetItemTitleColor(InventoryItem item, int maxDurability)
        {
            if (item == null)
                return TextWhite;

            if (maxDurability > 0 && item.Durability == 0)
                return TextRed;

            var details = item.Details;
            if (details.IsAncient)
                return TextAncient;
            if (details.IsExcellent)
                return TextExcellent;
            if (details.Level >= 7)
                return TextGold;
            if (details.Level > 0 || details.HasBlueOptions)
                return TextBlueOption;
            return TextWhite;
        }

        private static string GetShortClassDisplayName(string rawClass) => rawClass switch
        {
            "Fairy Elf" or "Muse Elf" or "High Elf" => "Elf",
            "Dark Wizard" or "Soul Master" or "Grand Master" => "Wizard",
            "Dark Knight" or "Blade Knight" or "Blade Master" => "Knight",
            "Magic Gladiator" or "Duel Master" => "MG",
            "Dark Lord" or "Lord Emperor" => "DL",
            "Summoner" or "Bloody Summoner" or "Dimension Master" => "Summoner",
            "Rage Fighter" or "Fist Master" => "RF",
            _ => rawClass
        };

        private static string TranslateExcellentOption(string raw) => raw switch
        {
            "MP/8" => "Hồi Mana khi giết quái +Mana/8",
            "HP/8" => "Hồi HP khi giết quái +HP/8",
            "Dmg%" => "Tăng sát thương phép/vật lý +2%",
            "Speed" => "Tăng tốc độ tấn công +7",
            "Rate" => "Tỉ lệ sát thương hoàn hảo +10%",
            "Zen" => "Tăng lượng Zen rơi ra +30%",
            _ => raw
        };

        public static List<(string text, Color color)> BuildVietnameseTooltipLines(
            InventoryItem item,
            CharacterState? state = null,
            int? buyPrice = null,
            bool isRepairMode = false,
            bool isShopItem = false)
        {
            var lines = new List<(string text, Color color)>(18);
            if (item?.Definition == null)
                return lines;

            state ??= MuGame.Network?.GetCharacterState();

            var def = item.Definition;
            var details = item.Details;
            int itemLevel = details.Level;
            bool isExcellent = details.IsExcellent;
            bool isAncient = details.IsAncient;
            bool isStaff = def.Group == 5;
            bool isShield = def.Group == 6;

            int maxDurability = ItemUiHelper.CalculateMaxDurability(def, details, isStaff);
            bool isBroken = maxDurability > 0 && item.Durability == 0;

            // Shop price header at the very top (matching photo-1.png)
            if (isShopItem && buyPrice.HasValue && buyPrice.Value > 0)
            {
                bool canAfford = state == null || state.InventoryZen >= (uint)buyPrice.Value;
                lines.Add(($"Buy Price: {buyPrice.Value:N0} Zen", canAfford ? TextGold : TextRed));
            }

            // Item name + rarity color
            string name = isExcellent
                ? $"Excellent {def.Name}"
                : isAncient
                    ? $"Ancient {def.Name}"
                    : def.Name;
            if (itemLevel > 0)
                name += $" +{itemLevel}";
            if (isBroken)
                name += " [HỎNG]";
            lines.Add((name, GetItemTitleColor(item, maxDurability)));

            // Damage (weapons/bows/staffs)
            if (def.DamageMin > 0 || def.DamageMax > 0)
            {
                var (dmgMin, dmgMax) = CharacterStatCalculator.CalculateEquipmentDamageBonus(
                    def.DamageMin, def.DamageMax, itemLevel, isStaff ? 0 : details.OptionLevel, isExcellent, def.DropLevel);

                if (isStaff)
                {
                    dmgMin = dmgMin / 2 + itemLevel * 2;
                    dmgMax = 0;
                }

                string dmgPrefix = def.TwoHanded ? "Sức tấn công hai tay" : "Sức tấn công một tay";
                if (dmgMax > 0)
                    lines.Add(($"{dmgPrefix}: {dmgMin}~{dmgMax}", TextWhite));
                else
                    lines.Add(($"{dmgPrefix}: {dmgMin}", TextWhite));
            }

            // Wizardry / Magic power
            if (def.MagicPower > 0)
            {
                int magicTotal = CharacterStatCalculator.CalculateEquipmentMagicDamageBonus(
                    def.MagicPower, itemLevel, details.OptionLevel, isExcellent, def.DropLevel);
                lines.Add(($"Sát thương phép thuật: +{magicTotal}", TextBlueOption));
            }

            // Defense
            if (def.Defense > 0)
            {
                int defense = CharacterStatCalculator.CalculateEquipmentDefenseBonus(
                    def.Defense, itemLevel, details.OptionLevel, isShield, isExcellent, def.DropLevel);
                lines.Add(($"Phòng thủ: {defense}", TextWhite));
            }

            // Defense rate
            int totalDefRate = CharacterStatCalculator.CalculateEquipmentDefenseRateBonus(
                def.DefenseRate, details.OptionLevel, isShield);
            if (totalDefRate > 0)
            {
                lines.Add(($"Tỉ lệ phòng thủ: {totalDefRate}", TextWhite));
            }

            // Attack speed
            if (def.AttackSpeed > 0)
            {
                bool hasExcSpeed = isExcellent && (details.ExcellentFlags & 0b0000_1000) != 0;
                int speed = def.AttackSpeed + (hasExcSpeed ? 7 : 0);
                lines.Add(($"Tốc độ tấn công: {speed}", TextWhite));
            }

            // Movement speed
            if (def.WalkSpeed > 0)
            {
                lines.Add(($"Tốc độ di chuyển: +{def.WalkSpeed}", TextExcellent));
            }

            // Durability
            if (maxDurability > 0)
            {
                Color durColor = isBroken
                    ? TextRed
                    : item.Durability * 4 <= maxDurability
                        ? TextOrange
                        : TextWhite;
                lines.Add(($"Độ bền: [{item.Durability}/{maxDurability}]", durColor));
            }

            // Requirements with exact missing stat lines in red (matching photo-1.png)
            if (def.RequiredLevel > 0)
            {
                int reqLv = def.RequiredLevel;
                bool ok = state == null || state.Level >= reqLv;
                lines.Add(($"Yêu cầu cấp độ: {reqLv}", ok ? TextWhite : TextRed));
                if (!ok && state != null)
                    lines.Add(($"(Thiếu {reqLv - state.Level} cấp độ)", TextRed));
            }

            if (def.RequiredStrength > 0)
            {
                int reqStr = ItemUiHelper.CalculateRequirement(def.RequiredStrength, itemLevel, isExcellent, def.DropLevel);
                bool ok = state == null || state.TotalStrength >= reqStr;
                lines.Add(($"Yêu cầu sức mạnh: {reqStr}", ok ? TextWhite : TextRed));
                if (!ok && state != null)
                    lines.Add(($"(Thiếu {reqStr - state.TotalStrength} sức mạnh)", TextRed));
            }

            if (def.RequiredDexterity > 0)
            {
                int reqDex = ItemUiHelper.CalculateRequirement(def.RequiredDexterity, itemLevel, isExcellent, def.DropLevel);
                bool ok = state == null || state.TotalAgility >= reqDex;
                lines.Add(($"Yêu cầu nhanh nhẹn: {reqDex}", ok ? TextWhite : TextRed));
                if (!ok && state != null)
                    lines.Add(($"(Thiếu {reqDex - state.TotalAgility} nhanh nhẹn)", TextRed));
            }

            if (def.RequiredVitality > 0)
            {
                int reqVit = ItemUiHelper.CalculateRequirement(def.RequiredVitality, itemLevel, isExcellent, def.DropLevel);
                bool ok = state == null || state.TotalVitality >= reqVit;
                lines.Add(($"Yêu cầu thể lực: {reqVit}", ok ? TextWhite : TextRed));
                if (!ok && state != null)
                    lines.Add(($"(Thiếu {reqVit - state.TotalVitality} thể lực)", TextRed));
            }

            if (def.RequiredEnergy > 0)
            {
                int reqEne = CharacterStatCalculator.CalculateRequiredEnergy(def.RequiredEnergy, itemLevel, def.DropLevel);
                bool ok = state == null || state.TotalEnergy >= reqEne;
                lines.Add(($"Yêu cầu năng lượng: {reqEne}", ok ? TextWhite : TextRed));
                if (!ok && state != null)
                    lines.Add(($"(Thiếu {reqEne - state.TotalEnergy} năng lượng)", TextRed));
            }

            if (def.RequiredCommand > 0)
            {
                int reqCmd = ItemUiHelper.CalculateRequirement(def.RequiredCommand, itemLevel, isExcellent, def.DropLevel);
                bool ok = state == null || state.TotalLeadership >= reqCmd;
                lines.Add(($"Yêu cầu mệnh lệnh: {reqCmd}", ok ? TextWhite : TextRed));
                if (!ok && state != null)
                    lines.Add(($"(Thiếu {reqCmd - state.TotalLeadership} mệnh lệnh)", TextRed));
            }

            // Allowed classes
            if (def.AllowedClasses != null && def.AllowedClasses.Count > 0)
            {
                bool currentClassCanEquip = state == null || CharacterClassDatabase.IsClassAllowed(def.AllowedClasses, state.Class);
                var shortNames = new List<string>(def.AllowedClasses.Count);
                for (int i = 0; i < def.AllowedClasses.Count; i++)
                {
                    string shortName = GetShortClassDisplayName(def.AllowedClasses[i]);
                    if (!shortNames.Contains(shortName))
                        shortNames.Add(shortName);
                }

                // Match photo-1.png / photo-2.jpg: concise line per 2 classes or single line
                if (shortNames.Count <= 2)
                {
                    lines.Add(($"{string.Join(", ", shortNames)} có thể trang bị", currentClassCanEquip ? TextMuted : TextRed));
                }
                else
                {
                    for (int i = 0; i < shortNames.Count; i += 2)
                    {
                        string pair = i + 1 < shortNames.Count ? $"{shortNames[i]}, {shortNames[i + 1]}" : shortNames[i];
                        lines.Add(($"{pair} có thể trang bị", currentClassCanEquip ? TextMuted : TextRed));
                    }
                }
            }

            // Blue MU options: Skill, Luck, Additional Option (+Life)
            if (details.HasSkill)
            {
                string skillLabel = def.SkillIndex > 0
                    ? $"Kỹ năng: {SkillDatabase.GetSkillName(def.SkillIndex)}"
                    : "Có kỹ năng vũ khí";
                lines.Add((skillLabel, TextBlueOption));
            }

            if (details.HasLuck)
            {
                lines.Add(("May mắn (tỉ lệ thành công Jewel of Soul +25%)", TextBlueOption));
                lines.Add(("May mắn (tỉ lệ sát thương chí mạng +5%)", TextBlueOption));
            }

            if (details.OptionLevel > 0)
            {
                string optLabel = isShield
                    ? $"Tỉ lệ phòng thủ cộng thêm +{details.OptionLevel * 5}"
                    : isStaff
                        ? $"Sát thương phép thuật cộng thêm +{details.OptionLevel * 4}"
                        : def.Group <= 5
                            ? $"Sức tấn công cộng thêm +{details.OptionLevel * 4}"
                            : $"Phòng thủ cộng thêm +{details.OptionLevel * 4}";
                lines.Add((optLabel, TextBlueOption));
            }

            // Excellent options
            if (isExcellent)
            {
                bool isDefenseItem = def.Group >= 6 && def.Group <= 11;
                byte exc = details.ExcellentFlags;
                if (isDefenseItem)
                {
                    if ((exc & 0b0000_0001) != 0) lines.Add(("Tăng lượng Zen rơi ra +30%", TextBlueOption));
                    if ((exc & 0b0000_0010) != 0) lines.Add(("Tỉ lệ phòng thủ +10%", TextBlueOption));
                    if ((exc & 0b0000_0100) != 0) lines.Add(("Phản hồi sát thương +5%", TextBlueOption));
                    if ((exc & 0b0000_1000) != 0) lines.Add(("Giảm sát thương +4%", TextBlueOption));
                    if ((exc & 0b0001_0000) != 0) lines.Add(("Tăng Mana tối đa +4%", TextBlueOption));
                    if ((exc & 0b0010_0000) != 0) lines.Add(("Tăng HP tối đa +4%", TextBlueOption));
                }
                else
                {
                    var excList = ItemDatabase.ParseExcellentOptions(exc);
                    for (int i = 0; i < excList.Count; i++)
                    {
                        lines.Add((TranslateExcellentOption(excList[i]), TextBlueOption));
                    }
                }
            }

            // Ancient indicator
            if (isAncient)
            {
                lines.Add(("Trang bị Thần (Ancient Option)", TextAncient));
            }

            // Repair cost in repair mode
            if (isRepairMode)
            {
                if (ItemPriceCalculator.IsRepairable(item))
                {
                    int repairCost = ItemPriceCalculator.CalculateRepairPrice(item, npcDiscount: NpcShopControl.Instance?.IsRepairShop == true);
                    if (repairCost > 0 && item.Durability < maxDurability)
                        lines.Add(($"Phí sửa: {repairCost:N0} Zen", TextGold));
                }
                else
                {
                    lines.Add(("Không thể sửa vật phẩm này", TextRed));
                }
            }

            // Fallback hint for consumables
            if (!isShopItem && def.IsConsumable() && !def.IsJewel())
            {
                lines.Add(("Chạm nút Dùng để sử dụng", TextGold));
            }

            return lines;
        }

        public static Point MeasureTooltipCardSize(
            SpriteFont? font,
            IReadOnlyList<(string text, Color color)>? lines,
            float textScale,
            int padX,
            int padY,
            int minW,
            int maxW,
            int minH,
            int maxH,
            int reservedBottomHeight = 0)
        {
            int count = lines?.Count ?? 0;
            if (font == null || count == 0)
                return new Point(Math.Clamp(minW, 120, maxW), Math.Clamp(minH + reservedBottomHeight, 60, maxH));

            float lineGap = MathF.Max(2f, textScale * 7f);
            float maxLineW = 0f;
            float totalTextH = 0f;

            for (int i = 0; i < count; i++)
            {
                var (text, _) = lines![i];
                if (string.IsNullOrEmpty(text))
                {
                    totalTextH += font.LineSpacing * textScale * 0.45f;
                    continue;
                }

                bool isTitle = i == 0 || (i == 1 && lines[0].text.StartsWith("Buy Price:", StringComparison.OrdinalIgnoreCase));
                float ls = isTitle ? textScale * 1.12f : textScale;
                Vector2 sz = font.MeasureString(text) * ls;
                if (sz.X > maxLineW)
                    maxLineW = sz.X;
                totalTextH += sz.Y + lineGap;
            }

            int width = Math.Clamp((int)MathF.Ceiling(maxLineW) + padX * 2 + 6, Math.Min(minW, maxW), maxW);
            int height = Math.Clamp((int)MathF.Ceiling(totalTextH) + padY * 2 + reservedBottomHeight, Math.Min(minH, maxH), maxH);
            return new Point(width, height);
        }

        public static void DrawTooltipCard(
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont? font,
            Rectangle cardRect,
            IReadOnlyList<(string text, Color color)>? lines,
            float textScale,
            int padX,
            int padY,
            int reservedBottomHeight = 0)
        {
            if (cardRect.Width <= 0 || cardRect.Height <= 0)
                return;

            // Soft drop shadow
            sb.Draw(pixel, new Rectangle(cardRect.X + 3, cardRect.Y + 4, cardRect.Width, cardRect.Height), Color.Black * 0.48f);

            // Translucent dark slate card background (matches photo-1.png and photo-2.jpg)
            sb.Draw(pixel, cardRect, CardBg);

            // Crisp thin border + subtle top bevel highlight
            sb.Draw(pixel, new Rectangle(cardRect.X, cardRect.Y, cardRect.Width, 1), CardHighlightTop);
            sb.Draw(pixel, new Rectangle(cardRect.X, cardRect.Bottom - 1, cardRect.Width, 1), CardBorder);
            sb.Draw(pixel, new Rectangle(cardRect.X, cardRect.Y, 1, cardRect.Height), CardBorder);
            sb.Draw(pixel, new Rectangle(cardRect.Right - 1, cardRect.Y, 1, cardRect.Height), CardBorder);

            if (font == null || lines == null || lines.Count == 0)
                return;

            float lineGap = MathF.Max(2f, textScale * 7f);
            float maxTextW = MathF.Max(24f, cardRect.Width - padX * 2);
            float maxY = cardRect.Bottom - padY - reservedBottomHeight;
            float y = cardRect.Y + padY;

            for (int i = 0; i < lines.Count; i++)
            {
                var (text, color) = lines[i];
                if (string.IsNullOrEmpty(text))
                {
                    y += font.LineSpacing * textScale * 0.45f;
                    continue;
                }

                bool isPriceHeader = i == 0 && text.StartsWith("Buy Price:", StringComparison.OrdinalIgnoreCase);
                bool isTitle = (i == 0 && !isPriceHeader) || (i == 1 && lines[0].text.StartsWith("Buy Price:", StringComparison.OrdinalIgnoreCase));
                float ls = isTitle ? textScale * 1.12f : textScale;
                Vector2 sz = font.MeasureString(text) * ls;
                if (sz.X > maxTextW && sz.X > 1f)
                {
                    ls *= maxTextW / sz.X;
                    sz = font.MeasureString(text) * ls;
                }

                if (y + sz.Y > maxY + 2f && i > 0)
                    break;

                Vector2 pos = new(MathF.Round(cardRect.X + (cardRect.Width - sz.X) * 0.5f), MathF.Round(y));
                sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.88f, 0f, Vector2.Zero, ls, SpriteEffects.None, 0f);
                if (isTitle)
                {
                    sb.DrawString(font, text, pos + new Vector2(0.6f, 0f), color, 0f, Vector2.Zero, ls, SpriteEffects.None, 0f);
                }
                sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, ls, SpriteEffects.None, 0f);

                y += sz.Y + lineGap;
                if (isTitle)
                    y += 2f;
            }
        }

        public static void DrawFlatButton(
            SpriteBatch sb,
            Texture2D pixel,
            SpriteFont? font,
            Rectangle rect,
            string label,
            bool pressed,
            float textScale,
            bool enabled = true,
            bool isPrimary = false)
        {
            Color bg = !enabled ? ButtonBgDisabled : (pressed ? ButtonBgPressed : ButtonBg);
            Color border = !enabled ? (CardBorder * 0.5f) : (isPrimary ? ButtonBorderPrimary : ButtonBorder);
            Color textColor = !enabled ? (TextMuted * 0.55f) : (isPrimary ? TextGold : TextWhite);

            sb.Draw(pixel, rect, bg);
            sb.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 1), border);
            sb.Draw(pixel, new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1), border * 0.85f);
            sb.Draw(pixel, new Rectangle(rect.X, rect.Y, 1, rect.Height), border);
            sb.Draw(pixel, new Rectangle(rect.Right - 1, rect.Y, 1, rect.Height), border);

            if (font != null && !string.IsNullOrEmpty(label))
            {
                Vector2 sz = font.MeasureString(label) * textScale;
                float fit = sz.X > rect.Width - 10 ? textScale * ((rect.Width - 10) / sz.X) : textScale;
                sz = font.MeasureString(label) * fit;
                Vector2 pos = new(
                    MathF.Round(rect.X + (rect.Width - sz.X) * 0.5f),
                    MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));
                sb.DrawString(font, label, pos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, fit, SpriteEffects.None, 0f);
                sb.DrawString(font, label, pos, textColor, 0f, Vector2.Zero, fit, SpriteEffects.None, 0f);
            }
        }
    }
}
