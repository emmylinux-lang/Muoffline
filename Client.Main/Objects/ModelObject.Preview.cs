using Client.Main.Controllers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Objects
{
    public abstract partial class ModelObject
    {
        public bool DrawForPreview(GraphicsDevice gd, AlphaTestEffect alphaEffect, BasicEffect basicEffect, Matrix previewWorld)
        {
            if (Hidden || !Visible || gd == null || gd.IsDisposed || Model?.Meshes == null || _meshes == null)
                return false;

            int meshCount = Model.Meshes.Length;
            if (meshCount == 0)
                return false;

            bool drawnAny = false;
            var prevBlend = gd.BlendState;
            var prevDepth = gd.DepthStencilState;
            var prevRaster = gd.RasterizerState;
            float prevAlpha = alphaEffect != null ? alphaEffect.Alpha : 1f;
            Vector3 prevDiffuse = alphaEffect != null ? alphaEffect.DiffuseColor : Vector3.One;
            bool prevAlphaVertexColor = alphaEffect != null && alphaEffect.VertexColorEnabled;
            float prevBasicAlpha = basicEffect != null ? basicEffect.Alpha : 1f;
            Vector3 prevBasicDiffuse = basicEffect != null ? basicEffect.DiffuseColor : Vector3.One;
            bool prevBasicTex = basicEffect != null && basicEffect.TextureEnabled;
            bool prevBasicVertexColor = basicEffect != null && basicEffect.VertexColorEnabled;
            bool prevBasicLighting = basicEffect != null && basicEffect.LightingEnabled;
            float depthBias = GetDepthBias();

            try
            {
                if (alphaEffect != null)
                    alphaEffect.VertexColorEnabled = true;
                if (basicEffect != null)
                {
                    basicEffect.TextureEnabled = true;
                    basicEffect.VertexColorEnabled = true;
                    basicEffect.LightingEnabled = false;
                }

                for (int passIdx = 0; passIdx < 2; passIdx++)
                {
                    bool drawTransparent = passIdx == 1;
                    if (drawTransparent && basicEffect == null)
                        break;
                    if (!drawTransparent && alphaEffect == null)
                        continue;

                    for (int i = 0; i < meshCount && i < _meshes.Length; i++)
                    {
                        var ms = _meshes[i];
                        if (ms == null || IsHiddenMesh(i))
                            continue;

                        VertexBuffer vb = (VertexBuffer)ms.CpuVertexBuffer ?? ms.GpuVertexBuffer;
                        IndexBuffer ib = (IndexBuffer)ms.CpuIndexBuffer ?? ms.GpuIndexBuffer;
                        var tex = ms.TextureOverride ?? ms.Texture;
                        if (vb == null || vb.IsDisposed || ib == null || ib.IsDisposed || tex == null || tex.IsDisposed)
                            continue;

                        bool isBlend = IsBlendMesh(i);
                        BlendState bs = GetMeshBlendState(i, isBlend);
                        bool isTransparent = isBlend || (bs != null && bs != BlendState.Opaque && bs != BlendState.AlphaBlend);
                        if (isTransparent != drawTransparent)
                            continue;

                        int primCount = ib.IndexCount / 3;
                        if (primCount <= 0)
                            continue;

                        if (!drawTransparent)
                        {
                            gd.BlendState = bs ?? BlendState.AlphaBlend;
                            gd.DepthStencilState = DepthStencilState.Default;
                            bool twoSided = IsMeshTwoSided(i, false);
                            gd.RasterizerState = depthBias != 0f
                                ? GraphicsManager.GetCachedRasterizerState(depthBias, twoSided ? CullMode.None : CullMode.CullClockwiseFace)
                                : (twoSided ? RasterizerState.CullNone : RasterizerState.CullClockwise);
                            alphaEffect.World = previewWorld;
                            alphaEffect.Texture = tex;
                            alphaEffect.Alpha = TotalAlpha;
                            alphaEffect.DiffuseColor = Vector3.One;
                            gd.SetVertexBuffer(vb);
                            gd.Indices = ib;
                            for (int p = 0; p < alphaEffect.CurrentTechnique.Passes.Count; p++)
                            {
                                alphaEffect.CurrentTechnique.Passes[p].Apply();
                                gd.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, primCount);
                            }
                        }
                        else
                        {
                            gd.BlendState = bs ?? BlendState.Additive;
                            gd.DepthStencilState = GraphicsManager.ReadOnlyDepth;
                            gd.RasterizerState = depthBias != 0f
                                ? GraphicsManager.GetCachedRasterizerState(depthBias, CullMode.None)
                                : RasterizerState.CullNone;
                            basicEffect.World = previewWorld;
                            basicEffect.Texture = tex;
                            basicEffect.Alpha = TotalAlpha;
                            basicEffect.DiffuseColor = Vector3.One;
                            gd.SetVertexBuffer(vb);
                            gd.Indices = ib;
                            for (int p = 0; p < basicEffect.CurrentTechnique.Passes.Count; p++)
                            {
                                basicEffect.CurrentTechnique.Passes[p].Apply();
                                gd.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, primCount);
                            }
                        }
                        drawnAny = true;
                    }
                }
            }
            finally
            {
                if (alphaEffect != null)
                {
                    alphaEffect.Alpha = prevAlpha;
                    alphaEffect.DiffuseColor = prevDiffuse;
                    alphaEffect.VertexColorEnabled = prevAlphaVertexColor;
                }
                if (basicEffect != null)
                {
                    basicEffect.Alpha = prevBasicAlpha;
                    basicEffect.DiffuseColor = prevBasicDiffuse;
                    basicEffect.TextureEnabled = prevBasicTex;
                    basicEffect.VertexColorEnabled = prevBasicVertexColor;
                    basicEffect.LightingEnabled = prevBasicLighting;
                }
                gd.BlendState = prevBlend;
                gd.DepthStencilState = prevDepth;
                gd.RasterizerState = prevRaster;
            }

            return drawnAny;
        }
    }
}
