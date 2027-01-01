using System;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Microsoft.Xna.Framework;

namespace Client.Main.Controls.UI.Game.Common
{
    public static partial class ItemUiHelper
    {
        public static int CalculateRequirement(int baseRequirement, int level, bool isExcellent, int dropLevel)
            => CharacterStatCalculator.CalculateRequiredStat(baseRequirement, level, isExcellent, dropLevel);

        public static bool CanEquipItem(
            ItemDefinition def,
            ItemDatabase.ItemDetails details,
            CharacterState characterState,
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
    }
}
