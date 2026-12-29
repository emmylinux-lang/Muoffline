using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Extensions.Logging;
using Client.Main.Models;

namespace Client.Main.Core
{
    public sealed class OfflineMonsterInfo
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public ushort MonsterId { get; set; }
        public byte MapId { get; set; }
        public byte X { get; set; }
        public byte Y { get; set; }
        public byte SpawnX { get; set; }
        public byte SpawnY { get; set; }
        public uint CurrentHealth { get; set; }
        public uint MaximumHealth { get; set; }
        public uint BaseExperience { get; set; }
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
        private int _weaponHitCounter;
        private int _armorHitCounter;
        private int _armorRotateIndex;

        public bool IsRunning => _isRunning;
        public List<OfflineMonsterInfo> Monsters { get; } = new();
        public Func<bool> HelperEnabledProvider { get; set; }
        public Func<Core.Client.MuHelperConfig> HelperConfigProvider { get; set; }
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

                InitializeLorenciaMonsters();
                _isRunning = true;
                _lastTickTime = Environment.TickCount64;
                _nextHeroAttackTick = _lastTickTime;
                _weaponHitCounter = 0;
                _armorHitCounter = 0;
                _simulationTimer.Change(1000, 200);
                _logger?.LogInformation("OfflineWorldService started with {Count} monsters in Lorencia.", Monsters.Count);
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

        private void InitializeLorenciaMonsters()
        {
            Monsters.Clear();
            var monsterTemplates = new[]
            {
                (name: "Bull Fighter", id: (ushort)0, hp: 120u, exp: 35u, count: 4),
                (name: "Hound", id: (ushort)1, hp: 90u, exp: 25u, count: 4),
                (name: "Budge Dragon", id: (ushort)2, hp: 150u, exp: 50u, count: 3),
                (name: "Spider", id: (ushort)3, hp: 70u, exp: 18u, count: 4),
                (name: "Elite Bull Fighter", id: (ushort)4, hp: 200u, exp: 80u, count: 2),
                (name: "Lich", id: (ushort)6, hp: 250u, exp: 110u, count: 2),
                (name: "Giant", id: (ushort)7, hp: 320u, exp: 150u, count: 2),
                (name: "Skeleton Warrior", id: (ushort)14, hp: 400u, exp: 200u, count: 2)
            };

            int index = 0;
            foreach (var template in monsterTemplates)
            {
                for (int i = 0; i < template.count; i++)
                {
                    byte spawnX = (byte)(120 + _rand.Next(21));
                    byte spawnY = (byte)(120 + _rand.Next(21));
                    Monsters.Add(new OfflineMonsterInfo
                    {
                        Id = ++index,
                        Name = template.name,
                        MonsterId = template.id,
                        MapId = 0,
                        SpawnX = spawnX,
                        SpawnY = spawnY,
                        X = spawnX,
                        Y = spawnY,
                        MaximumHealth = template.hp,
                        CurrentHealth = template.hp,
                        BaseExperience = template.exp,
                        IsAlive = true
                    });
                }
            }
        }

        private long _nextMonsterAttackTick;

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
                    var cls = OfflineSaveService.ParseClass(c.Class);
                    var equip = Utilities.CharacterStatCalculator.CalculateEquipmentBonuses(c.EquippedItems);
                    int totalDefense = Utilities.CharacterStatCalculator.CalculateBaseDefense(cls, c.Agility) + equip.Defense;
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

                            uint damage = (uint)Utilities.CharacterStatCalculator.RollDamage(
                                minDmg, maxDmg, equip.CritRate, equip.ExcDmgRatePercent, equip.ExcDmgPercent,
                                _rand, out _, out _);

                            DegradeWeaponDurability(c);

