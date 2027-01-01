#nullable enable
using System;
using System.Collections.Generic;
using Client.Data.BMD;
using Client.Main.Core.Client;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Core.Utilities
{
    /// <summary>
    /// Reason a skill is allowed or blocked for assignment or execution.
    /// Matches MU Online Season 6 (Main 5.2) skill rules.
    /// </summary>
    public enum SkillEligibilityResult
    {
        Ok = 0,
        NotLearned,
        WrongClass,
        InsufficientLevel,
        InsufficientStrength,
        InsufficientDexterity,
        InsufficientEnergy,
        InsufficientLeadership,
        MissingWeapon,
        InvalidWeaponForSkill,
        MissingDarkHorse,
        MissingMount,
        MissingShield,
        NoParty,
        InsufficientMana,
        InsufficientAg,
        OnCooldown,
        InSafeZone,
        Dead,
        TeleportUnsupported,
        NoTarget,
        Busy,
        SkillDefinitionMissing
    }

    /// <summary>
    /// Single source of truth for MU Online class-to-skill mapping, static skill requirements,
    /// and runtime usability validation. Uses numeric <see cref="CharacterClassNumber"/> IDs
    /// and <see cref="SkillBMD"/> metadata (never hardcodes a parallel skill list).
    /// </summary>
    public static class SkillEligibilityService
    {
        private const int WeaponGroupSword = 0;
        private const int WeaponGroupAxe = 1;
        private const int WeaponGroupMace = 2;
        private const int WeaponGroupSpear = 3;
        private const int WeaponGroupBow = 4;
        private const int WeaponGroupStaff = 5;
        private const int WeaponGroupShield = 6;
        private const int HelperGroup = 13;

        // Well-known Season 6 skill IDs with special equipment/state rules from Main 5.2 NewUIMainFrameWindow.cpp
        private const ushort SkillDefense = 18;
        private const ushort SkillFallingSlash = 19;
        private const ushort SkillLunge = 20;
        private const ushort SkillUppercut = 21;
        private const ushort SkillCyclone = 22;
        private const ushort SkillSlash = 23;
        private const ushort SkillTripleShot = 24;
        private const ushort SkillTeleportAlly = 15;
        private const ushort SkillTwistingSlash = 41;
        private const ushort SkillRagefulBlow = 42;
        private const ushort SkillDeathStab = 43;
        private const ushort SkillImpale = 47;
        private const ushort SkillIceArrow = 51;
        private const ushort SkillPenetration = 52;
        private const ushort SkillFireSlash = 55;
        private const ushort SkillPowerSlash = 56;
        private const ushort SkillSpiralSlash = 57;
        private const ushort SkillEarthshake = 62;
        private const ushort SkillMultiShot = 235;
        private const ushort SkillKillingBlow = 260;
        private const ushort SkillBeastUppercut = 261;
        private const ushort SkillChainDrive = 262;
        private const ushort SkillDarkSide = 263;
        private const ushort SkillDragonRoar = 264;
        private const ushort SkillDragonSlasher = 265;
        private const ushort SkillPhoenixShot = 270;

        /// <summary>
        /// Maps a <see cref="CharacterClassNumber"/> ID to its <c>SkillBMD.RequireClass</c> slot (0..6).
        /// 0=DW, 1=DK, 2=FE, 3=MG, 4=DL, 5=SUM, 6=RF.
        /// Returns -1 for unknown class IDs.
        /// </summary>
        public static int GetBaseClassIndex(CharacterClassNumber characterClass) => characterClass switch
        {
            CharacterClassNumber.DarkWizard or
            CharacterClassNumber.SoulMaster or
            CharacterClassNumber.GrandMaster => 0,

            CharacterClassNumber.DarkKnight or
            CharacterClassNumber.BladeKnight or
            CharacterClassNumber.BladeMaster => 1,

            CharacterClassNumber.FairyElf or
            CharacterClassNumber.MuseElf or
            CharacterClassNumber.HighElf => 2,

            CharacterClassNumber.MagicGladiator or
            CharacterClassNumber.DuelMaster => 3,

            CharacterClassNumber.DarkLord or
            CharacterClassNumber.LordEmperor => 4,

            CharacterClassNumber.Summoner or
            CharacterClassNumber.BloodySummoner or
            CharacterClassNumber.DimensionMaster => 5,

            CharacterClassNumber.RageFighter or
            CharacterClassNumber.FistMaster => 6,

            _ => -1
        };

        /// <summary>
        /// Returns the class evolution tier matching <c>SkillBMD.RequireClass</c> semantics (1=base, 2=2nd job, 3=3rd/master job).
        /// </summary>
        public static byte GetClassEvolutionTier(CharacterClassNumber characterClass) => characterClass switch
        {
            CharacterClassNumber.DarkWizard or
            CharacterClassNumber.DarkKnight or
            CharacterClassNumber.FairyElf or
            CharacterClassNumber.MagicGladiator or
            CharacterClassNumber.DarkLord or
            CharacterClassNumber.Summoner or
            CharacterClassNumber.RageFighter => 1,

            CharacterClassNumber.SoulMaster or
            CharacterClassNumber.BladeKnight or
            CharacterClassNumber.MuseElf or
            CharacterClassNumber.BloodySummoner => 2,

            CharacterClassNumber.GrandMaster or
            CharacterClassNumber.BladeMaster or
            CharacterClassNumber.HighElf or
            CharacterClassNumber.DuelMaster or
            CharacterClassNumber.LordEmperor or
            CharacterClassNumber.DimensionMaster or
            CharacterClassNumber.FistMaster => 3,

            _ => 0
        };

        /// <summary>
        /// Checks whether <paramref name="characterClass"/> is permitted to use the skill according to
        /// <see cref="SkillBMD.RequireClass"/> (or weapon-granted ownership when applicable).
        /// </summary>
        public static bool IsSkillAllowedForClass(
            CharacterClassNumber characterClass,
            SkillBMD? definition,
            ushort skillId,
            CharacterState? characterState = null)
        {
            if (skillId == 0)
                return false;

            // If skill.bmd is loaded and defines the skill, enforce RequireClass strictly.
            if (definition != null)
            {
                bool anyClassRestricted = false;
                for (int i = 0; i < definition.RequireClass.Length; i++)
                {
                    if (definition.RequireClass[i] != 0)
                    {
                        anyClassRestricted = true;
                        break;
                    }
                }

                if (!anyClassRestricted)
                {
                    // Common/weapon/item skill with no per-class restriction in skill.bmd
                    return true;
                }

                int baseIdx = GetBaseClassIndex(characterClass);
                byte tier = GetClassEvolutionTier(characterClass);
                if (baseIdx >= 0 && baseIdx < definition.RequireClass.Length)
                {
                    byte requiredTier = definition.RequireClass[baseIdx];
                    if (requiredTier > 0 && tier >= requiredTier)
                        return true;
                }

                // Weapon-granted skills (e.g., item skill option on currently equipped weapon)
                if (characterState != null && IsGrantedByEquippedWeapon(characterState, skillId))
                    return true;

                return false;
            }

            // When skill.bmd is not loaded yet, do not falsely strip learned skills from the character.
            return !SkillDatabase.IsLoaded;
        }

        private static bool IsGrantedByEquippedWeapon(CharacterState characterState, ushort skillId)
        {
            if (characterState.IsWeaponGrantedSkill(skillId))
                return true;

            var bonuses = characterState.GetEquipmentBonuses();
            return bonuses.PrimaryWeaponSkillId == skillId || bonuses.SecondaryWeaponSkillId == skillId;
        }

        /// <summary>
        /// Checks static eligibility for displaying and assigning a skill in the Choose Skill picker
        /// (learned + class allowed + level/stat requirements met).
        /// Dynamic runtime checks (Mana, AG, cooldown, SafeZone, weapon state) are checked separately
        /// by <see cref="CanUseSkillNow"/> so assigned skills remain visible (greyed out) instead of vanishing.
        /// </summary>
        public static SkillEligibilityResult CheckAssignable(CharacterState? characterState, ushort skillId)
        {
            if (characterState == null || skillId == 0)
                return SkillEligibilityResult.NotLearned;

            if (!characterState.HasSkill(skillId))
                return SkillEligibilityResult.NotLearned;

            var def = SkillDatabase.GetSkillDefinition(skillId);
            if (!IsSkillAllowedForClass(characterState.Class, def, skillId, characterState))
                return SkillEligibilityResult.WrongClass;

            if (def == null)
                return SkillDatabase.IsLoaded ? SkillEligibilityResult.SkillDefinitionMissing : SkillEligibilityResult.Ok;

            if (def.RequiredLevel > 0 && characterState.Level < def.RequiredLevel)
                return SkillEligibilityResult.InsufficientLevel;

            if (def.RequiredStrength > 0 && characterState.TotalStrength < def.RequiredStrength)
                return SkillEligibilityResult.InsufficientStrength;

            if (def.RequiredDexterity > 0 && characterState.TotalAgility < def.RequiredDexterity)
                return SkillEligibilityResult.InsufficientDexterity;

            if (def.RequiredEnergy > 0 && characterState.TotalEnergy < def.RequiredEnergy)
                return SkillEligibilityResult.InsufficientEnergy;

            if (def.RequiredLeadership > 0 && characterState.TotalLeadership < def.RequiredLeadership)
                return SkillEligibilityResult.InsufficientLeadership;

            return SkillEligibilityResult.Ok;
        }

        /// <summary>
        /// Full runtime usability check mirroring MU Main 5.2 <c>CNewUISkillList::RenderSkillIcon</c>
        /// and <c>GameSceneSkillController</c> (class, learned, static reqs, equipment/weapon, mount, party, Mana, AG, SafeZone).
        /// </summary>
        public static SkillEligibilityResult CanUseSkillNow(
            CharacterState? characterState,
            ushort skillId,
            bool isInSafeZone = false,
            bool isHeroDead = false,
            bool isOnCooldown = false,
            bool hasParty = false,
            bool checkResources = true)
        {
            if (isHeroDead)
                return SkillEligibilityResult.Dead;

            var assignCheck = CheckAssignable(characterState, skillId);
            if (assignCheck != SkillEligibilityResult.Ok)
                return assignCheck;

            if (characterState == null)
                return SkillEligibilityResult.NotLearned;

            var equipCheck = CheckEquipmentRequirements(characterState, skillId, hasParty);
            if (equipCheck != SkillEligibilityResult.Ok)
                return equipCheck;

            if (isInSafeZone)
                return SkillEligibilityResult.InSafeZone;

            if (isOnCooldown)
                return SkillEligibilityResult.OnCooldown;

            if (checkResources)
            {
                ushort manaCost = SkillDatabase.GetSkillManaCost(skillId);
                if (characterState.CurrentMana < manaCost)
                    return SkillEligibilityResult.InsufficientMana;

                ushort agCost = SkillDatabase.GetSkillAGCost(skillId);
                if (characterState.CurrentAbility < agCost)
                    return SkillEligibilityResult.InsufficientAg;
            }

            return SkillEligibilityResult.Ok;
        }

        /// <summary>
        /// Checks equipped weapon, shield, mount, and party requirements for a skill
        /// based on Main 5.2 <c>NewUIMainFrameWindow.cpp</c>.
        /// </summary>
        public static SkillEligibilityResult CheckEquipmentRequirements(
            CharacterState characterState,
            ushort skillId,
            bool hasParty = false)
        {
            if (characterState == null)
                return SkillEligibilityResult.Ok;

            bool hasRight = TryGetEquippedItem(characterState, OfflineItemCodec.SlotRightHand, out byte rGroup, out short rNum, out byte rDur);
            bool hasLeft = TryGetEquippedItem(characterState, OfflineItemCodec.SlotLeftHand, out byte lGroup, out short lNum, out byte lDur);
            bool hasHelper = TryGetEquippedItem(characterState, OfflineItemCodec.SlotPet, out byte hGroup, out short hNum, out byte hDur);

            bool rightActive = hasRight && rDur > 0;
            bool leftActive = hasLeft && lDur > 0;
            bool rightIsStaff = rightActive && rGroup == WeaponGroupStaff;
            bool leftIsStaff = leftActive && lGroup == WeaponGroupStaff;
            bool rightIsShield = rightActive && rGroup == WeaponGroupShield;
            bool leftIsShield = leftActive && lGroup == WeaponGroupShield;
            bool hasNonStaffWeapon =
                (rightActive && rGroup is WeaponGroupSword or WeaponGroupAxe or WeaponGroupMace or WeaponGroupSpear or WeaponGroupBow) ||
                (leftActive && lGroup is WeaponGroupSword or WeaponGroupAxe or WeaponGroupMace or WeaponGroupSpear or WeaponGroupBow);
            bool hasBowOrCrossbow =
                (rightActive && rGroup == WeaponGroupBow) ||
                (leftActive && lGroup == WeaponGroupBow);
            bool hasSpear =
                (rightActive && rGroup == WeaponGroupSpear) ||
                (leftActive && lGroup == WeaponGroupSpear);
            bool hasMount = hasHelper && hDur > 0 && hGroup == HelperGroup && (hNum == 2 || hNum == 3 || hNum == 37);
            bool hasDarkHorse = hasHelper && hDur > 0 && hGroup == HelperGroup && hNum == 4;

            // Defense (18) requires an equipped shield
            if (skillId == SkillDefense && !(leftIsShield || rightIsShield))
                return SkillEligibilityResult.MissingShield;

            // Teleport Ally (15) requires being in a party
            if (skillId == SkillTeleportAlly && !hasParty)
                return SkillEligibilityResult.NoParty;

            // Earthshake (62) requires Dark Horse equipped with durability > 0
            if (skillId == SkillEarthshake && !hasDarkHorse)
                return SkillEligibilityResult.MissingDarkHorse;

            // Impale (47) requires mount (Uniria/Dinorant/Fenrir) + spear
            if (skillId == SkillImpale)
            {
                if (!hasMount)
                    return SkillEligibilityResult.MissingMount;
                if (!hasSpear)
                    return SkillEligibilityResult.MissingWeapon;
            }

            // Weapon skill melee attacks (Falling Slash, Lunge, Uppercut, Cyclone, Slash) & Twisting Slash / Rageful Blow / Death Stab / Fire Slash / Power Slash / Spiral Slash
            if (skillId is SkillTwistingSlash or SkillRagefulBlow or SkillDeathStab or SkillFireSlash or SkillPowerSlash or SkillSpiralSlash)
            {
                if (!hasNonStaffWeapon || rightIsStaff || leftIsStaff)
                    return SkillEligibilityResult.MissingWeapon;
            }

            if (skillId is SkillFallingSlash or SkillLunge or SkillUppercut or SkillCyclone or SkillSlash)
            {
                if (!hasNonStaffWeapon)
                    return SkillEligibilityResult.MissingWeapon;
            }

            // Bow/Crossbow skills (Triple Shot, Ice Arrow, Penetration, Multi-Shot)
            if (skillId is SkillTripleShot or SkillIceArrow or SkillPenetration or SkillMultiShot)
            {
                if (!hasBowOrCrossbow)
                    return SkillEligibilityResult.MissingWeapon;
            }

            // Rage Fighter glove check: if a weapon is equipped, must be RF glove (group 0, usually numbers 32..36 or melee) —
            // allow bare-handed RF or melee weapon; only block staffs/bows.
            if (skillId is SkillKillingBlow or SkillBeastUppercut or SkillChainDrive or SkillDarkSide or SkillDragonRoar or SkillDragonSlasher or SkillPhoenixShot)
            {
                if (rightIsStaff || leftIsStaff || hasBowOrCrossbow)
                    return SkillEligibilityResult.InvalidWeaponForSkill;
            }

            return SkillEligibilityResult.Ok;
        }

        private static bool TryGetEquippedItem(
            CharacterState characterState,
            byte slot,
            out byte group,
            out short number,
            out byte durability)
        {
            group = 0;
            number = 0;
            durability = 0;

            if (!characterState.TryGetInventoryItem(slot, out var raw) || raw == null || raw.Length < 3)
                return false;

            if (!ItemDataParser.TryGetGroupAndNumber(raw, out group, out number))
                return false;

            durability = ItemDatabase.GetItemDurability(raw);
            return true;
        }

        /// <summary>
        /// Returns all skills the character has actually learned that are valid for the character's Class ID
        /// and satisfy static requirements (Level, STR, DEX, ENE, CMD).
        /// Ordered consistently by Skill Name then Skill ID.
        /// </summary>
        public static List<SkillEntryState> GetEligibleSkillsForPicker(CharacterState? characterState)
        {
            var result = new List<SkillEntryState>();
            if (characterState == null)
                return result;

            foreach (var entry in characterState.GetSkills())
            {
                if (entry == null || entry.SkillId == 0)
                    continue;

                if (CheckAssignable(characterState, entry.SkillId) == SkillEligibilityResult.Ok)
                {
                    result.Add(entry);
                }
            }

            result.Sort((a, b) =>
            {
                int cmp = string.Compare(
                    SkillDatabase.GetSkillName(a.SkillId),
                    SkillDatabase.GetSkillName(b.SkillId),
                    StringComparison.OrdinalIgnoreCase);
                return cmp != 0 ? cmp : a.SkillId.CompareTo(b.SkillId);
            });

            return result;
        }

        /// <summary>
        /// Formats a concise Vietnamese reason message for UI notices and status badges.
        /// </summary>
        public static string FormatFailureMessage(SkillEligibilityResult result, ushort skillId = 0, float cooldownSeconds = 0f)
        {
            var def = skillId > 0 ? SkillDatabase.GetSkillDefinition(skillId) : null;
            return result switch
            {
                SkillEligibilityResult.Ok => string.Empty,
                SkillEligibilityResult.NotLearned => "Kỹ năng chưa được học.",
                SkillEligibilityResult.WrongClass => "Class hiện tại không thể dùng kỹ năng này.",
                SkillEligibilityResult.InsufficientLevel => def != null && def.RequiredLevel > 0
                    ? $"Cần cấp {def.RequiredLevel}."
                    : "Chưa đủ cấp độ.",
                SkillEligibilityResult.InsufficientStrength => def != null && def.RequiredStrength > 0
                    ? $"Cần Sức mạnh {def.RequiredStrength}."
                    : "Chưa đủ Sức mạnh.",
                SkillEligibilityResult.InsufficientDexterity => def != null && def.RequiredDexterity > 0
                    ? $"Cần Nhanh nhẹn {def.RequiredDexterity}."
                    : "Chưa đủ Nhanh nhẹn.",
                SkillEligibilityResult.InsufficientEnergy => def != null && def.RequiredEnergy > 0
                    ? $"Cần Năng lượng {def.RequiredEnergy}."
                    : "Chưa đủ Năng lượng.",
                SkillEligibilityResult.InsufficientLeadership => def != null && def.RequiredLeadership > 0
                    ? $"Cần Mệnh lệnh {def.RequiredLeadership}."
                    : "Chưa đủ Mệnh lệnh.",
                SkillEligibilityResult.MissingWeapon => "Cần trang bị vũ khí phù hợp.",
                SkillEligibilityResult.InvalidWeaponForSkill => "Vũ khí hiện tại không tương thích.",
                SkillEligibilityResult.MissingDarkHorse => "Cần trang bị Chiến mã (Dark Horse).",
                SkillEligibilityResult.MissingMount => "Cần thú cưỡi (Uniria/Dinorant/Fenrir).",
                SkillEligibilityResult.MissingShield => "Cần trang bị khiên.",
                SkillEligibilityResult.NoParty => "Cần tham gia tổ đội (Party).",
                SkillEligibilityResult.InsufficientMana => def != null && def.ManaCost > 0
                    ? $"Không đủ Mana (cần {def.ManaCost})."
                    : "Không đủ Mana.",
                SkillEligibilityResult.InsufficientAg => def != null && def.AbilityGaugeCost > 0
                    ? $"Không đủ AG (cần {def.AbilityGaugeCost})."
                    : "Không đủ AG.",
                SkillEligibilityResult.OnCooldown => cooldownSeconds > 0f
                    ? $"Đang hồi chiêu ({cooldownSeconds:F1}s)."
                    : "Kỹ năng đang hồi chiêu.",
                SkillEligibilityResult.InSafeZone => "Không thể dùng kỹ năng trong khu an toàn.",
                SkillEligibilityResult.Dead => "Nhân vật đã tử vong.",
                SkillEligibilityResult.TeleportUnsupported => "Kỹ năng Dịch chuyển cần chọn ô trên bản đồ.",
                SkillEligibilityResult.NoTarget => "Không có mục tiêu trong tầm.",
                SkillEligibilityResult.Busy => "Đang thực hiện động tác khác.",
                SkillEligibilityResult.SkillDefinitionMissing => "Không tìm thấy dữ liệu kỹ năng.",
                _ => "Không thể sử dụng kỹ năng này."
            };
        }
    }
}
