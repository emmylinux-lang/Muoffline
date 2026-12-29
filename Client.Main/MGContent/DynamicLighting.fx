// DynamicLighting.fx - Dynamic lighting shader for 3D objects

#if OPENGL
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_5_0
    #define PS_SHADERMODEL ps_5_0
#endif

#include "WorldFog.fxh"

// Transformation matrices
float4x4 World;
float4x4 View;
float4x4 Projection;
float4x4 WorldViewProjection;

// Camera position for specular highlights
float3 EyePosition;

// Texture
texture DiffuseTexture;
sampler2D SamplerState0 = sampler_state
{
    Texture = <DiffuseTexture>;
    AddressU = Wrap;
    AddressV = Wrap;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
};

// Lighting parameters  
float3 AmbientLight = float3(0.8, 0.8, 0.8);
float Alpha = 1.0;
float3 SunDirection = float3(1.0, 0.0, -0.6);
float3 SunColor = float3(1.0, 0.95, 0.85);
float SunStrength = 0.8;
float ShadowStrength = 0.5;
float4x4 LightViewProjection;
float2 ShadowMapTexelSize = float2(1.0 / 2048.0, 1.0 / 2048.0);
float ShadowBias = 0.0015;
float ShadowNormalBias = 0.0025;
// Use float for both DX and OpenGL for C# compatibility (SetValue works with float on both)
float ShadowsEnabled = 0.0;

texture ShadowMap;
sampler2D ShadowSampler = sampler_state
{
    Texture = <ShadowMap>;
    AddressU = Clamp;
    AddressV = Clamp;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Point;
};

// Dynamic lights
#define MAX_LIGHTS 32
float3 LightPositions[MAX_LIGHTS];
float3 LightColors[MAX_LIGHTS];
float LightRadii[MAX_LIGHTS];
float LightIntensities[MAX_LIGHTS];
int ActiveLightCount = 0;
int MaxLightsToProcess = MAX_LIGHTS;
// Use float for both DX and OpenGL for C# compatibility (SetValue works with float on both)
float DebugLightingAreas = 0.0;
float UseVertexColorLighting = 0.0;
float TerrainLightingPass = 0.0;
float TerrainDynamicIntensityScale = 1.5;
float GlobalLightMultiplier = 1.0; // Day-night cycle multiplier for vertex color lighting

// Terrain static lighting
float3 TerrainLight = float3(1.0, 1.0, 1.0);

// Shared mipless 512x512 lattice noise for terrain anti-tiling
texture WorldNoiseTexture;
sampler2D WorldNoiseSampler = sampler_state
{
    Texture = <WorldNoiseTexture>;
    AddressU = Wrap;
    AddressV = Wrap;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Point;
};

// Terrain anti-tiling: 0 = regular, 1 = vary RGB keeping alpha, 2 = vary opaque texture
float TerrainAntiTiling = 0.0;

// Rim light for characters (RimStrength 0 for everything else): view-grazing edges pick up RimColor.
float RimStrength = 0.0;
float3 RimColor = float3(0.6, 0.7, 0.85);
float3 RimEyePosition = float3(0.0, 0.0, 0.0);

// Terrain UV generation (CPU-friendly: compute UV from world position in shader)
float2 TerrainUvScale = float2(0.0, 0.0);      // UV per world unit (already includes 1/TERRAIN_SCALE)
float UseProceduralTerrainUV = 0.0;            // 0 = use vertex TexCoord (objects), 1 = procedural (terrain)
float IsWaterTexture = 0.0;                    // 1 = apply water flow/distortion in VS
float2 WaterFlowDirection = float2(1.0, 0.0);
float WaterTotal = 0.0;
float DistortionAmplitude = 0.0;
float DistortionFrequency = 0.0;

// Input structures
struct VertexInput
{
    float3 Position : POSITION0;
    float3 Normal   : NORMAL0;
    float2 TexCoord : TEXCOORD0;
    float4 Color    : COLOR0;
};

