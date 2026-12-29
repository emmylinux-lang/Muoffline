using System;
using Client.Main;
using Client.Main.Graphics;
using Client.Main.Objects;

internal static class Phase3GpuTests
{
    public static void RunAll(Action<string, Action> run, Action<bool, string> assertTrue)
    {
        run("Phase 3.3-3.5 flags default safely (3.3 on, 3.4/3.5 off)", () =>
        {
            assertTrue(Constants.ENABLE_DEFERRED_ACTOR_MESH_DRAWS, "ENABLE_DEFERRED_ACTOR_MESH_DRAWS should default to true");
            assertTrue(Constants.ENABLE_TERRAIN_INDEX_UPLOAD_CACHE, "ENABLE_TERRAIN_INDEX_UPLOAD_CACHE should default to true");
            assertTrue(!Constants.ENABLE_GPU_SKINNING, "ENABLE_GPU_SKINNING must default to false (CPU fallback active on iOS/OPENGL)");
            assertTrue(!Constants.ENABLE_MAP_OBJECT_INSTANCING, "ENABLE_MAP_OBJECT_INSTANCING must default to false");
            assertTrue(!Constants.ENABLE_WALKER_CROWD_INSTANCING, "ENABLE_WALKER_CROWD_INSTANCING must default to false");
            assertTrue(!Constants.ENABLE_STATIC_MAP_SHADOW_INSTANCING, "ENABLE_STATIC_MAP_SHADOW_INSTANCING must default to false");
            assertTrue(!ModelObject.IsGpuSkinningBackendSupported, "IsGpuSkinningBackendSupported must remain false until SM5+ BonePaletteTexture shaders exist");
        });

        run("Phase 3.4/3.5 vertex declarations match exact expected byte strides", () =>
        {
            int staticStride = StaticModelInstanceData.VertexDeclaration.VertexStride;
            int crowdStride = SkinnedCrowdInstanceData.VertexDeclaration.VertexStride;
            int skinnedStride = SkinnedVertexPositionColorNormalTexture.VertexDeclaration.VertexStride;

            assertTrue(staticStride == 68, $"StaticModelInstanceData stride expected 68, got {staticStride}");
            assertTrue(crowdStride == 76, $"SkinnedCrowdInstanceData stride expected 76, got {crowdStride}");
            assertTrue(skinnedStride == 44, $"SkinnedVertexPositionColorNormalTexture stride expected 44, got {skinnedStride}");
        });
    }
}
