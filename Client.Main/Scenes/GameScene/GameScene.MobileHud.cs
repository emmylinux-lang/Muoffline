using System;
using System.Collections.Generic;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Mobile;
using Client.Main.Core.Client;
using Client.Main.Models;
using Client.Main.Objects;
using Microsoft.Xna.Framework;

namespace Client.Main.Scenes
{
    /// <summary>
    /// Isolated Mobile/iOS HUD shell preserving the exact Muoffline screenshot layout
    /// (top-left PlayerStatusHud, top-right MobileTopMenu + MapWarp, left potion slots + VirtualJoystick,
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
        private MonsterObject _mobileLockedTarget;
        private MobileHelperConfig _mobileHelperConfig = new();
        private Client.Main.Controls.UI.Mobile.VirtualJoystickControl _mobileVirtualJoystick;
        private PlayerStatusHudControl _mobilePlayerStatusHud;
        private MobileTopMenuControl _mobileTopMenu;
        private MobileMapWarpDropdown _mobileMapWarpDropdown;
        private MobileHudControl _mobileHud;
        private ExperienceBarControl _mobileExpBar;
        private MobileInventoryPanel _mobileInventoryPanel;
        private MobileCharacterWindow _mobileCharacterWindow;
        private MobileHelperSettingsModal _mobileHelperSettingsModal;
        private MobileGameplaySettingsModal _mobileGameplaySettingsModal;

        private bool IsMobileHudActive => _useMobileHud;

