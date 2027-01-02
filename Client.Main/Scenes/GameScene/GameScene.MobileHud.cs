using System;
using System.Collections.Generic;
using System.Reflection;
using Client.Main.Configuration;
using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Mobile;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Data;
using Client.Main.Graphics;
using Client.Main.Models;
using Client.Main.Objects;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;

namespace Client.Main.Scenes
{
    /// <summary>
    /// Isolated Mobile/iOS HUD shell preserving the exact Muoffline screenshot layout
    /// (top-left PlayerStatusHud, top-right MobileTopMenu + MapHeader/MapWarp, left potion slots + VirtualJoystick,
    /// right ATK + 4-skill arc + 1/2 + lock, bottom ExperienceBar with FPS/Battery/Offline)
    /// while running on top of muonline's new rendering pipeline and BmdPreviewRenderer.
    /// </summary>
    public partial class GameScene
    {
        private bool _useMobileHud;
        private bool _mobileHelperEnabled;
        private bool _mobileTargetLocked;
        private bool _mobileHudShown = true;
        private int _mobileSkillPage;
        private int _pendingMobileSkillSlotIndex = -1;
        private double _mobileSkillRefreshElapsed;
        private readonly SkillEntryState[] _mobileSkillSlots = new SkillEntryState[SkillSlotConfigStore.TotalSlots];
        private CharacterState _mobileSubscribedCharState;
        private MonsterObject _mobileLockedTarget;
        private MobileHelperConfig _mobileHelperConfig = new();
        private Client.Main.Controls.UI.Mobile.VirtualJoystickControl _mobileVirtualJoystick;
        private PlayerStatusHudControl _mobilePlayerStatusHud;
        private MobileTopMenuControl _mobileTopMenu;
        private MobileMapHeaderControl _mobileMapHeader;
        private MobileMapWarpDropdown _mobileMapWarpDropdown;
        private MobileHudControl _mobileHud;
        private ExperienceBarControl _mobileExpBar;
        private MobileInventoryPanel _mobileInventoryPanel;
        private MobileCharacterWindow _mobileCharacterWindow;
        private MobileHelperSettingsModal _mobileHelperSettingsModal;
        private MobileGameplaySettingsModal _mobileGameplaySettingsModal;

        // Canonical Season 6 Gate.bmd destination rectangles (preferred for offline warps so S20 Gate.bmd never mismatches).
        private static readonly Dictionary<int, (byte MapId, byte X1, byte Y1, byte X2, byte Y2)> s_fallbackWarpGates = new()
        {
            [2] = (1, 107, 247, 110, 248),     // Dungeon 1 entrance (outside/field)
            [6] = (1, 231, 126, 234, 127),     // Dungeon 2 (outside/field)
            [10] = (1, 3, 83, 4, 86),          // Dungeon 3 (outside/field)
            [17] = (0, 133, 118, 151, 135),    // Lorencia town (SafeZone)
            [22] = (2, 197, 35, 218, 50),      // Devias town (SafeZone)
            [27] = (3, 171, 108, 177, 117),    // Noria town (SafeZone)
            [31] = (4, 241, 237, 244, 238),    // Lost Tower 2 (outside/field)
            [33] = (4, 86, 166, 87, 168),      // Lost Tower 3 (outside/field)
            [35] = (4, 87, 86, 88, 89),        // Lost Tower 4 (outside/field)
            [37] = (4, 128, 53, 131, 54),      // Lost Tower 5 (outside/field)
            [39] = (4, 52, 53, 55, 54),        // Lost Tower 6 (outside/field)
            [41] = (4, 8, 85, 9, 87),          // Lost Tower 7 (outside/field)
            [42] = (4, 203, 70, 213, 81),      // Lost Tower 1 (SafeZone)
            [49] = (7, 14, 12, 27, 26),        // Atlans town (SafeZone)
            [50] = (6, 62, 115, 65, 118),      // Arena / Stadium (outside/field)
            [57] = (8, 187, 54, 203, 69),      // Tarkan town (SafeZone)
            [63] = (10, 14, 13, 16, 16),       // Icarus entrance (outside/field)
            [72] = (2, 23, 27, 27, 29),        // Devias 2 (outside/field)
            [73] = (2, 224, 231, 227, 234),    // Devias 3 (outside/field)
            [74] = (2, 69, 181, 72, 184),      // Devias 4 (outside/field)
            [75] = (7, 225, 53, 228, 56),      // Atlans 2 (outside/field)
            [76] = (7, 62, 163, 68, 168),      // Atlans 3 (outside/field)
            [77] = (8, 96, 143, 100, 146),     // Tarkan 2 (outside/field)
            [114] = (34, 225, 41, 231, 46),    // Crywolf (SafeZone)
            [119] = (33, 81, 8, 88, 14),       // Aida 1 (SafeZone)
            [138] = (37, 20, 217, 24, 222),    // Kanturu Ruins 1 (outside/field)
            [139] = (38, 65, 103, 70, 108),    // Kanturu Relics (outside/field)
            [140] = (33, 180, 174, 185, 179),  // Aida 2 (outside/field)
            [141] = (37, 96, 19, 101, 24),     // Kanturu Ruins 2 (outside/field)
            [267] = (51, 51, 216, 57, 222),    // Elbeland town (SafeZone)
            [268] = (51, 168, 28, 174, 34),    // Elbeland 2 (outside/field)
            [269] = (51, 225, 180, 231, 186),  // Elbeland 3 (outside/field)
            [273] = (56, 135, 105, 140, 110),  // Swamp of Calmness (outside/field)
            [287] = (57, 222, 210, 226, 214),  // Raklion town (SafeZone)
            [294] = (63, 120, 128, 126, 134),  // Vulcanus town (SafeZone)
            [334] = (37, 70, 102, 75, 107),    // Kanturu Ruins 3 (outside/field)
            [335] = (80, 124, 123, 128, 127),  // Karutan 1 town (SafeZone)
            [344] = (81, 164, 14, 168, 18),    // Karutan 2 (outside/field) — WorldInfo(81)
            [401] = (34, 225, 41, 231, 46),    // Crywolf fortress (SafeZone)
            [402] = (41, 27, 74, 31, 78),      // Barracks of Balgass (outside/field)
            [403] = (42, 95, 168, 99, 172),    // Balgass Refuge (outside/field)
            [404] = (36, 15, 76, 20, 81),      // Kalima 7 (outside/field)
            [405] = (31, 60, 10, 66, 16),      // Land of Trials (outside/field)
            [406] = (57, 222, 210, 226, 214),  // Raklion (SafeZone)
            [407] = (114, 122, 128, 128, 134), // Loren Market (SafeZone) — WorldInfo(114)
        };

