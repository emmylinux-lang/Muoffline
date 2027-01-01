#nullable enable
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Core.S6
{
    public readonly struct S6StarterSpawn
    {
        public readonly ushort MapId;
        public readonly byte X;
        public readonly byte Y;

        public S6StarterSpawn(ushort mapId, byte x, byte y)
        {
            MapId = mapId;
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// Authentic Webzen Season 6 Episode 3 character class progression and starting rules.
    /// Zero dependencies on rendering, UI, or networking.
    /// </summary>
    public static class S6ClassRules
    {
        public const CharacterClassNumber DefaultStarterClass = CharacterClassNumber.DarkKnight;

        public static bool IsThirdClass(CharacterClassNumber cls) => cls switch
        {
            CharacterClassNumber.BladeMaster => true,
            CharacterClassNumber.GrandMaster => true,
            CharacterClassNumber.HighElf => true,
            CharacterClassNumber.DimensionMaster => true,
            CharacterClassNumber.DuelMaster => true,
            CharacterClassNumber.LordEmperor => true,
            CharacterClassNumber.FistMaster => true,
            _ => false
        };

        public static bool IsSpecialClass(CharacterClassNumber cls) => cls switch
        {
            CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster => true,
            CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor => true,
            CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster => true,
            _ => false
        };

        /// <summary>
        /// Exact Webzen Season 6 level-up points per level:
        /// - DK / DW / FE / SU (1st &amp; 2nd class): 5 points (+1 = 6 after Marlon Quest Lv.220).
        /// - 3rd class (BM / GM / HE / DM): 6 points (Marlon Quest is a prerequisite for 3rd class).
        /// - MG / DL / RF (and their evolutions): 7 points.
        /// </summary>
        public static ushort GetLevelUpPoints(CharacterClassNumber cls, bool hasMarlonQuest = false)
        {
            if (IsSpecialClass(cls))
                return 7;

            if (IsThirdClass(cls) || hasMarlonQuest)
                return 6;

            return 5;
        }

        /// <summary>Webzen Season 6 Master Level grants +1 Master Point per level (max Lv 200).</summary>
        public static ushort GetMasterLevelUpPoints() => 1;

        /// <summary>
        /// Webzen Season 6 starting map and coordinates per character class.
        /// - Fairy Elf family -> Noria (map 3)
        /// - Summoner family -> Elbeland (map 51)
        /// - DK / DW / MG / DL / RF -> Lorencia (map 0)
        /// </summary>
        public static S6StarterSpawn GetStarterSpawn(CharacterClassNumber cls) => cls switch
        {
            CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf
                => new S6StarterSpawn(3, 174, 111),
            CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster
                => new S6StarterSpawn(51, 52, 224),
            _ => new S6StarterSpawn(0, 125, 125)
        };

        /// <summary>Webzen Season 6 starter Apple count given to newly created Lv.1 characters.</summary>
        public const byte StarterAppleCount = 3;
    }
}
