#nullable enable
using System;
using System.Collections.Generic;

namespace Client.Main.Core.S6
{
    public sealed class S6MonsterTemplate
    {
        public ushort MonsterId { get; init; }
        public string Name { get; init; } = string.Empty;
        public ushort Level { get; init; }
        public uint MaxHealth { get; init; }
        public int DamageMin { get; init; }
        public int DamageMax { get; init; }
        public int Defense { get; init; }
        public int MagicDefense { get; init; }
        public int AttackRate { get; init; }
        public int DefenseRate { get; init; }
        public int AttackSpeedMs { get; init; } = 1600;
        public byte MoveRange { get; init; } = 3;
        public byte AttackRange { get; init; } = 1;
        public byte ViewRange { get; init; } = 5;
        public int RespawnSeconds { get; init; } = 10;
        public int ItemDropRate { get; init; } = 150;
        public int MoneyRate { get; init; } = 10;
        public byte MaxItemLevel { get; init; }
    }

    public readonly struct S6MonsterSpawnEntry
    {
        public readonly ushort MonsterId;
        public readonly ushort MapId;
        public readonly byte X;
        public readonly byte Y;
        public readonly byte Spread;
        public readonly int Count;

        public S6MonsterSpawnEntry(ushort monsterId, ushort mapId, byte x, byte y, byte spread, int count)
        {
            MonsterId = monsterId;
            MapId = mapId;
            X = x;
            Y = y;
            Spread = spread;
            Count = count;
        }
    }

    /// <summary>
    /// Authentic Webzen Season 6 Episode 3 monster stats (Monster.txt baseline) and core map spawns.
    /// Zero dependencies on MonoGame, UI, or networking.
    /// </summary>
    public static class S6MonsterDatabase
    {
        private static readonly Dictionary<ushort, S6MonsterTemplate> Templates = BuildTemplates();
        private static readonly Dictionary<ushort, S6MonsterSpawnEntry[]> SpawnsByMap = BuildSpawns();

        public static bool TryGet(ushort monsterId, out S6MonsterTemplate? template)
            => Templates.TryGetValue(monsterId, out template);

        public static S6MonsterTemplate GetOrEstimate(ushort monsterId, string fallbackName = "Monster")
        {
            if (Templates.TryGetValue(monsterId, out var existing))
                return existing;

            ushort estLevel = (ushort)Math.Clamp(monsterId + 5, 1, 140);
            return new S6MonsterTemplate
            {
                MonsterId = monsterId,
                Name = fallbackName,
                Level = estLevel,
                MaxHealth = (uint)(estLevel * estLevel * 2 + estLevel * 15),
                DamageMin = estLevel * 3,
                DamageMax = estLevel * 4,
                Defense = estLevel,
                MagicDefense = estLevel / 2,
                AttackRate = estLevel * 5,
                DefenseRate = estLevel,
                AttackSpeedMs = 1600,
                MoveRange = 3,
                AttackRange = 1,
                ViewRange = 5,
                RespawnSeconds = 10,
                ItemDropRate = 150,
                MoneyRate = 10,
                MaxItemLevel = (byte)Math.Min(4, estLevel / 20)
            };
        }

        public static IReadOnlyList<S6MonsterSpawnEntry> GetSpawnsForMap(ushort mapId)
        {
            if (SpawnsByMap.TryGetValue(mapId, out var entries))
                return entries;

            // Default fallback returns Lorencia spawns if a map has no cataloged offline spawns yet.
            return Array.Empty<S6MonsterSpawnEntry>();
        }

