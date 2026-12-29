using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Client.Main.Controllers;
using Client.Main.Graphics;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Objects
{
    /// <summary>
    /// Groups actor (player / NPC / monster + attached equipment/wings) mesh draws by shader and texture
    /// within a world pass to reduce expensive effect and state switches on mobile/integrated GPUs.
    /// Zero shader changes required — works on DX, DesktopGL, Linux, and iOS Metal/GLES.
    /// Controlled by <see cref="Constants.ENABLE_DEFERRED_ACTOR_MESH_DRAWS"/>.
    /// </summary>
    public abstract partial class ModelObject
    {
        internal enum MeshShaderKind : byte
        {
            AlphaTest = 0,
            DynamicLighting = 1,
            MonsterMaterial = 2,
            ItemMaterial = 3
        }

        private readonly struct DeferredMeshDraw
        {
            public DeferredMeshDraw(
                ModelObject owner,
                int mesh,
                MeshShaderKind shaderKind,
                BlendState blendState,
                bool twoSided,
                int invocationId,
                long sortKey)
            {
                Owner = owner;
                Mesh = mesh;
                ShaderKind = shaderKind;
                BlendState = blendState;
                TwoSided = twoSided;
                InvocationId = invocationId;
                SortKey = sortKey;
            }

            public ModelObject Owner { get; }
            public int Mesh { get; }
            public MeshShaderKind ShaderKind { get; }
            public BlendState BlendState { get; }
            public bool TwoSided { get; }
            public int InvocationId { get; }
            public long SortKey { get; }
        }

        private static bool s_deferActorMeshDraws;
        private static bool s_deferActorAfterMeshDraws;
        private static bool s_flushingDeferredMeshDraws;
        private static readonly List<DeferredMeshDraw> s_deferredOpaqueMeshDraws = new(512);
        private static readonly List<DeferredMeshDraw> s_deferredAdditiveMeshDraws = new(256);
        private static readonly Comparison<DeferredMeshDraw> s_deferredMeshOrder =
            static (a, b) => a.SortKey.CompareTo(b.SortKey);

        private static int s_deferredOpaqueMeshesThisFrame;
        private static int s_deferredAdditiveMeshesThisFrame;
        private static int s_deferredShaderSwitchesThisFrame;

        public static int LastFrameDeferredOpaqueMeshes { get; private set; }
        public static int LastFrameDeferredAdditiveMeshes { get; private set; }
        public static int LastFrameDeferredShaderSwitches { get; private set; }

        internal static void ResetDeferredMeshFrameMetrics()
        {
            LastFrameDeferredOpaqueMeshes = s_deferredOpaqueMeshesThisFrame;
            LastFrameDeferredAdditiveMeshes = s_deferredAdditiveMeshesThisFrame;
            LastFrameDeferredShaderSwitches = s_deferredShaderSwitchesThisFrame;
            s_deferredOpaqueMeshesThisFrame = 0;
            s_deferredAdditiveMeshesThisFrame = 0;
            s_deferredShaderSwitchesThisFrame = 0;
            s_lastDynamicLightingOwner = null;
            s_lastDynamicLightingInvocationId = -1;
        }

        internal static void BeginDeferredActorMeshDraws()
        {
            s_deferredOpaqueMeshDraws.Clear();
            s_deferActorMeshDraws = Constants.ENABLE_DEFERRED_ACTOR_MESH_DRAWS;
        }

        internal static void EndDeferredActorMeshDraws(GraphicsDevice graphicsDevice)
        {
            try
            {
                FlushDeferredActorMeshDraws(graphicsDevice);
            }
            finally
            {
                s_deferActorMeshDraws = false;
                s_deferredOpaqueMeshDraws.Clear();
                s_lastDynamicLightingOwner = null;
                s_lastDynamicLightingInvocationId = -1;
            }
        }

        internal static void BeginDeferredActorAfterMeshDraws()
        {
            s_deferredAdditiveMeshDraws.Clear();
            s_deferActorAfterMeshDraws = Constants.ENABLE_DEFERRED_ACTOR_MESH_DRAWS;
        }

        internal static void EndDeferredActorAfterMeshDraws(GraphicsDevice graphicsDevice)
        {
            try
            {
                FlushDeferredActorAfterMeshDraws(graphicsDevice);
            }
            finally
            {
                s_deferActorAfterMeshDraws = false;
                s_deferredAdditiveMeshDraws.Clear();
                s_lastDynamicLightingOwner = null;
                s_lastDynamicLightingInvocationId = -1;
            }
        }

        internal static void FlushDeferredActorMeshDraws(GraphicsDevice graphicsDevice)
        {
            if (s_flushingDeferredMeshDraws || s_deferredOpaqueMeshDraws.Count == 0 || graphicsDevice == null)
                return;

            s_flushingDeferredMeshDraws = true;
            var prevDepth = graphicsDevice.DepthStencilState;
            var prevBlend = graphicsDevice.BlendState;
            var prevRaster = graphicsDevice.RasterizerState;
            try
            {
                s_deferredOpaqueMeshesThisFrame += s_deferredOpaqueMeshDraws.Count;
                s_deferredOpaqueMeshDraws.Sort(s_deferredMeshOrder);
                graphicsDevice.DepthStencilState = DepthStencilState.Default;
                DrawDeferredMeshList(graphicsDevice, s_deferredOpaqueMeshDraws, isAfterAdditive: false);
            }
            finally
            {
                s_deferredOpaqueMeshDraws.Clear();
                graphicsDevice.DepthStencilState = prevDepth;
                graphicsDevice.BlendState = prevBlend;
                graphicsDevice.RasterizerState = prevRaster;
                s_flushingDeferredMeshDraws = false;
            }
        }

        internal static void FlushDeferredActorAfterMeshDraws(GraphicsDevice graphicsDevice)
        {
            if (s_flushingDeferredMeshDraws || s_deferredAdditiveMeshDraws.Count == 0 || graphicsDevice == null)
                return;

            s_flushingDeferredMeshDraws = true;
            var prevDepth = graphicsDevice.DepthStencilState;
            var prevBlend = graphicsDevice.BlendState;
            var prevRaster = graphicsDevice.RasterizerState;
            try
            {
                s_deferredAdditiveMeshesThisFrame += s_deferredAdditiveMeshDraws.Count;
                s_deferredAdditiveMeshDraws.Sort(s_deferredMeshOrder);
                graphicsDevice.DepthStencilState = GraphicsManager.ReadOnlyDepth;
                DrawDeferredMeshList(graphicsDevice, s_deferredAdditiveMeshDraws, isAfterAdditive: true);
            }
            finally
            {
                s_deferredAdditiveMeshDraws.Clear();
                graphicsDevice.DepthStencilState = prevDepth;
                graphicsDevice.BlendState = prevBlend;
                graphicsDevice.RasterizerState = prevRaster;
                s_flushingDeferredMeshDraws = false;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsCommutativeAdditiveBlend(BlendState blend) =>
            blend != null &&
            blend.ColorBlendFunction == BlendFunction.Add &&
            blend.ColorDestinationBlend == Blend.One &&
            blend.AlphaBlendFunction == BlendFunction.Add &&
            blend.AlphaDestinationBlend == Blend.One;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static long BuildDeferredSortKey(
            MeshShaderKind shaderKind,
            Texture2D texture,
            BlendState blendState,
            bool twoSided,
            int insertionIndex)
        {
            long key = ((long)shaderKind & 0xFFL) << 56;
            key |= ((long)RuntimeHelpers.GetHashCode(texture) & 0xFFFFL) << 40;
            long stateBits = (twoSided ? 1L : 0L) | (ReferenceEquals(blendState, BlendState.Opaque) ? 0L : 2L);
            key |= stateBits << 32;
            key |= (uint)insertionIndex;
            return key;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private MeshShaderKind ClassifyShaderKind(in ShaderSelection sel)
        {
            if (sel.UseItemMaterial)
                return MeshShaderKind.ItemMaterial;
            if (sel.UseMonsterMaterial)
                return MeshShaderKind.MonsterMaterial;
            if (sel.UseDynamicLighting)
                return MeshShaderKind.DynamicLighting;
            return MeshShaderKind.AlphaTest;
        }

        private bool TryQueueDeferredMesh(
            int mesh,
            Texture2D texture,
            BlendState blendState,
            bool twoSided,
            bool isAfterPass)
        {
            if (texture == null)
                return false;

            var sel = DetermineShaderForMesh(mesh);
            var kind = ClassifyShaderKind(sel);

            if (isAfterPass)
            {
                if (!s_deferActorAfterMeshDraws || !IsCommutativeAdditiveBlend(blendState))
                    return false;

                // Keep non-dynamic-light after-pass blending strictly on the immediate path unless
                // dynamic lighting shader is active or AlphaTest matches exact additive draw semantics.
                if (kind == MeshShaderKind.AlphaTest && !Constants.ENABLE_DYNAMIC_LIGHTING_SHADER)
                    return false;

                int idx = s_deferredAdditiveMeshDraws.Count;
                long sortKey = BuildDeferredSortKey(kind, texture, blendState, twoSided, idx);
                s_deferredAdditiveMeshDraws.Add(new DeferredMeshDraw(
                    this, mesh, kind, blendState, twoSided, _drawModelInvocationId, sortKey));
                return true;
            }
            else
            {
                if (!s_deferActorMeshDraws)
                    return false;

                // Only defer opaque depth-tested draws; transparent/non-opaque stays immediate for order fidelity.
                if (!Constants.ENABLE_DYNAMIC_LIGHTING_SHADER &&
                    blendState != null &&
                    !ReferenceEquals(blendState, BlendState.Opaque) &&
                    !ReferenceEquals(blendState, BlendState.AlphaBlend))
                    return false;

                int idx = s_deferredOpaqueMeshDraws.Count;
                long sortKey = BuildDeferredSortKey(kind, texture, blendState, twoSided, idx);
                s_deferredOpaqueMeshDraws.Add(new DeferredMeshDraw(
                    this, mesh, kind, blendState, twoSided, _drawModelInvocationId, sortKey));
                return true;
            }
        }

        private static void DrawDeferredMeshList(GraphicsDevice gd, List<DeferredMeshDraw> draws, bool isAfterAdditive)
        {
            var alphaEffect = GraphicsManager.Instance.AlphaTestEffect3D;
            float prevAlpha = alphaEffect?.Alpha ?? 1f;
            if (alphaEffect != null)
            {
                alphaEffect.View = Camera.Instance.View;
                alphaEffect.Projection = Camera.Instance.Projection;
            }

            int lastShader = -1;
            BlendState lastBlend = null;
            RasterizerState lastRaster = null;
            Texture2D lastAlphaTex = null;
            ModelObject lastAlphaOwner = null;

            try
            {
                for (int i = 0; i < draws.Count; i++)
                {
                    var draw = draws[i];
                    var owner = draw.Owner;
                    if (owner == null || owner.Status == GameControlStatus.Disposed || !owner.Visible || owner.Hidden)
                        continue;

                    int shaderId = (int)draw.ShaderKind;
                    if (shaderId != lastShader)
                    {
                        s_deferredShaderSwitchesThisFrame++;
                        lastShader = shaderId;
                        // Force rebind when returning to AlphaTestEffect3D after another shader ran.
                        lastAlphaTex = null;
                        lastAlphaOwner = null;
                        lastBlend = null;
                        lastRaster = null;
                    }

                    if (draw.ShaderKind == MeshShaderKind.AlphaTest && alphaEffect != null)
                    {
                        if (owner._boneVertexBuffers == null || owner._boneIndexBuffers == null || owner._boneTextures == null)
                            continue;
                        if ((uint)draw.Mesh >= (uint)owner._boneVertexBuffers.Length ||
                            (uint)draw.Mesh >= (uint)owner._boneIndexBuffers.Length ||
                            (uint)draw.Mesh >= (uint)owner._boneTextures.Length)
                            continue;

                        var vb = owner._boneVertexBuffers[draw.Mesh];
                        var ib = owner._boneIndexBuffers[draw.Mesh];
                        var tex = owner._boneTextures[draw.Mesh];
                        if (vb == null || vb.IsDisposed || ib == null || ib.IsDisposed || tex == null || tex.IsDisposed ||
                            owner.IsHiddenMesh(draw.Mesh))
                            continue;

                        var blend = draw.BlendState ?? BlendState.Opaque;
                        if (!ReferenceEquals(lastBlend, blend))
                        {
                            gd.BlendState = blend;
                            lastBlend = blend;
                        }

                        float depthBias = owner.GetDepthBias();
                        RasterizerState targetRaster;
                        if (depthBias != 0f)
                        {
                            var cm = draw.TwoSided ? CullMode.None : CullMode.CullClockwiseFace;
                            targetRaster = GraphicsManager.GetCachedRasterizerState(depthBias, cm);
                        }
                        else
                        {
                            targetRaster = draw.TwoSided ? _cullNone : _cullClockwise;
                        }
                        if (!ReferenceEquals(lastRaster, targetRaster))
                        {
                            gd.RasterizerState = targetRaster;
                            lastRaster = targetRaster;
                        }

                        if (isAfterAdditive)
                            gd.DepthStencilState = GraphicsManager.ReadOnlyDepth;

                        if (!ReferenceEquals(lastAlphaOwner, owner))
                        {
                            alphaEffect.World = owner.WorldPosition;
                            alphaEffect.Alpha = owner.TotalAlpha;
                            lastAlphaOwner = owner;
                        }

                        if (!ReferenceEquals(lastAlphaTex, tex))
                        {
                            alphaEffect.Texture = tex;
                            lastAlphaTex = tex;
                        }

                        var passes = alphaEffect.CurrentTechnique.Passes;
                        for (int p = 0; p < passes.Count; p++)
                            passes[p].Apply();

                        gd.SetVertexBuffer(vb);
                        gd.Indices = ib;
                        int primitiveCount = ib.IndexCount / 3;
                        if (primitiveCount > 0)
                            gd.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, primitiveCount);
                    }
                    else
                    {
                        // Preserve exact per-mesh shader logic while benefiting from shader/texture sort grouping.
                        owner._drawModelInvocationId = draw.InvocationId;
                        owner.DrawMesh(draw.Mesh);
                        lastBlend = null;
                        lastRaster = null;
                        lastAlphaTex = null;
                        lastAlphaOwner = null;
                    }
                }
            }
            finally
            {
                if (alphaEffect != null)
                    alphaEffect.Alpha = prevAlpha;
            }
        }
    }
}
