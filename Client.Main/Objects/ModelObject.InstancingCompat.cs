using System;
using System.Collections.Generic;
using Client.Main.Graphics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Objects
{
    public abstract partial class ModelObject
    {
        // GPU skinning / instancing shaders in muonline are #if !OPENGL (DX11/DX12/Vulkan only).
        // iOS uses OpenGL ES with prebuilt MGFX v10 shaders without instancing/skinning techniques,
        // so all 5 instancing partial files stay compiled and cleanly fall back to the CPU renderer.
        private static bool SupportsGpuDynamicSkinning => false;

        internal static bool AmbientOcclusionDepthPass { get; set; }
        public static int LastFrameGpuSkinnedMeshesDrawn { get; private set; }
        public static int LastFrameGpuSkinnedBatchDrawCalls { get; private set; }
        public static int LastFrameGpuSkinnedBatchedMeshes { get; private set; }
        public static int LastFrameSharedAnimationPaletteHits { get; private set; }
        public static int LastFrameSharedAnimationPaletteMisses { get; private set; }
        public static int LastFrameModelFallbackDrawCalls { get; private set; }
        internal static int DiagBlobShadowDraws;
        internal static int DiagDynamicLightingPrepares;
        internal static long DiagDynamicLightingPrepareTicks;
        internal static int DiagProjectedShadowDraws;
        internal string DescribeDrawStateForDiagnostics() => DescribeMeshesForDiagnostics();

        private readonly struct MeshStateKeyCompat : IEquatable<MeshStateKeyCompat>
        {
            public readonly BlendState BlendState;
            public readonly RasterizerState RasterizerState;
            public readonly MeshShaderKind ShaderKind;
            public MeshStateKeyCompat(BlendState blendState, RasterizerState rasterizerState, MeshShaderKind shaderKind = default)
            {
                BlendState = blendState;
                RasterizerState = rasterizerState;
                ShaderKind = shaderKind;
            }
            public bool Equals(MeshStateKeyCompat other) =>
                ReferenceEquals(BlendState, other.BlendState) &&
                ReferenceEquals(RasterizerState, other.RasterizerState) &&
                ShaderKind == other.ShaderKind;
            public override bool Equals(object obj) => obj is MeshStateKeyCompat other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(BlendState, RasterizerState, ShaderKind);
        }

        private MeshRuntimeState[] _meshes;
        private readonly Dictionary<MeshStateKeyCompat, List<int>> _opaqueMeshPlan = new();
        private readonly Dictionary<MeshStateKeyCompat, List<int>> _transparentMeshPlan = new();
        private uint _meshRenderPlanVersion = 1;
        private uint _meshRenderPlanRevision;
        private uint _bufferShaderConfig;
        private static uint CurrentShaderConfig => 0;
        private static int[] _staticMapInstancedMeshFrameTags = Array.Empty<int>();
        private static readonly object _staticMapInstancingFrameLock = new();

        private bool _animationSampleValid;
        private int _animationSampleActionIndex;
        private int _animationSampleFrame0;
        private int _animationSampleFrame1;
        private int _animationSampleInterpolationBucket;
        internal uint TransformVersion { get; private set; }

        private void EnsureMeshRenderPlans() { }
        private Dictionary<MeshStateKeyCompat, List<int>> GetMeshRenderPlan(bool isAfterDraw)
            => isAfterDraw ? _transparentMeshPlan : _opaqueMeshPlan;

        private bool CanUseGpuSkinGeometry() => false;
        private bool CanUseGpuSkinningForMesh(int meshIndex) => false;
        private bool TryGetMeshGpuSkinBuffers(int meshIndex, out VertexBuffer vb, out IndexBuffer ib, out int boneCount)
        {
            vb = null;
            ib = null;
            boneCount = 0;
            return false;
        }

        private bool TryUploadGpuSkinBoneMatrices(Effect effect, int boneCount) => false;
        private (Matrix[] Bones, uint Version) GetGpuSkinPose() => (BoneTransform, _meshRenderPlanVersion);
        private Matrix[] GetEffectiveBoneTransforms() => BoneTransform;
        private uint GetEffectiveBonePoseVersion() => _meshRenderPlanVersion;
        private static void RegisterGpuSkinnedMeshDraw(int count = 1) => LastFrameGpuSkinnedMeshesDrawn += count;
        private static void RegisterGpuSkinnedBatchDraw(int count = 1) { }
        private static void ApplyQualityModelSampler(GraphicsDevice gd, int slot = 0)
        {
            if (gd != null)
                gd.SamplerStates[slot] = SamplerState.LinearClamp;
        }
        private void ApplyItemMaterialUpgradeBindings(Effect effect, bool forComposite = false) { }
        private void ApplyItemMaterialUpgradeBindings(ModelEffectBindings bindings) { }
        private void PrepareDynamicLightingEffect(Effect effect, bool useGpuSkinning, int requiredBoneCount = 0) { }
        private void QueueDeferredComposite() { }
        private void QueueDeferredComposite(object composite) { }
        private bool CanDeferActorDraw() => false;
        private bool OccludesForAmbientOcclusion() => !Hidden && RenderShadow;
        private bool UsesMutableMeshData => false;
        private bool RequiresPerFrameWorldUpdate => false;
        private static float GetAdditiveAlphaCutoff(BlendState blendState) => 0f;
        private Vector3 EvaluateCombinedTerrainLight() => Light;
        private Vector3 EvaluateCombinedTerrainLight(float x, float y) => Light;
        private static void SetMeshBlendState(GraphicsDevice gd, BlendState state)
        {
            if (gd != null && state != null)
                gd.BlendState = state;
        }
        private static void SetMeshRasterizerState(GraphicsDevice gd, RasterizerState state)
        {
            if (gd != null && state != null)
                gd.RasterizerState = state;
        }
        internal string DescribeMeshesForDiagnostics() => Model?.Name ?? GetType().Name;
        public static void RefreshModelTextures() { }
        public static void RefreshModelTextures(WorldObject obj) { }
    }
}
