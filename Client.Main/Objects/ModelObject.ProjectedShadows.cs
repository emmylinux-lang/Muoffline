using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Graphics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Objects
{
    // Batched/merged shadow pass for character (WalkerObject) hierarchies.
    // On targets with a stencil buffer (DepthFormat.Depth24Stencil8), all solid shadow meshes across body,
    // armor, pants, helm, gloves, boots, and weapons are drawn with stencil-once so each ground pixel is
    // darkened exactly once. On targets without a stencil buffer (DepthFormat.Depth24 on mobile), per-actor
    // opacity is compensated for multi-mesh overlap to avoid pitch-black crushed silhouettes while keeping
    // the scene render target format unchanged.
    public abstract partial class ModelObject
    {
        private readonly struct ActorShadowDraw
        {
            public readonly ModelObject ActorRoot;
            public readonly VertexBuffer VertexBuffer;
            public readonly IndexBuffer IndexBuffer;
            public readonly Matrix ShadowWorld;
            public readonly float Opacity;
            public readonly int PrimitiveCount;

            public ActorShadowDraw(
                ModelObject actorRoot,
                VertexBuffer vertexBuffer,
                IndexBuffer indexBuffer,
                Matrix shadowWorld,
                float opacity,
                int primitiveCount)
            {
                ActorRoot = actorRoot;
                VertexBuffer = vertexBuffer;
                IndexBuffer = indexBuffer;
                ShadowWorld = shadowWorld;
                Opacity = opacity;
                PrimitiveCount = primitiveCount;
            }
        }

        private static readonly DepthStencilState ShadowStencilOnce = new()
        {
            DepthBufferEnable = true,
            DepthBufferWriteEnable = false,
            StencilEnable = true,
            StencilFunction = CompareFunction.NotEqual,
            StencilPass = StencilOperation.Replace,
            ReferenceStencil = 1,
            StencilMask = 0xFF,
            StencilWriteMask = 0xFF
        };

        private static readonly List<ActorShadowDraw> s_mergedShadowDraws = new(256);
        private static readonly Dictionary<ModelObject, int> s_actorShadowMeshCounts = new(64);
        private static bool s_actorShadowBatchActive;

        private ModelObject GetShadowActorRoot()
        {
            ModelObject root = this;
            while (root.Parent is ModelObject parentModel)
                root = parentModel;
            return root;
        }

        internal static void BeginActorShadowBatch()
        {
            s_mergedShadowDraws.Clear();
            s_actorShadowMeshCounts.Clear();
            s_actorShadowBatchActive = true;
        }

        private bool TryQueueMergedActorShadow(
            int mesh,
            VertexBuffer vertexBuffer,
            IndexBuffer indexBuffer,
            Texture2D texture,
            Matrix shadowWorld,
            float shadowOpacity,
            int primitiveCount)
        {
            if (!s_actorShadowBatchActive || vertexBuffer == null || indexBuffer == null || primitiveCount <= 0)
                return false;

            // Leave RGBA cutout meshes (wing feathers, capes, etc.) on the alpha-masked direct path
            // so transparent pixels never block opaque shadows in the stencil pass.
            if (_meshIsRGBA != null && mesh < _meshIsRGBA.Length && _meshIsRGBA[mesh])
                return false;

            ModelObject root = GetShadowActorRoot();
            if (root is not WalkerObject)
                return false;

            if (texture != null)
                GroundShadowMask.Record(vertexBuffer, indexBuffer, texture, shadowWorld, shadowOpacity);

            s_mergedShadowDraws.Add(new ActorShadowDraw(root, vertexBuffer, indexBuffer, shadowWorld, shadowOpacity, primitiveCount));
            s_actorShadowMeshCounts[root] = s_actorShadowMeshCounts.TryGetValue(root, out int count) ? count + 1 : 1;
            return true;
        }

        internal static void FlushActorShadowBatch(GraphicsDevice device)
        {
            s_actorShadowBatchActive = false;
            if (s_mergedShadowDraws.Count == 0 || device == null || device.IsDisposed)
            {
                s_mergedShadowDraws.Clear();
                s_actorShadowMeshCounts.Clear();
                return;
            }

            var effect = GraphicsManager.Instance?.ShadowEffect;
            var camera = Camera.Instance;
            var solidTex = GraphicsManager.Instance?.Pixel;
            if (effect == null || effect.IsDisposed || camera == null || solidTex == null || solidTex.IsDisposed)
            {
                s_mergedShadowDraws.Clear();
                s_actorShadowMeshCounts.Clear();
                return;
            }

            bool hasStencil = HasActiveStencilBuffer(device);
            var prevBlend = device.BlendState;
            var prevDepth = device.DepthStencilState;
            var prevRaster = device.RasterizerState;

            try
            {
                float constBias = 1f / (1 << 24);
                device.BlendState = Blendings.ShadowBlend;
                device.DepthStencilState = hasStencil ? ShadowStencilOnce : DepthStencilState.DepthRead;
                device.RasterizerState = GraphicsManager.GetCachedRasterizerState(constBias * -20, CullMode.None);

                effect.Parameters["ViewProjection"]?.SetValue(camera.View * camera.Projection);
                effect.Parameters["ShadowTexture"]?.SetValue(solidTex);

                var passes = effect.CurrentTechnique.Passes;
                for (int i = 0; i < s_mergedShadowDraws.Count; i++)
                {
                    var draw = s_mergedShadowDraws[i];
                    if (draw.VertexBuffer.IsDisposed || draw.IndexBuffer.IsDisposed)
                        continue;

                    float opacity = draw.Opacity;
                    if (!hasStencil && s_actorShadowMeshCounts.TryGetValue(draw.ActorRoot, out int meshCount) && meshCount > 1)
                    {
                        // Compensate for overlapping armor/body/helm/weapon silhouettes when no stencil buffer is active.
                        float estimatedOverlap = Math.Clamp(1.0f + (meshCount - 1) * 0.35f, 1.5f, 3.2f);
                        opacity = 1f - MathF.Pow(1f - Math.Clamp(opacity, 0f, 0.99f), 1f / estimatedOverlap);
                    }

                    effect.Parameters["World"]?.SetValue(draw.ShadowWorld);
                    effect.Parameters["ShadowTint"]?.SetValue(new Vector4(0f, 0f, 0f, opacity));

                    for (int p = 0; p < passes.Count; p++)
                    {
                        passes[p].Apply();
                        device.SetVertexBuffer(draw.VertexBuffer);
                        device.Indices = draw.IndexBuffer;
                        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, draw.PrimitiveCount);
                    }
                }
            }
            catch
            {
                // Ignore transient shadow-pass failures so scene rendering always completes cleanly.
            }
            finally
            {
                s_mergedShadowDraws.Clear();
                s_actorShadowMeshCounts.Clear();
                device.BlendState = prevBlend;
                device.DepthStencilState = prevDepth;
                device.RasterizerState = prevRaster;
            }
        }

        private static bool HasActiveStencilBuffer(GraphicsDevice device)
        {
            var targets = device.GetRenderTargets();
            DepthFormat depthFormat;
            if (targets != null && targets.Length > 0 && targets[0].RenderTarget is RenderTarget2D rt)
                depthFormat = rt.DepthStencilFormat;
            else
                depthFormat = device.PresentationParameters.DepthStencilFormat;

            return depthFormat == DepthFormat.Depth24Stencil8;
        }
    }
}
