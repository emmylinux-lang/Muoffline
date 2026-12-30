using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Client.Main.Objects
{
    public abstract partial class ModelObject
    {
        private sealed class ModelEffectBindings
        {
            private readonly Effect _effect;
            private readonly Dictionary<string, EffectTechnique> _techniques = new(StringComparer.Ordinal);

            public ModelEffectBindings(Effect effect)
            {
                _effect = effect;
                BonePaletteTexture = effect.Parameters["BonePaletteTexture"];
                BonePaletteBase = effect.Parameters["BonePaletteBase"];
                CrowdBonePaletteTexture = effect.Parameters["CrowdBonePaletteTexture"];
                CrowdBonePaletteRowCount = effect.Parameters["CrowdBonePaletteRowCount"];
                World = effect.Parameters["World"];
                WorldViewProjection = effect.Parameters["WorldViewProjection"];
                ViewProjection = effect.Parameters["ViewProjection"];
                EyePosition = effect.Parameters["EyePosition"];
                SunDirection = effect.Parameters["SunDirection"];
                LightDirection = effect.Parameters["LightDirection"];
                SunColor = effect.Parameters["SunColor"];
                SunStrength = effect.Parameters["SunStrength"];
                ShadowStrength = effect.Parameters["ShadowStrength"];
                Alpha = effect.Parameters["Alpha"];
                AdditiveAlphaCutoff = effect.Parameters["AdditiveAlphaCutoff"];
                DepthAlphaCutoff = effect.Parameters["DepthAlphaCutoff"];
                AlphaCeiling = effect.Parameters["AlphaCeiling"];
                TerrainDynamicIntensityScale = effect.Parameters["TerrainDynamicIntensityScale"];
                AmbientLight = effect.Parameters["AmbientLight"];
                DebugLightingAreas = effect.Parameters["DebugLightingAreas"];
                DiffuseTexture = effect.Parameters["DiffuseTexture"];
                Chrome02Texture = effect.Parameters["Chrome02Texture"];
                Shiny01Texture = effect.Parameters["Shiny01Texture"];
                Chrome01Texture = effect.Parameters["Chrome01Texture"];
                ItemOptions = effect.Parameters["ItemOptions"];
                ItemMaterialGroup = effect.Parameters["ItemMaterialGroup"];
                ItemMaterialIndex = effect.Parameters["ItemMaterialIndex"];
                HighLevelTexturesAvailable = effect.Parameters["HighLevelTexturesAvailable"];
                IsAncient = effect.Parameters["IsAncient"];
                IsExcellent = effect.Parameters["IsExcellent"];
                GlowColor = effect.Parameters["GlowColor"];
                ItemChromeColor = effect.Parameters["ItemChromeColor"];
                ItemChrome2Tint = effect.Parameters["ItemChrome2Tint"];
                ItemAncientColor = effect.Parameters["ItemAncientColor"];
                ChromeOverlayMode = effect.Parameters["ChromeOverlayMode"];
                ChromeOverlayColor = effect.Parameters["ChromeOverlayColor"];
                ChromeOverlayUvOffset = effect.Parameters["ChromeOverlayUvOffset"];
                ChromeOverlayAlpha = effect.Parameters["ChromeOverlayAlpha"];
                GlowIntensity = effect.Parameters["GlowIntensity"];
                EnableGlow = effect.Parameters["EnableGlow"];
                SimpleColorMode = effect.Parameters["SimpleColorMode"];
                HighlightColor = effect.Parameters["HighlightColor"];
                ShadowTint = effect.Parameters["ShadowTint"];
                ShadowTexture = effect.Parameters["ShadowTexture"];
                LightViewProjection = effect.Parameters["LightViewProjection"];
                ShadowMapTexelSize = effect.Parameters["ShadowMapTexelSize"];
                ShadowBias = effect.Parameters["ShadowBias"];
                ShadowNormalBias = effect.Parameters["ShadowNormalBias"];
                UseProceduralTerrainUv = effect.Parameters["UseProceduralTerrainUV"];
                IsWaterTexture = effect.Parameters["IsWaterTexture"];
                TextureCoordinateOffset = effect.Parameters["TextureCoordinateOffset"];
                MaterialTint = effect.Parameters["MaterialTint"];
                ProjectedShadowMatrix = effect.Parameters["ProjectedShadowMatrix"];
                ProjectedShadowOpacity = effect.Parameters["ProjectedShadowOpacity"];
                GroundHeightTexture = effect.Parameters["GroundHeightTexture"];
                GroundPatch = effect.Parameters["GroundPatch"];
                GroundPatchOrigin = effect.Parameters["GroundPatchOrigin"];
                ShadowOpaqueCaster = effect.Parameters["ShadowOpaqueCaster"];
                RimStrength = effect.Parameters["RimStrength"];
                RimEyePosition = effect.Parameters["RimEyePosition"];
            }

            public EffectParameter BonePaletteTexture { get; }
            public EffectParameter BonePaletteBase { get; }
            public EffectParameter CrowdBonePaletteTexture { get; }
            public EffectParameter CrowdBonePaletteRowCount { get; }
            public EffectParameter World { get; }
            public EffectParameter WorldViewProjection { get; }
            public EffectParameter ViewProjection { get; }
            public EffectParameter EyePosition { get; }
            public EffectParameter SunDirection { get; }
            public EffectParameter LightDirection { get; }
            public EffectParameter SunColor { get; }
            public EffectParameter SunStrength { get; }
            public EffectParameter ShadowStrength { get; }
            public EffectParameter Alpha { get; }
            public EffectParameter AdditiveAlphaCutoff { get; }
            public EffectParameter DepthAlphaCutoff { get; }
            public EffectParameter AlphaCeiling { get; }
            public EffectParameter TerrainDynamicIntensityScale { get; }
            public EffectParameter AmbientLight { get; }
            public EffectParameter DebugLightingAreas { get; }
            public EffectParameter DiffuseTexture { get; }
            public EffectParameter Chrome02Texture { get; }
            public EffectParameter Shiny01Texture { get; }
            public EffectParameter Chrome01Texture { get; }
            public EffectParameter ItemOptions { get; }
            public EffectParameter ItemMaterialGroup { get; }
            public EffectParameter ItemMaterialIndex { get; }
            public EffectParameter HighLevelTexturesAvailable { get; }
            public EffectParameter IsAncient { get; }
            public EffectParameter IsExcellent { get; }
            public EffectParameter GlowColor { get; }
            public EffectParameter ItemChromeColor { get; }
            public EffectParameter ItemChrome2Tint { get; }
            public EffectParameter ItemAncientColor { get; }
            public EffectParameter ChromeOverlayMode { get; }
            public EffectParameter ChromeOverlayColor { get; }
            public EffectParameter ChromeOverlayUvOffset { get; }
            public EffectParameter ChromeOverlayAlpha { get; }
            public EffectParameter GlowIntensity { get; }
            public EffectParameter EnableGlow { get; }
            public EffectParameter SimpleColorMode { get; }
            public EffectParameter HighlightColor { get; }
            public EffectParameter ShadowTint { get; }
            public EffectParameter ShadowTexture { get; }
            public EffectParameter LightViewProjection { get; }
            public EffectParameter ShadowMapTexelSize { get; }
            public EffectParameter ShadowBias { get; }
            public EffectParameter ShadowNormalBias { get; }
            public EffectParameter UseProceduralTerrainUv { get; }
            public EffectParameter IsWaterTexture { get; }
            public EffectParameter TextureCoordinateOffset { get; }
            public EffectParameter MaterialTint { get; }
            public EffectParameter ProjectedShadowMatrix { get; }
            public EffectParameter ProjectedShadowOpacity { get; }
            public EffectParameter GroundHeightTexture { get; }
            public EffectParameter GroundPatch { get; }
            public EffectParameter GroundPatchOrigin { get; }
            public EffectParameter ShadowOpaqueCaster { get; }
            public EffectParameter RimStrength { get; }
            public EffectParameter RimEyePosition { get; }

            public Matrix[] BonePaletteSource;
            public uint BonePalettePoseVersion = uint.MaxValue;
            public int BonePaletteCount;
            public int BonePaletteGeneration = -1;
            public Texture2D BonePaletteBoundTexture;

            public EffectTechnique GetTechnique(string name)
            {
                if (string.IsNullOrEmpty(name))
                    return null;

                if (_techniques.TryGetValue(name, out EffectTechnique cached))
                    return cached;

                EffectTechnique resolved = null;
                var techniques = _effect.Techniques;
                for (int i = 0; i < techniques.Count; i++)
                {
                    EffectTechnique technique = techniques[i];
                    if (string.Equals(technique.Name, name, StringComparison.Ordinal))
                    {
                        resolved = technique;
                        break;
                    }
                }

                _techniques[name] = resolved;
                return resolved;
            }
        }

        private static readonly ConditionalWeakTable<Effect, ModelEffectBindings> _modelEffectBindings = new();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ModelEffectBindings GetModelEffectBindings(Effect effect) =>
            effect == null ? null : _modelEffectBindings.GetValue(effect, static value => new ModelEffectBindings(value));

        private static EffectTechnique TryGetTechnique(Effect effect, string name) =>
            GetModelEffectBindings(effect)?.GetTechnique(name);
    }
}
