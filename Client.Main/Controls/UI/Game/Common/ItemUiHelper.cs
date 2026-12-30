using System;
using System.Collections.Generic;
using Client.Main.Core.Utilities;
using Client.Main.Models;
using Client.Main.Controls.UI.Game.Inventory;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Client.Main.Content;
using Client.Main;

namespace Client.Main.Controls.UI.Game.Common
{
    public readonly struct ItemGlowPalette
    {
        public ItemGlowPalette(Color normal, Color magic, Color excellent, Color ancient, Color legendary)
        {
            Normal = normal;
            Magic = magic;
            Excellent = excellent;
            Ancient = ancient;
            Legendary = legendary;
        }

        public Color Normal { get; }
        public Color Magic { get; }
        public Color Excellent { get; }
        public Color Ancient { get; }
        public Color Legendary { get; }
    }

    public readonly record struct ItemTooltipRowStyle(bool Bold, Color? Background);

    public sealed class ItemTooltipLines : List<(string text, Color color)>
    {
        private readonly List<ItemTooltipRowStyle> _styles = new();

        internal void Add(string text, Color color, ItemTooltipRowStyle style)
        {
            Add((text, color));
            while (_styles.Count < Count - 1) _styles.Add(default);
            _styles.Add(style);
        }

        public ItemTooltipRowStyle GetStyle(int index)
            => index >= 0 && index < _styles.Count ? _styles[index] : default;

        public static ItemTooltipRowStyle StyleOf(IReadOnlyList<(string Text, Color Color)> lines, int index)
            => lines is ItemTooltipLines l ? l.GetStyle(index) : default;
    }

    public static class ItemUiHelper
    {
        /// <summary>
        /// Calculates max durability based on item level, excellent, and ancient options.
        /// Formula from ZzzInventory.cpp:CalcMaxDurability()
        /// </summary>
        public static int CalculateMaxDurability(ItemDefinition def, ItemDatabase.ItemDetails details, bool isStaff)
        {
            // Start with base durability (staffs use MagicDurability, others use BaseDurability)
            int maxDur = isStaff ? def.MagicDurability : def.BaseDurability;

            // Add level bonuses
            int level = details.Level;
            for (int i = 0; i < level; i++)
            {
                if (i >= 14)      // Level 15
                    maxDur = Math.Min(maxDur + 8, 255);
                else if (i >= 13) // Level 14
                    maxDur = Math.Min(maxDur + 7, 255);
                else if (i >= 12) // Level 13
                    maxDur += 6;
                else if (i >= 11) // Level 12
                    maxDur += 5;
                else if (i >= 10) // Level 11
                    maxDur += 4;
                else if (i >= 9)  // Level 10
                    maxDur += 3;
                else if (i >= 4)  // Level 5-9
                    maxDur += 2;
                else              // Level 1-4
                    maxDur++;
            }

            // Ancient items: +20 durability
            if (details.IsAncient)
            {
                maxDur += 20;
            }
            // Excellent items (non-wings): +15 durability
            else if (details.IsExcellent && def.Group != 12) // Group 12 = Wings
            {
                maxDur += 15;
            }

            return Math.Min(maxDur, 255);
        }

        /// <summary>
        /// Calculates damage with level, excellent, and optional Additional Option bonuses (delegates to CharacterStatCalculator).
        /// </summary>
        public static (int min, int max) CalculateDamageWithLevel(int baseMin, int baseMax, int level, bool isExcellent, int dropLevel, int optionLevel = 0)
            => CharacterStatCalculator.CalculateEquipmentDamageBonus(baseMin, baseMax, level, optionLevel, isExcellent, dropLevel);

        /// <summary>
        /// Calculates defense with level, excellent, and optional Additional Option bonuses (delegates to CharacterStatCalculator).
        /// </summary>
        public static int CalculateDefenseWithLevel(int baseDefense, int level, bool isShield, bool isExcellent, int dropLevel, int optionLevel = 0)
            => CharacterStatCalculator.CalculateEquipmentDefenseBonus(baseDefense, level, optionLevel, isShield, isExcellent, dropLevel);

        /// <summary>
        /// Calculates requirements with level and excellent bonuses (delegates to CharacterStatCalculator).
        /// </summary>
        public static int CalculateRequirement(int baseRequirement, int level, bool isExcellent, int dropLevel)
            => CharacterStatCalculator.CalculateRequiredStat(baseRequirement, level, isExcellent, dropLevel);

