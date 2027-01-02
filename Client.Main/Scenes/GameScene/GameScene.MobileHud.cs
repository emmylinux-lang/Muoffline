using System;
using Client.Main.Configuration;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Mobile;
using Client.Main.Core.Client;
using Client.Main.Models;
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
        private MobileHelperConfig _mobileHelperConfig = new();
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

        private void InitializeMobileHud()
        {
            _useMobileHud = OperatingSystem.IsIOS() || OperatingSystem.IsAndroid();
            if (!_useMobileHud)
                return;

            var charState = MuGame.Network?.GetCharacterState();
            _mobileHelperConfig = MobileHelperConfigStore.Load(charState?.Name, _logger);

            _mobilePlayerStatusHud = new PlayerStatusHudControl(charState);
            _mobileTopMenu = new MobileTopMenuControl();
            _mobileMapWarpDropdown = new MobileMapWarpDropdown();
            _mobileHud = new MobileHudControl();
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

            _mobileHud.ChatPressed += () =>
            {
                if (_chatInput != null)
                    _chatInput.Visible = !_chatInput.Visible;
            };
            _mobileHud.LeftQuickSlotPressed += slotIdx =>
            {
                if (_inventoryControl != null)
                {
                    byte invSlot = (byte)(InventorySlotOffsetFallback + slotIdx);
                    _inventoryControl.ConsumeInventorySlot(invSlot, null);
                }
            };

            Controls.Add(_mobilePlayerStatusHud);
            Controls.Add(_mobileExpBar);
            Controls.Add(_mobileHud);
            Controls.Add(_mobileTopMenu);
            Controls.Add(_mobileMapWarpDropdown);
            Controls.Add(_mobileInventoryPanel);
            Controls.Add(_mobileCharacterWindow);
            Controls.Add(_mobileHelperSettingsModal);
            Controls.Add(_mobileGameplaySettingsModal);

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

            ApplyMobileHudVisibility();
        }

        private const int InventorySlotOffsetFallback = 12;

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
            if (_fpsLabel != null) _fpsLabel.Visible = false;
            if (_pingLabel != null) _pingLabel.Visible = false;

            if (_mobilePlayerStatusHud != null) { _mobilePlayerStatusHud.Visible = true; _mobilePlayerStatusHud.Interactive = true; }
            if (_mobileTopMenu != null) { _mobileTopMenu.Visible = true; _mobileTopMenu.Interactive = true; }
            if (_mobileHud != null) { _mobileHud.Visible = true; _mobileHud.Interactive = true; }
            if (_mobileExpBar != null) { _mobileExpBar.Visible = true; _mobileExpBar.Interactive = true; }
            return true;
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