        // Gates whose canonical Webzen Season 6 destination is inside a SafeZone (town).
        private static readonly HashSet<int> s_townWarpGates = new()
        {
            17, 22, 27, 42, 49, 57, 114, 119, 267, 287, 294, 335, 401, 406, 407
        };

        private bool IsMobileHudActive => _useMobileHud;

        private bool IsMobileModalOpen()
            => _mobileCharacterWindow?.Visible == true
               || _mobileInventoryPanel?.Visible == true
               || _mobileHelperSettingsModal?.Visible == true
               || _mobileGameplaySettingsModal?.Visible == true
               || _mobileMapWarpDropdown?.Visible == true
               || _skillSelectionPanel?.Visible == true;

        private void ResetMobileJoystick()
        {
            _mobileVirtualJoystick?.Reset();
            _hero?.EndJoystickMovement();
        }

        private void InitializeMobileHud()
        {
            _useMobileHud = OperatingSystem.IsIOS() || OperatingSystem.IsAndroid();
            if (!_useMobileHud)
                return;

            var charState = MuGame.Network?.GetCharacterState();
            _mobileHelperConfig = MobileHelperConfigStore.Load(charState?.Name, _logger);

            _mobileVirtualJoystick = new Client.Main.Controls.UI.Mobile.VirtualJoystickControl
            {
                InputBlocked = IsMobileModalOpen
            };
            _mobilePlayerStatusHud = new PlayerStatusHudControl(charState)
            {
                Joystick = _mobileVirtualJoystick,
                AvatarInputBlocked = IsMobileModalOpen
            };
            _mobileTopMenu = new MobileTopMenuControl
            {
                InputBlocked = IsMobileModalOpen,
                TopToggleOn = true,
                BatterySaverActive = MuGame.Instance?.IsBatterySaverEnabled ?? false,
                HelperUnlockLevel = 20
            };
            _mobileMapHeader = new MobileMapHeaderControl
            {
                InputBlocked = IsMobileModalOpen
            };
            _mobileMapWarpDropdown = new MobileMapWarpDropdown();
            _mobileMapWarpDropdown.SetHeaderRectProvider(() => _mobileMapHeader?.GetHeaderVirtualRect() ?? Rectangle.Empty);
            _mobileHud = new MobileHudControl
            {
                Joystick = _mobileVirtualJoystick,
                InputBlocked = IsMobileModalOpen
            };
            _mobileExpBar = new ExperienceBarControl(charState);
            _mobileInventoryPanel = new MobileInventoryPanel(_inventoryControl);
            _mobileCharacterWindow = new MobileCharacterWindow(_inventoryControl);
            _mobileHelperSettingsModal = new MobileHelperSettingsModal();
            _mobileGameplaySettingsModal = new MobileGameplaySettingsModal
            {
                GetHuntRange = () => _mobileHelperConfig.HuntRange,
                SetHuntRange = range =>
                {
                    int clamped = Math.Clamp(range, MobileHelperConfig.MinRange, MobileHelperConfig.MaxRange);
                    _mobileHelperConfig.HuntRange = clamped;
                    var st = MuGame.Network?.GetCharacterState();
                    MobileHelperConfigStore.Save(st?.Name, _mobileHelperConfig, _logger);
                }
            };

            // Top menu & status HUD button wiring
            _mobilePlayerStatusHud.AvatarPressed += OnMobileCharacterPressed;
            _mobileTopMenu.InventoryPressed += OnMobileInventoryPressed;
            _mobileTopMenu.SettingsPressed += OnMobileSettingsPressed;
            _mobileTopMenu.BatteryPressed += OnMobileBatteryPressed;
            _mobileTopMenu.HelperPressed += OnMobileHelperTogglePressed;
            _mobileTopMenu.HelperSettingsPressed += OnMobileHelperSettingsPressed;
            _mobileTopMenu.MailPressed += () => ShowMobileSystemMessage("Hộp thư chỉ hoạt động ở chế độ Online.");
            _mobileTopMenu.GuildPressed += () => ShowMobileSystemMessage("Guild chỉ hoạt động ở chế độ Online.");
            _mobileTopMenu.CalendarPressed += () => ShowMobileSystemMessage("Sự kiện chỉ hoạt động ở chế độ Online.");
            _mobileTopMenu.ShopPressed += () => ShowMobileSystemMessage("Cửa hàng CashShop chỉ hoạt động ở chế độ Online.");
            _mobileTopMenu.ChestPressed += () => _inventoryControl?.TryToggleEquipItem(0, 12, out _);
            _mobileTopMenu.TopToggleChanged += on =>
            {
                _mobileHudShown = on;
                if (!on)
                    ResetMobileJoystick();
                ApplyMobileHudVisibility();
            };

            // Map header & warp dropdown
            _mobileMapHeader.HeaderPressed += OnMobileMapHeaderPressed;
            _mobileMapWarpDropdown.MapSelected += OnMobileMapWarpSelected;
            _mobileMapWarpDropdown.MapBlocked += msg => ShowMobileSystemMessage(msg);
            _mobileMapWarpDropdown.Closed += () =>
            {
                if (_mobileMapHeader != null)
                    _mobileMapHeader.IsDropdownOpen = false;
            };

            // Modal close synchronization
            _mobileInventoryPanel.Closed += SyncMobileInventoryVisibility;
            _mobileCharacterWindow.Closed += () =>
            {
                if (FocusControl == _mobileCharacterWindow)
                    FocusControl = null;
            };
            _mobileGameplaySettingsModal.Closed += () =>
            {
                if (_mobileTopMenu != null)
                    _mobileTopMenu.SettingsActive = false;
                if (FocusControl == _mobileGameplaySettingsModal)
                    FocusControl = null;
            };
            _mobileHelperSettingsModal.Closed += () =>
            {
                if (FocusControl == _mobileHelperSettingsModal)
                    FocusControl = null;
            };
            _mobileHelperSettingsModal.SaveRequested += cfg =>
            {
                _mobileHelperConfig = cfg.Clone();
                var st = MuGame.Network?.GetCharacterState();
                MobileHelperConfigStore.Save(st?.Name, _mobileHelperConfig, _logger);
                ShowMobileSystemMessage("Đã lưu cấu hình MU Helper.");
            };

            // Combat cluster & chat buttons
            _mobileHud.AtkPressed += OnMobileAttackAction;
            _mobileHud.SwordPressed += OnMobileAttackAction;
            _mobileHud.TargetLockPressed += OnMobileTargetLockToggle;
            _mobileHud.PageTogglePressed += () =>
            {
                _mobileSkillPage = _mobileHud.SkillPageIndex;
                RefreshMobileSkillSlotLabels();
            };
            _mobileHud.SkillSlotPressed += OnMobileSkillSlotAction;
            _mobileHud.SkillSlotEditRequested += OnMobileSkillSlotEditRequested;
            _mobileHud.ChatPressed += OnMobileChatPressed;
            if (_skillSelectionPanel != null)
            {
                _skillSelectionPanel.SkillSelected += OnMobileSkillSelectedFromPanel;
                _skillSelectionPanel.HotbarKeyOf = GetMobileSkillHotbarKey;
            }
            if (charState != null)
            {
                _mobileSubscribedCharState = charState;
                charState.EquipmentChanged += OnMobileEquipmentChanged;
            }
            LoadMobileSkillSlots();
            _mobileHud.LeftQuickSlotPressed += slotIdx =>
            {
                if (_inventoryControl != null)
                {
                    byte invSlot = (byte)(InventorySlotOffsetFallback + slotIdx);
                    _inventoryControl.ConsumeInventorySlot(invSlot, null);
                }
            };

            if (_chatLog != null)
            {
                var mobileChat = MobileHudControl.ComputeMobileChatLayout(UiScaler.VirtualSize.ToVector2());
                _chatLog.ConfigureMobileLayout(mobileChat.X, mobileChat.Width, mobileChat.BottomY, startCollapsed: false, targetHeight: mobileChat.Height);
                _chatLog.InputBlocked = IsMobileModalOpen;
                _chatLog.ChatBodyPressed += OnMobileChatBodyPressed;
                _chatLog.WhisperTargetRequested += StartWhisperToPlayer;
            }

            Controls.Add(_mobileVirtualJoystick);
            Controls.Add(_mobilePlayerStatusHud);
            Controls.Add(_mobileExpBar);
            Controls.Add(_mobileHud);
            Controls.Add(_mobileTopMenu);
            Controls.Add(_mobileMapHeader);
            Controls.Add(_mobileMapWarpDropdown);
            Controls.Add(_mobileInventoryPanel);
            Controls.Add(_mobileCharacterWindow);
            Controls.Add(_mobileHelperSettingsModal);
            Controls.Add(_mobileGameplaySettingsModal);

            _chatLog?.BringToFront();
            _chatInput?.BringToFront();
            _mobileVirtualJoystick.BringToFront();
            _mobilePlayerStatusHud.BringToFront();
            _mobileExpBar.BringToFront();
            _mobileHud.BringToFront();
            _mobileTopMenu.BringToFront();
            _mobileMapHeader.BringToFront();
            _mobileMapWarpDropdown.BringToFront();
            _mobileInventoryPanel.BringToFront();
            _mobileCharacterWindow.BringToFront();
            _mobileHelperSettingsModal.BringToFront();
            _mobileGameplaySettingsModal.BringToFront();

            if (MuGame.OfflineWorldService != null)
            {
                MuGame.OfflineWorldService.HelperEnabledProvider = () => _mobileHelperEnabled;
                MuGame.OfflineWorldService.HelperConfigProvider = () => _mobileHelperConfig;
                MuGame.OfflineWorldService.SystemMessageEmitted += OnOfflineWorldSystemMessageMobile;
                if (MuGame.AppSettings?.OfflineMode == true && !MuGame.OfflineWorldService.IsRunning)
                    MuGame.OfflineWorldService.Start();
            }

            RefreshMobileSkillSlotLabels();
            UpdateMobileMapHeaderText();
            ApplyMobileHudVisibility();
        }

