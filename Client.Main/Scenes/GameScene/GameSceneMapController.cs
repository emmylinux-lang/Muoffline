using System;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;
using Client.Main.Controls;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Game;
using Client.Main.Controls.UI.Game.Map;
using Client.Main.Models;
using Client.Main.Objects;
using Client.Main.Objects.Player;
using Client.Main.Worlds;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;

namespace Client.Main.Scenes
{
    internal sealed class GameSceneMapController
    {
        private readonly GameScene _scene;
        private readonly MainControl _main;
        private readonly ProgressBarControl _progressBar;
        private readonly ChatLogWindow _chatLog;
        private readonly ChatInputBoxControl _chatInput;
        private readonly MapListControl _mapListControl;
        private readonly DebugPanel _debugPanel;
        private readonly CursorControl _cursor;
        private readonly GameSceneScopeImportController _scopeImportController;
        private readonly ILogger _logger;

        private LoadingScreenControl _loadingScreen;
        private bool _isChangingWorld;
        private int _mapChangeVersion;
        private MapNameControl _currentMapNameControl;

        public GameSceneMapController(
            GameScene scene,
            MainControl main,
            ProgressBarControl progressBar,
            ChatLogWindow chatLog,
            ChatInputBoxControl chatInput,
            MapListControl mapListControl,
            DebugPanel debugPanel,
            CursorControl cursor,
            GameSceneScopeImportController scopeImportController,
            ILogger logger)
        {
            _scene = scene;
            _main = main;
            _progressBar = progressBar;
            _chatLog = chatLog;
            _chatInput = chatInput;
            _mapListControl = mapListControl;
            _debugPanel = debugPanel;
            _cursor = cursor;
            _scopeImportController = scopeImportController;
            _logger = logger;
        }

        public bool IsChangingWorld => _isChangingWorld;
        public LoadingScreenControl LoadingScreen => _loadingScreen;

        public void EnsureLoadingScreen(string message = "Loading Game...")
        {
            if (_loadingScreen == null)
            {
                _loadingScreen = new LoadingScreenControl { Visible = true, Message = message };
                _scene.Controls.Add(_loadingScreen);
                _loadingScreen.BringToFront();
            }
            else
            {
                _loadingScreen.Visible = true;
                _loadingScreen.Message = message;
                _loadingScreen.BringToFront();
            }
        }

        public void DisposeLoadingScreen()
        {
            if (_loadingScreen != null)
            {
                _scene.Controls.Remove(_loadingScreen);
                _loadingScreen.Dispose();
                _loadingScreen = null;
            }
        }

        public void UpdateLoadProgress(string message, float progress)
        {
            void Apply()
            {
                if (_loadingScreen == null)
                    return;
                _loadingScreen.Message = message;
                _loadingScreen.Progress = progress;
            }

            MuGame.ScheduleOnMainThread(Apply);
        }

        public void UpdateLoading(GameTime gameTime)
        {
            _loadingScreen?.Update(gameTime);
        }

        private void DisposeDetachedWorld(WorldControl world)
        {
            if (world == null)
                return;

            _scene.Controls.Remove(world);
            try
            {
                world.Dispose();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to dispose detached World{WorldIndex}.", world.WorldIndex);
            }
        }

