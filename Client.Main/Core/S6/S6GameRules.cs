#nullable enable
using System;

namespace Client.Main.Core.S6
{
    /// <summary>
    /// Configurable server rates wrapper defaulting to authentic Webzen Season 6 Episode 3 (1x everywhere).
    /// </summary>
    public readonly struct S6RateSettings
    {
        public readonly double ExperienceRate;
        public readonly double MasterExperienceRate;
        public readonly double DropRate;
        public readonly double ZenRate;
        public readonly int ItemDropPercent;
        public readonly int ZenDropPercentOfRemaining;
        public readonly int ExcellentDropDenominator;
        public readonly bool AllowRunWithoutGear;

        public S6RateSettings(
            double experienceRate,
            double masterExperienceRate,
            double dropRate,
            double zenRate,
            int itemDropPercent,
            int zenDropPercentOfRemaining,
            int excellentDropDenominator,
            bool allowRunWithoutGear)
        {
            ExperienceRate = experienceRate;
            MasterExperienceRate = masterExperienceRate;
            DropRate = dropRate;
            ZenRate = zenRate;
            ItemDropPercent = itemDropPercent;
            ZenDropPercentOfRemaining = zenDropPercentOfRemaining;
            ExcellentDropDenominator = excellentDropDenominator;
            AllowRunWithoutGear = allowRunWithoutGear;
        }

        /// <summary>Pure Webzen Season 6 Episode 3 official default rates (1x).</summary>
        public static S6RateSettings WebzenDefault => new(
            experienceRate: S6GameRules.ExperienceRate,
            masterExperienceRate: S6GameRules.MasterExperienceRate,
            dropRate: S6GameRules.DropRate,
            zenRate: S6GameRules.ZenRate,
            itemDropPercent: S6GameRules.ItemDropRatePercent,
            zenDropPercentOfRemaining: S6GameRules.ZenDropPercentOfRemaining,
            excellentDropDenominator: S6GameRules.ExcellentDropDenominator,
            allowRunWithoutGear: S6GameRules.AllowRunWithoutGear);
    }

    /// <summary>
    /// Single source of truth for Webzen MU Online Season 6 Episode 3 core server constants and rates.
    /// Intentionally has zero dependencies on MonoGame, UI, or networking so it can be reused directly in any client/server.
    /// </summary>
    public static class S6GameRules
    {
        // --- Core progression limits (Webzen S6 Ep3) ---
        public const ushort StartingLevel = 1;
        public const ushort StartingLevelUpPoints = 0;
        public const uint StartingZen = 0;
        public const ushort MaxLevel = 400;
        public const ushort MaxMasterLevel = 200;
        public const ushort MarlonQuestLevel = 220;
        public const ushort MasterMonsterMinLevel = 95;
        public const ushort MaxStatValue = ushort.MaxValue;
        public const uint MaxZen = 2_000_000_000u;

        // --- Official 1x rates (Webzen S6 Ep3) ---
        public const double ExperienceRate = 1.0;
        public const double MasterExperienceRate = 1.0;
        public const double DropRate = 1.0;
        public const double ZenRate = 1.0;

        /// <summary>Webzen ItemDropPer = 30 (30% chance a kill rolls an item drop).</summary>
        public const int ItemDropRatePercent = 30;

        /// <summary>Chance to drop Zen when no item drops (~70% of remaining = ~49% overall kills).</summary>
        public const int ZenDropPercentOfRemaining = 70;

        /// <summary>Webzen Excellent drop odds among equipment drops (1 in 2000).</summary>
        public const int ExcellentDropDenominator = 2000;

        // --- Jewel drop rates per 10,000 kills at 1x (total 0.30%) ---
        public const int JewelOfChaosRatePer10k = 12; // 0.12% (min monster Lv 12)
        public const int JewelOfBlessRatePer10k = 8;  // 0.08% (min monster Lv 25)
        public const int JewelOfSoulRatePer10k = 6;   // 0.06% (min monster Lv 30)
        public const int JewelOfLifeRatePer10k = 4;   // 0.04% (min monster Lv 40)

        public const int JewelOfChaosMinMonsterLevel = 12;
        public const int JewelOfBlessMinMonsterLevel = 25;
        public const int JewelOfSoulMinMonsterLevel = 30;
        public const int JewelOfLifeMinMonsterLevel = 40;

        // --- Equipment roll rates (Webzen S6 Ep3) ---
        public const int EquipmentLuckPercent = 25;
        public const int EquipmentSkillPercent = 20;

        // --- Movement enforcement (Webzen S6 Ep3) ---
        /// <summary>Strict Webzen rule: running requires MG/DL/RF, boots+5 (ground), gloves+5 (underwater), or mount/wings.</summary>
        public const bool AllowRunWithoutGear = false;

        // --- Jewel & Chaos Machine success rates (Webzen S6 Ep3, %) ---
        public const int JewelOfBlessSuccessPercent = 100;
        public const int JewelOfSoulSuccessPercent = 50;
        public const int JewelOfSoulLuckBonusPercent = 25;
        public const int JewelOfLifeSuccessPercent = 50;

        public static int GetChaosUpgradeBaseSuccessPercent(int targetLevel) => targetLevel switch
        {
            10 => 60,
            11 => 60,
            12 => 50,
            13 => 50,
            14 => 40,
            15 => 40,
            _ => 0
        };

        public static int GetChaosUpgradeSuccessPercent(int targetLevel, bool hasLuck)
        {
            int rate = GetChaosUpgradeBaseSuccessPercent(targetLevel);
            if (rate <= 0)
                return 0;

            if (hasLuck)
                rate += 25;

            int cap = targetLevel <= 11 ? 85 : 75;
            return Math.Min(cap, rate);
        }

        public static uint ClampAddZen(uint currentZen, uint amountToAdd)
        {
            ulong sum = (ulong)currentZen + amountToAdd;
            return sum >= MaxZen ? MaxZen : (uint)sum;
        }
    }
}