        private bool IsMobileModalOpen()
            => _mobileCharacterWindow?.Visible == true
               || _mobileInventoryPanel?.Visible == true
               || _mobileHelperSettingsModal?.Visible == true
               || _mobileGameplaySettingsModal?.Visible == true
               || _mobileMapWarpDropdown?.Visible == true;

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
            _mobileMapWarpDropdown = new MobileMapWarpDropdown();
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
                    _mobileHelperConfig.HuntRange = Math.Clamp(range, MobileHelperConfig.MinRange, MobileHelperConfig.MaxRange);
                    MobileHelperConfigStore.Save(charState?.Name, _mobileHelperConfig, _logger);
                }
            };

            _mobilePlayerStatusHud.AvatarPressed += () => _mobileCharacterWindow?.Toggle();
            _mobileTopMenu.InventoryPressed += () => _mobileInventoryPanel?.Toggle();
            _mobileTopMenu.SettingsPressed += () => _mobileGameplaySettingsModal?.Toggle();
            _mobileTopMenu.HelperPressed += () =>
            {
                _mobileHelperEnabled = !_mobileHelperEnabled;
                ShowMobileSystemMessage(_mobileHelperEnabled ? "MU Helper: ĐÃ BẬT." : "MU Helper: ĐÃ TẮT.");
            };
            _mobileTopMenu.HelperSettingsPressed += () => _mobileHelperSettingsModal?.Toggle(_mobileHelperConfig);
            _mobileTopMenu.MailPressed += () => ShowMobileSystemMessage("Hộp thư chỉ hoạt động ở chế độ Online.");
            _mobileTopMenu.GuildPressed += () => ShowMobileSystemMessage("Guild chỉ hoạt động ở chế độ Online.");
            _mobileTopMenu.CalendarPressed += () => ShowMobileSystemMessage("Sự kiện chỉ hoạt động ở chế độ Online.");
            _mobileTopMenu.ShopPressed += () => ShowMobileSystemMessage("Cửa hàng CashShop chỉ hoạt động ở chế độ Online.");
            _mobileTopMenu.ChestPressed += () => _inventoryControl?.TryToggleEquipItem(0, 12, out _);
            _mobileTopMenu.TopToggleChanged += on =>
            {
                _mobileHudShown = on;
                ApplyMobileHudVisibility();
            };

            _mobileHelperSettingsModal.SaveRequested += cfg =>
            {
                _mobileHelperConfig = cfg.Clone();
                MobileHelperConfigStore.Save(charState?.Name, _mobileHelperConfig, _logger);
                ShowMobileSystemMessage("Đã lưu cấu hình MU Helper.");
            };

            _mobileMapWarpDropdown.MapSelected += info =>
            {
                var st = MuGame.Network?.GetCharacterState();
                if (MuGame.AppSettings?.OfflineMode == true && st != null)
                {
                    if (st.InventoryZen < (uint)info.RequiredZen)
                    {
                        ShowMobileSystemMessage($"Không đủ Zen để dịch chuyển tới {info.DisplayName}.");
                        return;
                    }
                    ushort? targetMapId = null;
                    foreach (var kvp in Core.Utilities.MapDatabase.GetAllMaps())
                    {
                        if (string.Equals(kvp.Value, info.DisplayName, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(kvp.Value, info.ServerMapName, StringComparison.OrdinalIgnoreCase))
                        {
                            targetMapId = kvp.Key;
                            break;
                        }
                    }
                    if (!targetMapId.HasValue)
                    {
                        ShowMobileSystemMessage($"Chưa hỗ trợ bản đồ {info.DisplayName} ở chế độ Offline.");
                        return;
                    }
                    st.UpdateInventoryZen(st.InventoryZen - (uint)info.RequiredZen);
                    st.MapId = targetMapId.Value;
                    MuGame.OfflineSaveService?.RequestAutoSave(st);
                    ShowMobileSystemMessage($"Đã chọn bản đồ: {info.DisplayName}.");
                }
            };
            _mobileMapWarpDropdown.MapBlocked += msg => ShowMobileSystemMessage(msg);

            _mobileHud.AtkPressed += OnMobileAttackAction;
            _mobileHud.SwordPressed += OnMobileAttackAction;
            _mobileHud.TargetLockPressed += OnMobileTargetLockToggle;
            _mobileHud.PageTogglePressed += () =>
            {
                _mobileSkillPage = _mobileSkillPage == 0 ? 1 : 0;
                RefreshMobileSkillSlotLabels();
            };
            _mobileHud.SkillSlotPressed += OnMobileSkillSlotAction;
            _mobileHud.ChatPressed += () =>
            {
                if (_chatInput != null)
                {
                    if (!_chatInput.TryOpenMobileChatOverlay())
                        _chatInput.Visible = !_chatInput.Visible;
                }
            };
            _mobileHud.LeftQuickSlotPressed += slotIdx =>
            {
                if (_inventoryControl != null)
                {
                    byte invSlot = (byte)(InventorySlotOffsetFallback + slotIdx);
                    _inventoryControl.ConsumeInventorySlot(invSlot, null);
                }
            };

            Controls.Add(_mobileVirtualJoystick);
            Controls.Add(_mobilePlayerStatusHud);
            Controls.Add(_mobileExpBar);
            Controls.Add(_mobileHud);
            Controls.Add(_mobileTopMenu);
            Controls.Add(_mobileMapWarpDropdown);
            Controls.Add(_mobileInventoryPanel);
            Controls.Add(_mobileCharacterWindow);
            Controls.Add(_mobileHelperSettingsModal);
            Controls.Add(_mobileGameplaySettingsModal);

            _mobileVirtualJoystick.BringToFront();
            _mobilePlayerStatusHud.BringToFront();
            _mobileExpBar.BringToFront();
            _mobileHud.BringToFront();
            _mobileTopMenu.BringToFront();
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
            ApplyMobileHudVisibility();
        }

        private const int InventorySlotOffsetFallback = 12;

        private void RefreshMobileSkillSlotLabels()
        {
            if (_mobileHud == null)
                return;

            for (int i = 0; i < 4; i++)
                _mobileHud.SetSkillSlotLabel(i, string.Empty);

            var st = MuGame.Network?.GetCharacterState();
            var skills = st?.GetSkills();
            if (skills == null)
                return;

            int offset = _mobileSkillPage * 4;
            int idx = 0;
            foreach (var skill in skills)
            {
                if (idx >= offset && idx < offset + 4)
                    _mobileHud.SetSkillSlotLabel(idx - offset, $"S{skill.SkillId}");
                if (++idx >= offset + 4)
                    break;
            }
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
            var st = MuGame.Network?.GetCharacterState();
            var skills = st?.GetSkills();
            if (skills == null)
                return;

            int targetIdx = _mobileSkillPage * 4 + slotIndex;
            if (targetIdx < 0)
                return;

            SkillEntryState selected = null;
            int idx = 0;
            foreach (var skill in skills)
            {
                if (idx++ == targetIdx)
                {
                    selected = skill;
                    break;
                }
            }
            if (selected == null)
                return;

            var target = _mobileTargetLocked && _mobileLockedTarget != null && !_mobileLockedTarget.IsDead
                ? _mobileLockedTarget
                : FindNearestMobileMonster();
            if (target != null)
                _skillController?.CastSkillFromHotbar(selected, target);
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

            if (_mobileVirtualJoystick != null)
            {
                _mobileVirtualJoystick.Visible = _mobileHudShown;
                _mobileVirtualJoystick.Interactive = _mobileHudShown;
                if (!_mobileHudShown) _mobileVirtualJoystick.Reset();
            }
            if (_mobilePlayerStatusHud != null) { _mobilePlayerStatusHud.Visible = _mobileHudShown; _mobilePlayerStatusHud.Interactive = _mobileHudShown; }
            if (_mobileTopMenu != null) { _mobileTopMenu.Visible = true; _mobileTopMenu.Interactive = true; }
            if (_mobileHud != null) { _mobileHud.Visible = _mobileHudShown; _mobileHud.Interactive = _mobileHudShown; }
            if (_mobileExpBar != null) { _mobileExpBar.Visible = _mobileHudShown; _mobileExpBar.Interactive = _mobileHudShown; }
            PositionMobileChatLog();
            return true;
        }

        private void PositionMobileChatLog()
        {
            if (_chatLog == null)
                return;

            var vs = Client.Main.Controllers.UiScaler.VirtualSize;
            int cw = Math.Max(1, _chatLog.ViewSize.X);
            int ch = Math.Max(1, _chatLog.ViewSize.Y);
            int targetX = Math.Max(0, (vs.X - cw) / 2);
            int targetY = Math.Max(0, vs.Y - ch - 42);
            if (_chatLog.X != targetX) _chatLog.X = targetX;
            if (_chatLog.Y != targetY) _chatLog.Y = targetY;
            if (!_chatLog.IsFrameVisible) _chatLog.ShowFrame(true);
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

        private void UpdateMobileHud()
        {
            if (!_useMobileHud)
                return;

            _mobileVirtualJoystick?.ProcessTouchInput();
            PositionMobileChatLog();
        }

        private void DisposeMobileHud()
        {
            if (MuGame.OfflineWorldService != null)
            {
                MuGame.OfflineWorldService.HelperEnabledProvider = null;
                MuGame.OfflineWorldService.HelperConfigProvider = null;
                MuGame.OfflineWorldService.SystemMessageEmitted -= OnOfflineWorldSystemMessageMobile;
            }
        }
    }
}
