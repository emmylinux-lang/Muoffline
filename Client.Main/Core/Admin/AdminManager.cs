#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Client.Main.Core.Admin
{
    /// <summary>
    /// Coordinates active server profile, IMuAdminProvider switching (Offline ↔ Online),
    /// pluggable name localizer, and persistent audit log.
    /// </summary>
    public sealed class AdminManager
    {
        private const int MaxAuditEntries = 200;
        private readonly object _sync = new();
        private readonly string _configDir;
        private readonly List<ServerProfile> _profiles = new();
        private readonly List<AdminAuditEntry> _auditLog = new();
        private IMuAdminProvider? _activeProvider;

        public DefaultAdminNameLocalizer Localizer { get; } = new();
        public IReadOnlyList<ServerProfile> Profiles { get { lock (_sync) return _profiles.ToArray(); } }
        public IReadOnlyList<AdminAuditEntry> AuditLog { get { lock (_sync) return _auditLog.ToArray(); } }
        public IMuAdminProvider ActiveProvider => _activeProvider ?? EnsureInitialized();

        private string ProfilesPath => Path.Combine(_configDir, "mu_admin_servers.json");
        private string AuditPath => Path.Combine(_configDir, "mu_admin_audit.json");

        public static AdminManager Instance { get; } = new();

        public AdminManager(string? configDirectory = null)
        {
            if (!string.IsNullOrWhiteSpace(configDirectory))
            {
                _configDir = configDirectory;
            }
            else
            {
                string savePath = OfflineSaveService.ResolveSaveFilePath();
                _configDir = Path.GetDirectoryName(savePath) ?? AppContext.BaseDirectory;
            }

            LoadProfilesAndAudit();
            TryLoadOptionalLocalizationFiles();
        }

        private void TryLoadOptionalLocalizationFiles()
        {
            try
            {
                Localizer.LoadItemOverridesFromFile(Path.Combine(_configDir, "items_vi.json"));
                Localizer.LoadSkillOverridesFromFile(Path.Combine(_configDir, "skills_vi.json"));
            }
            catch
            {
                // Optional localization overrides are ignored if missing or malformed.
            }
        }

        public IMuAdminProvider EnsureInitialized()
        {
            lock (_sync)
            {
                if (_activeProvider != null)
                    return _activeProvider;

                var saveService = MuGame.OfflineSaveService ?? new OfflineSaveService();
                var defaultProfile = _profiles.Find(p => p.IsDefault) ?? _profiles[0];
                _activeProvider = CreateProvider(defaultProfile, saveService);
                return _activeProvider;
            }
        }

        public IMuAdminProvider SwitchToProfile(string profileId, OfflineSaveService? saveServiceOverride = null)
        {
            lock (_sync)
            {
                var target = _profiles.Find(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase))
                    ?? _profiles[0];
                foreach (var p in _profiles)
                    p.IsDefault = string.Equals(p.Id, target.Id, StringComparison.OrdinalIgnoreCase);

                if (_activeProvider is IDisposable disp && _activeProvider.Profile.Id != target.Id)
                    disp.Dispose();

                _activeProvider = CreateProvider(target, saveServiceOverride ?? MuGame.OfflineSaveService ?? new OfflineSaveService());
                SaveProfilesNoLock();
                return _activeProvider;
            }
        }

        public ServerProfile UpsertOnlineProfile(string name, string apiBaseUrl, string apiToken, string? existingId = null)
        {
            string cleanName = string.IsNullOrWhiteSpace(name) ? "OpenMU Online" : name.Trim();
            string cleanUrl = (apiBaseUrl ?? string.Empty).Trim().TrimEnd('/');
            string cleanToken = (apiToken ?? string.Empty).Trim();

            lock (_sync)
            {
                ServerProfile? existing = !string.IsNullOrWhiteSpace(existingId)
                    ? _profiles.Find(p => string.Equals(p.Id, existingId, StringComparison.OrdinalIgnoreCase))
                    : null;

                if (existing != null)
                {
                    existing.Name = cleanName;
                    existing.ApiBaseUrl = cleanUrl;
                    existing.ApiToken = cleanToken;
                    existing.Kind = ServerConnectionKind.OpenMuRestApi;
                    SaveProfilesNoLock();
                    return existing;
                }

                var created = new ServerProfile
                {
                    Id = $"online_{DateTime.UtcNow:yyyyMMddHHmmssfff}",
                    Name = cleanName,
                    Kind = ServerConnectionKind.OpenMuRestApi,
                    ApiBaseUrl = cleanUrl,
                    ApiToken = cleanToken,
                    Description = "Kết nối OpenMU Companion Admin API (HTTPS/PostgreSQL)."
                };
                _profiles.Add(created);
                SaveProfilesNoLock();
                RecordAuditNoLock(created.Id, "Thêm server online", created.Name, cleanUrl);
                return created;
            }
        }

        public bool RemoveProfile(string profileId)
        {
            lock (_sync)
            {
                if (string.Equals(profileId, "local_offline", StringComparison.OrdinalIgnoreCase))
                    return false;

                int removed = _profiles.RemoveAll(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase));
                if (removed == 0) return false;

                if (_activeProvider != null && string.Equals(_activeProvider.Profile.Id, profileId, StringComparison.OrdinalIgnoreCase))
                {
                    if (_activeProvider is IDisposable disp) disp.Dispose();
                    _activeProvider = CreateProvider(_profiles[0], MuGame.OfflineSaveService ?? new OfflineSaveService());
                }
                SaveProfilesNoLock();
                return true;
            }
        }

        public void RecordAudit(string action, string target, string detail)
        {
            lock (_sync)
            {
                string serverId = _activeProvider?.Profile.Id ?? "local_offline";
                RecordAuditNoLock(serverId, action, target, detail);
            }
        }

        private IMuAdminProvider CreateProvider(ServerProfile profile, OfflineSaveService saveService)
        {
            if (profile.Kind == ServerConnectionKind.OfflineLocal)
                return new OfflineJsonAdminProvider(saveService, profile, auditRecorder: RecordAudit);

            return new OnlineApiAdminProvider(profile, auditRecorder: RecordAudit);
        }

        private void LoadProfilesAndAudit()
        {
            lock (_sync)
            {
                _profiles.Clear();
                if (File.Exists(ProfilesPath))
                {
                    try
                    {
                        string json = File.ReadAllText(ProfilesPath);
                        var loaded = JsonSerializer.Deserialize(json, AdminJsonContext.Default.ListServerProfile);
                        if (loaded != null)
                            _profiles.AddRange(loaded);
                    }
                    catch { }
                }

                if (!_profiles.Exists(p => string.Equals(p.Id, "local_offline", StringComparison.OrdinalIgnoreCase)))
                {
                    _profiles.Insert(0, new ServerProfile
                    {
                        Id = "local_offline",
                        Name = "MU Offline (Trên máy)",
                        Kind = ServerConnectionKind.OfflineLocal,
                        Description = "Chỉnh sửa trực tiếp mu_offline_save.json và áp dụng ngay trong game.",
                        IsDefault = _profiles.Count == 0
                    });
                }

                _auditLog.Clear();
                if (File.Exists(AuditPath))
                {
                    try
                    {
                        string json = File.ReadAllText(AuditPath);
                        var loaded = JsonSerializer.Deserialize(json, AdminJsonContext.Default.ListAdminAuditEntry);
                        if (loaded != null)
                            _auditLog.AddRange(loaded);
                    }
                    catch { }
                }
            }
        }

        private void SaveProfilesNoLock()
        {
            try
            {
                Directory.CreateDirectory(_configDir);
                string json = JsonSerializer.Serialize(_profiles, AdminJsonContext.Default.ListServerProfile);
                File.WriteAllText(ProfilesPath, json);
            }
            catch { }
        }

        private void RecordAuditNoLock(string serverId, string action, string target, string detail)
        {
            _auditLog.Insert(0, new AdminAuditEntry
            {
                TimestampUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss"),
                ServerId = serverId,
                Action = action,
                Target = target,
                Detail = detail
            });

            if (_auditLog.Count > MaxAuditEntries)
                _auditLog.RemoveRange(MaxAuditEntries, _auditLog.Count - MaxAuditEntries);

            try
            {
                Directory.CreateDirectory(_configDir);
                string json = JsonSerializer.Serialize(_auditLog, AdminJsonContext.Default.ListAdminAuditEntry);
                File.WriteAllText(AuditPath, json);
            }
            catch { }
        }
    }
}
