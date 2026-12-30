// GameScene.cs
using Client.Main.Controls;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Game;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Client.Main.Worlds;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using Client.Main.Objects;
using Client.Main.Core.Utilities;
using Client.Main.Networking.PacketHandling.Handlers; // For CharacterClassNumber
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Game.Map;
using Client.Main.Controls.UI.Game.Party;
using Client.Main.Controls.UI.Game.PauseMenu;
using Client.Main.Controls.UI.Game.Character;
using Client.Main.Controls.UI.Game.Trade;
using Client.Main.Controls.UI.Game.Quest;
using Microsoft.Xna.Framework.Graphics;
using Client.Main.Networking;
using System.Reflection;
using System.Diagnostics.CodeAnalysis;
using Client.Main.Controls.UI.Game.Buffs;
using Client.Main.Controls.UI.Game.Hud;
using MUnique.OpenMU.Network.Packets;
using Client.Main.Controllers;
using Client.Main.Graphics;
using Client.Main.Helpers;
using VirtualJoystickControl = Client.Main.Controls.UI.Mobile.VirtualJoystickControl;

using Client.Main.Controls.UI.Mobile;

namespace Client.Main.Scenes
{
    public partial class GameScene : BaseScene
    {
        // ──────────────────────────── Fields ────────────────────────────
        private readonly HeroObject _hero;
        private readonly MainControl _main;
        private VirtualJoystickControl _virtualJoystick;
        private MobileHudControl _mobileHud;
        private MobileTopMenuControl _mobileTopMenu;
        private MobileCharacterWindow _mobileCharacterWindow;
        private MobileInventoryPanel _mobileInventoryPanel;
        private MobileMapWarpDropdown _mobileMapWarpDropdown;
        private Client.Main.Controls.UI.Mobile.IMobileHudActionService _mobileHudActions;
        private PlayerStatusHudControl _playerStatusHud;
        private MiniMapControl _miniMap;
        private GameSceneMapController _mapController;
        private MapListControl _mapListControl;
        private ChatLogWindow _chatLog;
        private MoveCommandWindow _moveCommandWindow;
        private ChatInputBoxControl _chatInput;
        private InventoryControl _inventoryControl;
        private Controls.UI.NotificationManager _notificationManager;
        private PartyPanelControl _partyPanel;
        private readonly (string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance) _characterInfo;
        private CharacterInfoWindowControl _characterInfoWindow;
        private ILogger _logger = MuGame.AppLoggerFactory?.CreateLogger<GameScene>() ?? NullLogger<GameScene>.Instance;
        private ExperienceBarControl _experienceBar; // Bottom EXP bar & status strip (includes ping)
        private double _pingTimer = 0;
        private int? _lastPingValue = null;
        private PauseMenuControl _pauseMenu; // ESC menu
        private Controls.UI.Game.Skills.SkillQuickSlot _skillQuickSlot; // Skill quick slot
        private Controls.UI.Game.Skills.SkillSelectionPanel _skillSelectionPanel; // Skill selection panel (independent)
        private ActiveBuffsPanel _activeBuffsPanel; // Active buffs display (top-left corner)
        private Texture2D _backgroundTexture;
        private ProgressBarControl _progressBar;
        private GameSceneSkillController _skillController;
        private GameSceneNotificationController _notificationController;
        private GameScenePlayerMenuController _playerMenuController;
        private GameSceneHotkeys _hotkeys;
        private GameSceneScopeImportController _scopeImportController;
        private GameSceneObjectEditorController _objectEditorController;
        private GameSceneDuelController _duelController;
        private GameSceneChatController _chatController;
        private GameSceneUiPreloadController _uiPreloadController;
        private GameSceneWindowCloseController _windowCloseController;

        private sealed class MobileQuickItemSlot
        {
            public byte Slot;
            public byte Group;
            public short Number;
            public string ShortName = string.Empty;
        }

        private MonsterObject _lockedTarget;
        private readonly Core.Client.SkillEntryState[] _mobileSkillSlots = new Core.Client.SkillEntryState[8];
        private readonly ushort[] _cachedSkillFallbackIds = new ushort[8];
        private readonly string[] _cachedSkillFallbackLabels = new string[8];
        private int _pendingMobileSkillSlotIndex = -1;
        private readonly MobileQuickItemSlot[] _mobileQuickSlots = new MobileQuickItemSlot[4];
        private readonly MobileHudControl.QuickSlotIconType[] _mobileQuickSlotIconTypes =
        {
            MobileHudControl.QuickSlotIconType.HealthPotion,
            MobileHudControl.QuickSlotIconType.ManaPotion,
            MobileHudControl.QuickSlotIconType.Antidote,
            MobileHudControl.QuickSlotIconType.TownPortal
        };
        private readonly InventoryItem[] _mobileQuickSlotItems = new InventoryItem[4];
        private int _pendingMobileQuickSlotIndex = -1;
        private Core.Client.CharacterState _mobileObservedState;
        private Client.Main.Effects.BuffEffectController _buffEffectController;
        internal Client.Main.Effects.BuffEffectController BuffEffects => _buffEffectController;
        private Client.Main.Controls.UI.Mobile.MobileHelperSettingsModal _mobileHelperSettingsModal;
        private Client.Main.Controls.UI.Mobile.MobileGameplaySettingsModal _mobileGameplaySettingsModal;
        private double _huntRangePreviewSeconds;
        private bool _wasHeroDeadForBatteryWake;
        private BasicEffect _huntRangeRingEffect;
        private readonly VertexPositionColor[] _huntRangeRingVertices = new VertexPositionColor[65];
        private Core.Client.MuHelperConfig _helperConfig = new();
        private bool _mobileHelperEnabled;
        private double _mobileHelperAttackCooldown;
        private double _mobileHelperPotionCooldown;
        private double _mobileHelperHealCooldown;
        private double _mobileHelperLootCooldown;
        private double _mobileHelperRepairCooldown;
        private double _mobileHelperPartyCooldown;
        private double _mobileHelperReturnIdleTimer;
        private double _mobileHelperLastDamageTime;
        private double _mobileHelperElapsedSeconds;
        private Vector2 _mobileHelperOriginLocation;
        private WorldControl _mobileHelperOriginWorld;
        private bool _mobileHelperHasOrigin;
        private int _mobileHelperSkillRotateIndex;
        private readonly Dictionary<ushort, double> _mobileHelperBuffLastCast = new();
        private bool _helperRepairZenNotified;
        private bool _helperRepairLevelNotified;
        private MobileHudControl.DaggerMode _daggerMode = MobileHudControl.DaggerMode.Peace;
        private bool _autoHpEmptyNotified;
        private bool _autoMpEmptyNotified;

        // Performance optimization fields - track object IDs for O(1) lookups
        // ───────────────────────── Properties ─────────────────────────
        public HeroObject Hero => _hero;
        public ChatLogWindow ChatLog => _chatLog;
        public InventoryControl InventoryControl => _inventoryControl;
        public TradeControl TradeControl => TradeControl.Instance;
        public PauseMenuControl PauseMenu => _pauseMenu;