        public async Task ChangeMap([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type worldType)
        {
            ArgumentNullException.ThrowIfNull(worldType);

            int changeVersion = ++_mapChangeVersion;
            bool IsCurrent() => changeVersion == _mapChangeVersion &&
                                ReferenceEquals(MuGame.Instance?.ActiveScene, _scene) &&
                                _scene.Status != GameControlStatus.Disposed;

            WorldControl previousWorld = _scene.World;
            WorldControl nextWorld = null;
            Vector2 previousLocation = _scene.Hero.Location;
            Vector3 previousPosition = _scene.Hero.Position;
            Vector3 previousMoveTarget = _scene.Hero.MoveTargetPosition;
            Direction previousDirection = _scene.Hero.Direction;
            bool previousAudioSuppressed = previousWorld is WalkableWorldControl pw0 && pw0.AudioSuppressed;

            _isChangingWorld = true;
            try
            {
                if (previousWorld is WalkableWorldControl prevWalkable)
                    prevWalkable.AudioSuppressed = true;

                _scopeImportController?.ClearObjectTracking();

                EnsureLoadingScreen($"Loading {worldType.Name}...");
                _loadingScreen.Progress = 0f;
                if (_main != null)
                    _main.Visible = false;
                _scene.Hero.Hidden = true;

                await Task.Yield();
                if (!IsCurrent())
                    return;

                _scene.Hero.Reset();
                _loadingScreen.Progress = 0.08f;

                nextWorld = (WorldControl)Activator.CreateInstance(worldType);
                nextWorld.Visible = false;
                if (nextWorld is WalkableWorldControl walkable)
                    walkable.Walker = _scene.Hero;

                // Attach hidden so initialization can resolve Scene and GraphicsDevice without
                // ever drawing a half-initialized world frame or crashing GetHeroTile.
                _scene.Controls.Add(nextWorld);
                _loadingScreen.Progress = 0.15f;

                await Task.Yield();
                if (!IsCurrent())
                {
                    DisposeDetachedWorld(nextWorld);
                    nextWorld = null;
                    return;
                }

                _logger?.LogDebug($"GameScene.ChangeMap<{worldType.Name}>: Initializing hidden world...");
                await nextWorld.Initialize();
                _logger?.LogDebug($"GameScene.ChangeMap<{worldType.Name}>: New world initialized. Status: {nextWorld.Status}");

                if (!IsCurrent())
                {
                    DisposeDetachedWorld(nextWorld);
                    nextWorld = null;
                    return;
                }

                if (nextWorld.Status != GameControlStatus.Ready)
                    throw new InvalidOperationException($"World {worldType.Name} failed to initialize (Status: {nextWorld.Status}).");

                // Swap Hero and active World only after the destination world is fully Ready.
                previousWorld?.Objects.Remove(_scene.Hero);
                _scene.Hero.World = nextWorld;
                if (!nextWorld.Objects.Contains(_scene.Hero))
                    nextWorld.Objects.Add(_scene.Hero);
                _scene.SetWorldInternal(nextWorld);

                // Snap hero target & camera to destination terrain immediately before showing the world.
                float spawnZ = nextWorld.Terrain?.RequestTerrainHeight(_scene.Hero.Position.X, _scene.Hero.Position.Y) ?? _scene.Hero.Position.Z;
                _scene.Hero.Position = new Vector3(_scene.Hero.Position.X, _scene.Hero.Position.Y, spawnZ);
                _scene.Hero.MoveTargetPosition = _scene.Hero.Position;
                _scene.Hero.SnapCameraToCurrentPosition();

                _loadingScreen.Progress = 0.7f;
                await Task.Yield();
                if (!IsCurrent())
                    return;

                _loadingScreen.Progress = 0.8f;
                await (_scopeImportController?.ImportPendingRemotePlayersAsync() ?? Task.CompletedTask);
                await (_scopeImportController?.ImportPendingNpcsMonstersAsync() ?? Task.CompletedTask);
                await (_scopeImportController?.ImportPendingDroppedItemsAsync() ?? Task.CompletedTask);

                if (!IsCurrent())
                    return;

                // Reveal the ready destination world first, then dispose the previous world cleanly.
                _scene.Hero.Hidden = false;
                nextWorld.Visible = true;
                Objects.Effects.CharacterSpawnEffect.Start(_scene.Hero);
                _loadingScreen.Progress = 0.92f;

                await Task.Yield();
                if (!IsCurrent())
                    return;

                if (previousWorld != null && !ReferenceEquals(previousWorld, nextWorld))
                {
                    DisposeDetachedWorld(previousWorld);
                    previousWorld = null;
                    _logger?.LogDebug("GameScene.ChangeMap: Disposed previous world.");
                }

                _loadingScreen.Progress = 0.98f;
                if (MuGame.Network != null)
                    await MuGame.Network.SendClientReadyAfterMapChangeAsync();

                if (!IsCurrent())
                    return;

                UpdateMapName();
                string mapName = !string.IsNullOrWhiteSpace(_scene.World?.Name) ? _scene.World.Name : worldType.Name;
                _chatLog?.AddMessage("System", $"Đã vào bản đồ {mapName}.", MessageType.System);
                _logger?.LogDebug($"GameScene.ChangeMap<{worldType.Name}>: ChangeMap completed.");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, $"GameScene.ChangeMap<{worldType.Name}> failed; rolling back.");

                if (ReferenceEquals(MuGame.Instance?.ActiveScene, _scene) && _scene.Status != GameControlStatus.Disposed)
                {
                    if (previousWorld != null && !ReferenceEquals(previousWorld, nextWorld))
                    {
                        if (nextWorld != null)
                        {
                            nextWorld.Objects.Remove(_scene.Hero);
                            DisposeDetachedWorld(nextWorld);
                            nextWorld = null;
                        }

                        _scene.SetWorldInternal(previousWorld);
                        if (previousWorld is WalkableWorldControl prevWalkable)
                        {
                            prevWalkable.Walker = _scene.Hero;
                            prevWalkable.AudioSuppressed = previousAudioSuppressed;
                        }

                        _scene.Hero.World = previousWorld;
                        _scene.Hero.Location = previousLocation;
                        _scene.Hero.Position = previousPosition;
                        _scene.Hero.MoveTargetPosition = previousMoveTarget == Vector3.Zero ? previousPosition : previousMoveTarget;
                        _scene.Hero.Direction = previousDirection;
                        _scene.Hero.SnapCameraToCurrentPosition();
                        if (!previousWorld.Objects.Contains(_scene.Hero))
                            previousWorld.Objects.Add(_scene.Hero);

                        _scene.Hero.Hidden = false;
                        previousWorld.Visible = true;
                    }
                    else if (nextWorld != null)
                    {
                        _scene.SetWorldInternal(nextWorld);
                        nextWorld.Visible = true;
                        _scene.Hero.Hidden = false;
                    }
                }

                throw;
            }
            finally
            {
                if (changeVersion == _mapChangeVersion)
                {
                    _isChangingWorld = false;
                    if (_scene.Status != GameControlStatus.Disposed)
                    {
                        DisposeLoadingScreen();
                        if (_progressBar != null)
                            _progressBar.Visible = false;
                        if (_main != null)
                            _main.Visible = !Controls.UI.Mobile.VirtualJoystickControl.IsSupportedPlatform;
                    }
                }
            }
        }

        public void UpdateMapName()
        {
            if (string.IsNullOrEmpty(_scene.World?.Name))
                return;

            if (_currentMapNameControl != null)
            {
                _scene.Controls.Remove(_currentMapNameControl);
                _currentMapNameControl = null;
            }

            _currentMapNameControl = new MapNameControl { LabelText = _scene.World.Name };
            _scene.Controls.Add(_currentMapNameControl);
            _currentMapNameControl.BringToFront();
            _chatLog?.BringToFront();
            _chatInput?.BringToFront();
            _mapListControl?.BringToFront();
            _debugPanel?.BringToFront();
            _cursor?.BringToFront();
        }
    }
}