struct PixelInput
{
    float4 Position     : SV_POSITION;
    float2 TexCoord     : TEXCOORD0;
    float3 WorldPos     : TEXCOORD1;
    float3 Normal       : TEXCOORD2;
    float4 Color        : COLOR0;
    float3 DynamicLight : TEXCOORD3; // Pre-computed dynamic lighting for terrain (vertex-based)
    float4 NoiseUv      : TEXCOORD4; // Pre-scaled in highp VS for fp16-safe PS anti-tiling
};

// Terrain lighting: process ALL uploaded lights so no selection boundary
// exists (which caused visible flickering when lights swapped in/out of
// the top-N set between snapshots).  Must match DynamicLightArrayCapacity
// on the CPU side (32).  DX vs_5_0 has no instruction limit; GL vs_3_0
// has 512 slots, but the branchless active-mask approach keeps ALU low.
// Keep equal to MAX_LIGHTS on OpenGL too: MojoShader trims unused trailing array
// elements from VS_Terrain's constant buffer while MonoGame still uploads all
// MAX_LIGHTS elements, causing Buffer.BlockCopy Argument_InvalidOffLen crashes.
#define TERRAIN_MAX_LIGHTS MAX_LIGHTS
float3 CalculateTerrainLighting(float3 worldPos, float3 normal)
{
    float3 dynamicLight = float3(0, 0, 0);

    // Fast path when no dynamic lights are active in the current frame.
    if (ActiveLightCount <= 0 || MaxLightsToProcess <= 0)
        return dynamicLight;

    // Static loop bound so MojoShader (OpenGL vs_3_0) can unroll without
    // "relative address needs replicate swizzle" errors from dynamic indexing.
    // Inactive slots are zeroed out branchlessly via the 'active' mask.
    float fLightCount = float(min(ActiveLightCount, MaxLightsToProcess));

    for (int i = 0; i < TERRAIN_MAX_LIGHTS; i++)
    {
        // Branchless mask: 1.0 if i < lightCount, 0.0 otherwise
        float active = step(float(i) + 0.5, fLightCount);

        float3 lightPos = LightPositions[i];
        float3 lightColor = LightColors[i];
        float lightRadius = LightRadii[i];
        float lightIntensity = LightIntensities[i];

        // Vector to light (radius-normalized to avoid fp16 overflow in mediump shaders)
        float3 lightDir = lightPos - worldPos;
        float invRadius = 1.0 / max(lightRadius, 1.0);
        float3 scaledDir = clamp(lightDir * invRadius, -16.0, 16.0);
        float normalizedDist = dot(scaledDir, scaledDir);

        // Early skip if outside radius (branchless)
        float inRange = step(normalizedDist, 1.0);

        // Smooth quadratic falloff (faster than linear, looks good)
        float attenuation = saturate(1.0 - normalizedDist) * inRange;

        // Hemisphere check for terrain (light from above)
        float vertical = saturate(scaledDir.z);
        attenuation *= vertical;

        // Fast normalize using rsqrt
        float invNormDist = rsqrt(normalizedDist + 0.0001);
        lightDir = scaledDir * invNormDist;

        // Simple diffuse
        float diffuse = saturate(dot(normal, lightDir));

        dynamicLight += lightColor * (lightIntensity * diffuse * attenuation * active);
    }

    return dynamicLight;
}

