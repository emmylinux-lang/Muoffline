#nullable enable
using System;
using System.Diagnostics;
using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Objects;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Graphics
{
    /// <summary>
    /// Half-resolution screen-space ambient occlusion with temporal smoothing and frame reuse.
    /// Reuses DynamicLighting.fx ShadowCaster (with AoDepthScale/ShadowOpaqueCaster) for linear depth,
    /// then runs SceneBloom.fx Ssao and AoFilteredTemporal passes. Degrades cleanly to no-op if
    /// floating-point render targets are unsupported on the current device.
    /// </summary>
    public sealed class ScreenSpaceAO : IDisposable
    {
        private const float CasterDistance = 3200f;
        private const int MaxReuseFrames = 2;
        private const double MaxReuseMilliseconds = 50d;

        private Texture2D? _rotations;
        private float _lastFar;
        private RenderTarget2D? _depth;
        private RenderTarget2D? _prevDepth;
        private RenderTarget2D? _ao;
        private RenderTarget2D? _history;
        private RenderTarget2D? _historyNext;
        private Matrix _prevViewProjection;
        private bool _historyValid;
        private bool _unsupported;
        private int _frameCounter;
        private int _lastRenderedFrame = int.MinValue;
        private int _frame = int.MinValue;
        private long _lastSampleTimestamp;
        private int _lastWorldIndex = int.MinValue;
        private float _lastIntensity;
        private float _lastRadius;

        public float HistoryWeight { get; set; } = 0.85f;
        public float Radius { get; set; } = 70f;
        public float Intensity { get; set; } = 1.4f;
        public float Strength { get; set; } = 0.75f;

        public float EffectiveStrength => Math.Clamp(Strength * Constants.SSAO_STRENGTH, 0f, 1f);
        private float EffectiveIntensity => Intensity * Math.Clamp(Constants.SSAO_STRENGTH, 0f, 2f);

        public Texture2D? Texture => _frame == _frameCounter && _lastIntensity > 0f && _history is { IsDisposed: false } ? _history : null;

        public bool Render(WorldControl world, int sceneWidth, int sceneHeight)
        {
            if (_unsupported)
                return false;

            var gm = GraphicsManager.Instance;
            GraphicsDevice? device = gm?.GraphicsDevice;
            Effect? lighting = gm?.DynamicLightingEffect;
            Effect? post = gm?.SceneBloomEffect;
            SpriteBatch? sprite = gm?.Sprite;
            Camera? camera = Camera.Instance;
            if (device == null || device.IsDisposed || lighting == null || lighting.IsDisposed ||
                post == null || post.IsDisposed || sprite == null || camera == null || world?.Terrain == null)
                return false;

            EffectTechnique? casterTechnique = lighting.Techniques["ShadowCaster"];
            EffectTechnique? aoTechnique = post.Techniques["Ssao"];
            EffectTechnique? temporalTechnique = post.Techniques["AoFilteredTemporal"];
            if (casterTechnique == null || lighting.Parameters["AoDepthScale"] == null ||
                aoTechnique == null || temporalTechnique == null || post.Parameters["AoFar"] == null)
                return false;

            int width = Math.Max(16, sceneWidth / 2);
            int height = Math.Max(16, sceneHeight / 2);
            if (!EnsureTargets(device, width, height))
                return false;

            int frame = unchecked(++_frameCounter);
            int sampleAge = frame - _lastRenderedFrame;
            float intensity = EffectiveIntensity;
            if (intensity <= 0.001f)
                return false;

            Matrix viewProjection = camera.View * camera.Projection;
            Matrix projection = camera.Projection;
            float denom = 1f + projection.M33;
            if (MathF.Abs(denom) < 1e-6f)
                return false;

            float far = projection.M43 / denom;
            if (far <= 1f || !float.IsFinite(far))
                return false;

            bool historyUsable = _historyValid &&
                                 MathF.Abs(far - _lastFar) < 0.01f &&
                                 world.WorldIndex == _lastWorldIndex &&
                                 MathF.Abs(intensity - _lastIntensity) < 0.001f &&
                                 MathF.Abs(Radius - _lastRadius) < 0.001f;

            if (Constants.ENABLE_SSAO_FRAME_REUSE && historyUsable && sampleAge <= MaxReuseFrames &&
                viewProjection == _prevViewProjection &&
                Stopwatch.GetElapsedTime(_lastSampleTimestamp).TotalMilliseconds <= MaxReuseMilliseconds)
            {
                _frame = frame;
                return true;
            }

            (_depth, _prevDepth) = (_prevDepth, _depth);

            RenderTargetBinding[] previousTargets = device.GetRenderTargets();
            Viewport previousViewport = device.Viewport;
            BlendState previousBlend = device.BlendState;
            DepthStencilState previousDepth = device.DepthStencilState;
            RasterizerState previousRaster = device.RasterizerState;
            EffectTechnique previousTechnique = lighting.CurrentTechnique;

            try
            {
                // --- Linear camera depth pass ---
                device.SetRenderTarget(_depth);
                device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.White, 1f, 0);
                device.BlendState = BlendState.Opaque;
                device.DepthStencilState = DepthStencilState.Default;
                device.RasterizerState = RasterizerState.CullNone;

                lighting.CurrentTechnique = casterTechnique;
                lighting.Parameters["AoDepthScale"]?.SetValue(1f / far);
                lighting.Parameters["LightViewProjection"]?.SetValue(viewProjection);
                lighting.Parameters["ShadowOpaqueCaster"]?.SetValue(1f);
                world.Terrain.RenderShadowMap(lighting, viewProjection);
                lighting.Parameters["ShadowOpaqueCaster"]?.SetValue(0f);
                DrawCasters(world, lighting, viewProjection, camera.Target);

                // --- Half-res SSAO pass ---
                device.SetRenderTarget(_ao);
                post.CurrentTechnique = aoTechnique;
                post.Parameters["TexelStep"]?.SetValue(new Vector2(1f / width, 1f / height));
                post.Parameters["ProjScale"]?.SetValue(new Vector2(1f / projection.M11, 1f / projection.M22));
                post.Parameters["AoFar"]?.SetValue(far);
                post.Parameters["AoSkyDepth"]?.SetValue(new Vector2(
                    projection.M43 / (0.99999f + projection.M33) / far,
                    projection.M43 / (0.99998f + projection.M33) / far));
                post.Parameters["InvRadiusSq"]?.SetValue(1f / MathF.Max(4f * Radius * Radius, 1e-6f));
                post.Parameters["AoIntensity"]?.SetValue(intensity);
                post.Parameters["AoProjRadius"]?.SetValue(new Vector2(projection.M11, projection.M22) * (Radius * 0.5f));
                post.Parameters["RotationScale"]?.SetValue(new Vector2(width * 0.25f, height * 0.25f));
                SetTexture(post, "BloomTexture", "BloomSampler", _rotations);
                device.SamplerStates[1] = SamplerState.PointWrap;
                device.Textures[1] = _rotations;
                using (new SpriteBatchScope(sprite, SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, post))
                {
                    sprite.Draw(_depth, new Rectangle(0, 0, width, height), Color.White);
                }

                // --- Filtered + temporal reprojection pass ---
                device.SetRenderTarget(_historyNext);
                post.CurrentTechnique = temporalTechnique;
                post.Parameters["HistoryWeight"]?.SetValue(historyUsable ? MathF.Pow(HistoryWeight, Math.Max(1, sampleAge)) : 0f);
                if (historyUsable)
                {
                    Matrix viewToPreviousClip = Matrix.Invert(camera.View) * _prevViewProjection;
                    post.Parameters["ViewToPreviousClipX"]?.SetValue(new Vector4(
                        viewToPreviousClip.M11, viewToPreviousClip.M21, viewToPreviousClip.M31, viewToPreviousClip.M41));
                    post.Parameters["ViewToPreviousClipY"]?.SetValue(new Vector4(
                        viewToPreviousClip.M12, viewToPreviousClip.M22, viewToPreviousClip.M32, viewToPreviousClip.M42));
                    post.Parameters["ViewToPreviousClipW"]?.SetValue(new Vector4(
                        viewToPreviousClip.M14, viewToPreviousClip.M24, viewToPreviousClip.M34, viewToPreviousClip.M44));
                }
                SetTexture(post, "BloomTexture", "BloomSampler", _history);
                SetTexture(post, "AoTexture", "AoSampler", _depth);
                SetTexture(post, "HistoryDepthTexture", "HistoryDepthSampler", _prevDepth);
                device.SamplerStates[1] = SamplerState.LinearClamp;
                device.SamplerStates[2] = SamplerState.PointClamp;
                device.SamplerStates[3] = SamplerState.PointClamp;
                device.Textures[1] = _history;
                device.Textures[2] = _depth;
                device.Textures[3] = _prevDepth;
                using (new SpriteBatchScope(sprite, SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, post))
                {
                    sprite.Draw(_ao, new Rectangle(0, 0, width, height), Color.White);
                }
                SetTexture(post, "BloomTexture", "BloomSampler", null);
                SetTexture(post, "AoTexture", "AoSampler", null);
                SetTexture(post, "HistoryDepthTexture", "HistoryDepthSampler", null);
                device.Textures[1] = null;
                device.Textures[2] = null;
                device.Textures[3] = null;
                (_history, _historyNext) = (_historyNext, _history);

                _prevViewProjection = viewProjection;
                _historyValid = true;
                _lastRenderedFrame = frame;
                _lastSampleTimestamp = Stopwatch.GetTimestamp();
                _lastWorldIndex = world.WorldIndex;
                _lastIntensity = intensity;
                _lastRadius = Radius;
                _lastFar = far;
                _frame = frame;
                return true;
            }
            catch
            {
                _historyValid = false;
                return false;
            }
            finally
            {
                lighting.Parameters["AoDepthScale"]?.SetValue(0f);
                lighting.Parameters["ShadowOpaqueCaster"]?.SetValue(0f);
                lighting.CurrentTechnique = previousTechnique;
                if (previousTargets != null && previousTargets.Length > 0)
                    device.SetRenderTargets(previousTargets);
                else
                    device.SetRenderTarget(null);
                device.Viewport = new Viewport(previousViewport.X, previousViewport.Y, Math.Max(1, previousViewport.Width), Math.Max(1, previousViewport.Height), previousViewport.MinDepth, previousViewport.MaxDepth);
                device.BlendState = previousBlend;
                device.DepthStencilState = previousDepth;
                device.RasterizerState = previousRaster;
                gm?.ShadowMapRenderer?.ApplyShadowParameters(lighting);
            }
        }

        private static void DrawCasters(WorldControl world, Effect lighting, Matrix viewProjection, Vector3 focus)
        {
            var terrain = world.Terrain;
            var objects = world.VisibleObjects;
            if (terrain == null || objects == null)
                return;

            float maxDistSq = CasterDistance * CasterDistance;
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is not ModelObject model || model.Status != GameControlStatus.Ready || !model.Visible || model.Hidden)
                    continue;

                Vector3 p = model.WorldPosition.Translation;
                float dx = p.X - focus.X;
                float dy = p.Y - focus.Y;
                if (dx * dx + dy * dy > maxDistSq)
                    continue;

                BoundingBox bounds = model.BoundingBoxWorld;
                Vector3 center = (bounds.Min + bounds.Max) * 0.5f;
                if (bounds.Max.Z < terrain.RequestTerrainHeight(center.X, center.Y) - 5f)
                    continue;

                model.DrawShadowCaster(lighting, viewProjection);
            }
        }

        private static void SetTexture(Effect effect, string textureName, string samplerName, Texture2D? texture)
        {
            EffectParameter? parameter = effect.Parameters[textureName] ?? effect.Parameters[samplerName];
            parameter?.SetValue(texture);
        }

        private bool EnsureTargets(GraphicsDevice device, int width, int height)
        {
            if (_depth != null && !_depth.IsDisposed && _depth.Width == width && _depth.Height == height &&
                _prevDepth != null && !_prevDepth.IsDisposed)
                return true;

            DisposeTargets();
            try
            {
                _rotations ??= CreateRotations(device);
                _depth = new RenderTarget2D(device, width, height, false, SurfaceFormat.Single, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
                _prevDepth = new RenderTarget2D(device, width, height, false, SurfaceFormat.Single, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
                _ao = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color, DepthFormat.None);
                _history = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color, DepthFormat.None);
                _historyNext = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color, DepthFormat.None);
                _historyValid = false;
                return true;
            }
            catch
            {
                DisposeTargets();
                _unsupported = true;
                return false;
            }
        }

        private void DisposeTargets()
        {
            _depth?.Dispose();
            _prevDepth?.Dispose();
            _ao?.Dispose();
            _history?.Dispose();
            _historyNext?.Dispose();
            _depth = _prevDepth = _ao = _history = _historyNext = null;
            _historyValid = false;
        }

        private static Texture2D CreateRotations(GraphicsDevice device)
        {
            var texels = new Color[16];
            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < 4; x++)
                {
                    float angle = (x * 4 + y) * (MathF.Tau / 128f) + ((x + 2 * y) % 4) * (MathF.Tau / 32f);
                    int sin = (int)MathF.Round(MathF.Sin(angle) * 65025f);
                    int cos = (int)MathF.Round(MathF.Cos(angle) * 65025f);
                    texels[y * 4 + x] = new Color(sin / 255, sin % 255, cos / 255, cos % 255);
                }
            }

            var texture = new Texture2D(device, 4, 4);
            texture.SetData(texels);
            return texture;
        }

        public void Dispose()
        {
            _rotations?.Dispose();
            _rotations = null;
            DisposeTargets();
        }
    }
}
