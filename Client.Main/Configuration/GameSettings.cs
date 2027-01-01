#nullable enable
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Client.Main.Graphics;
using Microsoft.Extensions.Logging;

namespace Client.Main.Configuration
{
    public enum FrameRateMode
    {
        Auto = 0,
        Fps120 = 1,
        Fps60 = 2,
        Fps30 = 3
    }

    /// <summary>
    /// Persistent device/account-level gameplay, HUD, audio, and graphics settings.
    /// Per-character settings (such as MU Helper HuntRange) are stored in <see cref="Core.Client.MuHelperConfigStore"/>.
    /// </summary>
    public sealed class GameSettings
    {
        public const int MinHudScalePercent = 70;
        public const int MaxHudScalePercent = 130;
        public const int HudScaleStepPercent = 5;

        public const int MinQuickSlotCount = 1;
        public const int MaxQuickSlotCount = 4;

        public const int MinChatFontPercent = 70;
        public const int MaxChatFontPercent = 150;
        public const int ChatFontStepPercent = 5;

        public const int MinHudFontPercent = 75;
        public const int MaxHudFontPercent = 140;
        public const int HudFontStepPercent = 5;

        public const int MinSoundEffectsLevel = 0;
        public const int MaxSoundEffectsLevel = 10;

        public const int MinMusicVolumePercent = 0;
        public const int MaxMusicVolumePercent = 100;
        public const int MusicVolumeStepPercent = 10;

        public const int MinCameraZoomPercent = 60;
        public const int MaxCameraZoomPercent = 140;
        public const int CameraZoomStepPercent = 10;

        public int Version { get; set; } = 1;

        // ─── HUD / Giao diện tab ─────────────────────────────────────
        public bool HideMiniMap { get; set; } = false;
        public bool TapToMove { get; set; } = true;
        public bool NpcAssist { get; set; } = true;
        public bool HideGlobalAnnouncements { get; set; } = false;
        public bool ShowLoginNotifications { get; set; } = true;
        public bool DisableGuildAlliancePk { get; set; } = true;
        public bool ConfirmJewelUpgrade { get; set; } = true;
        public bool BatterySaverWakeOnDeath { get; set; } = true;
        public bool ShowMonsterInfo { get; set; } = true;
        public bool ShowFps { get; set; } = true;
        public bool SwapPotionChat { get; set; } = false;
        public bool UseModernHud { get; set; } = false;

        public int SkillButtonScalePercent { get; set; } = 100;
        public int JoystickScalePercent { get; set; } = 100;
        public int QuickSlotScalePercent { get; set; } = 100;
        public int QuickSlotCount { get; set; } = 4;
        public int ChatFontSizePercent { get; set; } = 100;
        public int HudFontSizePercent { get; set; } = 100;

        // ─── Audio / Âm thanh tab ────────────────────────────────────
        public bool SoundEffectsEnabled { get; set; } = true;
        public int SoundEffectsVolumeLevel { get; set; } = 10; // 0..10 (maps to 0..100%)
        public bool BackgroundMusicEnabled { get; set; } = true;
        public int BackgroundMusicVolumePercent { get; set; } = 50; // 0..100%
        public bool WhisperAlertEnabled { get; set; } = true;

        // ─── Graphics / Đồ họa tab ───────────────────────────────────
        public int CameraZoomPercent { get; set; } = 100; // 60..140%
        public GraphicsQualityPreset QualityPreset { get; set; } = (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) ? GraphicsQualityPreset.Low : GraphicsQualityPreset.High;
        public bool FxaaEnabled { get; set; } = false;
        public bool HdrEnabled { get; set; } = false;
        public FrameRateMode FrameRate { get; set; } = FrameRateMode.Auto;
        public int? RenderScalePercent { get; set; }
        public bool? WorldBloomEnabled { get; set; }
        public bool? MapColorGradeEnabled { get; set; }
        public bool? MenuSceneEffectsEnabled { get; set; }
        public bool? HeightFogEnabled { get; set; }
        public bool? DynamicLightsEnabled { get; set; }
        public bool? DynamicLightingShaderEnabled { get; set; }
        public bool? TerrainGpuLightingEnabled { get; set; }
        public bool? ItemMaterialShaderEnabled { get; set; }
        public bool? MonsterMaterialShaderEnabled { get; set; }
        public bool? HighQualityTexturesEnabled { get; set; }
        public bool? RemasteredTexturesEnabled { get; set; }
        public bool? DrawGrassEnabled { get; set; }
        public bool? TerrainAntiTilingEnabled { get; set; }
        public bool? WeaponTrailsEnabled { get; set; }
        public bool? SsaoEnabled { get; set; }
        public int? RimLightStrengthPercent { get; set; }