        public static bool CanEquipItem(
            ItemDefinition def,
            ItemDatabase.ItemDetails details,
            Core.Client.CharacterState characterState,
            out string reason)
        {
            reason = string.Empty;
            if (def == null)
            {
                reason = "Dữ liệu vật phẩm không hợp lệ.";
                return false;
            }

            if (characterState == null)
                return true;

            if (def.AllowedClasses != null && def.AllowedClasses.Count > 0)
            {
                if (!CharacterClassDatabase.IsClassAllowed(def.AllowedClasses, characterState.Class))
                {
                    string className = CharacterClassDatabase.GetClassName(characterState.Class);
                    reason = $"Nhân vật {className} không thể mặc vật phẩm này.";
                    return false;
                }
            }

            if (def.RequiredLevel > 0 && characterState.Level < def.RequiredLevel)
            {
                reason = $"Không đủ cấp (cần Lv {def.RequiredLevel}).";
                return false;
            }

            bool isExc = details.IsExcellent;
            if (def.RequiredStrength > 0)
            {
                int reqStr = CalculateRequirement(def.RequiredStrength, details.Level, isExc, def.DropLevel);
                if (characterState.TotalStrength < reqStr)
                {
                    reason = $"Không đủ Sức mạnh (cần {reqStr}).";
                    return false;
                }
            }

            if (def.RequiredDexterity > 0)
            {
                int reqDex = CalculateRequirement(def.RequiredDexterity, details.Level, isExc, def.DropLevel);
                if (characterState.TotalAgility < reqDex)
                {
                    reason = $"Không đủ Nhanh nhẹn (cần {reqDex}).";
                    return false;
                }
            }

            if (def.RequiredVitality > 0)
            {
                int reqVit = CalculateRequirement(def.RequiredVitality, details.Level, isExc, def.DropLevel);
                if (characterState.TotalVitality < reqVit)
                {
                    reason = $"Không đủ Thể lực (cần {reqVit}).";
                    return false;
                }
            }

            if (def.RequiredEnergy > 0)
            {
                int reqEne = CharacterStatCalculator.CalculateRequiredEnergy(def.RequiredEnergy, details.Level, def.DropLevel);
                if (characterState.TotalEnergy < reqEne)
                {
                    reason = $"Không đủ Năng lượng (cần {reqEne}).";
                    return false;
                }
            }

            if (def.RequiredCommand > 0)
            {
                int reqCmd = CalculateRequirement(def.RequiredCommand, details.Level, isExc, def.DropLevel);
                if (characterState.TotalLeadership < reqCmd)
                {
                    reason = $"Không đủ Mệnh lệnh (cần {reqCmd}).";
                    return false;
                }
            }

            return true;
        }

        public static Color GetItemGlowColor(InventoryItem item, ItemGlowPalette palette)
        {
            if (item?.Details is null)
                return palette.Normal;

            if (item.Details.IsExcellent) return palette.Excellent;
            if (item.Details.IsAncient) return palette.Ancient;
            if (item.Details.Level >= 9) return palette.Legendary;
            if (item.Details.Level >= 5) return palette.Magic;
            return palette.Normal;
        }

        public static void DrawItemGlow(SpriteBatch spriteBatch, Texture2D pixel, Rectangle rect, Color color, int glowSize = 4)
        {
            if (spriteBatch == null || pixel == null) return;

            for (int i = glowSize; i > 0; i--)
            {
                float alpha = (float)(glowSize - i + 1) / glowSize * 0.6f;
                Color layerColor = color * alpha;

                var glowRect = new Rectangle(rect.X - i, rect.Y - i, rect.Width + i * 2, rect.Height + i * 2);

                spriteBatch.Draw(pixel, new Rectangle(glowRect.X, glowRect.Y, glowRect.Width, 1), layerColor);
                spriteBatch.Draw(pixel, new Rectangle(glowRect.X, glowRect.Bottom - 1, glowRect.Width, 1), layerColor);
                spriteBatch.Draw(pixel, new Rectangle(glowRect.X, glowRect.Y, 1, glowRect.Height), layerColor);
                spriteBatch.Draw(pixel, new Rectangle(glowRect.Right - 1, glowRect.Y, 1, glowRect.Height), layerColor);
            }
        }

        public static Color GetItemNameColor(InventoryItem item, int maxDurability)
        {
            if (item == null)
                return Color.White;

            if (maxDurability > 0 && item.Durability == 0)
                return new Color(255, 90, 90);

            var details = item.Details;
            if (details.IsAncient)
                return new Color(0, 255, 160);
            if (details.IsExcellent)
                return new Color(110, 255, 110);
            if (details.Level >= 7)
                return new Color(255, 210, 80);
            if (details.Level > 0 || details.HasBlueOptions)
                return new Color(130, 190, 255);
            return Color.White;
        }

