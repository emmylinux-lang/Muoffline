#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_5_0
    #define PS_SHADERMODEL ps_5_0
#endif

#include "WorldFog.fxh"

float4x4 World;
float4x4 View;
float4x4 Projection;
float4x4 WorldViewProjection;

float3 EyePosition;
float3 LightDirection = float3(0.707, -0.707, 0);
float3 AmbientLight = float3(0.8, 0.8, 0.8);
float3 SunColor = float3(1.0, 0.95, 0.85);
float SunStrength = 0.8;

texture DiffuseTexture;
sampler2D DiffuseSampler = sampler_state
{
    Texture = <DiffuseTexture>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
    AddressU = Wrap;
    AddressV = Wrap;
};

texture Chrome02Texture;
sampler2D Chrome02Sampler = sampler_state
{
    Texture = <Chrome02Texture>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};

texture Shiny01Texture;
sampler2D Shiny01Sampler = sampler_state
{
    Texture = <Shiny01Texture>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};

texture Chrome01Texture;
sampler2D Chrome01Sampler = sampler_state
{
    Texture = <Chrome01Texture>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Point;
    AddressU = Wrap;
    AddressV = Wrap;
};

texture ShadowMap;
sampler2D ShadowSampler = sampler_state
{
    Texture = <ShadowMap>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};

int ItemOptions = 0;
float Time = 0;
float4 ItemMotion = float4(0.0, 0.0, 1.0, 0.0); // wave, wave2, cos(t), sin(2t)
float3 ItemPulse = float3(0.6, 0.5, 0.4);       // upgrade, excellent, ancient
float Alpha = 1.0;
float3 GlowColor = float3(0.6, 0.5, 0.0);
bool IsAncient = false;
bool IsExcellent = false;

float3 ItemChromeColor = float3(1.0, 0.5, 0.0);      // PartObjectColor
float4 ItemChrome2Tint = float4(1.0, 1.0, 1.0, 0.0); // PartObjectColor2 (w=1: absolute color)
float3 ItemAncientColor = float3(0.1, 0.6, 1.0);     // PartObjectColor3

int ChromeOverlayMode = 0;
float3 ChromeOverlayColor = float3(1.0, 1.0, 1.0);
float2 ChromeOverlayUvOffset = float2(0.0, 0.0);
float ChromeOverlayAlpha = 1.0;

float4x4 LightViewProjection;
float2 ShadowMapTexelSize = float2(1.0 / 2048.0, 1.0 / 2048.0);
float ShadowBias = 0.0015;
float ShadowNormalBias = 0.0025;
float ShadowsEnabled = 0.0; // OpenGL compatible: use 0.0/1.0 instead of bool
float ShadowStrength = 0.5;
float RimStrength = 0.0;
float3 RimColor = float3(0.6, 0.7, 0.85);

static const float3 LegacyLightVector = float3(0.0, -0.1, -0.8); // ZzzBMD.cpp LightVector

struct VertexShaderInput
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float2 TextureCoordinate : TEXCOORD0;
};

struct VertexShaderOutput
{
    float4 Position : SV_POSITION;
    float3 WorldPosition : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float2 TextureCoordinate : TEXCOORD2;
};

float3 SafeNormalize(float3 v)
{
    return v * rsqrt(max(dot(v, v), 0.000001));
}

float SampleShadow(float3 worldPos, float3 normal)
{
    if (ShadowsEnabled <= 0.5)
        return 1.0;

    float4 lightPos = mul(float4(worldPos, 1.0), LightViewProjection);
    float safeW = (abs(lightPos.w) > 0.0001) ? lightPos.w : 1.0;
    float3 proj = lightPos.xyz / safeW;
    float2 uv = proj.xy * 0.5 + 0.5;
    float depth = proj.z * 0.5 + 0.5;

    float2 uvClamped = saturate(uv);
    float inBounds = step(abs(uv.x - uvClamped.x) + abs(uv.y - uvClamped.y), 0.0001);

    float ndotl = saturate(dot(normal, -LightDirection));
    float bias = ShadowBias + ShadowNormalBias * (1.0 - ndotl);

    float2 offset = ShadowMapTexelSize * 0.5;
    float4 depths;
    depths.x = tex2Dlod(ShadowSampler, float4(uv + float2(-offset.x, -offset.y), 0, 0)).r;
    depths.y = tex2Dlod(ShadowSampler, float4(uv + float2( offset.x, -offset.y), 0, 0)).r;
    depths.z = tex2Dlod(ShadowSampler, float4(uv + float2(-offset.x,  offset.y), 0, 0)).r;
    depths.w = tex2Dlod(ShadowSampler, float4(uv + float2( offset.x,  offset.y), 0, 0)).r;
    float4 visibility = step(depth - bias, depths);
    float shadow = dot(visibility, float4(0.25, 0.25, 0.25, 0.25));
    return lerp(1.0, shadow, inBounds * ShadowsEnabled);
}

