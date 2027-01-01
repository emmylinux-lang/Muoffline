#nullable enable
using System;

namespace Client.Main.Core.S6
{
    /// <summary>
    /// Authentic Webzen Season 6 Episode 3 PvM combat formulas: hit/miss, damage reduction,
    /// potion recovery percentages, and durability wear thresholds.
    /// Zero dependencies on MonoGame, UI, or networking.
    /// </summary>
    public static class S6CombatRules
    {
        public const int WeaponDurabilityHitInterval = 6;
        public const int ArmorDurabilityHitInterval = 5;

        /// <summary>
        /// Standard Webzen Season 6 PvM hit chance check (AttackRate vs DefenseRate).
        /// If DefenseRate &gt;= AttackRate, minimum hit chance is 5% (95% Miss).
        /// Otherwise miss chance = (DefenseRate * 100) / AttackRate.
        /// </summary>
        public static int CalculateHitChancePercent(int attackRate, int defenseRate)
        {
            if (attackRate <= 0)
                return 5;

            if (defenseRate <= 0)
                return 100;

            if (defenseRate >= attackRate)
                return 5;

            int missPercent = (defenseRate * 100) / attackRate;
            return Math.Clamp(100 - missPercent, 5, 100);
        }

        public static bool RollHit(int attackRate, int defenseRate, Random? rng = null)
        {
            rng ??= Random.Shared;
            int hitChance = CalculateHitChancePercent(attackRate, defenseRate);
            return rng.Next(100) < hitChance;
        }

        /// <summary>
        /// Standard Webzen Season 6 damage reduction: max(floor, rawDamage - defense / 2),
        /// where PvM floor is max(1, attackerLevel / 10).
        /// </summary>
        public static int CalculatePvMDamageReduction(int rawDamage, int targetDefense, int attackerLevel)
        {
            int safeRaw = Math.Max(1, rawDamage);
            int reduced = safeRaw - Math.Max(0, targetDefense) / 2;
            int floor = Math.Max(1, attackerLevel / 10);
            return Math.Max(floor, reduced);
        }

        /// <summary>Rolls a monster hit against a player using authentic Webzen S6 damage range and defense reduction.</summary>
        public static int RollMonsterDamage(int minDamage, int maxDamage, int playerDefense, int monsterLevel, Random? rng = null)
        {
            rng ??= Random.Shared;
            int lo = Math.Max(1, Math.Min(minDamage, maxDamage));
            int hi = Math.Max(lo, maxDamage);
            int raw = lo == hi ? lo : rng.Next(lo, hi + 1);
            return CalculatePvMDamageReduction(raw, playerDefense, monsterLevel);
        }

        /// <summary>
        /// Webzen Season 6 healing potion HP restore percentage (group 14):
        /// Apple (0) = 10%, Small (1) = 20%, Medium (2) = 30%, Large (3) = 40%.
        /// </summary>
        public static int GetHealingPotionPercent(byte group, short number)
        {
            if (group != 14)
                return 0;

            return number switch
            {
                0 => 10, // Apple
                1 => 20, // Small Healing Potion
                2 => 30, // Medium Healing Potion
                3 => 40, // Large Healing Potion
                _ => 0
            };
        }

        /// <summary>
        /// Webzen Season 6 mana potion MP restore percentage (group 14):
        /// Small (4) = 20%, Medium (5) = 30%, Large (6) = 40%.
        /// </summary>
        public static int GetManaPotionPercent(byte group, short number)
        {
            if (group != 14)
                return 0;

            return number switch
            {
                4 => 20, // Small Mana Potion
                5 => 30, // Medium Mana Potion
                6 => 40, // Large Mana Potion
                _ => 0
            };
        }

        public static uint CalculatePotionRestoreAmount(uint maxResource, int percent)
        {
            if (maxResource == 0 || percent <= 0)
                return 0;

            ulong amount = (ulong)maxResource * (ulong)percent / 100UL;
            return (uint)Math.Max(1UL, Math.Min(uint.MaxValue, amount));
        }
    }
}
