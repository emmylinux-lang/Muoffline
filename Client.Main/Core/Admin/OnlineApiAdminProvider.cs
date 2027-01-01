#nullable enable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Core.Admin
{
    /// <summary>
    /// HTTPS REST adapter targeting an OpenMU Companion Admin API (PostgreSQL backend).
    /// Shares the exact same IMuAdminProvider contract and UI screens as OfflineJsonAdminProvider.
    /// </summary>
    public sealed class OnlineApiAdminProvider : IMuAdminProvider, IDisposable
    {
        private readonly HttpClient _http;
        private readonly bool _ownsClient;
        private readonly Action<string, string, string>? _auditRecorder;

        public ServerProfile Profile { get; }
        public AdminCapabilities Capabilities => AdminCapabilities.AllOffline & ~AdminCapabilities.LiveApply;

        public OnlineApiAdminProvider(
            ServerProfile profile,
            HttpClient? httpClient = null,
            Action<string, string, string>? auditRecorder = null)
        {
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            _ownsClient = httpClient == null;
            _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            _auditRecorder = auditRecorder;

            if (!string.IsNullOrWhiteSpace(profile.ApiToken))
            {
                _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", profile.ApiToken.Trim());
            }
        }

        private string BuildUrl(string relativePath)
        {
            string baseUrl = (Profile.ApiBaseUrl ?? string.Empty).Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(baseUrl))
                throw new InvalidOperationException("Chưa cấu hình ApiBaseUrl cho server online.");
            return $"{baseUrl}/{relativePath.TrimStart('/')}";
        }

        private async Task<T?> GetJsonAsync<T>(string path, JsonTypeInfo<T> typeInfo, CancellationToken ct)
        {
            using var resp = await _http.GetAsync(BuildUrl(path), ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return JsonSerializer.Deserialize(body, typeInfo);
        }

        private async Task<AdminActionResult> SendJsonAsync<TBody>(
            HttpMethod method,
            string path,
            TBody? body,
            JsonTypeInfo<TBody>? bodyTypeInfo,
            string auditAction,
            string auditTarget,
            CancellationToken ct)
        {
            try
            {
                using var req = new HttpRequestMessage(method, BuildUrl(path));
                if (body != null && bodyTypeInfo != null)
                {
                    string json = JsonSerializer.Serialize(body, bodyTypeInfo);
                    req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                }

                using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
                string respText = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    return AdminActionResult.Fail($"HTTP {(int)resp.StatusCode}: {respText}");

                AdminActionResult? parsed = null;
                if (!string.IsNullOrWhiteSpace(respText))
                {
                    try { parsed = JsonSerializer.Deserialize(respText, AdminJsonContext.Default.AdminActionResult); }
                    catch { }
                }

                _auditRecorder?.Invoke(auditAction, auditTarget, parsed?.Message ?? "OK");
                return parsed ?? AdminActionResult.Ok("Đã thực thi trên server online.");
            }
            catch (Exception ex)
            {
                return AdminActionResult.Fail($"Lỗi kết nối API: {ex.Message}");
            }
        }

        public async Task<IReadOnlyList<AdminAccountSummary>> GetAccountsAsync(string? search = null, CancellationToken ct = default)
        {
            string q = string.IsNullOrWhiteSpace(search) ? string.Empty : $"?search={Uri.EscapeDataString(search.Trim())}";
            var res = await GetJsonAsync($"api/admin/accounts{q}", AdminJsonContext.Default.ListAdminAccountSummary, ct).ConfigureAwait(false);
            return res ?? (IReadOnlyList<AdminAccountSummary>)Array.Empty<AdminAccountSummary>();
        }

        public Task<AdminAccountDetail?> GetAccountAsync(string accountId, CancellationToken ct = default)
            => GetJsonAsync($"api/admin/accounts/{Uri.EscapeDataString(accountId)}", AdminJsonContext.Default.AdminAccountDetail, ct);

        public Task<AdminActionResult> UpdateAccountRoleAsync(string accountId, AdminRoleUpdateRequest request, CancellationToken ct = default)
            => SendJsonAsync(HttpMethod.Put, $"api/admin/accounts/{Uri.EscapeDataString(accountId)}/role", request, AdminJsonContext.Default.AdminRoleUpdateRequest, "Online Role", accountId, ct);

        public Task<AdminActionResult> AdjustCurrenciesAsync(string accountId, AdminCurrencyAdjustRequest request, CancellationToken ct = default)
            => SendJsonAsync(HttpMethod.Post, $"api/admin/accounts/{Uri.EscapeDataString(accountId)}/currencies", request, AdminJsonContext.Default.AdminCurrencyAdjustRequest, "Online WCoin", accountId, ct);

        public Task<AdminActionResult> SetVaultZenAsync(string accountId, uint vaultZen, CancellationToken ct = default)
            => SendJsonAsync<AdminCurrencyAdjustRequest>(HttpMethod.Put, $"api/admin/accounts/{Uri.EscapeDataString(accountId)}/vault-zen?amount={vaultZen}", null, null, "Online VaultZen", accountId, ct);

        public async Task<IReadOnlyList<AdminCharacterSummary>> GetCharactersAsync(string? accountId = null, string? search = null, CancellationToken ct = default)
        {
            var qs = new List<string>(2);
            if (!string.IsNullOrWhiteSpace(accountId)) qs.Add($"accountId={Uri.EscapeDataString(accountId)}");
            if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
            string suffix = qs.Count > 0 ? "?" + string.Join("&", qs) : string.Empty;
            var res = await GetJsonAsync($"api/admin/characters{suffix}", AdminJsonContext.Default.ListAdminCharacterSummary, ct).ConfigureAwait(false);
            return res ?? (IReadOnlyList<AdminCharacterSummary>)Array.Empty<AdminCharacterSummary>();
        }

        public Task<AdminCharacterDetail?> GetCharacterAsync(string characterId, CancellationToken ct = default)
            => GetJsonAsync($"api/admin/characters/{Uri.EscapeDataString(characterId)}", AdminJsonContext.Default.AdminCharacterDetail, ct);

        public Task<AdminActionResult> CreateCharacterAsync(string accountId, string name, CharacterClassNumber characterClass, CancellationToken ct = default)
            => SendJsonAsync(
                HttpMethod.Post,
                $"api/admin/accounts/{Uri.EscapeDataString(accountId)}/characters",
                new AdminCreateCharacterRequest { Name = name, Class = characterClass },
                AdminJsonContext.Default.AdminCreateCharacterRequest,
                "Online CreateChar",
                name,
                ct);

        public Task<AdminActionResult> DeleteCharacterAsync(string characterId, CancellationToken ct = default)
            => SendJsonAsync<AdminActionResult>(HttpMethod.Delete, $"api/admin/characters/{Uri.EscapeDataString(characterId)}", null, null, "Online DeleteChar", characterId, ct);

        public Task<AdminActionResult> SelectActiveCharacterAsync(string characterId, CancellationToken ct = default)
            => Task.FromResult(AdminActionResult.Fail("Server online không hỗ trợ đổi nhân vật active từ xa."));

        public Task<AdminActionResult> UpdateCharacterStatsAsync(string characterId, CharacterStatsPatch patch, CancellationToken ct = default)
            => SendJsonAsync(HttpMethod.Patch, $"api/admin/characters/{Uri.EscapeDataString(characterId)}/stats", patch, AdminJsonContext.Default.CharacterStatsPatch, "Online Stats", characterId, ct);

        public Task<AdminActionResult> TeleportCharacterAsync(string characterId, ushort mapId, byte x, byte y, CancellationToken ct = default)
            => SendJsonAsync(
                HttpMethod.Post,
                $"api/admin/characters/{Uri.EscapeDataString(characterId)}/teleport",
                new AdminTeleportRequest { MapId = mapId, X = x, Y = y },
                AdminJsonContext.Default.AdminTeleportRequest,
                "Online Teleport",
                characterId,
                ct);

        public Task<AdminActionResult> UpsertSkillsAsync(string characterId, IReadOnlyList<AdminSkillEntry> skills, CancellationToken ct = default)
            => SendJsonAsync(
                HttpMethod.Put,
                $"api/admin/characters/{Uri.EscapeDataString(characterId)}/skills",
                skills is List<AdminSkillEntry> list ? list : new List<AdminSkillEntry>(skills),
                AdminJsonContext.Default.ListAdminSkillEntry,
                "Online Skills",
                characterId,
                ct);

        public Task<AdminActionResult> AddItemAsync(string targetId, StorageKind storage, AdminItemSpec item, byte? preferredSlot = null, CancellationToken ct = default)
            => SendJsonAsync(
                HttpMethod.Post,
                $"api/admin/storage/{Uri.EscapeDataString(targetId)}/items",
                new AdminStorageItemRequest { Storage = storage, PreferredSlot = preferredSlot, Item = item },
                AdminJsonContext.Default.AdminStorageItemRequest,
                "Online AddItem",
                targetId,
                ct);

        public Task<AdminActionResult> UpdateItemAsync(string targetId, StorageKind storage, byte slot, AdminItemSpec item, CancellationToken ct = default)
            => SendJsonAsync(
                HttpMethod.Put,
                $"api/admin/storage/{Uri.EscapeDataString(targetId)}/items/{slot}?storage={(int)storage}",
                item,
                AdminJsonContext.Default.AdminItemSpec,
                "Online UpdateItem",
                targetId,
                ct);

        public Task<AdminActionResult> RemoveItemAsync(string targetId, StorageKind storage, byte slot, CancellationToken ct = default)
            => SendJsonAsync<AdminActionResult>(HttpMethod.Delete, $"api/admin/storage/{Uri.EscapeDataString(targetId)}/items/{slot}?storage={(int)storage}", null, null, "Online RemoveItem", targetId, ct);

        public Task<AdminActionResult> ClearStorageAsync(string targetId, StorageKind storage, CancellationToken ct = default)
            => SendJsonAsync<AdminActionResult>(HttpMethod.Delete, $"api/admin/storage/{Uri.EscapeDataString(targetId)}?storage={(int)storage}", null, null, "Online ClearStorage", targetId, ct);

        public Task<AdminActionResult> RepairAllItemsAsync(string targetId, StorageKind storage, CancellationToken ct = default)
            => SendJsonAsync<AdminActionResult>(HttpMethod.Post, $"api/admin/storage/{Uri.EscapeDataString(targetId)}/repair?storage={(int)storage}", null, null, "Online RepairAll", targetId, ct);

        public async Task<IReadOnlyList<AdminBackupEntry>> ListBackupsAsync(CancellationToken ct = default)
        {
            var res = await GetJsonAsync("api/admin/backups", AdminJsonContext.Default.ListAdminBackupEntry, ct).ConfigureAwait(false);
            return res ?? (IReadOnlyList<AdminBackupEntry>)Array.Empty<AdminBackupEntry>();
        }

        public Task<AdminActionResult> CreateBackupAsync(string reason = "manual", CancellationToken ct = default)
            => SendJsonAsync<AdminActionResult>(HttpMethod.Post, $"api/admin/backups?reason={Uri.EscapeDataString(reason)}", null, null, "Online Backup", Profile.Name, ct);

        public Task<AdminActionResult> RestoreBackupAsync(string fileName, CancellationToken ct = default)
            => SendJsonAsync<AdminActionResult>(HttpMethod.Post, $"api/admin/backups/{Uri.EscapeDataString(fileName)}/restore", null, null, "Online Restore", fileName, ct);

        public void Dispose()
        {
            if (_ownsClient)
                _http.Dispose();
        }
    }
}