VertexShaderOutput MainVS(in VertexShaderInput input)
{
    VertexShaderOutput output = (VertexShaderOutput)0;
    float4 worldPosition = mul(input.Position, World);
    float4 viewPosition = mul(worldPosition, View);
    output.Position = mul(viewPosition, Projection);
    output.WorldPosition = worldPosition.xyz;
    output.Normal = SafeNormalize(mul(input.Normal, (float3x3)World));
    output.TextureCoordinate = input.TextureCoordinate;
    return output;
}

float4 ShadeOverlay(float3 normal, float2 uv, float mode)
{
    float wave = ItemMotion.x;
    float wave2 = ItemMotion.y;
    float3 rgb;

    if (mode < 1.5)
    {
        // RENDER_CHROME (Chrome01)
        rgb = tex2D(Chrome01Sampler, float2(normal.z * 0.5 + wave, normal.y * 0.5 + wave * 2.0)).rgb;
    }
    else if (mode < 2.5)
    {
        // RENDER_CHROME6 (Chrome02)
        float c = (normal.z + normal.x) * 0.8 + wave2 * 2.0;
        rgb = tex2D(Chrome02Sampler, float2(c, c)).rgb;
    }
    else if (mode < 3.5 || mode > 7.5)
    {
        // RENDER_TEXTURE or RENDER_CHROME7
        if (mode > 7.5)
        {
            float diagonal = (normal.z + normal.x) * 0.8;
            uv = float2(diagonal, diagonal);
        }
        rgb = tex2D(DiffuseSampler, uv + ChromeOverlayUvOffset).rgb;
    }
    else if (mode < 4.5)
    {
        // Clamped effect texture shifted by ChromeOverlayUvOffset
        rgb = tex2D(Chrome02Sampler, uv + ChromeOverlayUvOffset).rgb;
    }
    else if (mode < 5.5)
    {
        // RENDER_METAL (Shiny01)
        rgb = tex2D(Shiny01Sampler, float2(normal.z * 0.5 + 0.2, normal.y * 0.5 + 0.5)).rgb;
    }
    else if (mode < 6.5)
    {
        // RENDER_CHROME4 (Chrome02)
        float3 l4 = float3(ItemMotion.zw, 1.0);
        float d4 = dot(normal, l4);
        rgb = tex2D(Chrome02Sampler, float2(d4 + normal.y * 0.5 + l4.y * 3.0, 1.0 - d4 - (normal.z * 0.5 + wave * 3.0))).rgb;
    }
    else
    {
        // RENDER_CHROME5 (Chrome02)
        float3 l5 = float3(ItemMotion.zw, 1.0);
        float d5 = dot(normal, l5);
        rgb = tex2D(Chrome02Sampler, float2(d5 + normal.y * 3.0 + l5.y * 5.0, 1.0 - d5 - (normal.z * 2.5 + wave))).rgb;
    }

    return float4(rgb * ChromeOverlayColor * Alpha, ChromeOverlayAlpha);
}

float3 RimLight(float3 worldPos, float3 normal)
{
    float3 result = float3(0.0, 0.0, 0.0);
    if (RimStrength > 0.0)
    {
        float3 viewDir = SafeNormalize(EyePosition - worldPos);
        float rim = 1.0 - saturate(dot(normal, viewDir));
        result = RimColor * (rim * rim * RimStrength);
    }
    return result;
}

float3 ComputeItemLight(float3 worldPos, float3 normal)
{
    float ndotlRaw = dot(normal, -LightDirection);
    float ndotl = saturate(ndotlRaw) + saturate(-ndotlRaw) * 0.35;
    float shadowFactor = saturate(lerp(1.0 - ShadowStrength, 1.0, ndotl));
    float3 light = AmbientLight * shadowFactor + SunColor * (ndotl * SunStrength);
    float shadowTerm = SampleShadow(worldPos, normal);
    light *= lerp(1.0 - ShadowStrength, 1.0, shadowTerm);
    return light;
}