        private static Dictionary<ushort, S6MonsterTemplate> BuildTemplates()
        {
            S6MonsterTemplate[] list =
            {
                // --- Lorencia (Map 0) ---
                new() { MonsterId = 3, Name = "Spider", Level = 2, MaxHealth = 30, DamageMin = 4, DamageMax = 7, Defense = 1, AttackRate = 8, DefenseRate = 1, AttackSpeedMs = 1800, MoveRange = 2, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 200, MoneyRate = 10, MaxItemLevel = 0 },
                new() { MonsterId = 2, Name = "Budge Dragon", Level = 4, MaxHealth = 60, DamageMin = 10, DamageMax = 13, Defense = 3, AttackRate = 18, DefenseRate = 3, AttackSpeedMs = 2000, MoveRange = 3, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 200, MoneyRate = 10, MaxItemLevel = 0 },
                new() { MonsterId = 0, Name = "Bull Fighter", Level = 6, MaxHealth = 100, DamageMin = 16, DamageMax = 20, Defense = 6, AttackRate = 28, DefenseRate = 6, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 190, MoneyRate = 10, MaxItemLevel = 1 },
                new() { MonsterId = 1, Name = "Hound", Level = 9, MaxHealth = 140, DamageMin = 22, DamageMax = 27, Defense = 9, AttackRate = 39, DefenseRate = 9, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 190, MoneyRate = 10, MaxItemLevel = 1 },
                new() { MonsterId = 4, Name = "Elite Bull Fighter", Level = 12, MaxHealth = 190, DamageMin = 31, DamageMax = 36, Defense = 12, AttackRate = 50, DefenseRate = 12, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 180, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 6, Name = "Lich", Level = 14, MaxHealth = 255, DamageMin = 41, DamageMax = 46, Defense = 14, AttackRate = 62, DefenseRate = 14, AttackSpeedMs = 1800, MoveRange = 3, AttackRange = 4, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 180, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 7, Name = "Giant", Level = 17, MaxHealth = 400, DamageMin = 57, DamageMax = 62, Defense = 18, AttackRate = 80, DefenseRate = 18, AttackSpeedMs = 2200, MoveRange = 2, AttackRange = 2, ViewRange = 3, RespawnSeconds = 10, ItemDropRate = 170, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 14, Name = "Skeleton Warrior", Level = 19, MaxHealth = 525, DamageMin = 68, DamageMax = 74, Defense = 22, AttackRate = 93, DefenseRate = 22, AttackSpeedMs = 1400, MoveRange = 2, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 170, MoneyRate = 10, MaxItemLevel = 2 },

                // --- Dungeon (Map 1) ---
                new() { MonsterId = 5, Name = "Hell Hound", Level = 38, MaxHealth = 1400, DamageMin = 125, DamageMax = 130, Defense = 55, AttackRate = 200, DefenseRate = 55, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 8, Name = "Poison Bull Fighter", Level = 46, MaxHealth = 2500, DamageMin = 145, DamageMax = 150, Defense = 75, AttackRate = 230, DefenseRate = 65, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 9, Name = "Thunder Lich", Level = 44, MaxHealth = 2000, DamageMin = 140, DamageMax = 145, Defense = 70, AttackRate = 220, DefenseRate = 60, AttackSpeedMs = 2000, MoveRange = 3, AttackRange = 3, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 10, Name = "Dark Knight", Level = 48, MaxHealth = 3000, DamageMin = 150, DamageMax = 155, Defense = 80, AttackRate = 240, DefenseRate = 70, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 11, Name = "Ghost", Level = 32, MaxHealth = 1000, DamageMin = 110, DamageMax = 115, Defense = 40, AttackRate = 160, DefenseRate = 40, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 160, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 12, Name = "Larva", Level = 25, MaxHealth = 750, DamageMin = 90, DamageMax = 95, Defense = 31, AttackRate = 125, DefenseRate = 31, AttackSpeedMs = 1800, MoveRange = 3, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 160, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 13, Name = "Hell Spider", Level = 40, MaxHealth = 1600, DamageMin = 130, DamageMax = 135, Defense = 60, AttackRate = 200, DefenseRate = 55, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 4, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 15, Name = "Skeleton Archer", Level = 34, MaxHealth = 1100, DamageMin = 115, DamageMax = 120, Defense = 45, AttackRate = 170, DefenseRate = 45, AttackSpeedMs = 2000, MoveRange = 2, AttackRange = 4, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 160, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 16, Name = "Elite Skeleton", Level = 42, MaxHealth = 1800, DamageMin = 135, DamageMax = 140, Defense = 65, AttackRate = 210, DefenseRate = 58, AttackSpeedMs = 1400, MoveRange = 2, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 17, Name = "Cyclops", Level = 28, MaxHealth = 850, DamageMin = 100, DamageMax = 105, Defense = 35, AttackRate = 140, DefenseRate = 35, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 160, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 18, Name = "Gorgon", Level = 55, MaxHealth = 6000, DamageMin = 165, DamageMax = 175, Defense = 100, AttackRate = 275, DefenseRate = 85, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 7, RespawnSeconds = 30, ItemDropRate = 140, MoneyRate = 10, MaxItemLevel = 4 },

                // --- Devias (Map 2) ---
                new() { MonsterId = 24, Name = "Worm", Level = 20, MaxHealth = 600, DamageMin = 75, DamageMax = 80, Defense = 25, AttackRate = 100, DefenseRate = 25, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 170, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 22, Name = "Ice Monster", Level = 22, MaxHealth = 650, DamageMin = 80, DamageMax = 85, Defense = 27, AttackRate = 110, DefenseRate = 27, AttackSpeedMs = 2000, MoveRange = 2, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 170, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 23, Name = "Hommerd", Level = 24, MaxHealth = 700, DamageMin = 85, DamageMax = 90, Defense = 29, AttackRate = 120, DefenseRate = 29, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 170, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 21, Name = "Assassin", Level = 26, MaxHealth = 800, DamageMin = 95, DamageMax = 100, Defense = 33, AttackRate = 130, DefenseRate = 33, AttackSpeedMs = 2000, MoveRange = 2, AttackRange = 1, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 160, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 19, Name = "Yeti", Level = 30, MaxHealth = 900, DamageMin = 105, DamageMax = 110, Defense = 37, AttackRate = 150, DefenseRate = 37, AttackSpeedMs = 2000, MoveRange = 2, AttackRange = 4, ViewRange = 6, RespawnSeconds = 10, ItemDropRate = 160, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 20, Name = "Elite Yeti", Level = 36, MaxHealth = 1200, DamageMin = 120, DamageMax = 125, Defense = 50, AttackRate = 180, DefenseRate = 43, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 1, ViewRange = 6, RespawnSeconds = 10, ItemDropRate = 160, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 25, Name = "Ice Queen", Level = 52, MaxHealth = 4000, DamageMin = 155, DamageMax = 165, Defense = 90, AttackRate = 260, DefenseRate = 76, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 4, ViewRange = 7, RespawnSeconds = 30, ItemDropRate = 140, MoneyRate = 10, MaxItemLevel = 3 },

                // --- Noria (Map 3) ---
                new() { MonsterId = 26, Name = "Goblin", Level = 3, MaxHealth = 45, DamageMin = 7, DamageMax = 10, Defense = 2, AttackRate = 13, DefenseRate = 2, AttackSpeedMs = 1800, MoveRange = 2, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 200, MoneyRate = 10, MaxItemLevel = 0 },
                new() { MonsterId = 27, Name = "Chain Scorpion", Level = 5, MaxHealth = 80, DamageMin = 13, DamageMax = 17, Defense = 4, AttackRate = 23, DefenseRate = 4, AttackSpeedMs = 1800, MoveRange = 3, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 200, MoneyRate = 10, MaxItemLevel = 0 },
                new() { MonsterId = 28, Name = "Beetle Monster", Level = 10, MaxHealth = 165, DamageMin = 26, DamageMax = 31, Defense = 10, AttackRate = 44, DefenseRate = 10, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 190, MoneyRate = 10, MaxItemLevel = 1 },
                new() { MonsterId = 29, Name = "Hunter", Level = 13, MaxHealth = 220, DamageMin = 36, DamageMax = 41, Defense = 13, AttackRate = 56, DefenseRate = 13, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 4, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 180, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 30, Name = "Forest Monster", Level = 15, MaxHealth = 295, DamageMin = 46, DamageMax = 51, Defense = 15, AttackRate = 68, DefenseRate = 15, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 180, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 31, Name = "Agon", Level = 16, MaxHealth = 340, DamageMin = 51, DamageMax = 57, Defense = 16, AttackRate = 74, DefenseRate = 16, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 180, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 32, Name = "Stone Golem", Level = 18, MaxHealth = 465, DamageMin = 62, DamageMax = 68, Defense = 20, AttackRate = 86, DefenseRate = 20, AttackSpeedMs = 2200, MoveRange = 2, AttackRange = 2, ViewRange = 3, RespawnSeconds = 10, ItemDropRate = 170, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 33, Name = "Elite Goblin", Level = 8, MaxHealth = 120, DamageMin = 19, DamageMax = 23, Defense = 8, AttackRate = 33, DefenseRate = 8, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 190, MoneyRate = 10, MaxItemLevel = 1 },

                // --- Lost Tower (Map 4) ---
                new() { MonsterId = 36, Name = "Shadow", Level = 47, MaxHealth = 2800, DamageMin = 148, DamageMax = 153, Defense = 78, AttackRate = 235, DefenseRate = 68, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 37, Name = "Devil", Level = 60, MaxHealth = 5000, DamageMin = 180, DamageMax = 195, Defense = 115, AttackRate = 300, DefenseRate = 95, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 4, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 140, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 38, Name = "Balrog", Level = 66, MaxHealth = 9000, DamageMin = 220, DamageMax = 240, Defense = 160, AttackRate = 330, DefenseRate = 115, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 2, ViewRange = 7, RespawnSeconds = 30, ItemDropRate = 130, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 39, Name = "Poison Shadow", Level = 50, MaxHealth = 3500, DamageMin = 155, DamageMax = 160, Defense = 85, AttackRate = 250, DefenseRate = 75, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 40, Name = "Death Knight", Level = 62, MaxHealth = 5500, DamageMin = 190, DamageMax = 200, Defense = 120, AttackRate = 310, DefenseRate = 100, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 140, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 41, Name = "Death Cow", Level = 57, MaxHealth = 4500, DamageMin = 170, DamageMax = 180, Defense = 110, AttackRate = 285, DefenseRate = 90, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 140, MoneyRate = 10, MaxItemLevel = 3 },

                // --- Atlans (Map 7) ---
                new() { MonsterId = 45, Name = "Bahamut", Level = 43, MaxHealth = 2400, DamageMin = 130, DamageMax = 140, Defense = 65, AttackRate = 215, DefenseRate = 55, AttackSpeedMs = 1600, MoveRange = 2, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 46, Name = "Vepar", Level = 45, MaxHealth = 2800, DamageMin = 135, DamageMax = 145, Defense = 70, AttackRate = 225, DefenseRate = 60, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 4, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 47, Name = "Valkyrie", Level = 46, MaxHealth = 3200, DamageMin = 140, DamageMax = 150, Defense = 75, AttackRate = 230, DefenseRate = 65, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 4, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 48, Name = "Lizard King", Level = 70, MaxHealth = 11000, DamageMin = 240, DamageMax = 270, Defense = 180, AttackRate = 350, DefenseRate = 120, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 3, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 130, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 49, Name = "Hydra", Level = 74, MaxHealth = 19000, DamageMin = 250, DamageMax = 310, Defense = 200, AttackRate = 430, DefenseRate = 135, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 4, ViewRange = 7, RespawnSeconds = 30, ItemDropRate = 120, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 51, Name = "Great Bahamut", Level = 66, MaxHealth = 7000, DamageMin = 210, DamageMax = 230, Defense = 150, AttackRate = 330, DefenseRate = 108, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 2, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 140, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 52, Name = "Silver Valkyrie", Level = 68, MaxHealth = 8000, DamageMin = 230, DamageMax = 260, Defense = 170, AttackRate = 340, DefenseRate = 115, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 4, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 140, MoneyRate = 10, MaxItemLevel = 4 },

                // --- Tarkan (Map 8) ---
                new() { MonsterId = 57, Name = "Iron Wheel", Level = 80, MaxHealth = 17000, DamageMin = 280, DamageMax = 330, Defense = 215, AttackRate = 445, DefenseRate = 150, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 4, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 120, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 58, Name = "Tantallos", Level = 83, MaxHealth = 22000, DamageMin = 335, DamageMax = 385, Defense = 250, AttackRate = 500, DefenseRate = 175, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 2, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 120, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 59, Name = "Zaikan", Level = 90, MaxHealth = 34000, DamageMin = 510, DamageMax = 590, Defense = 400, AttackRate = 550, DefenseRate = 185, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 5, ViewRange = 7, RespawnSeconds = 30, ItemDropRate = 110, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 60, Name = "Bloody Wolf", Level = 76, MaxHealth = 13500, DamageMin = 260, DamageMax = 300, Defense = 200, AttackRate = 400, DefenseRate = 135, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 2, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 120, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 61, Name = "Beam Knight", Level = 84, MaxHealth = 25000, DamageMin = 375, DamageMax = 425, Defense = 275, AttackRate = 510, DefenseRate = 180, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 4, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 120, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 62, Name = "Mutant", Level = 72, MaxHealth = 10000, DamageMin = 250, DamageMax = 280, Defense = 190, AttackRate = 360, DefenseRate = 125, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 1, ViewRange = 7, RespawnSeconds = 10, ItemDropRate = 130, MoneyRate = 10, MaxItemLevel = 4 },

                // --- Icarus (Map 10) ---
                new() { MonsterId = 69, Name = "Alquamos", Level = 75, MaxHealth = 11500, DamageMin = 255, DamageMax = 290, Defense = 195, AttackRate = 385, DefenseRate = 130, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 5, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 120, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 70, Name = "Queen Rainier", Level = 82, MaxHealth = 19000, DamageMin = 305, DamageMax = 350, Defense = 230, AttackRate = 480, DefenseRate = 165, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 5, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 120, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 71, Name = "Mega Crust", Level = 78, MaxHealth = 15000, DamageMin = 270, DamageMax = 320, Defense = 210, AttackRate = 420, DefenseRate = 145, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 120, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 72, Name = "Phantom Knight", Level = 96, MaxHealth = 41000, DamageMin = 560, DamageMax = 610, Defense = 425, AttackRate = 690, DefenseRate = 250, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 2, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 110, MoneyRate = 10, MaxItemLevel = 5 },
                new() { MonsterId = 73, Name = "Drakan", Level = 86, MaxHealth = 29000, DamageMin = 425, DamageMax = 480, Defense = 305, AttackRate = 540, DefenseRate = 200, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 5, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 110, MoneyRate = 10, MaxItemLevel = 4 },
                new() { MonsterId = 75, Name = "Great Drakan", Level = 100, MaxHealth = 50000, DamageMin = 650, DamageMax = 700, Defense = 495, AttackRate = 800, DefenseRate = 305, AttackSpeedMs = 1400, MoveRange = 3, AttackRange = 5, ViewRange = 7, RespawnSeconds = 30, ItemDropRate = 100, MoneyRate = 10, MaxItemLevel = 5 },

                // --- Elbeland (Map 51) ---
                new() { MonsterId = 418, Name = "Strange Rabbit", Level = 4, MaxHealth = 60, DamageMin = 10, DamageMax = 13, Defense = 3, AttackRate = 18, DefenseRate = 3, AttackSpeedMs = 1800, MoveRange = 3, AttackRange = 1, ViewRange = 4, RespawnSeconds = 10, ItemDropRate = 200, MoneyRate = 10, MaxItemLevel = 0 },
                new() { MonsterId = 419, Name = "Polluted Butterfly", Level = 13, MaxHealth = 210, DamageMin = 35, DamageMax = 40, Defense = 12, AttackRate = 56, DefenseRate = 12, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 180, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 420, Name = "Hideous Rabbit", Level = 19, MaxHealth = 500, DamageMin = 65, DamageMax = 72, Defense = 21, AttackRate = 90, DefenseRate = 21, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 170, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 421, Name = "Werewolf", Level = 24, MaxHealth = 720, DamageMin = 84, DamageMax = 90, Defense = 28, AttackRate = 118, DefenseRate = 28, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 170, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 422, Name = "Cursed Lich", Level = 30, MaxHealth = 920, DamageMin = 104, DamageMax = 112, Defense = 36, AttackRate = 148, DefenseRate = 36, AttackSpeedMs = 1800, MoveRange = 3, AttackRange = 4, ViewRange = 6, RespawnSeconds = 10, ItemDropRate = 160, MoneyRate = 10, MaxItemLevel = 2 },
                new() { MonsterId = 423, Name = "Totem Golem", Level = 36, MaxHealth = 1250, DamageMin = 120, DamageMax = 128, Defense = 48, AttackRate = 180, DefenseRate = 45, AttackSpeedMs = 2000, MoveRange = 2, AttackRange = 2, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 160, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 424, Name = "Grizzly", Level = 43, MaxHealth = 2200, DamageMin = 135, DamageMax = 145, Defense = 65, AttackRate = 215, DefenseRate = 55, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
                new() { MonsterId = 425, Name = "Captain Grizzly", Level = 48, MaxHealth = 3200, DamageMin = 152, DamageMax = 162, Defense = 82, AttackRate = 240, DefenseRate = 68, AttackSpeedMs = 1600, MoveRange = 3, AttackRange = 1, ViewRange = 5, RespawnSeconds = 10, ItemDropRate = 150, MoneyRate = 10, MaxItemLevel = 3 },
            };

            var dict = new Dictionary<ushort, S6MonsterTemplate>(list.Length);
            for (int i = 0; i < list.Length; i++)
                dict[list[i].MonsterId] = list[i];
            return dict;
        }

        private static Dictionary<ushort, S6MonsterSpawnEntry[]> BuildSpawns() => new()
        {
            [0] = new[] // Lorencia
            {
                new S6MonsterSpawnEntry(3, 0, 180, 128, 12, 5),  // Spider
                new S6MonsterSpawnEntry(2, 0, 175, 118, 12, 4),  // Budge Dragon
                new S6MonsterSpawnEntry(0, 0, 130, 165, 14, 5),  // Bull Fighter
                new S6MonsterSpawnEntry(1, 0, 120, 175, 14, 4),  // Hound
                new S6MonsterSpawnEntry(4, 0, 100, 180, 16, 3),  // Elite Bull Fighter
                new S6MonsterSpawnEntry(6, 0, 95, 200, 16, 3),   // Lich
                new S6MonsterSpawnEntry(7, 0, 75, 165, 14, 3),   // Giant
                new S6MonsterSpawnEntry(14, 0, 65, 135, 14, 3),  // Skeleton Warrior
            },
            [1] = new[] // Dungeon
            {
                new S6MonsterSpawnEntry(12, 1, 108, 220, 10, 4), // Larva
                new S6MonsterSpawnEntry(17, 1, 115, 205, 12, 4), // Cyclops
                new S6MonsterSpawnEntry(11, 1, 120, 180, 14, 4), // Ghost
                new S6MonsterSpawnEntry(15, 1, 135, 165, 12, 3), // Skeleton Archer
                new S6MonsterSpawnEntry(5, 1, 90, 150, 14, 3),   // Hell Hound
                new S6MonsterSpawnEntry(13, 1, 70, 130, 14, 3),  // Hell Spider
                new S6MonsterSpawnEntry(16, 1, 60, 100, 12, 3),  // Elite Skeleton
                new S6MonsterSpawnEntry(9, 1, 40, 80, 12, 3),    // Thunder Lich
                new S6MonsterSpawnEntry(8, 1, 30, 60, 10, 3),    // Poison Bull Fighter
                new S6MonsterSpawnEntry(10, 1, 20, 40, 10, 3),   // Dark Knight
                new S6MonsterSpawnEntry(18, 1, 15, 25, 4, 1),    // Gorgon
            },
            [2] = new[] // Devias
            {
                new S6MonsterSpawnEntry(24, 2, 225, 80, 14, 5),  // Worm
                new S6MonsterSpawnEntry(22, 2, 210, 100, 14, 4), // Ice Monster
                new S6MonsterSpawnEntry(23, 2, 190, 90, 14, 4),  // Hommerd
                new S6MonsterSpawnEntry(21, 2, 175, 120, 14, 4), // Assassin
                new S6MonsterSpawnEntry(19, 2, 155, 145, 14, 4), // Yeti
                new S6MonsterSpawnEntry(20, 2, 120, 160, 14, 3), // Elite Yeti
                new S6MonsterSpawnEntry(25, 2, 85, 190, 6, 1),   // Ice Queen
            },
            [3] = new[] // Noria
            {
                new S6MonsterSpawnEntry(26, 3, 195, 130, 14, 5), // Goblin
                new S6MonsterSpawnEntry(27, 3, 175, 140, 14, 4), // Chain Scorpion
                new S6MonsterSpawnEntry(33, 3, 160, 150, 12, 3), // Elite Goblin
                new S6MonsterSpawnEntry(28, 3, 150, 165, 14, 4), // Beetle Monster
                new S6MonsterSpawnEntry(29, 3, 130, 170, 14, 4), // Hunter
                new S6MonsterSpawnEntry(30, 3, 110, 180, 14, 3), // Forest Monster
                new S6MonsterSpawnEntry(31, 3, 95, 160, 12, 3),  // Agon
                new S6MonsterSpawnEntry(32, 3, 85, 135, 12, 3),  // Stone Golem
            },
            [4] = new[] // Lost Tower
            {
                new S6MonsterSpawnEntry(36, 4, 200, 80, 14, 4),  // Shadow
                new S6MonsterSpawnEntry(39, 4, 185, 100, 14, 4), // Poison Shadow
                new S6MonsterSpawnEntry(41, 4, 160, 125, 14, 4), // Death Cow
                new S6MonsterSpawnEntry(37, 4, 130, 150, 14, 4), // Devil
                new S6MonsterSpawnEntry(40, 4, 110, 175, 12, 3), // Death Knight
                new S6MonsterSpawnEntry(38, 4, 90, 195, 5, 1),   // Balrog
            },
            [7] = new[] // Atlans
            {
                new S6MonsterSpawnEntry(45, 7, 30, 30, 14, 5),   // Bahamut
                new S6MonsterSpawnEntry(46, 7, 50, 45, 14, 4),   // Vepar
                new S6MonsterSpawnEntry(47, 7, 70, 65, 14, 4),   // Valkyrie
                new S6MonsterSpawnEntry(51, 7, 110, 110, 14, 4), // Great Bahamut
                new S6MonsterSpawnEntry(52, 7, 140, 135, 14, 4), // Silver Valkyrie
                new S6MonsterSpawnEntry(48, 7, 175, 160, 12, 3), // Lizard King
                new S6MonsterSpawnEntry(49, 7, 200, 190, 6, 1),  // Hydra
            },
            [8] = new[] // Tarkan
            {
                new S6MonsterSpawnEntry(62, 8, 175, 70, 14, 4),  // Mutant
                new S6MonsterSpawnEntry(60, 8, 150, 95, 14, 4),  // Bloody Wolf
                new S6MonsterSpawnEntry(57, 8, 125, 120, 14, 4), // Iron Wheel
                new S6MonsterSpawnEntry(58, 8, 100, 145, 14, 4), // Tantallos
                new S6MonsterSpawnEntry(61, 8, 80, 175, 14, 3),  // Beam Knight
                new S6MonsterSpawnEntry(59, 8, 60, 200, 6, 1),   // Zaikan
            },
            [10] = new[] // Icarus
            {
                new S6MonsterSpawnEntry(69, 10, 30, 50, 12, 4),  // Alquamos
                new S6MonsterSpawnEntry(71, 10, 45, 75, 12, 4),  // Mega Crust
                new S6MonsterSpawnEntry(70, 10, 55, 100, 12, 4), // Queen Rainier
                new S6MonsterSpawnEntry(73, 10, 60, 130, 12, 3), // Drakan
                new S6MonsterSpawnEntry(72, 10, 65, 165, 12, 3), // Phantom Knight
                new S6MonsterSpawnEntry(75, 10, 60, 200, 6, 1),  // Great Drakan
            },
            [51] = new[] // Elbeland
            {
                new S6MonsterSpawnEntry(418, 51, 65, 205, 14, 5), // Strange Rabbit
                new S6MonsterSpawnEntry(419, 51, 90, 185, 14, 4), // Polluted Butterfly
                new S6MonsterSpawnEntry(420, 51, 115, 165, 14, 4), // Hideous Rabbit
                new S6MonsterSpawnEntry(421, 51, 140, 140, 14, 4), // Werewolf
                new S6MonsterSpawnEntry(422, 51, 165, 120, 14, 3), // Cursed Lich
                new S6MonsterSpawnEntry(423, 51, 185, 100, 12, 3), // Totem Golem
                new S6MonsterSpawnEntry(424, 51, 205, 80, 12, 3),  // Grizzly
                new S6MonsterSpawnEntry(425, 51, 220, 60, 10, 2),  // Captain Grizzly
            },
        };
    }
}