        private const int InventorySlotOffsetFallback = 12;

        private void CloseCompetingMobileModals(GameControl keep)
        {
            if (_chatInput?.Visible == true)
                _chatInput.Hide();
            if (keep != _mobileMapWarpDropdown && _mobileMapWarpDropdown?.Visible == true)
                _mobileMapWarpDropdown.Close();
            if (keep != _mobileInventoryPanel && _mobileInventoryPanel?.Visible == true)
                _mobileInventoryPanel.HidePanel();
            if (keep != _mobileCharacterWindow && _mobileCharacterWindow?.Visible == true)
                _mobileCharacterWindow.HideWindow();
            if (keep != _mobileHelperSettingsModal && _mobileHelperSettingsModal?.Visible == true)
                _mobileHelperSettingsModal.Close();
            if (keep != _mobileGameplaySettingsModal && _mobileGameplaySettingsModal?.Visible == true)
                _mobileGameplaySettingsModal.Close();
            if (_pauseMenu?.Visible == true)
                _pauseMenu.Visible = false;
        }

        private void OnMobileInventoryPressed()
        {
            SetMouseInputConsumed();
            if (_mobileInventoryPanel == null)
            {
                if (_inventoryControl != null)
                {
                    if (_inventoryControl.Visible) _inventoryControl.Hide();
                    else _inventoryControl.Show();
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                }
                return;
            }

            ResetMobileJoystick();
            CloseCompetingMobileModals(_mobileInventoryPanel);
            _mobileInventoryPanel.Toggle();
            if (_mobileInventoryPanel.Visible)
            {
                _mobileInventoryPanel.BringToFront();
                FocusControl = _mobileInventoryPanel;
            }
            else if (FocusControl == _mobileInventoryPanel)
            {
                FocusControl = null;
            }
            SyncMobileInventoryVisibility();
        }

