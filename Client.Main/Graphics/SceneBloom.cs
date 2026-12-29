using System;
using Client.Main.Controllers;
using Client.Main.Helpers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Graphics
{
    /// <summary>
    /// Glow, colour grade, sharpen and vignette for a world rendered into its own target.
    /// Between <see cref="Begin"/> and <see cref="End"/>, world geometry draws into a private
    /// target; <see cref="End"/> blurs highlights at quarter resolution and composites the graded
    /// image back onto the previous target so HUD/UI/nameplates remain crisp and un-bloomed.
    /// </summary>
    public sealed class SceneBloom : IDisposable
    {
        public const int MinimumSceneDimension = 16;

        public static bool IsAvailable => GraphicsManager.Instance?.SceneBloomEffect is { IsDisposed: false };

        private RenderTarget2D _scene;
        private RenderTarget2D _half;
        private RenderTarget2D _quarterA;
        private RenderTarget2D _quarterB;
        private int _requestedSampleCount;
        private RenderTargetBinding[] _previousTargets;
        private Viewport _previousViewport;
        private bool _active;

        public float Threshold { get; set; } = 0.62f;
        public float Knee { get; set; } = 0.25f;
        public float Intensity { get; set; } = 0.9f;
        public Vector3 Tint { get; set; } = Vector3.One;
        public float Saturation { get; set; } = 1.08f;
        public float Contrast { get; set; } = 1.05f;
        public Vector3 Lift { get; set; } = Vector3.Zero;
        public float Vignette { get; set; } = 0.45f;
        /// <summary>Unsharp-mask strength applied to the scene in the combine pass (0 = off).</summary>
        public float Sharpen { get; set; }

        /// <summary>Half-res SSAO texture multiplied into the scene this frame (null = disabled).</summary>
        public Texture2D AmbientOcclusion { get; set; }
        public float AmbientOcclusionStrength { get; set; }

        /// <summary>Redirects drawing into the private target (cleared to <paramref name="clearColor"/>).</summary>
        public bool Begin(GraphicsDevice device, Color clearColor, int? geometrySamples = null)
        {
            _active = false;
            if (device == null || device.IsDisposed || !IsAvailable)
                return false;

            _previousTargets = device.GetRenderTargets();
            _previousViewport = device.Viewport;

            int width, height, samples;
            if (_previousTargets.Length > 0 && _previousTargets[0].RenderTarget is RenderTarget2D target)
            {
                width = target.Width;
                height = target.Height;
                samples = target.MultiSampleCount;
            }
            else
            {
                width = device.PresentationParameters.BackBufferWidth;
                height = device.PresentationParameters.BackBufferHeight;
                samples = device.PresentationParameters.MultiSampleCount;
            }

            if (width < MinimumSceneDimension || height < MinimumSceneDimension)
            {
                _previousTargets = null;
                return false;
            }

            // On mobile GPUs avoid extra MSAA full-res allocations when MSAA is disabled.
            int effectiveSamples = geometrySamples ?? samples;
            if (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
                effectiveSamples = 0;

            try
            {
                EnsureTargets(device, width, height, effectiveSamples);
            }
            catch (Exception ex)
            {
                MuGame.DiagnosticException?.Invoke("SceneBloom.Begin.EnsureTargets", ex);
                DisposeTargets();
                _previousTargets = null;
                return false;
            }

            if (_scene == null || _scene.IsDisposed || _quarterA == null || _quarterB == null)
            {
                _previousTargets = null;
                return false;
            }

            device.SetRenderTarget(_scene);
            device.Clear(clearColor);
            _active = true;
            return true;
        }

        /// <summary>Runs bloom blur passes and writes the graded image back to the previous target.</summary>
        public void End(GraphicsDevice device)
        {
            if (!_active)
                return;
            _active = false;

            var prevTargets = _previousTargets;
            var prevViewport = _previousViewport;
            _previousTargets = null;

            if (device == null || device.IsDisposed)
                return;

            var prevBlend = device.BlendState;
            var prevDepth = device.DepthStencilState;
            var prevRaster = device.RasterizerState;
            var gm = GraphicsManager.Instance;
            Effect effect = gm?.SceneBloomEffect;
            SpriteBatch sprite = gm?.Sprite;

            try
            {
                if (effect == null || effect.IsDisposed || sprite == null ||
                    _scene == null || _scene.IsDisposed ||
                    _quarterA == null || _quarterA.IsDisposed ||
                    _quarterB == null || _quarterB.IsDisposed)
                {
                    RestoreTargets(device, prevTargets, prevViewport);
                    BlitFallback(device, sprite, prevViewport);
                    return;
                }

                var sceneTexel = new Vector2(1f / _scene.Width, 1f / _scene.Height);

                if (Constants.ENABLE_FUSED_BLOOM_EXTRACT &&
                    (_scene.Width & 3) == 0 && (_scene.Height & 3) == 0 &&
                    effect.Techniques["ExtractQuarter"] != null)
                {
                    Pass(device, sprite, effect, "ExtractQuarter", _scene, _quarterA, sceneTexel);
                }
                else
                {
                    int halfW = Math.Max(1, _scene.Width / 2);
                    int halfH = Math.Max(1, _scene.Height / 2);
                    if (_half == null || _half.IsDisposed || _half.Width != halfW || _half.Height != halfH)
                    {
                        _half?.Dispose();
                        _half = new RenderTarget2D(device, halfW, halfH, false, SurfaceFormat.Color, DepthFormat.None);
                    }
                    Pass(device, sprite, effect, "Extract", _scene, _half, sceneTexel);
                    Pass(device, sprite, effect, "Extract", _half, _quarterA, new Vector2(1f / _half.Width, 1f / _half.Height));
                }

                int blurIterations = Math.Clamp(Constants.WORLD_BLOOM_BLUR_ITERATIONS, 1, 2);
                for (int i = 0; i < blurIterations; i++)
                {
                    float spread = 1f + i;
                    Pass(device, sprite, effect, "Blur", _quarterA, _quarterB, new Vector2(spread / _quarterA.Width, 0f));
                    Pass(device, sprite, effect, "Blur", _quarterB, _quarterA, new Vector2(0f, spread / _quarterA.Height));
                }

                RestoreTargets(device, prevTargets, prevViewport);

                bool ao = AmbientOcclusion != null && !AmbientOcclusion.IsDisposed && AmbientOcclusionStrength > 0f &&
                          effect.Techniques["Combine"] != null;
                string combine = ao ? "Combine" : (Sharpen <= 0f ? "CombineSimple" : "CombineNoAo");
                effect.CurrentTechnique = effect.Techniques[combine] ?? effect.Techniques["CombineNoAo"] ?? effect.Techniques["CombineSimple"];
                effect.Parameters["BloomIntensity"]?.SetValue(Intensity);
                effect.Parameters["BloomTint"]?.SetValue(Tint);
                effect.Parameters["Saturation"]?.SetValue(Saturation);
                effect.Parameters["Contrast"]?.SetValue(Contrast);
                effect.Parameters["Lift"]?.SetValue(Lift);
                effect.Parameters["Vignette"]?.SetValue(Vignette);
                effect.Parameters["Sharpen"]?.SetValue(Sharpen);
                effect.Parameters["AoStrength"]?.SetValue(ao ? AmbientOcclusionStrength : 0f);
                effect.Parameters["TexelStep"]?.SetValue(sceneTexel);

                Texture2D aoTexture = ao ? AmbientOcclusion : gm.Pixel;
                // EffectPass.Apply rebinds sampler slots from effect parameters (DX names textures, OpenGL names samplers).
                device.SamplerStates[1] = SamplerState.LinearClamp;
                device.SamplerStates[2] = SamplerState.LinearClamp;
                SetTexture(effect, "BloomTexture", "BloomSampler", _quarterA);
                SetTexture(effect, "AoTexture", "AoSampler", aoTexture);
                device.Textures[1] = _quarterA;
                device.Textures[2] = aoTexture;

                // Always use LinearClamp for NPOT RenderTarget2D sampling on iOS OpenGL ES / Metal.
                using (new SpriteBatchScope(sprite, SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, effect))
                {
                    sprite.Draw(_scene, new Rectangle(0, 0, Math.Max(1, prevViewport.Width), Math.Max(1, prevViewport.Height)), Color.White);
                }
            }
            catch
            {
                RestoreTargets(device, prevTargets, prevViewport);
                BlitFallback(device, sprite, prevViewport);
                throw;
            }
            finally
            {
                device.Textures[1] = null;
                device.Textures[2] = null;
                if (effect != null && !effect.IsDisposed)
                {
                    SetTexture(effect, "BloomTexture", "BloomSampler", null);
                    SetTexture(effect, "AoTexture", "AoSampler", null);
                }
                RestoreTargets(device, prevTargets, prevViewport);
                device.BlendState = prevBlend;
                device.DepthStencilState = prevDepth;
                device.RasterizerState = prevRaster;
            }
        }

        private void BlitFallback(GraphicsDevice device, SpriteBatch sprite, Viewport viewport)
        {
            if (sprite == null || _scene == null || _scene.IsDisposed)
                return;

            try
            {
                using (new SpriteBatchScope(sprite, SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone))
                {
                    sprite.Draw(_scene, new Rectangle(0, 0, Math.Max(1, viewport.Width), Math.Max(1, viewport.Height)), Color.White);
                }
            }
            catch
            {
                // Ignore secondary fallback blit errors.
            }
        }

        private static void RestoreTargets(GraphicsDevice device, RenderTargetBinding[] targets, Viewport viewport)
        {
            if (targets != null && targets.Length > 0)
                device.SetRenderTargets(targets);
            else
                device.SetRenderTarget(null);

            int vw = Math.Max(1, viewport.Width);
            int vh = Math.Max(1, viewport.Height);
            device.Viewport = new Viewport(viewport.X, viewport.Y, vw, vh, viewport.MinDepth, viewport.MaxDepth);
        }

        private static void SetTexture(Effect effect, string textureName, string samplerName, Texture2D texture)
        {
            EffectParameter parameter = effect.Parameters[textureName] ?? effect.Parameters[samplerName];
            parameter?.SetValue(texture);
        }

        private void Pass(GraphicsDevice device, SpriteBatch sprite, Effect effect, string technique, RenderTarget2D source, RenderTarget2D destination, Vector2 texelStep)
        {
            var tech = effect.Techniques[technique];
            if (tech == null)
                return;

            device.SetRenderTarget(destination);
            effect.CurrentTechnique = tech;
            effect.Parameters["Threshold"]?.SetValue(Threshold);
            effect.Parameters["Knee"]?.SetValue(Knee);
            effect.Parameters["InvKneeWidth"]?.SetValue(1f / (4f * Knee + 0.0001f));
            effect.Parameters["TexelStep"]?.SetValue(texelStep);

            using (new SpriteBatchScope(sprite, SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, effect))
            {
                sprite.Draw(source, new Rectangle(0, 0, destination.Width, destination.Height), Color.White);
            }
        }

        private void EnsureTargets(GraphicsDevice device, int width, int height, int samples)
        {
            if (_scene != null && !_scene.IsDisposed && _scene.Width == width && _scene.Height == height &&
                _requestedSampleCount == samples)
                return;

            DisposeTargets();
            // Match GraphicsManager.MainRenderTarget depth format on mobile; PreserveContents ensures mid-frame
            // target switches (e.g., Phase C GroundShadowMask) do not wipe the scene on mobile TBDR GPUs.
            DepthFormat depthFormat = (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
                ? DepthFormat.Depth24
                : DepthFormat.Depth24Stencil8;
            _scene = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color, depthFormat, samples, RenderTargetUsage.PreserveContents);
            _quarterA = new RenderTarget2D(device, Math.Max(1, width / 4), Math.Max(1, height / 4), false, SurfaceFormat.Color, DepthFormat.None);
            _quarterB = new RenderTarget2D(device, Math.Max(1, width / 4), Math.Max(1, height / 4), false, SurfaceFormat.Color, DepthFormat.None);
            _requestedSampleCount = samples;
        }

        private void DisposeTargets()
        {
            _scene?.Dispose();
            _half?.Dispose();
            _quarterA?.Dispose();
            _quarterB?.Dispose();
            _scene = _half = _quarterA = _quarterB = null;
        }

        public void Dispose() => DisposeTargets();
    }
}
