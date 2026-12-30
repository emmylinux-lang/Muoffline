using System.Collections.Generic;
using System.Text;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Controls.UI.SelectCharacter
{
    /// <summary>Playable Season 6 base classes and validation rules for character selection/creation.</summary>
    public static class CharacterClasses
    {
        public sealed record Info(
            CharacterClassNumber Class,
            string Name,
            string Description,
            int SpiderPortraitIndex)
        {
            public string Emblem => EmblemFor(Class);
        }

        public static bool IsUnlocked(CharacterClassNumber value, byte unlockedFlags = 0xFF) => true;

        public const int MinNameLength = 3;
        public const int MaxNameLength = 10;

        /// <summary>All 7 Season 6 base classes offered in character creation.</summary>
        public static IReadOnlyList<Info> Creatable { get; } = new[]
        {
            new Info(CharacterClassNumber.DarkWizard, "Dark Wizard",
                "Masters of destructive magic.\nHigh magic damage, ranged AoE spells,\nlower physical defense.", 1),
            new Info(CharacterClassNumber.DarkKnight, "Dark Knight",
                "Warriors of strength and honor.\nHigh vitality, strong melee combos,\nversatile close-range fighter.", 0),
            new Info(CharacterClassNumber.FairyElf, "Fairy Elf",
                "Agile archers and healers.\nHigh agility, deadly bows/crossbows,\nparty heal and buff support.", 2),
            new Info(CharacterClassNumber.MagicGladiator, "Magic Gladiator",
                "Hybrid warriors with arcane power.\nCombines melee weapons and spells.\nNo helm required for armor sets.", 3),
            new Info(CharacterClassNumber.DarkLord, "Dark Lord",
                "Royal commanders of dark powers.\nScepters, capes, and command aura.\nBoosts leadership and critical damage.", 4),
            new Info(CharacterClassNumber.Summoner, "Summoner",
                "Mystics wielding curse and lightning.\nDrains life, reflects damage,\nand casts dark curses from afar.", 5),
            new Info(CharacterClassNumber.RageFighter, "Rage Fighter",
                "Fierce hand-to-hand combat masters.\nHighest vitality and burst combos.\nNo gloves required for armor sets.", -1),
        };

        public static string GetBaseClassDisplayName(CharacterClassNumber value) => value switch
        {
            CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster => "Dark Wizard",
            CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster => "Dark Knight",
            CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf => "Fairy Elf",
            CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster => "Magic Gladiator",
            CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor => "Dark Lord",
            CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster => "Summoner",
            CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster => "Rage Fighter",
            _ => value.ToString()
        };

        public static string GetEvolutionDisplayName(CharacterClassNumber value) => value switch
        {
            CharacterClassNumber.DarkWizard => "Dark Wizard",
            CharacterClassNumber.SoulMaster => "Soul Master",
            CharacterClassNumber.GrandMaster => "Grand Master",
            CharacterClassNumber.DarkKnight => "Dark Knight",
            CharacterClassNumber.BladeKnight => "Blade Knight",
            CharacterClassNumber.BladeMaster => "Blade Master",
            CharacterClassNumber.FairyElf => "Fairy Elf",
            CharacterClassNumber.MuseElf => "Muse Elf",
            CharacterClassNumber.HighElf => "High Elf",
            CharacterClassNumber.MagicGladiator => "Magic Gladiator",
            CharacterClassNumber.DuelMaster => "Duel Master",
            CharacterClassNumber.DarkLord => "Dark Lord",
            CharacterClassNumber.LordEmperor => "Lord Emperor",
            CharacterClassNumber.Summoner => "Summoner",
            CharacterClassNumber.BloodySummoner => "Bloody Summoner",
            CharacterClassNumber.DimensionMaster => "Dimension Master",
            CharacterClassNumber.RageFighter => "Rage Fighter",
            CharacterClassNumber.FistMaster => "Fist Master",
            _ => value.ToString()
        };

        public static string EmblemFor(CharacterClassNumber value) => value switch
        {
            CharacterClassNumber.DarkWizard or CharacterClassNumber.SoulMaster or CharacterClassNumber.GrandMaster => "class_wizard",
            CharacterClassNumber.DarkKnight or CharacterClassNumber.BladeKnight or CharacterClassNumber.BladeMaster => "class_knight",
            CharacterClassNumber.FairyElf or CharacterClassNumber.MuseElf or CharacterClassNumber.HighElf => "class_elf",
            CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster => "class_gladiator",
            CharacterClassNumber.DarkLord or CharacterClassNumber.LordEmperor => "class_lord",
            CharacterClassNumber.Summoner or CharacterClassNumber.BloodySummoner or CharacterClassNumber.DimensionMaster => "class_summoner",
            CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster => "class_fighter",
            _ => "class_knight"
        };

        public static string SanitizeName(string value)
        {
            var result = new StringBuilder(MaxNameLength);
            if (!string.IsNullOrEmpty(value))
            {
                for (int i = 0; i < value.Length && result.Length < MaxNameLength; i++)
                {
                    if (char.IsLetterOrDigit(value[i]))
                        result.Append(value[i]);
                }
            }
            return result.ToString();
        }

        public static string ValidateName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "Please enter a character name.";
            if (name.Length < MinNameLength)
                return $"Character name must be at least {MinNameLength} characters.";
            if (name.Length > MaxNameLength)
                return $"Character name must be {MaxNameLength} characters or less.";
            for (int i = 0; i < name.Length; i++)
            {
                if (!char.IsLetterOrDigit(name[i]))
                    return "Character name may only contain letters and digits.";
            }
            return null;
        }
    }
}