        public static List<(string text, Color color)> BuildTooltipLines(InventoryItem item, Client.Main.Core.Utilities.ItemTooltip.ItemTooltipContext context)
            => BuildTooltipLines(item);

        public static List<(string text, Color color)> BuildTooltipLines(InventoryItem item)
        {
            var lines = new List<(string, Color)>();
            if (item?.Definition == null)
                return lines;

            var details = item.Details;
            var def = item.Definition;
            int itemLevel = details.Level;
            bool isExcellent = details.IsExcellent;
            bool isStaff = def.Group == 5;
            bool isShield = def.Group == 6;

            int maxDurability = CalculateMaxDurability(def, details, isStaff);
            bool isBroken = maxDurability > 0 && item.Durability == 0;

            var characterState = MuGame.Network?.GetCharacterState();

            string name = isExcellent ? $"Excellent {def.Name}"
                        : details.IsAncient ? $"Ancient {def.Name}"
                        : def.Name;

            if (itemLevel > 0)
                name += $" +{itemLevel}";
            if (isBroken)
                name += " [HỎNG]";

            lines.Add((name, GetItemNameColor(item, maxDurability)));

            // Physical damage (all weapons including staffs)
            if (def.DamageMin > 0 || def.DamageMax > 0)
            {
                var (dmgMin, dmgMax) = CharacterStatCalculator.CalculateEquipmentDamageBonus(
                    def.DamageMin, def.DamageMax, itemLevel, isStaff ? 0 : details.OptionLevel, isExcellent, def.DropLevel);

                // Staffs have special physical damage display: DamageMin / 2 + Level * 2
                if (isStaff)
                {
                    dmgMin = dmgMin / 2 + itemLevel * 2;
                    dmgMax = 0;
                }

                string dmgType = def.TwoHanded ? "Two-hand" : "One-hand";
                if (dmgMax > 0)
                    lines.Add(($"{dmgType} Damage : {dmgMin} ~ {dmgMax}", Color.Orange));
                else
                    lines.Add(($"{dmgType} Damage : {dmgMin}", Color.Orange));
            }

            // Wizard damage (for staffs and other magic weapons)
            if (def.MagicPower > 0)
            {
                int magicTotal = CharacterStatCalculator.CalculateEquipmentMagicDamageBonus(
                    def.MagicPower, itemLevel, details.OptionLevel, isExcellent, def.DropLevel);
                lines.Add(($"Wizardry Damage : +{magicTotal}", new Color(150, 200, 255)));
            }

            // Defense
            if (def.Defense > 0)
            {
                int defense = CharacterStatCalculator.CalculateEquipmentDefenseBonus(
                    def.Defense, itemLevel, details.OptionLevel, isShield, isExcellent, def.DropLevel);
                lines.Add(($"Defense     : {defense}", Color.Orange));
            }

            int totalDefRate = CharacterStatCalculator.CalculateEquipmentDefenseRateBonus(
                def.DefenseRate, details.OptionLevel, isShield);
            if (totalDefRate > 0)
                lines.Add(($"Defense Rate: {totalDefRate}", Color.Orange));

            if (def.AttackSpeed > 0)
            {
                bool hasExcSpeed = (details.ExcellentFlags & 0b0000_1000) != 0;
                string speedLine = hasExcSpeed
                    ? $"Attack Speed: {def.AttackSpeed + 7} (+7 Exc)"
                    : $"Attack Speed: {def.AttackSpeed}";
                lines.Add((speedLine, Color.Orange));
            }

            // Movement speed for boots/gloves
            if (def.WalkSpeed > 0)
            {
                lines.Add(($"Movement Speed : {def.WalkSpeed}", new Color(100, 255, 100)));
            }

            // Only show durability if item has durability (maxDurability > 0)
            // This excludes jewels, scrolls, and other items without durability
            if (maxDurability > 0)
            {
                if (isBroken)
                    lines.Add(($"Durability : 0/{maxDurability} (HỎNG - mất tác dụng)", new Color(255, 90, 90)));
                else
                    lines.Add(($"Durability : {item.Durability}/{maxDurability}", item.Durability * 4 <= maxDurability ? new Color(255, 165, 80) : Color.Silver));
            }

            if (def.RequiredLevel > 0)
            {
                Color color = (characterState != null && characterState.Level >= def.RequiredLevel) ? Color.LightGray : Color.Red;
                lines.Add(($"Required Level   : {def.RequiredLevel}", color));
            }

            // Requirements with level/excellent bonuses
            if (def.RequiredStrength > 0)
            {
                int reqStr = CalculateRequirement(def.RequiredStrength, itemLevel, isExcellent, def.DropLevel);
                Color color = (characterState != null && characterState.TotalStrength >= reqStr) ? Color.LightGray : Color.Red;
                lines.Add(($"Required Strength: {reqStr}", color));
            }
            if (def.RequiredDexterity > 0)
            {
                int reqDex = CalculateRequirement(def.RequiredDexterity, itemLevel, isExcellent, def.DropLevel);
                Color color = (characterState != null && characterState.TotalAgility >= reqDex) ? Color.LightGray : Color.Red;
                lines.Add(($"Required Agility : {reqDex}", color));
            }
            if (def.RequiredVitality > 0)
            {
                int reqVit = CalculateRequirement(def.RequiredVitality, itemLevel, isExcellent, def.DropLevel);
                Color color = (characterState != null && characterState.TotalVitality >= reqVit) ? Color.LightGray : Color.Red;
                lines.Add(($"Required Vitality: {reqVit}", color));
            }
            if (def.RequiredEnergy > 0)
            {
                int reqEne = CharacterStatCalculator.CalculateRequiredEnergy(def.RequiredEnergy, itemLevel, def.DropLevel);
                Color color = (characterState != null && characterState.TotalEnergy >= reqEne) ? Color.LightGray : Color.Red;
                lines.Add(($"Required Energy  : {reqEne}", color));
            }
            if (def.RequiredCommand > 0)
            {
                int reqCmd = CalculateRequirement(def.RequiredCommand, itemLevel, isExcellent, def.DropLevel);
                Color color = (characterState != null && characterState.TotalLeadership >= reqCmd) ? Color.LightGray : Color.Red;
                lines.Add(($"Required Command : {reqCmd}", color));
            }

            if (def.AllowedClasses != null)
            {
                foreach (var cls in def.AllowedClasses)
                    lines.Add(($"Can be equipped by {cls}", Color.LightGray));

                bool canEquip = characterState != null && CharacterClassDatabase.IsClassAllowed(def.AllowedClasses, characterState.Class);
                if (!canEquip)
                {
                    var className = characterState != null ? CharacterClassDatabase.GetClassName(characterState.Class) : "Unknown";
                    lines.Add(($"This item cannot be equipped by {className}", Color.Red));
                }
            }

            if (details.OptionLevel > 0)
            {
                string optLabel = isShield
                    ? $"Additional Defense Rate : +{details.OptionLevel * 5}"
                    : isStaff
                        ? $"Additional Wizardry Dmg : +{details.OptionLevel * 4}"
                        : def.Group <= 5
                            ? $"Additional Damage : +{details.OptionLevel * 4}"
                            : $"Additional Defense : +{details.OptionLevel * 4}";
                lines.Add((optLabel, new Color(80, 255, 80)));
            }

            if (details.HasLuck) lines.Add(("+Luck  (Crit +5 %, Jewel +25 %)", Color.CornflowerBlue));
            if (details.HasSkill)
            {
                string skillLabel = def.SkillIndex > 0
                    ? $"+Skill: {SkillDatabase.GetSkillName(def.SkillIndex)}"
                    : "+Skill (Right mouse click - skill)";
                lines.Add((skillLabel, Color.CornflowerBlue));
            }

            if (isExcellent)
            {
                foreach (var option in ItemDatabase.ParseExcellentOptions(details.ExcellentFlags))
                    lines.Add(($"+{option}", new Color(128, 255, 128)));
            }

            if (details.IsAncient)
                lines.Add(("Ancient Option", new Color(0, 255, 128)));

            // Show "Right-click to use" for consumables (potions, scrolls), but not for jewels
            if (def.IsConsumable() && !def.IsJewel())
                lines.Add(("Right-click to use", new Color(255, 215, 0)));

            // Add repair cost if in repair mode
            var npcShop = NpcShopControl.Instance;
            if (npcShop != null && npcShop.Visible && npcShop.IsRepairMode)
            {
                if (Core.Utilities.ItemPriceCalculator.IsRepairable(item))
                {
                    int repairCost = Core.Utilities.ItemPriceCalculator.CalculateRepairPrice(item, npcDiscount: true);
                    if (repairCost > 0 && item.Durability < maxDurability)
                    {
                        lines.Add(($"Repair Cost: {repairCost} Zen", new Color(212, 175, 85)));
                    }
                }
                else
                {
                    lines.Add(("Cannot be repaired", new Color(255, 100, 100)));
                }
            }

            return lines;
        }