        public void ClearGraphicsOverrides()
        {
            RenderScalePercent = null;
            WorldBloomEnabled = null;
            MapColorGradeEnabled = null;
            MenuSceneEffectsEnabled = null;
            HeightFogEnabled = null;
            DynamicLightsEnabled = null;
            DynamicLightingShaderEnabled = null;
            TerrainGpuLightingEnabled = null;
            ItemMaterialShaderEnabled = null;
            MonsterMaterialShaderEnabled = null;
            HighQualityTexturesEnabled = null;
            RemasteredTexturesEnabled = null;
            DrawGrassEnabled = null;
            TerrainAntiTilingEnabled = null;
            WeaponTrailsEnabled = null;
            SsaoEnabled = null;
            RimLightStrengthPercent = null;
        }

        public GameSettings Clone()
        {
            var copy = new GameSettings
            {
                Version = Version,
                HideMiniMap = HideMiniMap,
                TapToMove = TapToMove,
                NpcAssist = NpcAssist,
                HideGlobalAnnouncements = HideGlobalAnnouncements,
                ShowLoginNotifications = ShowLoginNotifications,
                DisableGuildAlliancePk = DisableGuildAlliancePk,
                ConfirmJewelUpgrade = ConfirmJewelUpgrade,
                BatterySaverWakeOnDeath = BatterySaverWakeOnDeath,
                ShowMonsterInfo = ShowMonsterInfo,
                ShowFps = ShowFps,
                SwapPotionChat = SwapPotionChat,
                UseModernHud = UseModernHud,
                SkillButtonScalePercent = SkillButtonScalePercent,
                JoystickScalePercent = JoystickScalePercent,
                QuickSlotScalePercent = QuickSlotScalePercent,
                QuickSlotCount = QuickSlotCount,
                ChatFontSizePercent = ChatFontSizePercent,
                HudFontSizePercent = HudFontSizePercent,
                SoundEffectsEnabled = SoundEffectsEnabled,
                SoundEffectsVolumeLevel = SoundEffectsVolumeLevel,
                BackgroundMusicEnabled = BackgroundMusicEnabled,
                BackgroundMusicVolumePercent = BackgroundMusicVolumePercent,
                WhisperAlertEnabled = WhisperAlertEnabled,
                CameraZoomPercent = CameraZoomPercent,
                QualityPreset = QualityPreset,
                FxaaEnabled = FxaaEnabled,
                HdrEnabled = HdrEnabled,
                FrameRate = FrameRate,
                RenderScalePercent = RenderScalePercent,
                WorldBloomEnabled = WorldBloomEnabled,
                MapColorGradeEnabled = MapColorGradeEnabled,
                MenuSceneEffectsEnabled = MenuSceneEffectsEnabled,
                HeightFogEnabled = HeightFogEnabled,
                DynamicLightsEnabled = DynamicLightsEnabled,
                DynamicLightingShaderEnabled = DynamicLightingShaderEnabled,
                TerrainGpuLightingEnabled = TerrainGpuLightingEnabled,
                ItemMaterialShaderEnabled = ItemMaterialShaderEnabled,
                MonsterMaterialShaderEnabled = MonsterMaterialShaderEnabled,
                HighQualityTexturesEnabled = HighQualityTexturesEnabled,
                RemasteredTexturesEnabled = RemasteredTexturesEnabled,
                DrawGrassEnabled = DrawGrassEnabled,
                TerrainAntiTilingEnabled = TerrainAntiTilingEnabled,
                WeaponTrailsEnabled = WeaponTrailsEnabled,
                SsaoEnabled = SsaoEnabled,
                RimLightStrengthPercent = RimLightStrengthPercent
            };
            copy.ValidateAndClamp();
            return copy;
        }

        public void ValidateAndClamp()
        {
            bool migrateLegacyIosPreset = Version < 2 && OperatingSystem.IsIOS() && QualityPreset == GraphicsQualityPreset.High;
            Version = 2;
            SkillButtonScalePercent = SnapClamp(SkillButtonScalePercent, MinHudScalePercent, MaxHudScalePercent, HudScaleStepPercent);
            JoystickScalePercent = SnapClamp(JoystickScalePercent, MinHudScalePercent, MaxHudScalePercent, HudScaleStepPercent);
            QuickSlotScalePercent = SnapClamp(QuickSlotScalePercent, MinHudScalePercent, MaxHudScalePercent, HudScaleStepPercent);
            QuickSlotCount = Math.Clamp(QuickSlotCount, MinQuickSlotCount, MaxQuickSlotCount);
            ChatFontSizePercent = SnapClamp(ChatFontSizePercent, MinChatFontPercent, MaxChatFontPercent, ChatFontStepPercent);
            HudFontSizePercent = SnapClamp(HudFontSizePercent, MinHudFontPercent, MaxHudFontPercent, HudFontStepPercent);

            SoundEffectsVolumeLevel = Math.Clamp(SoundEffectsVolumeLevel, MinSoundEffectsLevel, MaxSoundEffectsLevel);
            BackgroundMusicVolumePercent = SnapClamp(BackgroundMusicVolumePercent, MinMusicVolumePercent, MaxMusicVolumePercent, MusicVolumeStepPercent);

            CameraZoomPercent = SnapClamp(CameraZoomPercent, MinCameraZoomPercent, MaxCameraZoomPercent, CameraZoomStepPercent);

            bool isMobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
            if (migrateLegacyIosPreset || !Enum.IsDefined(typeof(GraphicsQualityPreset), QualityPreset) || QualityPreset == GraphicsQualityPreset.Auto)
                QualityPreset = isMobile ? GraphicsQualityPreset.Low : GraphicsQualityPreset.High;

            if (!Enum.IsDefined(typeof(FrameRateMode), FrameRate))
                FrameRate = FrameRateMode.Auto;
        }

