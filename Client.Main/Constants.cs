using System;
using System.IO;
using System.Text;
using Microsoft.Xna.Framework;

namespace Client.Main
{
    public static class Constants
    {
        // Terrain
        public const int TERRAIN_SIZE = 256;
        public const int TERRAIN_SIZE_MASK = 255;
        public const float TERRAIN_SCALE = 100f;

        // Camera control
        public const float MIN_CAMERA_DISTANCE = 800f;
        public const float MAX_CAMERA_DISTANCE = 1800f;
        public const float ZOOM_SPEED = 4f;

        // Camera rotation
        public static readonly float CAMERA_YAW = MathHelper.ToRadians(-41.99f);
        public static readonly float CAMERA_PITCH = MathHelper.ToRadians(135.87f);
        public const float ROTATION_SENSITIVITY = 0.003f;

        // Default camera values
        public const float DEFAULT_CAMERA_DISTANCE = 1700f;
        public static readonly float DEFAULT_CAMERA_PITCH = MathHelper.ToRadians(135.87f);
        public static readonly float DEFAULT_CAMERA_YAW = MathHelper.ToRadians(-41.99f);

        // Rotation limits
        public static readonly float MAX_PITCH = MathHelper.ToRadians(160);
        public static readonly float MIN_PITCH = MathHelper.ToRadians(110);

        // Player movement (delegated to MovementSpeedConfig: 3.00 tiles/s walk in safe zone, 3.75 tiles/s run in field at 1.00x)
        public const float MOVE_SPEED = MovementSpeedConfig.WalkSpeedWorldPerSecond;
        public const float MOVE_SPEED_MULTIPLIER_DEFAULT = MovementSpeedConfig.DefaultSpeedMultiplier;
        public const float MOVE_SPEED_MULTIPLIER_MIN = MovementSpeedConfig.MinSpeedMultiplier;
        public const float MOVE_SPEED_MULTIPLIER_MAX = MovementSpeedConfig.MaxSpeedMultiplier;
        public const float MOVE_SPEED_MULTIPLIER_STEP = MovementSpeedConfig.SpeedMultiplierStep;
        public static float MOVE_SPEED_MULTIPLIER = MOVE_SPEED_MULTIPLIER_DEFAULT;

        // Path-mode movement & camera smoothing (joystick movement remains strictly decoupled)
        public static bool CONTINUOUS_PATH_WALK = true;
        public static bool SMOOTH_PATH_CORNERS = true;
        public static bool SMOOTH_CAMERA_HEIGHT = true;

        public static float ClampMoveSpeedMultiplier(float value)
        {
            if (!float.IsFinite(value))
                return MOVE_SPEED_MULTIPLIER_DEFAULT;

            float clamped = Math.Clamp(value, MOVE_SPEED_MULTIPLIER_MIN, MOVE_SPEED_MULTIPLIER_MAX);
            float steps = MathF.Round((clamped - MOVE_SPEED_MULTIPLIER_MIN) / MOVE_SPEED_MULTIPLIER_STEP);
            return Math.Clamp(MOVE_SPEED_MULTIPLIER_MIN + steps * MOVE_SPEED_MULTIPLIER_STEP, MOVE_SPEED_MULTIPLIER_MIN, MOVE_SPEED_MULTIPLIER_MAX);
        }

        // UI base
        public const float BASE_FONT_SIZE = 25f;
        public const int BASE_UI_WIDTH = 1280;
        public const int BASE_UI_HEIGHT = 720;
        public const bool SHOW_NAMES_ON_HOVER = true;

        // Distance thresholds
        public const float LOW_QUALITY_DISTANCE = 3500f;

        // Scene / audio
        public static Type ENTRY_SCENE;
        public static bool BACKGROUND_MUSIC;
        public static bool SOUND_EFFECTS;
        public static float BACKGROUND_MUSIC_VOLUME;
        public static float SOUND_EFFECTS_VOLUME;

        // Debug / UI flags
        public static bool SHOW_DEBUG_PANEL;
        public static bool DRAW_BOUNDING_BOXES;
        public static bool DRAW_BOUNDING_BOXES_INTERACTIVES;
        public static bool ENABLE_LOW_QUALITY_SWITCH;
        public static bool ENABLE_LOW_QUALITY_IN_LOGIN_SCENE;
        public static bool ENABLE_CINEMATIC;
        public static float CINEMATIC_STRENGTH = 1f;
        public static int MSAA_SAMPLES = 4;
        public static bool INVENTORY_CAMERA_SHOWCASE;
        public static int ANIMATION_UPDATE_FPS = 60;
        public const int MIN_PERFORMANCE_FPS_CAP = 15;
        public const int MAX_PERFORMANCE_FPS_CAP = 120;
        public static bool ENABLE_DISTANCE_VERTEX_LIGHTING;
        public static int ClampPerformanceFps(int fps) => Math.Clamp(fps, MIN_PERFORMANCE_FPS_CAP, MAX_PERFORMANCE_FPS_CAP);