                            if (target.CurrentHealth <= damage)
                            {
                                target.CurrentHealth = 0;
                                target.IsAlive = false;
                                target.RespawnTick = now + _rand.Next(5000, 10001);

                                if (equip.LifeOnKillCount > 0 && c.MaximumHealth > 0)
                                    c.CurrentHealth = Math.Min(c.MaximumHealth, c.CurrentHealth + (uint)(c.MaximumHealth / 8 * equip.LifeOnKillCount));
                                if (equip.ManaOnKillCount > 0 && c.MaximumMana > 0)
                                    c.CurrentMana = Math.Min(c.MaximumMana, c.CurrentMana + (uint)(c.MaximumMana / 8 * equip.ManaOnKillCount));

                                ulong expGain = target.BaseExperience * 10;
                                AddExperience(c, expGain, totalDefense, target.Name);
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
                            c.PositionX = (byte)(c.PositionX + stepX);
                            c.PositionY = (byte)(c.PositionY + stepY);

                            Direction moveDir = DirectionExtensions.GetDirectionFromMovementDelta(stepX, stepY);
                            c.Direction = (byte)moveDir;
                        }
                    }

                    if (now >= _nextMonsterAttackTick)
                    {
                        _nextMonsterAttackTick = now + 500;
                        bool tookHit = false;
                        for (int i = 0; i < Monsters.Count; i++)
                        {
                            var m = Monsters[i];
                            if (!m.IsAlive) continue;
                            int dx = m.X - c.PositionX;
                            int dy = m.Y - c.PositionY;
                            if (dx * dx + dy * dy <= 4)
                            {
                                int rawMonsterDmg = Math.Max(1, 10 + m.MonsterId * 3);
                                uint monsterDmg = (uint)Utilities.CharacterStatCalculator.CalculateIncomingDamage(rawMonsterDmg, totalDefense);
                                tookHit = true;
                                if (c.CurrentHealth > monsterDmg)
                                {
                                    c.CurrentHealth -= monsterDmg;
                                }
                                else
                                {
                                    c.CurrentHealth = 0;
                                }
                                MonsterAttacked?.Invoke(m);
                            }
                        }

                        if (tookHit)
                            DegradeArmorDurability(c);
                    }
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
            if (_weaponHitCounter < 6)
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
            if (_armorHitCounter < 5)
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

        private void AddExperience(OfflineCharacterData c, ulong exp, int totalDefense, string sourceName = null)
        {
            c.Experience += exp;
            if (exp > 0)
            {
                string src = string.IsNullOrWhiteSpace(sourceName) ? string.Empty : $" ({sourceName})";
                EmitSystemMessage($"Nhận được +{exp:N0} EXP{src}.");
            }

            while (c.Experience >= c.ExperienceForNextLevel && c.Level < 400)
            {
                c.Experience -= c.ExperienceForNextLevel;
                c.Level++;
                c.LevelUpPoints += 5;
                c.ExperienceForNextLevel = (ulong)(c.Level * c.Level * 100 + 2000);

                var cls = OfflineSaveService.ParseClass(c.Class);
                c.MaximumHealth = Utilities.CharacterStatCalculator.CalculateMaxHealth(cls, c.Level, c.Vitality);
                c.MaximumMana = Utilities.CharacterStatCalculator.CalculateMaxMana(cls, c.Level, c.Energy);
                c.MaximumAbility = Utilities.CharacterStatCalculator.CalculateMaxAbility(cls, c.Strength, c.Agility, c.Vitality, c.Energy, c.Leadership);
                c.MaximumShield = Utilities.CharacterStatCalculator.CalculateMaxShield(c.Level, c.Strength, c.Agility, c.Vitality, c.Energy, c.Leadership, totalDefense);
                c.CurrentHealth = c.MaximumHealth;
                c.CurrentMana = c.MaximumMana;
                c.CurrentShield = c.MaximumShield;
                c.CurrentAbility = c.MaximumAbility;

                _logger?.LogInformation("Character {Name} leveled up to Level {Level}!", c.Name, c.Level);
                EmitSystemMessage($"Lên cấp {c.Level}! (+5 điểm tiềm năng)");
            }
        }

        private void ProcessDrop(OfflineCharacterData c, OfflineMonsterInfo monster, int zenDropBonusPercent = 0)
        {
            var helperCfg = HelperEnabledProvider?.Invoke() == true ? HelperConfigProvider?.Invoke() : null;
            int roll = _rand.Next(100);
            if (roll < 60)
            {
                if (helperCfg != null && !helperCfg.LootAll && !helperCfg.LootZen)
                    return;

                uint zenAmount = (uint)(500 + monster.MonsterId * 200 + _rand.Next(1000));
                if (zenDropBonusPercent > 0)
                    zenAmount = (uint)Math.Min(uint.MaxValue, (long)zenAmount + (long)zenAmount * zenDropBonusPercent / 100);
                c.Zen += zenAmount;
                EmitSystemMessage($"Nhặt được {zenAmount:N0} Zen.");
            }
            else if (roll < 85)
            {
                if (_rand.Next(2) == 0)
                {
                    if (helperCfg != null && !helperCfg.LootAll && !helperCfg.MatchesNameFilter("Healing Potion") && !helperCfg.MatchesNameFilter("Bình Máu"))
                        return;

                    if (TryAddInventoryItem(c, OfflineItemCodec.CreateHealingPotion(0, 3)))
                        EmitSystemMessage("Nhặt được Bình Máu (x3).");
                    else
                        EmitSystemMessage("Túi đồ đã đầy, không thể nhặt Bình Máu.");
                }
                else
                {
                    if (helperCfg != null && !helperCfg.LootAll && !helperCfg.MatchesNameFilter("Short Sword"))
                        return;

                    if (TryAddInventoryItem(c, OfflineItemCodec.CreateShortSword(0)))
                        EmitSystemMessage("Nhặt được Short Sword.");
                    else
                        EmitSystemMessage("Túi đồ đã đầy, không thể nhặt Short Sword.");
                }
            }
            else
            {
                (byte group, short number, string name)[] jewelTemplates =
                {
                    (14, 13, "Jewel of Bless"),
                    (14, 14, "Jewel of Soul"),
                    (12, 15, "Jewel of Chaos"),
                    (14, 16, "Jewel of Life")
                };
                var jewel = jewelTemplates[_rand.Next(jewelTemplates.Length)];
                if (helperCfg != null && !helperCfg.LootAll && !helperCfg.LootJewels && !helperCfg.MatchesNameFilter(jewel.name))
                    return;

                var jewelItem = OfflineItemCodec.CreateItem(0, group: jewel.group, number: jewel.number, level: 0, durability: 1);
                if (TryAddInventoryItem(c, jewelItem))
                    EmitSystemMessage($"Nhặt được {jewel.name}.");
                else
                    EmitSystemMessage($"Túi đồ đã đầy, không thể nhặt {jewel.name}.");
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
                if (item != null && item.Group == OfflineItemCodec.GroupPotions && (item.Number == OfflineItemCodec.ItemHealingPotion || item.Number == OfflineItemCodec.ItemSmallHealingPotion))
                {
                    c.CurrentHealth = Math.Min(c.MaximumHealth, c.CurrentHealth + 50);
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

