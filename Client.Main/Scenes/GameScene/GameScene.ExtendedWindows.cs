using Client.Main.Controls.UI.Game;
using Client.Main.Controls.UI.Game.CashShop;
using Client.Main.Controls.UI.Game.Character;
using Client.Main.Controls.UI.Game.Friends;
using Client.Main.Controls.UI.Game.Gens;
using Client.Main.Controls.UI.Game.Guild;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Game.Map;
using Client.Main.Controls.UI.Game.Quest;

namespace Client.Main.Scenes
{
    public partial class GameScene
    {
        public CharacterInfoWindowControl CharacterWindow => _characterInfoWindow;
        internal GameSceneSkillController SkillController => _skillController;

        public GuildCreateWindow GuildCreate { get; private set; }
        public GuildInfoWindow GuildInfo { get; private set; }
        public FriendListWindow FriendList { get; private set; }
        public LetterComposeWindow LetterCompose { get; private set; }
        public LetterReadWindow LetterRead { get; private set; }
        public QuestJournalWindow QuestJournal { get; private set; }
        public OwnPlayerShopControl OwnPlayerShop { get; private set; }
        public MiniGameScoreWindow MiniGameScore { get; private set; }
        public ModernBottomHud ModernHud { get; private set; }
        public MapListControl MapWindow => _mapListControl;
        public MoveCommandWindow MoveCommandWindow => _moveCommandWindow;
        public PlayerShopControl PlayerShop { get; private set; }
        public CashShopWindow CashShopWindow { get; private set; }
        public GensWindow GensInfo { get; private set; }
        internal bool IsWorldTransitionInProgress => false;
        internal bool WorldLoadFailed => false;

        public void TogglePartyPanel()
        {
            if (_partyPanel != null)
                _partyPanel.Visible = !_partyPanel.Visible;
        }

        public void OpenPotionAssignment() { }
        public void OpenSkillAssignment() { }
        public void OpenMastery() { }
        public void OpenPersonalShop()
        {
            if (OwnPlayerShop != null)
                OwnPlayerShop.Visible = !OwnPlayerShop.Visible;
        }
        public void OpenWarp()
        {
            if (_moveCommandWindow != null)
                _moveCommandWindow.ToggleVisibility();
        }
        public void OpenHelper() { }
        public void PickupNearestItem() { }

        public void OpenChat()
        {
            if (_chatInput != null)
            {
                _chatInput.Visible = true;
                FocusControl = _chatInput;
            }
        }
    }
}
