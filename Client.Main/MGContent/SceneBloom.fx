// SceneBloom.fx - glow, vignette, colour grade, and half-res SSAO (Graphics/SceneBloom, Graphics/ScreenSpaceAO).
// Pixel shaders only, drawn with SpriteBatch:
//   Extract            - bright parts of the scene (soft threshold);
//   ExtractQuarter     - fused 2x2-block downsample + threshold directly to quarter size;
//   Blur               - 9-tap gaussian along TexelStep (run horizontally, then vertically);
//   Combine            - scene * AO + bloom, colour grade and vignette;
//   CombineNoAo        - scene + bloom + sharpen + colour grade + vignette;
//   CombineSimple      - scene + bloom + colour grade + vignette (no sharpen, no AO);
//   Ssao               - half-res screen-space ambient occlusion from linear camera depth;
//   AoFilteredTemporal - 4x4 box filter + temporal reprojection using previous frame depth.
// - OpenGL/iOS (MojoShader): sampler + tex2D + ps_3_0
// - DirectX: Texture2D/SamplerState + ps_4_0_level_9_3 (Reach-compatible)

float Threshold;
float Knee;
float InvKneeWidth;
float2 TexelStep;
float BloomIntensity;
float3 BloomTint;
float Saturation;
float Contrast;
float3 Lift;
float Vignette;
float Sharpen;
float AoStrength;

// Ssao parameters (Graphics/ScreenSpaceAO)
float2 ProjScale;
float AoFar;
float2 AoSkyDepth;
float InvRadiusSq;
float2 AoProjRadius;
float2 RotationScale;
float AoIntensity;

// AoFilteredTemporal parameters
float4 ViewToPreviousClipX;
float4 ViewToPreviousClipY;
float4 ViewToPreviousClipW;
float HistoryWeight;

#if OPENGL
    #define BLOOM_PS ps_3_0
    sampler SceneSampler : register(s0);
    sampler BloomSampler : register(s1);
    sampler AoSampler : register(s2);
    sampler HistoryDepthSampler : register(s3);
    #define SAMPLE_SCENE(uv) tex2D(SceneSampler, uv)
    #define SAMPLE_BLOOM(uv) tex2D(BloomSampler, uv)
    #define SAMPLE_AO(uv) tex2D(AoSampler, uv)
    #define SAMPLE_HISTORY_DEPTH(uv) tex2D(HistoryDepthSampler, uv)
    #define PS_SIG(name) float4 name(float4 color : COLOR0, float2 uv : TEXCOORD0) : COLOR0
#else
    #define BLOOM_PS ps_4_0_level_9_3
    Texture2D SceneTexture : register(t0);
    SamplerState SceneSampler : register(s0);
    Texture2D BloomTexture : register(t1);
    SamplerState BloomSampler : register(s1);
    Texture2D AoTexture : register(t2);
    SamplerState AoSampler : register(s2);
    Texture2D HistoryDepthTexture : register(t3);
    SamplerState HistoryDepthSampler : register(s3);
    #define SAMPLE_SCENE(uv) SceneTexture.Sample(SceneSampler, uv)
    #define SAMPLE_BLOOM(uv) BloomTexture.Sample(BloomSampler, uv)
    #define SAMPLE_AO(uv) AoTexture.Sample(AoSampler, uv)
    #define SAMPLE_HISTORY_DEPTH(uv) HistoryDepthTexture.Sample(HistoryDepthSampler, uv)
    #define PS_SIG(name) float4 name(float4 pos : SV_POSITION, float4 color : COLOR0, float2 uv : TEXCOORD0) : SV_Target
#endif

static const float3 Luma = float3(0.299, 0.587, 0.114);

float3 ExtractHighlights(float3 c)
{
    float lum = max(c.r, max(c.g, c.b));
    float soft = clamp(lum - Threshold + Knee, 0.0, 2.0 * Knee);
    soft = soft * soft * InvKneeWidth;
    float contribution = max(soft, lum - Threshold) / max(lum, 0.0001);
    return c * contribution;
}

PS_SIG(ExtractPS)
{
    float2 d = TexelStep * 0.5;
    float3 c = (SAMPLE_SCENE(uv + float2(-d.x, -d.y)).rgb + SAMPLE_SCENE(uv + float2(d.x, -d.y)).rgb +
                SAMPLE_SCENE(uv + float2(-d.x, d.y)).rgb + SAMPLE_SCENE(uv + float2(d.x, d.y)).rgb) * 0.25;
    return float4(ExtractHighlights(c), 1.0);
}