        // World visuals
        public static bool DRAW_GRASS;

        // Rendering
        public static bool MSAA_ENABLED;
        public static bool ENABLE_DYNAMIC_LIGHTS;
        public static bool ENABLE_DYNAMIC_LIGHTING_SHADER;
        public static bool ENABLE_TERRAIN_GPU_LIGHTING;
        public static bool OPTIMIZE_FOR_INTEGRATED_GPU;
        public static bool DEBUG_LIGHTING_AREAS;
        public static bool ENABLE_ITEM_MATERIAL_SHADER;
        public static bool ENABLE_MONSTER_MATERIAL_SHADER;
        public static bool ENABLE_WEAPON_TRAIL;
        public static bool ENABLE_BATCH_OPTIMIZED_SORTING;
        public static bool ENABLE_STATIC_CHUNK_CACHING;
        public static bool ENABLE_ITEM_MATERIAL_ANIMATION;
        public static bool ENABLE_STATIC_MAP_RENDER_QUEUE;
        public static bool ENABLE_STATIC_MAP_UPDATE_SKIP;
        public static bool ENABLE_STATIC_MAP_INSTANCE_UPLOAD_CACHE;
        public static bool ENABLE_STATIC_MAP_VERTEX_LIGHTING;
        public static bool ENABLE_CROWD_VERTEX_LIGHTING;
        public static bool ENABLE_WALKER_CROWD_INSTANCING_WITH_CHILDREN = true;
        public static bool ENABLE_WALKER_CROWD_CHILD_INSTANCING = true;
        public static bool ENABLE_PLAYER_COMPOSITE = true;
        public static bool ENABLE_WALKER_CROWD_TRANSPARENT_INSTANCING = true;
        public static bool ENABLE_STATIC_MAP_TRANSPARENT_INSTANCING = true;
        public static bool ENABLE_STATIC_MAP_TRANSPARENT_UPLOAD_CACHE = true;
        public static bool ENABLE_ANIMATED_MAP_CROWD_INSTANCING = true;
        public static bool ENABLE_DYNAMIC_BUFFER_POOL;
        public static float RENDER_SCALE;
        public static bool HIGH_QUALITY_TEXTURES;
        public static bool DISABLE_VSYNC;
        public static bool UNLIMITED_FPS;

        // Phase 3.3-3.5 rendering optimization flags
        // 3.3 (shader-free, safe on iOS/GLES/Metal/DX): enabled by default with instant rollback toggles.
        public static bool ENABLE_DEFERRED_ACTOR_MESH_DRAWS = true;
        public static bool ENABLE_TERRAIN_INDEX_UPLOAD_CACHE = true;
        // 3.4 / 3.5 (require SM5+ BonePaletteTexture / instanced vertex shaders not present in vs_3_0/OPENGL):
        // kept OFF by default so CPU skinning and non-instanced draws remain the active fallback on iOS.
        public static bool ENABLE_GPU_SKINNING = false;
        public static bool ENABLE_MAP_OBJECT_INSTANCING = false;
        public static bool ENABLE_WALKER_CROWD_INSTANCING = false;
        public static bool ENABLE_STATIC_MAP_SHADOW_INSTANCING = false;

        // Phase A world post-processing (SceneBloom: bloom, color grade, vignette)
        public static bool ENABLE_WORLD_BLOOM;
        public static bool ENABLE_MAP_COLOR_GRADE;
        public static bool ENABLE_MENU_SCENE_EFFECTS = true;
        public static bool ENABLE_FUSED_BLOOM_EXTRACT = true;
        public static int WORLD_BLOOM_BLUR_ITERATIONS = 2;

        // Phase B world fog (linear distance fog + ground-hugging height fog)
        public static bool ENABLE_HEIGHT_FOG = true;
        public static bool DISTANCE_FOG_ENABLED = true;
        public static float DISTANCE_FOG_START = 2600f;
        public static float DISTANCE_FOG_END = 3400f;

        // Phase D screen-space ambient occlusion (enabled on High preset)
        public static bool ENABLE_SSAO = false;
        public static bool ENABLE_SSAO_FRAME_REUSE = true;
        public static float SSAO_STRENGTH = 1.0f;

        // Remastered HD textures, terrain anti-tiling, and character rim lighting
        public static bool REMASTERED_TEXTURES = true;
        public static bool TERRAIN_ANTI_TILING = true;
        public static float RIM_LIGHT_STRENGTH = 0.5f;
        public static bool ENABLE_PARTICLE_BATCHING = false;

