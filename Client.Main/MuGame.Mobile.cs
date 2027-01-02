using System;
using Client.Main.Configuration;
using Client.Main.Controllers;
using Client.Main.Graphics;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main
{
    /// <summary>
    /// Isolated mobile/iOS runtime bridge properties and settings applier on <see cref="MuGame"/>.
    /// Keeps muonline's core MuGame.cs clean and easy to merge from upstream.
    /// </summary>
    public partial class MuGame
    {
        public static Action<string> DiagnosticLog { get; set; }
        public static Action<string, Exception> DiagnosticException { get; set; }
        public static Func<int?> PlatformBatteryLevelProvider { get; set; }
        public static Func<int> PlatformMaxRefreshRateProvider { get; set; }
        public static Action<int> PlatformPreferredFpsSetter { get; set; }
        public static Action PlatformGmStudioHandler { get; set; }

        public static void OpenGmStudio() => PlatformGmStudioHandler?.Invoke();

        public TouchCollection RawTouch { get; private set; }
        private int _maxSupportedFrameRate = 60;
        public int MaxSupportedFrameRate
        {
            get
            {
                int? probed = PlatformMaxRefreshRateProvider?.Invoke();
                return probed.HasValue && probed.Value > 0 ? probed.Value : _maxSupportedFrameRate;
            }
            set => _maxSupportedFrameRate = Math.Max(30, value);
        }
        public int EffectiveTargetFrameRate { get; private set; } = 60;
        public bool IsBatterySaverEnabled { get; private set; }

        public void SetBatterySaver(bool enabled)
        {
            IsBatterySaverEnabled = enabled;
            ApplyMobileFrameRate(GameSettingsStore.Current.FrameRate);
        }

        private void ApplyMobileFrameRate(FrameRateMode mode)
        {
            int maxHz = Math.Max(30, MaxSupportedFrameRate);
            int targetFps;
            if (IsBatterySaverEnabled)
            {
                targetFps = 30;
            }
            else
            {
                targetFps = mode switch
                {
                    FrameRateMode.Fps30 => 30,
                    FrameRateMode.Fps60 => Math.Min(60, maxHz),
                    FrameRateMode.Fps120 => Math.Min(120, maxHz),
                    _ => Math.Min(60, maxHz)
                };
            }

            EffectiveTargetFrameRate = Math.Clamp(targetFps, 30, maxHz);
            if (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
            {
                _graphics.SynchronizeWithVerticalRetrace = true;
                IsFixedTimeStep = true;
                TargetElapsedTime = TimeSpan.FromSeconds(1.0 / EffectiveTargetFrameRate);
            }
            PlatformPreferredFpsSetter?.Invoke(EffectiveTargetFrameRate);
        }

        public void ApplyGameSettings(GameSettings settings, bool saveAfterApply = false)
        {
            if (settings == null)
                return;

            settings.ValidateAndClamp();

            Constants.SOUND_EFFECTS = settings.SoundEffectsEnabled;
            Constants.SOUND_EFFECTS_VOLUME = settings.SoundEffectsVolumeLevel * 10;
            Constants.BACKGROUND_MUSIC = settings.BackgroundMusicEnabled;
            Constants.BACKGROUND_MUSIC_VOLUME = settings.BackgroundMusicVolumePercent;

            var sound = SoundController.Instance;
            sound?.ApplySoundEffectsVolume();
            sound?.ApplyBackgroundMusicVolume();

            var adapter = GraphicsDevice?.Adapter ?? GraphicsAdapter.DefaultAdapter;
            GraphicsQualityManager.ApplyPreset(settings.QualityPreset, adapter, _logger);

            if (settings.RenderScalePercent.HasValue)
                Constants.RENDER_SCALE = Math.Clamp(settings.RenderScalePercent.Value / 100f, 0.5f, 1.5f);
            if (settings.WorldBloomEnabled.HasValue)
                Constants.ENABLE_WORLD_BLOOM = settings.WorldBloomEnabled.Value;
            if (settings.MapColorGradeEnabled.HasValue)
                Constants.ENABLE_MAP_COLOR_GRADE = settings.MapColorGradeEnabled.Value;
            if (settings.MenuSceneEffectsEnabled.HasValue)
                Constants.ENABLE_MENU_SCENE_EFFECTS = settings.MenuSceneEffectsEnabled.Value;
            if (settings.HeightFogEnabled.HasValue)
                Constants.ENABLE_HEIGHT_FOG = settings.HeightFogEnabled.Value;
            if (settings.DynamicLightsEnabled.HasValue)
                Constants.ENABLE_DYNAMIC_LIGHTS = settings.DynamicLightsEnabled.Value;
            if (settings.DynamicLightingShaderEnabled.HasValue)
                Constants.ENABLE_DYNAMIC_LIGHTING_SHADER = settings.DynamicLightingShaderEnabled.Value;
            if (settings.TerrainGpuLightingEnabled.HasValue)
                Constants.ENABLE_TERRAIN_GPU_LIGHTING = settings.TerrainGpuLightingEnabled.Value && Constants.ENABLE_DYNAMIC_LIGHTING_SHADER;
            if (settings.ItemMaterialShaderEnabled.HasValue)
                Constants.ENABLE_ITEM_MATERIAL_SHADER = settings.ItemMaterialShaderEnabled.Value;
            if (settings.MonsterMaterialShaderEnabled.HasValue)
                Constants.ENABLE_MONSTER_MATERIAL_SHADER = settings.MonsterMaterialShaderEnabled.Value;
            if (settings.HighQualityTexturesEnabled.HasValue)
                Constants.HIGH_QUALITY_TEXTURES = settings.HighQualityTexturesEnabled.Value;
            if (settings.RemasteredTexturesEnabled.HasValue)
                Constants.REMASTERED_TEXTURES = settings.RemasteredTexturesEnabled.Value;
            if (settings.DrawGrassEnabled.HasValue)
                Constants.DRAW_GRASS = settings.DrawGrassEnabled.Value;
            if (settings.TerrainAntiTilingEnabled.HasValue)
                Constants.TERRAIN_ANTI_TILING = settings.TerrainAntiTilingEnabled.Value;
            if (settings.WeaponTrailsEnabled.HasValue)
                Constants.ENABLE_WEAPON_TRAIL = settings.WeaponTrailsEnabled.Value;
            if (settings.SsaoEnabled.HasValue)
                Constants.ENABLE_SSAO = settings.SsaoEnabled.Value;
            if (settings.RimLightStrengthPercent.HasValue)
                Constants.RIM_LIGHT_STRENGTH = Math.Clamp(settings.RimLightStrengthPercent.Value / 100f, 0f, 1f);
            if (!GraphicsQualityManager.ProbeHdrSupport(GraphicsDevice, out _))
                settings.HdrEnabled = false;

            if (GraphicsManager.Instance != null)
            {
                GraphicsManager.Instance.IsFXAAEnabled = settings.FxaaEnabled;
                GraphicsManager.Instance.UpdateRenderScale();
            }

            ApplyMobileFrameRate(settings.FrameRate);

            if (ActiveScene is Scenes.GameScene gameScene)
                gameScene.ApplyLiveGameSettings();

            if (saveAfterApply)
                GameSettingsStore.Save(settings);
        }
    }
}
