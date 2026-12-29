#nullable enable
using Client.Main.Controllers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Graphics
{
    /// <summary>
    /// Ground-hugging height fog parameters for a world.
    /// <see cref="Density"/> is fog opacity at full distance on the ground (0 = off).
    /// </summary>
    public readonly record struct HeightFogPreset(
        Vector3 Color,
        float Density,
        float Falloff = 1f / 140f,
        float Start = 450f,
        float Range = 2600f)
    {
        public static readonly HeightFogPreset None = default;
    }

    /// <summary>
    /// Shared linear distance fog and height fog state pushed into world shaders each frame.
    /// </summary>
    public static class WorldFog
    {
        public static bool Enabled;
        public static Vector3 Color = new(0f, 0f, 0f);
        public static float Start = 2000f;
        public static float End = 2700f;

        /// <summary>
        /// General distance fog used across all worlds when no world-specific linear fog overrides it.
        /// </summary>
        public static bool DistanceFogEnabled;
        public static Vector3 DistanceColor = new(0f, 0f, 0f);

        /// <summary>Ground-hugging height fog of the current world (Density 0 = off).</summary>
        public static HeightFogPreset Height;
        /// <summary>World Z the height fog is measured from (set each frame near the camera target ground).</summary>
        public static float HeightBase;

        public static void Apply(Effect effect, Vector3 cameraPosition)
        {
            float heightDensity = Constants.ENABLE_HEIGHT_FOG ? Height.Density : 0f;
            effect.Parameters["HeightFogDensity"]?.SetValue(heightDensity);
            effect.Parameters["FogCameraPosition"]?.SetValue(cameraPosition);
            if (heightDensity > 0f)
            {
                effect.Parameters["HeightFogColor"]?.SetValue(Height.Color);
                effect.Parameters["HeightFogBase"]?.SetValue(HeightBase);
                effect.Parameters["HeightFogFalloff"]?.SetValue(Height.Falloff);
                effect.Parameters["HeightFogStart"]?.SetValue(Height.Start);
                effect.Parameters["HeightFogRange"]?.SetValue(Height.Range);
            }

            bool distanceFog = !Enabled && DistanceFogEnabled;
            effect.Parameters["FogEnabled"]?.SetValue(Enabled || distanceFog ? 1f : 0f);
            if (!Enabled && !distanceFog)
                return;

            effect.Parameters["FogColor"]?.SetValue(Enabled ? Color : DistanceColor);
            effect.Parameters["FogStart"]?.SetValue(Enabled ? Start : Constants.DISTANCE_FOG_START);
            effect.Parameters["FogEnd"]?.SetValue(Enabled ? End : Constants.DISTANCE_FOG_END);
            effect.Parameters["FogCameraPosition"]?.SetValue(cameraPosition);
        }

        public static void Apply(IEffectFog effect)
        {
            bool distanceFog = !Enabled && DistanceFogEnabled;
            effect.FogEnabled = Enabled || distanceFog;
            if (!effect.FogEnabled)
                return;

            effect.FogColor = Enabled ? Color : DistanceColor;
            effect.FogStart = Enabled ? Start : Constants.DISTANCE_FOG_START;
            effect.FogEnd = Enabled ? End : Constants.DISTANCE_FOG_END;
        }

        /// <summary>
        /// Temporarily disables fog (or restores active world fog) on all shared effects.
        /// Off-screen 3D previews (inventory items, mobile character preview) must disable fog
        /// because preview models sit outside the world camera range and would render black.
        /// </summary>
        public static void SetOnSharedEffects(bool enabled)
        {
            var graphics = GraphicsManager.Instance;
            if (graphics == null)
                return;

            if (enabled)
            {
                Vector3 cameraPosition = Camera.Instance?.Position ?? Vector3.Zero;
                if (graphics.DynamicLightingEffect != null) Apply(graphics.DynamicLightingEffect, cameraPosition);
                if (graphics.ItemMaterialEffect != null) Apply(graphics.ItemMaterialEffect, cameraPosition);
                if (graphics.MonsterMaterialEffect != null) Apply(graphics.MonsterMaterialEffect, cameraPosition);
                if (graphics.AlphaTestEffect3D != null) Apply(graphics.AlphaTestEffect3D);
                if (graphics.BasicEffect3D != null) Apply(graphics.BasicEffect3D);
                return;
            }

            graphics.DynamicLightingEffect?.Parameters["FogEnabled"]?.SetValue(0f);
            graphics.ItemMaterialEffect?.Parameters["FogEnabled"]?.SetValue(0f);
            graphics.MonsterMaterialEffect?.Parameters["FogEnabled"]?.SetValue(0f);
            graphics.DynamicLightingEffect?.Parameters["HeightFogDensity"]?.SetValue(0f);
            graphics.ItemMaterialEffect?.Parameters["HeightFogDensity"]?.SetValue(0f);
            graphics.MonsterMaterialEffect?.Parameters["HeightFogDensity"]?.SetValue(0f);
            if (graphics.AlphaTestEffect3D != null) graphics.AlphaTestEffect3D.FogEnabled = false;
            if (graphics.BasicEffect3D != null) graphics.BasicEffect3D.FogEnabled = false;
        }

        public static void Disable()
        {
            Enabled = false;
        }
    }
}