// Port of SourceMain5.2 RenderPartObjectEffect (ZzzObject.cpp) and BMD::RenderMesh chrome UV generation:
//   +0..+2   base
//   +3..+4   base * (L, 0.6L, 0.6L)
//   +5..+6   base * (0.5L, 0.7L, L)
//   +7..+8   0.8 base + CHROME (Chrome01)
//   +9..+10  0.9 base + CHROME + METAL (Shiny01)
//   +11..+12 0.9 base + CHROME + METAL + CHROME2 (Chrome02)
//   +13..+15 0.9 base + CHROME + METAL + CHROME4 (Chrome02)
//   excellent: + diffuse * (E, 0.3E, 1-E)
//   ancient (non-excellent): + CHROME3 (Chrome02) * ItemAncientColor * A
float4 ShadeItemCore(float4 diffuse, float3 worldPos, float3 normal, float itemOptionsValue,
                     bool isExcellent, bool isAncient, float3 chromeColor, float4 chrome2Tint, float3 ancientColor)
{
    float itemOptions = max(0.0, itemOptionsValue);
    float level = itemOptions - floor(itemOptions * (1.0 / 16.0)) * 16.0;
    float lowChromeMode = floor(itemOptions * (1.0 / 32.0)) - floor(itemOptions * (1.0 / 128.0)) * 4.0;

    float3 rim = RimLight(worldPos, normal);
    float3 light = ComputeItemLight(worldPos, normal) + rim;
    float wave = ItemMotion.x;
    float wave2 = ItemMotion.y;

    float3 rgb;
    if (level < 3.0)
    {
        rgb = diffuse.rgb * light;
        if (lowChromeMode > 0.5)
        {
            float3 l4 = float3(ItemMotion.zw, 1.0);
            float d4 = dot(normal, l4);
            float2 uv4 = float2(d4 + normal.y * 0.5 + l4.y * 3.0, 1.0 - d4 - (normal.z * 0.5 + wave * 3.0));
            rgb += tex2D(Chrome02Sampler, uv4).rgb * light;
            if (lowChromeMode < 1.5)
            {
                float2 uv2 = float2((normal.z + normal.x) * 0.8 + wave2 * 2.0, (normal.y + normal.x) + wave2 * 3.0);
                rgb += tex2D(Chrome02Sampler, uv2).rgb * light * 2.25;
            }
            else
            {
                rgb += diffuse.rgb * light * 0.25;
            }
        }
    }
    else if (level < 5.0)
    {
        float lum = ItemPulse.x;
        rgb = diffuse.rgb * light * float3(lum, lum * 0.6, lum * 0.6);
    }
    else if (level < 7.0)
    {
        float lum = ItemPulse.x;
        rgb = diffuse.rgb * light * float3(lum * 0.5, lum * 0.7, lum);
    }
    else
    {
        float3 bodyLight = light * (level < 9.0 ? 0.8 : 0.9);
        rgb = diffuse.rgb * bodyLight;

        // RENDER_CHROME (Chrome01, Wrap)
        float2 chromeUv = float2(normal.z * 0.5 + wave, normal.y * 0.5 + wave * 2.0);
        rgb += tex2D(Chrome01Sampler, chromeUv).rgb * chromeColor;

        // RENDER_METAL (Shiny01, Clamp) from +9
        if (level >= 9.0)
        {
            float2 metalUv = float2(normal.z * 0.5 + 0.2, normal.y * 0.5 + 0.5);
            rgb += tex2D(Shiny01Sampler, metalUv).rgb * chromeColor;
        }

        // RENDER_CHROME2 (+11/+12) and RENDER_CHROME4 (+13..+15), both Chrome02
        if (level >= 11.0)
        {
            float2 uv2;
            if (level >= 13.0)
            {
                float3 l = float3(ItemMotion.zw, 1.0);
                float d = dot(normal, l);
                uv2 = float2(d + normal.y * 0.5 + l.y * 3.0,
                             1.0 - d - (normal.z * 0.5 + wave * 3.0));
            }
            else
            {
                uv2 = float2((normal.z + normal.x) * 0.8 + wave2 * 2.0,
                             (normal.y + normal.x) * 1.0 + wave2 * 3.0);
            }
            float3 chrome2Color = chrome2Tint.w > 0.5 ? chrome2Tint.xyz : bodyLight * chrome2Tint.xyz;
            rgb += tex2D(Chrome02Sampler, uv2).rgb * chrome2Color;
        }
    }

    if (isExcellent)
    {
        float e = ItemPulse.y;
        rgb += diffuse.rgb * float3(e, e * 0.3, 1.0 - e);
    }
    else if (isAncient)
    {
        float a = ItemPulse.z;
        float d = dot(normal, LegacyLightVector);
        rgb += tex2D(Chrome02Sampler, float2(d, 1.0 - d)).rgb * ancientColor * a;
    }

    rgb += rim * 0.3;
    return float4(ApplyWorldFog(rgb, worldPos), diffuse.a * Alpha);
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
    float3 normal = SafeNormalize(input.Normal);
    float overlayMode = (float)ChromeOverlayMode;
    if (overlayMode > 0.5)
    {
        // Overlay passes are additive on top of the fogged body: fade using fp16-safe WorldFogFactors.
        float4 overlay = ShadeOverlay(normal, input.TextureCoordinate, overlayMode);
        if (FogEnabled > 0.0)
            overlay.rgb *= 1.0 - WorldFogFactors(input.WorldPosition).x;
        return overlay;
    }

    float4 diffuse = tex2D(DiffuseSampler, input.TextureCoordinate);
    clip(diffuse.a - 0.1);
    return ShadeItemCore(diffuse, input.WorldPosition, normal, (float)ItemOptions,
                         IsExcellent == true, IsAncient == true,
                         ItemChromeColor, ItemChrome2Tint, ItemAncientColor);
}

technique BasicColorDrawing
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
}