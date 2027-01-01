using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Extensions.Logging;
using Client.Main.Core.S6;
using Client.Main.Models;
using MUnique.OpenMU.Network.Packets;
using Direction = Client.Main.Models.Direction;

namespace Client.Main.Core
{
    public sealed class OfflineMonsterInfo
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public ushort MonsterId { get; set; }
        public ushort Level { get; set; }
        public byte MapId { get; set; }
        public byte X { get; set; }
        public byte Y { get; set; }
        public byte SpawnX { get; set; }
        public byte SpawnY { get; set; }
        public uint CurrentHealth { get; set; }
        public uint MaximumHealth { get; set; }
        public int DamageMin { get; set; }
        public int DamageMax { get; set; }
        public int Defense { get; set; }
        public int AttackRate { get; set; }
        public int DefenseRate { get; set; }
        public int AttackSpeedMs { get; set; } = 1600;
        public int AttackRange { get; set; } = 1;
        public int RespawnSeconds { get; set; } = 10;
        public byte MaxItemLevel { get; set; }
        public uint BaseExperience { get; set; }
        public long NextAttackTick { get; set; }
        public bool IsAlive { get; set; } = true;
        public long RespawnTick { get; set; }
    }

    public sealed class OfflineWorldService : IDisposable
    {
        private readonly ILogger<OfflineWorldService> _logger;
        private readonly OfflineSaveService _saveService;
        private readonly Timer _simulationTimer;
        private readonly object _sync = new();
        private readonly Random _rand = new();

        private bool _isRunning;
        private bool _disposed;
        private long _lastTickTime;
        private long _nextHeroAttackTick;
        private ushort _loadedMapId = ushort.MaxValue;
        private int _weaponHitCounter;
        private int _armorHitCounter;
        private int _armorRotateIndex;

        public S6RateSettings Rates { get; set; } = S6RateSettings.WebzenDefault;
        public bool IsRunning => _isRunning;
        public List<OfflineMonsterInfo> Monsters { get; } = new();
        public Func<bool> HelperEnabledProvider { get; set; }
        public Func<Core.Client.MobileHelperConfig> HelperConfigProvider { get; set; }
        public event Action<string> SystemMessageEmitted;
        public event Action<byte, byte> EquippedDurabilityChanged;
        public event Action<OfflineMonsterInfo> MonsterAttacked;

        public OfflineWorldService(OfflineSaveService saveService, ILoggerFactory loggerFactory = null)
        {
            _saveService = saveService ?? throw new ArgumentNullException(nameof(saveService));
            _logger = loggerFactory?.CreateLogger<OfflineWorldService>();
            _simulationTimer = new Timer(OnSimulationTick, null, Timeout.Infinite, Timeout.Infinite);
        }

        private void EmitSystemMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            SystemMessageEmitted?.Invoke(message);
        }

        public void Start()
        {
            lock (_sync)
            {
                if (_isRunning || _disposed) return;

                ushort mapId = _saveService.Current?.Character?.MapId ?? OfflineSaveService.DefaultMapId;
                InitializeMonstersForMap(mapId);
                _isRunning = true;
                _lastTickTime = Environment.TickCount64;
                _nextHeroAttackTick = _lastTickTime;
                _weaponHitCounter = 0;
                _armorHitCounter = 0;
                _simulationTimer.Change(1000, 200);
                _logger?.LogInformation("OfflineWorldService started on map {MapId} with {Count} Webzen S6 monsters.", mapId, Monsters.Count);
            }
        }

        public void Stop()
        {
            lock (_sync)
            {
                if (!_isRunning) return;
                _isRunning = false;
                _simulationTimer.Change(Timeout.Infinite, Timeout.Infinite);
                _logger?.LogInformation("OfflineWorldService stopped.");
            }
        }

        private void InitializeMonstersForMap(ushort mapId)
        {
            Monsters.Clear();
            _loadedMapId = mapId;

            var spawns = S6MonsterDatabase.GetSpawnsForMap(mapId);
            if (spawns.Count == 0 && mapId != 0)
            {
                _logger?.LogInformation("No cataloged S6 offline spawns for map {MapId}; keeping monster list empty.", mapId);
                return;
            }

            int index = 0;
            for (int s = 0; s < spawns.Count; s++)
            {
                var spawn = spawns[s];
                var template = S6MonsterDatabase.GetOrEstimate(spawn.MonsterId);
                int spread = Math.Max(0, (int)spawn.Spread);
                ulong baseExp = S6ExperienceTable.CalculateMonsterExperience(template.Level, template.Level, Rates.ExperienceRate);

                for (int i = 0; i < spawn.Count; i++)
                {
                    int ox = spread > 0 ? _rand.Next(-spread, spread + 1) : 0;
                    int oy = spread > 0 ? _rand.Next(-spread, spread + 1) : 0;
                    byte spawnX = (byte)Math.Clamp(spawn.X + ox, 0, 255);
                    byte spawnY = (byte)Math.Clamp(spawn.Y + oy, 0, 255);

                    Monsters.Add(new OfflineMonsterInfo
                    {
                        Id = ++index,
                        Name = template.Name,
                        MonsterId = template.MonsterId,
                        Level = template.Level,
                        MapId = (byte)Math.Min((ushort)255, mapId),
                        SpawnX = spawnX,
                        SpawnY = spawnY,
                        X = spawnX,
                        Y = spawnY,
                        MaximumHealth = template.MaxHealth,
                        CurrentHealth = template.MaxHealth,
                        DamageMin = template.DamageMin,
                        DamageMax = template.DamageMax,
                        Defense = template.Defense,
                        AttackRate = template.AttackRate,
                        DefenseRate = template.DefenseRate,
                        AttackSpeedMs = Math.Max(400, template.AttackSpeedMs),
                        AttackRange = Math.Max(1, (int)template.AttackRange),
                        RespawnSeconds = Math.Max(1, template.RespawnSeconds),
                        MaxItemLevel = template.MaxItemLevel,
                        BaseExperience = (uint)Math.Min(uint.MaxValue, baseExp),
                        IsAlive = true
                    });
                }
            }
        }

        private void OnSimulationTick(object state)
        {
            if (!_isRunning || _disposed) return;

            lock (_sync)
            {
                try
                {
                    long now = Environment.TickCount64;
                    _lastTickTime = now;

                    var save = _saveService.Current ?? _saveService.LoadOrCreate();
                    if (save?.Character == null) return;

                    var c = save.Character;
                    if (_loadedMapId != c.MapId)
                        InitializeMonstersForMap(c.MapId);

                    var cls = OfflineSaveService.ParseClass(c.Class);
                    var equip = Utilities.CharacterStatCalculator.CalculateEquipmentBonuses(c.EquippedItems);
                    int totalDefense = Utilities.CharacterStatCalculator.CalculateBaseDefense(cls, c.Agility) + equip.Defense;
                    int playerAttackRate = Utilities.CharacterStatCalculator.CalculatePvMAttackRate(cls, c.Level, c.Strength, c.Agility, c.Leadership);
                    int playerDefenseRate = Utilities.CharacterStatCalculator.CalculatePvMDefenseRate(cls, c.Agility) + equip.DefenseRate;
                    if (equip.DefenseRatePercent > 0)
                        playerDefenseRate += playerDefenseRate * equip.DefenseRatePercent / 100;
                    ushort attackSpeed = Utilities.CharacterStatCalculator.CalculateAttackSpeed(cls, c.Agility, equip.AttackSpeed);

                    for (int i = 0; i < Monsters.Count; i++)
                    {
                        var m = Monsters[i];
                        if (!m.IsAlive && now >= m.RespawnTick)
                        {
                            m.IsAlive = true;
                            m.CurrentHealth = m.MaximumHealth;
                            m.X = m.SpawnX;
                            m.Y = m.SpawnY;
                            m.NextAttackTick = 0;
                        }
                    }

                    if (c.CurrentHealth == 0)
                    {
                        c.CurrentHealth = c.MaximumHealth / 2;
                        _saveService.MarkDirty();
                        return;
                    }

                    var helperActive = HelperEnabledProvider?.Invoke() == true;
                    var helperCfg = helperActive ? HelperConfigProvider?.Invoke() : null;
                    int hpThresholdPct = helperCfg != null ? helperCfg.HpThresholdPercent : 50;
                    bool allowAutoHp = helperCfg == null || helperCfg.AutoPotion;

                    if (allowAutoHp && c.MaximumHealth > 0 &&
                        (ulong)c.CurrentHealth * 100UL < (ulong)c.MaximumHealth * (ulong)hpThresholdPct)
                    {
                        UseHealingPotion(c);
                    }

                    OfflineMonsterInfo target = null;
                    int minDst = int.MaxValue;
                    for (int i = 0; i < Monsters.Count; i++)
                    {
                        var m = Monsters[i];
                        if (!m.IsAlive) continue;
                        int dx = m.X - c.PositionX;
                        int dy = m.Y - c.PositionY;
                        int dst = dx * dx + dy * dy;
                        if (dst < minDst && dst <= 25)
                        {
                            minDst = dst;
                            target = m;
                        }
                    }

                    if (target != null)
                    {
                        Direction faceDir = DirectionExtensions.GetDirectionFromTileDifference(
                            new Microsoft.Xna.Framework.Vector2(c.PositionX, c.PositionY),
                            new Microsoft.Xna.Framework.Vector2(target.X, target.Y));
                        c.Direction = (byte)faceDir;

                        if (now >= _nextHeroAttackTick)
                        {
                            double cooldownSec = Utilities.CharacterStatCalculator.CalculateBasicAttackCooldownSeconds(attackSpeed);
                            _nextHeroAttackTick = now + (long)(cooldownSec * 1000.0);

                            DegradeWeaponDurability(c);

                            if (!S6CombatRules.RollHit(playerAttackRate, target.DefenseRate, _rand))
                            {
                                // Webzen S6 PvM Miss check (AttackRate vs monster DefenseRate).
                                return;
                            }

                            var (basePhysMin, basePhysMax) = Utilities.CharacterStatCalculator.CalculateBasePhysicalDamage(
                                cls, c.Strength, c.Agility, c.Vitality, c.Energy);
                            var (baseMagMin, baseMagMax) = Utilities.CharacterStatCalculator.CalculateBaseMagicalDamage(cls, c.Energy);

                            int minDmg = basePhysMin + equip.PhysicalMin;
                            int maxDmg = basePhysMax + equip.PhysicalMax;
                            int magMin = baseMagMin > 0 || baseMagMax > 0 ? baseMagMin + equip.MagicBonus : 0;
                            int magMax = baseMagMin > 0 || baseMagMax > 0 ? baseMagMax + equip.MagicBonus : 0;
                            if (magMax > maxDmg)
                            {
                                minDmg = magMin;
                                maxDmg = magMax;
                            }

                            int rawDamage = Utilities.CharacterStatCalculator.RollDamage(
                                minDmg, maxDmg, equip.CritRate, equip.ExcDmgRatePercent, equip.ExcDmgPercent,
                                _rand, out _, out _);
                            uint damage = (uint)S6CombatRules.CalculatePvMDamageReduction(rawDamage, target.Defense, c.Level);

                            if (target.CurrentHealth <= damage)
                            {
                                target.CurrentHealth = 0;
                                target.IsAlive = false;
                                target.RespawnTick = now + target.RespawnSeconds * 1000L;

                                if (equip.LifeOnKillCount > 0 && c.MaximumHealth > 0)
                                    c.CurrentHealth = Math.Min(c.MaximumHealth, c.CurrentHealth + (uint)(c.MaximumHealth / 8 * equip.LifeOnKillCount));
                                if (equip.ManaOnKillCount > 0 && c.MaximumMana > 0)
                                    c.CurrentMana = Math.Min(c.MaximumMana, c.CurrentMana + (uint)(c.MaximumMana / 8 * equip.ManaOnKillCount));

                                AwardMonsterExperience(c, cls, target, totalDefense);
                                ProcessDrop(c, target, equip.ZenDropBonusPercent);

                                _saveService.MarkDirty();
                            }
                            else
                            {
                                target.CurrentHealth -= damage;
                            }
                        }
                    }
                    else
                    {
                        OfflineMonsterInfo nearest = null;
                        int nearestDst = int.MaxValue;
                        for (int i = 0; i < Monsters.Count; i++)
                        {
                            var m = Monsters[i];
                            if (!m.IsAlive) continue;
                            int dx = m.X - c.PositionX;
                            int dy = m.Y - c.PositionY;
                            int dst = dx * dx + dy * dy;
                            if (dst < nearestDst)
                            {
                                nearestDst = dst;
                                nearest = m;
                            }
                        }

                        if (nearest != null && nearestDst > 4)
                        {
                            int stepX = Math.Sign(nearest.X - c.PositionX);
                            int stepY = Math.Sign(nearest.Y - c.PositionY);
                            c.PositionX = (byte)Math.Clamp(c.PositionX + stepX, 0, 255);
                            c.PositionY = (byte)Math.Clamp(c.PositionY + stepY, 0, 255);

                            Direction moveDir = DirectionExtensions.GetDirectionFromMovementDelta(stepX, stepY);
                            c.Direction = (byte)moveDir;
                        }
                    }

                    bool tookHit = false;
                    for (int i = 0; i < Monsters.Count; i++)
                    {
                        var m = Monsters[i];
                        if (!m.IsAlive || now < m.NextAttackTick) continue;

                        int dx = m.X - c.PositionX;
                        int dy = m.Y - c.PositionY;
                        int rangeSq = m.AttackRange * m.AttackRange + 1;
                        if (dx * dx + dy * dy <= Math.Max(4, rangeSq))
                        {
                            m.NextAttackTick = now + m.AttackSpeedMs;
                            MonsterAttacked?.Invoke(m);

                            if (!S6CombatRules.RollHit(m.AttackRate, playerDefenseRate, _rand))
                                continue;

                            uint monsterDmg = (uint)S6CombatRules.RollMonsterDamage(
                                m.DamageMin, m.DamageMax, totalDefense, m.Level, _rand);
                            tookHit = true;
                            c.CurrentHealth = c.CurrentHealth > monsterDmg ? c.CurrentHealth - monsterDmg : 0;
                        }
                    }

                    if (tookHit)
                        DegradeArmorDurability(c);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error in OfflineWorldService simulation tick.");
                }
            }
        }

        private void DegradeWeaponDurability(OfflineCharacterData c)
        {
            if (c?.EquippedItems == null || c.EquippedItems.Count == 0)
                return;

            _weaponHitCounter++;
            if (_weaponHitCounter < S6CombatRules.WeaponDurabilityHitInterval)
                return;
            _weaponHitCounter = 0;

            for (int i = 0; i < c.EquippedItems.Count; i++)
            {
                var item = c.EquippedItems[i];
                if (item == null || (item.Slot != OfflineItemCodec.SlotRightHand && item.Slot != OfflineItemCodec.SlotLeftHand))
                    continue;
                if (item.Group == 6 || item.Durability == 0) // Skip shields and already broken weapons
                    continue;

                var def = Utilities.ItemDatabase.GetItemDefinition(item.Group, item.Number);
                if (def != null && !Utilities.CharacterStatCalculator.IsItemActive(def, item.Durability))
                    continue;
                if (def != null && (def.Group == 5 ? def.MagicDurability : def.BaseDurability) <= 0)
                    continue;

                item.Durability--;
                OfflineItemCodec.SyncDataHex(item);
                _saveService.MarkDirty();
                EquippedDurabilityChanged?.Invoke(item.Slot, item.Durability);

                if (item.Durability == 0)
                {
                    string name = def?.Name ?? "Vũ khí";
                    EmitSystemMessage($"{name} đã HỎNG (độ bền 0) - mất tác dụng cho tới khi sửa!");
                }
                break;
            }
        }

        private void DegradeArmorDurability(OfflineCharacterData c)
        {
            if (c?.EquippedItems == null || c.EquippedItems.Count == 0)
                return;

            _armorHitCounter++;
            if (_armorHitCounter < S6CombatRules.ArmorDurabilityHitInterval)
                return;
            _armorHitCounter = 0;

            ReadOnlySpan<byte> armorSlots = stackalloc byte[] { 1, 2, 3, 4, 5, 6, 7 };
            for (int attempt = 0; attempt < armorSlots.Length; attempt++)
            {
                byte targetSlot = armorSlots[(_armorRotateIndex + attempt) % armorSlots.Length];
                for (int i = 0; i < c.EquippedItems.Count; i++)
                {
                    var item = c.EquippedItems[i];
                    if (item == null || item.Slot != targetSlot || item.Durability == 0)
                        continue;
                    if (targetSlot == OfflineItemCodec.SlotLeftHand && item.Group != 6) // only shields on left hand
                        continue;

                    var def = Utilities.ItemDatabase.GetItemDefinition(item.Group, item.Number);
                    if (def != null && (def.Group == 5 ? def.MagicDurability : def.BaseDurability) <= 0)
                        continue;

                    _armorRotateIndex = (_armorRotateIndex + attempt + 1) % armorSlots.Length;
                    item.Durability--;
                    OfflineItemCodec.SyncDataHex(item);
                    _saveService.MarkDirty();
                    EquippedDurabilityChanged?.Invoke(item.Slot, item.Durability);

                    if (item.Durability == 0)
                    {
                        string name = def?.Name ?? "Giáp";
                        EmitSystemMessage($"{name} đã HỎNG (độ bền 0) - mất tác dụng cho tới khi sửa!");
                    }
                    return;
                }
            }
        }

        private void AwardMonsterExperience(OfflineCharacterData c, CharacterClassNumber cls, OfflineMonsterInfo monster, int totalDefense)
        {
            if (c.Level >= S6GameRules.MaxLevel && S6ClassRules.IsThirdClass(cls))
            {
                ulong masterExp = S6ExperienceTable.CalculateMasterMonsterExperience(
                    monster.Level, c.Level + c.MasterLevel, Rates.MasterExperienceRate);
                AddMasterExperience(c, masterExp, monster.Name);
                return;
            }

            ulong exp = S6ExperienceTable.CalculateMonsterExperience(monster.Level, c.Level, Rates.ExperienceRate);
            AddExperience(c, cls, exp, totalDefense, monster.Name);
        }

        private void AddExperience(OfflineCharacterData c, CharacterClassNumber cls, ulong exp, int totalDefense, string sourceName = null)
        {
            if (c.Level >= S6GameRules.MaxLevel)
                return;

            // Normalize ExperienceForNextLevel to the exact cumulative Webzen S6 threshold.
            c.ExperienceForNextLevel = S6ExperienceTable.GetRequiredExpForNextLevel(c.Level);
            ulong minFloor = S6ExperienceTable.GetCumulativeExpForLevel(c.Level);
            if (c.Experience < minFloor)
                c.Experience = minFloor;

            c.Experience += exp;
            if (exp > 0)
            {
                string src = string.IsNullOrWhiteSpace(sourceName) ? string.Empty : $" ({sourceName})";
                EmitSystemMessage($"Nhận được +{exp:N0} EXP{src}.");
            }

            while (c.Level < S6GameRules.MaxLevel && c.Experience >= c.ExperienceForNextLevel)
            {
                c.Level++;
                ushort pts = S6ClassRules.GetLevelUpPoints(cls);
                c.LevelUpPoints = (ushort)Math.Min(S6GameRules.MaxStatValue, c.LevelUpPoints + pts);
                c.ExperienceForNextLevel = S6ExperienceTable.GetRequiredExpForNextLevel(c.Level);

                c.MaximumHealth = Utilities.CharacterStatCalculator.CalculateMaxHealth(cls, c.Level, c.Vitality);
                c.MaximumMana = Utilities.CharacterStatCalculator.CalculateMaxMana(cls, c.Level, c.Energy);
                c.MaximumAbility = Utilities.CharacterStatCalculator.CalculateMaxAbility(cls, c.Strength, c.Agility, c.Vitality, c.Energy, c.Leadership);
                c.MaximumShield = Utilities.CharacterStatCalculator.CalculateMaxShield(c.Level, c.Strength, c.Agility, c.Vitality, c.Energy, c.Leadership, totalDefense);
                c.CurrentHealth = c.MaximumHealth;
                c.CurrentMana = c.MaximumMana;
                c.CurrentShield = c.MaximumShield;
                c.CurrentAbility = c.MaximumAbility;

                _logger?.LogInformation("Character {Name} leveled up to Level {Level} (+{Pts} pts)!", c.Name, c.Level, pts);
                EmitSystemMessage($"Lên cấp {c.Level}! (+{pts} điểm tiềm năng)");
            }

            ulong maxExp = S6ExperienceTable.GetCumulativeExpForLevel(S6GameRules.MaxLevel);
            if (c.Level >= S6GameRules.MaxLevel && c.Experience > maxExp)
                c.Experience = maxExp;
        }

        private void AddMasterExperience(OfflineCharacterData c, ulong exp, string sourceName = null)
        {
            if (exp == 0 || c.MasterLevel >= S6GameRules.MaxMasterLevel)
                return;

            c.MasterExperienceForNextLevel = S6ExperienceTable.GetRequiredMasterExpForNextLevel(c.MasterLevel);
            ulong minFloor = S6ExperienceTable.GetCumulativeMasterExpForLevel(c.MasterLevel);
            if (c.MasterExperience < minFloor)
                c.MasterExperience = minFloor;

            c.MasterExperience += exp;
            string src = string.IsNullOrWhiteSpace(sourceName) ? string.Empty : $" ({sourceName})";
            EmitSystemMessage($"Nhận được +{exp:N0} Master EXP{src}.");

            while (c.MasterLevel < S6GameRules.MaxMasterLevel && c.MasterExperience >= c.MasterExperienceForNextLevel)
            {
                c.MasterLevel++;
                ushort pts = S6ClassRules.GetMasterLevelUpPoints();
                c.MasterLevelUpPoints = (ushort)Math.Min(S6GameRules.MaxStatValue, c.MasterLevelUpPoints + pts);
                c.MasterExperienceForNextLevel = S6ExperienceTable.GetRequiredMasterExpForNextLevel(c.MasterLevel);

                _logger?.LogInformation("Character {Name} reached Master Level {Level} (+{Pts} pts)!", c.Name, c.MasterLevel, pts);
                EmitSystemMessage($"Lên Master Level {c.MasterLevel}! (+{pts} điểm Master)");
            }
        }

        private void ProcessDrop(OfflineCharacterData c, OfflineMonsterInfo monster, int zenDropBonusPercent = 0)
        {
            var helperCfg = HelperEnabledProvider?.Invoke() == true ? HelperConfigProvider?.Invoke() : null;
            var drop = S6DropTable.RollDrop(monster.Level, monster.MaxItemLevel, zenDropBonusPercent, Rates, _rand);

            switch (drop.Kind)
            {
                case S6DropKind.Zen:
                    if (helperCfg != null && !helperCfg.LootAll && !helperCfg.LootZen)
                        return;

                    uint before = c.Zen;
                    c.Zen = S6GameRules.ClampAddZen(c.Zen, drop.ZenAmount);
                    uint gained = c.Zen >= before ? c.Zen - before : 0;
                    if (gained > 0)
                        EmitSystemMessage($"Nhặt được {gained:N0} Zen.");
                    break;

                case S6DropKind.Potion:
                    if (helperCfg != null && !helperCfg.LootAll && !helperCfg.MatchesNameFilter(drop.DisplayName))
                        return;

                    var potion = OfflineItemCodec.CreateItem(0, drop.Group, drop.Number, level: 0, durability: drop.Durability);
                    if (TryAddInventoryItem(c, potion))
                        EmitSystemMessage($"Nhặt được {drop.DisplayName} (x{drop.Durability}).");
                    else
                        EmitSystemMessage($"Túi đồ đã đầy, không thể nhặt {drop.DisplayName}.");
                    break;

                case S6DropKind.Jewel:
                    if (helperCfg != null && !helperCfg.LootAll && !helperCfg.LootJewels && !helperCfg.MatchesNameFilter(drop.DisplayName))
                        return;

                    var jewel = OfflineItemCodec.CreateItem(0, drop.Group, drop.Number, level: 0, durability: 1);
                    if (TryAddInventoryItem(c, jewel))
                        EmitSystemMessage($"Nhặt được {drop.DisplayName}.");
                    else
                        EmitSystemMessage($"Túi đồ đã đầy, không thể nhặt {drop.DisplayName}.");
                    break;

                case S6DropKind.Equipment:
                    bool isExc = drop.ExcellentFlags > 0;
                    if (helperCfg != null && !helperCfg.LootAll &&
                        !(isExc && helperCfg.LootExcellent) &&
                        !helperCfg.MatchesNameFilter(drop.DisplayName))
                        return;

                    var def = Utilities.ItemDatabase.GetItemDefinition(drop.Group, drop.Number);
                    byte dur = def != null && def.BaseDurability > 0 ? (byte)Math.Clamp(def.BaseDurability, 1, 255) : (byte)20;
                    var equipItem = OfflineItemCodec.CreateItem(
                        0, drop.Group, drop.Number, drop.Level, dur,
                        optionLevel: 0, hasLuck: drop.HasLuck, hasSkill: drop.HasSkill, excellentFlags: drop.ExcellentFlags);
                    string prefix = isExc ? "Excellent " : string.Empty;
                    string suffix = drop.Level > 0 ? $" +{drop.Level}" : string.Empty;
                    if (TryAddInventoryItem(c, equipItem))
                        EmitSystemMessage($"Nhặt được {prefix}{drop.DisplayName}{suffix}.");
                    else
                        EmitSystemMessage($"Túi đồ đã đầy, không thể nhặt {prefix}{drop.DisplayName}{suffix}.");
                    break;
            }
        }

        private bool TryAddInventoryItem(OfflineCharacterData c, OfflineItemData item)
        {
            if (item == null) return false;
            c.InventoryItems ??= new List<OfflineItemData>();

            var (w, h) = Utilities.InventoryGridHelper.GetItemSize(item.Group, item.Number);
            if (!Utilities.InventoryGridHelper.TryFindFirstFreeSlotOffline(
                    c.InventoryItems,
                    w,
                    h,
                    c.InventoryExpansionState,
                    out byte freeSlot))
            {
                return false;
            }

            item.Slot = freeSlot;
            c.InventoryItems.Add(item);
            return true;
        }

        private void UseHealingPotion(OfflineCharacterData c)
        {
            if (c.InventoryItems == null) return;
            for (int i = 0; i < c.InventoryItems.Count; i++)
            {
                var item = c.InventoryItems[i];
                if (item == null)
                    continue;

                int healPct = S6CombatRules.GetHealingPotionPercent(item.Group, item.Number);
                if (healPct <= 0)
                    continue;

                uint healAmount = S6CombatRules.CalculatePotionRestoreAmount(c.MaximumHealth, healPct);
                c.CurrentHealth = Math.Min(c.MaximumHealth, c.CurrentHealth + healAmount);
                if (item.Durability > 1)
                {
                    item.Durability--;
                    OfflineItemCodec.SyncDataHex(item);
                }
                else
                {
                    c.InventoryItems.RemoveAt(i);
                }
                break;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                _isRunning = false;
                _simulationTimer?.Dispose();
            }
        }
    }
}