        [ThreadStatic] private static Core.Utilities.ItemTooltip.SourceItemTooltip t_sourceTooltip;
        [ThreadStatic] private static List<(string text, Color color)> t_cachedSourceLines;
        [ThreadStatic] private static (InventoryItem Item, int Durability, int StateHash) t_cachedSourceKey;

        /// <summary>RGB of a TEXT_COLOR_* value as RenderTipTextList sets it (ZzzInventory.cpp:385-443).</summary>
        public static Color GetSourceTextColor(int textColor) => textColor switch
        {
            Core.Utilities.ItemTooltip.SourceConstants.TEXT_COLOR_BLUE => new Color(0.5f, 0.7f, 1f),
            Core.Utilities.ItemTooltip.SourceConstants.TEXT_COLOR_GRAY => new Color(0.4f, 0.4f, 0.4f),
            Core.Utilities.ItemTooltip.SourceConstants.TEXT_COLOR_GREEN_BLUE => new Color(0, 255, 0),
            Core.Utilities.ItemTooltip.SourceConstants.TEXT_COLOR_RED => new Color(1f, 0.2f, 0.1f),
            Core.Utilities.ItemTooltip.SourceConstants.TEXT_COLOR_YELLOW => new Color(1f, 0.8f, 0.1f),
            Core.Utilities.ItemTooltip.SourceConstants.TEXT_COLOR_GREEN => new Color(0.1f, 1f, 0.5f),
            Core.Utilities.ItemTooltip.SourceConstants.TEXT_COLOR_PURPLE => new Color(1f, 0.1f, 1f),
            Core.Utilities.ItemTooltip.SourceConstants.TEXT_COLOR_REDPURPLE => new Color(0.8f, 0.5f, 0.8f),
            Core.Utilities.ItemTooltip.SourceConstants.TEXT_COLOR_VIOLET => new Color(0.7f, 0.4f, 1f),
            Core.Utilities.ItemTooltip.SourceConstants.TEXT_COLOR_ORANGE => new Color(0.9f, 0.42f, 0.04f),
            _ => Color.White,
        };

