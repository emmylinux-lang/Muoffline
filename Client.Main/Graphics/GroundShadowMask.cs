using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Graphics
{
    /// <summary>
    /// Top-down ground shadow mask (512x512, white = lit, darker = shadowed) centered around the camera target.
    /// Recorded during the world's shadow pass and rendered once at the end of RenderObjects when DRAW_GRASS is active.
    /// GrassShadow.fx samples this mask using the saved ViewProjection so shadows lie directly on top of grass blades.
    /// </summary>
    public static class GroundShadowMask
    {
        private const int Resolution = 512;
        private const float WorldSize = 4096f;
        internal const float TexelSize = WorldSize / Resolution;

        private readonly struct ShadowDrawEntry
        {
            public readonly VertexBuffer VertexBuffer;
            public readonly IndexBuffer IndexBuffer;
            public readonly Texture2D Texture;
            public readonly Matrix ShadowWorld;
            public readonly float Opacity;

            public ShadowDrawEntry(VertexBuffer vb, IndexBuffer ib, Texture2D texture, Matrix shadowWorld, float opacity)
            {
                VertexBuffer = vb;
                IndexBuffer = ib;
                Texture = texture;
                ShadowWorld = shadowWorld;
                Opacity = opacity;
            }
        }

        private static readonly List<ShadowDrawEntry> _entries = new(256);
        private static RenderTarget2D _target;
        private static bool _hasValidMask;
        private static Matrix _viewProjection = Matrix.Identity;

        public static bool Enabled { get; set; } = true;
        public static bool IsRecording => Enabled && Constants.DRAW_GRASS && GraphicsManager.Instance?.GrassShadowEffect is { IsDisposed: false };
        public static bool HasValidMask => _hasValidMask && _target is { IsDisposed: false };
        public static Texture2D Texture => _target;
        public static Matrix ViewProjection => _viewProjection;

        public static void BeginFrame()
        {
            _entries.Clear();
        }

        public static void Record(VertexBuffer vb, IndexBuffer ib, Texture2D texture, Matrix shadowWorld, float opacity)
        {
            if (!IsRecording || vb == null || vb.IsDisposed || ib == null || ib.IsDisposed || texture == null || texture.IsDisposed || opacity <= 0.01f)
                return;

            _entries.Add(new ShadowDrawEntry(vb, ib, texture, shadowWorld, opacity));
        }

        public static void Render(GraphicsDevice device, Vector3 center)
        {
            if (!IsRecording || device == null || device.IsDisposed)
            {
                _entries.Clear();
                return;
            }

            if (_entries.Count == 0)
            {
                _hasValidMask = false;
                return;
            }

            var effect = GraphicsManager.Instance?.ShadowEffect;
            if (effect == null || effect.IsDisposed)
            {
                _entries.Clear();
                _hasValidMask = false;
                return;
            }

            if (_target == null || _target.IsDisposed || _target.GraphicsDevice != device)
            {
                _target?.Dispose();
                _target = new RenderTarget2D(device, Resolution, Resolution, false, SurfaceFormat.Color, DepthFormat.None);
            }

            // Snap to texel boundaries to eliminate shimmer while the camera moves.
            center.X = MathF.Round(center.X / TexelSize) * TexelSize;
            center.Y = MathF.Round(center.Y / TexelSize) * TexelSize;

            Matrix view = Matrix.CreateLookAt(new Vector3(center.X, center.Y, center.Z + 20000f), new Vector3(center.X, center.Y, center.Z), Vector3.UnitY);
            Matrix projection = Matrix.CreateOrthographic(WorldSize, WorldSize, 1f, 60000f);
            Matrix vp = view * projection;

            var prevTargets = device.GetRenderTargets();
            var prevViewport = device.Viewport;
            var prevBlend = device.BlendState;
            var prevDepth = device.DepthStencilState;
            var prevRaster = device.RasterizerState;

            try
            {
                device.SetRenderTarget(_target);
                device.Clear(Color.White);
                device.BlendState = Blendings.ShadowBlend;
                device.DepthStencilState = DepthStencilState.None;
                device.RasterizerState = RasterizerState.CullNone;

                effect.Parameters["ViewProjection"]?.SetValue(vp);

                for (int i = 0; i < _entries.Count; i++)
                {
                    var e = _entries[i];
                    if (e.VertexBuffer.IsDisposed || e.IndexBuffer.IsDisposed || e.Texture.IsDisposed)
                        continue;

                    int primCount = e.IndexBuffer.IndexCount / 3;
                    if (primCount <= 0)
                        continue;

                    effect.Parameters["World"]?.SetValue(e.ShadowWorld);
                    effect.Parameters["ShadowTint"]?.SetValue(new Vector4(0f, 0f, 0f, e.Opacity));
                    effect.Parameters["ShadowTexture"]?.SetValue(e.Texture);

                    foreach (var pass in effect.CurrentTechnique.Passes)
                    {
                        pass.Apply();
                        device.SetVertexBuffer(e.VertexBuffer);
                        device.Indices = e.IndexBuffer;
                        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, primCount);
                    }
                }

                _viewProjection = vp;
                _hasValidMask = true;
            }
            catch
            {
                _hasValidMask = false;
            }
            finally
            {
                _entries.Clear();
                if (prevTargets != null && prevTargets.Length > 0)
                    device.SetRenderTargets(prevTargets);
                else
                    device.SetRenderTarget(null);

                int vw = Math.Max(1, prevViewport.Width);
                int vh = Math.Max(1, prevViewport.Height);
                device.Viewport = new Viewport(prevViewport.X, prevViewport.Y, vw, vh, prevViewport.MinDepth, prevViewport.MaxDepth);
                device.BlendState = prevBlend;
                device.DepthStencilState = prevDepth;
                device.RasterizerState = prevRaster;
            }
        }

        public static void Reset()
        {
            _entries.Clear();
            _hasValidMask = false;
            _viewProjection = Matrix.Identity;
        }

        public static void Dispose()
        {
            Reset();
            _target?.Dispose();
            _target = null;
        }
    }
}
