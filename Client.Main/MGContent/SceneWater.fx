// SceneWater.fx - Animated water effects for SelectWorld (waterfall sheets & caustic pool surface).
// Uses self-contained procedural hash noise so no extra 512x512 lattice texture is required.
// - OpenGL/iOS (MojoShader): vs/ps_3_0
// - DirectX: vs/ps_4_0_level_9_3 (Reach-compatible)

float4x4 WorldViewProjection;
float Time;
float Intensity = 0.75;
float3 Tint = float3(0.8, 0.92, 1.08);
float3 FoamColor = float3(0.55, 0.75, 0.85);
float ScrollA = 0.55;
float ScrollB = 0.85;
float4 PoolPhases[4];

texture WaterTexture;
sampler2D WaterSampler = sampler_state
{
    Texture = <WaterTexture>;
    AddressU = Wrap;
    AddressV = Wrap;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
};

#if OPENGL
    #define WATER_VS vs_3_0
    #define WATER_PS ps_3_0
    #define POSITION_OUT POSITION0
    #define TARGET_OUT COLOR0
#else
    #define WATER_VS vs_4_0_level_9_3
    #define WATER_PS ps_4_0_level_9_3
    #define POSITION_OUT SV_POSITION
    #define TARGET_OUT SV_Target
#endif

struct VS_IN
{
    float4 Position : POSITION0;
    float4 Color    : COLOR0;
    float2 Tex      : TEXCOORD0;
};

struct VS_OUT
{
    float4 Position : POSITION_OUT;
    float4 Color    : COLOR0;
    float2 Tex      : TEXCOORD0;
    float2 World    : TEXCOORD1;
};

VS_OUT WaterVS(VS_IN vin)
{
    VS_OUT o;
    o.Position = mul(vin.Position, WorldViewProjection);
    o.Color = vin.Color;
    o.Tex = vin.Tex;
    o.World = vin.Position.xy;
    return o;
}

float Hash21(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453123);
}

float4 WaterfallPS(VS_OUT pin) : TARGET_OUT
{
    float2 uv = pin.Tex;
    float progress = pin.Color.g;
    float t = Time;

    float wobble = sin(uv.y * 17.0 + t * 3.1) * 0.010 + sin(uv.y * 6.0 - t * 1.7 + uv.x * 5.0) * 0.008;
    float3 a = tex2D(WaterSampler, float2(uv.x + wobble, uv.y - t * ScrollA)).rgb;
    float3 b = tex2D(WaterSampler, float2(uv.x * 1.3 - wobble * 0.7 + 0.31, uv.y * 0.8 - t * ScrollB)).rgb;
    float3 c = a * 0.55 + b * 0.45;

    float lum = dot(c, float3(0.3, 0.5, 0.2));
    c += pow(saturate(lum * 1.5), 3.0) * float3(0.75, 0.95, 1.0) * 0.35;

    float churn = tex2D(WaterSampler, float2(uv.x * 2.1 + 0.17, uv.y * 2.7 - t * ScrollA * 1.8)).g;
    float lip = saturate(1.0 - progress * 7.0);
    c += FoamColor * lip * (0.2 + churn * 0.5);

    float bottom = saturate((1.0 - progress) * 3.5);
    float fade = pin.Color.a * bottom;
    return float4(c * Tint * Intensity * fade, 1.0);
}

float Caustic(float2 p, bool secondWave)
{
    float2 s, c0;
    sincos(p, s, c0);
    float c = 1.0;
    [unroll] for (int n = 0; n < 4; n++)
    {
        float2 phase = secondWave ? PoolPhases[n].zw : PoolPhases[n].xy;
        float common = dot(c0, phase.yx);
        float delta = dot(s, phase);
        float2 i = p + common + float2(delta, -delta);
        sincos(i, s, c0);
        float2 wave = float2(s.x * phase.y + c0.x * phase.x, c0.y * phase.y - s.y * phase.x);
        float2 v = (p * 0.005) / (wave + 0.0001);
        c += rsqrt(dot(v, v) + 0.0001);
    }
    c *= 0.25;
    c = 1.17 - pow(abs(c), 1.4);
    return pow(abs(c), 8.0);
}

float4 PoolPS(VS_OUT pin) : TARGET_OUT
{
    float2 p = pin.World * 0.0042;
    float web = Caustic(p * 6.2831, false);
    float web2 = Caustic(p * 3.7 + float2(1.7, 4.3), true);
    float light = saturate(web * 0.9 + web2 * 0.5);

    float2 cell = floor(pin.World * 0.03);
    float h = Hash21(cell);
    float phase = frac(Time * (0.15 + h * 0.25) + h * 7.0);
    float2 local = frac(pin.World * 0.03) - 0.5;
    float spark = smoothstep(0.09, 0.0, length(local)) * smoothstep(0.93, 1.0, phase) * step(0.82, h);

    float3 c = Tint * light + FoamColor * spark * 2.5;
    return float4(c * Intensity * pin.Color.a, 1.0);
}

technique Waterfall
{
    pass P0
    {
        VertexShader = compile WATER_VS WaterVS();
        PixelShader  = compile WATER_PS WaterfallPS();
    }
}

technique Pool
{
    pass P0
    {
        VertexShader = compile WATER_VS WaterVS();
        PixelShader  = compile WATER_PS PoolPS();
    }
}
