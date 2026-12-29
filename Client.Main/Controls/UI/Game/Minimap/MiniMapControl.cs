using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Core.Utilities;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Game
{
    public class MiniMapControl : UIControl, IUiTexturePreloadable
    {
        // --- Constants (Adjust as needed) ---
        private const int MAP_DISPLAY_SIZE = 200; // On-screen size of the map view (desktop popup)
        private const float MAP_ROTATION_DEGREES = 0f; // C++ uses 45, set to 0 for simpler start
        private const float PLAYER_ICON_ROTATION_OFFSET_DEGREES = -90f; // Adjust if player icon faces wrong way
        private const float ZOOM_STEP = 1200f;
        private const float ZOOM_STEP_FACTOR = 1.38f;
        private const float MIN_ZOOM = 2000f;
        private const float MAX_ZOOM = 25600f;
        private const float DEFAULT_DESKTOP_ZOOM = 2500f;
        private const float DEFAULT_MOBILE_ZOOM = 8000f;
        private const int TOOLTIP_HOVER_RADIUS_SQ = 10 * 10; // Squared radius for tooltip hover

        // --- Mobile Docked Geometry (computed dynamically at 8% screen width inside safe area) ---
        public const int MOBILE_FRAME_BORDER = 3;
        public const int MOBILE_HEADER_GAP = 2;
        public const int MOBILE_ZOOM_GAP = 2;
        public const int MOBILE_MARGIN_TOP = 8;
        public const int MOBILE_MARGIN_RIGHT = 10;

        private const float MOBILE_HEADER_TEXT_SCALE_REF = 0.62f;
        private const int MOBILE_HEADER_PAD_X = 6;
        private const int MOBILE_TRIANGLE_GAP = 6;

        public readonly struct MobileDockedLayout
        {
            public readonly Rectangle Bounds;
            public readonly Rectangle HeaderRect;
            public readonly Rectangle MapRect;
            public readonly Rectangle ZoomOutRect;
            public readonly Rectangle ZoomInRect;
            public readonly int FrameBorder;
            public readonly int HeaderHeight;

            public MobileDockedLayout(
                Rectangle bounds,
                Rectangle headerRect,
                Rectangle mapRect,
                Rectangle zoomOutRect,
                Rectangle zoomInRect,
                int frameBorder,
                int headerHeight)
            {
                Bounds = bounds;
                HeaderRect = headerRect;
                MapRect = mapRect;
                ZoomOutRect = zoomOutRect;
                ZoomInRect = zoomInRect;
                FrameBorder = frameBorder;
                HeaderHeight = headerHeight;
            }
        }

        private static class MobileTheme
        {
            public static Color HeaderBg => Mobile.MobileHudTheme.MinimapHeaderBg;
            public static readonly Color MapBg = new(24, 30, 34, 232);
            public static readonly Color MapGridLine = new(56, 70, 78, 95);
            public static Color ZoomBtnBg => Mobile.MobileHudTheme.MinimapZoomBg;
            public static Color ZoomBtnBgPressed => Mobile.MobileHudTheme.MinimapZoomBgPressed;
            public static Color ZoomBtnGlyph => Mobile.MobileHudTheme.MinimapZoomGlyph;
            public static Color TextGold => Mobile.MobileHudTheme.GoldText;
            public static Color PlayerDot => Mobile.MobileHudTheme.MinimapPlayerDot;
            public static Color PlayerHalo => Mobile.MobileHudTheme.MinimapPlayerHalo;
            public static readonly Color PlayerDotRing = new(0, 0, 0, 200);
            public static readonly Color NpcDot = new(210, 220, 226, 220);
            public static readonly Color PortalDot = new(120, 198, 255, 235);
        }

        // --- Textures ---
        private static Texture2D _cachedPlayerDotTexture;
        private static Texture2D _cachedDownTriangleTexture;
        private static Texture2D _cachedHeaderRoundedTexture;
        private static Texture2D _cachedZoomBtnRoundedTexture;
        private static Texture2D _cachedZoomBtnBorderTexture;
        private static Texture2D _cachedCircleRingTexture;
        private static GraphicsDevice _cachedMobileUiDevice;

        private const int CircleSegments = 64;
        private const float ExpandedScaleFactor = 1.58f;
        private BasicEffect _circleMapEffect;
        private VertexPositionTexture[] _circleVertices;

        private Texture2D _texMap;
        private bool _ownsMapTexture;
        private Texture2D _texFrameCorner;
        private Texture2D _texFrameLine;
        private Texture2D _texPlayerIcon;
        private Texture2D _texPortalIcon;
        private Texture2D _texNpcIcon;
        private Texture2D _texExitButton;
        private static readonly string[] s_minimapUiTextures =
        {
            "Interface/mini_map_ui_corner.tga",
            "Interface/mini_map_ui_line.jpg",
            "Interface/mini_map_ui_cha.tga",
            "Interface/mini_map_ui_portal.tga",
            "Interface/mini_map_ui_npc.tga",
            "Interface/mini_map_ui_cancel.tga"
        };

        // --- Child Controls ---
        private SpriteControl _playerMarker;
        private SpriteControl _exitButton;
        private LabelControl _tooltipLabel;

        // --- State ---
        private List<MiniMapMarker> _markers = new List<MiniMapMarker>();
        private Dictionary<int, Vector2> _markerScreenPositions = new Dictionary<int, Vector2>(); // Cache screen pos for tooltips
        private float _currentZoom = DEFAULT_DESKTOP_ZOOM; // Represents the size of the map area shown
        private Vector2 _mapTextureSize = Vector2.Zero; // Actual size of the loaded map texture
        private Rectangle _lastMapSourceRect;
        private bool _hasLastMapSourceRect;
        private short _loadedWorldIndex = -1;
        private short _generatedWorldIndex = -1;
        private bool _isLoadingWorld;

        // --- Mobile Docked State (cached strings avoid per-frame allocations) ---
        private bool _mobileDockedMode;
        private bool _isExpanded;
        private bool _wasZoomInPressed;
        private bool _wasZoomOutPressed;
        private bool _wasMapBodyPressed;
        private int? _mapBodyTouchId;
        private Vector2 _mapBodyPressVirtual;
        private Vector2? _moveTargetTile;
        private float _targetPulseTime;
        private int _lastTileX = int.MinValue;
        private int _lastTileY = int.MinValue;
        private short _lastHeaderWorldIndex = -1;
        private string _headerMapName = string.Empty;
        private string _headerCoordsText = "--, --";
        private string _headerTitleText = "Map (--, --)";
        private SpriteFont _cachedHeaderFont;
        private Vector2 _headerTitleRawSize;
        private bool _headerTitleSizeDirty = true;

        // --- References ---
        private GameScene _gameScene; // Reference to the main game scene

        private bool _wasHeaderPressed;

        public bool MobileDockedMode => _mobileDockedMode;
        public bool IsWarpDropdownOpen { get; set; }
        public Func<bool> InputBlocked { get; set; }
        public event Action HeaderPressed;

        public MiniMapControl(GameScene scene)
        {
            _gameScene = scene ?? throw new ArgumentNullException(nameof(scene));

            // Basic setup
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter; // Set alignment to center
            Margin = Margin.Empty; // Reset margins for centering
            AutoViewSize = false;
            Visible = false;
            Interactive = true;

            ViewSize = new Point(MAP_DISPLAY_SIZE + 35 * 2, MAP_DISPLAY_SIZE + 35 * 2);
            ControlSize = ViewSize;
            CreateChildControls();
        }

        /// <summary>
        /// Computes full virtual-space layout for the docked mobile minimap from the 2778x1284 reference screen:
        /// x=2372..2713, header y=37..128, 340x272 map below, and small − / + buttons in the two top corners inside the map.
        /// </summary>
        public static MobileDockedLayout ComputeMobileDockedLayout(Point virtualSize)
            => ComputeMobileDockedLayout(virtualSize, expanded: false);

        public static MobileDockedLayout ComputeMobileDockedLayout(Point virtualSize, bool expanded)
        {
            Vector2 viewSize = virtualSize.ToVector2();
            float y2x = MathF.Max(0.25f, Mobile.MobileHudMetrics.HeightToWidthAspectFactor);

            Rectangle headerRect = Mobile.MobileHudMetrics.RefRect(
                viewSize,
                Mobile.MobileHudMetrics.MiniMapRefX,
                Mobile.MobileHudMetrics.MiniMapHeaderRefY,
                Mobile.MobileHudMetrics.MiniMapRefWidth,
                Mobile.MobileHudMetrics.MiniMapHeaderRefHeight);

            float baseDiameterRef = Mobile.MobileHudMetrics.MiniMapBodyRefHeight * 1.12f; // ~305 on 1284 ref
            float diameterRef = expanded ? baseDiameterRef * ExpandedScaleFactor : baseDiameterRef;
            Vector2 radii = Mobile.MobileHudMetrics.RefCircleRadii(viewSize, diameterRef);
            int mapW = Math.Max(40, (int)MathF.Round(radii.X * 2f));
            int mapH = Math.Max(40, (int)MathF.Round(radii.Y * 2f));

            // Keep the circle right-aligned beneath the header (expands left & down cleanly).
            int gapY = Math.Max(3, (int)MathF.Round(viewSize.Y * (6f / Mobile.MobileHudMetrics.HudReferenceHeight)));
            int mapX = headerRect.Right - mapW;
            int mapY = headerRect.Bottom + gapY;
            var mapRect = new Rectangle(mapX, mapY, mapW, mapH);

            int zoomH = Math.Max(20, (int)MathF.Round(viewSize.Y * (Mobile.MobileHudMetrics.MiniMapZoomBtnRefSize / Mobile.MobileHudMetrics.HudReferenceHeight)));
            int zoomW = Math.Max(20, (int)MathF.Round(zoomH * y2x));
            int insetY = Math.Max(2, (int)MathF.Round(viewSize.Y * (Mobile.MobileHudMetrics.MiniMapZoomBtnRefInset / Mobile.MobileHudMetrics.HudReferenceHeight)));
            int insetX = Math.Max(2, (int)MathF.Round(insetY * y2x));

            // Tuck - and + buttons cleanly along the upper corners beside the circle rim.
            var zoomOutRect = new Rectangle(mapRect.X + insetX, mapRect.Y + insetY, zoomW, zoomH);
            var zoomInRect = new Rectangle(mapRect.Right - insetX - zoomW, mapRect.Y + insetY, zoomW, zoomH);

            Rectangle bounds = Rectangle.Union(headerRect, mapRect);
            return new MobileDockedLayout(bounds, headerRect, mapRect, zoomOutRect, zoomInRect, frameBorder: 1, headerRect.Height);
        }

        /// <summary>
        /// Computes the virtual-space bounding rectangle for the docked mobile minimap at the top-right corner.
        /// </summary>
        public static Rectangle ComputeMobileDockedBounds(Point virtualSize)
        {
            return ComputeMobileDockedLayout(virtualSize, expanded: false).Bounds;
        }

        /// <summary>
        /// Docks the minimap permanently in the top-right corner with a compact header showing map name and coordinates.
        /// </summary>
        public void ConfigureMobileDockedMode()
        {
            _mobileDockedMode = true;
            _currentZoom = DEFAULT_MOBILE_ZOOM;
            Align = ControlAlign.None;
            Margin = Margin.Empty;
            AutoViewSize = false;
            ApplyMobileDockedPosition();

            if (_exitButton != null)
            {
                _exitButton.Visible = false;
                _exitButton.Interactive = false;
            }

            if (_tooltipLabel != null)
                _tooltipLabel.Visible = false;

            Visible = true;
            UpdateHeaderState();

            if (_gameScene?.World != null && _loadedWorldIndex != _gameScene.World.WorldIndex && !_isLoadingWorld)
                _ = LoadContentForWorld(_gameScene.World.WorldIndex);
        }

        private void ApplyMobileDockedPosition()
        {
            Rectangle bounds = ComputeMobileDockedLayout(UiScaler.VirtualSize, _isExpanded).Bounds;
            X = bounds.X;
            Y = bounds.Y;
            ViewSize = new Point(bounds.Width, bounds.Height);
            ControlSize = ViewSize;
        }

        public bool ContainsScreenPoint(Vector2 screenPoint)
        {
            if (!Visible)
                return false;

            Vector2 vPos = Client.Main.Controls.UI.Mobile.VirtualJoystickControl.ScreenToVirtual(screenPoint);
            if (_mobileDockedMode)
            {
                var layout = ComputeMobileDockedLayout(UiScaler.VirtualSize, _isExpanded);
                if (layout.HeaderRect.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                    return true;
                if (!IsWarpDropdownOpen)
                {
                    if (layout.ZoomInRect.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)) ||
                        layout.ZoomOutRect.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                        return true;
                    Vector2 c = new(layout.MapRect.X + layout.MapRect.Width * 0.5f, layout.MapRect.Y + layout.MapRect.Height * 0.5f);
                    return Mobile.MobileHudMetrics.ContainsEllipse(vPos, c, layout.MapRect.Width * 0.5f, layout.MapRect.Height * 0.5f);
                }
                return false;
            }
            return DisplayRectangle.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y));
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            if (_mobileDockedMode)
                ApplyMobileDockedPosition();
        }

        public IEnumerable<string> GetPreloadTexturePaths() => s_minimapUiTextures;

        private void CreateChildControls()
        {
            // Player Marker (fixed in the center)
            _playerMarker = new SpriteControl
            {
                Name = "PlayerMarker",
                TexturePath = "Interface/mini_map_ui_cha.tga", // Initial texture path
                TileWidth = 12, // From C++ RenderImage call
                TileHeight = 12,
                BlendState = BlendState.AlphaBlend,
                Interactive = false,
                Visible = true // Always visible when map is visible
            };
            // We don't add player marker to Controls, drawn manually

            // Exit Button
            _exitButton = new SpriteControl
            {
                Name = "ExitButton",
                TexturePath = "Interface/mini_map_ui_cancel.tga", // Initial texture path
                TileWidth = 30, // From C++ SetBtnPos
                TileHeight = 25,
                BlendState = BlendState.AlphaBlend,
                Interactive = true,
                Visible = true
            };
            _exitButton.Click += (s, e) => Hide();
            Controls.Add(_exitButton);

            // Tooltip Label
            _tooltipLabel = new LabelControl
            {
                Name = "Tooltip",
                Visible = false,
                BackgroundColor = Color.Black * 0.7f,
                TextColor = Color.White,
                FontSize = 10f,
                Padding = new Margin { Left = 3, Right = 3, Top = 1, Bottom = 1 },
                BorderColor = Color.Gray,
                BorderThickness = 1,
                UseManualPosition = true // We position it manually
            };
            Controls.Add(_tooltipLabel); // Add so it gets drawn
        }

        private void DisposeOwnedMapTexture()
        {
            if (_ownsMapTexture && _texMap != null)
            {
                _texMap.Dispose();
            }
            _ownsMapTexture = false;
            _texMap = null;
            _mapTextureSize = Vector2.Zero;
            _hasLastMapSourceRect = false;
        }

        private bool TryGenerateTerrainMiniMap()
        {
            if (_gameScene?.World is not WalkableWorldControl walkableWorld)
                return false;

            var terrain = walkableWorld.Terrain;
            if (terrain == null || terrain.Status != GameControlStatus.Ready)
                return false;

            GraphicsDevice gd = GraphicsManager.Instance?.GraphicsDevice;
            if (gd == null || gd.IsDisposed)
                return false;

            Texture2D generated = _mobileDockedMode
                ? terrain.CreateWalkabilityMiniMapTexture(gd)
                : terrain.CreateMiniMapTexture(gd);
            if (generated == null)
                return false;

            DisposeOwnedMapTexture();
            _texMap = generated;
            _ownsMapTexture = true;
            _mapTextureSize = new Vector2(generated.Width, generated.Height);
            _generatedWorldIndex = walkableWorld.WorldIndex;
            return true;
        }

        private static string ResolveMiniMapFilePath(short worldIndex)
        {
            string worldDir = Path.Combine(Constants.DataPath, $"World{worldIndex}");
            if (!Directory.Exists(worldDir))
                return null;

            string[] candidates =
            {
                "mini_map.tga",
                "mini_map.ozj",
                "mini_map.ozt",
                "minimap.tga",
                "minimap.ozj",
                "minimap.ozt"
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                string actual = Utils.GetActualPath(Path.Combine(worldDir, candidates[i]));
                if (!string.IsNullOrEmpty(actual) && File.Exists(actual))
                {
                    return Path.GetRelativePath(Constants.DataPath, actual);
                }
            }

            return null;
        }

        private static async Task<Texture2D> TryLoadUiTextureAsync(string path)
        {
            try
            {
                return await TextureLoader.Instance.PrepareAndGetTexture(path);
            }
            catch
            {
                return null;
            }
        }

        public async Task LoadContentForWorld(short worldIndex)
        {
            _isLoadingWorld = true;
            _loadedWorldIndex = worldIndex;
            _generatedWorldIndex = -1;
            DisposeOwnedMapTexture();

            try
            {
                if (_mobileDockedMode)
                {
                    // Mobile docked minimap always uses walkability data (white-gray lines on black).
                    TryGenerateTerrainMiniMap();
                }
                else
                {
                    // 1. Try loading authored mini_map texture (case-insensitive)
                    string relativePath = ResolveMiniMapFilePath(worldIndex);
                    if (!string.IsNullOrEmpty(relativePath))
                    {
                        try
                        {
                            var loaded = await TextureLoader.Instance.PrepareAndGetTexture(relativePath);
                            if (loaded != null)
                            {
                                _texMap = loaded;
                                _ownsMapTexture = false;
                                _mapTextureSize = new Vector2(loaded.Width, loaded.Height);
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[MiniMap] Failed to load '{relativePath}' for World {worldIndex}: {ex.Message}");
                        }
                    }

                    // 2. Fall back to generating a real top-down map directly from terrain data
                    if (_texMap == null)
                    {
                        TryGenerateTerrainMiniMap();
                    }
                }

                // 3. Load optional UI textures individually so missing icons never clear _texMap
                if (_texFrameCorner == null)
                    _texFrameCorner = await TryLoadUiTextureAsync("Interface/mini_map_ui_corner.tga");
                if (_texFrameLine == null)
                    _texFrameLine = await TryLoadUiTextureAsync("Interface/mini_map_ui_line.jpg");
                if (_texPlayerIcon == null)
                    _texPlayerIcon = await TryLoadUiTextureAsync("Interface/mini_map_ui_cha.tga");
                if (_texPortalIcon == null)
                    _texPortalIcon = await TryLoadUiTextureAsync("Interface/mini_map_ui_portal.tga");
                if (_texNpcIcon == null)
                    _texNpcIcon = await TryLoadUiTextureAsync("Interface/mini_map_ui_npc.tga");
                if (_texExitButton == null)
                    _texExitButton = await TryLoadUiTextureAsync("Interface/mini_map_ui_cancel.tga");

                // 4. Assign textures to controls
                _playerMarker.SetTexture(_texPlayerIcon);
                _exitButton.SetTexture(_texExitButton);

                // 5. Load Marker Data
                LoadSimulatedMarkerData(worldIndex);

                // 6. Update Layout
                UpdateLayout();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MiniMap] Error loading content for World {worldIndex}: {ex.Message}");
            }
            finally
            {
                _isLoadingWorld = false;
            }
        }

        // Helper to set texture and update view size for SpriteControl
        private void SetTexture(SpriteControl control, Texture2D texture)
        {
            control?.SetTexture(texture); // Assuming SpriteControl has such a method or handles it via TexturePath
            if (control != null && texture != null)
            {
                // Optionally resize based on texture if needed, but buttons have fixed TileWidth/Height
            }
        }

        private void LoadSimulatedMarkerData(short worldIndex)
        {
            _markers.Clear();
            int idCounter = 0;

            // Example Data (Add more worlds as needed)
            switch (worldIndex)
            {
                case 1: // Lorencia
                    _markers.Add(new MiniMapMarker { ID = idCounter++, Kind = MiniMapMarkerKind.NPC, Location = new Vector2(138, 124), Rotation = 0, Name = "NPC Liaman" });
                    _markers.Add(new MiniMapMarker { ID = idCounter++, Kind = MiniMapMarkerKind.NPC, Location = new Vector2(120, 111), Rotation = 0, Name = "NPC Potion Girl" });
                    _markers.Add(new MiniMapMarker { ID = idCounter++, Kind = MiniMapMarkerKind.Portal, Location = new Vector2(130, 240), Rotation = 0, Name = "-> Noria" });
                    _markers.Add(new MiniMapMarker { ID = idCounter++, Kind = MiniMapMarkerKind.Portal, Location = new Vector2(1, 130), Rotation = 0, Name = "-> Devias" });
                    _markers.Add(new MiniMapMarker { ID = idCounter++, Kind = MiniMapMarkerKind.Portal, Location = new Vector2(143, 4), Rotation = 0, Name = "-> Dungeon" });
                    break;
                case 4: // Noria
                    _markers.Add(new MiniMapMarker { ID = idCounter++, Kind = MiniMapMarkerKind.NPC, Location = new Vector2(173, 125), Rotation = 0, Name = "Elf Lala" });
                    _markers.Add(new MiniMapMarker { ID = idCounter++, Kind = MiniMapMarkerKind.NPC, Location = new Vector2(195, 124), Rotation = 0, Name = "Eo the Craftsman" });
                    _markers.Add(new MiniMapMarker { ID = idCounter++, Kind = MiniMapMarkerKind.NPC, Location = new Vector2(171, 104), Rotation = 0, Name = "Charon" });
                    _markers.Add(new MiniMapMarker { ID = idCounter++, Kind = MiniMapMarkerKind.Portal, Location = new Vector2(192, 244), Rotation = 0, Name = "-> Lorencia" });
                    break;
                case 3: // Devias
                    _markers.Add(new MiniMapMarker { ID = idCounter++, Kind = MiniMapMarkerKind.Portal, Location = new Vector2(228, 243), Rotation = 0, Name = "-> Lorencia" });
                    _markers.Add(new MiniMapMarker { ID = idCounter++, Kind = MiniMapMarkerKind.Portal, Location = new Vector2(3, 19), Rotation = 0, Name = "-> Elbeland" });
                    break;
                    // Add cases for other worlds
            }
        }

        private void UpdateLayout()
        {
            if (_mobileDockedMode)
            {
                ApplyMobileDockedPosition();
                return;
            }

            if (GraphicsDevice == null) return;

            // Main minimap area size
            int frameThickness = 10; // Approximate thickness based on C++ UI texture sizes
            int totalWidth = MAP_DISPLAY_SIZE + frameThickness * 2;
            int totalHeight = MAP_DISPLAY_SIZE + frameThickness * 2;

            ViewSize = new Point(totalWidth, totalHeight);
            ControlSize = ViewSize; // Update control size

            // Re-align based on new size (usually top-right)
            AlignControl();

            // Position exit button (e.g., top-right corner of the frame)
            if (_exitButton != null)
            {
                // Position relative to the MiniMapControl's top-right corner
                _exitButton.X = ViewSize.X - _exitButton.ViewSize.X - frameThickness / 2;
                _exitButton.Y = frameThickness / 2;
            }

            // Player marker is drawn centrally, no layout needed here.
            // Tooltip position is dynamic.
        }

        public void Show()
        {
            if (!Visible)
            {
                if (_texMap == null && _gameScene?.World != null && !_isLoadingWorld)
                {
                    // Attempt to load content if map isn't loaded (e.g., first show)
                    _ = LoadContentForWorld(_gameScene.World.WorldIndex);
                }
                Visible = true;
                BringToFront();
            }
        }

        public void Hide()
        {
            if (_mobileDockedMode)
                return;

            if (Visible)
            {
                Visible = false;
                _tooltipLabel.Visible = false; // Hide tooltip when map closes
            }
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready)
            {
                _tooltipLabel.Visible = false;
                return;
            }

            // Auto-load map texture & markers whenever the player enters a new world.
            if (_gameScene?.World != null && _gameScene.World.WorldIndex != _loadedWorldIndex && !_isLoadingWorld)
            {
                _moveTargetTile = null;
                _ = LoadContentForWorld(_gameScene.World.WorldIndex);
            }

            if (_mobileDockedMode)
            {
                _targetPulseTime += (float)gameTime.ElapsedGameTime.TotalSeconds;
                if (_moveTargetTile.HasValue && _gameScene?.World is WalkableWorldControl wCheck && wCheck.Walker != null)
                {
                    float curX = wCheck.Walker.Position.X / Constants.TERRAIN_SCALE;
                    float curY = wCheck.Walker.Position.Y / Constants.TERRAIN_SCALE;
                    float dist = Vector2.Distance(new Vector2(curX, curY), _moveTargetTile.Value);
                    if (dist <= 2.2f)
                        _moveTargetTile = null;
                }

                ApplyMobileDockedPosition();
                UpdateHeaderState();

                if (_gameScene?.World is WalkableWorldControl ww &&
                    ww.Terrain?.Status == GameControlStatus.Ready &&
                    _generatedWorldIndex != ww.WorldIndex)
                {
                    TryGenerateTerrainMiniMap();
                }

                HandleMobileZoomInput();
                return;
            }

            if (_texMap == null)
            {
                if (_gameScene?.World is WalkableWorldControl ww &&
                    ww.Terrain?.Status == GameControlStatus.Ready &&
                    _generatedWorldIndex != ww.WorldIndex)
                {
                    TryGenerateTerrainMiniMap();
                }

                if (_texMap == null)
                {
                    _tooltipLabel.Visible = false; // Ensure tooltip is hidden if map is not visible/ready
                    return;
                }
            }

            base.Update(gameTime); // Update children (exit button)

            HandleInput();
            UpdateTooltips();
        }

        private void UpdateHeaderState()
        {
            bool changed = false;
            var world = _gameScene?.World;
            if (world != null)
            {
                string worldName = world.Name;
                if (world.WorldIndex != _lastHeaderWorldIndex || (string.IsNullOrEmpty(_headerMapName) && !string.IsNullOrEmpty(worldName)))
                {
                    _lastHeaderWorldIndex = world.WorldIndex;
                    _headerMapName = !string.IsNullOrEmpty(worldName) ? worldName : $"Map {world.WorldIndex}";
                    changed = true;
                }
            }
            else if (string.IsNullOrEmpty(_headerMapName))
            {
                _headerMapName = "Map";
                changed = true;
            }

            if (world is WalkableWorldControl walkable && walkable.Walker != null)
            {
                int tileX = Math.Clamp((int)(walkable.Walker.Position.X / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
                int tileY = Math.Clamp((int)(walkable.Walker.Position.Y / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
                if (tileX != _lastTileX || tileY != _lastTileY)
                {
                    _lastTileX = tileX;
                    _lastTileY = tileY;
                    _headerCoordsText = $"{tileX}, {tileY}";
                    changed = true;
                }
            }
            else if (_lastTileX != int.MinValue || _lastTileY != int.MinValue)
            {
                _lastTileX = int.MinValue;
                _lastTileY = int.MinValue;
                _headerCoordsText = "--, --";
                changed = true;
            }

            if (changed)
            {
                _headerTitleText = $"{_headerMapName}  ({_headerCoordsText})";
                _headerTitleSizeDirty = true;
            }
        }

        private static bool IsInsideMapCircle(Vector2 vPos, Rectangle mapRect)
        {
            Vector2 center = new(mapRect.X + mapRect.Width * 0.5f, mapRect.Y + mapRect.Height * 0.5f);
            return Mobile.MobileHudMetrics.ContainsEllipse(vPos, center, mapRect.Width * 0.5f, mapRect.Height * 0.5f);
        }

        private void HandleMobileZoomInput()
        {
            if (TextFieldControl.ShouldBlockGameTouch || InputBlocked?.Invoke() == true || Mobile.MobileInputGuard.IsFrameConsumed)
            {
                _wasZoomInPressed = false;
                _wasZoomOutPressed = false;
                _wasHeaderPressed = false;
                _wasMapBodyPressed = false;
                _mapBodyTouchId = null;
                return;
            }

            MobileDockedLayout layout = ComputeMobileDockedLayout(UiScaler.VirtualSize, _isExpanded);
            bool hitZoomIn = false;
            bool hitZoomOut = false;
            bool hitHeader = false;
            bool hitMapBody = false;
            bool anyFreshOutside = false;
            int? headerTouchId = null;
            int? bodyTouchId = null;
            Vector2 bodyPressPos = _mapBodyPressVirtual;

            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            if (touches.Count > 0)
            {
                for (int t = 0; t < touches.Count; t++)
                {
                    TouchLocation touch = touches[t];
                    if (touch.State != TouchLocationState.Pressed && touch.State != TouchLocationState.Moved)
                        continue;
                    if (Mobile.MobileInputGuard.IsTouchBlocked(touch.Id))
                        continue;

                    Vector2 vPos = Mobile.VirtualJoystickControl.ScreenToVirtual(touch.Position);
                    int px = (int)MathF.Round(vPos.X);
                    int py = (int)MathF.Round(vPos.Y);
                    bool onZoomIn = !IsWarpDropdownOpen && layout.ZoomInRect.Contains(px, py);
                    bool onZoomOut = !IsWarpDropdownOpen && layout.ZoomOutRect.Contains(px, py);
                    bool onHeader = layout.HeaderRect.Contains(px, py);
                    bool onBody = !IsWarpDropdownOpen && !onZoomIn && !onZoomOut && IsInsideMapCircle(vPos, layout.MapRect);

                    if (onZoomIn) hitZoomIn = true;
                    if (onZoomOut) hitZoomOut = true;
                    if (onHeader) { hitHeader = true; headerTouchId = touch.Id; }
                    if (onBody)
                    {
                        hitMapBody = true;
                        bodyTouchId = touch.Id;
                        bodyPressPos = vPos;
                    }
                    else if (_isExpanded && !onZoomIn && !onZoomOut && !onHeader && touch.State == TouchLocationState.Pressed)
                    {
                        anyFreshOutside = true;
                    }
                }
            }
            else if (!Mobile.MobileInputGuard.IsMouseBlocked)
            {
                MouseState mouse = Mouse.GetState();
                if (mouse.LeftButton == ButtonState.Pressed)
                {
                    Vector2 vPos = Mobile.VirtualJoystickControl.ScreenToVirtual(new Vector2(mouse.X, mouse.Y));
                    int px = (int)MathF.Round(vPos.X);
                    int py = (int)MathF.Round(vPos.Y);
                    bool onZoomIn = !IsWarpDropdownOpen && layout.ZoomInRect.Contains(px, py);
                    bool onZoomOut = !IsWarpDropdownOpen && layout.ZoomOutRect.Contains(px, py);
                    bool onHeader = layout.HeaderRect.Contains(px, py);
                    bool onBody = !IsWarpDropdownOpen && !onZoomIn && !onZoomOut && IsInsideMapCircle(vPos, layout.MapRect);

                    if (onZoomIn) hitZoomIn = true;
                    if (onZoomOut) hitZoomOut = true;
                    if (onHeader) hitHeader = true;
                    if (onBody)
                    {
                        hitMapBody = true;
                        bodyPressPos = vPos;
                    }
                    else if (_isExpanded && !onZoomIn && !onZoomOut && !onHeader && !_wasMapBodyPressed && !_wasZoomInPressed && !_wasZoomOutPressed && !_wasHeaderPressed)
                    {
                        anyFreshOutside = true;
                    }
                }
            }

            if (anyFreshOutside && !hitMapBody && !hitZoomIn && !hitZoomOut && !hitHeader)
            {
                _isExpanded = false;
            }

            if (!hitZoomIn && _wasZoomInPressed)
            {
                _currentZoom = Math.Clamp(_currentZoom / ZOOM_STEP_FACTOR, MIN_ZOOM, MAX_ZOOM);
                Mobile.MobileInputGuard.ConsumeFrame(Scene);
            }
            if (!hitZoomOut && _wasZoomOutPressed)
            {
                _currentZoom = Math.Clamp(_currentZoom * ZOOM_STEP_FACTOR, MIN_ZOOM, MAX_ZOOM);
                Mobile.MobileInputGuard.ConsumeFrame(Scene);
            }
            if (!hitHeader && _wasHeaderPressed)
            {
                _isExpanded = false;
                if (headerTouchId.HasValue)
                    Mobile.MobileInputGuard.ConsumeTouchUntilRelease(headerTouchId.Value, Scene);
                else
                    Mobile.MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
                HeaderPressed?.Invoke();
            }
            if (!hitMapBody && _wasMapBodyPressed)
            {
                if (_mapBodyTouchId.HasValue)
                    Mobile.MobileInputGuard.ConsumeTouchUntilRelease(_mapBodyTouchId.Value, Scene);
                else
                    Mobile.MobileInputGuard.ConsumeFrame(Scene);

                if (!_isExpanded)
                {
                    // 1st tap inside the circular minimap: enlarge for easier tile selection.
                    _isExpanded = true;
                }
                else
                {
                    // 2nd tap inside the expanded minimap: auto-walk to the selected tile & mark it.
                    TryAutoMoveFromMapTap(_mapBodyPressVirtual, layout.MapRect);
                }
            }

            _wasZoomInPressed = hitZoomIn;
            _wasZoomOutPressed = hitZoomOut;
            _wasHeaderPressed = hitHeader;
            _wasMapBodyPressed = hitMapBody;
            _mapBodyTouchId = hitMapBody ? bodyTouchId : null;
            if (hitMapBody)
                _mapBodyPressVirtual = bodyPressPos;
        }

        private void TryAutoMoveFromMapTap(Vector2 virtualTapPos, Rectangle mapRect)
        {
            if (!_hasLastMapSourceRect || _mapTextureSize.X <= 0f || _mapTextureSize.Y <= 0f ||
                _lastMapSourceRect.Width <= 0 || _lastMapSourceRect.Height <= 0 ||
                mapRect.Width <= 0 || mapRect.Height <= 0)
            {
                return;
            }

            if (_gameScene?.World is not WalkableWorldControl walkable || walkable.Walker == null)
                return;

            float rx = Math.Clamp((virtualTapPos.X - mapRect.X) / mapRect.Width, 0f, 1f);
            float ry = Math.Clamp((virtualTapPos.Y - mapRect.Y) / mapRect.Height, 0f, 1f);
            float texU = _lastMapSourceRect.X + rx * _lastMapSourceRect.Width;
            float texV = _lastMapSourceRect.Y + ry * _lastMapSourceRect.Height;

            // Exact inverse of DrawMap: World Y -> Texture U, World X -> Texture V.
            float tileX = Math.Clamp((texV / _mapTextureSize.Y) * Constants.TERRAIN_SIZE, 0f, Constants.TERRAIN_SIZE - 1);
            float tileY = Math.Clamp((texU / _mapTextureSize.X) * Constants.TERRAIN_SIZE, 0f, Constants.TERRAIN_SIZE - 1);

            var target = new Vector2(tileX, tileY);
            _moveTargetTile = target;
            walkable.Walker.MoveTo(target, sendToServer: true, usePathfinding: true);
        }

        private void HandleInput()
        {
            // Keyboard
            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) && MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
            {
                Hide();
            }

            // Mouse Wheel for Zoom
            int scrollDelta = MuGame.Instance.UiMouseState.ScrollWheelValue - MuGame.Instance.PrevUiMouseState.ScrollWheelValue;
            if (scrollDelta != 0)
            {
                _currentZoom -= scrollDelta / 120f * ZOOM_STEP; // Divide by 120 (standard wheel delta)
                _currentZoom = Math.Clamp(_currentZoom, MIN_ZOOM, MAX_ZOOM);
            }
        }

        private void UpdateTooltips()
        {
            if (!Visible || !_tooltipLabel.Visible) _tooltipLabel.Visible = false; // Default hide

            Point mousePos = MuGame.Instance.UiMouseState.Position;

            // Check only if mouse is roughly over the map display area
            Rectangle mapScreenRect = GetMapScreenRect();
            if (!mapScreenRect.Contains(mousePos))
            {
                _tooltipLabel.Visible = false;
                return;
            }


            MiniMapMarker hoveredMarker = null;
            float closestDistSq = TOOLTIP_HOVER_RADIUS_SQ;

            foreach (var kvp in _markerScreenPositions)
            {
                int markerId = kvp.Key;
                Vector2 screenPos = kvp.Value;
                float distSq = Vector2.DistanceSquared(mousePos.ToVector2(), screenPos);

                if (distSq < closestDistSq)
                {
                    closestDistSq = distSq;
                    hoveredMarker = null;
                    for (int m = 0; m < _markers.Count; m++)
                    {
                        if (_markers[m].ID == markerId)
                        {
                            hoveredMarker = _markers[m];
                            break;
                        }
                    }
                }
            }

            if (hoveredMarker != null)
            {
                _tooltipLabel.Text = hoveredMarker.Name;
                _tooltipLabel.Visible = true;
                // Position tooltip near mouse
                _tooltipLabel.X = mousePos.X + 10;
                _tooltipLabel.Y = mousePos.Y + 10;
                // Ensure tooltip stays on screen (basic check)
                if (_tooltipLabel.X + _tooltipLabel.ViewSize.X > UiScaler.VirtualSize.X)
                    _tooltipLabel.X = mousePos.X - _tooltipLabel.ViewSize.X - 5;
                if (_tooltipLabel.Y + _tooltipLabel.ViewSize.Y > UiScaler.VirtualSize.Y)
                    _tooltipLabel.Y = mousePos.Y - _tooltipLabel.ViewSize.Y - 5;

                _tooltipLabel.BringToFront(); // Make sure tooltip is drawn over other map elements
            }
            else
            {
                _tooltipLabel.Visible = false;
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready) return;

            var spriteBatch = GraphicsManager.Instance.Sprite;

            if (_mobileDockedMode)
            {
                UpdateHeaderState();
                MobileDockedLayout layout = ComputeMobileDockedLayout(UiScaler.VirtualSize, _isExpanded);
                EnsureMobileUiTextures(GraphicsManager.Instance?.GraphicsDevice);

                if (!IsWarpDropdownOpen)
                {
                    DrawCircularMap(layout.MapRect);

                    using (new SpriteBatchScope(
                        spriteBatch,
                        SpriteSortMode.Deferred,
                        BlendState.AlphaBlend,
                        SamplerState.LinearClamp,
                        DepthStencilState.None,
                        RasterizerState.CullNone,
                        transform: UiScaler.SpriteTransform))
                    {
                        DrawCircularMapMarkersAndPath(spriteBatch, layout.MapRect);
                        DrawPlayerMarker(spriteBatch, layout.MapRect);
                        DrawMobileMapFrame(spriteBatch, layout.MapRect);
                    }
                }

                // Draw header text/arrow and +/- zoom buttons in native actual pixels for crisp Retina rendering.
                using (new SpriteBatchScope(
                    spriteBatch,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.LinearClamp,
                    DepthStencilState.None,
                    RasterizerState.CullNone,
                    null,
                    Matrix.Identity))
                {
                    DrawMobileHeader(spriteBatch, in layout);
                    if (!IsWarpDropdownOpen)
                    {
                        DrawMobileZoomButtons(spriteBatch, in layout);
                    }
                }
            }
            else
            {
                Rectangle destRect = GetMapScreenRect();
                using (new SpriteBatchScope(
                    spriteBatch,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.LinearClamp,
                    DepthStencilState.None,
                    RasterizerState.CullNone,
                    transform: UiScaler.SpriteTransform))
                {
                    DrawMap(spriteBatch, destRect);
                    DrawPlayerMarker(spriteBatch, destRect);
                    DrawFrame(spriteBatch);
                }
                base.Draw(gameTime);
            }
        }

        private Rectangle GetMapScreenRect()
        {
            if (_mobileDockedMode)
            {
                return ComputeMobileDockedLayout(UiScaler.VirtualSize, _isExpanded).MapRect;
            }

            // Calculate the rectangle on the screen where the map itself is displayed
            // This depends on your frame drawing logic. Assuming frame adds 'frameThickness' padding.
            int frameThickness = 10; // Match UpdateLayout calculation
            return new Rectangle(
                DisplayRectangle.X + frameThickness,
                DisplayRectangle.Y + frameThickness,
                MAP_DISPLAY_SIZE,
                MAP_DISPLAY_SIZE);
        }

        private static void EnsureMobileUiTextures(GraphicsDevice device)
        {
            if (device == null || device.IsDisposed)
                return;

            if (_cachedMobileUiDevice == device &&
                _cachedPlayerDotTexture != null && !_cachedPlayerDotTexture.IsDisposed &&
                _cachedDownTriangleTexture != null && !_cachedDownTriangleTexture.IsDisposed &&
                _cachedHeaderRoundedTexture != null && !_cachedHeaderRoundedTexture.IsDisposed &&
                _cachedZoomBtnRoundedTexture != null && !_cachedZoomBtnRoundedTexture.IsDisposed &&
                _cachedZoomBtnBorderTexture != null && !_cachedZoomBtnBorderTexture.IsDisposed &&
                _cachedCircleRingTexture != null && !_cachedCircleRingTexture.IsDisposed)
            {
                return;
            }

            _cachedPlayerDotTexture?.Dispose();
            _cachedDownTriangleTexture?.Dispose();
            _cachedHeaderRoundedTexture?.Dispose();
            _cachedZoomBtnRoundedTexture?.Dispose();
            _cachedZoomBtnBorderTexture?.Dispose();
            _cachedCircleRingTexture?.Dispose();

            _cachedPlayerDotTexture = CreatePlayerDotTexture(device, 128);
            _cachedDownTriangleTexture = CreateDownTriangleTexture(device, 128);
            _cachedHeaderRoundedTexture = Mobile.MobileHudTheme.CreateRoundedRectTexture(
                device, 512, 128, 22f,
                roundTopLeft: true, roundTopRight: true, roundBottomLeft: false, roundBottomRight: false);
            _cachedZoomBtnRoundedTexture = Mobile.MobileHudTheme.CreateRoundedRectTexture(
                device, 128, 128, 22f);
            _cachedZoomBtnBorderTexture = Mobile.MobileHudTheme.CreateRoundedRectBorderTexture(
                device, 128, 128, 22f, 4.5f);
            _cachedCircleRingTexture = CreateCircleRingTexture(device, 256);
            _cachedMobileUiDevice = device;
        }

        private static Texture2D CreateCircleRingTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float outerR = half - 1.5f;
            float thickness = size * 0.032f;
            float innerR = outerR - thickness;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist < innerR - 2f || dist > outerR + 2f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float outerEdge = Math.Clamp(outerR + 0.8f - dist, 0f, 1f);
                    float innerEdge = Math.Clamp(dist - innerR + 0.8f, 0f, 1f);
                    float a = outerEdge * innerEdge;
                    byte v = (byte)Math.Clamp(MathF.Round(a * 255f), 0f, 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            return Mobile.MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreatePlayerDotTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float maxR = half - 0.5f;
            float coreR = size * 0.17f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist > maxR)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    // Soft radial green halo + bright green core, NO white box/ring.
                    float coreA = Math.Clamp(coreR - dist + 1.0f, 0f, 1f);
                    float haloT = Math.Clamp(1f - dist / maxR, 0f, 1f);
                    float haloA = haloT * haloT * 0.55f;
                    float outA = Math.Clamp(coreA + haloA * (1f - coreA), 0f, 1f);

                    float baseR = MathHelper.Lerp(MobileTheme.PlayerHalo.R, MobileTheme.PlayerDot.R, coreA);
                    float baseG = MathHelper.Lerp(MobileTheme.PlayerHalo.G, MobileTheme.PlayerDot.G, coreA);
                    float baseB = MathHelper.Lerp(MobileTheme.PlayerHalo.B, MobileTheme.PlayerDot.B, coreA);

                    pixels[y * size + x] = new Color(
                        (byte)Math.Clamp(MathF.Round(baseR * outA), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(baseG * outA), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(baseB * outA), 0f, 255f),
                        (byte)Math.Clamp(MathF.Round(outA * 255f), 0f, 255f));
                }
            }

            return Mobile.MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private static Texture2D CreateDownTriangleTexture(GraphicsDevice device, int size)
        {
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float topY = size * 0.22f;
            float botY = size * 0.78f;
            float triH = botY - topY;
            float maxHalfW = size * 0.44f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (y < topY - 1f || y > botY + 1f)
                    {
                        pixels[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float t = Math.Clamp((y - topY) / triH, 0f, 1f);
                    float allowedHalfW = maxHalfW * (1f - t);
                    float vAlpha = Math.Clamp(MathF.Min(y - (topY - 0.5f), (botY + 0.5f) - y), 0f, 1f);
                    float hAlpha = Math.Clamp(allowedHalfW - MathF.Abs(x - half) + 0.85f, 0f, 1f);
                    float a = vAlpha * hAlpha;
                    byte v = (byte)Math.Clamp(MathF.Round(a * 255f), 0f, 255f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            }

            return Mobile.MobileHudTheme.CreateMipmappedTexture(device, size, size, pixels);
        }

        private void DrawMobileHeader(SpriteBatch spriteBatch, in MobileDockedLayout layout)
        {
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            SpriteFont font = GraphicsManager.Instance.Font;
            if (pixel == null)
                return;

            Rectangle headerRect = UiScaler.ToActual(layout.HeaderRect);
            float scaleRef = MathF.Max(0.4f, UiScaler.ActualSize.Y / Mobile.MobileHudMetrics.HudReferenceHeight);

            // Dark rounded header, NO gray border.
            if (_cachedHeaderRoundedTexture != null)
                spriteBatch.Draw(_cachedHeaderRoundedTexture, headerRect, MobileTheme.HeaderBg);
            else
                spriteBatch.Draw(pixel, headerRect, MobileTheme.HeaderBg);

            if (font != null)
            {
                if (_headerTitleSizeDirty || !ReferenceEquals(_cachedHeaderFont, font))
                {
                    _cachedHeaderFont = font;
                    _headerTitleRawSize = font.MeasureString(_headerTitleText);
                    _headerTitleSizeDirty = false;
                }

                float padX = MathF.Max(8f, MathF.Round(16f * scaleRef));
                float triGap = MathF.Max(5f, MathF.Round(8f * scaleRef));
                float triSize = MathF.Max(10f, MathF.Round(headerRect.Height * 0.24f));

                float hudFontMul = Math.Clamp(Configuration.GameSettingsStore.Current.HudFontSizePercent / 100f, 0.75f, 1.4f);
                float maxTextW = MathF.Max(20f, headerRect.Width - padX * 2f - triGap - triSize);
                float maxTextH = MathF.Max(12f, headerRect.Height * 0.56f);
                Vector2 rawSize = _headerTitleRawSize;
                float textScale = MathF.Min(
                    (headerRect.Height * 0.44f * hudFontMul) / MathF.Max(rawSize.Y, 1f),
                    MathF.Min(maxTextH / MathF.Max(rawSize.Y, 1f), maxTextW / MathF.Max(rawSize.X, 1f)));
                textScale = Math.Clamp(textScale, 0.30f, 1.45f);

                Vector2 textSize = rawSize * textScale;
                // Left-aligned map name + coords with dropdown arrow right next to it.
                float startX = MathF.Round(headerRect.X + padX);
                Vector2 textPos = new(
                    startX,
                    MathF.Round(headerRect.Y + (headerRect.Height - textSize.Y) * 0.5f));

                float shadowOff = MathF.Max(1f, MathF.Round(1.2f * scaleRef));
                float boldOff = MathF.Max(0.55f, 0.7f * scaleRef);
                spriteBatch.DrawString(font, _headerTitleText, textPos + new Vector2(shadowOff, shadowOff), Color.Black * 0.88f, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(font, _headerTitleText, textPos, MobileTheme.TextGold, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(font, _headerTitleText, textPos + new Vector2(boldOff, 0f), MobileTheme.TextGold, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);

                if (_cachedDownTriangleTexture != null)
                {
                    int triInt = Math.Max(8, (int)MathF.Round(triSize));
                    var triRect = new Rectangle(
                        (int)MathF.Round(startX + textSize.X + triGap),
                        (int)MathF.Round(headerRect.Y + (headerRect.Height - triInt) * 0.5f + 1f * scaleRef),
                        triInt,
                        triInt);
                    spriteBatch.Draw(
                        _cachedDownTriangleTexture,
                        triRect,
                        null,
                        MobileTheme.TextGold,
                        0f,
                        Vector2.Zero,
                        IsWarpDropdownOpen ? SpriteEffects.FlipVertically : SpriteEffects.None,
                        0f);
                }
            }
        }

        private void DrawMobileMapFrame(SpriteBatch spriteBatch, Rectangle mapRect)
        {
            if (_cachedCircleRingTexture == null || _cachedCircleRingTexture.IsDisposed)
                return;

            // Highlight rim subtly when expanded (signals 2nd tap will auto-walk to target).
            Color rimColor = _isExpanded
                ? new Color(255, 224, 128, 240)
                : new Color(205, 186, 138, 215);
            spriteBatch.Draw(_cachedCircleRingTexture, mapRect, rimColor);
        }

        private void DrawCircularMap(Rectangle destRect)
        {
            var gd = GraphicsManager.Instance?.GraphicsDevice;
            if (gd == null || gd.IsDisposed)
                return;

            Texture2D tex = _texMap;
            WalkableWorldControl walkableWorld = null;
            bool hasWorld = tex != null && tex.Width > 0 && tex.Height > 0 &&
                            _gameScene?.World is WalkableWorldControl ww && ww.Walker != null &&
                            (walkableWorld = ww) != null;

            if (!hasWorld)
            {
                _hasLastMapSourceRect = false;
                tex = GraphicsManager.Instance?.Pixel;
                if (tex == null)
                    return;
            }
            else
            {
                var player = walkableWorld.Walker;
                float mapWorldSize = Constants.TERRAIN_SIZE * Constants.TERRAIN_SCALE;
                float playerRelX = Math.Clamp(player.Position.X / mapWorldSize, 0f, 1f);
                float playerRelY = Math.Clamp(player.Position.Y / mapWorldSize, 0f, 1f);

                // World Y -> Texture U (horizontal), World X -> Texture V (vertical).
                float sourceCenterX = playerRelY * _mapTextureSize.X;
                float sourceCenterY = playerRelX * _mapTextureSize.Y;

                // Keep square texel sampling for a true undistorted circular map.
                float zoomSpan = _isExpanded ? _currentZoom * 1.15f : _currentZoom;
                int sourceWidth = Math.Clamp((int)MathF.Round((zoomSpan / mapWorldSize) * _mapTextureSize.X), 1, tex.Width);
                int sourceHeight = Math.Clamp((int)MathF.Round((zoomSpan / mapWorldSize) * _mapTextureSize.Y), 1, tex.Height);

                int srcX = Math.Clamp((int)MathF.Round(sourceCenterX - sourceWidth * 0.5f), 0, Math.Max(0, tex.Width - sourceWidth));
                int srcY = Math.Clamp((int)MathF.Round(sourceCenterY - sourceHeight * 0.5f), 0, Math.Max(0, tex.Height - sourceHeight));

                _lastMapSourceRect = new Rectangle(srcX, srcY, sourceWidth, sourceHeight);
                _hasLastMapSourceRect = true;
            }

            if (_circleMapEffect == null || _circleMapEffect.IsDisposed || _circleMapEffect.GraphicsDevice != gd)
            {
                _circleMapEffect?.Dispose();
                _circleMapEffect = new BasicEffect(gd)
                {
                    TextureEnabled = true,
                    VertexColorEnabled = false,
                    LightingEnabled = false,
                    World = Matrix.Identity,
                    View = Matrix.Identity
                };
            }

            _circleVertices ??= new VertexPositionTexture[CircleSegments * 3];

            Rectangle actualRect = UiScaler.ToActual(destRect);
            float cx = actualRect.X + actualRect.Width * 0.5f;
            float cy = actualRect.Y + actualRect.Height * 0.5f;
            float rx = MathF.Max(1f, actualRect.Width * 0.5f - 1f);
            float ry = MathF.Max(1f, actualRect.Height * 0.5f - 1f);

            float u0 = 0f, v0 = 0f, u1 = 1f, v1 = 1f;
            if (hasWorld)
            {
                u0 = _lastMapSourceRect.X / (float)tex.Width;
                v0 = _lastMapSourceRect.Y / (float)tex.Height;
                u1 = _lastMapSourceRect.Right / (float)tex.Width;
                v1 = _lastMapSourceRect.Bottom / (float)tex.Height;
            }

            float uMid = (u0 + u1) * 0.5f;
            float vMid = (v0 + v1) * 0.5f;
            float uRad = (u1 - u0) * 0.5f;
            float vRad = (v1 - v0) * 0.5f;

            for (int i = 0; i < CircleSegments; i++)
            {
                float a0 = (i / (float)CircleSegments) * MathHelper.TwoPi;
                float a1 = ((i + 1) / (float)CircleSegments) * MathHelper.TwoPi;
                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
                float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);

                int idx = i * 3;
                _circleVertices[idx] = new VertexPositionTexture(new Vector3(cx, cy, 0f), new Vector2(uMid, vMid));
                _circleVertices[idx + 1] = new VertexPositionTexture(new Vector3(cx + c0 * rx, cy + s0 * ry, 0f), new Vector2(uMid + c0 * uRad, vMid + s0 * vRad));
                _circleVertices[idx + 2] = new VertexPositionTexture(new Vector3(cx + c1 * rx, cy + s1 * ry, 0f), new Vector2(uMid + c1 * uRad, vMid + s1 * vRad));
            }

            Viewport vp = gd.Viewport;
            _circleMapEffect.Projection = Matrix.CreateOrthographicOffCenter(0f, Math.Max(1, vp.Width), Math.Max(1, vp.Height), 0f, -1f, 1f);
            _circleMapEffect.Texture = tex;
            _circleMapEffect.DiffuseColor = hasWorld ? Vector3.One : new Vector3(MobileTheme.MapBg.R / 255f, MobileTheme.MapBg.G / 255f, MobileTheme.MapBg.B / 255f);
            _circleMapEffect.Alpha = hasWorld ? 0.96f : 0.90f;

            var prevBlend = gd.BlendState;
            var prevDepth = gd.DepthStencilState;
            var prevRaster = gd.RasterizerState;
            var prevSampler = gd.SamplerStates[0];

            gd.BlendState = BlendState.AlphaBlend;
            gd.DepthStencilState = DepthStencilState.None;
            gd.RasterizerState = RasterizerState.CullNone;
            gd.SamplerStates[0] = SamplerState.LinearClamp;

            foreach (var pass in _circleMapEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                gd.DrawUserPrimitives(PrimitiveType.TriangleList, _circleVertices, 0, CircleSegments);
            }

            gd.BlendState = prevBlend;
            gd.DepthStencilState = prevDepth;
            gd.RasterizerState = prevRaster;
            gd.SamplerStates[0] = prevSampler;
        }

        private bool TryProjectTileToMap(Vector2 tile, Rectangle destRect, out Vector2 screenPos)
        {
            screenPos = Vector2.Zero;
            if (!_hasLastMapSourceRect || _mapTextureSize.X <= 0f || _mapTextureSize.Y <= 0f ||
                _lastMapSourceRect.Width <= 0 || _lastMapSourceRect.Height <= 0)
            {
                return false;
            }

            float u = Math.Clamp(tile.Y / Constants.TERRAIN_SIZE, 0f, 1f) * _mapTextureSize.X;
            float v = Math.Clamp(tile.X / Constants.TERRAIN_SIZE, 0f, 1f) * _mapTextureSize.Y;
            float rx = (u - _lastMapSourceRect.X) / _lastMapSourceRect.Width;
            float ry = (v - _lastMapSourceRect.Y) / _lastMapSourceRect.Height;
            screenPos = new Vector2(destRect.X + rx * destRect.Width, destRect.Y + ry * destRect.Height);

            Vector2 c = new(destRect.X + destRect.Width * 0.5f, destRect.Y + destRect.Height * 0.5f);
            return Mobile.MobileHudMetrics.ContainsEllipse(screenPos, c, destRect.Width * 0.45f, destRect.Height * 0.45f);
        }

        private void DrawCircularMapMarkersAndPath(SpriteBatch spriteBatch, Rectangle destRect)
        {
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || !_hasLastMapSourceRect)
                return;

            Vector2 circleCenter = new(destRect.X + destRect.Width * 0.5f, destRect.Y + destRect.Height * 0.5f);
            float radX = destRect.Width * 0.46f;
            float radY = destRect.Height * 0.46f;

            // NPC / Portal markers clipped inside the circular map.
            foreach (var marker in _markers)
            {
                if (!TryProjectTileToMap(marker.Location, destRect, out Vector2 pos))
                    continue;
                if (!Mobile.MobileHudMetrics.ContainsEllipse(pos, circleCenter, radX, radY))
                    continue;

                Texture2D iconTexture = marker.Kind == MiniMapMarkerKind.NPC ? _texNpcIcon : _texPortalIcon;
                if (iconTexture != null)
                {
                    float markerRotation = MathHelper.ToRadians(marker.Rotation) + MathHelper.PiOver2;
                    spriteBatch.Draw(
                        iconTexture,
                        pos,
                        null,
                        Color.White,
                        markerRotation,
                        new Vector2(iconTexture.Width / 2f, iconTexture.Height / 2f),
                        0.46f,
                        SpriteEffects.None,
                        0f);
                }
                else
                {
                    Color dotColor = marker.Kind == MiniMapMarkerKind.Portal ? MobileTheme.PortalDot : MobileTheme.NpcDot;
                    int px = (int)MathF.Round(pos.X);
                    int py = (int)MathF.Round(pos.Y);
                    spriteBatch.Draw(pixel, new Rectangle(px - 2, py - 2, 5, 5), MobileTheme.PlayerDotRing);
                    spriteBatch.Draw(pixel, new Rectangle(px - 1, py - 1, 3, 3), dotColor);
                }
            }

            // Pulsing colored auto-walk target marker + dotted trail from player to destination.
            if (_moveTargetTile.HasValue && _gameScene?.World is WalkableWorldControl walkable && walkable.Walker != null)
            {
                Vector2 playerTile = new(walkable.Walker.Position.X / Constants.TERRAIN_SCALE, walkable.Walker.Position.Y / Constants.TERRAIN_SCALE);
                Vector2 targetTile = _moveTargetTile.Value;

                bool hasPlayer = TryProjectTileToMap(playerTile, destRect, out Vector2 playerPos);
                bool hasTarget = TryProjectTileToMap(targetTile, destRect, out Vector2 targetPos);

                if (hasPlayer && hasTarget)
                {
                    Vector2 delta = targetPos - playerPos;
                    float dist = delta.Length();
                    if (dist > 8f)
                    {
                        int steps = Math.Clamp((int)(dist / 7f), 2, 18);
                        for (int i = 1; i < steps; i++)
                        {
                            Vector2 p = Vector2.Lerp(playerPos, targetPos, i / (float)steps);
                            if (Mobile.MobileHudMetrics.ContainsEllipse(p, circleCenter, radX, radY))
                            {
                                spriteBatch.Draw(pixel, new Rectangle((int)p.X - 1, (int)p.Y - 1, 2, 2), new Color(80, 238, 255, 195));
                            }
                        }
                    }
                }

                if (hasTarget)
                {
                    float pulse = 0.5f + 0.5f * MathF.Sin(_targetPulseTime * 6.5f);
                    int outerSz = (int)MathF.Round(10f + pulse * 8f);
                    Color ringCol = Color.Lerp(new Color(40, 225, 255), new Color(255, 224, 96), pulse);

                    if (_cachedCircleRingTexture != null)
                    {
                        spriteBatch.Draw(
                            _cachedCircleRingTexture,
                            new Rectangle((int)MathF.Round(targetPos.X - outerSz * 0.5f), (int)MathF.Round(targetPos.Y - outerSz * 0.5f), outerSz, outerSz),
                            ringCol * (0.95f - pulse * 0.25f));
                    }
                    int core = 5;
                    spriteBatch.Draw(pixel, new Rectangle((int)MathF.Round(targetPos.X - core * 0.5f), (int)MathF.Round(targetPos.Y - core * 0.5f), core, core), new Color(255, 235, 95));
                    spriteBatch.Draw(pixel, new Rectangle((int)MathF.Round(targetPos.X - 1.5f), (int)MathF.Round(targetPos.Y - 1.5f), 3, 3), new Color(255, 80, 80));
                }
            }
        }

        private void DrawMobileZoomButtons(SpriteBatch spriteBatch, in MobileDockedLayout layout)
        {
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
                return;

            DrawZoomButton(spriteBatch, pixel, UiScaler.ToActual(layout.ZoomOutRect), isPlus: false, _wasZoomOutPressed);
            DrawZoomButton(spriteBatch, pixel, UiScaler.ToActual(layout.ZoomInRect), isPlus: true, _wasZoomInPressed);
        }

        private static void DrawZoomButton(SpriteBatch sb, Texture2D pixel, Rectangle rect, bool isPlus, bool pressed)
        {
            // Make zoom buttons physically square even on Stretch scaling.
            int side = Math.Max(14, Math.Min(rect.Width, rect.Height));
            var sq = new Rectangle(
                rect.X + (rect.Width - side) / 2,
                rect.Y + (rect.Height - side) / 2,
                side,
                side);

            Color bg = pressed ? MobileTheme.ZoomBtnBgPressed : MobileTheme.ZoomBtnBg;
            if (_cachedZoomBtnRoundedTexture != null)
                sb.Draw(_cachedZoomBtnRoundedTexture, sq, bg);
            else
                sb.Draw(pixel, sq, bg);

            if (_cachedZoomBtnBorderTexture != null)
                sb.Draw(_cachedZoomBtnBorderTexture, sq, Mobile.MobileHudTheme.MinimapZoomBorder);

            Color glyphColor = MobileTheme.ZoomBtnGlyph;
            int barLen = Math.Max(8, (int)MathF.Round(side * 0.50f));
            int barThick = Math.Max(2, (int)MathF.Round(side * 0.115f));
            int cx = sq.X + sq.Width / 2;
            int cy = sq.Y + sq.Height / 2;

            // Horizontal bar (both - and +)
            sb.Draw(pixel, new Rectangle(cx - barLen / 2, cy - barThick / 2, barLen, barThick), glyphColor);

            // Vertical bar (+ only)
            if (isPlus)
            {
                sb.Draw(pixel, new Rectangle(cx - barThick / 2, cy - barLen / 2, barThick, barLen), glyphColor);
            }
        }

        private void DrawMobileFallbackMap(SpriteBatch spriteBatch, Rectangle destRect)
        {
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
                return;

            spriteBatch.Draw(pixel, destRect, MobileTheme.MapBg);

            // Subtle radar grid lines only while terrain data is still loading.
            const int divisions = 4;
            for (int i = 1; i < divisions; i++)
            {
                int gx = destRect.X + (destRect.Width * i) / divisions;
                int gy = destRect.Y + (destRect.Height * i) / divisions;
                spriteBatch.Draw(pixel, new Rectangle(gx, destRect.Y, 1, destRect.Height), MobileTheme.MapGridLine);
                spriteBatch.Draw(pixel, new Rectangle(destRect.X, gy, destRect.Width, 1), MobileTheme.MapGridLine);
            }
        }

        private void DrawMap(SpriteBatch spriteBatch, Rectangle destRect)
        {
            // Safely get the Walker
            if (_texMap == null || _texMap.Width <= 0 || _texMap.Height <= 0 || !(_gameScene?.World is WalkableWorldControl walkableWorld) || walkableWorld.Walker == null)
            {
                _hasLastMapSourceRect = false;
                if (_mobileDockedMode)
                {
                    DrawMobileFallbackMap(spriteBatch, destRect);
                }
                else
                {
                    spriteBatch.Draw(GraphicsManager.Instance.Pixel, destRect, Color.DarkSlateGray);
                }
                return;
            }

            var player = walkableWorld.Walker;
            Vector2 playerWorldPos = new Vector2(player.Position.X, player.Position.Y);

            // 1. Calculate the player's relative position in the world (0.0 to 1.0)
            float mapWorldSize = Constants.TERRAIN_SIZE * Constants.TERRAIN_SCALE;
            float playerRelX_World = Math.Clamp(playerWorldPos.X / mapWorldSize, 0f, 1f);
            float playerRelY_World = Math.Clamp(playerWorldPos.Y / mapWorldSize, 0f, 1f);

            // 2. Calculate the center of the source rectangle on the map texture
            //    Map WORLD Y axis to TEXTURE U axis (horizontal)
            //    Map WORLD X axis to TEXTURE V axis (vertical)
            float sourceCenterX = playerRelY_World * _mapTextureSize.X;
            float sourceCenterY = playerRelX_World * _mapTextureSize.Y;

            // 3. Calculate the size of the source rectangle based on zoom
            int sourceWidth = Math.Clamp((int)MathF.Round((_currentZoom / mapWorldSize) * _mapTextureSize.X), 1, _texMap.Width);
            int sourceHeight = Math.Clamp((int)MathF.Round((_currentZoom / mapWorldSize) * _mapTextureSize.Y), 1, _texMap.Height);
            if (_mobileDockedMode && destRect.Width > 0 && destRect.Height > 0)
            {
                float y2x = MathF.Max(0.25f, Mobile.MobileHudMetrics.HeightToWidthAspectFactor);
                float physicalAspect = (destRect.Width / y2x) / destRect.Height;
                if (physicalAspect > 0.01f)
                {
                    int targetW = (int)MathF.Round(sourceHeight * physicalAspect);
                    if (targetW > _texMap.Width)
                    {
                        sourceWidth = _texMap.Width;
                        sourceHeight = Math.Clamp((int)MathF.Round(sourceWidth / physicalAspect), 1, _texMap.Height);
                    }
                    else
                    {
                        sourceWidth = Math.Clamp(targetW, 1, _texMap.Width);
                    }
                }
            }

            // 4. Clamp origin so the full viewport stays inside the texture whenever zoomed in.
            int srcX = Math.Clamp((int)MathF.Round(sourceCenterX - sourceWidth * 0.5f), 0, Math.Max(0, _texMap.Width - sourceWidth));
            int srcY = Math.Clamp((int)MathF.Round(sourceCenterY - sourceHeight * 0.5f), 0, Math.Max(0, _texMap.Height - sourceHeight));

            Rectangle sourceRect = new Rectangle(srcX, srcY, sourceWidth, sourceHeight);
            _lastMapSourceRect = sourceRect;
            _hasLastMapSourceRect = true;

            // 5. Calculate rotation (leaving at 0 for simplicity)
            float rotationRadians = MathHelper.ToRadians(MAP_ROTATION_DEGREES);

            // 6. Draw the map texture
            spriteBatch.Draw(
                _texMap,
                destRect,
                sourceRect,
                Color.White);

            // 7. Draw Markers (NPCs, Portals)
            DrawMarkers(spriteBatch, playerWorldPos, sourceRect, destRect, rotationRadians);
        }

        private void DrawMarkers(SpriteBatch spriteBatch, Vector2 playerWorldPos, Rectangle mapSourceRect, Rectangle screenDestRect, float mapRotationRadians)
        {
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            if (_markers.Count == 0 || (_texNpcIcon == null && _texPortalIcon == null && pixel == null))
                return;

            _markerScreenPositions.Clear();

            float mapWorldSize = Constants.TERRAIN_SIZE * Constants.TERRAIN_SCALE;
            float scaleX = (float)screenDestRect.Width / mapSourceRect.Width;
            float scaleY = (float)screenDestRect.Height / mapSourceRect.Height;
            Vector2 sourceCenterTexPos = new Vector2(mapSourceRect.X + mapSourceRect.Width / 2f, mapSourceRect.Y + mapSourceRect.Height / 2f);
            Matrix rotationMatrix = Matrix.CreateRotationZ(-mapRotationRadians);

            foreach (var marker in _markers)
            {
                Vector2 markerWorldPos = marker.Location * Constants.TERRAIN_SCALE;

                // World Y -> Texture U, World X -> Texture V
                Vector2 markerTexPos = new Vector2(
                    (markerWorldPos.Y / mapWorldSize) * _mapTextureSize.X,
                    (markerWorldPos.X / mapWorldSize) * _mapTextureSize.Y);

                Vector2 relativeTexPos = markerTexPos - sourceCenterTexPos;
                Vector2 relativeScreenPos = new Vector2(relativeTexPos.X * scaleX, relativeTexPos.Y * scaleY);
                Vector2 rotatedRelativeScreenPos = Vector2.Transform(relativeScreenPos, rotationMatrix);
                Vector2 finalScreenPos = new Vector2(screenDestRect.Center.X, screenDestRect.Center.Y) + rotatedRelativeScreenPos;

                if (!screenDestRect.Contains(finalScreenPos))
                    continue;

                Texture2D iconTexture = marker.Kind == MiniMapMarkerKind.NPC ? _texNpcIcon : _texPortalIcon;
                if (iconTexture != null)
                {
                    float markerRotation = MathHelper.ToRadians(marker.Rotation) - mapRotationRadians + MathHelper.PiOver2;
                    Vector2 iconOrigin = new Vector2(iconTexture.Width / 2f, iconTexture.Height / 2f);
                    float iconScale = _mobileDockedMode ? 0.5f : 0.6f;

                    spriteBatch.Draw(
                        iconTexture,
                        finalScreenPos,
                        null,
                        Color.White,
                        markerRotation,
                        iconOrigin,
                        iconScale,
                        SpriteEffects.None,
                        0f);
                }
                else if (pixel != null)
                {
                    Color dotColor = marker.Kind == MiniMapMarkerKind.Portal ? MobileTheme.PortalDot : MobileTheme.NpcDot;
                    int px = (int)MathF.Round(finalScreenPos.X);
                    int py = (int)MathF.Round(finalScreenPos.Y);
                    spriteBatch.Draw(pixel, new Rectangle(px - 2, py - 2, 5, 5), MobileTheme.PlayerDotRing);
                    spriteBatch.Draw(pixel, new Rectangle(px - 1, py - 1, 3, 3), dotColor);
                }

                _markerScreenPositions[marker.ID] = finalScreenPos;
            }
        }

        private void DrawPlayerMarker(SpriteBatch spriteBatch, Rectangle destRect)
        {
            if (!(_gameScene?.World is WalkableWorldControl walkableWorld) || walkableWorld.Walker == null)
                return;

            var player = walkableWorld.Walker;
            Vector2 markerPos = new Vector2(destRect.Center.X, destRect.Center.Y);

            // Project exact player position inside the clamped source rectangle (accurate near edges & full-map zoom).
            if (_hasLastMapSourceRect && _texMap != null && _mapTextureSize.X > 0f && _mapTextureSize.Y > 0f &&
                _lastMapSourceRect.Width > 0 && _lastMapSourceRect.Height > 0)
            {
                float mapWorldSize = Constants.TERRAIN_SIZE * Constants.TERRAIN_SCALE;
                float u = Math.Clamp(player.Position.Y / mapWorldSize, 0f, 1f) * _mapTextureSize.X;
                float v = Math.Clamp(player.Position.X / mapWorldSize, 0f, 1f) * _mapTextureSize.Y;
                float rx = (u - _lastMapSourceRect.X) / _lastMapSourceRect.Width;
                float ry = (v - _lastMapSourceRect.Y) / _lastMapSourceRect.Height;
                markerPos = new Vector2(
                    destRect.X + Math.Clamp(rx, 0f, 1f) * destRect.Width,
                    destRect.Y + Math.Clamp(ry, 0f, 1f) * destRect.Height);
            }

            float mapRotationRadians = MathHelper.ToRadians(MAP_ROTATION_DEGREES);
            float finalPlayerRotationOnMap = player.Angle.Z + MathHelper.PiOver2 - mapRotationRadians + MathHelper.ToRadians(PLAYER_ICON_ROTATION_OFFSET_DEGREES);

            Texture2D pixel = GraphicsManager.Instance.Pixel;

            if (_mobileDockedMode || _playerMarker?.Texture == null)
            {
                if (_mobileDockedMode && _cachedPlayerDotTexture != null)
                {
                    Vector2 radii = Mobile.MobileHudMetrics.RefCircleRadii(UiScaler.VirtualSize.ToVector2(), 34f);
                    int dotW = Math.Max(6, (int)MathF.Round(radii.X * 2f));
                    int dotH = Math.Max(6, (int)MathF.Round(radii.Y * 2f));
                    var dotRect = new Rectangle(
                        (int)MathF.Round(markerPos.X - dotW * 0.5f),
                        (int)MathF.Round(markerPos.Y - dotH * 0.5f),
                        dotW,
                        dotH);
                    spriteBatch.Draw(_cachedPlayerDotTexture, dotRect, Color.White);
                    return;
                }

                if (pixel != null)
                {
                    int px = (int)MathF.Round(markerPos.X);
                    int py = (int)MathF.Round(markerPos.Y);

                    // High-contrast green position dot
                    spriteBatch.Draw(pixel, new Rectangle(px - 4, py - 4, 8, 8), MobileTheme.PlayerDotRing);
                    spriteBatch.Draw(pixel, new Rectangle(px - 3, py - 3, 6, 6), MobileTheme.PlayerDot);
                }
                return;
            }

            spriteBatch.Draw(
                _playerMarker.Texture,
                markerPos,
                null,
                Color.White,
                finalPlayerRotationOnMap,
                new Vector2(_playerMarker.Texture.Width / 2f, _playerMarker.Texture.Height / 2f),
                1.0f,
                SpriteEffects.None,
                0f);
        }

        private void DrawFrame(SpriteBatch spriteBatch)
        {
            if (_texFrameCorner == null || _texFrameLine == null) return;

            int cornerSize = 35; // Example size, adjust based on texture
            int lineThickness = 6; // Example size

            Rectangle outerRect = DisplayRectangle; // The whole control area

            int top = outerRect.Y;
            int left = outerRect.X;
            int right = outerRect.Right;
            int bottom = outerRect.Bottom;
            int width = outerRect.Width;
            int height = outerRect.Height;

            // Corners (Assuming texture is 35x35)
            spriteBatch.Draw(_texFrameCorner, new Rectangle(left, top, cornerSize, cornerSize), new Rectangle(0, 0, _texFrameCorner.Width, _texFrameCorner.Height), Color.White); // TL
            spriteBatch.Draw(_texFrameCorner, new Rectangle(right - cornerSize, top, cornerSize, cornerSize), new Rectangle(0, 0, _texFrameCorner.Width, _texFrameCorner.Height), Color.White, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 0f); // TR
            spriteBatch.Draw(_texFrameCorner, new Rectangle(left, bottom - cornerSize, cornerSize, cornerSize), new Rectangle(0, 0, _texFrameCorner.Width, _texFrameCorner.Height), Color.White, 0f, Vector2.Zero, SpriteEffects.FlipVertically, 0f); // BL
            spriteBatch.Draw(_texFrameCorner, new Rectangle(right - cornerSize, bottom - cornerSize, cornerSize, cornerSize), new Rectangle(0, 0, _texFrameCorner.Width, _texFrameCorner.Height), Color.White, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally | SpriteEffects.FlipVertically, 0f); // BR

            // Lines (Assuming line texture is tileable horizontally)
            // Top Line
            spriteBatch.Draw(_texFrameLine, new Rectangle(left + cornerSize, top, width - cornerSize * 2, lineThickness), Color.White);
            // Bottom Line
            spriteBatch.Draw(_texFrameLine, new Rectangle(left + cornerSize, bottom - lineThickness, width - cornerSize * 2, lineThickness), null, Color.White, 0f, Vector2.Zero, SpriteEffects.FlipVertically, 0f);
            // Left Line (Requires rotation or a vertical texture) - Using horizontal texture rotated
            spriteBatch.Draw(_texFrameLine, new Rectangle(left + lineThickness, top + cornerSize, height - cornerSize * 2, lineThickness), null, Color.White, MathHelper.PiOver2, new Vector2(0, 0), SpriteEffects.None, 0f);
            // Right Line
            spriteBatch.Draw(_texFrameLine,
                new Rectangle(right, top + cornerSize, height - cornerSize * 2, lineThickness), // Position and size on screen
                null, // Use the entire source texture
                Color.White,
                MathHelper.PiOver2, // Rotation angle
                new Vector2(0, _texFrameLine.Height), // Origin: Bottom-left corner of the source texture
                SpriteEffects.FlipVertically, // Flip vertically
                0f); // Layer depth
        }


        public override void Dispose()
        {
            _circleMapEffect?.Dispose();
            _circleMapEffect = null;
            DisposeOwnedMapTexture();
            base.Dispose();
        }
    }
}