float3 SampleHalfResolutionHighlights(float2 uv)
{
    return floor(saturate(ExtractHighlights(SAMPLE_SCENE(uv).rgb)) * 255.0 + 0.5) / 255.0;
}

PS_SIG(ExtractQuarterPS)
{
    float2 d = TexelStep;
    float3 c = (SampleHalfResolutionHighlights(uv + float2(-d.x, -d.y)) +
                SampleHalfResolutionHighlights(uv + float2( d.x, -d.y)) +
                SampleHalfResolutionHighlights(uv + float2(-d.x,  d.y)) +
                SampleHalfResolutionHighlights(uv + float2( d.x,  d.y))) * 0.25;
    return float4(ExtractHighlights(c), 1.0);
}

PS_SIG(BlurPS)
{
    float4 c = SAMPLE_SCENE(uv) * 0.2270270270;
    c += SAMPLE_SCENE(uv + TexelStep * 1.3846153846) * 0.3162162162;
    c += SAMPLE_SCENE(uv - TexelStep * 1.3846153846) * 0.3162162162;
    c += SAMPLE_SCENE(uv + TexelStep * 3.2307692308) * 0.0702702703;
    c += SAMPLE_SCENE(uv - TexelStep * 3.2307692308) * 0.0702702703;
    return c;
}

float3 Grade(float3 c)
{
    c += Lift * (1.0 - saturate(c));
    float lum = dot(c, Luma);
    c = lerp(float3(lum, lum, lum), c, Saturation);
    return (c - 0.5) * Contrast + 0.5;
}

float LensFalloff(float2 uv)
{
    float2 v = (uv - 0.5) * float2(1.25, 1.0);
    return 1.0 - Vignette * smoothstep(0.30, 0.85, dot(v, v) * 1.6);
}

float4 Combine(float2 uv, bool sharpenScene, bool useAo)
{
    float3 scene = SAMPLE_SCENE(uv).rgb;
    if (sharpenScene)
    {
        float3 n = (SAMPLE_SCENE(uv + float2(TexelStep.x, 0.0)).rgb + SAMPLE_SCENE(uv - float2(TexelStep.x, 0.0)).rgb +
                    SAMPLE_SCENE(uv + float2(0.0, TexelStep.y)).rgb + SAMPLE_SCENE(uv - float2(0.0, TexelStep.y)).rgb) * 0.25;
        float3 lo = min(scene, n);
        float3 hi = max(scene, n);
        scene = clamp(scene + (scene - n) * Sharpen, lo * 0.85, hi * 1.15);
    }
    if (useAo)
        scene *= lerp(1.0, SAMPLE_AO(uv).r, AoStrength);

    float3 bloom = SAMPLE_BLOOM(uv).rgb * BloomTint * BloomIntensity;
    float3 c = scene + bloom * (1.0 - saturate(scene) * 0.58);
    return float4(saturate(Grade(c) * LensFalloff(uv)), 1.0);
}

PS_SIG(CombinePS)          { return Combine(uv, true, true); }
PS_SIG(CombineNoAoPS)      { return Combine(uv, true, false); }
PS_SIG(CombineNoSharpenPS) { return Combine(uv, false, true); }
PS_SIG(CombineSimplePS)    { return Combine(uv, false, false); }

float SkyDepth()
{
#if OPENGL
    return AoSkyDepth.y;
#else
    return AoSkyDepth.x;
#endif
}

float3 ViewPosition(float2 uv, float depth)
{
    float z = depth * AoFar;
    float2 ndc = float2(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0);
    return float3(ndc * ProjScale * z, -z);
}

float3 ViewPositionAt(float2 uv)
{
    return ViewPosition(uv, SAMPLE_SCENE(uv).r);
}

static const float2 AoKernel[8] =
{
    float2( 0.35,  0.00), float2(-0.25,  0.55), float2(-0.60, -0.30), float2( 0.55, -0.60),
    float2( 0.90,  0.25), float2(-0.10, -0.95), float2(-0.85,  0.50), float2( 0.30,  0.85)
};

