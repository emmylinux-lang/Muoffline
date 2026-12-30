using Client.Main.Content;
using Client.Main.Graphics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controllers
{
    public class GraphicsManager : IDisposable
    {
        private GraphicsDevice _graphicsDevice;
        private ContentManager _contentManager;

        private Texture2D _pixelTexture;

        public static GraphicsManager Instance { get; private set; } = new GraphicsManager();

        public GraphicsDevice GraphicsDevice => _graphicsDevice;

        public bool IsFXAAEnabled { get; set; } = false;
        public bool IsAlphaRGBEnabled { get; set; } = !OperatingSystem.IsIOS() && !OperatingSystem.IsAndroid();

        public SpriteBatch Sprite { get; private set; }
        public SpriteFont Font { get; private set; }
        public RenderTarget2D EffectRenderTarget { get; private set; }
        public Texture2D Pixel { get; private set; }
        public Texture2D BlackPixel { get; private set; }
        public Texture2D ItemChrome01Texture { get; private set; }
        public Texture2D ItemChrome02Texture { get; private set; }
        public Texture2D ItemShiny01Texture { get; private set; }
        public bool HasItemChromeTextures =>
            ItemChrome01Texture != null &&
            ItemChrome02Texture != null &&
            ItemShiny01Texture != null;
        public AlphaTestEffect AlphaTestEffectUI { get; private set; }
        public AlphaTestEffect AlphaTestEffect3D { get; private set; }
        public BasicEffect BasicEffect3D { get; private set; }
        public BasicEffect BoundingBoxEffect3D { get; private set; }
        public Effect AlphaRGBEffect { get; set; }
        public Effect FXAAEffect { get; private set; }
        public Effect GammaCorrectionEffect { get; private set; }

        public RenderTarget2D MainRenderTarget { get; private set; }
        public RenderTarget2D TempTarget1 { get; private set; }
        public RenderTarget2D TempTarget2 { get; private set; }

        public Effect ShadowEffect { get; private set; }
        public Effect ItemMaterialEffect { get; private set; }
        public Effect MonsterMaterialEffect { get; private set; }
        public Effect DynamicLightingEffect { get; private set; }
        public Effect SceneBloomEffect { get; private set; }
        public Effect HudOrbEffect { get; private set; }
        public Effect GrassShadowEffect { get; private set; }
        public Effect SceneWaterEffect { get; private set; }
        public ShadowMapRenderer ShadowMapRenderer { get; private set; }
        private Texture2D _worldNoise;
        private float _itemTime = float.NaN;
        private bool _itemChromeTexturesRequested;
        
        // RasterizerState cache to avoid per-mesh allocations
        private static readonly Dictionary<(float bias, CullMode cull), RasterizerState> _rasterizerCache = new();
        
        // Cached DepthStencilState for highlight rendering to avoid allocations
        public static readonly DepthStencilState ReadOnlyDepth = new DepthStencilState
        {
            DepthBufferEnable = true,
            DepthBufferWriteEnable = false
        };

        public void Init(GraphicsDevice graphicsDevice, ContentManager content)
        {
            _graphicsDevice = graphicsDevice;
            _contentManager = content;

            // Initialize resources needed for the game
            BMDLoader.Instance.SetGraphicsDevice(_graphicsDevice);
            TextureLoader.Instance.SetGraphicsDevice(_graphicsDevice);
            DynamicBufferPool.SetGraphicsDevice(_graphicsDevice);

            Pixel = new Texture2D(_graphicsDevice, 1, 1);
            Pixel.SetData(new[] { Color.White });

            BlackPixel = new Texture2D(_graphicsDevice, 1, 1);
            BlackPixel.SetData(new[] { Color.Black });

            InitializeRenderTargets();

            AlphaRGBEffect = LoadEffect("AlphaRGB");
            FXAAEffect = LoadEffect("FXAA");
            ShadowEffect = LoadEffect("Shadow");
            GammaCorrectionEffect = LoadEffect("GammaCorrection");
            ItemMaterialEffect = LoadEffect("ItemMaterial");
            MonsterMaterialEffect = LoadEffect("MonsterMaterial");
            DynamicLightingEffect = LoadEffect("DynamicLighting");
            BindWorldNoise(DynamicLightingEffect);
            SceneBloomEffect = LoadEffect("SceneBloom");
            HudOrbEffect = LoadEffect("HudOrb");
            GrassShadowEffect = LoadEffect("GrassShadow");
            SceneWaterEffect = LoadEffect("SceneWater");
            ShadowMapRenderer = new ShadowMapRenderer(_graphicsDevice);

            InitializeFXAAEffect();

            AlphaTestEffectUI = new AlphaTestEffect(_graphicsDevice)
            {
                VertexColorEnabled = true,
                Projection = Matrix.CreateOrthographicOffCenter(0, _graphicsDevice.Viewport.Width, _graphicsDevice.Viewport.Height, 0, 0, 1),
                View = Matrix.Identity,
                World = Matrix.Identity,
                ReferenceAlpha = (int)(255 * 0.25f)
            };

            AlphaTestEffect3D = new AlphaTestEffect(_graphicsDevice)
            {
                VertexColorEnabled = true,
                World = Matrix.Identity,
                AlphaFunction = CompareFunction.Greater,
                ReferenceAlpha = (int)(255 * 0.01f)
            };

            BasicEffect3D = new BasicEffect(_graphicsDevice)
            {
                TextureEnabled = true,
                VertexColorEnabled = true,
                World = Matrix.Identity
            };

            BoundingBoxEffect3D = new BasicEffect(_graphicsDevice)
            {
                VertexColorEnabled = true,
                View = Camera.Instance.View,
                Projection = Camera.Instance.Projection,
                World = Matrix.Identity
            };

            Sprite = new SpriteBatch(_graphicsDevice);
            Font = _contentManager.Load<SpriteFont>(Constants.FONT_NAME);
            if (string.Equals(Constants.FONT_NAME, "Arial", StringComparison.OrdinalIgnoreCase))
            {
                try { SmallFont = _contentManager.Load<SpriteFont>("ArialSmall"); } catch { SmallFont = null; }
                LoadUiFonts();
            }
            MuGame.DiagnosticLog?.Invoke($"GraphicsManager.Init complete: Font='{Constants.FONT_NAME}' loaded={(Font != null)}, AlphaRGB={(AlphaRGBEffect != null)}, FXAA={(FXAAEffect != null)}, DynamicLighting={(DynamicLightingEffect != null)}, MainRT={MainRenderTarget?.Width}x{MainRenderTarget?.Height}");
        }

        private static readonly int[] UiFontSizes = { 9, 10, 11, 13, 15, 17, 19, 22, 26, 30, 35, 42 };
        private SpriteFont[] _uiFonts;
        public SpriteFont SmallFont { get; private set; }
        internal IReadOnlyDictionary<string, string> EffectLoadErrors => _effectLoadErrors;
        private readonly Dictionary<string, string> _effectLoadErrors = new();

        private void LoadUiFonts()
        {
            try
            {
                var fonts = new SpriteFont[UiFontSizes.Length];
                for (int i = 0; i < UiFontSizes.Length; i++)
                    fonts[i] = _contentManager.Load<SpriteFont>("ArialUi" + UiFontSizes[i]);
                _uiFonts = fonts;
            }
            catch
            {
                // On iOS PrebuiltContent currently bundles Arial.xnb only; fall back gracefully.
                _uiFonts = null;
            }
        }

        public static SpriteFont GetUiFont(float desiredSize, out float scale)
        {
            const float smallFontSize = 14f;
            var manager = Instance;
            if (manager?._uiFonts != null)
            {
                float uiScale = MathF.Max(0.01f, UiScaler.Scale);
                SpriteFont font = GetScreenFont(desiredSize * uiScale, out float pixelScale);
                scale = pixelScale / uiScale;
                return font;
            }

            if (desiredSize <= smallFontSize && manager?.SmallFont != null)
            {
                scale = desiredSize / smallFontSize;
                return manager.SmallFont;
            }

            scale = desiredSize / Constants.BASE_FONT_SIZE;
            return manager?.Font;
        }

        public static SpriteFont GetScreenFont(float pixelSize, out float scale)
        {
            var manager = Instance;
            if (manager?._uiFonts != null)
            {
                int best = 0;
                float bestDiff = MathF.Abs(pixelSize - UiFontSizes[0]);
                for (int i = 1; i < UiFontSizes.Length; i++)
                {
                    float diff = MathF.Abs(pixelSize - UiFontSizes[i]);
                    if (diff < bestDiff) { bestDiff = diff; best = i; }
                }
                scale = pixelSize / UiFontSizes[best];
                return manager._uiFonts[best];
            }

            scale = pixelSize / Constants.BASE_FONT_SIZE;
            return manager?.Font;
        }

        private void InitializeFXAAEffect()
        {
            FXAAEffect?.Parameters["Resolution"]?.SetValue(new Vector2(_graphicsDevice.Viewport.Width, _graphicsDevice.Viewport.Height));
        }


        public void UpdateRenderScale()
        {
            if (_graphicsDevice == null)
                return;

            // Dispose old render targets
            MainRenderTarget?.Dispose();
            MainRenderTarget = null;
            TempTarget1?.Dispose();
            TempTarget2?.Dispose();
            EffectRenderTarget?.Dispose();
            EffectRenderTarget = null;

            // Recreate with new scale
            InitializeRenderTargets();

            // Update UiScaler with new render scale
            var settings = MuGame.AppSettings?.Graphics;
            if (settings != null)
            {
                int actualWidth = Math.Max(1, _graphicsDevice.PresentationParameters.BackBufferWidth);
                int actualHeight = Math.Max(1, _graphicsDevice.PresentationParameters.BackBufferHeight);
                UiScaler.Configure(
                    actualWidth,
                    actualHeight,
                    settings.UiVirtualWidth,
                    settings.UiVirtualHeight,
                    UiScaler.Mode);
            }
        }

        /// <summary>
        /// Gets the appropriate SamplerState based on quality settings.
        /// </summary>
        public static SamplerState GetQualitySamplerState()
        {
            if (Constants.HIGH_QUALITY_TEXTURES)
            {
                return (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
                    ? SamplerState.LinearClamp
                    : SamplerState.AnisotropicClamp;
            }
            return SamplerState.PointClamp;
        }

        /// <summary>
        /// Gets the appropriate SamplerState for linear sampling based on quality settings.
        /// </summary>
        public static SamplerState GetQualityLinearSamplerState()
        {
            if (Constants.HIGH_QUALITY_TEXTURES && !OperatingSystem.IsIOS() && !OperatingSystem.IsAndroid())
            {
                return SamplerState.AnisotropicClamp;
            }
            return SamplerState.LinearClamp;
        }

        /// <summary>
        /// Gets the appropriate wrap SamplerState for terrain and repeating world textures.
        /// Uses LinearWrap on mobile (safe with POT mipmaps on GLES/Metal) and AnisotropicWrap on desktop.
        /// </summary>
        public static SamplerState GetQualityLinearWrapSamplerState()
        {
            if (Constants.HIGH_QUALITY_TEXTURES && !OperatingSystem.IsIOS() && !OperatingSystem.IsAndroid())
            {
                return SamplerState.AnisotropicWrap;
            }
            return SamplerState.LinearWrap;
        }

        public int ActualMsaaSamples { get; private set; }

        private void InitializeRenderTargets()
        {
            PresentationParameters pp = _graphicsDevice.PresentationParameters;

            int backBufferWidth = Math.Max(1, _graphicsDevice.PresentationParameters.BackBufferWidth);
            int backBufferHeight = Math.Max(1, _graphicsDevice.PresentationParameters.BackBufferHeight);

            int targetWidth = Math.Max(1, (int)MathF.Round(backBufferWidth * Constants.RENDER_SCALE));
            int targetHeight = Math.Max(1, (int)MathF.Round(backBufferHeight * Constants.RENDER_SCALE));

            int requestedSamples = Constants.MSAA_ENABLED ? Math.Max(0, pp.MultiSampleCount) : 0;
            SurfaceFormat renderTargetFormat = requestedSamples > 0 ? SurfaceFormat.Color : pp.BackBufferFormat;

            if (requestedSamples > 0)
            {
                try
                {
                    MainRenderTarget = new RenderTarget2D(_graphicsDevice, targetWidth, targetHeight, false,
                        renderTargetFormat, DepthFormat.Depth24,
                        requestedSamples,
                        RenderTargetUsage.DiscardContents);

                    EffectRenderTarget = new RenderTarget2D(_graphicsDevice, targetWidth, targetHeight, false,
                        renderTargetFormat, DepthFormat.Depth24,
                        requestedSamples,
                        RenderTargetUsage.DiscardContents);

                    ActualMsaaSamples = MainRenderTarget.MultiSampleCount;
                    if (ActualMsaaSamples < 2)
                    {
                        MainRenderTarget.Dispose();
                        EffectRenderTarget.Dispose();
                        ActualMsaaSamples = 0;
                    }
                }
                catch
                {
                    MainRenderTarget?.Dispose();
                    EffectRenderTarget?.Dispose();
                    MainRenderTarget = null;
                    EffectRenderTarget = null;
                    ActualMsaaSamples = 0;
                }
            }
            else
            {
                ActualMsaaSamples = 0;
            }

            if (MainRenderTarget == null || EffectRenderTarget == null)
            {
                Constants.MSAA_ENABLED = false;
                MainRenderTarget = new RenderTarget2D(_graphicsDevice, targetWidth, targetHeight, false,
                    pp.BackBufferFormat, DepthFormat.Depth24,
                    0,
                    RenderTargetUsage.DiscardContents);

                EffectRenderTarget = new RenderTarget2D(_graphicsDevice, targetWidth, targetHeight, false,
                    pp.BackBufferFormat, DepthFormat.Depth24,
                    0,
                    RenderTargetUsage.DiscardContents);
            }

            // Temp targets don't need MSAA
            TempTarget1 = new RenderTarget2D(_graphicsDevice, targetWidth, targetHeight, false,
                SurfaceFormat.Color, DepthFormat.None);
            TempTarget2 = new RenderTarget2D(_graphicsDevice, targetWidth, targetHeight, false,
                SurfaceFormat.Color, DepthFormat.None);
        }

        private void BindWorldNoise(Effect effect)
        {
            var parameter = effect?.Parameters["WorldNoiseTexture"] ?? effect?.Parameters["WorldNoiseSampler"];
            if (parameter == null)
                return;

            if (_worldNoise == null || _worldNoise.IsDisposed || _worldNoise.GraphicsDevice != _graphicsDevice)
            {
                _worldNoise?.Dispose();
                const int size = 512;
                var data = new Color[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float hash = MathF.Sin(x * 127.1f + y * 311.7f) * 43758.5453f;
                        int packed = (int)MathF.Round((hash - MathF.Floor(hash)) * 65025f);
                        data[y * size + x] = new Color(packed / 255, packed % 255, 0, 255);
                    }
                }
                _worldNoise = new Texture2D(_graphicsDevice, size, size, false, SurfaceFormat.Color);
                _worldNoise.SetData(data);
            }

            parameter.SetValue(_worldNoise);
        }

        private Effect LoadEffect(string effectName)
        {
            try
            {
                return _contentManager.Load<Effect>(effectName);
            }
            catch (Exception)
            {
                Console.WriteLine($"{effectName} could not be loaded!");
                return null;
            }
        }

        public void EnsureItemChromeTextures()
        {
            if (_itemChromeTexturesRequested || _graphicsDevice == null)
                return;

            _itemChromeTexturesRequested = true;
            _ = LoadItemChromeTexturesAsync();
        }

        private async Task LoadItemChromeTexturesAsync()
        {
            try
            {
                Task<Texture2D> c1 = LoadRuntimeTextureAsync("Effect/Chrome01.jpg");
                Task<Texture2D> c2 = LoadRuntimeTextureAsync("Effect/Chrome02.jpg");
                Task<Texture2D> s1 = LoadRuntimeTextureAsync("Effect/Shiny01.jpg");
                await Task.WhenAll(c1, c2, s1).ConfigureAwait(false);
                ItemChrome01Texture = c1.Result;
                ItemChrome02Texture = c2.Result;
                ItemShiny01Texture = s1.Result;
            }
            catch
            {
                // Missing textures fall back to BlackPixel cleanly.
            }
        }

        private static async Task<Texture2D> LoadRuntimeTextureAsync(string path)
        {
            try
            {
                return await TextureLoader.Instance.PrepareAndGetTexture(path).ConfigureAwait(false);
            }
            catch
            {
                return null;
            }
        }

        internal void SetItemAnimation(float time)
        {
            if (ItemMaterialEffect == null || _itemTime == time)
                return;

            var parameters = ItemMaterialEffect.Parameters;
            parameters["Time"]?.SetValue(time);
            if (parameters["ItemMotion"] is { } motion)
            {
                float wave = time * 0.1f;
                float wave2 = time * 0.2f;
                float sin2 = MathF.Sin(time * 2f);
                motion.SetValue(new Vector4(
                    wave - MathF.Floor(wave),
                    (wave2 - MathF.Floor(wave2)) * 1.2f - 0.4f,
                    MathF.Cos(time),
                    sin2));
                parameters["ItemPulse"]?.SetValue(new Vector3(
                    MathF.Sin(time * 4f) * 0.15f + 0.6f,
                    sin2 * 0.5f + 0.5f,
                    MathF.Max(0f, MathF.Sin(time) * 0.5f + 0.4f)));
            }
            _itemTime = time;
        }

        public void SwapTargets(ref RenderTarget2D source, ref RenderTarget2D destination)
        {
            source = destination;
            destination = (destination == TempTarget1) ? TempTarget2 : TempTarget1;
        }

        public Texture2D GetPixelTexture()
        {
            if (_pixelTexture == null)
            {
                _pixelTexture = new Texture2D(GraphicsDevice, 1, 1);
                _pixelTexture.SetData(new[] { Color.White });
            }

            return _pixelTexture;
        }

        public void Dispose()
        {
            MainRenderTarget?.Dispose();
            TempTarget1?.Dispose();
            TempTarget2?.Dispose();
            EffectRenderTarget?.Dispose();
            Pixel?.Dispose();
            BlackPixel?.Dispose();
            BlackPixel = null;
            _worldNoise?.Dispose();
            _worldNoise = null;
            ShadowMapRenderer?.Dispose();

            AlphaRGBEffect?.Dispose();
            FXAAEffect?.Dispose();
            ShadowEffect?.Dispose();
            DynamicLightingEffect?.Dispose();
            SceneBloomEffect?.Dispose();
            GrassShadowEffect?.Dispose();
            SceneWaterEffect?.Dispose();
            GroundShadowMask.Dispose();
            ItemMaterialEffect?.Dispose();
            MonsterMaterialEffect?.Dispose();
            AlphaTestEffect3D?.Dispose();
            BoundingBoxEffect3D?.Dispose();
            BasicEffect3D?.Dispose();
            
            // Dispose cached rasterizer states
            foreach (var state in _rasterizerCache.Values)
                state.Dispose();
            _rasterizerCache.Clear();
        }
        
        /// <summary>
        /// Gets a cached RasterizerState with the specified depth bias and cull mode to avoid per-mesh allocations.
        /// PERFORMANCE: This eliminates expensive RasterizerState creation during rendering.
        /// </summary>
        public static RasterizerState GetCachedRasterizerState(float depthBias, CullMode cullMode, RasterizerState template = null)
        {
            // Normalize depth bias to common values to improve cache hit rate
            float normalizedBias = depthBias == 0f ? 0f : 
                                 Math.Abs(depthBias) < 0.00001f ? -0.00002f : depthBias;
            
            var key = (normalizedBias, cullMode);
            
            if (_rasterizerCache.TryGetValue(key, out var cachedState))
                return cachedState;

            // Create new state and cache it
            var newState = new RasterizerState
            {
                CullMode = cullMode,
                FillMode = template?.FillMode ?? FillMode.Solid,
                DepthBias = normalizedBias,
                SlopeScaleDepthBias = normalizedBias * 0.1f
            };
            
            _rasterizerCache[key] = newState;
            return newState;
        }
    }
}