// Full quality dynamic lighting for objects (per-pixel)
float3 CalculateDynamicLighting(float3 worldPos, float3 normal)
{
    float3 dynamicLight = float3(0, 0, 0);

    // Process all available lights for objects
    int lightCount = min(min(ActiveLightCount, MaxLightsToProcess), MAX_LIGHTS);

    for (int i = 0; i < lightCount; i++)
    {
        float3 lightPos = LightPositions[i];
        float3 lightColor = LightColors[i];
        float lightRadius = LightRadii[i];
        float lightIntensity = LightIntensities[i];

        // Scale by 1/lightRadius and clamp so dot(scaledDir, scaledDir) stays <= 768
        // and never overflows fp16 (mediump float max = 65504) on iOS/OpenGL ES.
        float3 lightDir = lightPos - worldPos;
        float invRadius = 1.0 / max(lightRadius, 1.0);
        float3 scaledDir = clamp(lightDir * invRadius, -16.0, 16.0);
        float normDistSq = dot(scaledDir, scaledDir);

        // Skip light if outside radius using multiplication instead of branches
        float inRange = step(normDistSq, 1.0);

        // Fast inverse distance in radius-normalized units
        float invNormDist = rsqrt(normDistSq + 0.0001);
        float normDist = min(normDistSq * invNormDist, 1.0);
        float attenuation = saturate(1.0 - normDist) * inRange;

        // Normalize light direction using precomputed inverse distance
        lightDir = scaledDir * invNormDist;

        // Simple diffuse with saturate (clamp to 0-1)
        float diffuse = saturate(dot(normal, lightDir));

        // Single multiply-add operation with all optimizations
        dynamicLight += lightColor * (lightIntensity * diffuse * attenuation);
    }

    return dynamicLight;
}

// ============================================================================
// VERTEX SHADERS - Separate versions for terrain and objects
// ============================================================================

// Vertex Shader for TERRAIN - calculates dynamic lighting per-vertex
PixelInput VS_Terrain(VertexInput input)
{
    PixelInput output;
    float4 worldPos = mul(float4(input.Position, 1.0), World);
    output.WorldPos = worldPos.xyz;
    output.Position = mul(worldPos, mul(View, Projection));
    output.Normal = normalize(mul(input.Normal, (float3x3)World));

    // Default to vertex-provided UVs (objects), but allow terrain to use procedural UVs.
    float2 procUv = worldPos.xy * TerrainUvScale;
    if (IsWaterTexture > 0.5)
    {
        float2 uv = procUv + WaterFlowDirection * WaterTotal;
        float f = max(0.01, DistortionFrequency);
        float wrapPeriod = 6.2831853 / f; // 2*pi/f
        float phase = WaterTotal - floor(WaterTotal / wrapPeriod) * wrapPeriod;
        uv.x += sin((procUv.x + phase) * f) * DistortionAmplitude;
        uv.y += cos((procUv.y + phase) * f) * DistortionAmplitude;
        procUv = uv;
    }
    output.TexCoord = lerp(input.TexCoord, procUv, UseProceduralTerrainUV);

    output.Color = input.Color;
    // Calculate dynamic lighting per-vertex for terrain (8 lights max, faster)
    output.DynamicLight = CalculateTerrainLighting(output.WorldPos, output.Normal);
    // Pre-scale world noise UVs in highp VS so PS stays in [0, 1] with full fp16 precision on iOS.
    output.NoiseUv = float4(
        worldPos.xy * (0.0042 / 512.0),
        worldPos.xy * (0.011 / 512.0) + (7.3 / 512.0));
    return output;
}

// Vertex Shader for OBJECTS - no dynamic light calculation (done in PS)
PixelInput VS_Objects(VertexInput input)
{
    PixelInput output;
    float4 worldPos = mul(float4(input.Position, 1.0), World);
    output.WorldPos = worldPos.xyz;
    output.Position = mul(worldPos, mul(View, Projection));
    output.Normal = normalize(mul(input.Normal, (float3x3)World));
    output.TexCoord = input.TexCoord;
    output.Color = input.Color;
    output.DynamicLight = float3(0, 0, 0); // Not used, PS calculates per-pixel
    output.NoiseUv = float4(0.0, 0.0, 0.0, 0.0);
    return output;
}