        public static readonly IReadOnlyDictionary<byte, Type> MapWorldRegistry = DiscoverWorlds();

        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "World registry uses reflection; trimming is not supported for scene discovery.")]
        private static IReadOnlyDictionary<byte, Type> DiscoverWorlds()
        {
            var registry = new Dictionary<byte, Type>();
            var worldTypes = Assembly.GetExecutingAssembly().GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && typeof(WalkableWorldControl).IsAssignableFrom(t));

            foreach (var type in worldTypes)
            {
                var attr = type.GetCustomAttribute<WorldInfoAttribute>();
                if (attr != null)
                {
                    if (!registry.TryAdd((byte)attr.MapId, type))
                    {
                        // Optionally log a warning about duplicate MapId
                    }
                }
            }
            return registry;
        }

        // ──────────────────────── Constructors ────────────────────────
        public GameScene((string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance) characterInfo)
        {
            _characterInfo = characterInfo;
            if (MuGame.AppSettings?.OfflineMode == true)
            {
                MuGame.OfflineWorldService?.Start();
                MuGame.OfflineSaveService?.ApplyToCharacterState(MuGame.Network.GetCharacterState());
            }
            _logger?.LogDebug($"GameScene constructor called for Character: {_characterInfo.Name} ({_characterInfo.Class})");

            // Create the hero with the appearance data from the character list
            _hero = new HeroObject(new AppearanceData(characterInfo.Appearance));

            _main = new MainControl(MuGame.Network.GetCharacterState());
            if (VirtualJoystickControl.IsSupportedPlatform)
            {
                _main.Visible = false;
                _main.Interactive = false;
            }
            Controls.Add(_main);
            _helperConfig = Core.Client.MuHelperConfigStore.Load(_characterInfo.Name, _logger);
            if (MuGame.OfflineWorldService != null)
            {
                MuGame.OfflineWorldService.HelperEnabledProvider = () => _mobileHelperEnabled;
                MuGame.OfflineWorldService.HelperConfigProvider = () => _helperConfig;
                MuGame.OfflineWorldService.SystemMessageEmitted += OnOfflineWorldSystemMessage;
                MuGame.OfflineWorldService.EquippedDurabilityChanged += OnOfflineEquippedDurabilityChanged;
                MuGame.OfflineWorldService.MonsterAttacked += OnOfflineMonsterAttacked;
            }
            Controls.Add(NpcShopControl.Instance);
            Controls.Add(VaultControl.Instance);
            Controls.Add(ChaosMixControl.Instance);
            Controls.Add(TradeControl.Instance);
            Controls.Add(QuestDialogControl.Instance);
            Controls.Add(DevilSquareEnterControl.Instance);
            Controls.Add(BloodCastleEnterControl.Instance);
            Controls.Add(BloodCastleTimeControl.Instance);
            Controls.Add(BloodCastleResultControl.Instance);

            _mapListControl = new MapListControl { Visible = false };

            _chatLog = new ChatLogWindow
            {
                X = 5,
                Y = UiScaler.VirtualSize.Y - 160 - ChatInputBoxControl.CHATBOX_HEIGHT
            };
            Controls.Add(_chatLog);

            _chatInput = new ChatInputBoxControl(_chatLog, MuGame.AppLoggerFactory)
            {
                X = (UiScaler.VirtualSize.X - ChatInputBoxControl.CHATBOX_WIDTH) / 2,
                Y = UiScaler.VirtualSize.Y - 25 - ChatInputBoxControl.CHATBOX_HEIGHT
            };
            Controls.Add(_chatInput);
            _duelController = new GameSceneDuelController(this, _chatLog, _logger);

            _notificationManager = new Controls.UI.NotificationManager();
            Controls.Add(_notificationManager);
            _notificationManager.BringToFront();
            _notificationController = new GameSceneNotificationController(_notificationManager, _chatLog);
            _notificationController.AddPending(ChatMessageHandler.TakePendingServerMessages());
            _scopeImportController = new GameSceneScopeImportController(this, _logger);

            _inventoryControl = new InventoryControl(MuGame.Network, MuGame.AppLoggerFactory);
            Controls.Add(_inventoryControl);
            _inventoryControl.HookEvents();
            _windowCloseController = new GameSceneWindowCloseController(_inventoryControl, _logger);

            _moveCommandWindow = new MoveCommandWindow(MuGame.AppLoggerFactory, MuGame.Network);
            Controls.Add(_moveCommandWindow);
            _moveCommandWindow.MapWarpRequested += OnMapWarpRequested;

            _characterInfoWindow = new CharacterInfoWindowControl { X = 20, Y = 50, Visible = false };
            Controls.Add(_characterInfoWindow);

            _partyPanel = new PartyPanelControl
            {
                Margin = new Margin { Top = 128, Left = 10 }
            };
            Controls.Add(_partyPanel);

            _chatInput.BringToFront();
            DebugPanel.BringToFront();
            Cursor.BringToFront();

            if (VirtualJoystickControl.IsSupportedPlatform)
            {
                var actionHandlers = new Client.Main.Controls.UI.Mobile.MobileHudActionHandlers
                {
                    HelperUnlockLevel = 20,
                    OpenCharacter = OnMobileCharacterPressed,
                    ToggleBatterySaver = OnMobileBatteryPressed,
                    OpenVault = OnMobileChestPressed,
                    ToggleHelper = OnMobileHelperPressed,
                    OpenHelperSettings = OnMobileHelperSettingsPressed,
                    OpenShop = OnMobileShopPressed,
                    OpenSettings = OnMobileSettingsPressed,
                    OpenInventory = OnMobileInventoryPressed,
                    OpenMapWarp = OnMobileMapHeaderPressed,
                    Attack = OnMobileAttackPressed,
                    SwordAction = OnMobileSwordModePressed,
                    ToggleTargetLock = OnMobileTargetLockPressed,
                    UseSkillSlot = OnMobileSkillSlotPressed,
                    UseQuickSlot = OnMobileLeftQuickSlotPressed,
                    ToggleChat = OnMobileChatPressed,
                    ShowNotice = msg =>
                    {
                        SetMouseInputConsumed();
                        ShowMobileNotice(msg, Client.Main.Controls.UI.Mobile.MobileHudTheme.GoldText, logToChat: false);
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    }
                };
                _mobileHudActions = MuGame.AppSettings?.OfflineMode == true
                    ? new Client.Main.Controls.UI.Mobile.OfflineMobileHudActionService(actionHandlers)
                    : new Client.Main.Controls.UI.Mobile.OnlineMobileHudActionService(
                        actionHandlers,
                        () => MuGame.Network?.SelectedServerId);

                _virtualJoystick = new VirtualJoystickControl
                {
                    InputBlocked = IsMobileCharacterModalOpen
                };
                Controls.Add(_virtualJoystick);
                _virtualJoystick.BringToFront();

                _mobileHud = new MobileHudControl
                {
                    Joystick = _virtualJoystick,
                    InputBlocked = IsMobileCharacterModalOpen,
                    CurrentDaggerMode = _daggerMode,
                    QuickSlotItemTextureResolver = ResolveMobileQuickSlotItemTexture
                };
                Controls.Add(_mobileHud);
                _mobileHud.BringToFront();
                _mobileHud.AtkPressed += _mobileHudActions.Attack;
                _mobileHud.SwordPressed += _mobileHudActions.SwordAction;
                _mobileHud.TargetLockPressed += _mobileHudActions.ToggleTargetLock;
                _mobileHud.SkillSlotPressed += _mobileHudActions.UseSkillSlot;
                _mobileHud.SkillSlotEditRequested += OnMobileSkillSlotEditRequested;
                _mobileHud.PageTogglePressed += OnMobilePageTogglePressed;
                _mobileHud.LeftQuickSlotPressed += _mobileHudActions.UseQuickSlot;
                _mobileHud.ChatPressed += _mobileHudActions.ToggleChat;

                _inventoryControl.ItemSelectedForQuickSlot += OnMobileQuickSlotItemSelected;
                _inventoryControl.QuickSlotSelectionCanceled += OnMobileQuickSlotSelectionCanceled;
                _mobileObservedState = MuGame.Network?.GetCharacterState();
                if (_mobileObservedState != null)
                {
                    _mobileObservedState.InventoryChanged += OnMobileInventoryChanged;
                    _mobileObservedState.EquipmentChanged += OnMobileEquipmentOrSkillChanged;
                    _mobileObservedState.SkillListChanged += OnMobileEquipmentOrSkillChanged;
                }

                var mobileChat = MobileHudControl.ComputeMobileChatLayout(UiScaler.VirtualSize.ToVector2());
                _chatLog.ConfigureMobileLayout(mobileChat.X, mobileChat.Width, mobileChat.BottomY, startCollapsed: false, targetHeight: mobileChat.Height);
                _chatLog.InputBlocked = IsMobileCharacterModalOpen;
                _chatLog.ChatBodyPressed += OnMobileChatBodyPressed;
                _chatLog.WhisperTargetRequested += StartWhisperToPlayer;
                UpdateMobileChatPositions();

                _miniMap = new MiniMapControl(this)
                {
                    InputBlocked = IsMobileCharacterModalOpen
                };
                _miniMap.ConfigureMobileDockedMode();
                _miniMap.HeaderPressed += _mobileHudActions.OpenMapWarp;
                Controls.Add(_miniMap);
                _miniMap.BringToFront();

                _mobileTopMenu = new MobileTopMenuControl
                {
                    InputBlocked = IsMobileCharacterModalOpen,
                    TopToggleOn = true,
                    BatterySaverActive = MuGame.Instance?.IsBatterySaverEnabled ?? false,
                    HelperUnlockLevel = _mobileHudActions.HelperUnlockLevel
                };
                _mobileTopMenu.MailPressed += _mobileHudActions.OpenMail;
                _mobileTopMenu.GuildPressed += _mobileHudActions.OpenGuild;
                _mobileTopMenu.ShopPressed += _mobileHudActions.OpenShop;
                _mobileTopMenu.SettingsPressed += _mobileHudActions.OpenSettings;
                _mobileTopMenu.InventoryPressed += _mobileHudActions.OpenInventory;
                _mobileTopMenu.BatteryPressed += _mobileHudActions.ToggleBatterySaver;
                _mobileTopMenu.ChestPressed += _mobileHudActions.OpenVault;
                _mobileTopMenu.CalendarPressed += _mobileHudActions.OpenCalendar;
                _mobileTopMenu.HelperPressed += _mobileHudActions.ToggleHelper;
                _mobileTopMenu.HelperSettingsPressed += _mobileHudActions.OpenHelperSettings;
                _mobileTopMenu.TopToggleChanged += OnMobileHudToggleChanged;
                Controls.Add(_mobileTopMenu);
                _mobileTopMenu.BringToFront();

                _mobileMapWarpDropdown = new MobileMapWarpDropdown();
                _mobileMapWarpDropdown.SetHeaderRectProvider(() => MiniMapControl.ComputeMobileDockedLayout(UiScaler.VirtualSize).HeaderRect);
                _mobileMapWarpDropdown.MapSelected += OnMobileMapWarpSelected;
                _mobileMapWarpDropdown.MapBlocked += msg =>
                {
                    SetMouseInputConsumed();
                    ShowMobileNotice(msg, new Color(255, 160, 120), logToChat: false);
                };
                _mobileMapWarpDropdown.Closed += SyncMobileMapDropdownState;
                Controls.Add(_mobileMapWarpDropdown);

                _mobileCharacterWindow = new MobileCharacterWindow(_inventoryControl);
                _mobileCharacterWindow.SkillPanelRequested += OnCharacterSkillPanelRequested;
                Controls.Add(_mobileCharacterWindow);

                _mobileInventoryPanel = new MobileInventoryPanel(_inventoryControl);
                _mobileInventoryPanel.Closed += SyncMobileInventoryVisibility;
                _mobileInventoryPanel.NoticeRequested += (msg, color) => ShowMobileNotice(msg, color, logToChat: false);
                _mobileInventoryPanel.QuickSlotHitTestProvider = pt =>
                    _mobileHud != null && _mobileHud.TryHitTestQuickSlotActualPoint(pt, out int idx) ? idx : -1;
                _mobileInventoryPanel.QuickSlotHighlightChanged = idx =>
                {
                    if (_mobileHud != null)
                        _mobileHud.HighlightQuickSlotIndex = idx;
                };
                _mobileInventoryPanel.QuickSlotAssignRequested = OnMobileQuickSlotAssignedFromInventory;
                Controls.Add(_mobileInventoryPanel);
                NpcShopControl.Instance?.ConfigureMobileDockedMode();

                _mobileHelperSettingsModal = new Client.Main.Controls.UI.Mobile.MobileHelperSettingsModal();
                _mobileHelperSettingsModal.SaveRequested += OnMobileHelperSettingsSaved;
                Controls.Add(_mobileHelperSettingsModal);

                EnsureMobileGameplaySettingsModal();
                SyncMobileInventoryVisibility();
            }


            // Pause/ESC menu
            _pauseMenu = new PauseMenuControl();
            Controls.Add(_pauseMenu);
            _pauseMenu.BringToFront();

            // Skill selection panel (independent, not child of quick slot)
            _skillSelectionPanel = new Controls.UI.Game.Skills.SkillSelectionPanel();
            Controls.Add(_skillSelectionPanel);

            // Skill quick slot
            _skillQuickSlot = new Controls.UI.Game.Skills.SkillQuickSlot(MuGame.Network.GetCharacterState());
            _skillQuickSlot.SetSelectionPanel(_skillSelectionPanel); // Connect panel
            Controls.Add(_skillQuickSlot);
            _skillQuickSlot.BringToFront();
            if (VirtualJoystickControl.IsSupportedPlatform)
            {
                // Mobile HUD replaces the bottom-center SkillQuickSlot; keep it non-interactive
                // so the invisible box does not intercept taps over the chat log or chat input.
                _skillQuickSlot.Visible = false;
                _skillQuickSlot.Interactive = false;

                _skillSelectionPanel.SkillSelected += OnMobileSkillSelectedFromPanel;
                _skillSelectionPanel.SkillAssignedToSlot += OnMobileSkillAssignedToSlot;
                _skillSelectionPanel.SkillCleared += OnMobileSkillCleared;
                _skillSelectionPanel.TargetSlotChanged += OnMobileTargetSlotChanged;
                _skillSelectionPanel.Closed += OnMobileSkillPanelClosed;
                Client.Main.Controls.UI.Game.Skills.SkillIconAtlas.PreloadAtlases();
                LoadMobileSkillSlots();
                RefreshMobileSkillSlotLabels();
                RefreshMobileQuickSlotLabels();
            }
            _skillController = new GameSceneSkillController(
                this,
                _skillQuickSlot,
                _logger,
                player => (_duelController?.IsDuelAttackTarget(player) == true) || CanPkAttackPlayer(player));

            // Player status HUD (top-left corner: avatar + HP/MP/AG bars)
            _playerStatusHud = new PlayerStatusHudControl(MuGame.Network.GetCharacterState());
            if (VirtualJoystickControl.IsSupportedPlatform)
            {
                _playerStatusHud.Joystick = _virtualJoystick;
                _playerStatusHud.AvatarInputBlocked = IsMobileCharacterModalOpen;
                _playerStatusHud.AvatarPressed += _mobileHudActions.OpenCharacter;
            }
            Controls.Add(_playerStatusHud);
            _playerStatusHud.BringToFront();

            // Experience bar (thin full-width bar flush at bottom edge, includes bottom info strip)
            _experienceBar = new ExperienceBarControl(MuGame.Network.GetCharacterState());
            if (_mobileHudActions != null)
            {
                _experienceBar.SetServerLabel(_mobileHudActions.GetServerLabel());
            }
            Controls.Add(_experienceBar);
            _experienceBar.BringToFront();

            // Active buffs panel (below player status HUD)
            _activeBuffsPanel = new ActiveBuffsPanel(MuGame.Network.GetCharacterState())
            {
                Y = 98
            };
            Controls.Add(_activeBuffsPanel);
            _activeBuffsPanel.BringToFront();

            // Duel HUD scoreboard (top center, visible only during duel)
            var duelHud = new DuelHudControl(MuGame.Network.GetCharacterState());
            Controls.Add(duelHud);
            duelHud.BringToFront();

            // Devil Square countdown HUD (bottom center)
            Controls.Add(DevilSquareCountdownControl.Instance);
            DevilSquareCountdownControl.Instance.BringToFront();
            _playerMenuController = new GameScenePlayerMenuController(this, StartWhisperToPlayer, _duelController.OnDuelRequestedFromContextMenu);
            _playerMenuController.Initialize();
            _objectEditorController = new GameSceneObjectEditorController(this, _logger);
            _objectEditorController.Initialize();
            _hotkeys = new GameSceneHotkeys(
                this,
                _pauseMenu,
                _playerMenuController,
                _moveCommandWindow,
                _inventoryControl,
                _characterInfoWindow,
                _chatInput,
                _chatLog,
                _objectEditorController,
                _logger);

            try
            {
                _backgroundTexture = MuGame.Instance.Content.Load<Texture2D>("Background");
            }
            catch (Exception ex)
            {
                _logger?.LogDebug($"[GameScene] Background load failed: {ex.Message}");
            }

            _progressBar = new ProgressBarControl();
            Controls.Add(_progressBar);
            _mapController = new GameSceneMapController(
                this,
                _main,
                _progressBar,
                _chatLog,
                _chatInput,
                _mapListControl,
                DebugPanel,
                Cursor,
                _scopeImportController,
                _logger);
            _mapController.EnsureLoadingScreen();
            _chatController = new GameSceneChatController(_mapController, _duelController, _chatLog, _logger);
            _chatInput.MessageSendRequested += _chatController.OnChatMessageSendRequested;
            _uiPreloadController = new GameSceneUiPreloadController(this, _logger);

            // Start pre-loading common UI assets in background to prevent freezes
            // This runs async and won't block scene initialization
            _ = _uiPreloadController.StartPreloadAsync();
        }

        public GameScene() : this(GetCharacterInfoFromState())
        {
        }

        public GameScene((string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance) characterInfo, NetworkManager networkManager)
            : this(characterInfo)
        {
            // Optionally store networkManager if needed in the future
        }

        private static (string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance) GetCharacterInfoFromState()
        {
            var state = MuGame.Network?.GetCharacterState();
            if (state != null)
            {
                return (state.Name ?? "Unknown", state.Class, state.Level, Array.Empty<byte>());
            }
            return ("Unknown", CharacterClassNumber.DarkKnight, 1, Array.Empty<byte>());
        }

        // ───────────────────── Content Loading (Progressive) ─────────────────────
        private void UpdateLoadProgress(string message, float progress)
        {
            MuGame.ScheduleOnMainThread(() => // Ensure UI updates are on the main thread
            {
                _mapController?.UpdateLoadProgress(message, progress);
            });
        }

        protected override async Task LoadSceneContentWithProgress(Action<string, float> progressCallback)
        {
            try
            {
                UpdateLoadProgress("Initializing Game Scene...", 0.0f);

                // 1. Hero Setup
                UpdateLoadProgress("Setting up hero info...", 0.05f);

                var charState = MuGame.Network?.GetCharacterState();
                if (charState == null)
                {
                    UpdateLoadProgress("Error: CharacterState is null.", 1.0f);
                    _logger?.LogDebug("CharacterState is null in GameScene.Load, cannot proceed.");
                    _main.Visible = false;
                    return;
                }

                _hero.CharacterClass = _characterInfo.Class;
                _hero.Name = _characterInfo.Name;

                charState.UpdateCoreCharacterInfo(
                    charState.Id,
                    _characterInfo.Name,
                    _characterInfo.Class,
                    _characterInfo.Level,
                    charState.PositionX,
                    charState.PositionY,
                    charState.MapId
                );

                _hero.NetworkId = charState.Id;
                _hero.Location = new Vector2(charState.PositionX, charState.PositionY);
                _logger?.LogDebug($"GameScene.LoadSceneContentWithProgress: _hero.NetworkId set to {charState.Id:X4}, Location set to ({charState.PositionX}, {charState.PositionY}).");

                UpdateLoadProgress("Hero info applied.", 0.1f);
                if (_windowCloseController != null)
                {
                    _hero.PlayerMoved += _windowCloseController.OnHeroMoved;
                    _hero.PlayerTookDamage += _windowCloseController.OnHeroTookDamage;
                }
                _hero.PlayerTookDamage += OnHelperHeroTookDamage;

                // 2. Determine Initial World (Quick)
                UpdateLoadProgress("Determining initial world...", 0.15f);
                Type initialWorldType = typeof(LorenciaWorld);
                if (charState != null && MapWorldRegistry.TryGetValue((byte)charState.MapId, out var mappedType))
                {
                    initialWorldType = mappedType;
                }
                else
                {
                    _logger?.LogDebug($"GameScene.Load: Unknown MapId: {charState?.MapId}. Defaulting to Lorencia.");
                }
                UpdateLoadProgress($"Initial world: {initialWorldType.Name}.", 0.2f);

                // 3. Instantiate and Initialize World
                UpdateLoadProgress($"Loading world: {initialWorldType.Name}...", 0.25f);

                if (World != null)
                {
                    Controls.Remove(World);
                    World.Dispose();
                    World = null;
                }

                var worldInstance = (WorldControl)Activator.CreateInstance(initialWorldType);
                if (worldInstance is WalkableWorldControl walkable)
                {
                    _logger?.LogDebug($"GameScene.LoadSceneContentWithProgress: About to assign _hero to walkable.Walker. _hero.NetworkId: {_hero.NetworkId:X4}");

                    walkable.Walker = _hero;
                    _logger?.LogDebug($"GameScene.LoadSceneContentWithProgress: Assigned _hero ({_hero.NetworkId:X4}) to walkableWorld.Walker.");

                    _scopeImportController?.EnsureWalkerNetworkId(walkable, charState.Id, "after assignment and verification");

                    _logger?.LogDebug($"GameScene.LoadSceneContentWithProgress: Walker.NetworkId after assignment and verification: {walkable.Walker?.NetworkId:X4}");
                }

                Controls.Add(worldInstance);
                World = worldInstance;

                World.Objects.Add(_hero);
                _logger?.LogDebug($"GameScene.LoadSceneContentWithProgress: Added _hero to World.Objects.");

                await worldInstance.Initialize();
                UpdateLoadProgress($"World {initialWorldType.Name} initialized.", 0.6f);

                if (worldInstance is WalkableWorldControl walkableAfterInit)
                {
                    _logger?.LogDebug($"GameScene.LoadSceneContentWithProgress: Walker.NetworkId after world initialization: {walkableAfterInit.Walker?.NetworkId:X4}");

                    _scopeImportController?.EnsureWalkerNetworkId(walkableAfterInit, charState.Id, "after world initialization");
                    _logger?.LogDebug($"GameScene.LoadSceneContentWithProgress: Walker.NetworkId after fix: {walkableAfterInit.Walker?.NetworkId:X4}");
                }

                // 4. Load Hero Assets
                UpdateLoadProgress("Loading hero assets...", 0.65f);
                if (_hero.Status == GameControlStatus.NonInitialized || _hero.Status == GameControlStatus.Initializing)
                {
                    ushort expectedNetworkId = charState.Id;
                    _logger?.LogDebug($"GameScene.LoadSceneContentWithProgress: _hero.NetworkId before Load(): {_hero.NetworkId:X4}");

                    await _hero.Load();

                    _logger?.LogDebug($"GameScene.LoadSceneContentWithProgress: _hero.NetworkId after Load(): {_hero.NetworkId:X4}");
                    _scopeImportController?.EnsureHeroNetworkId(expectedNetworkId, "after hero Load()");
                }
                UpdateLoadProgress("Hero assets loaded.", 0.80f);

                // 5. Import Pending Objects
                UpdateLoadProgress("Importing nearby entities...", 0.85f);
                if (World.Status == GameControlStatus.Ready)
                {
                    await (_scopeImportController?.ImportPendingRemotePlayersAsync() ?? Task.CompletedTask);
                    await (_scopeImportController?.ImportPendingNpcsMonstersAsync() ?? Task.CompletedTask);
                    await (_scopeImportController?.ImportPendingDroppedItemsAsync() ?? Task.CompletedTask);
                }
                else
                {
                    _logger?.LogDebug($"GameScene.Load: World not ready after Initialize (Status: {World.Status}). Pending objects may not import correctly.");
                }
                UpdateLoadProgress("Entities imported.", 0.95f);

                // Preload sounds for dropped items
                UpdateLoadProgress("Preloading sounds...", 0.96f);
                PreloadSounds();
                UpdateLoadProgress("Sounds preloaded.", 0.965f);

                // Preload NPC and monster textures
                UpdateLoadProgress("Preloading NPC textures...", 0.97f);
                // Skip preloading to avoid blocking
                UpdateLoadProgress("NPC textures preloaded.", 0.975f);

                // Preload UI textures so opening windows doesn't cause stalls
                UpdateLoadProgress("Preloading UI textures...", 0.98f);
                // Skip preloading to avoid blocking
                UpdateLoadProgress("UI textures preloaded.", 0.99f);

                if (World is WalkableWorldControl finalWalkable)
                {
                    _logger?.LogDebug($"GameScene.LoadSceneContentWithProgress: FINAL CHECK - Walker.NetworkId: {finalWalkable.Walker?.NetworkId:X4}, CharState.Id: {charState.Id:X4}");

                    // One last check and fix if needed
                    _scopeImportController?.EnsureWalkerNetworkId(finalWalkable, charState.Id, "final verification");
                    _logger?.LogDebug($"GameScene.LoadSceneContentWithProgress: After final fix - Walker.NetworkId: {finalWalkable.Walker?.NetworkId:X4}");
                }

                // Finalize
                _mapController?.UpdateLoadProgress("Game ready!", 1.0f);
                _main.Visible = !VirtualJoystickControl.IsSupportedPlatform;
                _mapController?.UpdateMapName();

                string enteredMapName = !string.IsNullOrWhiteSpace(World?.Name) ? World.Name : initialWorldType.Name;
                string heroName = !string.IsNullOrWhiteSpace(_characterInfo.Name) ? _characterInfo.Name : charState.Name;
                bool isOffline = MuGame.AppSettings?.OfflineMode == true;
                MuGame.ScheduleOnMainThread(() =>
                {
                    if (Configuration.GameSettingsStore.Current.ShowLoginNotifications)
                    {
                        _chatLog?.AddMessage("System", "Chào mừng đến với MU Online!", MessageType.System);
                        _chatLog?.AddMessage("System", $"Đã vào {enteredMapName} ({heroName} - Lv.{charState.Level}).", MessageType.System);
                        if (isOffline)
                        {
                            _chatLog?.AddMessage("System", "Chế độ Offline đã sẵn sàng.", MessageType.System);
                        }
                    }
                    ApplyLiveGameSettings();
                });
            }
            finally
            {
                _mapController?.DisposeLoadingScreen();
                if (_progressBar != null)
                {
                    _progressBar.Visible = false;
                }
            }
        }

        public override async Task Load()
        {
            // This method is called by BaseScene.Initialize() if LoadSceneContentWithProgress is not overridden,
            // OR if the overridden method calls base.Load().
            // For GameScene, we want the progressive loading, so we'll call it from here if this Load is hit.
            // However, with the new structure, InitializeWithProgressReporting should call LoadSceneContentWithProgress directly.
            // This is a fallback / ensures old paths might still work or for clarity.
            if (Status == GameControlStatus.Initializing) // Check if we are already in the new init flow
            {
                await LoadSceneContentWithProgress(UpdateLoadProgress);
            }
            else
            {
                // Fallback to old behavior or log a warning
                _logger?.LogDebug("GameScene.Load() called outside of InitializeWithProgressReporting flow. Consider refactoring.");
                await base.Load(); // Which is empty in BaseScene, then calls derived GameScene's old Load logic
            }
        }

        private async void OnMapWarpRequested(int mapIndex, string mapDisplayName)
        {
            _logger?.LogDebug($"Player requested warp to map index: {mapIndex}");
            var mapName = mapDisplayName;
            if (MuGame.AppSettings?.OfflineMode == true)
            {
                ShowMobileNotice($"Chưa hỗ trợ dịch chuyển offline ({mapName}).", new Color(255, 220, 120));
                return;
            }

            _chatLog.AddMessage("System", $"Warping to {mapName} (ID {mapIndex})...", MessageType.System);

            try
            {
                await MuGame.Network.SendWarpRequestAsync((ushort)mapIndex);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, $"Error sending warp request for map index {mapIndex}.");
                _chatLog.AddMessage("System", $"Error warping: {ex.Message}", MessageType.Error);
            }
        }

        // ─────────────────── Map Change Logic (Remains largely the same) ───────────────────
        public async Task ChangeMap([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type worldType)
        {
            if (_mapController != null)
            {
                await _mapController.ChangeMap(worldType);
            }
        }

        public async Task ChangeMap<T>() where T : WalkableWorldControl, new()
        {
            await ChangeMap(typeof(T));
        }

        // ─────────────────── Notification Handling ───────────────────
        public void ShowNotificationMessage(ServerMessage.MessageType messageType, string message)
        {
            _notificationController?.Enqueue(messageType, message);
        }

        // ─────────────────────────── Update Loop ───────────────────────────
        public override void Update(GameTime gameTime)
        {
            MobileInputGuard.BeginFrame(
                MuGame.Instance != null ? MuGame.Instance.Touch : default,
                Mouse.GetState().LeftButton == ButtonState.Pressed);

            if (_mapController?.IsChangingWorld == true)
            {
                _virtualJoystick?.Reset();
                Hero?.EndJoystickMovement();
                _mapController.UpdateLoading(gameTime);
                return;
            }

            _virtualJoystick?.ProcessTouchInput();
            if (World != null && World.Status == GameControlStatus.Ready)
            {
                if (_buffEffectController == null && MuGame.Network?.GetBuffManager() is { } buffMgr)
                {
                    _buffEffectController = new Client.Main.Effects.BuffEffectController(
                        buffMgr, MuGame.AppLoggerFactory ?? Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
                }
                if (_hero != null)
                {
                    _buffEffectController?.EnsureLocalManaShield(this, _hero.NetworkId);
                }

                // Apply joystick input before base.Update so Hero animation, speed,
                // walk/run state, and facing update on the exact same frame (zero 1-frame lag).
                UpdateJoystickMovement(gameTime);
            }
            if (_mobileHud != null)
            {
                UpdateMobileChatPositions();
                RefreshMobileSkillSlotLabels();
            }

            if (_mobileTopMenu != null)
            {
                _mobileTopMenu.SettingsActive = _mobileGameplaySettingsModal?.Visible == true || _pauseMenu?.Visible == true;
                _mobileTopMenu.InventoryActive =
                    _mobileInventoryPanel?.Visible == true ||
                    _inventoryControl?.Visible == true;
                _mobileTopMenu.BatterySaverActive = MuGame.Instance?.IsBatterySaverEnabled ?? false;
                _mobileTopMenu.HelperActive = _mobileHelperEnabled;
            }

            if (_huntRangePreviewSeconds > 0)
                _huntRangePreviewSeconds = Math.Max(0, _huntRangePreviewSeconds - gameTime.ElapsedGameTime.TotalSeconds);

            var currentKeyboardState = MuGame.Instance.Keyboard;
            var previousKeyboardState = MuGame.Instance.PrevKeyboard;

            base.Update(gameTime);
            _hotkeys?.HandleGlobal(currentKeyboardState, previousKeyboardState);

            _notificationManager?.Update(gameTime);
            _notificationController?.ProcessPending();

            if (World is WalkableWorldControl walkableWorld)
            {
                ScopeHandler.PumpNpcSpawnQueue(walkableWorld);
            }

            if (World == null || World.Status != GameControlStatus.Ready)
            {
                _virtualJoystick?.Reset();
                Hero?.EndJoystickMovement();
                _playerMenuController?.ResetOnWorldUnavailable();
                _skillController?.ClearPending();
                if (_lockedTarget != null)
                {
                    _lockedTarget = null;
                    _mobileHud?.SetTargetLockActive(false);
                }
                return;
            }

            bool isHeroDeadNow = Hero != null && (Hero.IsDead || (MuGame.Network?.GetCharacterState()?.CurrentHealth ?? 1) == 0);
            if (isHeroDeadNow && !_wasHeroDeadForBatteryWake &&
                MuGame.Instance?.IsBatterySaverEnabled == true &&
                Configuration.GameSettingsStore.Current.BatterySaverWakeOnDeath)
            {
                MuGame.Instance.SetBatterySaver(false);
                if (_mobileTopMenu != null)
                    _mobileTopMenu.BatterySaverActive = false;
                ShowMobileNotice("Nhân vật đã chết - Đã tắt tiết kiệm pin.", MobileHudTheme.StatusWarn);
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            }
            _wasHeroDeadForBatteryWake = isHeroDeadNow;

            if (_lockedTarget != null && (_lockedTarget.IsDead || _lockedTarget.World != World || !_lockedTarget.Visible))
            {
                _lockedTarget = null;
                _mobileHud?.SetTargetLockActive(false);
            }

            if (_virtualJoystick?.Visible == true && _virtualJoystick.IsConsumingInput)
                SetMouseInputConsumed();
            if (_mobileHelperPotionCooldown > 0)
                _mobileHelperPotionCooldown = Math.Max(0, _mobileHelperPotionCooldown - gameTime.ElapsedGameTime.TotalSeconds);
            UpdateMobileHelper(gameTime);
            UpdateAutoPotions(gameTime);

            var uiMouse = MuGame.Instance.UiMouseState;
            var prevUiMouse = MuGame.Instance.PrevUiMouseState;
            _playerMenuController?.Update(gameTime, currentKeyboardState, uiMouse, prevUiMouse);
            _skillController?.Update();

            // Handle attack clicks on monsters with proper validation
            if (!IsMouseInputConsumedThisFrame &&
                MouseHoverObject is MonsterObject targetMonster &&
                MuGame.Instance.Mouse.LeftButton == ButtonState.Pressed &&
                MuGame.Instance.PrevMouseState.LeftButton == ButtonState.Released) // Fresh press
            {
                if (Hero != null &&
                    !Hero.IsDead && // Don't attack if player is dead
                    !targetMonster.IsDead &&
                    targetMonster.World == World && // Ensure same world
                    Vector2.Distance(Hero.Location, targetMonster.Location) <= Hero.GetAttackRangeTiles()) // Check range
                {
                    Hero.Attack(targetMonster);
                    SetMouseInputConsumed(); // Consume the click
                }
            }

            // Handle attack clicks on duel opponents or PK targets when PK mode is active
            if (!IsMouseInputConsumedThisFrame &&
                MouseHoverObject is PlayerObject targetPlayer &&
                targetPlayer != _hero &&
                ((_duelController?.IsDuelAttackTarget(targetPlayer) == true) || CanPkAttackPlayer(targetPlayer)) &&
                MuGame.Instance.Mouse.LeftButton == ButtonState.Pressed &&
                MuGame.Instance.PrevMouseState.LeftButton == ButtonState.Released) // Fresh press
            {
                if (Hero != null &&
                    !Hero.IsDead &&
                    !targetPlayer.IsDead &&
                    targetPlayer.World == World)
                {
                    Hero.Attack(targetPlayer);
                    SetMouseInputConsumed();
                }
            }

            // Handle skill usage with right-click
            _skillController?.HandleRightClickSkillUsage();
            _hotkeys?.HandleInWorld(currentKeyboardState, previousKeyboardState);

            // Update ping every 5 seconds to reduce network overhead
            _pingTimer += gameTime.ElapsedGameTime.TotalSeconds;
            if (_pingTimer >= 5.0)
            {
                _pingTimer = 0;
                _ = UpdatePingAsync();
            }
        }

        private void OnMobileAttackPressed()
        {
            if (World == null || World.Status != GameControlStatus.Ready || Hero == null || Hero.IsDead)
                return;

            // Block normal attacks and swing animation inside safe zone.
            if (Hero.IsInSafeZone())
                return;

            float attackRange = Hero.GetAttackRangeTiles();
            MonsterObject target = GetValidLockedTarget();
            if (target == null)
            {
                target = FindNearestMonster(attackRange);
            }

            if (target != null)
            {
                Hero.Attack(target);
                return;
            }

            if (_daggerMode == MobileHudControl.DaggerMode.Pk)
            {
                PlayerObject targetPlayer = FindNearestAttackablePlayer(attackRange);
                if (targetPlayer != null)
                {
                    Hero.Attack(targetPlayer);
                    return;
                }
            }

            // In offline mode without spawned MonsterObject entities in World.Monsters,
            // still play the hero's swing animation so ATK provides immediate feedback outside safe zones.
            if (MuGame.AppSettings?.OfflineMode == true &&
                !Hero.IsMoving &&
                !Hero.IsAttackOrSkillAnimationPlaying())
            {
                var attackAction = Hero.GetAttackAnimation();
                Hero.PlayAction((ushort)attackAction);
            }
        }

        private void OnMobileSwordModePressed()
        {
            SetMouseInputConsumed();
            _daggerMode = _daggerMode switch
            {
                MobileHudControl.DaggerMode.Peace => MobileHudControl.DaggerMode.Pk,
                MobileHudControl.DaggerMode.Pk => MobileHudControl.DaggerMode.AutoPotion,
                _ => MobileHudControl.DaggerMode.Peace
            };

            if (_daggerMode == MobileHudControl.DaggerMode.AutoPotion)
            {
                _autoHpEmptyNotified = false;
                _autoMpEmptyNotified = false;
            }

            if (_mobileHud != null)
            {
                _mobileHud.CurrentDaggerMode = _daggerMode;
            }

            switch (_daggerMode)
            {
                case MobileHudControl.DaggerMode.Pk:
                    ShowMobileNotice("Chế độ: PK", MobileHudTheme.StatusBad);
                    break;
                case MobileHudControl.DaggerMode.AutoPotion:
                    ShowMobileNotice("Chế độ: Auto bơm máu/mana", MobileHudTheme.StatusGood);
                    break;
                default:
                    ShowMobileNotice("Chế độ: Hoà bình", MobileHudTheme.WhiteSoft);
                    break;
            }

            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private bool CanPkAttackPlayer(PlayerObject targetPlayer)
        {
            if (_daggerMode != MobileHudControl.DaggerMode.Pk)
                return false;

            if (targetPlayer == null || targetPlayer == Hero || targetPlayer.IsDead || targetPlayer.World != World)
                return false;

            if (Hero == null || Hero.IsDead || Hero.IsInSafeZone() || targetPlayer.IsInSafeZone())
                return false;

            if (Configuration.GameSettingsStore.Current.DisableGuildAlliancePk &&
                MuGame.Network?.GetScopeManager()?.IsSameGuildAsLocalPlayer(targetPlayer.NetworkId) == true)
            {
                return false;
            }

            return true;
        }

        private PlayerObject FindNearestAttackablePlayer(float maxRange)
        {
            if (World == null || Hero == null || _daggerMode != MobileHudControl.DaggerMode.Pk)
                return null;

            var players = World.Players;
            if (players == null || players.Count == 0)
                return null;

            float maxDistSq = maxRange == float.MaxValue ? float.MaxValue : maxRange * maxRange;
            float bestDistSq = maxDistSq;
            PlayerObject nearest = null;
            Vector2 heroPos = Hero.Location;

            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                if (!CanPkAttackPlayer(player) || !player.Visible)
                    continue;

                float distSq = Vector2.DistanceSquared(heroPos, player.Location);
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    nearest = player;
                }
            }

            return nearest;
        }

        private void OnMobileTargetLockPressed()
        {
            if (World == null || World.Status != GameControlStatus.Ready || Hero == null || Hero.IsDead)
            {
                _lockedTarget = null;
                _mobileHud?.SetTargetLockActive(false);
                return;
            }

            if (_lockedTarget != null)
            {
                _lockedTarget = null;
                _mobileHud?.SetTargetLockActive(false);
                _chatLog?.AddMessage("System", "Target unlocked.", MessageType.System);
                return;
            }

            var nearest = FindNearestMonster(float.MaxValue);
            _lockedTarget = nearest;
            _mobileHud?.SetTargetLockActive(nearest != null);

            if (nearest != null)
            {
                _chatLog?.AddMessage("System", $"Target locked: {nearest.DisplayName}.", MessageType.System);
            }
            else
            {
                _chatLog?.AddMessage("System", "No monsters nearby.", MessageType.System);
            }
        }

        private void OnMobileSkillSlotPressed(int slotIndex)
        {
            if ((uint)slotIndex >= 4 || _mobileHud == null)
                return;

            if (World == null || World.Status != GameControlStatus.Ready || Hero == null || Hero.IsDead)
                return;

            int globalIndex = _mobileHud.SkillPageIndex * 4 + slotIndex;
            var assignedSkill = _mobileSkillSlots[globalIndex];
            if (assignedSkill == null)
            {
                OpenMobileSkillPickerForSlot(slotIndex);
                return;
            }

            var charState = MuGame.Network?.GetCharacterState();
            var assignCheck = SkillEligibilityService.CheckAssignable(charState, assignedSkill.SkillId);
            if (assignCheck != SkillEligibilityResult.Ok)
            {
                _mobileSkillSlots[globalIndex] = null;
                SaveMobileSkillSlots();
                RefreshMobileSkillSlotLabels();
                ShowMobileNotice(SkillEligibilityService.FormatFailureMessage(assignCheck, assignedSkill.SkillId), MobileHudTheme.StatusWarn);
                return;
            }

            var target = GetMobileSkillTarget(assignedSkill.SkillId);
            if (_skillController != null &&
                !_skillController.TryCastSkillForMobile(assignedSkill, target, out var failureReason))
            {
                float remainCd = _skillController.GetRemainingCooldownSeconds(assignedSkill.SkillId);
                string msg = SkillEligibilityService.FormatFailureMessage(failureReason, assignedSkill.SkillId, remainCd);
                if (!string.IsNullOrEmpty(msg))
                {
                    ShowMobileNotice(msg, MobileHudTheme.StatusWarn, logToChat: false);
                }
            }
        }

        private void OnMobileSkillSlotEditRequested(int slotIndex)
        {
            if ((uint)slotIndex >= 4 || _mobileHud == null)
                return;

            OpenMobileSkillPickerForSlot(slotIndex);
        }

        private void OpenMobileSkillPickerForSlot(int slotIndex)
        {
            if ((uint)slotIndex >= 4 || _mobileHud == null || _skillSelectionPanel == null)
                return;

            var charState = MuGame.Network?.GetCharacterState();
            if (charState == null)
                return;

            int globalIndex = _mobileHud.SkillPageIndex * 4 + slotIndex;
            if (_skillSelectionPanel.Visible && _pendingMobileSkillSlotIndex == globalIndex)
            {
                _skillSelectionPanel.Close();
                return;
            }

            _pendingMobileSkillSlotIndex = globalIndex;
            if (_chatInput?.Visible == true)
                _chatInput.Hide();

            bool isInSafeZone = IsHeroInSafeZone();
            bool hasParty = MuGame.Network?.GetPartyManager()?.IsPartyActive() == true;
            string pageLabel = _mobileHud.SkillPageIndex == 0 ? "Trang 1/2" : "Trang 2/2";
            _skillSelectionPanel.OpenForSlotAssignment(
                charState,
                slotIndex,
                GetCurrentMobilePageSkillLabels(),
                pageLabel,
                GetCurrentMobilePageSkillIds(),
                isInSafeZone,
                hasParty);
            _skillSelectionPanel.BringToFront();
        }

        private bool IsHeroInSafeZone()
        {
            if (Hero == null || World is not WalkableWorldControl walkable)
                return false;

            var flags = walkable.Terrain.RequestTerrainFlag((int)Hero.Location.X, (int)Hero.Location.Y);
            return flags.HasFlag(Client.Data.ATT.TWFlags.SafeZone);
        }

        private bool IsMobileCharacterModalOpen()
            => _mobileCharacterWindow?.Visible == true ||
               _skillSelectionPanel?.Visible == true ||
               _mobileHelperSettingsModal?.Visible == true ||
               _mobileGameplaySettingsModal?.Visible == true;

        private void OnMobileCharacterPressed()
        {
            SetMouseInputConsumed();
            if (_chatInput?.Visible == true)
                _chatInput.Hide();
            if (_mobileMapWarpDropdown?.Visible == true)
                _mobileMapWarpDropdown.Close();
            if (_mobileInventoryPanel?.Visible == true)
                _mobileInventoryPanel.HidePanel();
            if (_mobileHelperSettingsModal?.Visible == true)
                _mobileHelperSettingsModal.Close();
            if (_mobileGameplaySettingsModal?.Visible == true)
                _mobileGameplaySettingsModal.Close();
            if (_mobileCharacterWindow != null)
            {
                _mobileCharacterWindow.Toggle();
                return;
            }

            if (_characterInfoWindow == null)
                return;

            if (_characterInfoWindow.Visible)
            {
                _characterInfoWindow.HideWindow();
            }
            else
            {
                _characterInfoWindow.ShowWindow();
            }
        }

        private void OnCharacterSkillPanelRequested()
        {
            var charState = MuGame.Network?.GetCharacterState();
            if (charState == null || _skillSelectionPanel == null)
                return;

            SetMouseInputConsumed();
            if (_chatInput?.Visible == true)
                _chatInput.Hide();
            if (_mobileHud != null)
            {
                if (_skillSelectionPanel.Visible)
                {
                    _skillSelectionPanel.Close();
                    return;
                }

                int pageOffset = _mobileHud.SkillPageIndex * 4;
                int activeSlot = 0;
                for (int i = 0; i < 4; i++)
                {
                    if (_mobileSkillSlots[pageOffset + i] == null)
                    {
                        activeSlot = i;
                        break;
                    }
                }

                OpenMobileSkillPickerForSlot(activeSlot);
            }
            else
            {
                if (_skillSelectionPanel.Visible)
                    _skillSelectionPanel.Close();
                else
                    _skillSelectionPanel.Open(charState);
            }
        }

        private void OnMobileSkillAssignedToSlot(int slotIndex, Core.Client.SkillEntryState skill)
        {
            if (_mobileHud == null || (uint)slotIndex >= 4 || skill == null)
                return;

            var charState = MuGame.Network?.GetCharacterState();
            var check = SkillEligibilityService.CheckAssignable(charState, skill.SkillId);
            if (check != SkillEligibilityResult.Ok)
            {
                ShowMobileNotice(SkillEligibilityService.FormatFailureMessage(check, skill.SkillId), MobileHudTheme.StatusWarn, logToChat: false);
                return;
            }

            int globalIndex = _mobileHud.SkillPageIndex * 4 + slotIndex;
            AssignMobileSkillUnique(globalIndex, skill);
        }

        private void OnMobileSkillCleared(int slotIndex)
        {
            if (_mobileHud == null || (uint)slotIndex >= 4)
                return;

            int globalIndex = _mobileHud.SkillPageIndex * 4 + slotIndex;
            _mobileSkillSlots[globalIndex] = null;
            _pendingMobileSkillSlotIndex = -1;
            SaveMobileSkillSlots();
            RefreshMobileSkillSlotLabels();
            _skillSelectionPanel?.UpdateAssignedSlotLabels(GetCurrentMobilePageSkillLabels(), GetCurrentMobilePageSkillIds());
        }

        private void OnMobileTargetSlotChanged(int slotIndex)
        {
            if (_mobileHud == null || (uint)slotIndex >= 4)
                return;

            _pendingMobileSkillSlotIndex = _mobileHud.SkillPageIndex * 4 + slotIndex;
        }

        private void AssignMobileSkillUnique(int globalIndex, Core.Client.SkillEntryState skill)
        {
            if ((uint)globalIndex >= (uint)_mobileSkillSlots.Length || skill == null)
                return;

            var ids = new ushort[_mobileSkillSlots.Length];
            for (int i = 0; i < _mobileSkillSlots.Length; i++)
                ids[i] = _mobileSkillSlots[i]?.SkillId ?? 0;

            int movedFrom = Core.Client.SkillSlotConfigStore.AssignSlotUnique(ids, globalIndex, skill.SkillId);
            if (movedFrom >= 0)
            {
                _mobileSkillSlots[movedFrom] = null;
                string skillName = SkillDatabase.GetSkillName(skill.SkillId);
                ShowMobileNotice($"Đã chuyển {skillName} từ ô {(movedFrom % 4) + 1} sang ô {(globalIndex % 4) + 1}.", MobileHudTheme.GoldText, logToChat: false);
            }

            _mobileSkillSlots[globalIndex] = skill;
            SaveMobileSkillSlots();
            RefreshMobileSkillSlotLabels();
            _skillSelectionPanel?.UpdateAssignedSlotLabels(GetCurrentMobilePageSkillLabels(), GetCurrentMobilePageSkillIds());
        }

        private string[] GetCurrentMobilePageSkillLabels()
        {
            var labels = new string[4];
            int pageOffset = (_mobileHud?.SkillPageIndex ?? 0) * 4;
            for (int i = 0; i < 4; i++)
            {
                var skill = _mobileSkillSlots[pageOffset + i];
                labels[i] = skill != null ? FormatShortSkillLabel(skill.SkillId) : null;
            }
            return labels;
        }

        private ushort[] GetCurrentMobilePageSkillIds()
        {
            var ids = new ushort[4];
            int pageOffset = (_mobileHud?.SkillPageIndex ?? 0) * 4;
            for (int i = 0; i < 4; i++)
            {
                ids[i] = _mobileSkillSlots[pageOffset + i]?.SkillId ?? 0;
            }
            return ids;
        }

        private void OnMobileSkillSelectedFromPanel(Core.Client.SkillEntryState skill)
        {
            if (_pendingMobileSkillSlotIndex < 0 || _pendingMobileSkillSlotIndex >= _mobileSkillSlots.Length || skill == null)
                return;

            int targetIdx = _pendingMobileSkillSlotIndex;
            _pendingMobileSkillSlotIndex = -1;
            AssignMobileSkillUnique(targetIdx, skill);
        }

        private void OnMobileSkillPanelClosed()
        {
            _pendingMobileSkillSlotIndex = -1;
        }

        private void OnMobilePageTogglePressed()
        {
            RefreshMobileSkillSlotLabels();
            if (_skillSelectionPanel != null && _skillSelectionPanel.Visible)
            {
                _skillSelectionPanel.UpdateAssignedSlotLabels(GetCurrentMobilePageSkillLabels(), GetCurrentMobilePageSkillIds());
            }
        }

        private void OnMobileEquipmentOrSkillChanged()
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                RevalidateMobileSkillSlots();
                RefreshMobileSkillSlotLabels();
                if (_skillSelectionPanel?.Visible == true)
                {
                    _skillSelectionPanel.RefreshEligibleList();
                    _skillSelectionPanel.UpdateAssignedSlotLabels(GetCurrentMobilePageSkillLabels(), GetCurrentMobilePageSkillIds());
                }
            });
        }

        private string ResolveActiveCharacterKey()
        {
            var state = MuGame.Network?.GetCharacterState();
            if (state != null && !string.IsNullOrWhiteSpace(state.Name) && state.Name != "???")
                return state.Name;
            return _characterInfo.Name;
        }

        private CharacterClassNumber ResolveActiveCharacterClass()
        {
            var state = MuGame.Network?.GetCharacterState();
            return state != null ? state.Class : _characterInfo.Class;
        }

        private void LoadMobileSkillSlots()
        {
            var charState = MuGame.Network?.GetCharacterState();
            var savedIds = Core.Client.SkillSlotConfigStore.Load(
                ResolveActiveCharacterKey(),
                ResolveActiveCharacterClass(),
                charState,
                _logger);

            for (int i = 0; i < _mobileSkillSlots.Length; i++)
            {
                ushort sid = i < savedIds.Length ? savedIds[i] : (ushort)0;
                if (sid != 0 && charState != null)
                {
                    _mobileSkillSlots[i] = charState.GetSkill(sid);
                }
                else
                {
                    _mobileSkillSlots[i] = null;
                }
            }
        }

        private void SaveMobileSkillSlots()
        {
            var ids = new ushort[_mobileSkillSlots.Length];
            for (int i = 0; i < _mobileSkillSlots.Length; i++)
                ids[i] = _mobileSkillSlots[i]?.SkillId ?? 0;

            Core.Client.SkillSlotConfigStore.Save(
                ResolveActiveCharacterKey(),
                ResolveActiveCharacterClass(),
                ids,
                _logger);
        }

        private void RevalidateMobileSkillSlots()
        {
            var charState = MuGame.Network?.GetCharacterState();
            if (charState == null)
                return;

            bool changed = false;
            for (int i = 0; i < _mobileSkillSlots.Length; i++)
            {
                var slot = _mobileSkillSlots[i];
                if (slot == null)
                    continue;

                if (SkillEligibilityService.CheckAssignable(charState, slot.SkillId) != SkillEligibilityResult.Ok)
                {
                    _mobileSkillSlots[i] = null;
                    changed = true;
                }
                else
                {
                    // Keep SkillEntryState synchronized with latest skill level from server/save.
                    var latest = charState.GetSkill(slot.SkillId);
                    if (latest != null)
                        _mobileSkillSlots[i] = latest;
                }
            }

            if (changed)
                SaveMobileSkillSlots();
        }

        private void OnMobileLeftQuickSlotPressed(int slotIndex)
        {
            if ((uint)slotIndex >= (uint)Math.Clamp(Configuration.GameSettingsStore.Current.QuickSlotCount, 1, 4) || _inventoryControl == null)
                return;

            if (World == null || World.Status != GameControlStatus.Ready)
                return;

            var assignedType = _mobileQuickSlotIconTypes[slotIndex];
            if (assignedType == MobileHudControl.QuickSlotIconType.None)
                return;

            var charState = MuGame.Network?.GetCharacterState();
            if (charState != null &&
                TryFindAutoQuickSlotItem(assignedType, charState, out byte resolvedSlot, out int totalCount) &&
                totalCount > 0 &&
                charState.GetInventoryItems().TryGetValue(resolvedSlot, out var rawData))
            {
                var definition = ItemDatabase.GetItemDefinition(rawData);
                _inventoryControl.ConsumeInventorySlot(resolvedSlot, definition);

                // In offline mode, immediately move the hero back to town after using a Town Portal Scroll.
                if (assignedType == MobileHudControl.QuickSlotIconType.TownPortal && MuGame.AppSettings?.OfflineMode == true)
                {
                    TeleportHeroToTownOffline();
                    _chatLog?.AddMessage("System", "Đã dùng cuộn về thành.", MessageType.System);
                }

                RefreshMobileQuickSlotLabels();
                return;
            }

            string missingName = assignedType switch
            {
                MobileHudControl.QuickSlotIconType.HealthPotion => "bình máu",
                MobileHudControl.QuickSlotIconType.ManaPotion => "bình mana",
                MobileHudControl.QuickSlotIconType.Antidote => "giải độc",
                _ => "cuộn về thành"
            };
            _chatLog?.AddMessage("System", $"Đã hết {missingName}.", MessageType.System);
            RefreshMobileQuickSlotLabels();
        }

        private void OnMobileQuickSlotAssignedFromInventory(int slotIndex, byte itemSlot, InventoryItem item)
        {
            if ((uint)slotIndex >= 4 || item?.RawData == null)
                return;

            if (!ItemDataParser.TryGetGroupAndNumber(item.RawData, out byte group, out short number))
                return;

            var mappedType = MapQuickSlotIconType(group, number);
            if (mappedType == MobileHudControl.QuickSlotIconType.None)
            {
                ShowMobileNotice("Vật phẩm này không thể gán vào ô nhanh.", new Color(255, 134, 120), logToChat: false);
                return;
            }

            _mobileQuickSlotIconTypes[slotIndex] = mappedType;
            RefreshMobileQuickSlotLabels();
        }

        private static MobileHudControl.QuickSlotIconType MapQuickSlotIconType(byte group, short number)
        {
            if (group != Core.OfflineItemCodec.GroupPotions)
                return MobileHudControl.QuickSlotIconType.None;

            return number switch
            {
                0 or Core.OfflineItemCodec.ItemSmallHealingPotion or Core.OfflineItemCodec.ItemHealingPotion or Core.OfflineItemCodec.ItemLargeHealingPotion
                    => MobileHudControl.QuickSlotIconType.HealthPotion,
                Core.OfflineItemCodec.ItemSmallManaPotion or Core.OfflineItemCodec.ItemManaPotion or Core.OfflineItemCodec.ItemLargeManaPotion
                    => MobileHudControl.QuickSlotIconType.ManaPotion,
                Core.OfflineItemCodec.ItemAntidote
                    => MobileHudControl.QuickSlotIconType.Antidote,
                Core.OfflineItemCodec.ItemTownPortalScroll
                    => MobileHudControl.QuickSlotIconType.TownPortal,
                _ => MobileHudControl.QuickSlotIconType.None
            };
        }

        private void TeleportHeroToTownOffline()
        {
            if (Hero == null)
                return;

            if (World is not LorenciaWorld)
            {
                _ = ChangeMap<LorenciaWorld>();
                return;
            }

            float tx = Core.OfflineSaveService.DefaultPositionX;
            float ty = Core.OfflineSaveService.DefaultPositionY;
            float wx = (tx + 0.5f) * Constants.TERRAIN_SCALE;
            float wy = (ty + 0.5f) * Constants.TERRAIN_SCALE;
            float wz = World?.Terrain?.RequestTerrainHeight(wx, wy) ?? 0f;

            Hero.StopMovement();
            Hero.Location = new Vector2(tx, ty);
            Hero.Position = new Vector3(wx, wy, wz);
            Hero.MoveTargetPosition = Vector3.Zero;
        }

        private void OnMobileQuickSlotItemSelected(byte itemSlot, byte[] rawData)
        {
            if (_pendingMobileQuickSlotIndex < 0 || _pendingMobileQuickSlotIndex >= _mobileQuickSlots.Length)
                return;

            if (rawData == null || !ItemDataParser.TryGetGroupAndNumber(rawData, out byte group, out short number))
            {
                _pendingMobileQuickSlotIndex = -1;
                return;
            }

            string fullName = ItemDatabase.GetItemDefinition(rawData)?.Name ?? ItemDatabase.GetItemName(rawData) ?? "Item";
            _mobileQuickSlots[_pendingMobileQuickSlotIndex] = new MobileQuickItemSlot
            {
                Slot = itemSlot,
                Group = group,
                Number = number,
                ShortName = FormatShortItemLabel(group, number, fullName)
            };
            var mappedType = MapQuickSlotIconType(group, number);
            if (mappedType != MobileHudControl.QuickSlotIconType.None)
                _mobileQuickSlotIconTypes[_pendingMobileQuickSlotIndex] = mappedType;
            _pendingMobileQuickSlotIndex = -1;
            RefreshMobileQuickSlotLabels();
        }

        private void OnMobileQuickSlotSelectionCanceled()
        {
            _pendingMobileQuickSlotIndex = -1;
        }

        private void OnMobileInventoryChanged()
        {
            MuGame.ScheduleOnMainThread(RefreshMobileQuickSlotLabels);
        }

        private void RefreshMobileSkillSlotLabels()
        {
            if (_mobileHud == null)
                return;

            var charState = MuGame.Network?.GetCharacterState();
            bool isInSafeZone = IsHeroInSafeZone();
            bool isHeroDead = Hero?.IsDead == true;
            bool hasParty = MuGame.Network?.GetPartyManager()?.IsPartyActive() == true;

            int pageOffset = _mobileHud.SkillPageIndex * 4;
            for (int i = 0; i < 4; i++)
            {
                int globalIdx = pageOffset + i;
                var skill = _mobileSkillSlots[globalIdx];
                if (skill == null || skill.SkillId == 0)
                {
                    _cachedSkillFallbackIds[globalIdx] = 0;
                    _cachedSkillFallbackLabels[globalIdx] = null;
                    _mobileHud.SetSkillSlot(i, 0, 0, 0, isUsable: false, 0f, 0f, null);
                    continue;
                }

                if (_cachedSkillFallbackIds[globalIdx] != skill.SkillId)
                {
                    _cachedSkillFallbackIds[globalIdx] = skill.SkillId;
                    _cachedSkillFallbackLabels[globalIdx] = FormatShortSkillLabel(skill.SkillId);
                }

                var def = SkillDatabase.GetSkillDefinition(skill.SkillId);
                float remainCd = _skillController != null ? _skillController.GetRemainingCooldownSeconds(skill.SkillId) : 0f;
                float totalCd = _skillController != null ? _skillController.GetTotalCooldownSeconds(skill.SkillId) : 0f;
                bool isUsable = SkillEligibilityService.CanUseSkillNow(
                    charState,
                    skill.SkillId,
                    isInSafeZone: isInSafeZone,
                    isHeroDead: isHeroDead,
                    isOnCooldown: remainCd > 0.01f,
                    hasParty: hasParty,
                    checkResources: true) == SkillEligibilityResult.Ok;

                _mobileHud.SetSkillSlot(
                    i,
                    skill.SkillId,
                    def?.MagicIcon ?? 0,
                    def?.SkillUseType ?? 0,
                    isUsable,
                    remainCd,
                    totalCd,
                    _cachedSkillFallbackLabels[globalIdx]);
            }
        }

        private void RefreshMobileQuickSlotLabels()
        {
            if (_mobileHud == null)
                return;

            var charState = MuGame.Network?.GetCharacterState();
            for (int i = 0; i < 4; i++)
            {
                var iconType = _mobileQuickSlotIconTypes[i];
                int totalCount = 0;
                byte resolvedSlot = 0;
                bool found = charState != null &&
                             iconType != MobileHudControl.QuickSlotIconType.None &&
                             TryFindAutoQuickSlotItem(iconType, charState, out resolvedSlot, out totalCount);

                if (found && totalCount > 0 &&
                    (iconType == MobileHudControl.QuickSlotIconType.HealthPotion ||
                     iconType == MobileHudControl.QuickSlotIconType.ManaPotion) &&
                    charState.GetInventoryItems().TryGetValue(resolvedSlot, out var rawData) &&
                    rawData != null)
                {
                    if (_mobileQuickSlotItems[i] == null ||
                        !_mobileQuickSlotItems[i].RawData.AsSpan().SequenceEqual(rawData))
                    {
                        var def = ItemDatabase.GetItemDefinition(rawData);
                        _mobileQuickSlotItems[i] = def != null
                            ? new InventoryItem(def, Point.Zero, rawData, durability: ItemDatabase.GetItemDurability(rawData))
                            : null;
                    }

                    if (iconType == MobileHudControl.QuickSlotIconType.HealthPotion)
                        _autoHpEmptyNotified = false;
                    else if (iconType == MobileHudControl.QuickSlotIconType.ManaPotion)
                        _autoMpEmptyNotified = false;
                }
                else
                {
                    _mobileQuickSlotItems[i] = null;
                }

                _mobileHud.SetQuickSlotItem(i, totalCount > 0 ? iconType : MobileHudControl.QuickSlotIconType.None, totalCount);
            }
        }

        private Texture2D ResolveMobileQuickSlotItemTexture(
            int slotIndex,
            MobileHudControl.QuickSlotIconType iconType,
            int width,
            int height,
            GameTime gameTime)
        {
            if ((uint)slotIndex >= 4 || _inventoryControl == null)
                return null;

            if (iconType != MobileHudControl.QuickSlotIconType.HealthPotion &&
                iconType != MobileHudControl.QuickSlotIconType.ManaPotion)
            {
                return null;
            }

            var item = _mobileQuickSlotItems[slotIndex];
            if (item == null)
                return null;

            return _inventoryControl.ResolveItemTextureForUi(item, width, height, gameTime);
        }

        private static bool TryFindAutoQuickSlotItem(
            MobileHudControl.QuickSlotIconType iconType,
            Core.Client.CharacterState state,
            out byte resolvedSlot,
            out int totalCount)
        {
            resolvedSlot = 0;
            totalCount = 0;
            int bestPriority = int.MaxValue;
            bool found = false;

            foreach (var kvp in state.GetInventoryItems())
            {
                if (kvp.Key < InventoryControl.InventorySlotOffsetConstant || kvp.Value == null)
                    continue;

                if (!ItemDataParser.TryGetGroupAndNumber(kvp.Value, out byte g, out short n))
                    continue;

                if (g != Core.OfflineItemCodec.GroupPotions)
                    continue;

                int priority = GetAutoQuickSlotPriority(iconType, n);
                if (priority < 0)
                    continue;

                byte dur = ItemDatabase.GetItemDurability(kvp.Value);
                totalCount += Math.Max(1, (int)dur);

                if (!found || priority < bestPriority || (priority == bestPriority && kvp.Key < resolvedSlot))
                {
                    found = true;
                    bestPriority = priority;
                    resolvedSlot = kvp.Key;
                }
            }

            return found;
        }

        private static int GetAutoQuickSlotPriority(MobileHudControl.QuickSlotIconType iconType, short itemNumber)
        {
            return iconType switch
            {
                MobileHudControl.QuickSlotIconType.HealthPotion => itemNumber switch
                {
                    Core.OfflineItemCodec.ItemHealingPotion => 0,
                    Core.OfflineItemCodec.ItemLargeHealingPotion => 1,
                    Core.OfflineItemCodec.ItemSmallHealingPotion => 2,
                    0 => 3, // Apple
                    _ => -1
                },
                MobileHudControl.QuickSlotIconType.ManaPotion => itemNumber switch
                {
                    Core.OfflineItemCodec.ItemManaPotion => 0,
                    Core.OfflineItemCodec.ItemLargeManaPotion => 1,
                    Core.OfflineItemCodec.ItemSmallManaPotion => 2,
                    _ => -1
                },
                MobileHudControl.QuickSlotIconType.Antidote => itemNumber == Core.OfflineItemCodec.ItemAntidote ? 0 : -1,
                MobileHudControl.QuickSlotIconType.TownPortal => itemNumber == Core.OfflineItemCodec.ItemTownPortalScroll ? 0 : -1,
                _ => -1
            };
        }

        private MonsterObject GetValidLockedTarget()
        {
            if (_lockedTarget == null)
                return null;

            if (_lockedTarget.IsDead || _lockedTarget.World != World || !_lockedTarget.Visible)
            {
                _lockedTarget = null;
                _mobileHud?.SetTargetLockActive(false);
                return null;
            }

            return _lockedTarget;
        }

        private MonsterObject GetMobileSkillTarget(ushort skillId)
        {
            var locked = GetValidLockedTarget();
            if (locked != null)
                return locked;

            uint skillRange = SkillDatabase.GetSkillRange(skillId);
            float maxRange = skillRange > 0 ? skillRange : 8f;
            return FindNearestMonster(maxRange);
        }

        private MonsterObject FindNearestMonster(float maxRange)
        {
            if (World == null || Hero == null)
                return null;

            var monsters = World.Monsters;
            if (monsters == null || monsters.Count == 0)
                return null;

            float maxDistSq = maxRange == float.MaxValue ? float.MaxValue : maxRange * maxRange;
            float bestDistSq = maxDistSq;
            MonsterObject nearest = null;
            Vector2 heroPos = Hero.Location;

            for (int i = 0; i < monsters.Count; i++)
            {
                var monster = monsters[i];
                if (monster == null || monster.IsDead || monster.World != World || !monster.Visible)
                    continue;

                float distSq = Vector2.DistanceSquared(heroPos, monster.Location);
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    nearest = monster;
                }
            }

            return nearest;
        }

        private static bool TryResolveQuickSlotEntry(
            MobileQuickItemSlot entry,
            Core.Client.CharacterState state,
            out byte resolvedSlot,
            out int totalCount)
        {
            resolvedSlot = 0;
            totalCount = 0;
            bool foundSlot = false;

            var items = state.GetInventoryItems();
            if (items.TryGetValue(entry.Slot, out var preferredRaw) &&
                preferredRaw != null &&
                ItemDataParser.TryGetGroupAndNumber(preferredRaw, out byte pg, out short pn) &&
                pg == entry.Group && pn == entry.Number)
            {
                resolvedSlot = entry.Slot;
                foundSlot = true;
            }

            foreach (var kvp in items)
            {
                if (kvp.Key < InventoryControl.InventorySlotOffsetConstant || kvp.Value == null)
                    continue;

                if (!ItemDataParser.TryGetGroupAndNumber(kvp.Value, out byte g, out short n))
                    continue;

                if (g != entry.Group || n != entry.Number)
                    continue;

                if (!foundSlot)
                {
                    resolvedSlot = kvp.Key;
                    foundSlot = true;
                }

                byte dur = ItemDatabase.GetItemDurability(kvp.Value);
                totalCount += Math.Max(1, (int)dur);
            }

            if (foundSlot)
                entry.Slot = resolvedSlot;

            return foundSlot;
        }

        private static string FormatShortSkillLabel(ushort skillId)
        {
            string name = SkillDatabase.GetSkillName(skillId);
            if (string.IsNullOrWhiteSpace(name))
                return $"S{skillId}";

            string trimmed = name.Trim();
            int spaceIdx = trimmed.IndexOf(' ');
            if (spaceIdx > 0 && spaceIdx <= 6)
                return trimmed.Substring(0, spaceIdx);

            return trimmed.Length <= 5 ? trimmed : trimmed.Substring(0, 5);
        }

        private static string FormatShortItemLabel(byte group, short number, string fullName)
        {
            if (group == Core.OfflineItemCodec.GroupPotions)
            {
                return number switch
                {
                    0 => "APL",
                    1 => "HP-",
                    2 => "HP",
                    3 => "HP+",
                    4 => "MP-",
                    5 => "MP",
                    6 => "MP+",
                    _ => TruncateItemLabel(fullName)
                };
            }

            return TruncateItemLabel(fullName);
        }

        private static string TruncateItemLabel(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName))
                return "ITM";

            string trimmed = fullName.Trim();
            return trimmed.Length <= 4 ? trimmed : trimmed.Substring(0, 4);
        }

        private void OnMobileChatPressed()
        {
#if DEBUG
            MuGame.DiagnosticLog?.Invoke(
                $"[ChatFlow] OnMobileChatPressed: chatInputNull={_chatInput == null}, " +
                $"visible={_chatInput?.Visible}, overlayOpen={_chatInput?.IsChatOverlayOpen}, " +
                $"overlayHandlerSet={ChatInputBoxControl.PlatformChatOverlayHandler != null}, " +
                $"handlerSet={TextFieldControl.PlatformKeyboardHandler != null}, " +
                $"isKbOpen={TextFieldControl.IsMobileKeyboardOpen}, " +
                $"blockTouch={TextFieldControl.ShouldBlockGameTouch}");
#endif

            if (_chatInput == null)
                return;

            if (ChatInputBoxControl.PlatformChatOverlayHandler != null)
            {
                if (_chatInput.IsChatOverlayOpen)
                {
                    _chatInput.CloseMobileChatOverlay();
                }
                else
                {
                    _chatInput.TryOpenMobileChatOverlay();
                }
                UpdateMobileChatPositions();
                return;
            }

            if (_chatInput.Visible)
            {
#if DEBUG
                MuGame.DiagnosticLog?.Invoke("[ChatFlow] OnMobileChatPressed: hiding _chatInput");
#endif
                _chatInput.Hide();
            }
            else
            {
#if DEBUG
                MuGame.DiagnosticLog?.Invoke("[ChatFlow] OnMobileChatPressed: calling _chatInput.Show()");
#endif
                _chatInput.Show();
#if DEBUG
                MuGame.DiagnosticLog?.Invoke("[ChatFlow] OnMobileChatPressed: calling _chatInput.OpenChatKeyboard()");
#endif
                _chatInput.OpenChatKeyboard();
            }

            UpdateMobileChatPositions();
        }

        private void OnMobileChatBodyPressed()
        {
#if DEBUG
            MuGame.DiagnosticLog?.Invoke(
                $"[ChatFlow] OnMobileChatBodyPressed: chatInputNull={_chatInput == null}, " +
                $"visible={_chatInput?.Visible}, overlayOpen={_chatInput?.IsChatOverlayOpen}, " +
                $"overlayHandlerSet={ChatInputBoxControl.PlatformChatOverlayHandler != null}, " +
                $"handlerSet={TextFieldControl.PlatformKeyboardHandler != null}, " +
                $"isKbOpen={TextFieldControl.IsMobileKeyboardOpen}, " +
                $"blockTouch={TextFieldControl.ShouldBlockGameTouch}");
#endif

            if (_chatInput == null)
                return;

            if (ChatInputBoxControl.PlatformChatOverlayHandler != null)
            {
                _chatInput.TryOpenMobileChatOverlay();
                UpdateMobileChatPositions();
                return;
            }

            if (!_chatInput.Visible)
            {
#if DEBUG
                MuGame.DiagnosticLog?.Invoke("[ChatFlow] OnMobileChatBodyPressed: calling _chatInput.Show()");
#endif
                _chatInput.Show();
            }

#if DEBUG
            MuGame.DiagnosticLog?.Invoke("[ChatFlow] OnMobileChatBodyPressed: calling _chatInput.OpenChatKeyboard()");
#endif
            _chatInput.OpenChatKeyboard();
            UpdateMobileChatPositions();
        }

        private void EnsureMobileGameplaySettingsModal()
        {
            if (_mobileGameplaySettingsModal != null)
                return;

            _mobileGameplaySettingsModal = new MobileGameplaySettingsModal
            {
                GetHuntRange = () => _helperConfig.HuntRange,
                SetHuntRange = range =>
                {
                    int clamped = Math.Clamp(range, Core.Client.MuHelperConfig.MinRange, Core.Client.MuHelperConfig.MaxRange);
                    if (_helperConfig.HuntRange == clamped)
                        return;

                    _helperConfig.HuntRange = clamped;
                    _huntRangePreviewSeconds = 2.5;

                    string charName = MuGame.Network?.GetCharacterState()?.Name;
                    if (string.IsNullOrWhiteSpace(charName) || charName == "???")
                        charName = _characterInfo.Name;
                    Core.Client.MuHelperConfigStore.Save(charName, _helperConfig, _logger);
                }
            };
            Controls.Add(_mobileGameplaySettingsModal);
        }

        private void OnMobileSettingsPressed()
        {
            SetMouseInputConsumed();

            if (_chatInput?.Visible == true)
                _chatInput.Hide();
            if (_mobileMapWarpDropdown?.Visible == true)
                _mobileMapWarpDropdown.Close();
            if (_mobileInventoryPanel?.Visible == true)
                _mobileInventoryPanel.HidePanel();
            if (_mobileCharacterWindow?.Visible == true)
                _mobileCharacterWindow.HideWindow();
            if (_mobileHelperSettingsModal?.Visible == true)
                _mobileHelperSettingsModal.Close();
            if (_pauseMenu?.Visible == true)
                _pauseMenu.Visible = false;

            EnsureMobileGameplaySettingsModal();
            _mobileGameplaySettingsModal.Toggle();
            if (_mobileGameplaySettingsModal.Visible)
            {
                _mobileGameplaySettingsModal.BringToFront();
                FocusControl = _mobileGameplaySettingsModal;
            }
            else if (FocusControl == _mobileGameplaySettingsModal)
            {
                FocusControl = null;
            }

            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        public void NotifyHudMessage(string message, Color? color = null, bool logToChat = false)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            ShowMobileNotice(message, color ?? MobileHudTheme.StatusWarn, logToChat);
        }

        public void ApplyLiveGameSettings()
        {
            SyncMobileInventoryVisibility();
            _chatLog?.RefreshFontScale();
            UpdateMobileChatPositions();
        }

        private void OnOfflineWorldSystemMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            MuGame.ScheduleOnMainThread(() =>
            {
                _chatLog?.AddMessage("System", message, MessageType.System);
            });
        }

        private void OnOfflineEquippedDurabilityChanged(byte slot, byte durability)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                MuGame.Network?.GetCharacterState()?.UpdateItemDurability(slot, durability);
            });
        }

        private void OnOfflineMonsterAttacked(Core.OfflineMonsterInfo monsterInfo)
        {
            if (monsterInfo == null)
                return;

            byte mx = monsterInfo.X;
            byte my = monsterInfo.Y;
            MuGame.ScheduleOnMainThread(() =>
            {
                if (World?.Monsters == null || _hero == null)
                    return;

                MonsterObject nearest = null;
                float bestDistSq = 16f; // within 4 tiles
                for (int i = 0; i < World.Monsters.Count; i++)
                {
                    var m = World.Monsters[i];
                    if (m == null || m.IsDead || !m.Visible || m.Status == GameControlStatus.Disposed)
                        continue;

                    float dx = m.Location.X - mx;
                    float dy = m.Location.Y - my;
                    float dSq = dx * dx + dy * dy;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        nearest = m;
                    }
                }

                if (nearest != null)
                {
                    double now = MuGame.Instance?.GameTime?.TotalGameTime.TotalSeconds ?? 0d;
                    nearest.ApplyNormalAttack(_hero.NetworkId, now, target: _hero);
                }
            });
        }

        private void ShowMobileNotice(string message, Color color, bool logToChat = true)
        {
            _notificationManager?.ShowTransientNotification("mobile_notice", message, color, 1.5f);
            if (logToChat)
            {
                _chatLog?.AddMessage("System", message, MessageType.System);
            }
        }

        private void OnMobileUnsupportedPressed()
        {
            SetMouseInputConsumed();
            ShowMobileNotice("Chưa hỗ trợ", new Color(255, 220, 120), logToChat: false);
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void OnMobileChestPressed()
        {
            SetMouseInputConsumed();
            if (NpcShopControl.Instance?.Visible == true)
            {
                NpcShopControl.Instance.CloseWindow();
            }

            VaultControl.Instance?.ToggleWindow();
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        public void ClearMobileInventorySelection()
        {
            _mobileInventoryPanel?.ClearSelection();
        }

        private void OnMobileShopPressed()
        {
            SetMouseInputConsumed();
            if (VaultControl.Instance?.Visible == true)
            {
                VaultControl.Instance.CloseWindow();
            }

            if (NpcShopControl.Instance != null)
            {
                bool opening = !NpcShopControl.Instance.Visible;
                NpcShopControl.Instance.ToggleWindow();
                if (opening && _mobileInventoryPanel != null && !_mobileInventoryPanel.Visible)
                {
                    _mobileInventoryPanel.ShowPanel();
                    SyncMobileInventoryVisibility();
                }
            }
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void OnMobileHelperSettingsPressed()
        {
            SetMouseInputConsumed();
            if (_chatInput?.Visible == true)
                _chatInput.Hide();
            if (_mobileMapWarpDropdown?.Visible == true)
                _mobileMapWarpDropdown.Close();
            if (_mobileInventoryPanel?.Visible == true)
                _mobileInventoryPanel.HidePanel();
            if (_mobileCharacterWindow?.Visible == true)
                _mobileCharacterWindow.HideWindow();
            if (_mobileGameplaySettingsModal?.Visible == true)
                _mobileGameplaySettingsModal.Close();

            if (_mobileHelperSettingsModal == null)
            {
                _mobileHelperSettingsModal = new Client.Main.Controls.UI.Mobile.MobileHelperSettingsModal();
                _mobileHelperSettingsModal.SaveRequested += OnMobileHelperSettingsSaved;
                Controls.Add(_mobileHelperSettingsModal);
            }

            _mobileHelperSettingsModal.Toggle(_helperConfig);
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void OnMobileHelperSettingsSaved(Core.Client.MuHelperConfig updated)
        {
            if (updated == null)
                return;

            _helperConfig = updated.Clone();
            _helperRepairZenNotified = false;
            _helperRepairLevelNotified = false;
            _autoHpEmptyNotified = false;
            _autoMpEmptyNotified = false;

            string charName = MuGame.Network?.GetCharacterState()?.Name;
            if (string.IsNullOrWhiteSpace(charName) || charName == "???")
                charName = _characterInfo.Name;

            bool saved = Core.Client.MuHelperConfigStore.Save(charName, _helperConfig, _logger);
            ShowMobileNotice(
                saved ? "Đã lưu cài đặt Helper." : "Đã áp dụng cài đặt Helper (không thể ghi file).",
                saved ? MobileHudTheme.StatusGood : MobileHudTheme.StatusWarn);
        }

        private void OnMobileMapHeaderPressed()
        {
            if (IsMobileCharacterModalOpen() || _mobileInventoryPanel?.Visible == true)
                return;

            SetMouseInputConsumed();
            if (_mobileMapWarpDropdown != null)
            {
                _mobileMapWarpDropdown.Toggle();
                SyncMobileMapDropdownState();
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            if (_moveCommandWindow != null)
            {
                _moveCommandWindow.ToggleVisibility();
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            }
        }

        private void SyncMobileMapDropdownState()
        {
            if (_miniMap != null)
                _miniMap.IsWarpDropdownOpen = _mobileMapWarpDropdown?.Visible == true;
        }

        private void SyncMobileInventoryVisibility()
        {
            bool bagOpen = _mobileInventoryPanel?.Visible == true;
            bool hudEnabled = _mobileTopMenu?.TopToggleOn ?? true;
            if (_mobileTopMenu != null)
                _mobileTopMenu.RightMenuVisible = !bagOpen;
            if (_miniMap != null)
                _miniMap.Visible = !bagOpen && hudEnabled && !Configuration.GameSettingsStore.Current.HideMiniMap;
            if (_mobileHud != null)
                _mobileHud.CombatClusterVisible = !bagOpen;
            if (bagOpen && _mobileMapWarpDropdown?.Visible == true)
                _mobileMapWarpDropdown.Close();
            if (bagOpen)
                _experienceBar?.BringToFront();
        }

        private async void OnMobileMapWarpSelected(MoveCommandInfo info)
        {
            if (MuGame.AppSettings?.OfflineMode != true)
            {
                // Online mode: server validates level/Zen/state and deducts Zen.
                OnMapWarpRequested(info.Index, info.DisplayName);
                return;
            }

            var state = MuGame.Network?.GetCharacterState();
            if (state == null)
            {
                ShowMobileNotice("Không tìm thấy dữ liệu nhân vật.", new Color(255, 134, 120), logToChat: false);
                return;
            }

            int reqLv = MobileMapWarpDropdown.GetEffectiveRequiredLevel(info, state);
            if (state.Level < reqLv)
            {
                ShowMobileNotice($"Cần tối thiểu Lv {reqLv} (hiện tại Lv {state.Level}).", new Color(255, 160, 120), logToChat: false);
                return;
            }

            if (state.InventoryZen < info.RequiredZen)
            {
                ShowMobileNotice($"Không đủ Zen để dịch chuyển tới {info.DisplayName}.", new Color(255, 160, 120), logToChat: false);
                return;
            }

            Type worldType = ResolveOfflineWorldType(info);
            if (worldType == null)
            {
                ShowMobileNotice($"Chưa hỗ trợ bản đồ {info.DisplayName} ở chế độ Offline (chưa trừ Zen).", new Color(255, 220, 120), logToChat: false);
                return;
            }

            if (_mapController?.IsChangingWorld == true)
                return;

            try
            {
                bool sameWorld = World != null && World.GetType() == worldType && World.Status == GameControlStatus.Ready;
                if (!sameWorld)
                {
                    await ChangeMap(worldType);
                }

                if (World is WalkableWorldControl targetWorld && Hero != null)
                {
                    PlaceHeroAtOfflineWarpSpawn(info, targetWorld);
                }

                // Deduct Zen ONLY after map load succeeded.
                uint newZen = state.InventoryZen >= (uint)info.RequiredZen
                    ? state.InventoryZen - (uint)info.RequiredZen
                    : 0u;
                state.UpdateInventoryZen(newZen);
                if (Hero != null && World != null)
                {
                    byte sx = (byte)Math.Clamp((int)MathF.Round(Hero.Location.X), 0, Constants.TERRAIN_SIZE - 1);
                    byte sy = (byte)Math.Clamp((int)MathF.Round(Hero.Location.Y), 0, Constants.TERRAIN_SIZE - 1);
                    state.PositionX = sx;
                    state.PositionY = sy;
                }
                MuGame.OfflineSaveService?.RequestAutoSave(state);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Offline warp to {Map} failed.", info.DisplayName);
                ShowMobileNotice($"Dịch chuyển thất bại tới {info.DisplayName} (chưa trừ Zen).", new Color(255, 134, 120), logToChat: false);
            }
        }

        public async Task AdminTeleportOfflineAsync(ushort mapId, byte x, byte y)
        {
            if (MuGame.AppSettings?.OfflineMode != true)
                return;

            var state = MuGame.Network?.GetCharacterState();
            if (state == null || _mapController?.IsChangingWorld == true)
                return;

            Type worldType = ResolveOfflineWorldTypeById(mapId);
            if (worldType == null)
            {
                string mapName = Core.Utilities.MapDatabase.GetMapName(mapId);
                ShowMobileNotice($"Map {mapName} ({mapId}) chưa hỗ trợ trong Offline.", new Color(255, 200, 120), logToChat: false);
                return;
            }

            try
            {
                bool sameWorld = World != null && World.GetType() == worldType && World.Status == GameControlStatus.Ready;
                if (!sameWorld)
                {
                    await ChangeMap(worldType);
                }

                byte tx = (byte)Math.Clamp((int)x, 1, Constants.TERRAIN_SIZE - 2);
                byte ty = (byte)Math.Clamp((int)y, 1, Constants.TERRAIN_SIZE - 2);
                if (Hero != null)
                {
                    Hero.Location = new Vector2(tx, ty);
                    Hero.StopMovement();
                }

                state.UpdateMap(mapId);
                state.UpdatePosition(tx, ty);
                MuGame.OfflineSaveService?.SaveNow(state);
                ShowMobileNotice($"GM Teleport: {Core.Utilities.MapDatabase.GetMapName(mapId)} ({tx},{ty})", new Color(130, 240, 165), logToChat: false);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Admin teleport to map {MapId} ({X},{Y}) failed.", mapId, x, y);
                ShowMobileNotice($"Lỗi dịch chuyển tới map {mapId}.", new Color(255, 134, 120), logToChat: false);
            }
        }

        private static Type ResolveOfflineWorldTypeById(ushort mapId)
        {
            var asm = typeof(GameScene).Assembly;
            foreach (var type in asm.GetTypes())
            {
                if (type.IsAbstract || !typeof(WalkableWorldControl).IsAssignableFrom(type))
                    continue;

                var attr = type.GetCustomAttribute<WorldInfoAttribute>();
                if (attr != null && attr.MapId == mapId)
                    return type;
            }

            string mapName = Core.Utilities.MapDatabase.GetMapName(mapId);
            return ResolveOfflineWorldType(new MoveCommandInfo { DisplayName = mapName, ServerMapName = mapName });
        }

        // Canonical Season 6 Gate.bmd spawn rectangles (used when Gate.bmd is unavailable or mismatched).
        private static readonly Dictionary<int, (byte MapId, byte X1, byte Y1, byte X2, byte Y2)> s_fallbackWarpGates = new()
        {
            [2] = (1, 107, 247, 110, 248),     // Dungeon 1 entrance
            [6] = (1, 231, 126, 234, 127),     // Dungeon 2
            [10] = (1, 3, 83, 4, 86),          // Dungeon 3
            [17] = (0, 133, 118, 151, 135),    // Lorencia town (SafeZone)
            [22] = (2, 197, 35, 218, 50),      // Devias town (SafeZone)
            [27] = (3, 171, 108, 177, 117),    // Noria town (SafeZone)
            [31] = (4, 241, 237, 244, 238),    // Lost Tower 2
            [33] = (4, 86, 166, 87, 168),      // Lost Tower 3
            [35] = (4, 87, 86, 88, 89),        // Lost Tower 4
            [37] = (4, 128, 53, 131, 54),      // Lost Tower 5
            [39] = (4, 52, 53, 55, 54),        // Lost Tower 6
            [41] = (4, 8, 85, 9, 87),          // Lost Tower 7
            [42] = (4, 203, 70, 213, 81),      // Lost Tower 1 (SafeZone)
            [49] = (7, 14, 12, 27, 26),        // Atlans town (SafeZone)
            [50] = (6, 62, 115, 65, 118),      // Arena / Stadium
            [57] = (8, 187, 54, 203, 69),      // Tarkan town (SafeZone)
            [63] = (10, 14, 13, 16, 16),       // Icarus entrance
            [72] = (2, 23, 27, 27, 29),        // Devias 2
            [73] = (2, 224, 231, 227, 234),    // Devias 3
            [74] = (2, 69, 181, 72, 184),      // Devias 4
            [75] = (7, 225, 53, 228, 56),      // Atlans 2
            [76] = (7, 62, 163, 68, 168),      // Atlans 3
            [77] = (8, 96, 143, 100, 146),     // Tarkan 2
            [114] = (34, 225, 41, 231, 46),    // Crywolf (SafeZone)
            [119] = (33, 81, 8, 88, 14),       // Aida 1 (SafeZone)
            [138] = (37, 20, 217, 24, 222),    // Kanturu Ruins 1
            [139] = (38, 65, 103, 70, 108),    // Kanturu Relics
            [140] = (33, 180, 174, 185, 179),  // Aida 2
            [141] = (37, 96, 19, 101, 24),     // Kanturu Ruins 2
            [267] = (51, 51, 216, 57, 222),    // Elbeland town (SafeZone)
            [268] = (51, 168, 28, 174, 34),    // Elbeland 2
            [269] = (51, 225, 180, 231, 186),  // Elbeland 3
            [273] = (56, 135, 105, 140, 110),  // Swamp of Calmness
            [287] = (57, 222, 210, 226, 214),  // Raklion town (SafeZone)
            [294] = (63, 120, 128, 126, 134),  // Vulcanus town (SafeZone)
            [334] = (37, 70, 102, 75, 107),    // Kanturu Ruins 3
            [335] = (80, 124, 123, 128, 127),  // Karutan 1 town (SafeZone)
            [344] = (80, 164, 14, 168, 18),    // Karutan 2
            [401] = (34, 225, 41, 231, 46),    // Crywolf fortress (SafeZone)
            [402] = (41, 27, 74, 31, 78),      // Barracks of Balgass
            [403] = (42, 95, 168, 99, 172),    // Balgass Refuge
            [404] = (36, 15, 76, 20, 81),      // Kalima 7
            [405] = (31, 60, 10, 66, 16),      // Land of Trials
            [406] = (57, 222, 210, 226, 214),  // Raklion (SafeZone)
            [407] = (79, 122, 128, 128, 134),  // Loren Market (SafeZone)
        };

        private static bool IsTileWalkable(Client.Main.Controls.TerrainControl terrain, int x, int y)
        {
            if (terrain == null || x < 0 || y < 0 || x >= Constants.TERRAIN_SIZE || y >= Constants.TERRAIN_SIZE)
                return false;

            var flags = terrain.RequestTerrainFlag(x, y);
            return !flags.HasFlag(Client.Data.ATT.TWFlags.NoMove) &&
                   !flags.HasFlag(Client.Data.ATT.TWFlags.NoGround);
        }

        private void PlaceHeroAtOfflineWarpSpawn(MoveCommandInfo info, WalkableWorldControl world)
        {
            var terrain = world.Terrain;
            int tx = (int)Math.Clamp(Hero.Location.X, 0, Constants.TERRAIN_SIZE - 1);
            int ty = (int)Math.Clamp(Hero.Location.Y, 0, Constants.TERRAIN_SIZE - 1);
            bool found = false;

            // 1. Exact Gate.bmd destination rectangle for this movereq entry.
            if (Client.Main.Data.GateDataManager.Instance.TryGetGateByIndex(info.Gate, out var bmdGate) &&
                bmdGate.Map == world.MapId)
            {
                found = TryPickGateSpawnTile(terrain, bmdGate.X1, bmdGate.Y1, bmdGate.X2, bmdGate.Y2, out tx, out ty);
            }

            // 2. Canonical Season 6 fallback table when Gate.bmd is unavailable or points to a different map id.
            if (!found && s_fallbackWarpGates.TryGetValue(info.Gate, out var fg) && fg.MapId == world.MapId)
            {
                found = TryPickGateSpawnTile(terrain, fg.X1, fg.Y1, fg.X2, fg.Y2, out tx, out ty);
            }

            // 3. Fallback by map id (prefer SafeZone town center if the map has one).
            if (!found && terrain != null)
            {
                found = TryFindSafeZoneSpawn(terrain, out tx, out ty);
            }

            if (!found && terrain != null)
            {
                tx = Math.Clamp(tx, 1, Constants.TERRAIN_SIZE - 2);
                ty = Math.Clamp(ty, 1, Constants.TERRAIN_SIZE - 2);
                TryExpandWalkableSearch(terrain, tx, ty, maxRadius: 24, preferSafeZone: false, out tx, out ty);
            }

            float wx = (tx + 0.5f) * Constants.TERRAIN_SCALE;
            float wy = (ty + 0.5f) * Constants.TERRAIN_SCALE;
            float wz = terrain?.RequestTerrainHeight(wx, wy) ?? 0f;

            Hero.StopMovement();
            Hero.Location = new Vector2(tx, ty);
            Hero.Position = new Vector3(wx, wy, wz);
            Hero.MoveTargetPosition = Hero.Position;
            Hero.SnapCameraToCurrentPosition();
        }

        private static bool TryPickGateSpawnTile(
            Client.Main.Controls.TerrainControl terrain,
            int x1, int y1, int x2, int y2,
            out int outX, out int outY)
        {
            int minX = Math.Clamp(Math.Min(x1, x2), 0, Constants.TERRAIN_SIZE - 1);
            int maxX = Math.Clamp(Math.Max(x1, x2), 0, Constants.TERRAIN_SIZE - 1);
            int minY = Math.Clamp(Math.Min(y1, y2), 0, Constants.TERRAIN_SIZE - 1);
            int maxY = Math.Clamp(Math.Max(y1, y2), 0, Constants.TERRAIN_SIZE - 1);
            int cx = (minX + maxX) / 2;
            int cy = (minY + maxY) / 2;

            if (terrain == null)
            {
                outX = cx;
                outY = cy;
                return true;
            }

            if (IsTileWalkable(terrain, cx, cy))
            {
                outX = cx;
                outY = cy;
                return true;
            }

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (IsTileWalkable(terrain, x, y))
                    {
                        outX = x;
                        outY = y;
                        return true;
                    }
                }
            }

            return TryExpandWalkableSearch(terrain, cx, cy, maxRadius: 16, preferSafeZone: false, out outX, out outY);
        }

        private static bool TryFindSafeZoneSpawn(Client.Main.Controls.TerrainControl terrain, out int outX, out int outY)
        {
            long sumX = 0, sumY = 0, count = 0;
            int firstX = -1, firstY = -1;
            for (int y = 0; y < Constants.TERRAIN_SIZE; y++)
            {
                for (int x = 0; x < Constants.TERRAIN_SIZE; x++)
                {
                    var flags = terrain.RequestTerrainFlag(x, y);
                    if (!flags.HasFlag(Client.Data.ATT.TWFlags.SafeZone))
                        continue;
                    if (!IsTileWalkable(terrain, x, y))
                        continue;

                    if (firstX < 0)
                    {
                        firstX = x;
                        firstY = y;
                    }
                    sumX += x;
                    sumY += y;
                    count++;
                }
            }

            if (count == 0)
            {
                outX = 0;
                outY = 0;
                return false;
            }

            int cx = (int)(sumX / count);
            int cy = (int)(sumY / count);
            if (terrain.RequestTerrainFlag(cx, cy).HasFlag(Client.Data.ATT.TWFlags.SafeZone) && IsTileWalkable(terrain, cx, cy))
            {
                outX = cx;
                outY = cy;
                return true;
            }

            if (TryExpandWalkableSearch(terrain, cx, cy, maxRadius: 20, preferSafeZone: true, out outX, out outY))
                return true;

            outX = firstX;
            outY = firstY;
            return true;
        }

        private static bool TryExpandWalkableSearch(
            Client.Main.Controls.TerrainControl terrain,
            int centerX, int centerY,
            int maxRadius,
            bool preferSafeZone,
            out int outX, out int outY)
        {
            for (int r = 1; r <= maxRadius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    int y = centerY + dy;
                    if (y < 0 || y >= Constants.TERRAIN_SIZE) continue;
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        int x = centerX + dx;
                        if (x < 0 || x >= Constants.TERRAIN_SIZE) continue;
                        if (!IsTileWalkable(terrain, x, y)) continue;
                        if (preferSafeZone && !terrain.RequestTerrainFlag(x, y).HasFlag(Client.Data.ATT.TWFlags.SafeZone))
                            continue;
                        outX = x;
                        outY = y;
                        return true;
                    }
                }
            }

            outX = centerX;
            outY = centerY;
            return false;
        }

        private static Type ResolveOfflineWorldType(MoveCommandInfo info)
        {
            static string Normalize(string s)
            {
                if (string.IsNullOrWhiteSpace(s))
                    return string.Empty;
                return s.Replace(" ", string.Empty).Replace("_", string.Empty).Trim().ToLowerInvariant();
            }

            static string StripTrailingDigits(string s)
            {
                int end = s.Length;
                while (end > 0 && char.IsDigit(s[end - 1]))
                    end--;
                return end > 0 ? s.Substring(0, end) : s;
            }

            string nDisplay = Normalize(info.DisplayName);
            string nServer = Normalize(info.ServerMapName);
            string nDisplayBase = StripTrailingDigits(nDisplay);
            string nServerBase = StripTrailingDigits(nServer);

            var asm = typeof(GameScene).Assembly;
            Type baseMatch = null;
            foreach (var type in asm.GetTypes())
            {
                if (type.IsAbstract || !typeof(WalkableWorldControl).IsAssignableFrom(type))
                    continue;

                var attr = type.GetCustomAttribute<WorldInfoAttribute>();
                if (attr == null)
                    continue;

                string nAttr = Normalize(attr.DisplayName);
                if (!string.IsNullOrEmpty(nAttr) && (nAttr == nDisplay || nAttr == nServer))
                    return type;

                if (baseMatch == null && !string.IsNullOrEmpty(nAttr) &&
                    (nAttr == nDisplayBase || nAttr == nServerBase))
                {
                    baseMatch = type;
                }
            }

            return baseMatch;
        }

        private void OnMobileBatteryPressed()
        {
            SetMouseInputConsumed();
            bool enable = !(MuGame.Instance?.IsBatterySaverEnabled ?? false);
            MuGame.Instance?.SetBatterySaver(enable);
            if (_mobileTopMenu != null)
            {
                _mobileTopMenu.BatterySaverActive = enable;
            }

            ShowMobileNotice(
                enable ? "Tiết kiệm pin: BẬT (30 FPS)" : "Tiết kiệm pin: TẮT (60 FPS)",
                enable ? new Color(120, 240, 145) : new Color(220, 230, 255));
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void OnMobileHudToggleChanged(bool hudVisible)
        {
            SetMouseInputConsumed();

            if (_virtualJoystick != null)
            {
                _virtualJoystick.Visible = hudVisible;
                if (!hudVisible)
                {
                    _virtualJoystick.Reset();
                    Hero?.EndJoystickMovement();
                }
            }
            if (_mobileHud != null) _mobileHud.Visible = hudVisible;
            if (_miniMap != null) _miniMap.Visible = hudVisible && !Configuration.GameSettingsStore.Current.HideMiniMap;
            if (_playerStatusHud != null) _playerStatusHud.Visible = hudVisible;
            if (_experienceBar != null) _experienceBar.Visible = hudVisible;
            if (_activeBuffsPanel != null) _activeBuffsPanel.Visible = hudVisible;
            if (_partyPanel != null) _partyPanel.Visible = hudVisible;
            if (_chatLog != null) _chatLog.Visible = hudVisible;
            if (!hudVisible && _chatInput != null && (_chatInput.Visible || _chatInput.IsChatOverlayOpen))
            {
                _chatInput.Hide();
            }
            SyncMobileInventoryVisibility();

            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void OnHelperHeroTookDamage(object sender, EventArgs e)
        {
            _mobileHelperLastDamageTime = _mobileHelperElapsedSeconds;
        }

        private void OnMobileHelperPressed()
        {
            SetMouseInputConsumed();
            _mobileHelperEnabled = !_mobileHelperEnabled;
            _mobileHelperAttackCooldown = 0;
            _mobileHelperPotionCooldown = 0;
            _mobileHelperHealCooldown = 0;
            _mobileHelperLootCooldown = 0;
            _mobileHelperRepairCooldown = 0;
            _mobileHelperPartyCooldown = 0;
            _mobileHelperReturnIdleTimer = 0;
            _mobileHelperSkillRotateIndex = 0;
            _helperRepairZenNotified = false;
            _helperRepairLevelNotified = false;
            _autoHpEmptyNotified = false;
            _autoMpEmptyNotified = false;
            _mobileHelperBuffLastCast.Clear();

            if (_mobileHelperEnabled && Hero != null)
            {
                _mobileHelperOriginLocation = Hero.Location;
                _mobileHelperOriginWorld = World;
                _mobileHelperHasOrigin = true;
            }
            else
            {
                _mobileHelperOriginWorld = null;
                _mobileHelperHasOrigin = false;
            }

            if (_mobileTopMenu != null)
            {
                _mobileTopMenu.HelperActive = _mobileHelperEnabled;
            }

            ShowMobileNotice(
                _mobileHelperEnabled ? "Helper: BẬT" : "Helper: TẮT",
                _mobileHelperEnabled ? new Color(142, 245, 166) : new Color(255, 215, 120));
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void UpdateMobileHelper(GameTime gameTime)
        {
            double dt = gameTime.ElapsedGameTime.TotalSeconds;
            _mobileHelperElapsedSeconds += dt;

            if (!_mobileHelperEnabled || Hero == null || Hero.IsDead || World == null || World.Status != GameControlStatus.Ready)
                return;

            if (!ReferenceEquals(_mobileHelperOriginWorld, World))
            {
                _mobileHelperOriginLocation = Hero.Location;
                _mobileHelperOriginWorld = World;
                _mobileHelperHasOrigin = true;
                _mobileHelperReturnIdleTimer = 0;
            }

            if (_mobileHelperAttackCooldown > 0) _mobileHelperAttackCooldown -= dt;
            if (_mobileHelperHealCooldown > 0) _mobileHelperHealCooldown -= dt;
            if (_mobileHelperLootCooldown > 0) _mobileHelperLootCooldown -= dt;
            if (_mobileHelperRepairCooldown > 0) _mobileHelperRepairCooldown -= dt;
            if (_mobileHelperPartyCooldown > 0) _mobileHelperPartyCooldown -= dt;

            var charState = MuGame.Network?.GetCharacterState();
            if (charState == null)
                return;

            var cfg = _helperConfig;
            bool inSafeZone = Hero.IsInSafeZone();

            // 1) Recovery: Auto Potion (real HP/MP inventory consumption using configured thresholds)
            if (cfg.AutoPotion && _mobileHelperPotionCooldown <= 0)
            {
                bool needsHp = charState.MaximumHealth > 0 &&
                               charState.CurrentHealth > 0 &&
                               (ulong)charState.CurrentHealth * 100UL < (ulong)charState.MaximumHealth * (ulong)cfg.HpThresholdPercent;
                if (needsHp)
                {
                    if (TryConsumeAutoPotion(MobileHudControl.QuickSlotIconType.HealthPotion, charState))
                    {
                        _autoHpEmptyNotified = false;
                    }
                    else if (!_autoHpEmptyNotified)
                    {
                        _autoHpEmptyNotified = true;
                        ShowMobileNotice("Đã hết bình máu (Helper).", MobileHudTheme.StatusWarn);
                    }
                }
                else
                {
                    bool needsMp = charState.MaximumMana > 0 &&
                                   (ulong)charState.CurrentMana * 100UL < (ulong)charState.MaximumMana * (ulong)cfg.MpThresholdPercent;
                    if (needsMp)
                    {
                        if (TryConsumeAutoPotion(MobileHudControl.QuickSlotIconType.ManaPotion, charState))
                        {
                            _autoMpEmptyNotified = false;
                        }
                        else if (!_autoMpEmptyNotified)
                        {
                            _autoMpEmptyNotified = true;
                            ShowMobileNotice("Đã hết bình mana (Helper).", MobileHudTheme.StatusWarn);
                        }
                    }
                }
            }

            // 2) Loot: Auto Repair (real durability + Zen + Lv50 self-repair rules)
            if (cfg.AutoRepair && _mobileHelperRepairCooldown <= 0)
            {
                _mobileHelperRepairCooldown = 4.0;
                TryHelperAutoRepair(charState);
            }

            // 3) Loot: Auto Pickup with range & category/name filters (real ScopeManager + server pickup packet)
            if (_mobileHelperLootCooldown <= 0 &&
                (cfg.LootAll || cfg.LootZen || cfg.LootJewels || cfg.LootExcellent || cfg.LootAncient || (cfg.LootByName && cfg.ItemNameFilters.Count > 0)))
            {
                if (TryHelperAutoLoot(charState, cfg))
                {
                    _mobileHelperLootCooldown = 0.65;
                }
                else
                {
                    _mobileHelperLootCooldown = 0.35;
                }
            }

            // Never cast skills or fight manual joystick steering inside safe zone or while dragging joystick.
            if (inSafeZone || _virtualJoystick?.IsActive == true)
                return;

            // 4) Recovery: Self Auto Heal skill (only if actually learned by character)
            if (cfg.AutoHeal && _mobileHelperHealCooldown <= 0 && charState.MaximumHealth > 0 && charState.CurrentHealth > 0 &&
                (ulong)charState.CurrentHealth * 100UL < (ulong)charState.MaximumHealth * (ulong)cfg.HealThresholdPercent)
            {
                if (TryHelperCastSelfHeal(charState))
                {
                    _mobileHelperHealCooldown = 2.0;
                    return;
                }
            }

            // 5) Recovery: Party Mode (real PartyManager data; Heal/Buff only if learned & same map & in range)
            if (cfg.PartyMode && (cfg.PartyHeal || cfg.PartyBuff) && _mobileHelperPartyCooldown <= 0)
            {
                if (TryHelperPartySupport(charState, cfg))
                {
                    _mobileHelperPartyCooldown = 2.0;
                    return;
                }
                _mobileHelperPartyCooldown = 1.0;
            }

            // 6) Hunting: Self Buffs (only real learned buff skills toggled ON in config)
            if (cfg.EnabledBuffSkillIds != null && cfg.EnabledBuffSkillIds.Count > 0 && _mobileHelperAttackCooldown <= 0)
            {
                if (TryHelperCastNextSelfBuff(charState, cfg))
                {
                    _mobileHelperAttackCooldown = 0.85;
                    return;
                }
            }

            // 7) Hunting: Target selection (Retaliate mode + Auto Attack + HuntRange)
            float huntRange = Math.Clamp(cfg.HuntRange, Core.Client.MuHelperConfig.MinRange, Core.Client.MuHelperConfig.MaxRange);
            MonsterObject target = null;

            if (cfg.RetaliateMode)
            {
                target = FindRetaliateMonster(huntRange);
            }

            if (target == null && cfg.AutoAttack)
            {
                var locked = GetValidLockedTarget();
                if (locked != null && Vector2.Distance(Hero.Location, locked.Location) <= huntRange)
                {
                    target = locked;
                }
                else
                {
                    target = FindNearestMonster(huntRange);
                }
            }

            // 8) Recovery: Return to Origin (uses real Hero.MoveTo; never teleports coordinates!)
            if (target == null)
            {
                if (cfg.ReturnToOrigin && _mobileHelperHasOrigin)
                {
                    float distFromOrigin = Vector2.Distance(Hero.Location, _mobileHelperOriginLocation);
                    if (distFromOrigin > 1.5f)
                    {
                        _mobileHelperReturnIdleTimer += dt;
                        if (_mobileHelperReturnIdleTimer >= cfg.ReturnAfterSeconds)
                        {
                            _mobileHelperReturnIdleTimer = 0;
                            if (!Hero.IsMoving)
                            {
                                Hero.MoveTo(_mobileHelperOriginLocation);
                            }
                        }
                    }
                    else
                    {
                        _mobileHelperReturnIdleTimer = 0;
                    }
                }
                return;
            }

            _mobileHelperReturnIdleTimer = 0;

            if (_mobileHelperAttackCooldown > 0)
                return;

            // 9) Execute real configured combat skill rotation or basic attack
            if (TryHelperExecuteCombatAction(charState, cfg, target))
            {
                return;
            }

            float dist = Vector2.Distance(Hero.Location, target.Location);
            float attackRange = Hero.GetAttackRangeTiles();
            Hero.Attack(target);
            double basicCooldown = Core.Utilities.CharacterStatCalculator.CalculateBasicAttackCooldownSeconds(charState.AttackSpeed);
            _mobileHelperAttackCooldown = dist <= attackRange ? basicCooldown : 0.8;
        }

        private MonsterObject FindRetaliateMonster(float maxRange)
        {
            if (World?.Monsters == null || Hero == null)
                return null;

            var monsters = World.Monsters;
            float maxDistSq = maxRange * maxRange;
            float bestDistSq = maxDistSq;
            MonsterObject retaliateTarget = null;
            Vector2 heroPos = Hero.Location;
            ushort heroNetId = Hero.NetworkId;
            bool recentlyDamaged = (_mobileHelperElapsedSeconds - _mobileHelperLastDamageTime) <= 3.5;

            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m == null || m.IsDead || m.World != World || !m.Visible)
                    continue;

                bool isAttackingHero = heroNetId != 0 && m.LastAttackTargetId == heroNetId;
                float distSq = Vector2.DistanceSquared(heroPos, m.Location);
                if (distSq > maxDistSq)
                    continue;

                if (isAttackingHero && distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    retaliateTarget = m;
                }
            }

            if (retaliateTarget != null)
                return retaliateTarget;

            // Fallback right after hero takes damage: retaliate against nearest adjacent monster.
            if (recentlyDamaged)
                return FindNearestMonster(Math.Min(maxRange, 4f));

            return null;
        }

        private bool TryHelperExecuteCombatAction(Core.Client.CharacterState charState, Core.Client.MuHelperConfig cfg, MonsterObject target)
        {
            if (_skillController == null || target == null)
                return false;

            Span<ushort> slotIds = stackalloc ushort[3] { cfg.PrimarySkillId, cfg.SecondarySkill2Id, cfg.SecondarySkill3Id };
            for (int attempt = 0; attempt < 3; attempt++)
            {
                int idx = (_mobileHelperSkillRotateIndex + attempt) % 3;
                ushort skillId = slotIds[idx];
                if (skillId == 0)
                    continue;

                var entry = FindLearnedSkill(charState, skillId);
                if (entry == null)
                    continue;

                ushort mpCost = SkillDatabase.GetSkillManaCost(skillId);
                ushort agCost = SkillDatabase.GetSkillAGCost(skillId);
                if (charState.CurrentMana < mpCost || charState.CurrentAbility < agCost)
                    continue;

                if (_skillController.TryCastSkillForMobile(entry, target))
                {
                    _mobileHelperSkillRotateIndex = (idx + 1) % 3;
                    int delayMs = SkillDatabase.GetSkillCooldown(skillId);
                    double basicCooldown = Core.Utilities.CharacterStatCalculator.CalculateBasicAttackCooldownSeconds(charState.AttackSpeed);
                    _mobileHelperAttackCooldown = Math.Max(basicCooldown, delayMs > 0 ? delayMs / 1000.0 : 0.45);
                    return true;
                }
            }

            return false;
        }

        private bool TryHelperCastSelfHeal(Core.Client.CharacterState charState)
        {
            if (_skillController == null || Hero == null)
                return false;

            var healSkill = FindLearnedSkill(charState, 26) ?? FindLearnedSkill(charState, 234);
            if (healSkill == null)
                return false;

            ushort mpCost = SkillDatabase.GetSkillManaCost(healSkill.SkillId);
            if (charState.CurrentMana < mpCost)
                return false;

            if (healSkill.SkillId == 234)
                return _skillController.TryCastSkillForMobile(healSkill, null);

            if (MuGame.AppSettings?.OfflineMode == true)
                return false;

            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null)
                return false;

            _ = svc.SendSkillRequestAsync(healSkill.SkillId, Hero.NetworkId);
            return true;
        }

        private bool TryHelperPartySupport(Core.Client.CharacterState charState, Core.Client.MuHelperConfig cfg)
        {
            if (MuGame.AppSettings?.OfflineMode == true || Hero == null)
                return false;

            var partyMgr = MuGame.Network?.GetPartyManager();
            if (partyMgr == null || !partyMgr.IsPartyActive())
                return false;

            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null)
                return false;

            var members = partyMgr.GetPartyMembers();
            float healThreshold = cfg.HealThresholdPercent / 100f;

            if (cfg.PartyHeal)
            {
                var healSkill = FindLearnedSkill(charState, 26);
                if (healSkill != null && charState.CurrentMana >= SkillDatabase.GetSkillManaCost(26))
                {
                    Core.Client.PartyMemberInfo lowest = null;
                    float lowestPct = healThreshold;
                    foreach (var m in members)
                    {
                        if (m == null || m.Id == charState.Id || m.MapId != charState.MapId || m.MaximumHealth == 0 || m.CurrentHealth == 0)
                            continue;

                        float dist = Vector2.Distance(Hero.Location, new Vector2(m.PositionX, m.PositionY));
                        if (dist > 10f)
                            continue;

                        if (m.HealthPercentage < lowestPct)
                        {
                            lowestPct = m.HealthPercentage;
                            lowest = m;
                        }
                    }

                    if (lowest != null)
                    {
                        _ = svc.SendSkillRequestAsync(26, lowest.Id);
                        return true;
                    }
                }
            }

            if (cfg.PartyBuff)
            {
                ReadOnlySpan<ushort> partyBuffIds = stackalloc ushort[] { 27, 28, 16 };
                for (int i = 0; i < partyBuffIds.Length; i++)
                {
                    ushort buffId = partyBuffIds[i];
                    var buffSkill = FindLearnedSkill(charState, buffId);
                    if (buffSkill == null || charState.CurrentMana < SkillDatabase.GetSkillManaCost(buffId))
                        continue;

                    if (_mobileHelperBuffLastCast.TryGetValue((ushort)(buffId + 10000), out double lastCast) &&
                        _mobileHelperElapsedSeconds - lastCast < 45.0)
                        continue;

                    foreach (var m in members)
                    {
                        if (m == null || m.Id == charState.Id || m.MapId != charState.MapId)
                            continue;

                        float dist = Vector2.Distance(Hero.Location, new Vector2(m.PositionX, m.PositionY));
                        if (dist > 10f)
                            continue;

                        _mobileHelperBuffLastCast[(ushort)(buffId + 10000)] = _mobileHelperElapsedSeconds;
                        _ = svc.SendSkillRequestAsync(buffId, m.Id);
                        return true;
                    }
                }
            }

            return false;
        }

        private bool TryHelperCastNextSelfBuff(Core.Client.CharacterState charState, Core.Client.MuHelperConfig cfg)
        {
            if (Hero == null || MuGame.AppSettings?.OfflineMode == true)
                return false;

            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null)
                return false;

            for (int i = 0; i < cfg.EnabledBuffSkillIds.Count; i++)
            {
                ushort buffSkillId = cfg.EnabledBuffSkillIds[i];
                var entry = FindLearnedSkill(charState, buffSkillId);
                if (entry == null)
                    continue;

                if (Core.Client.MuHelperConfig.TryGetBuffEffectId(buffSkillId, out byte effectId) &&
                    charState.HasActiveBuff(effectId, charState.Id))
                {
                    continue;
                }

                if (_mobileHelperBuffLastCast.TryGetValue(buffSkillId, out double lastCast) &&
                    _mobileHelperElapsedSeconds - lastCast < 30.0)
                {
                    continue;
                }

                ushort mpCost = SkillDatabase.GetSkillManaCost(buffSkillId);
                ushort agCost = SkillDatabase.GetSkillAGCost(buffSkillId);
                if (charState.CurrentMana < mpCost || charState.CurrentAbility < agCost)
                    continue;

                _mobileHelperBuffLastCast[buffSkillId] = _mobileHelperElapsedSeconds;
                _ = svc.SendSkillRequestAsync(buffSkillId, Hero.NetworkId);
                return true;
            }

            return false;
        }

        private bool TryHelperAutoLoot(Core.Client.CharacterState charState, Core.Client.MuHelperConfig cfg)
        {
            if (MuGame.AppSettings?.OfflineMode == true)
                return false; // Offline drops are evaluated directly inside OfflineWorldService.ProcessDrop

            var network = MuGame.Network;
            var scopeManager = network?.GetScopeManager();
            var characterService = network?.GetCharacterService();
            if (scopeManager == null || characterService == null)
                return false;

            var nearestRawId = scopeManager.FindNearestPickupItemRawId(cfg.LootRange, cfg.MatchesDropFilter, out _);
            if (!nearestRawId.HasValue)
                return false;

            ushort maskedId = (ushort)(nearestRawId.Value & 0x7FFF);
            var scopeObj = scopeManager.GetScopeObjectByMaskedId(maskedId);
            if (scopeObj == null)
                return false;

            charState.SetPendingPickupRawId(nearestRawId.Value);
            if (scopeObj is Core.Models.ItemScopeObject itemScope)
            {
                charState.StashPickedItem(itemScope.ItemData.ToArray());
            }

            ushort rawIdToPick = nearestRawId.Value;
            _ = Task.Run(async () =>
            {
                try
                {
                    await characterService.SendPickupItemRequestAsync(rawIdToPick, network.TargetVersion);
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "Helper auto-loot pickup failed for RawId {RawId:X4}", rawIdToPick);
                }
            });
            return true;
        }

        private void TryHelperAutoRepair(Core.Client.CharacterState charState)
        {
            if (charState == null)
                return;

            // Match MU's InventoryControl._repairEnableLevel = 50 requirement for self-repair.
            if (charState.Level < 50)
            {
                if (!_helperRepairLevelNotified)
                {
                    _helperRepairLevelNotified = true;
                    ShowMobileNotice("Tự sửa đồ yêu cầu cấp 50 trở lên.", MobileHudTheme.StatusWarn);
                }
                return;
            }

            bool isOffline = MuGame.AppSettings?.OfflineMode == true;
            var svc = isOffline ? null : MuGame.Network?.GetCharacterService();
            if (!isOffline && svc == null)
                return;

            foreach (var kv in charState.GetInventoryItems())
            {
                byte slot = kv.Key;
                byte[] raw = kv.Value;
                if (raw == null || raw.Length == 0)
                    continue;

                var def = ItemDatabase.GetItemDefinition(raw);
                if (def == null)
                    continue;

                var details = ItemDatabase.ParseItemDetails(raw);
                byte curDur = ItemDatabase.GetItemDurability(raw);
                var item = new InventoryItem(def, Point.Zero, raw, curDur, details.Level);
                if (!Core.Utilities.ItemPriceCalculator.IsRepairable(item))
                    continue;

                int maxDur = Client.Main.Controls.UI.Game.Common.ItemUiHelper.CalculateMaxDurability(def, details, def.Group == 5);
                if (maxDur <= 0 || curDur > maxDur / 2)
                    continue;

                int cost = Math.Max(1, Core.Utilities.ItemPriceCalculator.CalculateRepairPrice(item, npcDiscount: false));
                if (charState.InventoryZen < (uint)cost)
                {
                    if (!_helperRepairZenNotified)
                    {
                        _helperRepairZenNotified = true;
                        ShowMobileNotice($"Không đủ Zen để tự sửa {def.Name} ({cost:N0} Zen).", MobileHudTheme.StatusWarn);
                    }
                    return;
                }

                _helperRepairZenNotified = false;
                if (isOffline)
                {
                    if (Core.Utilities.ItemPriceCalculator.TryRepairItemOffline(charState, slot, isSelfRepair: true, out _, out string msg))
                    {
                        MuGame.OfflineSaveService?.RequestAutoSave(charState);
                        ShowMobileNotice(msg, MobileHudTheme.StatusGood);
                    }
                }
                else
                {
                    _ = svc.SendRepairItemRequestAsync(slot, isSelfRepair: true);
                }
                return; // Repair one item per cooldown cycle
            }
        }

        private static Core.Client.SkillEntryState FindLearnedSkill(Core.Client.CharacterState charState, ushort skillId)
        {
            if (charState == null || skillId == 0)
                return null;

            foreach (var s in charState.GetSkills())
            {
                if (s != null && s.SkillId == skillId)
                    return s;
            }
            return null;
        }

        private void UpdateAutoPotions(GameTime gameTime)
        {
            if (_daggerMode != MobileHudControl.DaggerMode.AutoPotion ||
                _mobileHelperPotionCooldown > 0 ||
                Hero == null ||
                Hero.IsDead ||
                World == null ||
                World.Status != GameControlStatus.Ready)
            {
                return;
            }

            var charState = MuGame.Network?.GetCharacterState();
            if (charState == null)
                return;

            int hpPct = _helperConfig?.HpThresholdPercent ?? 50;
            int mpPct = _helperConfig?.MpThresholdPercent ?? 30;

            bool needsHp = charState.MaximumHealth > 0 &&
                           charState.CurrentHealth > 0 &&
                           (ulong)charState.CurrentHealth * 100UL < (ulong)charState.MaximumHealth * (ulong)hpPct;
            if (needsHp)
            {
                if (TryConsumeAutoPotion(MobileHudControl.QuickSlotIconType.HealthPotion, charState))
                {
                    _autoHpEmptyNotified = false;
                    return;
                }

                if (!_autoHpEmptyNotified)
                {
                    _autoHpEmptyNotified = true;
                    ShowMobileNotice("Đã hết bình máu (Auto).", MobileHudTheme.StatusWarn);
                }
            }

            bool needsMp = charState.MaximumMana > 0 &&
                           (ulong)charState.CurrentMana * 100UL < (ulong)charState.MaximumMana * (ulong)mpPct;
            if (needsMp)
            {
                if (TryConsumeAutoPotion(MobileHudControl.QuickSlotIconType.ManaPotion, charState))
                {
                    _autoMpEmptyNotified = false;
                    return;
                }

                if (!_autoMpEmptyNotified)
                {
                    _autoMpEmptyNotified = true;
                    ShowMobileNotice("Đã hết bình mana (Auto).", MobileHudTheme.StatusWarn);
                }
            }
        }

        private bool TryConsumeAutoPotion(MobileHudControl.QuickSlotIconType iconType, Core.Client.CharacterState charState)
        {
            if (_inventoryControl == null ||
                !TryFindAutoQuickSlotItem(iconType, charState, out byte potionSlot, out int totalCount) ||
                totalCount <= 0 ||
                !charState.GetInventoryItems().TryGetValue(potionSlot, out var rawData))
            {
                return false;
            }

            var definition = ItemDatabase.GetItemDefinition(rawData);
            _inventoryControl.ConsumeInventorySlot(potionSlot, definition);
            RefreshMobileQuickSlotLabels();
            _mobileHelperPotionCooldown = 0.75;
            return true;
        }

        private void OnMobileInventoryPressed()
        {
            SetMouseInputConsumed();
            if (_mobileInventoryPanel != null)
            {
                if (_mobileCharacterWindow?.Visible == true)
                    _mobileCharacterWindow.HideWindow();
                if (_mobileHelperSettingsModal?.Visible == true)
                    _mobileHelperSettingsModal.Close();
                if (_mobileMapWarpDropdown?.Visible == true)
                    _mobileMapWarpDropdown.Close();
                _mobileInventoryPanel.Toggle();
                SyncMobileInventoryVisibility();
                return;
            }

            if (_inventoryControl == null)
                return;

            if (_inventoryControl.Visible)
                _inventoryControl.Hide();
            else
                _inventoryControl.Show();

            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void UpdateMobileChatPositions()
        {
            if (_chatLog == null || _mobileHud == null)
                return;

            var layout = MobileHudControl.ComputeMobileChatLayout(UiScaler.VirtualSize.ToVector2());
            bool overlayOpen = _chatInput?.IsChatOverlayOpen == true;
            bool inputVisible = _chatInput?.Visible == true;
            _mobileHud.ChatActive = inputVisible || overlayOpen;
            _chatLog.SuppressVisualsForOverlay = overlayOpen;

            if (_chatInput != null)
            {
                int inputX = layout.X + (layout.Width - ChatInputBoxControl.CHATBOX_WIDTH) / 2;
                int inputY = layout.BottomY - ChatInputBoxControl.CHATBOX_HEIGHT;
                if (_chatInput.X != inputX) _chatInput.X = inputX;
                if (_chatInput.Y != inputY) _chatInput.Y = inputY;
            }

            int logBottomY = inputVisible
                ? layout.BottomY - ChatInputBoxControl.CHATBOX_HEIGHT - 4
                : layout.BottomY;
            int logTargetHeight = inputVisible
                ? Math.Max(ChatLogWindow.MOBILE_HEADER_HEIGHT + 16, layout.Height - ChatInputBoxControl.CHATBOX_HEIGHT - 4)
                : layout.Height;

            if (_chatLog.X != layout.X) _chatLog.X = layout.X;
            _chatLog.SetWidth(layout.Width);
            _chatLog.SetMobileTargetHeight(logTargetHeight);
            _chatLog.SetBottomAnchor(logBottomY);
        }

        internal bool ShouldBlockWorldTouchForJoystick(Vector2 screenPoint)
        {
            if (MobileInputGuard.IsFrameConsumed || MobileInputGuard.IsMouseBlocked)
                return true;

            if (IsMobileCharacterModalOpen() || _pauseMenu?.Visible == true || _mobileMapWarpDropdown?.Visible == true)
                return true;

            if (_mobileInventoryPanel != null && _mobileInventoryPanel.Visible && _mobileInventoryPanel.ContainsScreenPoint(screenPoint))
                return true;

            if (_virtualJoystick != null && _virtualJoystick.ShouldConsumeScreenPoint(screenPoint))
                return true;

            if (_mobileHud != null && _mobileHud.ShouldConsumeScreenPoint(screenPoint))
                return true;

            if (_mobileTopMenu != null && _mobileTopMenu.ShouldConsumeScreenPoint(screenPoint))
                return true;

            if (_playerStatusHud != null && _playerStatusHud.ShouldConsumeScreenPoint(screenPoint))
                return true;

            if (_miniMap != null && _miniMap.Visible && _miniMap.ContainsScreenPoint(screenPoint))
                return true;

            if (_chatLog != null && _chatLog.Visible && _chatLog.MobileLayoutEnabled && _chatLog.ContainsScreenPoint(screenPoint))
                return true;

            if (_chatInput != null && _chatInput.Visible)
            {
                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
                if (_chatInput.DisplayRectangle.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                    return true;
            }

            if (_skillSelectionPanel != null && _skillSelectionPanel.Visible)
            {
                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
                if (_skillSelectionPanel.DisplayRectangle.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                    return true;
            }

            if (_inventoryControl != null && _inventoryControl.Visible)
            {
                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
                if (_inventoryControl.DisplayRectangle.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                    return true;
            }

            if (VaultControl.Instance != null && VaultControl.Instance.Visible)
            {
                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
                if (VaultControl.Instance.DisplayRectangle.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                    return true;
            }

            if (NpcShopControl.Instance != null && NpcShopControl.Instance.Visible && NpcShopControl.Instance.ContainsScreenPoint(screenPoint))
                return true;

            if (_moveCommandWindow != null && _moveCommandWindow.Visible)
            {
                Vector2 vPos = VirtualJoystickControl.ScreenToVirtual(screenPoint);
                if (_moveCommandWindow.DisplayRectangle.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                    return true;
            }

            return false;
        }

        private void UpdateJoystickMovement(GameTime gameTime)
        {
            if (_virtualJoystick == null || !_virtualJoystick.Visible)
                return;

            if (_virtualJoystick.IsConsumingInput)
                SetMouseInputConsumed();

            Vector2 stick = _virtualJoystick.Direction;
            float stickLenSq = stick.LengthSquared();
            if (!_virtualJoystick.IsActive || stickLenSq <= 0.0001f || Hero == null || !Hero.IsAlive() || World == null)
            {
                Hero?.EndJoystickMovement();
                return;
            }

            // Project actual camera forward/right onto the ground XY plane (Z-up in MU Online).
            Vector3 camForward3 = Camera.Instance.Target - Camera.Instance.Position;
            Vector2 camForward = new Vector2(camForward3.X, camForward3.Y);
            if (camForward.LengthSquared() <= 1e-6f)
                camForward = new Vector2(0f, -1f);
            else
                camForward.Normalize();

            Vector3 camRight3 = Vector3.Cross(new Vector3(camForward.X, camForward.Y, 0f), Vector3.UnitZ);
            Vector2 camRight = new Vector2(camRight3.X, camRight3.Y);
            if (camRight.LengthSquared() <= 1e-6f)
                camRight = new Vector2(1f, 0f);
            else
                camRight.Normalize();

            // Joystick virtual space has +X right and -Y up. Direction is already binary unit-length.
            float invLen = 1f / MathF.Sqrt(stickLenSq);
            Vector2 inputDir = stick * invLen;
            Vector2 worldDir = camForward * (-inputDir.Y) + camRight * inputDir.X;
            if (worldDir.LengthSquared() <= 1e-6f)
            {
                Hero.EndJoystickMovement();
                return;
            }

            Hero.MoveWithDirection(worldDir, _virtualJoystick.RawMagnitude, gameTime, World);
        }

        // ─────────────────────────── Draw Loop ───────────────────────────
        public override void PrepareFrameRenderTargets(GameTime gameTime)
        {
            if (_mapController?.IsChangingWorld == true || World == null || World.Status != GameControlStatus.Ready)
                return;

            _mobileCharacterWindow?.PrepareFrameTargets(gameTime);
        }

        protected override void DrawWorldOverlay(GameTime gameTime)
        {
            if (!_mobileHelperEnabled && _huntRangePreviewSeconds <= 0)
                return;

            var hero = Hero;
            if (hero == null || hero.IsDead || World == null || World.Status != GameControlStatus.Ready)
                return;

            var gd = GraphicsDevice;
            if (gd == null || gd.IsDisposed)
                return;

            _huntRangeRingEffect ??= new BasicEffect(gd)
            {
                VertexColorEnabled = true,
                TextureEnabled = false,
                LightingEnabled = false
            };

            int tiles = Math.Clamp(_helperConfig.HuntRange, Core.Client.MuHelperConfig.MinRange, Core.Client.MuHelperConfig.MaxRange);
            float radius = tiles * Constants.TERRAIN_SCALE;
            float cx = hero.Position.X;
            float cy = hero.Position.Y;
            float fallbackZ = hero.Position.Z;
            Color ringColor = _huntRangePreviewSeconds > 0
                ? MobileHudTheme.GoldText
                : Color.FromNonPremultiplied(92, 224, 152, 200);

            const int segments = 64;
            for (int i = 0; i <= segments; i++)
            {
                float angle = (MathF.Tau * i) / segments;
                float wx = cx + MathF.Cos(angle) * radius;
                float wy = cy + MathF.Sin(angle) * radius;
                float wz = World.Terrain != null
                    ? World.Terrain.RequestTerrainHeight(wx, wy) + 14f
                    : fallbackZ + 14f;
                _huntRangeRingVertices[i] = new VertexPositionColor(new Vector3(wx, wy, wz), ringColor);
            }

            var prevBlend = gd.BlendState;
            var prevDepth = gd.DepthStencilState;
            var prevRaster = gd.RasterizerState;
            try
            {
                gd.BlendState = BlendState.AlphaBlend;
                gd.DepthStencilState = DepthStencilState.DepthRead;
                gd.RasterizerState = RasterizerState.CullNone;

                _huntRangeRingEffect.World = Matrix.Identity;
                _huntRangeRingEffect.View = Camera.Instance.View;
                _huntRangeRingEffect.Projection = Camera.Instance.Projection;

                foreach (var pass in _huntRangeRingEffect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    gd.DrawUserPrimitives(PrimitiveType.LineStrip, _huntRangeRingVertices, 0, segments);
                }
            }
            finally
            {
                gd.BlendState = prevBlend;
                gd.DepthStencilState = prevDepth;
                gd.RasterizerState = prevRaster;
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (_mapController?.IsChangingWorld == true || World == null || World.Status != GameControlStatus.Ready)
            {
                GraphicsDevice.Clear(new Color(12, 12, 20));
                DrawBackground();
                var loading = _mapController?.LoadingScreen;
                _progressBar.Progress = loading?.Progress ?? 0f;
                _progressBar.StatusText = loading?.Message ?? "Loading...";
                _progressBar.Visible = true;
                _progressBar.Draw(gameTime);
                return;
            }

            // BaseScene.Draw renders the 3D world first and then draws all UI controls in Pass 3.
            // Removing the duplicate pre-world UI loop cuts HUD draw calls and RT/batch flushes in half.
            base.Draw(gameTime);

            // Final top-most pass: draw dragged item previews above all UI windows
            using (new SpriteBatchScope(
                       GraphicsManager.Instance.Sprite,
                       SpriteSortMode.Deferred,
                       BlendState.AlphaBlend,
                       SamplerState.PointClamp,
                       DepthStencilState.None,
                       transform: UiScaler.SpriteTransform))
            {
                var sprite = GraphicsManager.Instance.Sprite;
                _inventoryControl?._pickedItemRenderer?.Draw(sprite, gameTime);
                VaultControl.Instance?.DrawPickedPreview(sprite, gameTime);
                ChaosMixControl.Instance?.DrawPickedPreview(sprite, gameTime);
                TradeControl.Instance?.DrawPickedPreview(sprite, gameTime);
            }
            if (_mobileCharacterWindow?.Visible == true)
            {
                _mobileCharacterWindow.BringToFront();
            }
            else
            {
                _characterInfoWindow?.BringToFront();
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


        private void PreloadSounds()
        {
            SoundController.Instance.PreloadSound("Sound/pDropItem.wav");
            SoundController.Instance.PreloadSound("Sound/pDropMoney.wav");
            SoundController.Instance.PreloadSound("Sound/mGem.wav");
            SoundController.Instance.PreloadSound("Sound/pGetItem.wav");
            SoundController.Instance.PreloadSound("Sound/pWalk(Grass).wav");
            SoundController.Instance.PreloadSound("Sound/pWalk(Snow).wav");
            SoundController.Instance.PreloadSound("Sound/pWalk(Soil).wav");
            SoundController.Instance.PreloadSound("Sound/pSwim.wav");
        }

        private async Task UpdatePingAsync()
        {
            if (MuGame.Network == null)
                return;

            int? ping = await MuGame.Network.PingServerAsync();
            MuGame.ScheduleOnMainThread(() =>
            {
                if (ping == _lastPingValue)
                    return;

                _lastPingValue = ping;
                _experienceBar?.SetPingMs(ping);
            });
        }

        private void StartWhisperToPlayer(string playerName)
        {
            if (string.IsNullOrWhiteSpace(playerName) || _chatInput == null)
            {
                return;
            }

            _chatInput.StartWhisperTo(playerName);
        }

        internal void SetWorldInternal(WorldControl world)
        {
            World = world;
        }

        public override void Dispose()
        {
            if (MuGame.OfflineWorldService != null)
            {
                MuGame.OfflineWorldService.HelperEnabledProvider = null;
                MuGame.OfflineWorldService.HelperConfigProvider = null;
                MuGame.OfflineWorldService.SystemMessageEmitted -= OnOfflineWorldSystemMessage;
                MuGame.OfflineWorldService.EquippedDurabilityChanged -= OnOfflineEquippedDurabilityChanged;
                MuGame.OfflineWorldService.MonsterAttacked -= OnOfflineMonsterAttacked;
            }
            Core.Client.SkillCooldownTracker.ResetAll();
            if (MuGame.AppSettings?.OfflineMode == true)
            {
                MuGame.OfflineSaveService?.SaveNow(MuGame.Network.GetCharacterState());
            }
            if (_hero != null)
            {
                if (_windowCloseController != null)
                {
                    _hero.PlayerMoved -= _windowCloseController.OnHeroMoved;
                    _hero.PlayerTookDamage -= _windowCloseController.OnHeroTookDamage;
                }
                _hero.PlayerTookDamage -= OnHelperHeroTookDamage;
            }
            if (_mobileHelperSettingsModal != null)
            {
                _mobileHelperSettingsModal.SaveRequested -= OnMobileHelperSettingsSaved;
            }
            _buffEffectController?.Dispose();
            _buffEffectController = null;
            _huntRangeRingEffect?.Dispose();
            _huntRangeRingEffect = null;
            if (_mobileObservedState != null)
            {
                _mobileObservedState.InventoryChanged -= OnMobileInventoryChanged;
                _mobileObservedState.EquipmentChanged -= OnMobileEquipmentOrSkillChanged;
                _mobileObservedState.SkillListChanged -= OnMobileEquipmentOrSkillChanged;
                _mobileObservedState = null;
            }
            if (_inventoryControl != null)
            {
                _inventoryControl.ItemSelectedForQuickSlot -= OnMobileQuickSlotItemSelected;
                _inventoryControl.QuickSlotSelectionCanceled -= OnMobileQuickSlotSelectionCanceled;
            }
            if (_characterInfoWindow != null)
            {
                _characterInfoWindow.SkillPanelRequested -= OnCharacterSkillPanelRequested;
            }
            if (_mobileCharacterWindow != null)
            {
                _mobileCharacterWindow.SkillPanelRequested -= OnCharacterSkillPanelRequested;
            }
            if (_playerStatusHud != null)
            {
                _playerStatusHud.AvatarPressed -= OnMobileCharacterPressed;
            }
            if (_skillSelectionPanel != null)
            {
                _skillSelectionPanel.SkillSelected -= OnMobileSkillSelectedFromPanel;
                _skillSelectionPanel.SkillAssignedToSlot -= OnMobileSkillAssignedToSlot;
                _skillSelectionPanel.SkillCleared -= OnMobileSkillCleared;
                _skillSelectionPanel.TargetSlotChanged -= OnMobileTargetSlotChanged;
                _skillSelectionPanel.Closed -= OnMobileSkillPanelClosed;
            }
            if (_mobileHudActions != null)
            {
                if (_mobileHud != null)
                {
                    _mobileHud.AtkPressed -= _mobileHudActions.Attack;
                    _mobileHud.SwordPressed -= _mobileHudActions.SwordAction;
                    _mobileHud.TargetLockPressed -= _mobileHudActions.ToggleTargetLock;
                    _mobileHud.SkillSlotPressed -= _mobileHudActions.UseSkillSlot;
                    _mobileHud.SkillSlotEditRequested -= OnMobileSkillSlotEditRequested;
                    _mobileHud.PageTogglePressed -= OnMobilePageTogglePressed;
                    _mobileHud.LeftQuickSlotPressed -= _mobileHudActions.UseQuickSlot;
                    _mobileHud.ChatPressed -= _mobileHudActions.ToggleChat;
                    _mobileHud.QuickSlotItemTextureResolver = null;
                }
                if (_miniMap != null)
                {
                    _miniMap.HeaderPressed -= _mobileHudActions.OpenMapWarp;
                }
                if (_playerStatusHud != null)
                {
                    _playerStatusHud.AvatarPressed -= _mobileHudActions.OpenCharacter;
                }
                if (_mobileTopMenu != null)
                {
                    _mobileTopMenu.MailPressed -= _mobileHudActions.OpenMail;
                    _mobileTopMenu.GuildPressed -= _mobileHudActions.OpenGuild;
                    _mobileTopMenu.ShopPressed -= _mobileHudActions.OpenShop;
                    _mobileTopMenu.SettingsPressed -= _mobileHudActions.OpenSettings;
                    _mobileTopMenu.InventoryPressed -= _mobileHudActions.OpenInventory;
                    _mobileTopMenu.BatteryPressed -= _mobileHudActions.ToggleBatterySaver;
                    _mobileTopMenu.ChestPressed -= _mobileHudActions.OpenVault;
                    _mobileTopMenu.CalendarPressed -= _mobileHudActions.OpenCalendar;
                    _mobileTopMenu.HelperPressed -= _mobileHudActions.ToggleHelper;
                    _mobileTopMenu.HelperSettingsPressed -= _mobileHudActions.OpenHelperSettings;
                    _mobileTopMenu.TopToggleChanged -= OnMobileHudToggleChanged;
                }
            }
            if (_mobileMapWarpDropdown != null)
            {
                _mobileMapWarpDropdown.MapSelected -= OnMobileMapWarpSelected;
                _mobileMapWarpDropdown.Closed -= SyncMobileMapDropdownState;
            }
            if (_mobileInventoryPanel != null)
            {
                _mobileInventoryPanel.Closed -= SyncMobileInventoryVisibility;
            }
            if (_chatLog != null)
            {
                _chatLog.ChatBodyPressed -= OnMobileChatBodyPressed;
                _chatLog.WhisperTargetRequested -= StartWhisperToPlayer;
            }
            _chatInput?.CloseMobileChatOverlay();
            base.Dispose();
        }
    }
}
