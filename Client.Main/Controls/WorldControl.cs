using Client.Data.ATT;
using Client.Data.CAP;
using Client.Data.OBJS;
using Client.Main.Controllers;
using Client.Main.Core.Utilities;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Objects;
using Client.Main.Objects.Effects;
using Client.Main.Objects.Player;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Client.Main.Controls
{
    // Shared helper for reference comparison in comparers
    internal static class ComparerHelper
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int CompareRefs<T>(T a, T b) where T : class
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a is null) return -1;
            if (b is null) return 1;
            return RuntimeHelpers.GetHashCode(a).CompareTo(RuntimeHelpers.GetHashCode(b));
        }
    }

    // Comparers for sorting world objects by depth
    sealed class WorldObjectDepthAsc : IComparer<WorldObject>
    {
        public static readonly WorldObjectDepthAsc Instance = new();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(WorldObject a, WorldObject b)
        {
            int cmp = a.Depth.CompareTo(b.Depth);
            if (cmp != 0) return cmp;

            // Tie-break for deterministic ordering (prevents flicker when many objects share the same depth).
            return a.NetworkId.CompareTo(b.NetworkId);
        }
    }

    sealed class WorldObjectDepthDesc : IComparer<WorldObject>
    {
        public static readonly WorldObjectDepthDesc Instance = new();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(WorldObject a, WorldObject b)
        {
            int cmp = b.Depth.CompareTo(a.Depth);
            if (cmp != 0) return cmp;

            // Tie-break for deterministic ordering (prevents flicker when many objects share the same depth).
            return b.NetworkId.CompareTo(a.NetworkId);
        }
    }

    // Optimized comparer that sorts by Model+Texture first, then depth
    // This minimizes state changes and improves GPU cache coherency
    sealed class WorldObjectBatchOptimizedAsc : IComparer<WorldObject>
    {
        public static readonly WorldObjectBatchOptimizedAsc Instance = new();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(WorldObject a, WorldObject b)
        {
            if (a is ModelObject ma && b is ModelObject mb)
            {
                // Prioritize by texture and blend state to minimize state changes
                int texCmp = ComparerHelper.CompareRefs(ma.GetSortTextureHint(), mb.GetSortTextureHint());
                if (texCmp != 0) return texCmp;

                int blendCmp = ComparerHelper.CompareRefs(ma.BlendState, mb.BlendState);
                if (blendCmp != 0) return blendCmp;

                int modelCmp = ComparerHelper.CompareRefs(ma.Model, mb.Model);
                if (modelCmp != 0) return modelCmp;
            }

            // Then by depth for correct rendering order
            int depthCmp = a.Depth.CompareTo(b.Depth);
            if (depthCmp != 0) return depthCmp;

            return a.NetworkId.CompareTo(b.NetworkId);
        }
    }

    sealed class WorldObjectBatchOptimizedDesc : IComparer<WorldObject>
    {
        public static readonly WorldObjectBatchOptimizedDesc Instance = new();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(WorldObject a, WorldObject b)
        {
            if (a is ModelObject ma && b is ModelObject mb)
            {
                // Prioritize by texture and blend state to minimize state changes
                int texCmp = ComparerHelper.CompareRefs(ma.GetSortTextureHint(), mb.GetSortTextureHint());
                if (texCmp != 0) return texCmp;

                int blendCmp = ComparerHelper.CompareRefs(ma.BlendState, mb.BlendState);
                if (blendCmp != 0) return blendCmp;

                int modelCmp = ComparerHelper.CompareRefs(ma.Model, mb.Model);
                if (modelCmp != 0) return modelCmp;
            }

            // Then by depth (descending) for correct rendering order
            int depthCmp = b.Depth.CompareTo(a.Depth);
            if (depthCmp != 0) return depthCmp;

            return b.NetworkId.CompareTo(a.NetworkId);
        }
    }

    /// <summary>
    /// Base class for rendering and managing world objects in a game scene.
    /// </summary>
    public abstract class WorldControl : GameControl
    {
        internal WorldFrameMetrics FrameMetrics { get; } = new();
        internal string InitializationError { get; set; }
        internal bool IsObjectVisibleInSnapshot(WorldObject obj) => obj != null && obj.Visible;
        // --- Fields & Constants ---
        private static long s_nextWorldInstanceId;
        public long WorldInstanceId { get; } = System.Threading.Interlocked.Increment(ref s_nextWorldInstanceId);
        private int _renderCounter;
        private DepthStencilState _currentDepthState = DepthStencilState.Default;
        private static readonly DepthStencilState DepthStateDefault = DepthStencilState.Default;
        private static readonly DepthStencilState DepthStateDepthRead = DepthStencilState.DepthRead;


        private readonly List<WorldObject> _solidBehind = [];
        private readonly List<WorldObject> _transparentObjects = [];
        private readonly List<WorldObject> _solidInFront = [];
        private readonly List<WalkerObject> _walkers = [];
        private readonly List<PlayerObject> _players = [];
        private readonly List<MonsterObject> _monsters = [];
        private readonly List<DroppedItemObject> _droppedItems = [];
        private readonly Queue<WorldObject> _objectsToInitialize = [];
        private readonly List<WorldObject> _visibleObjects = [];
        internal IReadOnlyList<WorldObject> VisibleObjects => _visibleObjects;
        private bool _dirtyVisibleObjects = true;

        public Dictionary<ushort, WalkerObject> WalkerObjectsById { get; } = [];

        private ILogger _logger = ModelObject.AppLoggerFactory?.CreateLogger<WorldControl>();

        // --- Properties ---

        public string BackgroundMusicPath { get; set; }
        public string AmbientSoundPath { get; set; }

        public TerrainControl Terrain { get; }

        public short WorldIndex { get; private set; }
        public bool IsSunWorld { get; protected set; } = true;

        public bool EnableShadows { get; protected set; } = true;

        public ChildrenCollection<WorldObject> Objects { get; private set; }
        = new ChildrenCollection<WorldObject>(null);
        public IReadOnlyList<WalkerObject> Walkers => _walkers;
        public IReadOnlyList<PlayerObject> Players => _players;
        public IReadOnlyList<MonsterObject> Monsters => _monsters;
        public IReadOnlyList<DroppedItemObject> DroppedItems => _droppedItems;

        public Type[] MapTileObjects { get; } = new Type[Constants.TERRAIN_SIZE];

        public ushort MapId { get; protected set; }

        public new string Name { get; protected set; }

        // --- Constructor ---

        public WorldControl(short worldIndex)
        {
            AutoViewSize = false;
            ViewSize = new(MuGame.Instance.Width, MuGame.Instance.Height);
            WorldIndex = worldIndex;
            if (Constants.SUN_WORLD_INDICES != null && Constants.SUN_WORLD_INDICES.Length > 0)
            {
                IsSunWorld = Array.IndexOf(Constants.SUN_WORLD_INDICES, worldIndex) >= 0;
            }

            var worldInfo = (WorldInfoAttribute)Attribute.GetCustomAttribute(GetType(), typeof(WorldInfoAttribute));
            if (worldInfo != null)
            {
                MapId = worldInfo.MapId;
                Name = worldInfo.DisplayName;
            }

            Controls.Add(Terrain = new TerrainControl { WorldIndex = worldIndex });
            Objects.ControlAdded += OnObjectAdded;
            Objects.ControlRemoved += OnObjectRemoved;

            Camera.Instance.CameraMoved += Camera_Moved;
        }

        private void Camera_Moved(object sender, EventArgs e)
        {
            _dirtyVisibleObjects = true;
        }

        // --- Lifecycle Methods ---

        public override async Task Load()
        {
            await base.Load();

            CreateMapTileObjects();
            Camera.Instance.AspectRatio = GraphicsDevice.Viewport.AspectRatio;

            var worldFolder = $"World{WorldIndex}";
            var dataPath = Constants.DataPath;
            var tasks = new List<Task>();

            // Load camera settings
            var capPath = Path.Combine(dataPath, worldFolder, "Camera_Angle_Position.bmd");
            if (File.Exists(capPath))
            {
                var capReader = new CAPReader();
                var data = await capReader.Load(capPath);
                Camera.Instance.FOV = data.CameraFOV * Constants.FOV_SCALE;
                Camera.Instance.Position = data.CameraPosition;
                Camera.Instance.Target = data.HeroPosition;
            }

            // Load terrain OBJ
            var objPath = Path.Combine(dataPath, worldFolder, $"EncTerrain{WorldIndex}.obj");
            if (File.Exists(objPath))
            {
                var reader = new OBJReader();
                OBJ obj = await reader.Load(objPath);
                foreach (var mapObj in obj.Objects)
                {
                    var instance = WorldObjectFactory.CreateMapTileObject(this, mapObj);
                    if (instance != null) tasks.Add(instance.Load());
                }
            }

            // tasks.Add(Container.Load());
            await Task.WhenAll(tasks);

            // Fill default map music/ambient when the world class does not specify custom paths
            if (string.IsNullOrEmpty(BackgroundMusicPath))
                BackgroundMusicPath = WorldAudioDatabase.GetMusic(MapId);
            if (string.IsNullOrEmpty(AmbientSoundPath))
                AmbientSoundPath = WorldAudioDatabase.GetAmbient(MapId);

            // Play or stop background music
            if (!string.IsNullOrEmpty(BackgroundMusicPath))
                SoundController.Instance.PlayBackgroundMusic(BackgroundMusicPath);
            else
                SoundController.Instance.StopBackgroundMusic();

            // Play or stop ambient sound
            if (!string.IsNullOrEmpty(AmbientSoundPath))
                SoundController.Instance.PlayAmbientSound(AmbientSoundPath);
            else
                SoundController.Instance.StopAmbientSound();
        }

        public override void AfterLoad()
        {
            base.AfterLoad();
        }

        public override void Update(GameTime time)
        {
            base.Update(time);

            if (Status != GameControlStatus.Ready) return;

            if (_objectsToInitialize.Count > 0)
            {
                int initCount = Math.Min(100, _objectsToInitialize.Count);
                for (int i = 0; i < initCount; i++)
                {
                    var obj = _objectsToInitialize.Dequeue();
                    obj.Load().ConfigureAwait(false);
                }
            }

            if (_dirtyVisibleObjects)
            {
                _visibleObjects.Clear();

                for (var i = 0; i < Objects.Count; i++)
                {
                    var obj = Objects[i];

                    if (!obj.Visible)
                        continue;

                    if (obj is EffectObject || Camera.Instance.Frustum.Intersects(obj.BoundingBoxWorld))
                        _visibleObjects.Add(obj);
                }

                _dirtyVisibleObjects = false;
            }

            var objects = _visibleObjects;
            Client.Main.Objects.Effects.ItemEffectSystem.BeginUpdate();
            try
            {
                for (int i = objects.Count - 1; i >= 0; i--)
                    objects[i].Update(time);
            }
            finally
            {
                Client.Main.Objects.Effects.ItemEffectSystem.EndUpdate(time);
            }
        }

        private Graphics.SceneBloom _worldGlow;
        private bool _worldGlowActive;
        private bool _worldGlowFailed;
        private bool? _appliedMapGrade;

        /// <summary>False for worlds that opt out of world bloom/grade.</summary>
        protected virtual bool UsesWorldGlow => true;

        internal bool WorldGlowEnabled =>
            UsesWorldGlow &&
            !_worldGlowFailed &&
            Constants.ENABLE_WORLD_BLOOM &&
            Graphics.SceneBloom.IsAvailable;

        /// <summary>Glow and color grade used for this world (defaults apply to all 110 worlds).</summary>
        internal Graphics.SceneBloom WorldGlow
        {
            get
            {
                if (_worldGlow == null)
                {
                    _worldGlow = new Graphics.SceneBloom
                    {
                        Threshold = 0.78f,
                        Knee = 0.22f,
                        Sharpen = 0.25f,
                    };
                    ApplyWorldGrade(_worldGlow);
                }

                return _worldGlow;
            }
        }

        /// <summary>Per-world tuning of the gameplay glow and color grade.</summary>
        protected virtual void ConfigureWorldGlow(Graphics.SceneBloom glow)
        {
        }

        private void ApplyWorldGrade(Graphics.SceneBloom glow)
        {
            bool mapGrade = Constants.ENABLE_MAP_COLOR_GRADE;
            if (_appliedMapGrade == mapGrade)
                return;
            _appliedMapGrade = mapGrade;

            glow.Tint = Vector3.One;
            glow.Saturation = 1.06f;
            glow.Contrast = 1.04f;
            glow.Lift = Vector3.Zero;
            glow.Vignette = 0.22f;
            if (mapGrade)
                ConfigureWorldGlow(glow);
        }

        private Graphics.ScreenSpaceAO _ssao;

        private void BeginWorldGlow()
        {
            if (_worldGlowActive)
                EndWorldGlow();

            if (!WorldGlowEnabled)
                return;

            var glow = WorldGlow;
            glow.Intensity = Constants.ENABLE_WORLD_BLOOM ? 0.42f : 0f;
            ApplyWorldGrade(glow);

            glow.AmbientOcclusion = null;
            glow.AmbientOcclusionStrength = 0f;
            if (Constants.ENABLE_SSAO && Constants.SSAO_STRENGTH > 0.001f && GraphicsDevice != null)
            {
                _ssao ??= new Graphics.ScreenSpaceAO();
                int sceneW = GraphicsManager.Instance?.MainRenderTarget?.Width ?? GraphicsDevice.Viewport.Width;
                int sceneH = GraphicsManager.Instance?.MainRenderTarget?.Height ?? GraphicsDevice.Viewport.Height;
                if (_ssao.Render(this, sceneW, sceneH) && _ssao.Texture != null)
                {
                    glow.AmbientOcclusion = _ssao.Texture;
                    glow.AmbientOcclusionStrength = _ssao.EffectiveStrength;
                }
            }

            _worldGlowActive = glow.Begin(GraphicsDevice, Color.Black);
        }

        private void EndWorldGlow()
        {
            if (!_worldGlowActive)
                return;

            _worldGlowActive = false;
            try
            {
                _worldGlow?.End(GraphicsDevice);
            }
            catch (Exception ex)
            {
                _worldGlowFailed = true;
                MuGame.DiagnosticException?.Invoke("WorldControl.EndWorldGlow", ex);
                _logger?.LogWarning(ex, "SceneBloom.End failed; disabling world glow for this world.");
                _worldGlow?.Dispose();
                _worldGlow = null;
            }
        }

        /// <summary>Ground-hugging height fog preset for this world (<see cref="Graphics.HeightFogPreset.None"/> = off).</summary>
        public virtual Graphics.HeightFogPreset HeightFog => Graphics.HeightFogPreset.None;

        /// <summary>Target color that distance fog blends toward at the far edge of this world.</summary>
        protected virtual Color FogClearColor => Color.Black;
        public virtual Color SceneClearColor => FogClearColor;

        private void ApplyWorldFogForFrame()
        {
            var cam = Camera.Instance;
            if (cam == null)
                return;

            Graphics.WorldFog.DistanceFogEnabled = Constants.DISTANCE_FOG_ENABLED && this is WalkableWorldControl;
            Graphics.WorldFog.DistanceColor = FogClearColor.ToVector3();
            Graphics.WorldFog.Height = HeightFog;
            Graphics.WorldFog.HeightBase = cam.Target.Z - 40f;
            Graphics.WorldFog.SetOnSharedEffects(true);
        }

        public override void Draw(GameTime time)
        {
            if (Status != GameControlStatus.Ready) return;

            ApplyWorldFogForFrame();

            // Build shadow map before any backbuffer drawing so terrain tiles aren't lost
            if (EnableShadows && Constants.ENABLE_SHADOW_MAPPING && GraphicsManager.Instance.ShadowMapRenderer != null)
            {
                GraphicsManager.Instance.ShadowMapRenderer.RenderShadowMap(this);
            }

            BeginWorldGlow();
            bool flushNameplates = false;
            Client.Main.Objects.Effects.ItemEffectSystem.BeginDraw();
            try
            {
                base.Draw(time);
                RenderObjects(time);
                try
                {
                    Client.Main.Objects.Effects.ItemEffectSystem.EndDraw();
                    Client.Main.Objects.Effects.ItemLinkEffect.EndWorldBatch(GraphicsDevice);
                    Client.Main.Objects.Effects.FullSetAuraEffect.EndWorldBatch(GraphicsDevice);
                }
                catch (Exception ex)
                {
                    MuGame.DiagnosticException?.Invoke("WorldControl.ItemEffectSystem", ex);
                    _logger?.LogDebug(ex, "ItemEffectSystem batch draw failed.");
                }
                flushNameplates = true;
            }
            finally
            {
                // Composite bloom/grade before overhead nameplates and UI so text stays crisp.
                EndWorldGlow();
                if (flushNameplates)
                    Helpers.OverheadNameplateRenderer.FlushBatch(GraphicsManager.Instance.Sprite);
            }
        }

        // --- Object Management ---

        public bool IsWalkable(Vector2 position)
        {
            var terrainFlag = Terrain.RequestTerrainFlag((int)position.X, (int)position.Y);
            bool hasNoMove = terrainFlag.HasFlag(TWFlags.NoMove);

            // In Blood Castle, when the event is active (timer started), allow crossing the bridge
            // even if NoMove flag is set (the bridge area is normally blocked until event starts)
            if (hasNoMove && UI.Game.BloodCastleTimeControl.IsEventActive)
            {
                // Check if we're on a Blood Castle map (map IDs 11-17 and 52)
                var charState = MuGame.Network?.GetCharacterState();
                if (charState != null)
                {
                    var mapId = charState.MapId;
                    if ((mapId >= 11 && mapId <= 17) || mapId == 52)
                    {
                        return true; // Allow movement during active Blood Castle event
                    }
                }
            }

            return !hasNoMove;
        }

        public bool IsTileInSafeZone(int tileX, int tileY)
        {
            if (tileX < 0 || tileX >= Constants.TERRAIN_SIZE || tileY < 0 || tileY >= Constants.TERRAIN_SIZE)
                return false;

            return Terrain.RequestTerrainFlag(tileX, tileY).HasFlag(TWFlags.SafeZone);
        }

        private bool IsWalkerBlocking(WalkerObject other, WalkerObject self, bool selfInSafeZone)
        {
            if (other == null || ReferenceEquals(other, self) || other.Hidden)
                return false;

            if (other is MonsterObject monster)
                return !monster.IsDead;

            if (other is NPCObject)
                return true;

            if (other is PlayerObject player)
            {
                if (player.IsDead)
                    return false;

                // In safe zones, players are allowed to stack / pass through each other.
                if (selfInSafeZone)
                    return false;

                int otherTileX = Math.Clamp((int)other.Location.X, 0, Constants.TERRAIN_SIZE - 1);
                int otherTileY = Math.Clamp((int)other.Location.Y, 0, Constants.TERRAIN_SIZE - 1);
                if (IsTileInSafeZone(otherTileX, otherTileY))
                    return false;

                return true;
            }

            return false;
        }

        /// <summary>
        /// Zero-allocation check for continuous movement against NPCs, alive monsters, and non-safe-zone players.
        /// Allows moving outward if the mover is already overlapping an entity so it never gets trapped.
        /// </summary>
        public bool IsBlockedByDynamicEntity(WalkerObject self, float curX, float curY, float nextX, float nextY, float blockRadius = 52f)
        {
            int selfTileX = Math.Clamp((int)(curX / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
            int selfTileY = Math.Clamp((int)(curY / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
            bool selfInSafeZone = IsTileInSafeZone(selfTileX, selfTileY);

            float radiusSq = blockRadius * blockRadius;
            var walkers = _walkers;
            for (int i = 0; i < walkers.Count; i++)
            {
                var other = walkers[i];
                if (!IsWalkerBlocking(other, self, selfInSafeZone))
                    continue;

                float ox = other.Position.X;
                float oy = other.Position.Y;
                if (ox == 0f && oy == 0f)
                {
                    ox = (other.Location.X + 0.5f) * Constants.TERRAIN_SCALE;
                    oy = (other.Location.Y + 0.5f) * Constants.TERRAIN_SCALE;
                }

                float ndx = nextX - ox;
                float ndy = nextY - oy;
                float nextDistSq = ndx * ndx + ndy * ndy;
                if (nextDistSq >= radiusSq)
                    continue;

                // Already overlapping: allow stepping strictly further away to escape.
                float cdx = curX - ox;
                float cdy = curY - oy;
                float curDistSq = cdx * cdx + cdy * cdy;
                if (curDistSq < radiusSq && nextDistSq > curDistSq + 0.001f)
                    continue;

                return true;
            }

            return false;
        }

        /// <summary>
        /// Captures occupied dynamic entity tiles on the main thread for thread-safe A* pathfinding.
        /// Excludes start and goal tiles so attacks/interactions targeting an occupied tile still path cleanly.
        /// </summary>
        public HashSet<Vector2> SnapshotBlockedTiles(WalkerObject self, Vector2 start, Vector2 goal)
        {
            int selfTileX = Math.Clamp((int)start.X, 0, Constants.TERRAIN_SIZE - 1);
            int selfTileY = Math.Clamp((int)start.Y, 0, Constants.TERRAIN_SIZE - 1);
            bool selfInSafeZone = IsTileInSafeZone(selfTileX, selfTileY);

            HashSet<Vector2> blocked = null;
            var walkers = _walkers;
            for (int i = 0; i < walkers.Count; i++)
            {
                var other = walkers[i];
                if (!IsWalkerBlocking(other, self, selfInSafeZone))
                    continue;

                var tile = new Vector2(
                    Math.Clamp((int)other.Location.X, 0, Constants.TERRAIN_SIZE - 1),
                    Math.Clamp((int)other.Location.Y, 0, Constants.TERRAIN_SIZE - 1));

                if (tile == start || tile == goal)
                    continue;

                blocked ??= new HashSet<Vector2>();
                blocked.Add(tile);
            }

            return blocked;
        }

        private void OnObjectAdded(object sender, ChildrenEventArgs<WorldObject> e)
        {
            e.Control.World = this;
            e.Control.HiddenChanged += Object_HiddenChanged;

            TrackObjectType(e.Control);
            if (e.Control is WalkerObject walker &&
                walker.NetworkId != 0 &&
                walker.NetworkId != 0xFFFF)
            {
                if (WalkerObjectsById.TryGetValue(walker.NetworkId, out var existing))
                {
                    if (!ReferenceEquals(existing, walker))
                    {
                        _logger?.LogWarning("Replacing WalkerObject ID {Id:X4} - old: {OldType}, new: {NewType}",
                                           walker.NetworkId, existing.GetType().Name, walker.GetType().Name);
                        existing.Dispose(); // Dispose the old one
                    }
                }
                WalkerObjectsById[walker.NetworkId] = walker; // Always update/add
            }

            _visibleObjects.Add(e.Control);
        }

        private void Object_HiddenChanged(object sender, EventArgs e)
        {
            var obj = sender as WorldObject;
            if (obj.Hidden) _visibleObjects.Remove(obj);
            else _visibleObjects.Add(obj);
        }

        private void OnObjectRemoved(object sender, ChildrenEventArgs<WorldObject> e)
        {
            UntrackObjectType(e.Control);
            if (e.Control is WalkerObject walker &&
                walker.NetworkId != 0 &&
                walker.NetworkId != 0xFFFF)
            {
                if (WalkerObjectsById.TryGetValue(walker.NetworkId, out var storedWalker))
                {
                    // Only remove if it's the same object reference
                    if (ReferenceEquals(storedWalker, walker))
                    {
                        WalkerObjectsById.Remove(walker.NetworkId);
                        _logger?.LogTrace("Removed walker {Id:X4} from dictionary.", walker.NetworkId);
                    }
                    else
                    {
                        _logger?.LogDebug("Walker {Id:X4} removed from Objects but different object in dictionary.", walker.NetworkId);
                    }
                }
            }

            e.Control.HiddenChanged -= Object_HiddenChanged;

            _visibleObjects.Remove(e.Control);
        }

        private void TrackObjectType(WorldObject obj)
        {
            if (obj is WalkerObject walker)
                _walkers.Add(walker);

            if (obj is PlayerObject player)
                _players.Add(player);

            if (obj is MonsterObject monster)
                _monsters.Add(monster);

            if (obj is DroppedItemObject drop)
                _droppedItems.Add(drop);
        }

        private void UntrackObjectType(WorldObject obj)
        {
            if (obj is WalkerObject walker)
                _walkers.Remove(walker);

            if (obj is PlayerObject player)
                _players.Remove(player);

            if (obj is MonsterObject monster)
                _monsters.Remove(monster);

            if (obj is DroppedItemObject drop)
                _droppedItems.Remove(drop);
        }

        public void DebugListWalkers()
        {
            _logger?.LogDebug("=== Walker Debug Info ===");
            _logger?.LogDebug("Objects collection count: {Count}", _walkers.Count);
            _logger?.LogDebug("WalkerObjectsById count: {Count}", WalkerObjectsById.Count);

            foreach (var walker in _walkers)
            {
                _logger?.LogDebug("Objects: {Type} {Id:X4}", walker.GetType().Name, walker.NetworkId);
            }

            foreach (var kvp in WalkerObjectsById)
            {
                _logger?.LogDebug("Dictionary: {Id:X4} -> {Type}", kvp.Key, kvp.Value.GetType().Name);
            }

            if (this is WalkableWorldControl walkable && walkable.Walker != null)
            {
                _logger?.LogDebug("Local player: {Type} {Id:X4}", walkable.Walker.GetType().Name, walkable.Walker.NetworkId);
            }
            _logger?.LogDebug("=== End Walker Debug ===");
        }

        /// <summary>
        /// Attempts to retrieve a walker by its network ID.
        /// Checks local player first, then dictionary, then full Objects search as fallback.
        /// </summary>
        public virtual bool TryGetWalkerById(ushort networkId, out WalkerObject walker)
        {
            // First check: local player in WalkableWorldControl
            if (this is WalkableWorldControl walkable &&
                walkable.Walker?.NetworkId == networkId)
            {
                walker = walkable.Walker;
                return true;
            }

            // Second check: WalkerObjectsById dictionary
            if (WalkerObjectsById.TryGetValue(networkId, out walker))
            {
                return true;
            }

            // Third check: fallback search in tracked walkers list
            for (int i = 0; i < _walkers.Count; i++)
            {
                var candidate = _walkers[i];
                if (candidate != null && candidate.NetworkId == networkId)
                {
                    walker = candidate;
                    if (!WalkerObjectsById.ContainsKey(networkId))
                    {
                        WalkerObjectsById[networkId] = walker;
                        _logger?.LogDebug("Sync fix: Added walker {Id:X4} to dictionary during lookup.", networkId);
                    }
                    return true;
                }
            }

            return false;
        }

        public bool ContainsWalkerId(ushort networkId) =>
            WalkerObjectsById.ContainsKey(networkId);

        public WalkerObject FindWalkerById(ushort networkId) =>
            TryGetWalkerById(networkId, out var walker) ? walker : null;

        public PlayerObject FindPlayerById(ushort networkId)
        {
            for (int i = 0; i < _players.Count; i++)
            {
                var player = _players[i];
                if (player != null && player.NetworkId == networkId)
                    return player;
            }
            return null;
        }

        public DroppedItemObject FindDroppedItemById(ushort networkId)
        {
            for (int i = 0; i < _droppedItems.Count; i++)
            {
                var drop = _droppedItems[i];
                if (drop != null && drop.NetworkId == networkId)
                    return drop;
            }
            return null;
        }

        public MonsterObject FindMonsterById(ushort networkId)
        {
            for (int i = 0; i < _monsters.Count; i++)
            {
                var monster = _monsters[i];
                if (monster != null && monster.NetworkId == networkId)
                    return monster;
            }
            return null;
        }

        /// <summary>
        /// Removes an object from the scene and dictionary if applicable.
        /// </summary>
        public bool RemoveObject(WorldObject obj)
        {
            bool removed = Objects.Remove(obj);
            if (removed && obj is WalkerObject walker &&
                walker.NetworkId != 0 &&
                walker.NetworkId != 0xFFFF)
            {
                WalkerObjectsById.Remove(walker.NetworkId);
            }
            return removed;
        }

        // --- Rendering Helpers ---

        private void RenderObjects(GameTime time)
        {
            _renderCounter = 0;
            _solidBehind.Clear();
            _transparentObjects.Clear();
            _solidInFront.Clear();

            var objects = _visibleObjects;

            for (var i = 0; i < objects.Count; i++)
            {
                var obj = objects[i];

                if (!obj.Visible)
                    continue;

                if (obj is WalkerObject)
                {
                    _solidInFront.Add(obj);
                }
                else if (obj.IsTransparent)
                {
                    _transparentObjects.Add(obj);
                }
                else if (obj.AffectedByTransparency)
                {
                    _solidBehind.Add(obj);
                }
                else
                {
                    _solidInFront.Add(obj);
                }
            }

            // Sort lists
            if (_solidBehind.Count > 1)
                _solidBehind.Sort(Constants.ENABLE_BATCH_OPTIMIZED_SORTING ? WorldObjectBatchOptimizedAsc.Instance : WorldObjectDepthAsc.Instance);

            if (_transparentObjects.Count > 1)
                _transparentObjects.Sort(WorldObjectDepthDesc.Instance);

            if (_solidInFront.Count > 1)
                _solidInFront.Sort(Constants.ENABLE_BATCH_OPTIMIZED_SORTING ? WorldObjectBatchOptimizedAsc.Instance : WorldObjectDepthAsc.Instance);


            // Draws
            ModelObject.ResetDeferredMeshFrameMetrics();
            Graphics.GroundShadowMask.BeginFrame();
            ModelObject.BeginActorShadowBatch();
            try
            {
                DrawListWithSpriteBatchGrouping(_solidBehind, DepthStateDefault, time);
                DrawListWithSpriteBatchGrouping(_transparentObjects, DepthStateDepthRead, time);
                DrawListWithSpriteBatchGrouping(_solidInFront, DepthStateDefault, time);
            }
            finally
            {
                ModelObject.FlushActorShadowBatch(GraphicsDevice);
            }
            if (Camera.Instance != null)
                Graphics.GroundShadowMask.Render(GraphicsDevice, Camera.Instance.Target);

            // Draw post-pass (DrawAfter) — nameplates are batched here and flushed right after EndWorldGlow in Draw()
            Helpers.OverheadNameplateRenderer.BeginBatch();
            DrawAfterPass(_solidBehind, DepthStateDefault, time);
            DrawAfterPass(_transparentObjects, DepthStateDepthRead, time);
            DrawAfterPass(_solidInFront, DepthStateDefault, time);
        }

        private void DrawListWithSpriteBatchGrouping(List<WorldObject> list, DepthStencilState depthState, GameTime time)
        {
            if (list.Count == 0)
                return;

            SetDepthState(depthState);

            bool deferOpaqueActors = ReferenceEquals(depthState, DepthStateDefault) && Constants.ENABLE_DEFERRED_ACTOR_MESH_DRAWS;
            if (deferOpaqueActors)
                ModelObject.BeginDeferredActorMeshDraws();

            var spriteBatch = GraphicsManager.Instance.Sprite;
            Helpers.SpriteBatchScope? scope = null;
            BlendState currentBlend = null;
            SamplerState currentSampler = null;
            DepthStencilState currentBatchDepth = null;

            try
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var obj = list[i];
                    if (obj == null)
                        continue;

                    obj.DepthState = depthState;

                    bool usesSpriteBatch =
                        obj is SpriteObject ||
                        obj is WaterMistParticleSystem ||
                        obj is ElfBuffOrbTrail;

                    if (usesSpriteBatch)
                    {
                        if (deferOpaqueActors)
                            ModelObject.FlushDeferredActorMeshDraws(GraphicsDevice);

                        var blend = obj.BlendState ?? BlendState.AlphaBlend;
                        SamplerState sampler;
                        if (obj is WaterMistParticleSystem || obj is ElfBuffOrbTrail)
                        {
                            sampler = SamplerState.LinearClamp;
                        }
                        else
                        {
                            sampler = ReferenceEquals(blend, BlendState.Additive)
                                ? GraphicsManager.GetQualityLinearSamplerState()
                                : GraphicsManager.GetQualitySamplerState();
                        }
                        // Elf buff orb is rendered in solid-in-front pass for proper owner ordering,
                        // but as additive sprite it must not write depth (quad-shaped occlusion artifacts).
                        var batchDepth =
                            obj is WaterMistParticleSystem ||
                            obj is ElfBuffOrbTrail ||
                            obj is ElfBuffOrbitingLight
                                ? DepthStencilState.DepthRead
                                : depthState;

                        if (scope == null ||
                            !ReferenceEquals(blend, currentBlend) ||
                            !ReferenceEquals(sampler, currentSampler) ||
                            !ReferenceEquals(batchDepth, currentBatchDepth))
                        {
                            scope?.Dispose();
                            scope = new Helpers.SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, blend, sampler, batchDepth);
                            currentBlend = blend;
                            currentSampler = sampler;
                            currentBatchDepth = batchDepth;
                        }

                        obj.Draw(time);
                    }
                    else
                    {
                        scope?.Dispose();
                        scope = null;
                        currentBlend = null;
                        currentSampler = null;
                        currentBatchDepth = null;

                        obj.Draw(time);
                    }

                    obj.RenderOrder = ++_renderCounter;
                }
            }
            finally
            {
                scope?.Dispose();
                if (deferOpaqueActors)
                    ModelObject.EndDeferredActorMeshDraws(GraphicsDevice);
            }
        }

        private void DrawAfterPass(List<WorldObject> list, DepthStencilState state, GameTime time)
        {
            var objCount = list.Count;
            if (objCount == 0) return;
            SetDepthState(state);

            bool deferAdditiveActors = ReferenceEquals(state, DepthStateDefault) && Constants.ENABLE_DEFERRED_ACTOR_MESH_DRAWS;
            if (deferAdditiveActors)
                ModelObject.BeginDeferredActorAfterMeshDraws();

            try
            {
                for (var i = 0; i < objCount; i++)
                    list[i].DrawAfter(time);
            }
            finally
            {
                if (deferAdditiveActors)
                    ModelObject.EndDeferredActorAfterMeshDraws(GraphicsDevice);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void SetDepthState(DepthStencilState state)
        {
            if (_currentDepthState != state)
            {
                GraphicsDevice.DepthStencilState = state;
                _currentDepthState = state;
            }
        }

        // Fast path for loops where camera info is already cached
        private static bool IsObjectInView(WorldObject obj, Vector2 cam2, float maxDistSq, BoundingFrustum frustum)
        {
            var pos3 = obj.WorldPosition.Translation;
            var obj2 = new Vector2(pos3.X, pos3.Y);
            if (Vector2.DistanceSquared(cam2, obj2) > maxDistSq)
                return false;

            return frustum != null && frustum.Contains(obj.BoundingBoxWorld) != ContainmentType.Disjoint;
        }


        // --- Map Tile Initialization ---

        protected virtual void CreateMapTileObjects()
        {
            var defaultType = typeof(MapTileObject);
            for (int i = 0; i < MapTileObjects.Length; i++)
                MapTileObjects[i] = defaultType;
        }

        // --- Disposal ---

        public override void Dispose()
        {
            var sw = Stopwatch.StartNew();

            // Silence looping object sounds tied to the previous map before releasing its objects
            SoundController.Instance.StopAllManagedLoops();

            // Dispose and remove all objects except the local player without allocating a snapshot array
            for (int i = Objects.Count - 1; i >= 0; i--)
            {
                var obj = Objects[i];
                if (this is WalkableWorldControl wc &&
                    obj is PlayerObject player &&
                    wc.Walker == player)
                    continue;

                RemoveObject(obj);
                obj.Dispose();
            }

            Objects.Clear();
            WalkerObjectsById.Clear();
            _walkers.Clear();
            _players.Clear();
            _monsters.Clear();
            _droppedItems.Clear();

            sw.Stop();
            var elapsedObjects = sw.ElapsedMilliseconds;
            sw.Restart();

            _worldGlowActive = false;
            _worldGlow?.Dispose();
            _worldGlow = null;
            _ssao?.Dispose();
            _ssao = null;
            if (Scene?.World == null || ReferenceEquals(Scene.World, this))
            {
                Graphics.WorldFog.Height = Graphics.HeightFogPreset.None;
                Graphics.WorldFog.DistanceFogEnabled = false;
                Graphics.WorldFog.SetOnSharedEffects(false);
                Graphics.GroundShadowMask.Reset();
            }

            base.Dispose();

            sw.Stop();
            var elapsedBase = sw.ElapsedMilliseconds;
            _logger?.LogDebug($"Dispose WorldControl {WorldIndex} - Objects: {elapsedObjects}ms, Base: {elapsedBase}ms");
        }

        public void OnWorldObjectStatusChanged(WorldObject worldObject)
        {
            if (worldObject.Status == GameControlStatus.NonInitialized)
            {
                _objectsToInitialize.Enqueue(worldObject);
            }
        }
    }
}
