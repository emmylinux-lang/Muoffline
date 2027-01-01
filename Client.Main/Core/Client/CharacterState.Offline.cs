using System;
using System.Collections.Generic;
using Client.Main.Core.Utilities;

namespace Client.Main.Core.Client
{
    /// <summary>
    /// Isolated offline &amp; S6 helper extensions on <see cref="CharacterState"/> so muonline's core
    /// CharacterState.cs stays clean and easy to update from upstream.
    /// </summary>
    public sealed partial class CharacterState
    {
        private bool _equipmentBonusesDirty = true;
        private CharacterStatCalculator.EquipmentBonusSummary _cachedEquipmentBonuses;
        private readonly HashSet<ushort> _offlineWeaponGrantedSkills = new();

        public static ulong CalculateCumulativeExpForLevel(int targetLevel)
            => S6.S6ExperienceTable.GetCumulativeExpForLevel(targetLevel);

        public static ulong CalculateExperienceForNextLevel(ushort currentLevel)
            => S6.S6ExperienceTable.GetRequiredExpForNextLevel(currentLevel);

        public void InvalidateEquipmentBonuses()
        {
            _equipmentBonusesDirty = true;
        }

        public CharacterStatCalculator.EquipmentBonusSummary GetEquipmentBonuses()
        {
            if (_equipmentBonusesDirty)
            {
                _cachedEquipmentBonuses = CharacterStatCalculator.CalculateEquipmentBonuses(_inventoryItems);
                _equipmentBonusesDirty = false;
            }
            return _cachedEquipmentBonuses;
        }

        public void RecalculateAttackSpeeds()
        {
            InvalidateEquipmentBonuses();
            RecalculateAttackSpeedsFromEquipment();
        }

        public void SyncWeaponSkillsOffline()
        {
            InvalidateEquipmentBonuses();
            var bonuses = GetEquipmentBonuses();

            foreach (var oldSkillId in _offlineWeaponGrantedSkills)
            {
                if (oldSkillId != bonuses.PrimaryWeaponSkillId && oldSkillId != bonuses.SecondaryWeaponSkillId)
                    RemoveSkill(oldSkillId);
            }
            _offlineWeaponGrantedSkills.Clear();

            if (bonuses.PrimaryWeaponSkillId > 0)
            {
                ushort id = (ushort)bonuses.PrimaryWeaponSkillId;
                _offlineWeaponGrantedSkills.Add(id);
                if (!_skillList.ContainsKey(id))
                    AddOrUpdateSkill(new SkillEntryState { SkillId = id, SkillLevel = 0 });
            }
            if (bonuses.SecondaryWeaponSkillId > 0)
            {
                ushort id = (ushort)bonuses.SecondaryWeaponSkillId;
                _offlineWeaponGrantedSkills.Add(id);
                if (!_skillList.ContainsKey(id))
                    AddOrUpdateSkill(new SkillEntryState { SkillId = id, SkillLevel = 0 });
            }
        }

        public bool HasSkill(ushort skillId) => _skillList.ContainsKey(skillId);

        public bool IsWeaponGrantedSkill(ushort skillId)
        {
            if (_offlineWeaponGrantedSkills.Contains(skillId))
                return true;
            var bonuses = GetEquipmentBonuses();
            return skillId > 0 && (bonuses.PrimaryWeaponSkillId == skillId || bonuses.SecondaryWeaponSkillId == skillId);
        }

        public bool TryGetInventoryItem(byte slot, out byte[] itemData)
            => _inventoryItems.TryGetValue(slot, out itemData);

        public bool IsInventoryMovePending(byte fromSlot, byte toSlot) => false;
    }
}