        /// <summary>
        /// Builds authentic Season 6 tooltip lines (Exl, Luck, Skill, Ancient Set, Harmony, Socket, durability, requirements)
        /// using the ported <see cref="Core.Utilities.ItemTooltip.SourceItemTooltip"/> engine, falling back to
        /// <see cref="BuildTooltipLines"/> if no source rows are produced.
        /// </summary>
        public static List<(string text, Color color)> BuildSourceTooltipLines(InventoryItem item)
        {
            if (item?.Definition == null)
                return new List<(string, Color)>();

            var state = MuGame.Network?.GetCharacterState();
            int heroHash = state == null
                ? 0
                : HashCode.Combine(
                    state.Level,
                    (int)state.Class,
                    state.TotalStrength,
                    state.TotalAgility,
                    state.TotalEnergy,
                    state.TotalVitality,
                    state.TotalLeadership,
                    state.InventoryZen);

            var key = (item, item.Durability, heroHash);
            if (t_cachedSourceLines != null && t_cachedSourceLines.Count > 0 && t_cachedSourceKey.Equals(key))
                return new List<(string text, Color color)>(t_cachedSourceLines);

            try
            {
                t_sourceTooltip ??= new Core.Utilities.ItemTooltip.SourceItemTooltip();
                var ctx = new Core.Utilities.ItemTooltip.ItemTooltipContext
                {
                    Type = Core.Utilities.ItemTooltip.ItemTooltipType.Inventory,
                    Character = state,
                    NpcShopOpen = NpcShopControl.Instance?.Visible == true,
                };
                var sourceLines = t_sourceTooltip.Build(item, ctx);
                if (sourceLines != null && sourceLines.Count > 0)
                {
                    var result = new List<(string text, Color color)>(sourceLines.Count);
                    int start = sourceLines[0].Text.Length == 0 ? 1 : 0;
                    for (int i = start; i < sourceLines.Count; i++)
                    {
                        var row = sourceLines[i];
                        result.Add((row.Text, GetSourceTextColor(row.TextColor)));
                    }

                    if (result.Count > 0)
                    {
                        t_cachedSourceLines = result;
                        t_cachedSourceKey = key;
                        return new List<(string text, Color color)>(result);
                    }
                }
            }
            catch
            {
                // Fall back to existing tooltip builder if any S6 table is missing or malformed.
            }

            var fallback = BuildTooltipLines(item);
            if (fallback.Count > 0)
            {
                t_cachedSourceLines = fallback;
                t_cachedSourceKey = key;
                return new List<(string text, Color color)>(fallback);
            }
            return fallback;
        }
    }
}