float SampleShadow(float3 worldPos, float3 normal)
{
    if (ShadowsEnabled <= 0.5)
        return 1.0;

    float4 lightPos = mul(float4(worldPos, 1.0), LightViewProjection);
    float3 proj = lightPos.xyz / lightPos.w;

    // Map from NDC to UV coordinates
    // Both DirectX and OpenGL need Y flip due to texture coordinate systems
#if OPENGL
    float2 uv = float2(proj.x * 0.5 + 0.5, 0.5 - proj.y * 0.5); // Flip Y for OpenGL render target
    float depth = proj.z * 0.5 + 0.5; // OpenGL depth is [-1, 1], map to [0, 1]
#else
    float2 uv = float2(proj.x * 0.5 + 0.5, 0.5 - proj.y * 0.5); // Flip Y for DirectX
    float depth = proj.z; // DirectX depth is already [0, 1]
#endif

    // Check if outside shadow map bounds (branchless)
    float2 uvClamped = saturate(uv);
    float inBounds = step(abs(uv.x - uvClamped.x) + abs(uv.y - uvClamped.y), 0.0001);

    float ndotl = saturate(dot(normal, -SunDirection));
    float bias = ShadowBias + ShadowNormalBias * (1.0 - ndotl);

    // 2x2 PCF (4 samples) - use tex2Dlod for OpenGL compatibility (no gradient operations)
    float shadow = 0.0;
    shadow += step(depth - bias, tex2Dlod(ShadowSampler, float4(uv + float2(-0.5, -0.5) * ShadowMapTexelSize, 0, 0)).r);
    shadow += step(depth - bias, tex2Dlod(ShadowSampler, float4(uv + float2( 0.5, -0.5) * ShadowMapTexelSize, 0, 0)).r);
    shadow += step(depth - bias, tex2Dlod(ShadowSampler, float4(uv + float2(-0.5,  0.5) * ShadowMapTexelSize, 0, 0)).r);
    shadow += step(depth - bias, tex2Dlod(ShadowSampler, float4(uv + float2( 0.5,  0.5) * ShadowMapTexelSize, 0, 0)).r);
    shadow *= 0.25;

    // Blend to no shadow (1.0) when outside bounds or shadows disabled
    return lerp(1.0, shadow, inBounds * ShadowsEnabled);
}

// ============================================================================
// PIXEL SHADERS - Separate versions for terrain and objects (NO BRANCHES!)
// ============================================================================

// Helper: Prepare normal (branchless for both DX and GL)
float3 PrepareNormal(float3 rawNormal)
{
    float normalLenSq = dot(rawNormal, rawNormal);
    float useFallback = step(normalLenSq, 0.0001);
    return normalize(rawNormal * (1.0 - useFallback) + float3(0.0, 0.0, 1.0) * useFallback);
}

// Consecutive pairs of sin(float2(3, 7) * i), i = 0..8.
// Constant comparisons work on ps_3_0 without dynamic table indexing.
float4 TerrainOffsetPair(float index)
{
    float4 offsets = float4(0.000000000, 0.000000000, 0.141120008, 0.656986599);
    if (index >= 1.0) offsets = float4(0.141120008, 0.656986599, -0.279415498, 0.990607356);
    if (index >= 2.0) offsets = float4(-0.279415498, 0.990607356, 0.412118485, 0.836655639);
    if (index >= 3.0) offsets = float4(0.412118485, 0.836655639, -0.536572918, 0.270905788);
    if (index >= 4.0) offsets = float4(-0.536572918, 0.270905788, 0.650287840, -0.428182669);
    if (index >= 5.0) offsets = float4(0.650287840, -0.428182669, -0.750987247, -0.916521548);
    if (index >= 6.0) offsets = float4(-0.750987247, -0.916521548, 0.836655639, -0.953752653);
    if (index >= 7.0) offsets = float4(0.836655639, -0.953752653, -0.905578362, -0.521551002);
    return offsets;
}