        // Lighting
        public static bool SUN_ENABLED = true;
        public static Vector3 SUN_DIRECTION = new Vector3(-1f, 0f, -1f);
        public static float SUN_STRENGTH = 0.35f;
        public static float SUN_SHADOW_STRENGTH = 0.6f;
        public static short[] SUN_WORLD_INDICES = new short[] { 0, 2, 7, 1, 3 };
        public static bool ENABLE_SHADOW_MAPPING;
        public static int SHADOW_MAP_SIZE;
        public static float SHADOW_DISTANCE;
        public static int DYNAMIC_LIGHT_UPDATE_FPS;

        // Day-Night Cycle (real-time sun movement)
        public static bool ENABLE_DAY_NIGHT_CYCLE;
        public static float DAY_NIGHT_SPEED_MULTIPLIER = 1f; // 1 = real-time, 60 = 1 game day per real minute
        public static float SHADOW_NEAR_PLANE;
        public static float SHADOW_FAR_PLANE;
        public static float SHADOW_BIAS;
        public static float SHADOW_NORMAL_BIAS;
        public static int SHADOW_UPDATE_INTERVAL; // Frames between shadow map updates (1 = every frame)
        public static int SHADOW_MAX_CASTERS; // Max objects to render as shadow casters per frame
        public static bool SHADOW_SKIP_SMALL_PARTS; // Skip weapons/gloves/boots for shadow casting

        // Shadow quality presets
        public enum ShadowQuality
        {
            Off,
            Low,
            Medium,
            High,
            Ultra
        }

        public static void ApplyShadowQualityPreset(ShadowQuality quality)
        {
            switch (quality)
            {
                case ShadowQuality.Off:
                    ENABLE_SHADOW_MAPPING = false;
                    break;

                case ShadowQuality.Low:
                    ENABLE_SHADOW_MAPPING = true;
                    SHADOW_MAP_SIZE = 512;
                    SHADOW_DISTANCE = 1500f;
                    SHADOW_UPDATE_INTERVAL = 1;
                    SHADOW_MAX_CASTERS = 10;
                    SHADOW_SKIP_SMALL_PARTS = false;
                    break;

                case ShadowQuality.Medium:
                    ENABLE_SHADOW_MAPPING = true;
                    SHADOW_MAP_SIZE = 1024;
                    SHADOW_DISTANCE = 2000f;
                    SHADOW_UPDATE_INTERVAL = 1;
                    SHADOW_MAX_CASTERS = 15;
                    SHADOW_SKIP_SMALL_PARTS = false;
                    break;

                case ShadowQuality.High:
                    ENABLE_SHADOW_MAPPING = true;
                    SHADOW_MAP_SIZE = 1024;
                    SHADOW_DISTANCE = 3000f;
                    SHADOW_UPDATE_INTERVAL = 1;
                    SHADOW_MAX_CASTERS = 35;
                    SHADOW_SKIP_SMALL_PARTS = false;
                    break;

                case ShadowQuality.Ultra:
                    ENABLE_SHADOW_MAPPING = true;
                    SHADOW_MAP_SIZE = 2048;
                    SHADOW_DISTANCE = 4000f;
                    SHADOW_UPDATE_INTERVAL = 1;
                    SHADOW_MAX_CASTERS = 50;
                    SHADOW_SKIP_SMALL_PARTS = false;
                    break;
            }
        }

        public static ShadowQuality GetCurrentShadowQuality()
        {
            if (!ENABLE_SHADOW_MAPPING)
                return ShadowQuality.Off;

            // Match current settings to closest preset
            if (SHADOW_MAP_SIZE <= 512)
                return ShadowQuality.Low;
            if (SHADOW_MAP_SIZE <= 1024 && SHADOW_DISTANCE <= 2500f)
                return ShadowQuality.Medium;
            if (SHADOW_MAP_SIZE <= 1024)
                return ShadowQuality.High;
            return ShadowQuality.Ultra;
        }

        // Paths
        public static string DataPath;
        public static string DataPathUrl = "http://192.168.55.220/Data.zip";
        public static string DefaultDataPathUrl = "https://full-wkr.mu.webzen.co.kr/muweb/full/MU_Red_1_20_61_Full.zip";
        public static string SETTINGS_PATH = "appsettings.json";

        public static float FOV_SCALE = 1f;

        // Supported fonts: Arial & NotoKR 
        public static string FONT_NAME = "Arial";
        public static Encoding DATA_TEXT_ENCODING = Encoding.UTF8;

        static Constants()
        {
            ApplyBaseDefaults();
#if DEBUG
            ApplyDebugDefaults();
#endif
        }