        private void OnMobileSettingsPressed()
        {
            SetMouseInputConsumed();
            if (_mobileGameplaySettingsModal == null)
                return;

            ResetMobileJoystick();
            CloseCompetingMobileModals(_mobileGameplaySettingsModal);
            _mobileGameplaySettingsModal.Toggle();
            bool open = _mobileGameplaySettingsModal.Visible;
            if (_mobileTopMenu != null)
                _mobileTopMenu.SettingsActive = open;

            if (open)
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

        private void OnMobileCharacterPressed()
        {
            SetMouseInputConsumed();
            if (_mobileCharacterWindow == null)
                return;

            ResetMobileJoystick();
            CloseCompetingMobileModals(_mobileCharacterWindow);
            _mobileCharacterWindow.Toggle();
            if (_mobileCharacterWindow.Visible)
            {
                _mobileCharacterWindow.BringToFront();
                FocusControl = _mobileCharacterWindow;
            }
            else if (FocusControl == _mobileCharacterWindow)
            {
                FocusControl = null;
            }
        }

        private void OnMobileHelperTogglePressed()
        {
            SetMouseInputConsumed();
            _mobileHelperEnabled = !_mobileHelperEnabled;
            if (_mobileTopMenu != null)
                _mobileTopMenu.HelperActive = _mobileHelperEnabled;
            ShowMobileSystemMessage(_mobileHelperEnabled ? "MU Helper: ĐÃ BẬT." : "MU Helper: ĐÃ TẮT.");
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void OnMobileHelperSettingsPressed()
        {
            SetMouseInputConsumed();
            if (_mobileHelperSettingsModal == null)
                return;

            ResetMobileJoystick();
            CloseCompetingMobileModals(_mobileHelperSettingsModal);
            _mobileHelperSettingsModal.Toggle(_mobileHelperConfig);
            if (_mobileHelperSettingsModal.Visible)
            {
                _mobileHelperSettingsModal.BringToFront();
                FocusControl = _mobileHelperSettingsModal;
            }
            else if (FocusControl == _mobileHelperSettingsModal)
            {
                FocusControl = null;
            }
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void OnMobileBatteryPressed()
        {
            SetMouseInputConsumed();
            bool enable = !(MuGame.Instance?.IsBatterySaverEnabled ?? false);
            MuGame.Instance?.SetBatterySaver(enable);
            if (_mobileTopMenu != null)
                _mobileTopMenu.BatterySaverActive = enable;

            ShowMobileSystemMessage(enable
                ? "Tiết kiệm pin: BẬT (30 FPS)."
                : $"Tiết kiệm pin: TẮT ({MuGame.Instance?.EffectiveTargetFrameRate ?? 60} FPS).");
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void OnMobileMapHeaderPressed()
        {
            if (_mobileInventoryPanel?.Visible == true ||
                _mobileCharacterWindow?.Visible == true ||
                _mobileHelperSettingsModal?.Visible == true ||
                _mobileGameplaySettingsModal?.Visible == true)
                return;

            SetMouseInputConsumed();
            if (_mobileMapWarpDropdown == null)
                return;

            ResetMobileJoystick();
            _mobileMapWarpDropdown.Toggle();
            if (_mobileMapHeader != null)
                _mobileMapHeader.IsDropdownOpen = _mobileMapWarpDropdown.Visible;
            if (_mobileMapWarpDropdown.Visible)
                _mobileMapWarpDropdown.BringToFront();
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void SyncMobileInventoryVisibility()
        {
            bool bagOpen = _mobileInventoryPanel?.Visible == true;
            if (_mobileTopMenu != null)
            {
                _mobileTopMenu.InventoryActive = bagOpen;
                _mobileTopMenu.RightMenuVisible = !bagOpen;
            }
            if (_mobileHud != null)
                _mobileHud.CombatClusterVisible = !bagOpen;
            if (_mobileMapHeader != null)
                _mobileMapHeader.Visible = !bagOpen && _mobileHudShown && !GameSettingsStore.Current.HideMiniMap;
            if (bagOpen && _mobileMapWarpDropdown?.Visible == true)
                _mobileMapWarpDropdown.Close();
            if (bagOpen)
                _mobileExpBar?.BringToFront();
        }

        public void ApplyLiveGameSettings()
        {
            if (!_useMobileHud)
                return;

            SyncMobileInventoryVisibility();
            ApplyMobileHudVisibility();
            _chatLog?.RefreshFontScale();
            PositionMobileChatLog();
            if (_mobileTopMenu != null)
                _mobileTopMenu.BatterySaverActive = MuGame.Instance?.IsBatterySaverEnabled ?? false;
        }

        private void LoadMobileSkillSlots()
        {
            var charState = MuGame.Network?.GetCharacterState();
            var cls = charState?.Class ?? _characterInfo.Class;
            string charKey = !string.IsNullOrWhiteSpace(charState?.Name) && charState.Name != "???"
                ? charState.Name
                : _characterInfo.Name;
            var savedIds = SkillSlotConfigStore.Load(charKey, cls, charState, _logger);

            for (int i = 0; i < _mobileSkillSlots.Length; i++)
            {
                ushort sid = i < savedIds.Length ? savedIds[i] : (ushort)0;
                _mobileSkillSlots[i] = sid != 0 && charState != null ? charState.FindSkill(sid) : null;
            }
        }

        private void SaveMobileSkillSlots()
        {
            var charState = MuGame.Network?.GetCharacterState();
            var cls = charState?.Class ?? _characterInfo.Class;
            string charKey = !string.IsNullOrWhiteSpace(charState?.Name) && charState.Name != "???"
                ? charState.Name
                : _characterInfo.Name;
            var ids = new ushort[_mobileSkillSlots.Length];
            for (int i = 0; i < _mobileSkillSlots.Length; i++)
                ids[i] = _mobileSkillSlots[i]?.SkillId ?? 0;

            SkillSlotConfigStore.Save(charKey, cls, ids, _logger);
        }

        private void OnMobileEquipmentChanged()
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                var charState = MuGame.Network?.GetCharacterState();
                if (charState != null)
                {
                    bool changed = false;
                    for (int i = 0; i < _mobileSkillSlots.Length; i++)
                    {
                        var slot = _mobileSkillSlots[i];
                        if (slot == null)
                            continue;
                        var latest = charState.FindSkill(slot.SkillId);
                        if (latest == null || SkillEligibilityService.CheckAssignable(charState, slot.SkillId) != SkillEligibilityResult.Ok)
                        {
                            _mobileSkillSlots[i] = null;
                            changed = true;
                        }
                        else
                        {
                            _mobileSkillSlots[i] = latest;
                        }
                    }
                    if (changed)
                        SaveMobileSkillSlots();
                }
                RefreshMobileSkillSlotLabels();
            });
        }

        private string GetMobileSkillHotbarKey(ushort skillId)
        {
            if (!_useMobileHud)
                return null;
            for (int i = 0; i < _mobileSkillSlots.Length; i++)
            {
                if (_mobileSkillSlots[i]?.SkillId == skillId)
                    return $"T{(i / 4) + 1}-{(i % 4) + 1}";
            }
            return null;
        }

        private bool IsHeroInSafeZoneForMobile()
        {
            if (_hero == null || World is not WalkableWorldControl walkable || walkable.Terrain == null)
                return false;
            var flags = walkable.Terrain.RequestTerrainFlag((int)_hero.Location.X, (int)_hero.Location.Y);
            return flags.HasFlag(Client.Data.ATT.TWFlags.SafeZone);
        }

        private void RefreshMobileSkillSlotLabels()
        {
            if (_mobileHud == null)
                return;

            var charState = MuGame.Network?.GetCharacterState();
            bool isInSafeZone = IsHeroInSafeZoneForMobile();
            bool isHeroDead = _hero?.IsDead == true;
            bool hasParty = MuGame.Network?.GetPartyManager()?.IsPartyActive() == true;

            _mobileSkillPage = _mobileHud.SkillPageIndex;
            int offset = _mobileSkillPage * 4;
            for (int i = 0; i < 4; i++)
            {
                int globalIdx = offset + i;
                var skill = _mobileSkillSlots[globalIdx];
                if (skill == null || skill.SkillId == 0)
                {
                    _mobileHud.SetSkillSlot(i, 0, 0, 0, isUsable: false, 0f, 0f, null);
                    continue;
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

                string fallback = SkillDatabase.GetSkillName(skill.SkillId);
                if (string.IsNullOrWhiteSpace(fallback))
                    fallback = $"S{skill.SkillId}";
                else if (fallback.Length > 4)
                    fallback = fallback[..4];

                _mobileHud.SetSkillSlot(
                    i,
                    skill.SkillId,
                    def?.MagicIcon ?? 0,
                    def?.SkillUseType ?? 0,
                    isUsable,
                    remainCd,
                    totalCd,
                    fallback);
            }
        }

        private void OnMobileSkillSlotEditRequested(int slotIndex)
        {
            if ((uint)slotIndex >= 4 || _mobileHud == null || _skillSelectionPanel == null)
                return;

            var charState = MuGame.Network?.GetCharacterState();
            if (charState == null)
                return;

            _mobileSkillPage = _mobileHud.SkillPageIndex;
            int globalIndex = _mobileSkillPage * 4 + slotIndex;
            if (_skillSelectionPanel.Visible && _pendingMobileSkillSlotIndex == globalIndex)
            {
                _skillSelectionPanel.Close();
                _pendingMobileSkillSlotIndex = -1;
                return;
            }

            if (_chatInput?.Visible == true)
                _chatInput.Hide();

            bool hasAnySkill = false;
            foreach (var _ in charState.GetSkills())
            {
                hasAnySkill = true;
                break;
            }
            if (!hasAnySkill)
            {
                ShowMobileSystemMessage("Nhân vật chưa học kỹ năng nào (hãy trang bị vũ khí có skill hoặc dùng sách kỹ năng).");
                return;
            }

            _pendingMobileSkillSlotIndex = globalIndex;
            _skillSelectionPanel.TargetSlotLabel = $"Trang {_mobileSkillPage + 1} - Ô {slotIndex + 1}";
            _skillSelectionPanel.Open(charState);
            _skillSelectionPanel.BringToFront();
        }

        private void OnMobileSkillSelectedFromPanel(SkillEntryState skill)
        {
            if (!_useMobileHud || _pendingMobileSkillSlotIndex < 0 || _pendingMobileSkillSlotIndex >= _mobileSkillSlots.Length || skill == null)
                return;

            int targetIdx = _pendingMobileSkillSlotIndex;
            _pendingMobileSkillSlotIndex = -1;
            _skillSelectionPanel?.Close();

            var charState = MuGame.Network?.GetCharacterState();
            var check = SkillEligibilityService.CheckAssignable(charState, skill.SkillId);
            if (check != SkillEligibilityResult.Ok)
            {
                ShowMobileSystemMessage(SkillEligibilityService.FormatFailureMessage(check, skill.SkillId));
                return;
            }

            var ids = new ushort[_mobileSkillSlots.Length];
            for (int i = 0; i < _mobileSkillSlots.Length; i++)
                ids[i] = _mobileSkillSlots[i]?.SkillId ?? 0;

            int movedFrom = SkillSlotConfigStore.AssignSlotUnique(ids, targetIdx, skill.SkillId);
            if (movedFrom >= 0)
                _mobileSkillSlots[movedFrom] = null;

            _mobileSkillSlots[targetIdx] = skill;
            SaveMobileSkillSlots();
            RefreshMobileSkillSlotLabels();
        }

        private MonsterObject FindNearestMobileMonster()
        {
            if (_hero == null || World == null)
                return null;

            MonsterObject best = null;
            float bestDistSq = 12f * 12f;
            var heroTile = _hero.Location;
            foreach (var obj in World.Objects)
            {
                if (obj is not MonsterObject m || m.Hidden || !m.Visible || m.IsDead)
                    continue;
                float dx = m.Location.X - heroTile.X;
                float dy = m.Location.Y - heroTile.Y;
                float dSq = dx * dx + dy * dy;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = m;
                }
            }
            return best;
        }

        private void OnMobileAttackAction()
        {
            var target = _mobileTargetLocked && _mobileLockedTarget != null && !_mobileLockedTarget.IsDead
                ? _mobileLockedTarget
                : FindNearestMobileMonster();
            if (target != null)
            {
                _mobileLockedTarget = target;
                _hero?.Attack(target);
            }
        }

        private void OnMobileTargetLockToggle()
        {
            _mobileTargetLocked = !_mobileTargetLocked;
            _mobileLockedTarget = _mobileTargetLocked ? FindNearestMobileMonster() : null;
            _mobileHud?.SetTargetLockActive(_mobileTargetLocked);
        }

        private void OnMobileSkillSlotAction(int slotIndex)
        {
            if ((uint)slotIndex >= 4 || _mobileHud == null || _hero == null || _hero.IsDead)
                return;

            _mobileSkillPage = _mobileHud.SkillPageIndex;
            int globalIndex = _mobileSkillPage * 4 + slotIndex;
            var assignedSkill = _mobileSkillSlots[globalIndex];
            if (assignedSkill == null)
            {
                OnMobileSkillSlotEditRequested(slotIndex);
                return;
            }

            var charState = MuGame.Network?.GetCharacterState();
            var assignCheck = SkillEligibilityService.CheckAssignable(charState, assignedSkill.SkillId);
            if (assignCheck != SkillEligibilityResult.Ok)
            {
                _mobileSkillSlots[globalIndex] = null;
                SaveMobileSkillSlots();
                RefreshMobileSkillSlotLabels();
                ShowMobileSystemMessage(SkillEligibilityService.FormatFailureMessage(assignCheck, assignedSkill.SkillId));
                return;
            }

            var target = _mobileTargetLocked && _mobileLockedTarget != null && !_mobileLockedTarget.IsDead
                ? _mobileLockedTarget
                : FindNearestMobileMonster();

            if (_skillController != null &&
                !_skillController.TryCastSkillForMobile(assignedSkill, target, out var failureReason))
            {
                float remainCd = _skillController.GetRemainingCooldownSeconds(assignedSkill.SkillId);
                string msg = failureReason != SkillEligibilityResult.Ok
                    ? SkillEligibilityService.FormatFailureMessage(failureReason, assignedSkill.SkillId, remainCd)
                    : (target == null ? "Không có quái vật trong tầm đánh." : null);
                if (!string.IsNullOrEmpty(msg))
                    ShowMobileSystemMessage(msg);
            }
            RefreshMobileSkillSlotLabels();
        }

        private async void OnMobileMapWarpSelected(MoveCommandInfo info)
        {
            if (MuGame.AppSettings?.OfflineMode != true)
            {
                OnMapWarpRequested(info.Index, info.DisplayName);
                return;
            }

            var state = MuGame.Network?.GetCharacterState();
            if (state == null)
            {
                ShowMobileSystemMessage("Không tìm thấy dữ liệu nhân vật.");
                return;
            }

            int reqLv = MobileMapWarpDropdown.GetEffectiveRequiredLevel(info, state);
            if (state.Level < reqLv)
            {
                ShowMobileSystemMessage($"Cần tối thiểu Lv {reqLv} (hiện tại Lv {state.Level}).");
                return;
            }

            if (state.InventoryZen < (uint)info.RequiredZen)
            {
                ShowMobileSystemMessage($"Không đủ Zen để dịch chuyển tới {info.DisplayName}.");
                return;
            }

            Type worldType = ResolveOfflineWorldType(info);
            if (worldType == null)
            {
                ShowMobileSystemMessage($"Chưa hỗ trợ bản đồ {info.DisplayName} ở chế độ Offline (chưa trừ Zen).");
                return;
            }

            if (_mapController?.IsChangingWorld == true)
                return;

            try
            {
                ResetMobileJoystick();
                bool sameWorld = World != null && World.GetType() == worldType && World.Status == GameControlStatus.Ready;
                if (!sameWorld)
                {
                    await ChangeMap(worldType);
                }

                if (World is WalkableWorldControl targetWorld && _hero != null)
                {
                    PlaceHeroAtOfflineWarpSpawn(info, targetWorld);
                    byte sx = (byte)Math.Clamp((int)MathF.Round(_hero.Location.X), 0, Constants.TERRAIN_SIZE - 1);
                    byte sy = (byte)Math.Clamp((int)MathF.Round(_hero.Location.Y), 0, Constants.TERRAIN_SIZE - 1);
                    state.UpdateMap(targetWorld.MapId);
                    state.UpdatePosition(sx, sy);
                }

                uint newZen = state.InventoryZen >= (uint)info.RequiredZen
                    ? state.InventoryZen - (uint)info.RequiredZen
                    : 0u;
                state.UpdateInventoryZen(newZen);
                MuGame.OfflineSaveService?.RequestAutoSave(state);
                UpdateMobileMapHeaderText();
                ShowMobileSystemMessage($"Đã dịch chuyển tới {info.DisplayName}.");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Offline warp to {Map} failed.", info.DisplayName);
                ShowMobileSystemMessage($"Dịch chuyển thất bại tới {info.DisplayName} (chưa trừ Zen).");
            }
        }

        private void PlaceHeroAtOfflineWarpSpawn(MoveCommandInfo info, WalkableWorldControl world)
        {
            var terrain = world.Terrain;
            int tx = (int)Math.Clamp(_hero.Location.X, 0, Constants.TERRAIN_SIZE - 1);
            int ty = (int)Math.Clamp(_hero.Location.Y, 0, Constants.TERRAIN_SIZE - 1);
            bool found = false;

            // 1. Canonical Season 6 destination rectangles (matches original Webzen S6 town vs outside-town spawns
            //    even when the client reads Season 20 Gate.bmd whose gate indices can differ).
            if (s_fallbackWarpGates.TryGetValue(info.Gate, out var fg) && fg.MapId == world.MapId)
            {
                found = TryPickGateSpawnTile(terrain, fg.X1, fg.Y1, fg.X2, fg.Y2, out tx, out ty);
            }

            // 2. Fallback to Gate.bmd when a warp gate is not in the canonical S6 table.
            if (!found &&
                GateDataManager.Instance.TryGetGateByIndex(info.Gate, out var bmdGate) &&
                bmdGate.Map == world.MapId)
            {
                found = TryPickGateSpawnTile(terrain, bmdGate.X1, bmdGate.Y1, bmdGate.X2, bmdGate.Y2, out tx, out ty);
            }

            // 3. Respect town vs outside-town intent if gate metadata is missing:
            //    Town warps prefer SafeZone; hunting/field warps prefer non-SafeZone walkable tiles.
            bool isTownWarp = s_townWarpGates.Contains(info.Gate);
            if (!found && terrain != null)
            {
                found = isTownWarp
                    ? TryFindTerrainSpawn(terrain, requireSafeZone: true, out tx, out ty)
                    : TryFindTerrainSpawn(terrain, requireSafeZone: false, out tx, out ty);
            }

            if (!found && terrain != null)
            {
                tx = Math.Clamp(tx, 1, Constants.TERRAIN_SIZE - 2);
                ty = Math.Clamp(ty, 1, Constants.TERRAIN_SIZE - 2);
                TryExpandWalkableSearch(terrain, tx, ty, maxRadius: 24, preferSafeZone: isTownWarp, out tx, out ty);
            }

            float wx = (tx + 0.5f) * Constants.TERRAIN_SCALE;
            float wy = (ty + 0.5f) * Constants.TERRAIN_SCALE;
            float wz = terrain?.RequestTerrainHeight(wx, wy) ?? 0f;

            _hero.StopMovement();
            _hero.Location = new Vector2(tx, ty);
            _hero.Position = new Vector3(wx, wy, wz);
            _hero.MoveTargetPosition = _hero.Position;
            _hero.SnapToTerrainHeight(updateCamera: true);
        }

        private static bool IsTileWalkable(TerrainControl terrain, int x, int y)
        {
            if (terrain == null || x < 0 || y < 0 || x >= Constants.TERRAIN_SIZE || y >= Constants.TERRAIN_SIZE)
                return false;

            var flags = terrain.RequestTerrainFlag(x, y);
            return !flags.HasFlag(Client.Data.ATT.TWFlags.NoMove) &&
                   !flags.HasFlag(Client.Data.ATT.TWFlags.NoGround);
        }

        private static bool TryPickGateSpawnTile(
            TerrainControl terrain,
            int x1, int y1, int x2, int y2,
            out int outX, out int outY)
        {
            int minX = Math.Clamp(Math.Min(x1, x2), 0, Constants.TERRAIN_SIZE - 1);
            int maxX = Math.Clamp(Math.Max(x1, x2), 0, Constants.TERRAIN_SIZE - 1);
            int minY = Math.Clamp(Math.Min(y1, y2), 0, Constants.TERRAIN_SIZE - 1);
            int maxY = Math.Clamp(Math.Max(y1, y2), 0, Constants.TERRAIN_SIZE - 1);
            int cx = (minX + maxX) / 2;
            int cy = (minY + maxY) / 2;

            if (terrain == null || IsTileWalkable(terrain, cx, cy))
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

        private static bool TryFindTerrainSpawn(TerrainControl terrain, bool requireSafeZone, out int outX, out int outY)
        {
            long sumX = 0, sumY = 0, count = 0;
            int firstX = -1, firstY = -1;
            for (int y = 0; y < Constants.TERRAIN_SIZE; y++)
            {
                for (int x = 0; x < Constants.TERRAIN_SIZE; x++)
                {
                    if (!IsTileWalkable(terrain, x, y))
                        continue;

                    bool isSafe = terrain.RequestTerrainFlag(x, y).HasFlag(Client.Data.ATT.TWFlags.SafeZone);
                    if (isSafe != requireSafeZone)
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

            if (!requireSafeZone)
            {
                outX = firstX;
                outY = firstY;
                return true;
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
            TerrainControl terrain,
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

        private bool ApplyMobileHudVisibility()
        {
            if (!_useMobileHud)
                return false;

            // Hide all muonline desktop/touch HUDs so only the exact Muoffline Mobile HUD renders.
            if (_modernHud != null) { _modernHud.Visible = false; _modernHud.Interactive = false; }
            if (_classicBottomBar != null) { _classicBottomBar.Visible = false; _classicBottomBar.Interactive = false; }
            if (_classicTouchActions != null) { _classicTouchActions.Visible = false; _classicTouchActions.Interactive = false; _classicTouchActions.MasterAlpha = 0f; }
            if (_classicJoystick != null) { _classicJoystick.Visible = false; _classicJoystick.Interactive = false; }
            if (_classicTouchMenu != null) { _classicTouchMenu.Visible = false; _classicTouchMenu.Interactive = false; }
            if (_classicSkillImprint != null) { _classicSkillImprint.Visible = false; _classicSkillImprint.Interactive = false; }
            if (_classicPotionImprint != null) { _classicPotionImprint.Visible = false; _classicPotionImprint.Interactive = false; }
            if (_currentLocationControl != null) { _currentLocationControl.Visible = false; _currentLocationControl.Interactive = false; }
            if (_activeBuffsPanel != null) { _activeBuffsPanel.Visible = false; _activeBuffsPanel.Interactive = false; }
            if (_equipmentDurabilityHud != null) { _equipmentDurabilityHud.Visible = false; _equipmentDurabilityHud.Interactive = false; }
            if (_fpsLabel != null) _fpsLabel.Visible = false;
            if (_pingLabel != null) _pingLabel.Visible = false;

            bool bagOpen = _mobileInventoryPanel?.Visible == true;
            if (_mobileVirtualJoystick != null)
            {
                _mobileVirtualJoystick.Visible = _mobileHudShown;
                _mobileVirtualJoystick.Interactive = _mobileHudShown;
                if (!_mobileHudShown) _mobileVirtualJoystick.Reset();
            }
            if (_mobilePlayerStatusHud != null) { _mobilePlayerStatusHud.Visible = _mobileHudShown; _mobilePlayerStatusHud.Interactive = _mobileHudShown; }
            if (_mobileTopMenu != null)
            {
                _mobileTopMenu.Visible = true;
                _mobileTopMenu.Interactive = true;
                _mobileTopMenu.RightMenuVisible = !bagOpen;
                _mobileTopMenu.InventoryActive = bagOpen;
                _mobileTopMenu.SettingsActive = _mobileGameplaySettingsModal?.Visible == true;
                _mobileTopMenu.HelperActive = _mobileHelperEnabled;
                _mobileTopMenu.BatterySaverActive = MuGame.Instance?.IsBatterySaverEnabled ?? false;
            }
            if (_mobileMapHeader != null)
            {
                bool showMapHeader = _mobileHudShown && !bagOpen && !GameSettingsStore.Current.HideMiniMap;
                _mobileMapHeader.Visible = showMapHeader;
                _mobileMapHeader.Interactive = showMapHeader;
            }
            if (_mobileHud != null)
            {
                _mobileHud.Visible = _mobileHudShown;
                _mobileHud.Interactive = _mobileHudShown;
                _mobileHud.CombatClusterVisible = !bagOpen;
            }
            if (_mobileExpBar != null) { _mobileExpBar.Visible = _mobileHudShown; _mobileExpBar.Interactive = _mobileHudShown; }
            PositionMobileChatLog();
            return true;
        }

        private void OnMobileChatPressed()
        {
            if (_chatInput == null)
                return;

            if (Client.Main.Controls.UI.ChatInputBoxControl.PlatformChatOverlayHandler != null)
            {
                if (_chatInput.IsChatOverlayOpen)
                    _chatInput.CloseMobileChatOverlay();
                else
                    _chatInput.TryOpenMobileChatOverlay();
                PositionMobileChatLog();
                return;
            }

            if (_chatInput.Visible)
            {
                _chatInput.Hide();
            }
            else
            {
                _chatInput.Show();
                _chatInput.OpenChatKeyboard();
            }
            PositionMobileChatLog();
        }

        private void OnMobileChatBodyPressed()
        {
            if (_chatInput == null)
                return;

            if (Client.Main.Controls.UI.ChatInputBoxControl.PlatformChatOverlayHandler != null)
            {
                _chatInput.TryOpenMobileChatOverlay();
                PositionMobileChatLog();
                return;
            }

            if (!_chatInput.Visible)
                _chatInput.Show();

            _chatInput.OpenChatKeyboard();
            PositionMobileChatLog();
        }

        internal bool ShouldBlockWorldTouchForJoystick(Vector2 screenPoint)
        {
            if (!_useMobileHud)
                return false;

            if (MobileInputGuard.IsFrameConsumed || MobileInputGuard.IsMouseBlocked)
                return true;

            if (IsMobileModalOpen() || _pauseMenu?.Visible == true)
                return true;

            if (_mobileInventoryPanel != null && _mobileInventoryPanel.Visible && _mobileInventoryPanel.ContainsScreenPoint(screenPoint))
                return true;
            if (_mobileVirtualJoystick != null && _mobileVirtualJoystick.ShouldConsumeScreenPoint(screenPoint))
                return true;
            if (_mobileHud != null && _mobileHud.ShouldConsumeScreenPoint(screenPoint))
                return true;
            if (_mobileTopMenu != null && _mobileTopMenu.ShouldConsumeScreenPoint(screenPoint))
                return true;
            if (_mobileMapHeader != null && _mobileMapHeader.ShouldConsumeScreenPoint(screenPoint))
                return true;
            if (_mobilePlayerStatusHud != null && _mobilePlayerStatusHud.ShouldConsumeScreenPoint(screenPoint))
                return true;
            if (_chatLog != null && _chatLog.Visible && _chatLog.MobileLayoutEnabled && _chatLog.ContainsScreenPoint(screenPoint))
                return true;

            if (_chatInput != null && _chatInput.Visible)
            {
                Vector2 vPos = Client.Main.Controls.UI.Mobile.VirtualJoystickControl.ScreenToVirtual(screenPoint);
                if (_chatInput.DisplayRectangle.Contains((int)MathF.Round(vPos.X), (int)MathF.Round(vPos.Y)))
                    return true;
            }

            return false;
        }

        private void PositionMobileChatLog()
        {
            if (_chatLog == null || _mobileHud == null)
                return;

            var layout = MobileHudControl.ComputeMobileChatLayout(UiScaler.VirtualSize.ToVector2());
            bool overlayOpen = _chatInput?.IsChatOverlayOpen == true;
            bool inputVisible = _chatInput?.Visible == true;
            _mobileHud.ChatActive = inputVisible || overlayOpen;
            _chatLog.SuppressVisualsForOverlay = overlayOpen;
            if (_chatLog.Visible != _mobileHudShown)
                _chatLog.Visible = _mobileHudShown;

            if (_chatInput != null)
            {
                int inputX = layout.X + (layout.Width - Client.Main.Controls.UI.ChatInputBoxControl.CHATBOX_WIDTH) / 2;
                int inputY = layout.BottomY - Client.Main.Controls.UI.ChatInputBoxControl.CHATBOX_HEIGHT;
                if (_chatInput.X != inputX) _chatInput.X = inputX;
                if (_chatInput.Y != inputY) _chatInput.Y = inputY;
            }

            int logBottomY = inputVisible
                ? layout.BottomY - Client.Main.Controls.UI.ChatInputBoxControl.CHATBOX_HEIGHT - 4
                : layout.BottomY;
            int logTargetHeight = inputVisible
                ? Math.Max(Client.Main.Controls.UI.ChatLogWindow.MOBILE_HEADER_HEIGHT + 16, layout.Height - Client.Main.Controls.UI.ChatInputBoxControl.CHATBOX_HEIGHT - 4)
                : layout.Height;

            if (_chatLog.X != layout.X) _chatLog.X = layout.X;
            _chatLog.SetWidth(layout.Width);
            _chatLog.SetMobileTargetHeight(logTargetHeight);
            _chatLog.SetBottomAnchor(logBottomY);
            if (!_chatLog.IsFrameVisible) _chatLog.ShowFrame(true);
        }

        private void UpdateMobileMapHeaderText()
        {
            if (_mobileMapHeader == null || World == null)
                return;

            string mapName = World.Name;
            if (string.IsNullOrWhiteSpace(mapName))
                mapName = MapDatabase.GetMapName(World.MapId);
            if (string.IsNullOrWhiteSpace(mapName))
                mapName = World.GetType().Name.Replace("World", string.Empty);

            int tx = _hero != null ? Math.Clamp((int)_hero.Location.X, 0, Constants.TERRAIN_SIZE - 1) : 0;
            int ty = _hero != null ? Math.Clamp((int)_hero.Location.Y, 0, Constants.TERRAIN_SIZE - 1) : 0;
            _mobileMapHeader.SetLocationInfo(mapName, tx, ty);
        }

        private void UpdateJoystickMovement(GameTime gameTime)
        {
            if (_mobileVirtualJoystick == null || !_mobileVirtualJoystick.Visible)
            {
                _hero?.EndJoystickMovement();
                return;
            }

            if (_mobileVirtualJoystick.IsConsumingInput)
                SetMouseInputConsumed();

            Vector2 stick = _mobileVirtualJoystick.Direction;
            float stickLenSq = stick.LengthSquared();
            if (!_mobileVirtualJoystick.IsActive || stickLenSq <= 0.0001f || _hero == null || !_hero.IsAlive() || World == null)
            {
                _hero?.EndJoystickMovement();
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

            float invLen = 1f / MathF.Sqrt(stickLenSq);
            Vector2 inputDir = stick * invLen;
            Vector2 worldDir = camForward * (-inputDir.Y) + camRight * inputDir.X;
            if (worldDir.LengthSquared() <= 1e-6f)
            {
                _hero.EndJoystickMovement();
                return;
            }

            _hero.MoveWithDirection(worldDir, _mobileVirtualJoystick.RawMagnitude, gameTime, World);
        }

        private void OnOfflineWorldSystemMessageMobile(string message)
        {
            MuGame.ScheduleOnMainThread(() => ShowMobileSystemMessage(message));
        }

        private void ShowMobileSystemMessage(string message)
        {
            if (!string.IsNullOrWhiteSpace(message))
                _chatLog?.AddMessage("Hệ thống", message, MessageType.System);
        }

        private void UpdateMobileHud(GameTime gameTime)
        {
            if (!_useMobileHud)
                return;

            _mobileVirtualJoystick?.ProcessTouchInput();
            UpdateJoystickMovement(gameTime);
            UpdateMobileMapHeaderText();
            PositionMobileChatLog();

            _mobileSkillRefreshElapsed += gameTime.ElapsedGameTime.TotalSeconds;
            if (_mobileSkillRefreshElapsed >= 0.1)
            {
                _mobileSkillRefreshElapsed = 0;
                RefreshMobileSkillSlotLabels();
            }

            if (_mobileTopMenu != null)
            {
                _mobileTopMenu.BatterySaverActive = MuGame.Instance?.IsBatterySaverEnabled ?? false;
                _mobileTopMenu.HelperActive = _mobileHelperEnabled;
                _mobileTopMenu.InventoryActive = _mobileInventoryPanel?.Visible == true;
                _mobileTopMenu.SettingsActive = _mobileGameplaySettingsModal?.Visible == true;
            }

            if (GameSettingsStore.Current.BatterySaverWakeOnDeath &&
                MuGame.Instance?.IsBatterySaverEnabled == true &&
                _hero != null && _hero.IsDead)
            {
                MuGame.Instance.SetBatterySaver(false);
                if (_mobileTopMenu != null)
                    _mobileTopMenu.BatterySaverActive = false;
                ShowMobileSystemMessage("Nhân vật tử vong — đã tắt tiết kiệm pin.");
            }
        }

        private void DisposeMobileHud()
        {
            if (_mobileSubscribedCharState != null)
            {
                _mobileSubscribedCharState.EquipmentChanged -= OnMobileEquipmentChanged;
                _mobileSubscribedCharState = null;
            }
            if (_skillSelectionPanel != null)
                _skillSelectionPanel.SkillSelected -= OnMobileSkillSelectedFromPanel;
            if (MuGame.OfflineWorldService != null)
            {
                MuGame.OfflineWorldService.HelperEnabledProvider = null;
                MuGame.OfflineWorldService.HelperConfigProvider = null;
                MuGame.OfflineWorldService.SystemMessageEmitted -= OnOfflineWorldSystemMessageMobile;
            }
        }
    }
}