// Pixel Shader for TERRAIN - uses vertex color lighting + vertex dynamic light
float4 PS_Terrain(PixelInput input) : SV_Target
{
    float4 texColor = tex2D(SamplerState0, input.TexCoord);
    float finalAlpha = texColor.a * Alpha * input.Color.a;
    clip(finalAlpha - 0.01);

    // fp16-safe anti-tiling: NoiseUv is pre-scaled in highp VS so all samples/math stay in [0, 8].
    // Uses plain tex2D (mipless WorldNoiseTexture) with no tex2Dgrad/ddx/ddy for GLES 2/3 & Metal safety.
    if (TerrainAntiTiling > 0.5)
    {
        float n1 = tex2D(WorldNoiseSampler, input.NoiseUv.xy).r;
        float n2 = tex2D(WorldNoiseSampler, input.NoiseUv.zw).r;
        float k = n1 * 0.7 + n2 * 0.3;
        float l = k * 8.0;
        float index = min(floor(l), 7.0);
        float4 offsets = TerrainOffsetPair(index);
        float3 a = tex2D(SamplerState0, input.TexCoord + offsets.xy).rgb;
        float3 b = tex2D(SamplerState0, input.TexCoord + offsets.zw).rgb;
        float3 d = a - b;
        float blend = smoothstep(0.2, 0.8, (l - index) - 0.1 * (d.x + d.y + d.z));
        float2 uvTone = input.NoiseUv.xy * 0.2143 + 0.0807;
        float tone = tex2D(WorldNoiseSampler, uvTone).r;
        texColor.rgb = lerp(a, b, blend) * (0.9 + tone * 0.18);
    }

    float3 normal = PrepareNormal(input.Normal);

    // Terrain uses vertex color lighting (pre-baked)
    float3 baseLight = input.Color.rgb * GlobalLightMultiplier;

    // Use pre-computed dynamic lighting from vertex shader
    float3 dynamicLight = input.DynamicLight;
    float hasActiveLights = step(1.0, float(ActiveLightCount));
    float3 finalLight = baseLight + dynamicLight * TerrainDynamicIntensityScale * hasActiveLights;

    // Debug mode
    float isDebugPixel = DebugLightingAreas * step(0.1, length(dynamicLight)) * hasActiveLights;

    // Shadows
    float shadowTerm = SampleShadow(input.WorldPos, normal);
    float shadowMix = lerp(1.0 - ShadowStrength, 1.0, shadowTerm);
    finalLight *= lerp(1.0, shadowMix, ShadowsEnabled);

    float3 finalColor = texColor.rgb * finalLight;
    finalColor = lerp(finalColor, float3(0, 0, 0), isDebugPixel);
    finalColor = ApplyWorldFog(finalColor, input.WorldPos);

    return float4(finalColor, finalAlpha);
}

// Pixel Shader for OBJECTS - uses sun lighting + per-pixel dynamic light
float4 PS_Objects(PixelInput input) : SV_Target
{
    float4 texColor = tex2D(SamplerState0, input.TexCoord);
    float finalAlpha = texColor.a * Alpha * input.Color.a;
    clip(finalAlpha - 0.01);

    float3 normal = PrepareNormal(input.Normal);

    // Objects use sun-based lighting
    float3 sunDir = normalize(SunDirection);
    float ndotlRaw = dot(normal, -sunDir);
    float ndotl = saturate(ndotlRaw);
    float backfill = saturate(-ndotlRaw) * 0.35;
    ndotl += backfill;
    float shadowFactor = saturate(lerp(1.0 - ShadowStrength, 1.0, ndotl));
    float3 sunLight = SunColor * ndotl * SunStrength;
    float3 baseLight = AmbientLight * shadowFactor + sunLight;

    // Calculate per-pixel dynamic lighting (higher quality for objects)
    float3 dynamicLight = CalculateDynamicLighting(input.WorldPos, normal);
    float hasActiveLights = step(1.0, float(ActiveLightCount));
    float3 finalLight = baseLight + dynamicLight * TerrainDynamicIntensityScale * hasActiveLights;

    // Debug mode
    float isDebugPixel = DebugLightingAreas * step(0.1, length(dynamicLight)) * hasActiveLights;

    // Shadows
    float shadowTerm = SampleShadow(input.WorldPos, normal);
    float shadowMix = lerp(1.0 - ShadowStrength, 1.0, shadowTerm);
    finalLight *= lerp(1.0, shadowMix, ShadowsEnabled);

    // Character rim light: scale delta to kilounits before dot/rsqrt to avoid fp16 overflow on iOS.
    float3 rimAdd = float3(0.0, 0.0, 0.0);
    if (RimStrength > 0.001)
    {
        float3 toEyeK = RimEyePosition * 0.001 - input.WorldPos * 0.001;
        float lenSqK = dot(toEyeK, toEyeK);
        float3 toEye = toEyeK * rsqrt(max(lenSqK, 0.0001));
        float rim = 1.0 - saturate(dot(normal, toEye));
        float3 rimLight = RimColor * (rim * rim * RimStrength);
        finalLight += rimLight;
        rimAdd = rimLight * 0.3; // dark armour textures still get a visible edge
    }

    float3 finalColor = texColor.rgb * finalLight + rimAdd;
    finalColor = lerp(finalColor, float3(0, 0, 0), isDebugPixel);
    finalColor = ApplyWorldFog(finalColor, input.WorldPos);

    return float4(finalColor, finalAlpha);
}

