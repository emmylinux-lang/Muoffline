#nullable enable
using System;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Unified action contract for all mobile HUD buttons so UI controls never branch
    /// directly on OfflineMode. Switch between offline and online once at scene setup.
    /// </summary>
    public interface IMobileHudActionService
    {
        bool IsOnline { get; }
        int HelperUnlockLevel { get; }
        string GetServerLabel();

        void OpenCharacter();
        void ToggleBatterySaver();
        void OpenVault();
        void OpenCalendar();
        void ToggleHelper();
        void OpenHelperSettings();
        void OpenMail();
        void OpenGuild();
        void OpenShop();
        void OpenSettings();
        void OpenInventory();
        void OpenMapWarp();
        void Attack();
        void SwordAction();
        void ToggleTargetLock();
        void UseSkillSlot(int slotIndex);
        void UseQuickSlot(int slotIndex);
        void ToggleChat();
    }

    /// <summary>
    /// Delegates HUD actions to a single configured handler set for offline play.
    /// Server-only actions (mail, guild, calendar) stay visible and notify safely without faking data.
    /// </summary>
    public sealed class OfflineMobileHudActionService : IMobileHudActionService
    {
        private readonly MobileHudActionHandlers _handlers;

        public OfflineMobileHudActionService(MobileHudActionHandlers handlers)
        {
            _handlers = handlers ?? throw new ArgumentNullException(nameof(handlers));
        }

        public bool IsOnline => false;
        public int HelperUnlockLevel => _handlers.HelperUnlockLevel;
        public string GetServerLabel() => "Offline";

        public void OpenCharacter() => _handlers.OpenCharacter?.Invoke();
        public void ToggleBatterySaver() => _handlers.ToggleBatterySaver?.Invoke();
        public void OpenVault() => _handlers.OpenVault?.Invoke();
        public void OpenCalendar() => _handlers.ShowNotice?.Invoke("Lịch sự kiện chưa khả dụng ở chế độ Offline.");
        public void ToggleHelper() => _handlers.ToggleHelper?.Invoke();
        public void OpenHelperSettings() => _handlers.OpenHelperSettings?.Invoke();
        public void OpenMail() => _handlers.ShowNotice?.Invoke("Thư chưa khả dụng ở chế độ Offline.");
        public void OpenGuild() => _handlers.ShowNotice?.Invoke("Guild chưa khả dụng ở chế độ Offline.");
        public void OpenShop() => _handlers.OpenShop?.Invoke();
        public void OpenSettings() => _handlers.OpenSettings?.Invoke();
        public void OpenInventory() => _handlers.OpenInventory?.Invoke();
        public void OpenMapWarp() => _handlers.OpenMapWarp?.Invoke();
        public void Attack() => _handlers.Attack?.Invoke();
        public void SwordAction() => _handlers.SwordAction?.Invoke();
        public void ToggleTargetLock() => _handlers.ToggleTargetLock?.Invoke();
        public void UseSkillSlot(int slotIndex) => _handlers.UseSkillSlot?.Invoke(slotIndex);
        public void UseQuickSlot(int slotIndex) => _handlers.UseQuickSlot?.Invoke(slotIndex);
        public void ToggleChat() => _handlers.ToggleChat?.Invoke();
    }

    /// <summary>
    /// Delegates HUD actions to live online GameScene/NetworkManager handlers.
    /// Server-backed features without a dedicated UI/API yet report clearly instead of faking data.
    /// </summary>
    public sealed class OnlineMobileHudActionService : IMobileHudActionService
    {
        private readonly MobileHudActionHandlers _handlers;
        private readonly Func<ushort?> _selectedServerIdProvider;

        public OnlineMobileHudActionService(
            MobileHudActionHandlers handlers,
            Func<ushort?> selectedServerIdProvider)
        {
            _handlers = handlers ?? throw new ArgumentNullException(nameof(handlers));
            _selectedServerIdProvider = selectedServerIdProvider ?? (() => null);
        }

        public bool IsOnline => true;
        public int HelperUnlockLevel => _handlers.HelperUnlockLevel;

        public string GetServerLabel()
        {
            ushort? serverId = _selectedServerIdProvider();
            return serverId.HasValue ? $"S{serverId.Value}" : "S?";
        }

        public void OpenCharacter() => _handlers.OpenCharacter?.Invoke();
        public void ToggleBatterySaver() => _handlers.ToggleBatterySaver?.Invoke();
        public void OpenVault() => _handlers.OpenVault?.Invoke();
        public void OpenCalendar() => _handlers.ShowNotice?.Invoke("Chưa hỗ trợ UI Lịch sự kiện (cần API/UI).");
        public void ToggleHelper() => _handlers.ToggleHelper?.Invoke();
        public void OpenHelperSettings() => _handlers.OpenHelperSettings?.Invoke();
        public void OpenMail() => _handlers.ShowNotice?.Invoke("Chưa hỗ trợ UI Thư/Friend Mail (cần API/UI).");
        public void OpenGuild() => _handlers.ShowNotice?.Invoke("Chưa hỗ trợ UI Guild (cần API/UI).");
        public void OpenShop() => _handlers.OpenShop?.Invoke();
        public void OpenSettings() => _handlers.OpenSettings?.Invoke();
        public void OpenInventory() => _handlers.OpenInventory?.Invoke();
        public void OpenMapWarp() => _handlers.OpenMapWarp?.Invoke();
        public void Attack() => _handlers.Attack?.Invoke();
        public void SwordAction() => _handlers.SwordAction?.Invoke();
        public void ToggleTargetLock() => _handlers.ToggleTargetLock?.Invoke();
        public void UseSkillSlot(int slotIndex) => _handlers.UseSkillSlot?.Invoke(slotIndex);
        public void UseQuickSlot(int slotIndex) => _handlers.UseQuickSlot?.Invoke(slotIndex);
        public void ToggleChat() => _handlers.ToggleChat?.Invoke();
    }

    /// <summary>
    /// Shared callback table populated once by GameScene and consumed by offline/online action services.
    /// </summary>
    public sealed class MobileHudActionHandlers
    {
        public int HelperUnlockLevel { get; set; } = 20;
        public Action? OpenCharacter { get; set; }
        public Action? ToggleBatterySaver { get; set; }
        public Action? OpenVault { get; set; }
        public Action? ToggleHelper { get; set; }
        public Action? OpenHelperSettings { get; set; }
        public Action? OpenShop { get; set; }
        public Action? OpenSettings { get; set; }
        public Action? OpenInventory { get; set; }
        public Action? OpenMapWarp { get; set; }
        public Action? Attack { get; set; }
        public Action? SwordAction { get; set; }
        public Action? ToggleTargetLock { get; set; }
        public Action<int>? UseSkillSlot { get; set; }
        public Action<int>? UseQuickSlot { get; set; }
        public Action? ToggleChat { get; set; }
        public Action<string>? ShowNotice { get; set; }
    }
}
