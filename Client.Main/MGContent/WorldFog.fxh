// WorldFog.fxh - Shared linear distance fog and ground-hugging height fog uniforms/helpers.
// Uses plain HLSL defaults and branches for OpenGL ES / MojoShader (ps_3_0) and DirectX compatibility.

float FogEnabled = 0.0;
float3 FogColor = float3(0.0, 0.0, 0.0);
float FogStart = 2600.0;
float FogEnd = 3400.0;
float3 FogCameraPosition = float3(0.0, 0.0, 0.0);

float HeightFogDensity = 0.0;
float3 HeightFogColor = float3(0.5, 0.5, 0.5);
float HeightFogBase = 0.0;
float HeightFogFalloff = 0.008;
float HeightFogStart = 450.0;
float HeightFogRange = 2600.0;

float2 WorldFogFactors(float3 worldPos)
{
    float2 fog = float2(0.0, 0.0);
    if (FogEnabled > 0.0 || HeightFogDensity > 0.0)
    {
        // Scale to kilounits before length() so dot(delta, delta) never overflows fp16
        // (mediump float max = 65504) in OpenGL ES pixel shaders on iOS when pixels are
        // more than ~256 world units from the camera.
        float3 deltaK = worldPos * 0.001 - FogCameraPosition * 0.001;
        float distK = length(deltaK);
        float fogStartK = FogStart * 0.001;
        float fogEndK = FogEnd * 0.001;
        fog.x = saturate((distK - fogStartK) / max(fogEndK - fogStartK, 0.001)) * FogEnabled;
        if (HeightFogDensity > 0.0)
        {
            float above = max(worldPos.z - HeightFogBase, 0.0);
            float heightStartK = HeightFogStart * 0.001;
            float heightRangeK = HeightFogRange * 0.001;
            fog.y = saturate(HeightFogDensity * exp2(-above * HeightFogFalloff) *
                             saturate((distK - heightStartK) / max(heightRangeK, 0.001)));
        }
    }
    return fog;
}

float3 ApplyWorldFog(float3 color, float3 worldPos)
{
    float2 fog = WorldFogFactors(worldPos);
    return lerp(lerp(color, FogColor, fog.x), HeightFogColor, fog.y);
}