// ============================================================================
// TECHNIQUES - Switch in C# code instead of using uniform branches
// ============================================================================

// Default technique for OBJECTS (sun lighting + per-pixel dynamic lights)
technique DynamicLighting
{
    pass Pass1
    {
        VertexShader = compile VS_SHADERMODEL VS_Objects();
        PixelShader = compile PS_SHADERMODEL PS_Objects();
    }
}

// Technique for TERRAIN (vertex color lighting + vertex dynamic lights)
technique DynamicLighting_Terrain
{
    pass Pass1
    {
        VertexShader = compile VS_SHADERMODEL VS_Terrain();
        PixelShader = compile PS_SHADERMODEL PS_Terrain();
    }
}

struct ShadowVertexOutput
{
    float4 Position : SV_POSITION;
    float2 TexCoord : TEXCOORD0;
    float2 Depth    : TEXCOORD1; // x = z, y = w (pass depth from VS since PS can't access SV_POSITION.zw in ps_3_0)
};

// Use same input struct as main technique to ensure vertex layout compatibility
ShadowVertexOutput ShadowVS(VertexInput input)
{
    ShadowVertexOutput output;
    float4 worldPos = mul(float4(input.Position, 1.0), World);
    output.Position = mul(worldPos, LightViewProjection);
    float2 procUv = worldPos.xy * TerrainUvScale;
    output.TexCoord = lerp(input.TexCoord, procUv, UseProceduralTerrainUV);
    output.Depth = output.Position.zw; // Pass z and w for depth calculation in PS
    return output;
}

float AoDepthScale = 0.0;
float ShadowOpaqueCaster = 0.0;

float4 ShadowPS(ShadowVertexOutput input) : SV_TARGET
{
    if (ShadowOpaqueCaster < 0.5)
    {
        float alphaMask = tex2D(SamplerState0, input.TexCoord).a;
        clip(alphaMask - 0.01);
    }

    if (AoDepthScale > 0.0)
    {
        float aoDepth = saturate(input.Depth.y * AoDepthScale);
        return float4(aoDepth, aoDepth, aoDepth, 1.0);
    }

    // Use interpolated depth values (passed from VS since ps_3_0 can't access SV_POSITION.zw)
    float depth = input.Depth.x / input.Depth.y;
#if OPENGL
    float linearDepth = depth * 0.5 + 0.5; // Map from [-1, 1] to [0, 1]
#else
    float linearDepth = depth; // DirectX already in [0, 1]
#endif
    return float4(linearDepth, linearDepth, linearDepth, 1.0);
}

technique ShadowCaster
{
    pass Pass1
    {
        VertexShader = compile VS_SHADERMODEL ShadowVS();
        PixelShader  = compile PS_SHADERMODEL ShadowPS();
    }
}
