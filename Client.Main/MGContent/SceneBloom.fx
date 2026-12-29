// SceneBloom.fx - glow, vignette and colour grade for a world rendered into its own target (Graphics/SceneBloom).
// Pixel shaders only, drawn with SpriteBatch:
//   Extract        - bright parts of the scene (soft threshold), written into a half/quarter size target;
//   ExtractQuarter - fused 2x2-block downsample + threshold directly to quarter size;
//   Blur           - 9-tap gaussian along TexelStep (run horizontally, then vertically);
//   Combine        - scene + bloom, colour grade and vignette (no AO in Phase A).
// - OpenGL/iOS (MojoShader): sampler + tex2D + ps_3_0
// - DirectX: Texture2D/SamplerState + ps_4_0_level_9_3 (Reach-compatible)

float Threshold;      // luminance where glow starts
float Knee;
float InvKneeWidth;   // softness of the threshold
float2 TexelStep;     // blur direction * texel size of the source
float BloomIntensity;
float3 BloomTint;     // colour of the glow (multiplies the bloom)
float Saturation;     // 1 = unchanged
float Contrast;       // 1 = unchanged
float3 Lift;          // added to the shadows (colour of the darkest parts)
float Vignette;       // 0 = off, 1 = strong darkening of the corners
float Sharpen;        // 0 = off; unsharp mask against the 4 direct neighbours (TexelStep = 1 / scene size)

#if OPENGL
    #define BLOOM_PS ps_3_0
    sampler SceneSampler : register(s0);
    sampler BloomSampler : register(s1);
    #define SAMPLE_SCENE(uv) tex2D(SceneSampler, uv)
    #define SAMPLE_BLOOM(uv) tex2D(BloomSampler, uv)
    #define PS_SIG(name) float4 name(float4 color : COLOR0, float2 uv : TEXCOORD0) : COLOR0
#else
    #define BLOOM_PS ps_4_0_level_9_3
    Texture2D SceneTexture : register(t0);
    SamplerState SceneSampler : register(s0);
    Texture2D BloomTexture : register(t1);
    SamplerState BloomSampler : register(s1);
    #define SAMPLE_SCENE(uv) SceneTexture.Sample(SceneSampler, uv)
    #define SAMPLE_BLOOM(uv) BloomTexture.Sample(BloomSampler, uv)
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
    // 4 taps: the target is smaller than the source, averaging avoids sparkling single pixels.
    float2 d = TexelStep * 0.5;
    float3 c = (SAMPLE_SCENE(uv + float2(-d.x, -d.y)).rgb + SAMPLE_SCENE(uv + float2(d.x, -d.y)).rgb +
                SAMPLE_SCENE(uv + float2(-d.x, d.y)).rgb + SAMPLE_SCENE(uv + float2(d.x, d.y)).rgb) * 0.25;
    return float4(ExtractHighlights(c), 1.0);
}

float3 SampleHalfResolutionHighlights(float2 uv)
{
    // A bilinear tap at the center of a 2x2 block reproduces the half-resolution average.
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

float4 Combine(float2 uv, bool sharpenScene)
{
    float3 scene = SAMPLE_SCENE(uv).rgb;
    if (sharpenScene)
    {
        float3 n = (SAMPLE_SCENE(uv + float2(TexelStep.x, 0.0)).rgb + SAMPLE_SCENE(uv - float2(TexelStep.x, 0.0)).rgb +
                    SAMPLE_SCENE(uv + float2(0.0, TexelStep.y)).rgb + SAMPLE_SCENE(uv - float2(0.0, TexelStep.y)).rgb) * 0.25;
        // Clamp to the neighbourhood so edges get crisper without bright halos.
        float3 lo = min(scene, n);
        float3 hi = max(scene, n);
        scene = clamp(scene + (scene - n) * Sharpen, lo * 0.85, hi * 1.15);
    }

    float3 bloom = SAMPLE_BLOOM(uv).rgb * BloomTint * BloomIntensity;
    // Screen-like add: strong glow does not burn to flat white.
    float3 c = scene + bloom * (1.0 - saturate(scene) * 0.45);

    return float4(saturate(Grade(c) * LensFalloff(uv)), 1.0);
}

PS_SIG(CombineNoAoPS)   { return Combine(uv, true); }
PS_SIG(CombineSimplePS) { return Combine(uv, false); }

technique Extract { pass P0 { PixelShader = compile BLOOM_PS ExtractPS(); } }
technique ExtractQuarter { pass P0 { PixelShader = compile BLOOM_PS ExtractQuarterPS(); } }
technique Blur { pass P0 { PixelShader = compile BLOOM_PS BlurPS(); } }
technique CombineNoAo { pass P0 { PixelShader = compile BLOOM_PS CombineNoAoPS(); } }
technique CombineSimple { pass P0 { PixelShader = compile BLOOM_PS CombineSimplePS(); } }
