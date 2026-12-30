using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game;
using Client.Main.Controls.UI.SelectCharacter;
using Client.Main.Controllers;
using Client.Main.Core;
using Client.Main.Core.Client;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Networking;
using Client.Main.Objects.Player;
using Client.Main.Worlds;
using Client.Main.Scenes.SelectCharacter;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MUnique.OpenMU.Network.Packets;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Client.Main.Scenes
{
    public class SelectCharacterScene : BaseScene
    {
        internal void DiagnosticsOpenCreation() { }
        internal void DiagnosticsCloseCreation() { }
        internal void DiagnosticsOpenDeletion() { }
        internal void DiagnosticsCloseDeletion() { }
        internal void DiagnosticsShowMessage(string message = null) { }
        // Fields
        private readonly List<(string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance)> _characters;
        private SelectWorld _selectWorld;
        private CharacterSelectionController _characterController;
        private readonly NetworkManager _networkManager;
        private readonly ILogger<SelectCharacterScene> _logger;
        private (string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance)? _selectedCharacterInfo = null;
        private LoadingScreenControl _loadingScreen;
        private bool _initialLoadComplete = false;
        private int _currentCharacterIndex = -1;
        private bool _isSelectionInProgress = false;
        private Texture2D _backgroundTexture;
        private ProgressBarControl _progressBar;
        private bool _previousDayNightEnabled;
        private Vector3 _previousSunDirection;
        private bool _dayNightPatched;

        // Season 6 UI
        private ClassicCharacterSelectionControl _selectionChrome;
        private CharacterCreationDialog _characterCreationDialog;
        private CharacterDeletionDialog _characterDeletionDialog;
        private string _currentlySelectedCharacterName = null;
        private bool _isIntentionalLogout = false;

        // Constructors
        public SelectCharacterScene(List<(string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance)> characters, NetworkManager networkManager)
        {
            if (characters == null && MuGame.AppSettings?.OfflineMode == true)
            {
                var save = MuGame.OfflineSaveService?.LoadOrCreate() ?? OfflineSaveService.CreateDefaultSave();
                _characters = OfflineSaveService.ToCharacterList(save);
            }
            else
            {
                _characters = characters ?? new List<(string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance)>();
            }

            _networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
            _logger = MuGame.AppLoggerFactory.CreateLogger<SelectCharacterScene>();

            _loadingScreen = new LoadingScreenControl { Visible = true, Message = "Loading Characters..." };
            Controls.Add(_loadingScreen);
            _loadingScreen.BringToFront();

            InitializeSeason6UI();

            try
            {
                _backgroundTexture = MuGame.Instance.Content.Load<Texture2D>("Background");
            }
            catch (Exception ex)
            {
                _logger?.LogDebug($"[SelectCharacterScene] Background load failed: {ex.Message}");
            }

            _progressBar = new ProgressBarControl();
            Controls.Add(_progressBar);

            SubscribeToNetworkEvents();
        }

        private void DisableDayNightCycleForScene()
        {
            if (_dayNightPatched) return;

            _dayNightPatched = true;
            _previousDayNightEnabled = Constants.ENABLE_DAY_NIGHT_CYCLE;
            _previousSunDirection = Constants.SUN_DIRECTION;
            Constants.ENABLE_DAY_NIGHT_CYCLE = false;
            SunCycleManager.ResetToDefault();
        }

        private void RestoreDayNightCycle()
        {
            if (!_dayNightPatched) return;

            Constants.ENABLE_DAY_NIGHT_CYCLE = _previousDayNightEnabled;
            Constants.SUN_DIRECTION = _previousSunDirection;
            _dayNightPatched = false;
        }

        private void UpdateLoadProgress(string message, float progress)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                if (_loadingScreen != null && _loadingScreen.Visible)
                {
                    _loadingScreen.Message = message;
                    _loadingScreen.Progress = progress;
                }
            });
        }

        private void InitializeSeason6UI()
        {
            CharCreateArt.Preload();

            _selectionChrome = new ClassicCharacterSelectionControl
            {
                Visible = false,
                Interactive = false
            };
            _selectionChrome.CharacterSelected += OnChromeCharacterSelected;
            _selectionChrome.EmptySlotClicked += OnCreateCharacterRequested;
            _selectionChrome.EnterClicked += OnEnterGameButtonClick;
            _selectionChrome.DeleteClicked += OnDeleteCharacterButtonClick;
            _selectionChrome.BackClicked += OnExitButtonClick;
            Controls.Add(_selectionChrome);
        }

        private bool IsSelectionReady =>
            _initialLoadComplete && (_loadingScreen == null || !_loadingScreen.Visible) && !_isSelectionInProgress;

        private void RefreshSelectionUI()
        {
            if (_selectionChrome == null)
                return;

            bool ready = IsSelectionReady;
            bool modalOpen = _characterCreationDialog != null || _characterDeletionDialog != null;

            _selectionChrome.SetCharacters(_characters.Select(c =>
                new ClassicCharacterSelectionControl.Entry(c.Name, c.Class, c.Level)));
            _selectionChrome.SetSelectedIndex(_currentCharacterIndex);
            _selectionChrome.CanEnter = ready && !modalOpen &&
                _currentCharacterIndex >= 0 && !string.IsNullOrEmpty(_currentlySelectedCharacterName);
            _selectionChrome.Visible = ready && !modalOpen;
            _selectionChrome.Interactive = ready && !modalOpen;

            if (_selectionChrome.Visible)
                _selectionChrome.BringToFront();
        }

        private void OnChromeCharacterSelected(object sender, string characterName)
        {
            int index = _characters.FindIndex(c => string.Equals(c.Name, characterName, StringComparison.Ordinal));
            if (index >= 0)
                SelectCharacterByIndex(index);
        }

        protected override async Task LoadSceneContentWithProgress(Action<string, float> progressCallback)
        {
            DisableDayNightCycleForScene();
            UpdateLoadProgress("Initializing Character Selection...", 0.0f);
            _logger.LogInformation(">>> SelectCharacterScene LoadSceneContentWithProgress starting...");

            try
            {
                UpdateLoadProgress("Creating Select World...", 0.05f);
                _selectWorld = new SelectWorld();
                Controls.Add(_selectWorld);

                UpdateLoadProgress("Initializing Select World (Graphics)...", 0.1f);
                await _selectWorld.Initialize();
                World = _selectWorld;
                UpdateLoadProgress("Select World Initialized.", 0.35f);

                if (_selectWorld.Terrain != null)
                    _selectWorld.Terrain.AmbientLight = 0.6f;

                _characterController = new CharacterSelectionController(
                    MuGame.AppLoggerFactory.CreateLogger<CharacterSelectionController>());

                _characterController.CharacterClicked += OnControllerCharacterClicked;
                _characterController.CharacterDoubleClicked += OnControllerCharacterDoubleClicked;

                _selectWorld.SetController(_characterController);

                if (_characters.Any())
                {
                    UpdateLoadProgress("Preparing Character Data...", 0.40f);
                    await _characterController.CreateCharactersAsync(
                        _characters,
                        _selectWorld,
                        this,
                        _selectWorld.CharacterDisplayPosition,
                        _selectWorld.CharacterDisplayAngle);

                    _currentCharacterIndex = 0;
                    _currentlySelectedCharacterName = _characters[0].Name;

                    // Pre-select the active offline character if it exists in the roster.
                    if (MuGame.AppSettings?.OfflineMode == true)
                    {
                        string savedActive = MuGame.OfflineSaveService?.Current?.ActiveCharacterName;
                        if (!string.IsNullOrEmpty(savedActive))
                        {
                            int activeIdx = _characters.FindIndex(c =>
                                string.Equals(c.Name, savedActive, StringComparison.OrdinalIgnoreCase));
                            if (activeIdx >= 0)
                            {
                                _currentCharacterIndex = activeIdx;
                                _currentlySelectedCharacterName = _characters[activeIdx].Name;
                                _characterController.SetActiveCharacter(activeIdx);
                            }
                        }
                    }

                    RefreshSelectionUI();
                    UpdateLoadProgress("Character Objects Ready.", 0.90f);
                }
                else
                {
                    _currentCharacterIndex = -1;
                    _currentlySelectedCharacterName = null;
                    UpdateLoadProgress("No characters found. Tap a slot to create one.", 0.90f);
                    RefreshSelectionUI();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "!!! SelectCharacterScene: Error during world initialization or character creation.");
                UpdateLoadProgress("Error loading character selection.", 1.0f);
                RefreshSelectionUI();
            }
            finally
            {
                _initialLoadComplete = true;
                RefreshSelectionUI();
                UpdateLoadProgress("Character Selection Ready.", 1.0f);
                _logger.LogInformation("<<< SelectCharacterScene LoadSceneContentWithProgress finished.");
            }
        }

        public override void AfterLoad()
        {
            base.AfterLoad();
            if (_loadingScreen != null)
            {
                MuGame.ScheduleOnMainThread(() =>
                {
                    if (_loadingScreen != null)
                    {
                        Controls.Remove(_loadingScreen);
                        _loadingScreen.Dispose();
                        _loadingScreen = null;
                        if (_progressBar != null)
                            _progressBar.Visible = false;

                        RefreshSelectionUI();
                        Cursor?.BringToFront();
                        DebugPanel?.BringToFront();
                    }
                });
            }
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            RefreshSelectionUI();
        }

        public override async Task Load()
        {
            await LoadSceneContentWithProgress(UpdateLoadProgress);
        }

        public void CharacterSelected(string characterName)
        {
            if (_loadingScreen != null && _loadingScreen.Visible)
                return;

            int matchedIndex = _characters.FindIndex(c => string.Equals(c.Name, characterName, StringComparison.Ordinal));
            if (matchedIndex < 0)
            {
                _logger.LogError("Character '{CharacterName}' selected, but not found in the character list.", characterName);
                MessageWindow.Show($"Error selecting character '{characterName}'.");
                return;
            }

            _selectedCharacterInfo = _characters[matchedIndex];
            _currentCharacterIndex = matchedIndex;
            _currentlySelectedCharacterName = _characters[matchedIndex].Name;
            _characterController?.SetActiveCharacter(_currentCharacterIndex);

            if (_isSelectionInProgress)
                return;

            ClientConnectionState currentState = _networkManager.CurrentState;
            bool canSelect = MuGame.AppSettings?.OfflineMode == true ||
                             currentState == ClientConnectionState.ConnectedToGameServer ||
                             currentState == ClientConnectionState.SelectingCharacter;

            if (!canSelect)
            {
                MessageWindow.Show($"Cannot select character. Invalid network state: {currentState}");
                _selectedCharacterInfo = null;
                return;
            }

            DisableInteractionDuringSelection(characterName);
            _ = _networkManager.SendSelectCharacterRequestAsync(characterName);
        }

        public override void Dispose()
        {
            UnsubscribeFromNetworkEvents();

            if (_selectionChrome != null)
            {
                _selectionChrome.CharacterSelected -= OnChromeCharacterSelected;
                _selectionChrome.EmptySlotClicked -= OnCreateCharacterRequested;
                _selectionChrome.EnterClicked -= OnEnterGameButtonClick;
                _selectionChrome.DeleteClicked -= OnDeleteCharacterButtonClick;
                _selectionChrome.BackClicked -= OnExitButtonClick;
            }

            if (_characterController != null)
            {
                _characterController.CharacterClicked -= OnControllerCharacterClicked;
                _characterController.CharacterDoubleClicked -= OnControllerCharacterDoubleClicked;
                _characterController.Dispose();
                _characterController = null;
            }

            CloseCharacterCreationDialog();
            CloseCharacterDeletionDialog();
            if (_loadingScreen != null)
            {
                Controls.Remove(_loadingScreen);
                _loadingScreen.Dispose();
                _loadingScreen = null;
            }
            RestoreDayNightCycle();
            base.Dispose();
        }

        private void SubscribeToNetworkEvents()
        {
            if (_networkManager != null)
            {
                _networkManager.EnteredGame += HandleEnteredGame;
                _networkManager.ErrorOccurred += HandleNetworkError;
                _networkManager.ConnectionStateChanged += HandleConnectionStateChange;
                _networkManager.CharacterListReceived += HandleCharacterListReceived;
                _networkManager.LogoutResponseReceived += HandleLogoutResponseReceived;
            }
        }

        private void UnsubscribeFromNetworkEvents()
        {
            if (_networkManager != null)
            {
                _networkManager.EnteredGame -= HandleEnteredGame;
                _networkManager.ErrorOccurred -= HandleNetworkError;
                _networkManager.ConnectionStateChanged -= HandleConnectionStateChange;
                _networkManager.CharacterListReceived -= HandleCharacterListReceived;
                _networkManager.LogoutResponseReceived -= HandleLogoutResponseReceived;
            }
        }

        private void HandleLogoutResponseReceived(object sender, LogOutType logoutType)
        {
            _logger.LogInformation("SelectCharacterScene.HandleLogoutResponseReceived: Type={Type}", logoutType);
        }

        private void HandleCharacterListReceived(object sender,
            List<(string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance)> characters)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                if (MuGame.Instance.ActiveScene != this)
                    return;

                bool offline = MuGame.AppSettings?.OfflineMode == true;
                if (characters == null || (!offline && characters.Count == 0))
                    return;

                try
                {
                    var newScene = new SelectCharacterScene(characters, _networkManager);
                    MuGame.Instance.ChangeScene(newScene);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error reloading SelectCharacterScene.");
                }
            });
        }

        private void HandleEnteredGame(object sender, EventArgs e)
        {
            if (!_selectedCharacterInfo.HasValue)
            {
                if (_loadingScreen != null)
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        Controls.Remove(_loadingScreen);
                        _loadingScreen.Dispose();
                        _loadingScreen = null;
                        EnableInteractionAfterSelection();
                    });
                }
                return;
            }

            var characterInfo = _selectedCharacterInfo.Value;
            MuGame.ScheduleOnMainThread(() =>
            {
                if (MuGame.Instance.ActiveScene == this)
                {
                    try
                    {
                        MuGame.Instance.ChangeScene(new GameScene(characterInfo, _networkManager));
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Exception during ChangeScene to GameScene.");
                        EnableInteractionAfterSelection();
                    }
                }
            });
        }

        private void HandleNetworkError(object sender, string errorMessage)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                _logger.LogError("SelectCharacterScene received NetworkError: {Error}", errorMessage);
                MessageWindow.Show($"Network Error: {errorMessage}");
                EnableInteractionAfterSelection();
                if (MuGame.Instance.ActiveScene == this)
                    MuGame.Instance.ChangeScene<LoginScene>();
            });
        }

        private void HandleConnectionStateChange(object sender, ClientConnectionState newState)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                if (newState == ClientConnectionState.Disconnected)
                {
                    if (!_isIntentionalLogout)
                        MessageWindow.Show("Connection lost.");

                    if (MuGame.Instance.ActiveScene == this)
                        MuGame.Instance.ChangeScene<LoginScene>();
                }
            });
        }

        private void DisableInteractionDuringSelection(string characterName)
        {
            _isSelectionInProgress = true;
            if (_selectWorld != null)
                _selectWorld.Interactive = false;
            if (_characterController != null)
            {
                foreach (var player in _characterController.Characters)
                    player.Interactive = false;
                foreach (var label in _characterController.Labels.Values)
                    label.Visible = false;
            }
            if (_loadingScreen == null)
            {
                _loadingScreen = new LoadingScreenControl { Visible = true };
                Controls.Add(_loadingScreen);
            }
            _loadingScreen.Message = $"Entering game as {characterName}...";
            _loadingScreen.Progress = 0f;
            _loadingScreen.Visible = true;
            _loadingScreen.BringToFront();
            Cursor?.BringToFront();
            RefreshSelectionUI();
        }

        private void EnableInteractionAfterSelection()
        {
            _isSelectionInProgress = false;
            if (_selectWorld != null)
                _selectWorld.Interactive = true;
            if (_characterController != null)
            {
                foreach (var player in _characterController.Characters)
                    player.Interactive = true;
                if (_characterController.ActiveCharacter != null &&
                    _characterController.Labels.TryGetValue(_characterController.ActiveCharacter, out var label))
                    label.Visible = true;
            }
            _selectedCharacterInfo = null;

            if (_loadingScreen != null)
            {
                Controls.Remove(_loadingScreen);
                _loadingScreen.Dispose();
                _loadingScreen = null;
            }

            RefreshSelectionUI();
        }

        private void OnCreateCharacterRequested(object sender, EventArgs e)
        {
            if (_characterCreationDialog != null || _characterDeletionDialog != null)
                return;

            if (_characters.Count >= ClassicCharacterSelectionControl.MaxSlots)
            {
                MessageWindow.Show($"Maximum character limit ({ClassicCharacterSelectionControl.MaxSlots}) reached.");
                return;
            }

            _characterCreationDialog = new CharacterCreationDialog();
            _characterCreationDialog.CharacterCreateRequested += OnCharacterCreateRequested;
            _characterCreationDialog.CancelRequested += OnCharacterCreationCancelled;

            Controls.Add(_characterCreationDialog);
            _characterCreationDialog.BringToFront();
            Cursor?.BringToFront();

            if (_selectWorld != null)
                _selectWorld.Interactive = false;
            RefreshSelectionUI();
        }

        private void OnCharacterCreateRequested(object sender, (string Name, CharacterClassNumber Class) data)
        {
            _logger.LogInformation("Character creation requested: Name={Name}, Class={Class}", data.Name, data.Class);
            CloseCharacterCreationDialog();

            if (MuGame.AppSettings?.OfflineMode == true)
            {
                var saveService = MuGame.OfflineSaveService;
                if (saveService == null)
                {
                    MessageWindow.Show("Offline save service is unavailable.");
                    return;
                }

                var created = saveService.CreateCharacter(data.Name, data.Class, out string error);
                if (created == null)
                {
                    MessageWindow.Show(error ?? "Failed to create character.");
                    return;
                }

                var updatedList = OfflineSaveService.ToCharacterList(saveService.Current);
                MessageWindow.Show($"Character '{created.Name}' created!");
                _networkManager?.ProcessCharacterList(updatedList);
                return;
            }

            // Online mode
            var characterService = _networkManager?.GetCharacterService();
            if (characterService != null && _networkManager.IsConnected)
            {
                _ = characterService.SendCreateCharacterRequestAsync(data.Name, data.Class);
                MessageWindow.Show($"Creating character '{data.Name}'...\nPlease wait for server response.");
                _ = RefreshCharacterListAfterDelay();
            }
            else
            {
                MessageWindow.Show("Error: Not connected to server. Cannot create character.");
            }
        }

        private async Task RefreshCharacterListAfterDelay()
        {
            await Task.Delay(2000);
            var characterService = _networkManager?.GetCharacterService();
            if (characterService != null)
                await characterService.RequestCharacterListAsync();
        }

        private void OnCharacterCreationCancelled(object sender, EventArgs e)
        {
            CloseCharacterCreationDialog();
        }

        private void OnControllerCharacterClicked(object sender, string characterName)
        {
            _currentlySelectedCharacterName = characterName;
            for (int i = 0; i < _characters.Count; i++)
            {
                if (_characters[i].Name == characterName)
                {
                    _currentCharacterIndex = i;
                    break;
                }
            }
            RefreshSelectionUI();
        }

        private void OnControllerCharacterDoubleClicked(object sender, string characterName)
        {
            CharacterSelected(characterName);
        }

        private void OnDeleteCharacterButtonClick(object sender, EventArgs e)
        {
            if (_characterDeletionDialog != null || _characterCreationDialog != null)
                return;

            if (string.IsNullOrEmpty(_currentlySelectedCharacterName))
                return;

            string characterToDelete = _currentlySelectedCharacterName;
            _characterDeletionDialog = new CharacterDeletionDialog(characterToDelete);
            _characterDeletionDialog.DeleteConfirmed += (s, securityCode) =>
            {
                CloseCharacterDeletionDialog();

                if (MuGame.AppSettings?.OfflineMode == true)
                {
                    var saveService = MuGame.OfflineSaveService;
                    string error = null;
                    if (saveService == null || !saveService.DeleteCharacter(characterToDelete, out error))
                    {
                        MessageWindow.Show(error ?? "Failed to delete character.");
                        return;
                    }

                    var updatedList = OfflineSaveService.ToCharacterList(saveService.Current);
                    _currentlySelectedCharacterName = updatedList.Count > 0 ? updatedList[0].Name : null;
                    _currentCharacterIndex = updatedList.Count > 0 ? 0 : -1;
                    MessageWindow.Show($"Character '{characterToDelete}' deleted.");
                    _networkManager?.ProcessCharacterList(updatedList);
                    return;
                }

                var characterService = _networkManager?.GetCharacterService();
                if (characterService != null)
                {
                    _ = characterService.SendDeleteCharacterRequestAsync(characterToDelete, securityCode);
                    MessageWindow.Show($"Deleting character '{characterToDelete}'...\nPlease wait for server response.");
                    _currentlySelectedCharacterName = null;
                    RefreshSelectionUI();
                }
                else
                {
                    MessageWindow.Show("Error: Cannot delete character at this time.");
                }
            };
            _characterDeletionDialog.CancelRequested += (s, args) => CloseCharacterDeletionDialog();

            Controls.Add(_characterDeletionDialog);
            _characterDeletionDialog.BringToFront();
            Cursor?.BringToFront();

            if (_selectWorld != null)
                _selectWorld.Interactive = false;
            RefreshSelectionUI();
        }

        private void CloseCharacterCreationDialog()
        {
            if (_characterCreationDialog != null)
            {
                _characterCreationDialog.CharacterCreateRequested -= OnCharacterCreateRequested;
                _characterCreationDialog.CancelRequested -= OnCharacterCreationCancelled;
                Controls.Remove(_characterCreationDialog);
                _characterCreationDialog.Dispose();
                _characterCreationDialog = null;
            }

            if (_selectWorld != null)
                _selectWorld.Interactive = true;
            RefreshSelectionUI();
        }

        private void CloseCharacterDeletionDialog()
        {
            if (_characterDeletionDialog != null)
            {
                Controls.Remove(_characterDeletionDialog);
                _characterDeletionDialog.Dispose();
                _characterDeletionDialog = null;
            }

            if (_selectWorld != null)
                _selectWorld.Interactive = true;
            RefreshSelectionUI();
        }

        public override void Update(GameTime gameTime)
        {
            if (_loadingScreen != null && _loadingScreen.Visible)
            {
                _loadingScreen.Update(gameTime);
                Cursor?.Update(gameTime);
                DebugPanel?.Update(gameTime);
                return;
            }
            if (!_initialLoadComplete && Status == GameControlStatus.Initializing)
            {
                Cursor?.Update(gameTime);
                DebugPanel?.Update(gameTime);
                return;
            }

            base.Update(gameTime);
        }

        private void SelectCharacterByIndex(int index)
        {
            if (index < 0 || index >= _characters.Count || _characterController == null)
                return;

            _currentCharacterIndex = index;
            var character = _characters[index];
            _currentlySelectedCharacterName = character.Name;
            _characterController.SetActiveCharacter(_currentCharacterIndex);
            RefreshSelectionUI();
        }

        public override void Draw(GameTime gameTime)
        {
            if (_loadingScreen != null && _loadingScreen.Visible)
            {
                GraphicsDevice.Clear(new Color(12, 12, 20));
                DrawBackground();
                _progressBar.Progress = _loadingScreen.Progress;
                _progressBar.StatusText = _loadingScreen.Message;
                _progressBar.Visible = true;
                _progressBar.Draw(gameTime);
                return;
            }

            base.Draw(gameTime);

            using (var scope = new SpriteBatchScope(
                GraphicsManager.Instance.Sprite, SpriteSortMode.Deferred,
                BlendState.AlphaBlend, SamplerState.LinearClamp,
                DepthStencilState.None, RasterizerState.CullNone,
                null, UiScaler.SpriteTransform))
            {
                Cursor?.Draw(gameTime);
                DebugPanel?.Draw(gameTime);
            }
        }

        private new void DrawBackground()
        {
            if (_backgroundTexture == null) return;

            using var scope = new SpriteBatchScope(
                GraphicsManager.Instance.Sprite, SpriteSortMode.Deferred,
                BlendState.AlphaBlend, SamplerState.LinearClamp,
                DepthStencilState.None, RasterizerState.CullNone,
                null, UiScaler.SpriteTransform);

            GraphicsManager.Instance.Sprite.Draw(_backgroundTexture,
                new Rectangle(0, 0, UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y), Color.White);
        }

        private void OnEnterGameButtonClick(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_currentlySelectedCharacterName))
            {
                MessageWindow.Show("Please select a character first.");
                return;
            }

            CharacterSelected(_currentlySelectedCharacterName);
        }

        private void OnExitButtonClick(object sender, EventArgs e)
        {
            _logger.LogInformation("Back button clicked - returning to login.");
            _isIntentionalLogout = true;
            if (MuGame.AppSettings?.OfflineMode == true)
            {
                MuGame.Instance.ChangeScene<LoginScene>();
                return;
            }
            _ = _networkManager.GetCharacterService().SendLogoutRequestAsync(LogOutType.BackToServerSelection);
        }
    }
}
