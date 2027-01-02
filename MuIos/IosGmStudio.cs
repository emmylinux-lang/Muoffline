using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Client.Main;
using Client.Main.Core;
using Client.Main.Core.Admin;
using Client.Main.Core.Utilities;
using CoreGraphics;
using Foundation;
using MUnique.OpenMU.Network.Packets;
using UIKit;

namespace MuIos
{
    /// <summary>
    /// Native UIKit GM Studio presented over MonoGame on iOS.
    /// Reuses Client.Main.Core.Admin so Offline works immediately and Online OpenMU API plugs into the same UI.
    /// </summary>
    [Preserve(AllMembers = true)]
    internal static class IosGmStudio
    {
        private static GmStudioViewController _activeController;

        public static void Show()
        {
            UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    if (_activeController != null)
                        return;

                    UIWindow window = IosTextInput.FindActiveWindow();
                    UIViewController root = window?.RootViewController;
                    while (root?.PresentedViewController != null)
                        root = root.PresentedViewController;

                    if (root == null)
                    {
                        IosStartupDiagnostics.Log("[GmStudio] ABORT: No active RootViewController.");
                        return;
                    }

                    var vc = new GmStudioViewController(() => _activeController = null);
                    vc.ModalPresentationStyle = UIModalPresentationStyle.FullScreen;
                    _activeController = vc;
                    root.PresentViewController(vc, true, null);
                }
                catch (Exception ex)
                {
                    _activeController = null;
                    IosStartupDiagnostics.LogException("[GmStudio] Show", ex);
                }
            });
        }

        [Preserve(AllMembers = true)]
        private sealed class GmStudioViewController : UIViewController
        {
            // 5-depth dark MU theme + warm gold accent #D4AF55
            private static readonly UIColor BgRoot = UIColor.FromRGB(13, 13, 16);
            private static readonly UIColor BgHeader = UIColor.FromRGB(20, 20, 25);
            private static readonly UIColor BgCard = UIColor.FromRGB(28, 28, 35);
            private static readonly UIColor BgInput = UIColor.FromRGB(37, 37, 46);
            private static readonly UIColor BgElevated = UIColor.FromRGB(47, 47, 59);
            private static readonly UIColor AccentGold = UIColor.FromRGB(212, 175, 85);
            private static readonly UIColor TextPrimary = UIColor.FromRGB(243, 239, 230);
            private static readonly UIColor TextMuted = UIColor.FromRGB(158, 164, 178);
            private static readonly UIColor ColorSuccess = UIColor.FromRGB(91, 212, 138);
            private static readonly UIColor ColorDanger = UIColor.FromRGB(232, 91, 85);
            private static readonly UIColor BorderSubtle = UIColor.FromRGBA(212, 175, 85, 80);

            private readonly Action _onDismissed;
            private readonly AdminManager _manager = AdminManager.Instance;

            private UILabel _serverBadgeLabel;
            private UILabel _statusLabel;
            private UISegmentedControl _tabBar;
            private UIScrollView _scrollView;
            private UIStackView _contentStack;

            private int _activeTab;
            private string _selectedAccountId = "offline_admin";
            private string _selectedCharacterId = string.Empty;
            private StorageKind _selectedStorage = StorageKind.Inventory;

            private AdminAccountDetail _account;
            private List<AdminCharacterSummary> _characters = new();
            private AdminCharacterDetail _character;

            // Item Builder draft state
            private byte? _itemGroupFilter;
            private string _itemSearchQuery = string.Empty;
            private AdminItemSpec _draftItem = new() { Group = 0, Number = 22, Level = 15, Durability = 95, HasLuck = true, HasSkill = true, OptionLevel = 7, ExcellentFlags = 0x3F };
            private StorageKind _draftTargetStorage = StorageKind.Inventory;
            private byte? _editingSlot;
            private byte _preferredEquipSlot;

            private string _skillSearchQuery = string.Empty;

            public GmStudioViewController(Action onDismissed)
            {
                _onDismissed = onDismissed;
            }

            public override bool PrefersStatusBarHidden() => true;

            public override UIInterfaceOrientationMask GetSupportedInterfaceOrientations()
                => UIInterfaceOrientationMask.Landscape;

            public override void ViewDidLoad()
            {
                base.ViewDidLoad();
                View.BackgroundColor = BgRoot;

                BuildChrome();
                _ = RefreshAllAsync(rebuildUi: true);
            }

            public override void ViewDidDisappear(bool animated)
            {
                base.ViewDidDisappear(animated);
                if (IsBeingDismissed)
                    _onDismissed?.Invoke();
            }

            private void BuildChrome()
            {
                var safe = View.SafeAreaLayoutGuide;

                var header = new UIView
                {
                    BackgroundColor = BgHeader,
                    TranslatesAutoresizingMaskIntoConstraints = false
                };
                View.AddSubview(header);

                var titleLabel = new UILabel
                {
                    Text = "GM STUDIO",
                    TextColor = AccentGold,
                    Font = UIFont.SystemFontOfSize(17, UIFontWeight.Bold),
                    TranslatesAutoresizingMaskIntoConstraints = false
                };
                header.AddSubview(titleLabel);

                _serverBadgeLabel = new UILabel
                {
                    Text = "Offline",
                    TextColor = ColorSuccess,
                    Font = UIFont.SystemFontOfSize(12, UIFontWeight.Semibold),
                    TranslatesAutoresizingMaskIntoConstraints = false
                };
                header.AddSubview(_serverBadgeLabel);

                _statusLabel = new UILabel
                {
                    Text = "Sẵn sàng",
                    TextColor = TextMuted,
                    Font = UIFont.SystemFontOfSize(12, UIFontWeight.Regular),
                    TextAlignment = UITextAlignment.Right,
                    LineBreakMode = UILineBreakMode.TailTruncation,
                    TranslatesAutoresizingMaskIntoConstraints = false
                };
                header.AddSubview(_statusLabel);

                var closeBtn = MakeButton("Đóng", ColorDanger, TextPrimary, 13, () => DismissViewController(true, null));
                closeBtn.ContentEdgeInsets = new UIEdgeInsets(6, 14, 6, 14);
                header.AddSubview(closeBtn);

                _tabBar = new UISegmentedControl(new object[] { "Tài khoản", "Nhân vật", "Túi / Rương", "Tạo đồ", "Skill / Log" })
                {
                    SelectedSegment = 0,
                    BackgroundColor = BgCard,
                    SelectedSegmentTintColor = AccentGold,
                    TranslatesAutoresizingMaskIntoConstraints = false
                };
                _tabBar.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = TextPrimary, Font = UIFont.SystemFontOfSize(12, UIFontWeight.Medium) }, UIControlState.Normal);
                _tabBar.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = BgRoot, Font = UIFont.SystemFontOfSize(12, UIFontWeight.Bold) }, UIControlState.Selected);
                _tabBar.ValueChanged += (_, _) =>
                {
                    _activeTab = (int)_tabBar.SelectedSegment;
                    RebuildActiveTab();
                };
                View.AddSubview(_tabBar);

                _scrollView = new UIScrollView
                {
                    TranslatesAutoresizingMaskIntoConstraints = false,
                    KeyboardDismissMode = UIScrollViewKeyboardDismissMode.OnDrag
                };
                View.AddSubview(_scrollView);

                _contentStack = new UIStackView
                {
                    Axis = UILayoutConstraintAxis.Vertical,
                    Spacing = 10,
                    Distribution = UIStackViewDistribution.Fill,
                    Alignment = UIStackViewAlignment.Fill,
                    TranslatesAutoresizingMaskIntoConstraints = false
                };
                _scrollView.AddSubview(_contentStack);

                NSLayoutConstraint.ActivateConstraints(new[]
                {
                    header.TopAnchor.ConstraintEqualTo(safe.TopAnchor),
                    header.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
                    header.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
                    header.HeightAnchor.ConstraintEqualTo(46),

                    titleLabel.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor, 14),
                    titleLabel.CenterYAnchor.ConstraintEqualTo(header.CenterYAnchor),

                    _serverBadgeLabel.LeadingAnchor.ConstraintEqualTo(titleLabel.TrailingAnchor, 10),
                    _serverBadgeLabel.CenterYAnchor.ConstraintEqualTo(header.CenterYAnchor),

                    closeBtn.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor, -12),
                    closeBtn.CenterYAnchor.ConstraintEqualTo(header.CenterYAnchor),

                    _statusLabel.LeadingAnchor.ConstraintGreaterThanOrEqualTo(_serverBadgeLabel.TrailingAnchor, 12),
                    _statusLabel.TrailingAnchor.ConstraintEqualTo(closeBtn.LeadingAnchor, -10),
                    _statusLabel.CenterYAnchor.ConstraintEqualTo(header.CenterYAnchor),

                    _tabBar.TopAnchor.ConstraintEqualTo(header.BottomAnchor, 8),
                    _tabBar.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor, 12),
                    _tabBar.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor, -12),
                    _tabBar.HeightAnchor.ConstraintEqualTo(34),

                    _scrollView.TopAnchor.ConstraintEqualTo(_tabBar.BottomAnchor, 8),
                    _scrollView.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor),
                    _scrollView.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor),
                    _scrollView.BottomAnchor.ConstraintEqualTo(safe.BottomAnchor),

                    _contentStack.TopAnchor.ConstraintEqualTo(_scrollView.ContentLayoutGuide.TopAnchor, 6),
                    _contentStack.BottomAnchor.ConstraintEqualTo(_scrollView.ContentLayoutGuide.BottomAnchor, -20),
                    _contentStack.LeadingAnchor.ConstraintEqualTo(_scrollView.FrameLayoutGuide.LeadingAnchor, 12),
                    _contentStack.TrailingAnchor.ConstraintEqualTo(_scrollView.FrameLayoutGuide.TrailingAnchor, -12),
                });
            }

            private void SetStatus(string text, bool isError = false)
            {
                BeginInvokeOnMainThread(() =>
                {
                    _statusLabel.Text = text ?? string.Empty;
                    _statusLabel.TextColor = isError ? ColorDanger : ColorSuccess;
                });
            }

            private async Task RefreshAllAsync(bool rebuildUi)
            {
                try
                {
                    var provider = _manager.ActiveProvider;
                    var accounts = await provider.GetAccountsAsync();
                    if (accounts.Count > 0 && !accounts.Any(a => a.AccountId == _selectedAccountId))
                        _selectedAccountId = accounts[0].AccountId;

                    _account = await provider.GetAccountAsync(_selectedAccountId);
                    _characters = (await provider.GetCharactersAsync(_selectedAccountId)).ToList();

                    if (_characters.Count > 0)
                    {
                        if (string.IsNullOrEmpty(_selectedCharacterId) || !_characters.Any(c => c.CharacterId == _selectedCharacterId))
                        {
                            var active = _characters.FirstOrDefault(c => c.IsActive) ?? _characters[0];
                            _selectedCharacterId = active.CharacterId;
                        }
                        _character = await provider.GetCharacterAsync(_selectedCharacterId);
                    }
                    else
                    {
                        _selectedCharacterId = string.Empty;
                        _character = null;
                    }

                    BeginInvokeOnMainThread(() =>
                    {
                        bool isOffline = provider.Profile.Kind == ServerConnectionKind.OfflineLocal;
                        _serverBadgeLabel.Text = isOffline ? $"● {provider.Profile.Name}" : $"◆ {provider.Profile.Name} (Online)";
                        _serverBadgeLabel.TextColor = isOffline ? ColorSuccess : AccentGold;
                        if (rebuildUi) RebuildActiveTab();
                    });
                }
                catch (Exception ex)
                {
                    SetStatus($"Lỗi tải: {ex.Message}", isError: true);
                }
            }

            private void ClearContent()
            {
                foreach (var view in _contentStack.ArrangedSubviews)
                {
                    _contentStack.RemoveArrangedSubview(view);
                    view.RemoveFromSuperview();
                }
            }

            private void RebuildActiveTab()
            {
                View.EndEditing(true);
                ClearContent();

                switch (_activeTab)
                {
                    case 0: BuildAccountTab(); break;
                    case 1: BuildCharacterTab(); break;
                    case 2: BuildStorageTab(); break;
                    case 3: BuildItemBuilderTab(); break;
                    case 4: BuildSkillsAndLogsTab(); break;
                }
            }

            // =========================================================
            // TAB 1: Tài khoản / Quyền Admin / WCoin / Backup
            // =========================================================
            private void BuildAccountTab()
            {
                var provider = _manager.ActiveProvider;
                var localizer = _manager.Localizer;

                // Server Switcher Card
                var srvCard = MakeCard("MÁY CHỦ ĐANG QUẢN LÝ");
                var profileLabel = MakeInfoLabel($"Server: {provider.Profile.Name}\nChế độ: {(provider.Profile.Kind == ServerConnectionKind.OfflineLocal ? "Offline (Chỉnh ăn ngay)" : "OpenMU Online API")}");
                srvCard.AddArrangedSubview(profileLabel);
                var srvButtons = MakeHRow(
                    MakeButton("Đổi Server", BgElevated, AccentGold, 13, ShowServerPicker),
                    MakeButton("Tạo Backup", BgElevated, ColorSuccess, 13, async () =>
                    {
                        var r = await provider.CreateBackupAsync("gm_manual");
                        SetStatus(r.Message, !r.Success);
                        await RefreshAllAsync(true);
                    }),
                    MakeButton("Khôi phục Backup", BgElevated, TextPrimary, 13, ShowBackupRestorePicker)
                );
                srvCard.AddArrangedSubview(srvButtons);
                _contentStack.AddArrangedSubview(srvCard);

                if (_account == null)
                {
                    _contentStack.AddArrangedSubview(MakeInfoLabel("Không tìm thấy dữ liệu tài khoản."));
                    return;
                }

                // Role & Ban Card
                var roleCard = MakeCard($"QUYỀN & TRẠNG THÁI ({_account.AccountName})");
                var roleSeg = new UISegmentedControl(new object[] { "Thường", "VIP", "GM", "Admin" })
                {
                    SelectedSegment = (int)_account.Role,
                    BackgroundColor = BgInput,
                    SelectedSegmentTintColor = AccentGold
                };
                roleSeg.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = TextPrimary, Font = UIFont.SystemFontOfSize(12) }, UIControlState.Normal);
                roleSeg.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = BgRoot, Font = UIFont.SystemFontOfSize(12, UIFontWeight.Bold) }, UIControlState.Selected);
                roleCard.AddArrangedSubview(roleSeg);

                var vipField = MakeTextField(_account.VipLevel.ToString(), "VIP Level", UIKeyboardType.NumberPad);
                var banSwitch = new UISwitch { On = _account.IsBanned, OnTintColor = ColorDanger };
                var banReason = MakeTextField(_account.BanReason, "Lý do khóa tài khoản (nếu có)");
                roleCard.AddArrangedSubview(MakeLabeledRow("Cấp VIP", vipField));
                roleCard.AddArrangedSubview(MakeLabeledRow("Khóa tài khoản (Ban)", banSwitch));
                roleCard.AddArrangedSubview(MakeLabeledRow("Lý do Ban", banReason));
                roleCard.AddArrangedSubview(MakeButton("Lưu Quyền & Trạng thái", AccentGold, BgRoot, 14, async () =>
                {
                    var req = new AdminRoleUpdateRequest
                    {
                        Role = (int)roleSeg.SelectedSegment,
                        VipLevel = ParseInt(vipField.Text, 0),
                        VipExpireUtc = _account.VipExpireUtc,
                        IsBanned = banSwitch.On,
                        BanReason = banReason.Text ?? string.Empty
                    };
                    var res = await provider.UpdateAccountRoleAsync(_account.AccountId, req);
                    SetStatus(res.Message, !res.Success);
                    await RefreshAllAsync(true);
                }));
                _contentStack.AddArrangedSubview(roleCard);

                // WCoin & Vault Zen Card
                var coinCard = MakeCard("TIỀN TỆ (WCOIN & ZEN RƯƠNG)");
                coinCard.AddArrangedSubview(MakeInfoLabel($"WCoinC: {_account.WCoinC:N0}   |   WCoinP: {_account.WCoinP:N0}   |   GoblinPoint: {_account.GoblinPoints:N0}\nZen rương (Vault): {_account.VaultZen:N0}"));

                var wCoinCDelta = MakeTextField("10000", "Số WCoinC cộng/trừ", UIKeyboardType.NumbersAndPunctuation);
                var wCoinPDelta = MakeTextField("0", "Số WCoinP cộng/trừ", UIKeyboardType.NumbersAndPunctuation);
                var gpDelta = MakeTextField("0", "Số GoblinPoint cộng/trừ", UIKeyboardType.NumbersAndPunctuation);
                coinCard.AddArrangedSubview(MakeLabeledRow("Δ WCoinC", wCoinCDelta));
                coinCard.AddArrangedSubview(MakeLabeledRow("Δ WCoinP", wCoinPDelta));
                coinCard.AddArrangedSubview(MakeLabeledRow("Δ GoblinPoint", gpDelta));
                coinCard.AddArrangedSubview(MakeHRow(
                    MakeButton("+100K WCoinC", BgElevated, AccentGold, 12, async () =>
                    {
                        var r = await provider.AdjustCurrenciesAsync(_account.AccountId, new AdminCurrencyAdjustRequest { DeltaWCoinC = 100_000 });
                        SetStatus(r.Message, !r.Success);
                        await RefreshAllAsync(true);
                    }),
                    MakeButton("+100K WCoinP", BgElevated, AccentGold, 12, async () =>
                    {
                        var r = await provider.AdjustCurrenciesAsync(_account.AccountId, new AdminCurrencyAdjustRequest { DeltaWCoinP = 100_000 });
                        SetStatus(r.Message, !r.Success);
                        await RefreshAllAsync(true);
                    }),
                    MakeButton("Áp dụng số nhập", AccentGold, BgRoot, 12, async () =>
                    {
                        var r = await provider.AdjustCurrenciesAsync(_account.AccountId, new AdminCurrencyAdjustRequest
                        {
                            DeltaWCoinC = ParseLong(wCoinCDelta.Text, 0),
                            DeltaWCoinP = ParseLong(wCoinPDelta.Text, 0),
                            DeltaGoblinPoints = ParseLong(gpDelta.Text, 0)
                        });
                        SetStatus(r.Message, !r.Success);
                        await RefreshAllAsync(true);
                    })
                ));

                var vaultZenField = MakeTextField(_account.VaultZen.ToString(), "Zen rương", UIKeyboardType.NumberPad);
                coinCard.AddArrangedSubview(MakeLabeledRow("Zen rương", vaultZenField));
                coinCard.AddArrangedSubview(MakeButton("Lưu Zen Rương", BgElevated, TextPrimary, 13, async () =>
                {
                    var r = await provider.SetVaultZenAsync(_account.AccountId, (uint)Math.Clamp(ParseLong(vaultZenField.Text, 0), 0, 2_000_000_000));
                    SetStatus(r.Message, !r.Success);
                    await RefreshAllAsync(true);
                }));
                _contentStack.AddArrangedSubview(coinCard);
            }

            // =========================================================
            // TAB 2: Nhân vật / Chỉ số / Zen / Teleport
            // =========================================================
            private void BuildCharacterTab()
            {
                var provider = _manager.ActiveProvider;
                var localizer = _manager.Localizer;

                var pickCard = MakeCard("CHỌN NHÂN VẬT");
                string charTitle = _character != null
                    ? $"{_character.Name}  •  Lv.{_character.Level} (Rs.{_character.Resets})  •  {localizer.GetClassDisplayName(_character.Class)}"
                    : "Chưa có nhân vật";
                pickCard.AddArrangedSubview(MakeInfoLabel(charTitle));
                pickCard.AddArrangedSubview(MakeHRow(
                    MakeButton("Đổi nhân vật", BgElevated, AccentGold, 13, ShowCharacterPicker),
                    MakeButton("Tạo mới", BgElevated, ColorSuccess, 13, ShowCreateCharacterDialog),
                    MakeButton("Xóa", BgElevated, ColorDanger, 13, ConfirmDeleteCharacter)
                ));
                _contentStack.AddArrangedSubview(pickCard);

                if (_character == null) return;

                var c = _character;
                var clsSelected = c.Class;

                var statCard = MakeCard("CHỈ SỐ & QUYỀN NHÂN VẬT");
                var classBtn = MakeButton(localizer.GetClassDisplayName(clsSelected), BgInput, AccentGold, 13, null);
                classBtn.TouchUpInside += (_, _) =>
                {
                    var sheet = UIAlertController.Create("Chọn Class", null, UIAlertControllerStyle.ActionSheet);
                    foreach (var cls in AdminCatalog.AllClasses)
                    {
                        var captured = cls;
                        sheet.AddAction(UIAlertAction.Create(localizer.GetClassDisplayName(captured), UIAlertActionStyle.Default, _ =>
                        {
                            clsSelected = captured;
                            classBtn.SetTitle(localizer.GetClassDisplayName(captured), UIControlState.Normal);
                        }));
                    }
                    sheet.AddAction(UIAlertAction.Create("Hủy", UIAlertActionStyle.Cancel, null));
                    PresentActionSheet(sheet, classBtn);
                };
                statCard.AddArrangedSubview(MakeLabeledRow("Class", classBtn));

                var lvField = MakeTextField(c.Level.ToString(), "1..400", UIKeyboardType.NumberPad);
                var mlvField = MakeTextField(c.MasterLevel.ToString(), "0..1000", UIKeyboardType.NumberPad);
                var rsField = MakeTextField(c.Resets.ToString(), "Reset", UIKeyboardType.NumberPad);
                var grsField = MakeTextField(c.GrandResets.ToString(), "GR", UIKeyboardType.NumberPad);
                var ptsField = MakeTextField(c.LevelUpPoints.ToString(), "Point", UIKeyboardType.NumberPad);
                var mptsField = MakeTextField(c.MasterLevelUpPoints.ToString(), "MPoint", UIKeyboardType.NumberPad);
                var strField = MakeTextField(c.Strength.ToString(), "STR", UIKeyboardType.NumberPad);
                var agiField = MakeTextField(c.Agility.ToString(), "AGI", UIKeyboardType.NumberPad);
                var vitField = MakeTextField(c.Vitality.ToString(), "VIT", UIKeyboardType.NumberPad);
                var eneField = MakeTextField(c.Energy.ToString(), "ENE", UIKeyboardType.NumberPad);
                var cmdField = MakeTextField(c.Leadership.ToString(), "CMD", UIKeyboardType.NumberPad);
                var zenField = MakeTextField(c.Zen.ToString(), "Zen", UIKeyboardType.NumberPad);
                var pkField = MakeTextField(c.PkLevel.ToString(), "0..6", UIKeyboardType.NumberPad);

                var ctlSeg = new UISegmentedControl(new object[] { "Thường (0)", "Khóa (1)", "GM (32)" })
                {
                    SelectedSegment = c.CtlCode == 32 ? 2 : (c.CtlCode == 1 ? 1 : 0),
                    BackgroundColor = BgInput,
                    SelectedSegmentTintColor = AccentGold
                };
                ctlSeg.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = TextPrimary, Font = UIFont.SystemFontOfSize(12) }, UIControlState.Normal);
                ctlSeg.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = BgRoot, Font = UIFont.SystemFontOfSize(12, UIFontWeight.Bold) }, UIControlState.Selected);

                var previewLabel = MakeInfoLabel(string.Empty);
                void UpdatePreview()
                {
                    ushort lv = (ushort)Math.Clamp(ParseInt(lvField.Text, c.Level), 1, 400);
                    ushort str = (ushort)Math.Clamp(ParseInt(strField.Text, c.Strength), 0, 65535);
                    ushort agi = (ushort)Math.Clamp(ParseInt(agiField.Text, c.Agility), 0, 65535);
                    ushort vit = (ushort)Math.Clamp(ParseInt(vitField.Text, c.Vitality), 0, 65535);
                    ushort ene = (ushort)Math.Clamp(ParseInt(eneField.Text, c.Energy), 0, 65535);
                    ushort cmd = (ushort)Math.Clamp(ParseInt(cmdField.Text, c.Leadership), 0, 65535);
                    var d = CharacterStatCalculator.CalculateAll(clsSelected, lv, str, agi, vit, ene, cmd);
                    previewLabel.Text = $"Preview → HP: {d.MaxHealth:N0} | MP: {d.MaxMana:N0} | AG: {d.MaxAbility:N0} | SD: {d.MaxShield:N0} | Def: {d.Defense:N0} | Spd: {d.AttackSpeed}";
                }
                UpdatePreview();

                statCard.AddArrangedSubview(MakeTwoColRow("Level", lvField, "Master Lv", mlvField));
                statCard.AddArrangedSubview(MakeTwoColRow("Reset", rsField, "Grand Rs", grsField));
                statCard.AddArrangedSubview(MakeTwoColRow("Point", ptsField, "Master Pt", mptsField));
                statCard.AddArrangedSubview(MakeTwoColRow("STR", strField, "AGI", agiField));
                statCard.AddArrangedSubview(MakeTwoColRow("VIT", vitField, "ENE", eneField));
                statCard.AddArrangedSubview(MakeTwoColRow("CMD (DL)", cmdField, "PK Level", pkField));
                statCard.AddArrangedSubview(MakeLabeledRow("Zen", zenField));
                statCard.AddArrangedSubview(MakeLabeledRow("CtlCode", ctlSeg));
                statCard.AddArrangedSubview(previewLabel);

                statCard.AddArrangedSubview(MakeHRow(
                    MakeButton("Max 65K Stat", BgElevated, AccentGold, 12, () =>
                    {
                        strField.Text = "65000";
                        agiField.Text = "65000";
                        vitField.Text = "65000";
                        eneField.Text = "65000";
                        cmdField.Text = CharacterStatCalculator.IsDarkLordFamily(clsSelected) ? "65000" : "0";
                        zenField.Text = "2000000000";
                        lvField.Text = "400";
                        UpdatePreview();
                    }),
                    MakeButton("Preview chỉ số", BgElevated, TextPrimary, 12, UpdatePreview),
                    MakeButton("LƯU & ÁP DỤNG", AccentGold, BgRoot, 13, async () =>
                    {
                        byte ctl = ctlSeg.SelectedSegment == 2 ? (byte)32 : (ctlSeg.SelectedSegment == 1 ? (byte)1 : (byte)0);
                        var patch = new CharacterStatsPatch
                        {
                            Class = clsSelected,
                            Level = (ushort)Math.Clamp(ParseInt(lvField.Text, c.Level), 1, 400),
                            MasterLevel = (ushort)Math.Clamp(ParseInt(mlvField.Text, c.MasterLevel), 0, 1000),
                            Resets = Math.Max(0, ParseInt(rsField.Text, c.Resets)),
                            GrandResets = Math.Max(0, ParseInt(grsField.Text, c.GrandResets)),
                            LevelUpPoints = (ushort)Math.Clamp(ParseInt(ptsField.Text, c.LevelUpPoints), 0, 65535),
                            MasterLevelUpPoints = (ushort)Math.Clamp(ParseInt(mptsField.Text, c.MasterLevelUpPoints), 0, 65535),
                            Strength = (ushort)Math.Clamp(ParseInt(strField.Text, c.Strength), 0, 65535),
                            Agility = (ushort)Math.Clamp(ParseInt(agiField.Text, c.Agility), 0, 65535),
                            Vitality = (ushort)Math.Clamp(ParseInt(vitField.Text, c.Vitality), 0, 65535),
                            Energy = (ushort)Math.Clamp(ParseInt(eneField.Text, c.Energy), 0, 65535),
                            Leadership = (ushort)Math.Clamp(ParseInt(cmdField.Text, c.Leadership), 0, 65535),
                            Zen = (uint)Math.Clamp(ParseLong(zenField.Text, c.Zen), 0, 2_000_000_000),
                            PkLevel = Math.Clamp(ParseInt(pkField.Text, c.PkLevel), 0, 6),
                            CtlCode = ctl,
                            RestoreVitals = true
                        };
                        var res = await provider.UpdateCharacterStatsAsync(c.CharacterId, patch);
                        SetStatus(res.Message, !res.Success);
                        await RefreshAllAsync(true);
                    })
                ));
                _contentStack.AddArrangedSubview(statCard);

                // Teleport Card
                var tpCard = MakeCard($"DỊCH CHUYỂN (Hiện tại: {MapDatabase.GetMapName(c.MapId)} @ {c.PositionX},{c.PositionY})");
                ushort selectedMapId = c.MapId;
                var xField = MakeTextField(c.PositionX.ToString(), "X", UIKeyboardType.NumberPad);
                var yField = MakeTextField(c.PositionY.ToString(), "Y", UIKeyboardType.NumberPad);
                var mapBtn = MakeButton($"{selectedMapId} - {MapDatabase.GetMapName(selectedMapId)}", BgInput, AccentGold, 13, null);
                mapBtn.TouchUpInside += (_, _) =>
                {
                    var maps = AdminCatalog.GetMaps(localizer);
                    var sheet = UIAlertController.Create("Chọn bản đồ", null, UIAlertControllerStyle.ActionSheet);
                    foreach (var m in maps.Take(25))
                    {
                        var captured = m;
                        sheet.AddAction(UIAlertAction.Create($"{captured.MapId} - {captured.Name}", UIAlertActionStyle.Default, _ =>
                        {
                            selectedMapId = captured.MapId;
                            xField.Text = captured.DefaultX.ToString();
                            yField.Text = captured.DefaultY.ToString();
                            mapBtn.SetTitle($"{captured.MapId} - {captured.Name}", UIControlState.Normal);
                        }));
                    }
                    sheet.AddAction(UIAlertAction.Create("Hủy", UIAlertActionStyle.Cancel, null));
                    PresentActionSheet(sheet, mapBtn);
                };
                tpCard.AddArrangedSubview(MakeLabeledRow("Bản đồ", mapBtn));
                tpCard.AddArrangedSubview(MakeTwoColRow("Tọa độ X", xField, "Tọa độ Y", yField));
                tpCard.AddArrangedSubview(MakeButton("Dịch chuyển ngay", AccentGold, BgRoot, 13, async () =>
                {
                    byte tx = (byte)Math.Clamp(ParseInt(xField.Text, 130), 1, 253);
                    byte ty = (byte)Math.Clamp(ParseInt(yField.Text, 130), 1, 253);
                    var res = await provider.TeleportCharacterAsync(c.CharacterId, selectedMapId, tx, ty);
                    SetStatus(res.Message, !res.Success);
                    await RefreshAllAsync(true);
                }));
                _contentStack.AddArrangedSubview(tpCard);
            }

            // =========================================================
            // TAB 3: Túi đồ / Trang bị / Rương đồ
            // =========================================================
            private void BuildStorageTab()
            {
                var provider = _manager.ActiveProvider;
                var localizer = _manager.Localizer;

                var seg = new UISegmentedControl(new object[] { "Trang bị (0-11)", "Túi đồ (8x8)", "Rương đồ (Vault)" })
                {
                    SelectedSegment = (int)_selectedStorage,
                    BackgroundColor = BgCard,
                    SelectedSegmentTintColor = AccentGold
                };
                seg.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = TextPrimary, Font = UIFont.SystemFontOfSize(12) }, UIControlState.Normal);
                seg.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = BgRoot, Font = UIFont.SystemFontOfSize(12, UIFontWeight.Bold) }, UIControlState.Selected);
                seg.ValueChanged += (_, _) =>
                {
                    _selectedStorage = (StorageKind)(int)seg.SelectedSegment;
                    RebuildActiveTab();
                };
                _contentStack.AddArrangedSubview(seg);

                string targetId = _selectedStorage == StorageKind.Vault ? _selectedAccountId : _selectedCharacterId;
                List<AdminItemSpec> items = _selectedStorage switch
                {
                    StorageKind.Equipped => _character?.EquippedItems ?? new List<AdminItemSpec>(),
                    StorageKind.Inventory => _character?.InventoryItems ?? new List<AdminItemSpec>(),
                    _ => _account?.VaultItems ?? new List<AdminItemSpec>()
                };

                var topCard = MakeCard($"{localizer.GetStorageDisplayName(_selectedStorage)} ({items.Count} món)");
                topCard.AddArrangedSubview(MakeHRow(
                    MakeButton("Sửa toàn bộ độ bền", BgElevated, ColorSuccess, 12, async () =>
                    {
                        var r = await provider.RepairAllItemsAsync(targetId, _selectedStorage);
                        SetStatus(r.Message, !r.Success);
                        await RefreshAllAsync(true);
                    }),
                    MakeButton("Dọn sạch kho", BgElevated, ColorDanger, 12, () => ConfirmClearStorage(targetId, _selectedStorage))
                ));
                _contentStack.AddArrangedSubview(topCard);

                if (items.Count == 0)
                {
                    _contentStack.AddArrangedSubview(MakeInfoLabel("Kho này đang trống. Qua tab 'Tạo đồ' để thêm vật phẩm."));
                    return;
                }

                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    string slotLabel = _selectedStorage == StorageKind.Equipped
                        ? AdminCatalog.GetEquipSlotLabel(item.Slot)
                        : $"Slot {item.Slot}";
                    string title = $"{slotLabel} — {AdminCatalog.FormatItemSummary(item, localizer)}";
                    string subtitle = $"ID: ({item.Group},{item.Number}) | Bền: {item.Durability} | Hex: {(item.DataHex?.Length > 0 ? item.DataHex : AdminCatalog.BuildDataHex(item))}";

                    var rowCard = new UIStackView
                    {
                        Axis = UILayoutConstraintAxis.Vertical,
                        Spacing = 4,
                        BackgroundColor = BgCard,
                        LayoutMarginsRelativeArrangement = true,
                        LayoutMargins = new UIEdgeInsets(8, 12, 8, 12)
                    };
                    rowCard.Layer.CornerRadius = 8;
                    rowCard.Layer.BorderWidth = 0.8f;
                    rowCard.Layer.BorderColor = BorderSubtle.CGColor;

                    rowCard.AddArrangedSubview(new UILabel
                    {
                        Text = title,
                        TextColor = (item.ExcellentFlags & 0x3F) != 0 ? ColorSuccess : TextPrimary,
                        Font = UIFont.SystemFontOfSize(13, UIFontWeight.Semibold),
                        Lines = 0
                    });
                    rowCard.AddArrangedSubview(new UILabel
                    {
                        Text = subtitle,
                        TextColor = TextMuted,
                        Font = UIFont.GetMonospacedSystemFont(10.5f, UIFontWeight.Regular),
                        Lines = 1
                    });

                    var capturedItem = item;
                    rowCard.AddArrangedSubview(MakeHRow(
                        MakeButton("Sửa", BgElevated, AccentGold, 12, () =>
                        {
                            _draftItem = capturedItem.Clone();
                            _draftTargetStorage = _selectedStorage;
                            _editingSlot = capturedItem.Slot;
                            _preferredEquipSlot = capturedItem.Slot;
                            _tabBar.SelectedSegment = 3;
                            _activeTab = 3;
                            RebuildActiveTab();
                        }),
                        MakeButton("Nhân bản", BgElevated, TextPrimary, 12, async () =>
                        {
                            var r = await provider.AddItemAsync(_selectedCharacterId, StorageKind.Inventory, capturedItem.Clone());
                            SetStatus(r.Message, !r.Success);
                            await RefreshAllAsync(true);
                        }),
                        MakeButton("Xóa", BgElevated, ColorDanger, 12, async () =>
                        {
                            var r = await provider.RemoveItemAsync(targetId, _selectedStorage, capturedItem.Slot);
                            SetStatus(r.Message, !r.Success);
                            await RefreshAllAsync(true);
                        })
                    ));

                    _contentStack.AddArrangedSubview(rowCard);
                }
            }

            // =========================================================
            // TAB 4: Trình tạo đồ (Item Builder kiểu MuMaker)
            // =========================================================
            private void BuildItemBuilderTab()
            {
                var provider = _manager.ActiveProvider;
                var localizer = _manager.Localizer;

                // Presets Card
                var presetCard = MakeCard("COMBO NHANH (1 CHẠM)");
                presetCard.AddArrangedSubview(MakeHRow(
                    MakeButton("Full Set 380 +15 Exc", AccentGold, BgRoot, 12, async () =>
                    {
                        if (_character == null) return;
                        var preset = AdminCatalog.BuildClass380Preset(_character.Class, fullExc: true);
                        int ok = 0;
                        foreach (var p in preset)
                        {
                            var r = await provider.AddItemAsync(_character.CharacterId, StorageKind.Equipped, p, p.Slot);
                            if (r.Success) ok++;
                        }
                        SetStatus($"Đã trang bị {ok}/{preset.Count} món 380 +15 Full Exc.");
                        await RefreshAllAsync(true);
                    }),
                    MakeButton("Combo Ngọc (7 viên)", BgElevated, AccentGold, 12, async () =>
                    {
                        if (_character == null) return;
                        var pack = AdminCatalog.BuildJewelPackPreset();
                        int ok = 0;
                        foreach (var j in pack)
                        {
                            var r = await provider.AddItemAsync(_character.CharacterId, StorageKind.Inventory, j);
                            if (r.Success) ok++;
                        }
                        SetStatus($"Đã thêm {ok}/{pack.Count} viên ngọc vào túi.");
                        await RefreshAllAsync(true);
                    }),
                    MakeButton("Hủy đang sửa", BgElevated, TextMuted, 12, () =>
                    {
                        _editingSlot = null;
                        RebuildActiveTab();
                    })
                ));
                _contentStack.AddArrangedSubview(presetCard);

                // Search Catalog Card
                var catCard = MakeCard("CHỌN VẬT PHẨM TỪ ITEM.BMD (TÊN GỐC EN)");
                var searchField = MakeTextField(_itemSearchQuery, "Tìm tên item hoặc 'group,id'...");
                var groupBtn = MakeButton(GetGroupLabel(_itemGroupFilter), BgInput, AccentGold, 12, null);
                groupBtn.TouchUpInside += (_, _) =>
                {
                    var sheet = UIAlertController.Create("Lọc nhóm đồ", null, UIAlertControllerStyle.ActionSheet);
                    foreach (var g in AdminCatalog.ItemGroups)
                    {
                        var captured = g;
                        sheet.AddAction(UIAlertAction.Create(captured.Label, UIAlertActionStyle.Default, _ =>
                        {
                            _itemGroupFilter = captured.Group == 255 ? (byte?)null : captured.Group;
                            _itemSearchQuery = searchField.Text ?? string.Empty;
                            RebuildActiveTab();
                        }));
                    }
                    sheet.AddAction(UIAlertAction.Create("Hủy", UIAlertActionStyle.Cancel, null));
                    PresentActionSheet(sheet, groupBtn);
                };
                var searchBtn = MakeButton("Tìm", AccentGold, BgRoot, 12, () =>
                {
                    _itemSearchQuery = searchField.Text ?? string.Empty;
                    RebuildActiveTab();
                });
                catCard.AddArrangedSubview(MakeHRow(groupBtn, searchField, searchBtn));

                var matches = AdminCatalog.SearchItems(_itemGroupFilter, _itemSearchQuery, localizer, maxResults: 12);
                if (matches.Count == 0)
                {
                    catCard.AddArrangedSubview(MakeInfoLabel("Không tìm thấy item phù hợp (thử gõ 'Dragon', 'Sword', 'Wing', '0,22')."));
                }
                else
                {
                    foreach (var entry in matches)
                    {
                        var captured = entry;
                        bool selected = _draftItem.Group == entry.Group && _draftItem.Number == entry.Number;
                        var btn = MakeButton(
                            $"{(selected ? "✓ " : string.Empty)}({entry.Group},{entry.Number}) {entry.Name}  [{entry.Width}x{entry.Height}]",
                            selected ? AccentGold : BgInput,
                            selected ? BgRoot : TextPrimary,
                            12,
                            () =>
                            {
                                _draftItem.Group = captured.Group;
                                _draftItem.Number = captured.Number;
                                _draftItem.Durability = captured.DefaultDurability;
                                _editingSlot = null;
                                RebuildActiveTab();
                            });
                        btn.HorizontalAlignment = UIControlContentHorizontalAlignment.Left;
                        btn.ContentEdgeInsets = new UIEdgeInsets(6, 10, 6, 10);
                        catCard.AddArrangedSubview(btn);
                    }
                }
                _contentStack.AddArrangedSubview(catCard);

                // Item Options Card
                string header = _editingSlot.HasValue
                    ? $"SỬA SLOT {_editingSlot.Value} — {AdminCatalog.FormatItemSummary(_draftItem, localizer)}"
                    : $"TẠO MỚI — {AdminCatalog.FormatItemSummary(_draftItem, localizer)}";
                var optCard = MakeCard(header);

                var destSeg = new UISegmentedControl(new object[] { "Trang bị", "Túi đồ", "Rương đồ" })
                {
                    SelectedSegment = (int)_draftTargetStorage,
                    BackgroundColor = BgInput,
                    SelectedSegmentTintColor = AccentGold
                };
                destSeg.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = TextPrimary, Font = UIFont.SystemFontOfSize(12) }, UIControlState.Normal);
                destSeg.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = BgRoot, Font = UIFont.SystemFontOfSize(12, UIFontWeight.Bold) }, UIControlState.Selected);
                destSeg.ValueChanged += (_, _) => _draftTargetStorage = (StorageKind)(int)destSeg.SelectedSegment;
                optCard.AddArrangedSubview(MakeLabeledRow("Đích đến", destSeg));

                var lvField = MakeTextField(_draftItem.Level.ToString(), "0..15", UIKeyboardType.NumberPad);
                var durField = MakeTextField(_draftItem.Durability.ToString(), "1..255", UIKeyboardType.NumberPad);
                var optLvField = MakeTextField(_draftItem.OptionLevel.ToString(), "0..7 (x4)", UIKeyboardType.NumberPad);
                var ancField = MakeTextField(_draftItem.AncientDiscriminator.ToString(), "0..15", UIKeyboardType.NumberPad);
                var harmonyField = MakeTextField(_draftItem.HarmonyOption.ToString(), "0..255", UIKeyboardType.NumberPad);
                var socketField = MakeTextField((_draftItem.SocketOptions?.Length ?? 0).ToString(), "0..5", UIKeyboardType.NumberPad);
                var luckSw = new UISwitch { On = _draftItem.HasLuck, OnTintColor = AccentGold };
                var skillSw = new UISwitch { On = _draftItem.HasSkill, OnTintColor = AccentGold };
                var guardianSw = new UISwitch { On = _draftItem.HasGuardian, OnTintColor = AccentGold };

                optCard.AddArrangedSubview(MakeTwoColRow("Level (0-15)", lvField, "Độ bền", durField));
                optCard.AddArrangedSubview(MakeTwoColRow("Opt (0-7)", optLvField, "Ancient", ancField));
                optCard.AddArrangedSubview(MakeTwoColRow("Harmony", harmonyField, "Số khe Socket", socketField));
                optCard.AddArrangedSubview(MakeLabeledRow("Luck (+25% Crit / +25% Ép)", luckSw));
                optCard.AddArrangedSubview(MakeLabeledRow("Skill (Tuyệt chiêu vũ khí)", skillSw));
                optCard.AddArrangedSubview(MakeLabeledRow("Dòng tím 380 (Guardian)", guardianSw));

                var excSwitches = new UISwitch[AdminCatalog.ExcellentOptionBits.Length];
                for (int i = 0; i < AdminCatalog.ExcellentOptionBits.Length; i++)
                {
                    var (mask, label) = AdminCatalog.ExcellentOptionBits[i];
                    var sw = new UISwitch { On = (_draftItem.ExcellentFlags & mask) != 0, OnTintColor = ColorSuccess };
                    excSwitches[i] = sw;
                    optCard.AddArrangedSubview(MakeLabeledRow($"Exc: {label}", sw));
                }

                var hexLabel = new UILabel
                {
                    Text = $"Hex: {AdminCatalog.BuildDataHex(_draftItem)}",
                    TextColor = AccentGold,
                    Font = UIFont.GetMonospacedSystemFont(11, UIFontWeight.Regular),
                    Lines = 0
                };
                optCard.AddArrangedSubview(hexLabel);

                void SyncDraftFromControls()
                {
                    _draftItem.Level = (byte)Math.Clamp(ParseInt(lvField.Text, 0), 0, 15);
                    _draftItem.Durability = (byte)Math.Clamp(ParseInt(durField.Text, 1), 0, 255);
                    _draftItem.OptionLevel = (byte)Math.Clamp(ParseInt(optLvField.Text, 0), 0, 7);
                    _draftItem.AncientDiscriminator = (byte)Math.Clamp(ParseInt(ancField.Text, 0), 0, 15);
                    _draftItem.HarmonyOption = (byte)Math.Clamp(ParseInt(harmonyField.Text, 0), 0, 255);
                    _draftItem.HasLuck = luckSw.On;
                    _draftItem.HasSkill = skillSw.On;
                    _draftItem.HasGuardian = guardianSw.On;

                    byte exc = 0;
                    for (int i = 0; i < excSwitches.Length; i++)
                    {
                        if (excSwitches[i].On) exc |= AdminCatalog.ExcellentOptionBits[i].BitMask;
                    }
                    _draftItem.ExcellentFlags = exc;

                    int skCount = Math.Clamp(ParseInt(socketField.Text, 0), 0, 5);
                    _draftItem.SocketOptions = skCount > 0 ? Enumerable.Repeat((byte)0xFE, skCount).ToArray() : null;
                    _draftItem.DataHex = AdminCatalog.BuildDataHex(_draftItem);
                    hexLabel.Text = $"Hex: {_draftItem.DataHex}";
                }

                optCard.AddArrangedSubview(MakeHRow(
                    MakeButton("Full Exc (+15)", BgElevated, ColorSuccess, 12, () =>
                    {
                        lvField.Text = "15";
                        optLvField.Text = "7";
                        luckSw.On = true;
                        for (int i = 0; i < excSwitches.Length; i++) excSwitches[i].On = true;
                        SyncDraftFromControls();
                    }),
                    MakeButton(_editingSlot.HasValue ? "CẬP NHẬT SLOT" : "THÊM NGAY", AccentGold, BgRoot, 13, async () =>
                    {
                        SyncDraftFromControls();
                        string targetId = _draftTargetStorage == StorageKind.Vault ? _selectedAccountId : _selectedCharacterId;
                        AdminActionResult res;
                        if (_editingSlot.HasValue)
                            res = await provider.UpdateItemAsync(targetId, _draftTargetStorage, _editingSlot.Value, _draftItem.Clone());
                        else
                            res = await provider.AddItemAsync(targetId, _draftTargetStorage, _draftItem.Clone(), _draftTargetStorage == StorageKind.Equipped ? _preferredEquipSlot : (byte?)null);
                        SetStatus(res.Message, !res.Success);
                        _editingSlot = null;
                        await RefreshAllAsync(true);
                    })
                ));
                _contentStack.AddArrangedSubview(optCard);
            }

            // =========================================================
            // TAB 5: Kỹ năng / Nhật ký Audit / Server Online (OpenMU)
            // =========================================================
            private void BuildSkillsAndLogsTab()
            {
                var provider = _manager.ActiveProvider;
                var localizer = _manager.Localizer;

                // Online Servers Card
                var srvCard = MakeCard("DANH SÁCH SERVER (OFFLINE & OPENMU ONLINE)");
                foreach (var p in _manager.Profiles)
                {
                    var captured = p;
                    bool active = string.Equals(p.Id, provider.Profile.Id, StringComparison.OrdinalIgnoreCase);
                    srvCard.AddArrangedSubview(MakeHRow(
                        MakeButton($"{(active ? "● " : string.Empty)}{p.Name} ({(p.Kind == ServerConnectionKind.OfflineLocal ? "Offline" : "Online")})",
                            active ? AccentGold : BgInput,
                            active ? BgRoot : TextPrimary,
                            12,
                            async () =>
                            {
                                _manager.SwitchToProfile(captured.Id);
                                SetStatus($"Đã chuyển sang {captured.Name}");
                                await RefreshAllAsync(true);
                            }),
                        MakeButton("Xóa", BgElevated, ColorDanger, 11, async () =>
                        {
                            if (_manager.RemoveProfile(captured.Id))
                            {
                                SetStatus($"Đã xóa profile {captured.Name}");
                                await RefreshAllAsync(true);
                            }
                            else
                            {
                                SetStatus("Không thể xóa Server Offline mặc định.", isError: true);
                            }
                        })
                    ));
                }
                srvCard.AddArrangedSubview(MakeButton("+ Thêm Server OpenMU Online (HTTPS API)", BgElevated, AccentGold, 13, ShowAddOnlineServerDialog));
                _contentStack.AddArrangedSubview(srvCard);

                // Skills Card
                if (_character != null)
                {
                    var skCard = MakeCard($"KỸ NĂNG CỦA {_character.Name} ({_character.Skills.Count})");
                    var searchSk = MakeTextField(_skillSearchQuery, "Tìm skill thêm (ví dụ: Evil Spirit, Heal)...");
                    skCard.AddArrangedSubview(MakeHRow(searchSk, MakeButton("Tìm", AccentGold, BgRoot, 12, () =>
                    {
                        _skillSearchQuery = searchSk.Text ?? string.Empty;
                        RebuildActiveTab();
                    })));

                    if (!string.IsNullOrWhiteSpace(_skillSearchQuery))
                    {
                        var found = AdminCatalog.SearchSkills(_skillSearchQuery, localizer, maxResults: 10);
                        foreach (var sk in found)
                        {
                            var captured = sk;
                            skCard.AddArrangedSubview(MakeButton($"+ Thêm: #{sk.SkillId} {sk.Name}", BgInput, ColorSuccess, 12, async () =>
                            {
                                var updated = _character.Skills.ToList();
                                if (!updated.Any(x => x.SkillId == captured.SkillId))
                                    updated.Add(new AdminSkillEntry { SkillId = captured.SkillId, SkillLevel = 1 });
                                var r = await provider.UpsertSkillsAsync(_character.CharacterId, updated);
                                SetStatus(r.Message, !r.Success);
                                await RefreshAllAsync(true);
                            }));
                        }
                    }

                    foreach (var sk in _character.Skills)
                    {
                        var captured = sk;
                        string name = localizer.GetSkillName(sk.SkillId, SkillDatabase.GetSkillName(sk.SkillId));
                        skCard.AddArrangedSubview(MakeHRow(
                            MakeInfoLabel($"#{sk.SkillId} {name} (Lv.{sk.SkillLevel})"),
                            MakeButton("Xóa", BgElevated, ColorDanger, 11, async () =>
                            {
                                var updated = _character.Skills.Where(x => x.SkillId != captured.SkillId).ToList();
                                var r = await provider.UpsertSkillsAsync(_character.CharacterId, updated);
                                SetStatus(r.Message, !r.Success);
                                await RefreshAllAsync(true);
                            })
                        ));
                    }
                    _contentStack.AddArrangedSubview(skCard);
                }

                // Audit Log Card
                var logCard = MakeCard($"NHẬT KÝ CHỈNH SỬA GẦN ĐÂY ({_manager.AuditLog.Count})");
                if (_manager.AuditLog.Count == 0)
                {
                    logCard.AddArrangedSubview(MakeInfoLabel("Chưa có thao tác nào."));
                }
                else
                {
                    foreach (var entry in _manager.AuditLog.Take(20))
                    {
                        logCard.AddArrangedSubview(new UILabel
                        {
                            Text = $"[{entry.TimestampUtc}] {entry.Action} → {entry.Target}: {entry.Detail}",
                            TextColor = TextMuted,
                            Font = UIFont.GetMonospacedSystemFont(11, UIFontWeight.Regular),
                            Lines = 0
                        });
                    }
                }
                _contentStack.AddArrangedSubview(logCard);
            }

            // =========================================================
            // Dialogs / Pickers (UIAlertController — iOS 15..27 safe)
            // =========================================================
            private void ShowServerPicker()
            {
                var sheet = UIAlertController.Create("Chọn Server quản lý", null, UIAlertControllerStyle.ActionSheet);
                foreach (var p in _manager.Profiles)
                {
                    var captured = p;
                    sheet.AddAction(UIAlertAction.Create(captured.Name, UIAlertActionStyle.Default, async _ =>
                    {
                        _manager.SwitchToProfile(captured.Id);
                        SetStatus($"Đang quản lý: {captured.Name}");
                        await RefreshAllAsync(true);
                    }));
                }
                sheet.AddAction(UIAlertAction.Create("Hủy", UIAlertActionStyle.Cancel, null));
                PresentActionSheet(sheet, _tabBar);
            }

            private void ShowCharacterPicker()
            {
                var sheet = UIAlertController.Create("Chọn nhân vật", null, UIAlertControllerStyle.ActionSheet);
                foreach (var ch in _characters)
                {
                    var captured = ch;
                    string tag = ch.IsActive ? " [Đang chơi]" : string.Empty;
                    sheet.AddAction(UIAlertAction.Create($"{ch.Name} (Lv.{ch.Level}){tag}", UIAlertActionStyle.Default, async _ =>
                    {
                        _selectedCharacterId = captured.CharacterId;
                        _character = await _manager.ActiveProvider.GetCharacterAsync(_selectedCharacterId);
                        RebuildActiveTab();
                    }));
                }
                sheet.AddAction(UIAlertAction.Create("Hủy", UIAlertActionStyle.Cancel, null));
                PresentActionSheet(sheet, _tabBar);
            }

            private void ShowCreateCharacterDialog()
            {
                var alert = UIAlertController.Create("Tạo nhân vật mới", "Nhập tên (3-10 ký tự chữ/số):", UIAlertControllerStyle.Alert);
                alert.AddTextField(tf => tf.Placeholder = "TenNhanVat");
                alert.AddAction(UIAlertAction.Create("Hủy", UIAlertActionStyle.Cancel, null));
                alert.AddAction(UIAlertAction.Create("Tạo BladeMaster", UIAlertActionStyle.Default, async _ =>
                {
                    string name = alert.TextFields?[0]?.Text?.Trim() ?? string.Empty;
                    var res = await _manager.ActiveProvider.CreateCharacterAsync(_selectedAccountId, name, CharacterClassNumber.BladeMaster);
                    SetStatus(res.Message, !res.Success);
                    await RefreshAllAsync(true);
                }));
                PresentViewController(alert, true, null);
            }

            private void ConfirmDeleteCharacter()
            {
                if (_character == null) return;
                string name = _character.Name;
                var alert = UIAlertController.Create("Xóa nhân vật?", $"Bạn chắc chắn muốn xóa '{name}'?", UIAlertControllerStyle.Alert);
                alert.AddAction(UIAlertAction.Create("Hủy", UIAlertActionStyle.Cancel, null));
                alert.AddAction(UIAlertAction.Create("Xóa", UIAlertActionStyle.Destructive, async _ =>
                {
                    var res = await _manager.ActiveProvider.DeleteCharacterAsync(name);
                    SetStatus(res.Message, !res.Success);
                    await RefreshAllAsync(true);
                }));
                PresentViewController(alert, true, null);
            }

            private void ConfirmClearStorage(string targetId, StorageKind storage)
            {
                var alert = UIAlertController.Create("Dọn sạch kho?", $"Xóa toàn bộ vật phẩm trong {_manager.Localizer.GetStorageDisplayName(storage)}?", UIAlertControllerStyle.Alert);
                alert.AddAction(UIAlertAction.Create("Hủy", UIAlertActionStyle.Cancel, null));
                alert.AddAction(UIAlertAction.Create("Xóa hết", UIAlertActionStyle.Destructive, async _ =>
                {
                    var res = await _manager.ActiveProvider.ClearStorageAsync(targetId, storage);
                    SetStatus(res.Message, !res.Success);
                    await RefreshAllAsync(true);
                }));
                PresentViewController(alert, true, null);
            }

            private async void ShowBackupRestorePicker()
            {
                try
                {
                    var backups = await _manager.ActiveProvider.ListBackupsAsync();
                    if (backups.Count == 0)
                    {
                        SetStatus("Chưa có bản backup nào.", isError: true);
                        return;
                    }

                    var sheet = UIAlertController.Create("Khôi phục Backup", "Chọn bản sao lưu muốn nạp lại:", UIAlertControllerStyle.ActionSheet);
                    foreach (var b in backups.Take(15))
                    {
                        var captured = b;
                        sheet.AddAction(UIAlertAction.Create($"{b.FileName} ({b.SizeBytes / 1024} KB)", UIAlertActionStyle.Default, async _ =>
                        {
                            var res = await _manager.ActiveProvider.RestoreBackupAsync(captured.FileName);
                            SetStatus(res.Message, !res.Success);
                            await RefreshAllAsync(true);
                        }));
                    }
                    sheet.AddAction(UIAlertAction.Create("Hủy", UIAlertActionStyle.Cancel, null));
                    PresentActionSheet(sheet, _tabBar);
                }
                catch (Exception ex)
                {
                    SetStatus($"Lỗi tải backup: {ex.Message}", isError: true);
                }
            }

            private void ShowAddOnlineServerDialog()
            {
                var alert = UIAlertController.Create("Thêm OpenMU Online API", "Kết nối qua HTTPS Companion API (an toàn hơn mở cổng SQL).", UIAlertControllerStyle.Alert);
                alert.AddTextField(tf => tf.Placeholder = "Tên server (vd: MU VPS)");
                alert.AddTextField(tf => { tf.Placeholder = "https://admin.example.com"; tf.KeyboardType = UIKeyboardType.Url; });
                alert.AddTextField(tf => { tf.Placeholder = "JWT / API Token"; tf.SecureTextEntry = true; });
                alert.AddAction(UIAlertAction.Create("Hủy", UIAlertActionStyle.Cancel, null));
                alert.AddAction(UIAlertAction.Create("Lưu", UIAlertActionStyle.Default, async _ =>
                {
                    string name = alert.TextFields?[0]?.Text ?? "OpenMU Online";
                    string url = alert.TextFields?[1]?.Text ?? string.Empty;
                    string token = alert.TextFields?[2]?.Text ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(url))
                    {
                        SetStatus("Cần nhập URL API.", isError: true);
                        return;
                    }
                    _manager.UpsertOnlineProfile(name, url, token);
                    SetStatus($"Đã lưu server: {name}");
                    await RefreshAllAsync(true);
                }));
                PresentViewController(alert, true, null);
            }

            private void PresentActionSheet(UIAlertController sheet, UIView anchor)
            {
                if (sheet.PopoverPresentationController != null)
                {
                    sheet.PopoverPresentationController.SourceView = anchor ?? View;
                    var bounds = View.Bounds;
                    sheet.PopoverPresentationController.SourceRect = anchor?.Bounds ?? new CGRect(bounds.X + bounds.Width * 0.5f, bounds.Y + bounds.Height * 0.5f, 1, 1);
                }
                PresentViewController(sheet, true, null);
            }

            // =========================================================
            // UI Builders
            // =========================================================
            private UIStackView MakeCard(string title)
            {
                var card = new UIStackView
                {
                    Axis = UILayoutConstraintAxis.Vertical,
                    Spacing = 8,
                    Distribution = UIStackViewDistribution.Fill,
                    Alignment = UIStackViewAlignment.Fill,
                    BackgroundColor = BgCard,
                    LayoutMarginsRelativeArrangement = true,
                    LayoutMargins = new UIEdgeInsets(10, 12, 10, 12)
                };
                card.Layer.CornerRadius = 10;
                card.Layer.BorderWidth = 1f;
                card.Layer.BorderColor = BorderSubtle.CGColor;

                var label = new UILabel
                {
                    Text = title,
                    TextColor = AccentGold,
                    Font = UIFont.SystemFontOfSize(12.5f, UIFontWeight.Bold)
                };
                card.AddArrangedSubview(label);
                return card;
            }

            private static UILabel MakeInfoLabel(string text) => new()
            {
                Text = text,
                TextColor = TextPrimary,
                Font = UIFont.SystemFontOfSize(12.5f, UIFontWeight.Regular),
                Lines = 0
            };

            private static UIStackView MakeHRow(params UIView[] views)
            {
                var row = new UIStackView
                {
                    Axis = UILayoutConstraintAxis.Horizontal,
                    Spacing = 8,
                    Distribution = UIStackViewDistribution.FillEqually,
                    Alignment = UIStackViewAlignment.Center
                };
                foreach (var v in views) row.AddArrangedSubview(v);
                return row;
            }

            private static UIStackView MakeLabeledRow(string labelText, UIView control)
            {
                var row = new UIStackView
                {
                    Axis = UILayoutConstraintAxis.Horizontal,
                    Spacing = 10,
                    Alignment = UIStackViewAlignment.Center
                };
                var label = new UILabel
                {
                    Text = labelText,
                    TextColor = TextMuted,
                    Font = UIFont.SystemFontOfSize(12.5f, UIFontWeight.Medium)
                };
                label.WidthAnchor.ConstraintEqualTo(170).Active = true;
                row.AddArrangedSubview(label);
                row.AddArrangedSubview(control);
                return row;
            }

            private static UIStackView MakeTwoColRow(string l1, UIView v1, string l2, UIView v2)
            {
                return MakeHRow(MakeLabeledRow(l1, v1), MakeLabeledRow(l2, v2));
            }

            private static UITextField MakeTextField(string text, string placeholder, UIKeyboardType keyboard = UIKeyboardType.Default)
            {
                var tf = new UITextField
                {
                    Text = text,
                    Placeholder = placeholder,
                    TextColor = TextPrimary,
                    BackgroundColor = BgInput,
                    Font = UIFont.SystemFontOfSize(13, UIFontWeight.Regular),
                    BorderStyle = UITextBorderStyle.RoundedRect,
                    KeyboardType = keyboard,
                    ReturnKeyType = UIReturnKeyType.Done,
                    AutocorrectionType = UITextAutocorrectionType.No,
                    AutocapitalizationType = UITextAutocapitalizationType.None
                };
                tf.HeightAnchor.ConstraintEqualTo(34).Active = true;
                tf.ShouldReturn = f => { f.ResignFirstResponder(); return true; };
                return tf;
            }

            private static UIButton MakeButton(string title, UIColor bg, UIColor fg, nfloat fontSize, Action onTap)
            {
                var btn = UIButton.FromType(UIButtonType.System);
                btn.SetTitle(title, UIControlState.Normal);
                btn.SetTitleColor(fg, UIControlState.Normal);
                btn.BackgroundColor = bg;
                btn.TitleLabel.Font = UIFont.SystemFontOfSize(fontSize, UIFontWeight.Semibold);
                btn.Layer.CornerRadius = 7;
                btn.HeightAnchor.ConstraintGreaterThanOrEqualTo(34).Active = true;
                btn.ContentEdgeInsets = new UIEdgeInsets(6, 10, 6, 10);
                if (onTap != null)
                {
                    btn.TouchUpInside += (_, _) => onTap();
                }
                return btn;
            }

            private static string GetGroupLabel(byte? groupFilter)
            {
                if (!groupFilter.HasValue) return "Nhóm: Tất cả";
                foreach (var g in AdminCatalog.ItemGroups)
                {
                    if (g.Group == groupFilter.Value) return g.Label;
                }
                return $"Nhóm {groupFilter.Value}";
            }

            private static int ParseInt(string text, int fallback)
                => int.TryParse(text?.Trim(), out int v) ? v : fallback;

            private static long ParseLong(string text, long fallback)
                => long.TryParse(text?.Trim(), out long v) ? v : fallback;
        }
    }
}
