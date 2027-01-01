#nullable enable
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Core.Admin
{
    /// <summary>
    /// Unified management contract shared by Local Offline saves and Online OpenMU Admin APIs.
    /// </summary>
    public interface IMuAdminProvider
    {
        ServerProfile Profile { get; }
        AdminCapabilities Capabilities { get; }

        Task<IReadOnlyList<AdminAccountSummary>> GetAccountsAsync(string? search = null, CancellationToken ct = default);
        Task<AdminAccountDetail?> GetAccountAsync(string accountId, CancellationToken ct = default);
        Task<AdminActionResult> UpdateAccountRoleAsync(string accountId, AdminRoleUpdateRequest request, CancellationToken ct = default);
        Task<AdminActionResult> AdjustCurrenciesAsync(string accountId, AdminCurrencyAdjustRequest request, CancellationToken ct = default);
        Task<AdminActionResult> SetVaultZenAsync(string accountId, uint vaultZen, CancellationToken ct = default);

        Task<IReadOnlyList<AdminCharacterSummary>> GetCharactersAsync(string? accountId = null, string? search = null, CancellationToken ct = default);
        Task<AdminCharacterDetail?> GetCharacterAsync(string characterId, CancellationToken ct = default);
        Task<AdminActionResult> CreateCharacterAsync(string accountId, string name, CharacterClassNumber characterClass, CancellationToken ct = default);
        Task<AdminActionResult> DeleteCharacterAsync(string characterId, CancellationToken ct = default);
        Task<AdminActionResult> SelectActiveCharacterAsync(string characterId, CancellationToken ct = default);
        Task<AdminActionResult> UpdateCharacterStatsAsync(string characterId, CharacterStatsPatch patch, CancellationToken ct = default);
        Task<AdminActionResult> TeleportCharacterAsync(string characterId, ushort mapId, byte x, byte y, CancellationToken ct = default);
        Task<AdminActionResult> UpsertSkillsAsync(string characterId, IReadOnlyList<AdminSkillEntry> skills, CancellationToken ct = default);

        Task<AdminActionResult> AddItemAsync(string targetId, StorageKind storage, AdminItemSpec item, byte? preferredSlot = null, CancellationToken ct = default);
        Task<AdminActionResult> UpdateItemAsync(string targetId, StorageKind storage, byte slot, AdminItemSpec item, CancellationToken ct = default);
        Task<AdminActionResult> RemoveItemAsync(string targetId, StorageKind storage, byte slot, CancellationToken ct = default);
        Task<AdminActionResult> ClearStorageAsync(string targetId, StorageKind storage, CancellationToken ct = default);
        Task<AdminActionResult> RepairAllItemsAsync(string targetId, StorageKind storage, CancellationToken ct = default);

        Task<IReadOnlyList<AdminBackupEntry>> ListBackupsAsync(CancellationToken ct = default);
        Task<AdminActionResult> CreateBackupAsync(string reason = "manual", CancellationToken ct = default);
        Task<AdminActionResult> RestoreBackupAsync(string fileName, CancellationToken ct = default);
    }
}