PS_SIG(AoFilteredTemporalPS)
{
    float2 low = uv - TexelStep * 1.5;
    float2 high = uv + TexelStep * 0.5;
    float current = (SAMPLE_SCENE(low).r + SAMPLE_SCENE(float2(high.x, low.y)).r +
                     SAMPLE_SCENE(float2(low.x, high.y)).r + SAMPLE_SCENE(high).r) * 0.25;
    if (HistoryWeight <= 0.0)
        return float4(current, current, current, 1.0);

    float d = SAMPLE_AO(uv).r;
    if (d >= SkyDepth())
        return float4(current, current, current, 1.0);

    float4 viewPos = float4(ViewPosition(uv, d), 1.0);
    float prevW = dot(viewPos, ViewToPreviousClipW);
    if (prevW <= 0.001)
        return float4(current, current, current, 1.0);

    float2 prevClipXY = float2(dot(viewPos, ViewToPreviousClipX), dot(viewPos, ViewToPreviousClipY));
    float2 prevUv = prevClipXY / prevW * float2(0.5, -0.5) + 0.5;
    if (prevUv.x < 0.0 || prevUv.x > 1.0 || prevUv.y < 0.0 || prevUv.y > 1.0)
        return float4(current, current, current, 1.0);

    float prevDist = SAMPLE_HISTORY_DEPTH(prevUv).r * AoFar;
    float agree = saturate(1.0 - abs(prevDist - prevW) / (prevW * 0.03 + 4.0));
    float history = SAMPLE_BLOOM(prevUv).r;
    float ao = lerp(current, history, HistoryWeight * agree);
    return float4(ao, ao, ao, 1.0);
}

PS_SIG(SsaoPS)
{
    float d = SAMPLE_SCENE(uv).r;
    if (d >= SkyDepth())
        return float4(1.0, 1.0, 1.0, 1.0);

    float3 p = ViewPosition(uv, d);
    float3 pr = ViewPositionAt(uv + float2(TexelStep.x, 0.0));
    float3 pl = ViewPositionAt(uv - float2(TexelStep.x, 0.0));
    float3 pd = ViewPositionAt(uv + float2(0.0, TexelStep.y));
    float3 pu = ViewPositionAt(uv - float2(0.0, TexelStep.y));
    float3 dx = abs(pr.z - p.z) < abs(p.z - pl.z) ? pr - p : p - pl;
    float3 dy = abs(pd.z - p.z) < abs(p.z - pu.z) ? pd - p : p - pu;
    float3 n = normalize(cross(dx, dy));
    if (dot(n, -p) < 0.0)
        n = -n;

    float dist = -p.z;
    float2 radiusUv = AoProjRadius / max(dist, 0.001);
    float4 packedRotation = SAMPLE_BLOOM(uv * RotationScale);
    float2 rotation = packedRotation.xz + packedRotation.yw * (1.0 / 255.0);
    float s = rotation.x;
    float c = rotation.y;

    float occlusion = 0.0;
    [unroll] for (int i = 0; i < 8; i++)
    {
        float2 k = AoKernel[i];
        k = float2(k.x * c - k.y * s, k.x * s + k.y * c);
        float3 v = ViewPositionAt(uv + k * radiusUv) - p;
        float len2 = dot(v, v);
        float cosine = dot(v, n) * rsqrt(len2 + 1.0);
        occlusion += saturate(cosine - 0.1) * saturate(1.0 - len2 * InvRadiusSq);
    }

    float ao = saturate(1.0 - AoIntensity * occlusion * 0.125);
    return float4(ao, ao, ao, 1.0);
}

technique Extract { pass P0 { PixelShader = compile BLOOM_PS ExtractPS(); } }
technique ExtractQuarter { pass P0 { PixelShader = compile BLOOM_PS ExtractQuarterPS(); } }
technique Blur { pass P0 { PixelShader = compile BLOOM_PS BlurPS(); } }
technique Combine { pass P0 { PixelShader = compile BLOOM_PS CombinePS(); } }
technique CombineNoAo { pass P0 { PixelShader = compile BLOOM_PS CombineNoAoPS(); } }
technique CombineNoSharpen { pass P0 { PixelShader = compile BLOOM_PS CombineNoSharpenPS(); } }
technique CombineSimple { pass P0 { PixelShader = compile BLOOM_PS CombineSimplePS(); } }
technique Ssao { pass P0 { PixelShader = compile BLOOM_PS SsaoPS(); } }
technique AoFilteredTemporal { pass P0 { PixelShader = compile BLOOM_PS AoFilteredTemporalPS(); } }
