#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Core.Admin
{
    public enum AccountRole
    {
        Normal = 0,
        Vip = 1,
        GameMaster = 2,
        Admin = 3
    }

    public enum StorageKind
    {
        Equipped = 0,
        Inventory = 1,
        Vault = 2
    }

    public enum ServerConnectionKind
    {
        OfflineLocal = 0,
        OpenMuRestApi = 1,
        OpenMuGmChat = 2
    }

    [Flags]
    public enum AdminCapabilities
    {
        None = 0,
        Accounts = 1 << 0,
        RolesAndBan = 1 << 1,
        WCoin = 1 << 2,
        Characters = 1 << 3,
        StatsAndZen = 1 << 4,
        Teleport = 1 << 5,
        Inventory = 1 << 6,
        Vault = 1 << 7,
        Skills = 1 << 8,
        Backups = 1 << 9,
        LiveApply = 1 << 10,
        AllOffline = Accounts | RolesAndBan | WCoin | Characters | StatsAndZen | Teleport | Inventory | Vault | Skills | Backups | LiveApply
    }

    public sealed class ServerProfile
    {
        public string Id { get; set; } = "local_offline";
        public string Name { get; set; } = "MU Offline (Trên máy)";
        public ServerConnectionKind Kind { get; set; } = ServerConnectionKind.OfflineLocal;
        public string ApiBaseUrl { get; set; } = string.Empty;
        public string ApiToken { get; set; } = string.Empty;
        public string Description { get; set; } = "Chỉnh sửa trực tiếp dữ liệu Offline và áp dụng ngay vào nhân vật.";
        public bool IsDefault { get; set; }
    }

    public sealed class AdminAccountSummary
    {
        public string AccountId { get; set; } = string.Empty;
        public string AccountName { get; set; } = string.Empty;
        public AccountRole Role { get; set; }
        public bool IsBanned { get; set; }
        public long WCoinC { get; set; }
        public long WCoinP { get; set; }
        public long GoblinPoints { get; set; }
        public int CharacterCount { get; set; }
    }

    public sealed class AdminAccountDetail
    {
        public string AccountId { get; set; } = string.Empty;
        public string AccountName { get; set; } = string.Empty;
        public AccountRole Role { get; set; }
        public int VipLevel { get; set; }
        public string VipExpireUtc { get; set; } = string.Empty;
        public bool IsBanned { get; set; }
        public string BanReason { get; set; } = string.Empty;
        public long WCoinC { get; set; }
        public long WCoinP { get; set; }
        public long GoblinPoints { get; set; }
        public uint VaultZen { get; set; }
        public byte VaultExpansionState { get; set; }
        public List<AdminItemSpec> VaultItems { get; set; } = new();
    }

    public sealed class AdminCharacterSummary
    {
        public string CharacterId { get; set; } = string.Empty;
        public string AccountId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public CharacterClassNumber Class { get; set; }
        public ushort Level { get; set; }
        public int Resets { get; set; }
        public ushort MapId { get; set; }
        public byte CtlCode { get; set; }
        public uint Zen { get; set; }
        public bool IsActive { get; set; }
    }

    public sealed class AdminSkillEntry
    {
        public ushort SkillId { get; set; }
        public byte SkillLevel { get; set; } = 1;
    }

    public sealed class AdminItemSpec
    {
        public byte Slot { get; set; }
        public byte Group { get; set; }
        public short Number { get; set; }
        public byte Level { get; set; }
        public byte Durability { get; set; } = 1;
        public byte OptionLevel { get; set; }
        public byte OptionType { get; set; }
        public bool HasLuck { get; set; }
        public bool HasSkill { get; set; }
        public byte ExcellentFlags { get; set; }
        public byte AncientDiscriminator { get; set; }
        public byte AncientBonusOption { get; set; }
        public byte HarmonyOption { get; set; }
        public bool HasGuardian { get; set; }
        public byte SocketBonusOption { get; set; }
        public byte[]? SocketOptions { get; set; }
        public string DataHex { get; set; } = string.Empty;

        public AdminItemSpec Clone(byte? newSlot = null)
        {
            return new AdminItemSpec
            {
                Slot = newSlot ?? Slot,
                Group = Group,
                Number = Number,
                Level = Level,
                Durability = Durability,
                OptionLevel = OptionLevel,
                OptionType = OptionType,
                HasLuck = HasLuck,
                HasSkill = HasSkill,
                ExcellentFlags = ExcellentFlags,
                AncientDiscriminator = AncientDiscriminator,
                AncientBonusOption = AncientBonusOption,
                HarmonyOption = HarmonyOption,
                HasGuardian = HasGuardian,
                SocketBonusOption = SocketBonusOption,
                SocketOptions = SocketOptions != null ? (byte[])SocketOptions.Clone() : null,
                DataHex = DataHex
            };
        }
    }

    public sealed class AdminCharacterDetail
    {
        public string CharacterId { get; set; } = string.Empty;
        public string AccountId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public CharacterClassNumber Class { get; set; }
        public ushort Level { get; set; } = 1;
        public int Resets { get; set; }
        public int GrandResets { get; set; }
        public byte CtlCode { get; set; }
        public int PkLevel { get; set; }
        public int PkCount { get; set; }
        public ulong Experience { get; set; }
        public ushort LevelUpPoints { get; set; }
        public ushort MasterLevel { get; set; }
        public ulong MasterExperience { get; set; }
        public ushort MasterLevelUpPoints { get; set; }
        public ushort MapId { get; set; }
        public byte PositionX { get; set; }
        public byte PositionY { get; set; }
        public ushort Strength { get; set; }
        public ushort Agility { get; set; }
        public ushort Vitality { get; set; }
        public ushort Energy { get; set; }
        public ushort Leadership { get; set; }
        public uint CurrentHealth { get; set; }
        public uint MaximumHealth { get; set; }
        public uint CurrentMana { get; set; }
        public uint MaximumMana { get; set; }
        public uint CurrentShield { get; set; }
        public uint MaximumShield { get; set; }
        public uint CurrentAbility { get; set; }
        public uint MaximumAbility { get; set; }
        public uint Zen { get; set; }
        public byte InventoryExpansionState { get; set; }
        public bool IsActive { get; set; }
        public List<AdminItemSpec> EquippedItems { get; set; } = new();
        public List<AdminItemSpec> InventoryItems { get; set; } = new();
        public List<AdminSkillEntry> Skills { get; set; } = new();
    }

    public sealed class CharacterStatsPatch
    {
        public CharacterClassNumber? Class { get; set; }
        public ushort? Level { get; set; }
        public int? Resets { get; set; }
        public int? GrandResets { get; set; }
        public ushort? LevelUpPoints { get; set; }
        public ushort? MasterLevel { get; set; }
        public ushort? MasterLevelUpPoints { get; set; }
        public ushort? Strength { get; set; }
        public ushort? Agility { get; set; }
        public ushort? Vitality { get; set; }
        public ushort? Energy { get; set; }
        public ushort? Leadership { get; set; }
        public uint? Zen { get; set; }
        public byte? CtlCode { get; set; }
        public int? PkLevel { get; set; }
        public int? PkCount { get; set; }
        public byte? InventoryExpansionState { get; set; }
        public bool RestoreVitals { get; set; } = true;
    }

    public sealed class AdminActionResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public byte? AssignedSlot { get; set; }

        public static AdminActionResult Ok(string message, byte? assignedSlot = null)
            => new() { Success = true, Message = message, AssignedSlot = assignedSlot };

        public static AdminActionResult Fail(string message)
            => new() { Success = false, Message = message };
    }

    public sealed class AdminBackupEntry
    {
        public string FileName { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; }
        public long SizeBytes { get; set; }
    }

    public sealed class AdminAuditEntry
    {
        public string TimestampUtc { get; set; } = string.Empty;
        public string ServerId { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string Target { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
    }

    public sealed class AdminRoleUpdateRequest
    {
        public int Role { get; set; }
        public int VipLevel { get; set; }
        public string VipExpireUtc { get; set; } = string.Empty;
        public bool IsBanned { get; set; }
        public string BanReason { get; set; } = string.Empty;
    }

    public sealed class AdminCurrencyAdjustRequest
    {
        public long DeltaWCoinC { get; set; }
        public long DeltaWCoinP { get; set; }
        public long DeltaGoblinPoints { get; set; }
    }

    public sealed class AdminTeleportRequest
    {
        public ushort MapId { get; set; }
        public byte X { get; set; }
        public byte Y { get; set; }
    }

    public sealed class AdminStorageItemRequest
    {
        public StorageKind Storage { get; set; }
        public byte? PreferredSlot { get; set; }
        public AdminItemSpec Item { get; set; } = new();
    }

    public sealed class AdminCreateCharacterRequest
    {
        public string Name { get; set; } = string.Empty;
        public CharacterClassNumber Class { get; set; }
    }

    [JsonSourceGenerationOptions(
        WriteIndented = true,
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonSerializable(typeof(List<ServerProfile>))]
    [JsonSerializable(typeof(List<AdminAuditEntry>))]
    [JsonSerializable(typeof(List<AdminAccountSummary>))]
    [JsonSerializable(typeof(AdminAccountDetail))]
    [JsonSerializable(typeof(List<AdminCharacterSummary>))]
    [JsonSerializable(typeof(AdminCharacterDetail))]
    [JsonSerializable(typeof(CharacterStatsPatch))]
    [JsonSerializable(typeof(List<AdminSkillEntry>))]
    [JsonSerializable(typeof(AdminItemSpec))]
    [JsonSerializable(typeof(AdminActionResult))]
    [JsonSerializable(typeof(List<AdminBackupEntry>))]
    [JsonSerializable(typeof(AdminRoleUpdateRequest))]
    [JsonSerializable(typeof(AdminCurrencyAdjustRequest))]
    [JsonSerializable(typeof(AdminTeleportRequest))]
    [JsonSerializable(typeof(AdminStorageItemRequest))]
    [JsonSerializable(typeof(AdminCreateCharacterRequest))]
    [JsonSerializable(typeof(Dictionary<string, string>))]
    internal sealed partial class AdminJsonContext : JsonSerializerContext
    {
    }
}