        private static void ApplyBaseDefaults()
        {
            ENTRY_SCENE = typeof(Scenes.LoadScene);

            BACKGROUND_MUSIC = true;
            SOUND_EFFECTS = true;
            BACKGROUND_MUSIC_VOLUME = 50f;
            SOUND_EFFECTS_VOLUME = 100f;

            SHOW_DEBUG_PANEL = false;
            DRAW_BOUNDING_BOXES = false;
            DRAW_BOUNDING_BOXES_INTERACTIVES = false;
            DRAW_GRASS = true;
            ENABLE_LOW_QUALITY_SWITCH = true;
            ENABLE_LOW_QUALITY_IN_LOGIN_SCENE = false;

            MSAA_ENABLED = false;
            ENABLE_DYNAMIC_LIGHTS = true;
            ENABLE_DYNAMIC_LIGHTING_SHADER = true;
            ENABLE_TERRAIN_GPU_LIGHTING = true;
            OPTIMIZE_FOR_INTEGRATED_GPU = false;
            DEBUG_LIGHTING_AREAS = false;
            ENABLE_ITEM_MATERIAL_SHADER = true;
            ENABLE_MONSTER_MATERIAL_SHADER = true;
            ENABLE_WEAPON_TRAIL = true;
            ENABLE_BATCH_OPTIMIZED_SORTING = true;
            ENABLE_STATIC_CHUNK_CACHING = true;
            ENABLE_ITEM_MATERIAL_ANIMATION = false;
            ENABLE_DYNAMIC_BUFFER_POOL = true;
            RENDER_SCALE = 1.0f;
            HIGH_QUALITY_TEXTURES = true;
            ENABLE_WORLD_BLOOM = true;
            ENABLE_MAP_COLOR_GRADE = true;
            ENABLE_FUSED_BLOOM_EXTRACT = true;
            WORLD_BLOOM_BLUR_ITERATIONS = 2;
            ENABLE_HEIGHT_FOG = true;
            DISTANCE_FOG_ENABLED = true;
            DISABLE_VSYNC = true;
            UNLIMITED_FPS = true;
            ENABLE_SHADOW_MAPPING = false;
            ENABLE_DAY_NIGHT_CYCLE = false;
            DAY_NIGHT_SPEED_MULTIPLIER = 60f;
            DYNAMIC_LIGHT_UPDATE_FPS = 30;
            // Default to the Medium preset unless user changes it in options
            // ApplyShadowQualityPreset(ShadowQuality.Medium);
            SHADOW_NEAR_PLANE = 10f;
            SHADOW_FAR_PLANE = 6000f;
            SHADOW_BIAS = 0.005f;
            SHADOW_NORMAL_BIAS = 0.008f;

            if (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
            {
                DISABLE_VSYNC = false;
                UNLIMITED_FPS = false;
                RENDER_SCALE = 0.75f;
                DRAW_GRASS = false;
                ENABLE_DYNAMIC_LIGHTS = false;
                ENABLE_DYNAMIC_LIGHTING_SHADER = false;
                ENABLE_TERRAIN_GPU_LIGHTING = false;
                ENABLE_ITEM_MATERIAL_SHADER = false;
                ENABLE_MONSTER_MATERIAL_SHADER = false;
                ENABLE_WEAPON_TRAIL = false;
                ENABLE_WORLD_BLOOM = false;
                ENABLE_MAP_COLOR_GRADE = false;
                WORLD_BLOOM_BLUR_ITERATIONS = 1;
                ENABLE_HEIGHT_FOG = false;
                DISTANCE_FOG_ENABLED = true;
                OPTIMIZE_FOR_INTEGRATED_GPU = true;
                HIGH_QUALITY_TEXTURES = false;
                DYNAMIC_LIGHT_UPDATE_FPS = 20;
            }

            if (OperatingSystem.IsIOS())
            {
                // On iOS the app bundle is read-only and the only user-visible, writable location
                // (Files app -> "On My iPhone/MuIos") is the sandbox Documents directory.
                // Use a runtime check because Client.Main is built without the IOS define symbol.
                // MyDocuments and Personal both map to it,
                // but resolve explicitly and fall back to HOME/Documents just in case.
                var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (string.IsNullOrEmpty(documentsPath))
                    documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
                if (string.IsNullOrEmpty(documentsPath))
                    documentsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
                DataPath = Path.Combine(documentsPath, "Data");
            }
            else
            {
                DataPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
            }
        }

#if DEBUG
        private static void ApplyDebugDefaults()
        {
            DRAW_BOUNDING_BOXES = false;
            BACKGROUND_MUSIC = false;
            SOUND_EFFECTS = false;
            SHOW_DEBUG_PANEL = true;
        }
#endif
    }
}
