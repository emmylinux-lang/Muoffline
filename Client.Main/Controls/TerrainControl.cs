using Client.Data.ATT;
using Client.Data.MAP;
using Client.Main.Controls.Terrain;
using Client.Main.Graphics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Client.Main.Controls
{
    /// <summary>
    /// Manages and coordinates all terrain-related systems, acting as a facade
    /// for loading, rendering, and querying terrain information.
    /// </summary>
    public class TerrainControl : GameControl
    {
        internal IReadOnlyList<DynamicLightSnapshot> VisibleLights => System.Array.Empty<DynamicLightSnapshot>();
        internal int VisibleLightsVersion => 0;
        internal int VisibleLightsLayoutVersion => 0;
        public void RefreshTextures() { }
        internal int LastFrameRegisteredDynamicLights => 0;
        internal int LastFrameActiveDynamicLights => 0;
        internal int LastFrameVisibleDynamicLights => 0;
        internal int LastUploadedDynamicLights => 0;
        internal string DescribeGrassForDiagnostics() => string.Empty;
        internal bool TryFindGrassTile(Microsoft.Xna.Framework.Vector3 origin, float maxRadius, out Microsoft.Xna.Framework.Vector2 tile) { tile = Microsoft.Xna.Framework.Vector2.Zero; return false; }

        public int ApplyAttributeChange(Client.Data.ATT.TWFlags flag, bool remove, System.Collections.Generic.IEnumerable<(int StartX, int StartY, int EndX, int EndY)> areas)
        {
            var walls = _data?.Attributes?.TerrainWall;
            if (walls == null)
                return 0;

            int changed = 0;
            foreach (var (startX, startY, endX, endY) in areas)
            {
                int maxX = System.Math.Min(endX, Constants.TERRAIN_SIZE - 1);
                int maxY = System.Math.Min(endY, Constants.TERRAIN_SIZE - 1);
                for (int y = System.Math.Max(startY, 0); y <= maxY; y++)
                {
                    for (int x = System.Math.Max(startX, 0); x <= maxX; x++)
                    {
                        int index = y * Constants.TERRAIN_SIZE + x;
                        var before = walls[index];
                        var after = remove ? before & ~flag : before | flag;
                        if (after == before)
                            continue;
                        walls[index] = after;
                        changed++;
                    }
                }
            }
            return changed;
        }

        // --- Sub-systems ---
        private TerrainData _data;
        private TerrainLoader _loader;
        private TerrainPhysics _physics;
        private TerrainLightManager _lightManager;
        private WindSimulator _wind;
        private TerrainVisibilityManager _visibility;
        private TerrainRenderer _renderer;
        private GrassRenderer _grassRenderer;

        // --- Public Properties (Facades) ---
        public short WorldIndex { get; set; }
        // Use the opposite of SUN_DIRECTION because the lightmap expects a vector pointing toward the sun.
        public Vector3 LightDirection { get; set; } = Vector3.Normalize(-SunCycleManager.BaseSunDirection);
        public IReadOnlyList<DynamicLight> DynamicLights => _lightManager.DynamicLights;
        public IReadOnlyList<DynamicLightSnapshot> ActiveLights => _lightManager.ActiveLights;
        public int ActiveLightsVersion => _lightManager.ActiveLightsVersion;
        public Texture2D HeightMapTexture => _data?.HeightMapTexture;
        private Dictionary<int, string> _pendingTextureMap = new();
        private bool _replaceTextureMapping;

        public Dictionary<int, string> TextureMappingFiles
        {
            get => _data != null ? _data.TextureMappingFiles : _pendingTextureMap;
            set
            {
                _replaceTextureMapping = true;
                if (_data != null)
                    _data.TextureMappingFiles = value ?? new Dictionary<int, string>();
                else
                    _pendingTextureMap = value ?? new Dictionary<int, string>();
            }
        }

        private float _waterSpeed = 0f;
        private float _distortionAmplitude = 0f;
        private float _distortionFrequency = 0f;
        private float _ambientLight = 0.25f;
        private float _grassBrightness = 2f;
        private Vector2 _waterFlowDirection = Vector2.UnitX;

        public float WaterSpeed
        {
            get => _renderer != null ? _renderer.WaterSpeed : _waterSpeed;
            set
            {
                _waterSpeed = value;
                if (_renderer != null) _renderer.WaterSpeed = value;
            }
        }
        public float DistortionAmplitude
        {
            get => _renderer != null ? _renderer.DistortionAmplitude : _distortionAmplitude;
            set
            {
                _distortionAmplitude = value;
                if (_renderer != null) _renderer.DistortionAmplitude = value;
            }
        }
        public float DistortionFrequency
        {
            get => _renderer != null ? _renderer.DistortionFrequency : _distortionFrequency;
            set
            {
                _distortionFrequency = value;
                if (_renderer != null) _renderer.DistortionFrequency = value;
            }
        }
        public float AmbientLight
        {
            get => _renderer != null ? _renderer.AmbientLight : _ambientLight;
            set
            {
                _ambientLight = value;
                if (_renderer != null) _renderer.AmbientLight = value;
            }
        }
        public float GrassBrightness
        {
            get => _grassRenderer != null ? _grassRenderer.GrassBrightness : _grassBrightness;
            set
            {
                _grassBrightness = value;
                if (_grassRenderer != null) _grassRenderer.GrassBrightness = value;
            }
        }
        public Vector2 WaterFlowDirection
        {
            get => _renderer != null ? _renderer.WaterFlowDirection : _waterFlowDirection;
            set
            {
                _waterFlowDirection = value.LengthSquared() < 1e-4f
                    ? Vector2.UnitX
                    : Vector2.Normalize(value);
                if (_renderer != null) _renderer.WaterFlowDirection = _waterFlowDirection;
            }
        }
        public HashSet<byte> GrassTextureIndices => _grassRenderer.GrassTextureIndices;
        public bool IsGpuTerrainLighting => _renderer?.IsGpuLightingActive == true;
        public bool IsDynamicLightingShaderAvailable => _renderer?.IsDynamicLightingShaderAvailable == true;

        /// <summary>
        /// Configures grass settings for specific world requirements.
        /// This should be called in world's AfterLoad() method.
        /// </summary>
        /// <param name="brightness">Grass brightness multiplier (default: 1.0f)</param>
        /// <param name="textureIndices">Valid texture indices for grass rendering (default: {0})</param>
        public void ConfigureGrass(float brightness = 1f, params byte[] textureIndices)
        {
            var oldBrightness = _grassRenderer.GrassBrightness;
            _grassRenderer.GrassBrightness = brightness;

            if (textureIndices != null && textureIndices.Length > 0)
            {
                _grassRenderer.GrassTextureIndices.Clear();
                foreach (var index in textureIndices)
                {
                    _grassRenderer.GrassTextureIndices.Add(index);
                }
            }

            Console.WriteLine($"[TerrainControl] ConfigureGrass for World{WorldIndex} - Brightness: {oldBrightness:F2} → {brightness:F2}, TextureIndices: [{string.Join(", ", textureIndices ?? new byte[] { 0 })}]");
        }

        /// <summary>
        /// Ensures grass textures are loaded when DRAW_GRASS setting is toggled on.
        /// Call this after changing Constants.DRAW_GRASS from false to true.
        /// </summary>
        public void ReloadGrassIfNeeded()
        {
            _grassRenderer?.EnsureContentLoaded(WorldIndex);
        }
        public TerrainFrameMetrics FrameMetrics { get; } = new TerrainFrameMetrics();

        public void ConfigureDeviasSnow(Client.Main.Configuration.DeviasGroundSnowSettings settings)
        {
            if (WorldIndex != 3 || _renderer == null) return;
            _renderer.Snow?.Dispose();
            _renderer.Snow = settings?.Enabled == true
                ? new DeviasSnowRenderer(GraphicsDevice, _data, _physics, _visibility, settings)
                : null;
            if (_visibility?.LodSteps != null)
            {
                for (int i = 0; i < _visibility.LodSteps.Length; i++)
                    _visibility.LodSteps[i] = settings?.Enabled == true ? 1 : 1 << i;
            }
        }

        public void UpdateDeviasSnow(GameTime time, WalkableWorldControl world)
        {
            _renderer?.Snow?.ResetMetrics();
            _renderer?.Snow?.Update(time, world);
        }

        internal bool HasSnowShadowSurface => _renderer?.Snow != null;
        internal DeviasSnowRenderer SnowShadowSurface => _renderer?.Snow;

        public TerrainControl()
        {
            AutoViewSize = false;
            ViewSize = new Point(MuGame.Instance.Width, MuGame.Instance.Height);
        }

        public override async Task Load()
        {
            _loader = new TerrainLoader(WorldIndex);

            if (_pendingTextureMap.Count > 0 || _replaceTextureMapping)
            {
                _loader.SetTextureMapping(_pendingTextureMap, _replaceTextureMapping);
            }

            _data = await _loader.LoadAsync();
            _pendingTextureMap.Clear();
            _replaceTextureMapping = false;

            if (_data == null)
            {
                Status = Models.GameControlStatus.Error;
                return;
            }

            // Initialize sub-systems in order of dependency
            _lightManager = new TerrainLightManager(_data, this);
            _physics = new TerrainPhysics(_data, _lightManager);
            _wind = new WindSimulator(_data);
            _visibility = new TerrainVisibilityManager(_data);
            _grassRenderer = new GrassRenderer(GraphicsDevice, _data, _physics, _wind, _lightManager)
            {
                GrassBrightness = _grassBrightness
            };
            _renderer = new TerrainRenderer(GraphicsDevice, _data, _visibility, _lightManager, _grassRenderer)
            {
                WorldIndex = this.WorldIndex,
                WaterSpeed = _waterSpeed,
                DistortionAmplitude = _distortionAmplitude,
                DistortionFrequency = _distortionFrequency,
                AmbientLight = _ambientLight,
                WaterFlowDirection = _waterFlowDirection
            };

            // Post-load processing
            _lightManager.CreateTerrainNormals();
            _lightManager.CreateFinalLightmap(LightDirection);
            _renderer.CreateHeightMapTexture();

            // Reset grass to defaults before loading world-specific content
            _grassRenderer.LoadContent(WorldIndex);

            Camera.Instance.AspectRatio = GraphicsDevice.Viewport.AspectRatio;

            await base.Load();
        }

        public override void Update(GameTime time)
        {
            base.Update(time);
            if (Status != Models.GameControlStatus.Ready || _visibility == null)
                return;

            var camPos2D = new Vector2(Camera.Instance.Position.X, Camera.Instance.Position.Y);

            _visibility.Update(camPos2D);
            _lightManager.UpdateActiveLights((float)time.ElapsedGameTime.TotalSeconds);
            _wind.Update(time);
            _renderer.Update(time);
        }

        public override void Draw(GameTime time)
        {
            if (!Visible || Status != Models.GameControlStatus.Ready || _renderer == null || _grassRenderer == null)
                return;

            FrameMetrics.Reset();
            _renderer.Draw(after: false);

            // Aggregate metrics from renderers
            FrameMetrics.DrawCalls = _renderer.DrawCalls + _grassRenderer.Flushes; // Grass flush is a draw call
            FrameMetrics.DrawnTriangles = _renderer.DrawnTriangles + _grassRenderer.DrawnTriangles;
            FrameMetrics.DrawnBlocks = _renderer.DrawnBlocks;
            FrameMetrics.DrawnCells = _renderer.DrawnCells;
            FrameMetrics.GrassFlushes = _grassRenderer.Flushes;

            base.Draw(time);
        }

        public override void DrawAfter(GameTime gameTime)
        {
            if (!Visible || Status != Models.GameControlStatus.Ready || _renderer == null || _grassRenderer == null)
                return;

            _renderer.Draw(after: true);
            base.DrawAfter(gameTime);
        }


        // --- Public Query Methods (Facade) ---
        public int GetHeroTile(float xf, float yf)
        {
            var layer1 = _data != null ? _data.Mapping.Layer1 : null;
            if (layer1 == null || layer1.Length == 0)
                return 0;
            int idx = TerrainPhysics.GetTerrainIndex(xf, yf);
            return (uint)idx < (uint)layer1.Length ? layer1[idx] : 0;
        }
        public TWFlags RequestTerrainFlag(int x, int y) => _physics?.RequestTerrainFlag(x, y) ?? 0f;
        public float RequestTerrainHeight(float xf, float yf) => _physics?.RequestTerrainHeight(xf, yf) ?? 0f;
        public Vector3 EvaluateTerrainLight(float xf, float yf) => _physics?.RequestTerrainLight(xf, yf, AmbientLight) ?? Vector3.Zero;
        public Vector3 EvaluateDynamicLight(Vector2 position) => _lightManager.EvaluateDynamicLight(position);
        public byte GetBaseTextureIndexAt(int x, int y) => _physics.GetBaseTextureIndexAt(x, y);
        public float GetWindValue(int x, int y) => _wind.GetWindValue(x, y);

        /// <summary>
        /// Renders the terrain into the shared shadow map.
        /// </summary>
        public void RenderShadowMap(Effect shadowEffect, Matrix lightViewProjection)
        {
            _renderer?.DrawShadowMap(shadowEffect, lightViewProjection);
        }

        // --- Light Management (Facade) ---
        public void AddDynamicLight(DynamicLight light) => _lightManager.AddDynamicLight(light);
        public void RemoveDynamicLight(DynamicLight light) => _lightManager.RemoveDynamicLight(light);

        /// <summary>
        /// Generates a 256x256 top-down minimap texture from the loaded terrain mapping, tile textures,
        /// heightmap, lightmap, and walkability flags. Orientation matches MiniMapControl (World Y -> U, World X -> V).
        /// </summary>
        public Texture2D CreateMiniMapTexture(GraphicsDevice graphicsDevice)
        {
            if (_data == null || graphicsDevice == null || graphicsDevice.IsDisposed)
                return null;

            const int size = Constants.TERRAIN_SIZE;
            var terrainWall = _data.Attributes?.TerrainWall;
            var layer1 = _data.Mapping.Layer1;
            var layer2 = _data.Mapping.Layer2;
            var alphaLayer = _data.Mapping.Alpha;
            var heightMap = _data.HeightMap;
            var lightMap = _data.FinalLightMap ?? _data.LightData;

            if (terrainWall == null && layer1 == null && heightMap == null)
                return null;

            Color[] tilePalette = BuildMiniMapTilePalette();
            var pixels = new Color[size * size];

            for (int v = 0; v < size; v++)
            {
                int tileX = v;
                for (int u = 0; u < size; u++)
                {
                    int tileY = u;
                    int idx = tileY * size + tileX;

                    TWFlags flags = terrainWall != null && (uint)idx < (uint)terrainWall.Length
                        ? terrainWall[idx]
                        : TWFlags.None;

                    if (flags.HasFlag(TWFlags.NoGround))
                    {
                        pixels[v * size + u] = new Color(10, 13, 18, 255);
                        continue;
                    }

                    // Base blended terrain color from Layer1 / Layer2 / Alpha
                    Color baseColor = new(56, 72, 52);
                    if (layer1 != null && (uint)idx < (uint)layer1.Length)
                    {
                        Color c1 = tilePalette[layer1[idx]];
                        if (layer2 != null && alphaLayer != null && (uint)idx < (uint)layer2.Length && (uint)idx < (uint)alphaLayer.Length)
                        {
                            byte a = alphaLayer[idx];
                            if (a > 0)
                            {
                                Color c2 = tilePalette[layer2[idx]];
                                baseColor = Color.Lerp(c1, c2, a / 255f);
                            }
                            else
                            {
                                baseColor = c1;
                            }
                        }
                        else
                        {
                            baseColor = c1;
                        }
                    }

                    float r = baseColor.R;
                    float g = baseColor.G;
                    float b = baseColor.B;

                    // Modulate gently with terrain lighting so dark dungeons stay legible.
                    if (lightMap != null && (uint)idx < (uint)lightMap.Length)
                    {
                        Color lc = lightMap[idx];
                        float lr = MathHelper.Clamp(0.45f + (lc.R / 255f) * 0.72f, 0.45f, 1.18f);
                        float lg = MathHelper.Clamp(0.45f + (lc.G / 255f) * 0.72f, 0.45f, 1.18f);
                        float lb = MathHelper.Clamp(0.45f + (lc.B / 255f) * 0.72f, 0.45f, 1.18f);
                        r *= lr;
                        g *= lg;
                        b *= lb;
                    }

                    // Height relief shading for hills, ridges, and valleys.
                    if (heightMap != null && (uint)idx < (uint)heightMap.Length)
                    {
                        int xNext = Math.Min(size - 1, tileX + 1);
                        int yNext = Math.Min(size - 1, tileY + 1);
                        float hC = heightMap[idx].R;
                        float hX = heightMap[tileY * size + xNext].R;
                        float hY = heightMap[yNext * size + tileX].R;
                        float slope = ((hX - hC) + (hY - hC)) * 0.85f;
                        float elev = (hC - 60f) * 0.14f;
                        float delta = MathHelper.Clamp(slope + elev, -28f, 34f);
                        r += delta;
                        g += delta;
                        b += delta;
                    }

                    // Water rivers / lakes / oceans stand out clearly.
                    if (flags.HasFlag(TWFlags.Water))
                    {
                        r = MathHelper.Lerp(r, 34f, 0.72f);
                        g = MathHelper.Lerp(g, 118f, 0.72f);
                        b = MathHelper.Lerp(b, 188f, 0.72f);
                    }
                    else if (flags.HasFlag(TWFlags.NoMove))
                    {
                        // Impassable walls/cliffs/obstacles darkened sharply for clear navigation.
                        r *= 0.36f;
                        g *= 0.36f;
                        b *= 0.40f;
                    }
                    else
                    {
                        // Subtle warm boost inside town SafeZone plazas.
                        if (flags.HasFlag(TWFlags.SafeZone))
                        {
                            r = r * 1.10f + 16f;
                            g = g * 1.07f + 14f;
                            b = b * 1.02f + 8f;
                        }

                        // Subtle contour highlight where walkable ground borders walls or voids.
                        if (terrainWall != null && IsNearObstacle(terrainWall, tileX, tileY, size))
                        {
                            r += 18f;
                            g += 17f;
                            b += 14f;
                        }
                    }

                    pixels[v * size + u] = new Color(
                        (byte)Math.Clamp((int)MathF.Round(r), 0, 255),
                        (byte)Math.Clamp((int)MathF.Round(g), 0, 255),
                        (byte)Math.Clamp((int)MathF.Round(b), 0, 255),
                        (byte)255);
                }
            }

            var texture = new Texture2D(graphicsDevice, size, size, false, SurfaceFormat.Color);
            texture.SetData(pixels);
            return texture;
        }

        /// <summary>
        /// Generates a 256x256 monochrome walkability minimap texture (white-gray lines on black background)
        /// from the terrain ATT walkability flags. Orientation matches MiniMapControl (World Y -> U, World X -> V).
        /// </summary>
        public Texture2D CreateWalkabilityMiniMapTexture(GraphicsDevice graphicsDevice)
        {
            if (_data == null || graphicsDevice == null || graphicsDevice.IsDisposed)
                return null;

            var terrainWall = _data.Attributes?.TerrainWall;
            if (terrainWall == null || terrainWall.Length == 0)
                return null;

            const int size = Constants.TERRAIN_SIZE;
            const TWFlags blockedMask = TWFlags.NoMove | TWFlags.NoGround;
            var pixels = new Color[size * size];

            static bool IsWalkableTile(TWFlags[] walls, int x, int y, int mapSize, TWFlags mask)
            {
                if (x < 0 || y < 0 || x >= mapSize || y >= mapSize)
                    return false;
                int index = y * mapSize + x;
                return (uint)index < (uint)walls.Length && (walls[index] & mask) == 0;
            }

            static bool IsSafeTile(TWFlags[] walls, int x, int y, int mapSize, TWFlags mask)
            {
                if (x < 0 || y < 0 || x >= mapSize || y >= mapSize)
                    return false;
                int index = y * mapSize + x;
                if ((uint)index >= (uint)walls.Length)
                    return false;
                TWFlags f = walls[index];
                return (f & mask) == 0 && (f & TWFlags.SafeZone) != 0;
            }

            Color bgBase = new(24, 30, 34, 232);
            Color bgHatch = new(34, 42, 48, 232);
            Color walkableFill = new(16, 22, 26, 238);
            Color safeFill = new(24, 34, 38, 238);
            Color safeEdge = new(96, 122, 128, 245);
            Color diagEdge = new(124, 146, 152, 245);
            Color wallEdge = new(164, 184, 190, 250);

            for (int v = 0; v < size; v++)
            {
                int tileX = v;
                for (int u = 0; u < size; u++)
                {
                    int tileY = u;
                    int idx = tileY * size + tileX;

                    if (!IsWalkableTile(terrainWall, tileX, tileY, size, blockedMask))
                    {
                        bool hatch = ((u + v) & 7) < 2;
                        pixels[v * size + u] = hatch ? bgHatch : bgBase;
                        continue;
                    }

                    bool cardinalBlocked =
                        !IsWalkableTile(terrainWall, tileX - 1, tileY, size, blockedMask) ||
                        !IsWalkableTile(terrainWall, tileX + 1, tileY, size, blockedMask) ||
                        !IsWalkableTile(terrainWall, tileX, tileY - 1, size, blockedMask) ||
                        !IsWalkableTile(terrainWall, tileX, tileY + 1, size, blockedMask);

                    if (cardinalBlocked)
                    {
                        pixels[v * size + u] = wallEdge;
                        continue;
                    }

                    bool diagBlocked =
                        !IsWalkableTile(terrainWall, tileX - 1, tileY - 1, size, blockedMask) ||
                        !IsWalkableTile(terrainWall, tileX + 1, tileY - 1, size, blockedMask) ||
                        !IsWalkableTile(terrainWall, tileX - 1, tileY + 1, size, blockedMask) ||
                        !IsWalkableTile(terrainWall, tileX + 1, tileY + 1, size, blockedMask);

                    if (diagBlocked)
                    {
                        pixels[v * size + u] = diagEdge;
                        continue;
                    }

                    bool isSafe = (uint)idx < (uint)terrainWall.Length && (terrainWall[idx] & TWFlags.SafeZone) != 0;
                    if (isSafe)
                    {
                        bool safeBorder =
                            !IsSafeTile(terrainWall, tileX - 1, tileY, size, blockedMask) ||
                            !IsSafeTile(terrainWall, tileX + 1, tileY, size, blockedMask) ||
                            !IsSafeTile(terrainWall, tileX, tileY - 1, size, blockedMask) ||
                            !IsSafeTile(terrainWall, tileX, tileY + 1, size, blockedMask);

                        pixels[v * size + u] = safeBorder ? safeEdge : safeFill;
                    }
                    else
                    {
                        pixels[v * size + u] = walkableFill;
                    }
                }
            }

            var texture = new Texture2D(graphicsDevice, size, size, false, SurfaceFormat.Color);
            texture.SetData(pixels);
            return texture;
        }

        private static bool IsNearObstacle(TWFlags[] terrainWall, int x, int y, int size)
        {
            const TWFlags obstacleMask = TWFlags.NoMove | TWFlags.NoGround;
            if (x > 0 && (terrainWall[y * size + (x - 1)] & obstacleMask) != 0) return true;
            if (x + 1 < size && (terrainWall[y * size + (x + 1)] & obstacleMask) != 0) return true;
            if (y > 0 && (terrainWall[(y - 1) * size + x] & obstacleMask) != 0) return true;
            if (y + 1 < size && (terrainWall[(y + 1) * size + x] & obstacleMask) != 0) return true;
            return false;
        }

        private Color[] BuildMiniMapTilePalette()
        {
            var palette = new Color[256];
            Color defaultFallback = GetWorldBaseTint(WorldIndex);
            for (int i = 0; i < palette.Length; i++)
                palette[i] = defaultFallback;

            if (_data.TextureMappingFiles != null)
            {
                foreach (var kvp in _data.TextureMappingFiles)
                {
                    if ((uint)kvp.Key < 256)
                        palette[kvp.Key] = GetFallbackTileColor(kvp.Value, defaultFallback);
                }
            }

            var textures = _data.Textures;
            if (textures == null)
                return palette;

            Color[] scratch = null;
            int max = Math.Min(256, textures.Length);
            for (int i = 0; i < max; i++)
            {
                var tex = textures[i];
                if (tex == null || tex.IsDisposed || tex.Width <= 0 || tex.Height <= 0)
                    continue;
                if (tex.Format != SurfaceFormat.Color)
                    continue;

                try
                {
                    int pixelCount = tex.Width * tex.Height;
                    if (scratch == null || scratch.Length < pixelCount)
                        scratch = new Color[pixelCount];

                    tex.GetData(scratch, 0, pixelCount);

                    // Sample up to ~16x16 evenly spaced pixels for fast average color extraction.
                    int stepX = Math.Max(1, tex.Width / 16);
                    int stepY = Math.Max(1, tex.Height / 16);
                    long sumR = 0, sumG = 0, sumB = 0, count = 0;
                    for (int y = 0; y < tex.Height; y += stepY)
                    {
                        int row = y * tex.Width;
                        for (int x = 0; x < tex.Width; x += stepX)
                        {
                            Color c = scratch[row + x];
                            if (c.A < 32)
                                continue;
                            sumR += c.R;
                            sumG += c.G;
                            sumB += c.B;
                            count++;
                        }
                    }

                    if (count > 0)
                    {
                        // Boost slightly so dark textures read crisply on small mobile screens.
                        palette[i] = new Color(
                            (byte)Math.Clamp((int)(sumR / count * 1.15f), 0, 255),
                            (byte)Math.Clamp((int)(sumG / count * 1.15f), 0, 255),
                            (byte)Math.Clamp((int)(sumB / count * 1.15f), 0, 255),
                            (byte)255);
                    }
                }
                catch
                {
                    // Keep semantic fallback color if texture readback is unsupported on the backend.
                }
            }

            return palette;
        }

        private static Color GetWorldBaseTint(short worldIndex)
        {
            return worldIndex switch
            {
                1 => new Color(68, 98, 52),   // Lorencia
                2 => new Color(68, 62, 58),   // Dungeon
                3 => new Color(176, 194, 212),// Devias
                4 => new Color(64, 106, 62),  // Noria
                5 => new Color(118, 88, 62),  // Lost Tower
                7 => new Color(46, 98, 134),  // Atlans
                8 => new Color(166, 138, 94), // Tarkan
                10 => new Color(138, 162, 196), // Icarus
                _ => new Color(78, 88, 76)
            };
        }

        private static Color GetFallbackTileColor(string fileName, Color defaultTint)
        {
            if (string.IsNullOrEmpty(fileName))
                return defaultTint;

            string lower = fileName.ToLowerInvariant();
            if (lower.Contains("water")) return new Color(36, 114, 178);
            if (lower.Contains("snow") || lower.Contains("ice")) return new Color(188, 206, 224);
            if (lower.Contains("sand") || lower.Contains("desert")) return new Color(174, 146, 96);
            if (lower.Contains("lava") || lower.Contains("fire")) return new Color(178, 72, 34);
            if (lower.Contains("grass")) return new Color(66, 106, 52);
            if (lower.Contains("wood")) return new Color(116, 86, 56);
            if (lower.Contains("ground")) return new Color(128, 110, 82);
            if (lower.Contains("rock") || lower.Contains("stone")) return new Color(102, 104, 112);
            return defaultTint;
        }

        public override void Dispose()
        {
            _renderer?.Dispose();
            base.Dispose();
            _data = null; // Allow GC to collect all data
            GC.SuppressFinalize(this);
        }
    }
}
