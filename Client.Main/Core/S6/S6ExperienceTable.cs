#nullable enable
using System;

namespace Client.Main.Core.S6
{
    /// <summary>
    /// Exact Webzen MU Online Season 6 Episode 3 experience tables and PvM EXP formulas.
    /// Zero dependencies on MonoGame, UI, or networking.
    /// </summary>
    public static class S6ExperienceTable
    {
        /// <summary>
        /// Cumulative EXP required to reach <paramref name="targetLevel"/> (1..401).
        /// Level 1 = 0, Level 2 = 100, Level 3 = 440, Level 400 = 3,822,148,080,
        /// Level 401 (Webzen Lv.400 next-EXP display / Master baseline) = 3,892,250,000.
        /// </summary>
        public static ulong GetCumulativeExpForLevel(int targetLevel)
        {
            if (targetLevel <= 1)
                return 0UL;

            int clamped = Math.Min(targetLevel, S6GameRules.MaxLevel + 1);
            ulong prev = (ulong)(clamped - 1);
            ulong exp = (prev + 9UL) * prev * prev * 10UL;
            if (clamped > 256)
            {
                ulong extra = (ulong)(clamped - 256);
                exp += (extra + 9UL) * extra * extra * 1000UL;
            }

            return exp;
        }

        /// <summary>
        /// Cumulative EXP threshold needed to advance past <paramref name="currentLevel"/>.
        /// Matches CharacterState.ExperienceForNextLevel semantics (at Lv.400 returns 3,892,250,000).
        /// </summary>
        public static ulong GetRequiredExpForNextLevel(ushort currentLevel)
        {
            int nextLevel = Math.Clamp(currentLevel + 1, 2, S6GameRules.MaxLevel + 1);
            return Math.Max(100UL, GetCumulativeExpForLevel(nextLevel));
        }

        /// <summary>Delta EXP needed to advance from <paramref name="currentLevel"/> to <paramref name="currentLevel"/> + 1.</summary>
        public static ulong GetDeltaExpForLevel(ushort currentLevel)
        {
            if (currentLevel >= S6GameRules.MaxLevel)
                return 0UL;

            int lvl = Math.Max(1, (int)currentLevel);
            ulong cur = GetCumulativeExpForLevel(lvl);
            ulong next = GetCumulativeExpForLevel(lvl + 1);
            return next > cur ? next - cur : 0UL;
        }

        /// <summary>
        /// Exact Webzen Season 6 cumulative Master Level EXP table (Master Level 0..200).
        /// Formula: (((x + 9) * x * x * 10) + ((x - 255 + 9) * (x - 255)^2 * 1000) - 3,892,250,000) / 2, where x = 400 + ML.
        /// </summary>
        public static ulong GetCumulativeMasterExpForLevel(int targetMasterLevel)
        {
            if (targetMasterLevel <= 0)
                return 0UL;

            int ml = Math.Min(targetMasterLevel, S6GameRules.MaxMasterLevel);
            ulong x = (ulong)(S6GameRules.MaxLevel + ml);
            ulong high = x - 255UL;
            ulong total400 = GetCumulativeExpForLevel(S6GameRules.MaxLevel + 1);
            ulong raw = (x + 9UL) * x * x * 10UL + (high + 9UL) * high * high * 1000UL;
            if (raw <= total400)
                return 0UL;

            return (raw - total400) / 2UL;
        }

        /// <summary>Cumulative Master EXP threshold needed to advance past <paramref name="currentMasterLevel"/>.</summary>
        public static ulong GetRequiredMasterExpForNextLevel(ushort currentMasterLevel)
        {
            if (currentMasterLevel >= S6GameRules.MaxMasterLevel)
                return GetCumulativeMasterExpForLevel(S6GameRules.MaxMasterLevel);

            return Math.Max(1UL, GetCumulativeMasterExpForLevel(currentMasterLevel + 1));
        }

        /// <summary>
        /// Standard Webzen Season 6 solo PvM monster EXP formula (gObjMonsterExpSingle).
        /// Applies authentic level-difference scaling and server EXP rate (default 1.0x).
        /// </summary>
        public static ulong CalculateMonsterExperience(
            int monsterLevel,
            int playerLevel,
            double expRate = S6GameRules.ExperienceRate)
        {
            if (monsterLevel <= 0 || expRate <= 0.0)
                return 0UL;

            int safePlayerLevel = Math.Max(1, playerLevel);
            // Webzen caps effective monster level advantage at playerLevel + 10 for normal leveling.
            int effectiveMonsterLevel = Math.Min(monsterLevel, safePlayerLevel + 10);

            int levelSum = effectiveMonsterLevel + 25;
            double exp = (levelSum * (double)effectiveMonsterLevel) / 3.0;

            if (effectiveMonsterLevel >= 65)
            {
                exp += (effectiveMonsterLevel - 64) * (effectiveMonsterLevel / 4.0);
            }

            // Penalty when player outlevels monster by more than 10 levels (standard S6 curve).
            if (monsterLevel + 10 < safePlayerLevel)
            {
                exp = exp * (monsterLevel + 10) / safePlayerLevel;
            }

            if (exp < 1.0)
                exp = 1.0;

            double scaled = exp * expRate;
            return scaled >= 1.0 ? (ulong)Math.Floor(scaled) : 1UL;
        }

        /// <summary>
        /// Webzen Season 6 Master Level monster EXP.
        /// Monsters below Level 95 grant 0 Master EXP.
        /// </summary>
        public static ulong CalculateMasterMonsterExperience(
            int monsterLevel,
            int playerTotalLevel,
            double masterExpRate = S6GameRules.MasterExperienceRate)
        {
            if (monsterLevel < S6GameRules.MasterMonsterMinLevel || masterExpRate <= 0.0)
                return 0UL;

            int safeTotal = Math.Max(S6GameRules.MaxLevel, playerTotalLevel);
            int levelSum = monsterLevel + 25;
            double exp = (levelSum * (double)monsterLevel) / 3.0;
            if (monsterLevel >= 65)
                exp += (monsterLevel - 64) * (monsterLevel / 4.0);

            if (monsterLevel + 20 < safeTotal - S6GameRules.MaxLevel + 100)
            {
                int numerator = Math.Max(1, monsterLevel);
                exp = exp * numerator / 120.0;
            }

            double scaled = exp * masterExpRate;
            return scaled >= 1.0 ? (ulong)Math.Floor(scaled) : 0UL;
        }
    }
}