        private static int SnapClamp(int value, int min, int max, int step)
        {
            int clamped = Math.Clamp(value, min, max);
            if (step <= 1)
                return clamped;

            int offset = clamped - min;
            int snapped = min + ((offset + step / 2) / step) * step;
            return Math.Clamp(snapped, min, max);
        }
    }

    [JsonSourceGenerationOptions(
        WriteIndented = true,
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonSerializable(typeof(GameSettings))]
    [JsonSerializable(typeof(GraphicsQualityPreset))]
    [JsonSerializable(typeof(FrameRateMode))]
    internal sealed partial class GameSettingsJsonContext : JsonSerializerContext
    {
    }

    /// <summary>
    /// Atomic, AOT-safe local JSON persistence for device/account game settings.
    /// </summary>
    public static class GameSettingsStore
    {
        public const string FileName = "game_settings.json";
        private static readonly object s_ioLock = new();
        private static GameSettings? s_current;
        private static string? s_loadedPath;

        public static string SettingsPath
            => Path.Combine(MuGame.ConfigDirectory ?? AppContext.BaseDirectory, FileName);

        public static GameSettings Current
        {
            get
            {
                if (s_current == null)
                    Load();
                return s_current!;
            }
        }

        public static GameSettings Load(ILogger? logger = null, string? overridePath = null, bool forceReload = false)
        {
            string targetPath = string.IsNullOrWhiteSpace(overridePath) ? SettingsPath : overridePath;

            lock (s_ioLock)
            {
                if (!forceReload && s_current != null && string.Equals(s_loadedPath, targetPath, StringComparison.Ordinal))
                    return s_current;

                s_loadedPath = targetPath;
                if (!File.Exists(targetPath))
                {
                    var defaults = CreatePlatformDefaults();
                    s_current = defaults;
                    return s_current;
                }

                try
                {
                    string json = File.ReadAllText(targetPath);
                    var parsed = JsonSerializer.Deserialize(json, GameSettingsJsonContext.Default.GameSettings);
                    if (parsed != null)
                    {
                        parsed.ValidateAndClamp();
                        s_current = parsed;
                        return s_current;
                    }
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Failed to load game settings from {Path}; restoring defaults.", targetPath);
                }

                s_current = CreatePlatformDefaults();
                return s_current;
            }
        }

        public static bool Save(GameSettings? settings = null, ILogger? logger = null, string? overridePath = null)
        {
            string targetPath = string.IsNullOrWhiteSpace(overridePath) ? SettingsPath : overridePath;

            lock (s_ioLock)
            {
                var toSave = settings ?? s_current ?? CreatePlatformDefaults();
                toSave.ValidateAndClamp();
                s_current = toSave;
                s_loadedPath = targetPath;

                try
                {
                    string? dir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);

                    string json = JsonSerializer.Serialize(toSave, GameSettingsJsonContext.Default.GameSettings);
                    string tempPath = targetPath + ".tmp";
                    File.WriteAllText(tempPath, json);
                    File.Move(tempPath, targetPath, overwrite: true);
                    logger?.LogInformation("Saved game settings to {Path}", targetPath);
                    return true;
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Failed to save game settings to {Path}", targetPath);
                    return false;
                }
            }
        }

        public static GameSettings CreatePlatformDefaults()
        {
            var settings = new GameSettings
            {
                SoundEffectsEnabled = Constants.SOUND_EFFECTS,
                SoundEffectsVolumeLevel = (int)Math.Clamp(MathF.Round(Constants.SOUND_EFFECTS_VOLUME / 10f), 0, 10),
                BackgroundMusicEnabled = Constants.BACKGROUND_MUSIC,
                BackgroundMusicVolumePercent = (int)Math.Clamp(MathF.Round(Constants.BACKGROUND_MUSIC_VOLUME / 10f) * 10f, 0, 100),
                QualityPreset = (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) ? GraphicsQualityPreset.Low : GraphicsQualityPreset.High
            };
            settings.ValidateAndClamp();
            return settings;
        }
    }
}
