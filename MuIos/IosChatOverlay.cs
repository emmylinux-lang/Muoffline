using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Client.Main;
using Client.Main.Controls.UI;
using Client.Main.Models;
using CoreGraphics;
using Foundation;
using UIKit;

namespace MuIos
{
    /// <summary>
    /// Full native UIKit chat overlay for iOS matching the game's mobile HUD theme.
    /// Anchors directly above the iOS keyboard with:
    ///   - Row 1: Whisper target chip/field, message input (Vietnamese IME/Unicode safe), Cancel &amp; Send buttons
    ///   - Row 2: 8 channel tabs (All ≡, Chat, GPost, Party, Guild, Alliance, System, Whisper)
    ///   - Row 3: Live scrollable message log backed by the game's single ChatLogWindow instance
    /// </summary>
    [Preserve(AllMembers = true)]
    internal static class IosChatOverlay
    {
        private static readonly (MessageType Type, string Label, bool HasMenuIcon)[] s_channels =
        {
            (MessageType.All, "All", true),
            (MessageType.Chat, "Chat", false),
            (MessageType.GlobalPost, "GPost", false),
            (MessageType.Party, "Party", false),
            (MessageType.Guild, "Guild", false),
            (MessageType.Union, "Alliance", false),
            (MessageType.System, "System", false),
            (MessageType.Whisper, "Whisper", false)
        };

        private static readonly UIColor ColorPanelBg = UIColor.FromRGBA(12, 10, 10, 226);       // MobileHudTheme.PanelBg
        private static readonly UIColor ColorInputBg = UIColor.FromRGBA(22, 20, 20, 240);       // MobileHudTheme.ChatInputFieldBg
        private static readonly UIColor ColorTabBarBg = UIColor.FromRGBA(14, 14, 16, 232);
        private static readonly UIColor ColorTabActiveBg = UIColor.FromRGBA(42, 106, 124, 245); // HUD teal accent
        private static readonly UIColor ColorTabInactiveBg = UIColor.FromRGBA(28, 28, 32, 220);
        private static readonly UIColor ColorLogBg = UIColor.FromRGBA(10, 10, 12, 198);         // Translucent dark log
        private static readonly UIColor ColorGold = UIColor.FromRGB(235, 194, 93);              // #EBC25D
        private static readonly UIColor ColorWhisper = UIColor.FromRGB(255, 138, 216);          // #FF8AD8
        private static readonly UIColor ColorSystem = UIColor.FromRGB(111, 155, 255);           // #6F9BFF
        private static readonly UIColor ColorError = UIColor.FromRGB(255, 92, 82);              // #FF5C52
        private static readonly UIColor ColorParty = UIColor.FromRGB(108, 222, 255);            // #6CDEFF
        private static readonly UIColor ColorGuild = UIColor.FromRGB(98, 240, 166);             // #62F0A6
        private static readonly UIColor ColorUnion = UIColor.FromRGB(235, 220, 96);             // #EBDC60
        private static readonly UIColor ColorGens = UIColor.FromRGB(168, 232, 128);             // #A8E880
        private static readonly UIColor ColorGlobalPost = UIColor.FromRGB(255, 209, 102);       // #FFD166
        private static readonly UIColor ColorMutedText = UIColor.FromRGB(170, 174, 182);
        private static readonly UIColor ColorDivider = UIColor.FromRGBA(255, 255, 255, 48);

        private static ChatOverlayHost _activeHost;

        public static void Show(MobileChatOverlaySession session)
        {
            if (session == null)
                return;

            UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    if (_activeHost != null && !_activeHost.IsDismissed)
                    {
                        _activeHost.ApplySessionUpdate(session);
                        return;
                    }

                    UIWindow window = IosTextInput.FindActiveWindow();
                    if (window == null)
                    {
                        IosStartupDiagnostics.Log("[ChatFlow] IosChatOverlay.Show: ABORT no active UIWindow.");
                        MuGame.ScheduleOnMainThread(() => session.Closed?.Invoke());
                        return;
                    }

                    var host = new ChatOverlayHost(window, session, OnHostDismissed);
                    _activeHost = host;
                    host.Present();
                }
                catch (Exception ex)
                {
                    IosStartupDiagnostics.LogException("[ChatFlow] IosChatOverlay.Show", ex);
                    _activeHost = null;
                    MuGame.ScheduleOnMainThread(() => session.Closed?.Invoke());
                }
            });
        }

        public static void Dismiss()
        {
            UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    _activeHost?.Dismiss("external");
                }
                catch (Exception ex)
                {
                    IosStartupDiagnostics.LogException("[ChatFlow] IosChatOverlay.Dismiss", ex);
                }
            });
        }

        private static void OnHostDismissed(ChatOverlayHost host)
        {
            if (ReferenceEquals(_activeHost, host))
            {
                _activeHost = null;
            }
        }

        private static UIColor GetChannelColor(MessageType type)
        {
            return type switch
            {
                MessageType.Whisper => ColorWhisper,
                MessageType.System => ColorSystem,
                MessageType.Error => ColorError,
                MessageType.Chat => UIColor.White,
                MessageType.Party => ColorParty,
                MessageType.Guild => ColorGuild,
                MessageType.Union => ColorUnion,
                MessageType.Gens => ColorGens,
                MessageType.GM => UIColor.FromRGB(255, 224, 138),
                MessageType.Info => ColorGold,
                MessageType.GlobalPost => ColorGlobalPost,
                _ => UIColor.White
            };
        }

        private static string GetPlaceholderForChannel(MessageType channel)
        {
            return channel switch
            {
                MessageType.Party => "Nhắn tin Nhóm (~)...",
                MessageType.Guild => "Nhắn tin Guild (@)...",
                MessageType.Union => "Nhắn tin Liên minh (@@)...",
                MessageType.GlobalPost => "Global Post (/post)...",
                MessageType.Whisper => "Nhập tin nhắn riêng...",
                _ => "Nhập tin nhắn..."
            };
        }

        private static bool CanWhisperTo(ChatMessage msg, string selfName)
        {
            if (msg == null || string.IsNullOrWhiteSpace(msg.SenderID))
                return false;

            if (msg.Type is MessageType.System or MessageType.Error or MessageType.Info or MessageType.Unknown)
                return false;

            if (!string.IsNullOrEmpty(selfName) &&
                string.Equals(selfName, msg.SenderID, StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }

        private sealed class OverlayRootView : UIView
        {
            private readonly Action _onLayout;

            public OverlayRootView(CGRect frame, Action onLayout) : base(frame)
            {
                _onLayout = onLayout;
            }

            public override void LayoutSubviews()
            {
                base.LayoutSubviews();
                _onLayout?.Invoke();
            }

            public override void SafeAreaInsetsDidChange()
            {
                base.SafeAreaInsetsDidChange();
                _onLayout?.Invoke();
            }
        }

        private sealed class ChatTableSource : UITableViewSource
        {
            private const string CellReuseId = "MuChatRow";
            private readonly List<ChatMessage> _items;
            private readonly Action<ChatMessage> _onRowTapped;

            public ChatTableSource(List<ChatMessage> items, Action<ChatMessage> onRowTapped)
            {
                _items = items;
                _onRowTapped = onRowTapped;
            }

            public override nint RowsInSection(UITableView tableview, nint section) => _items.Count;

            public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
            {
                var cell = tableView.DequeueReusableCell(CellReuseId);
                if (cell == null)
                {
                    cell = new UITableViewCell(UITableViewCellStyle.Default, CellReuseId)
                    {
                        BackgroundColor = UIColor.Clear,
                        SelectionStyle = UITableViewCellSelectionStyle.None
                    };
                    cell.ContentView.BackgroundColor = UIColor.Clear;

                    float chatPt = 12.5f * (Client.Main.Configuration.GameSettingsStore.Current.ChatFontSizePercent / 100f);
                    var label = new UILabel
                    {
                        Tag = 1001,
                        Lines = 0,
                        LineBreakMode = UILineBreakMode.WordWrap,
                        Font = UIFont.SystemFontOfSize(chatPt, UIFontWeight.Medium),
                        BackgroundColor = UIColor.Clear,
                        ShadowColor = UIColor.Black.ColorWithAlpha(0.9f),
                        ShadowOffset = new CGSize(0, 1),
                        TranslatesAutoresizingMaskIntoConstraints = false
                    };
                    cell.ContentView.AddSubview(label);

                    NSLayoutConstraint.ActivateConstraints(new[]
                    {
                        label.TopAnchor.ConstraintEqualTo(cell.ContentView.TopAnchor, 1.5f),
                        label.BottomAnchor.ConstraintEqualTo(cell.ContentView.BottomAnchor, -1.5f),
                        label.LeadingAnchor.ConstraintEqualTo(cell.ContentView.LeadingAnchor, 8f),
                        label.TrailingAnchor.ConstraintEqualTo(cell.ContentView.TrailingAnchor, -8f)
                    });
                }

                int row = (int)indexPath.Row;
                if ((uint)row < (uint)_items.Count && cell.ContentView.ViewWithTag(1001) is UILabel textLabel)
                {
                    float chatPt = 12.5f * (Client.Main.Configuration.GameSettingsStore.Current.ChatFontSizePercent / 100f);
                    if (MathF.Abs((float)textLabel.Font.PointSize - chatPt) > 0.1f)
                        textLabel.Font = UIFont.SystemFontOfSize(chatPt, UIFontWeight.Medium);

                    var msg = _items[row];
                    textLabel.Text = msg.DisplayText;
                    textLabel.TextColor = GetChannelColor(msg.Type);
                }

                return cell;
            }

            public override void RowSelected(UITableView tableView, NSIndexPath indexPath)
            {
                tableView.DeselectRow(indexPath, false);
                int row = (int)indexPath.Row;
                if ((uint)row < (uint)_items.Count)
                {
                    _onRowTapped?.Invoke(_items[row]);
                }
            }
        }

        private sealed class ChatOverlayHost
        {
            private const int MaxDisplayedMessages = 200;

            private readonly UIWindow _window;
            private MobileChatOverlaySession _session;
            private readonly Action<ChatOverlayHost> _onDismissed;

            private readonly List<ChatMessage> _displayedMessages = new(MaxDisplayedMessages);
            private MessageType _activeChannel;
            private CGRect? _lastKeyboardFrame;
            private bool _dismissed;
            private bool _isSending;
            private int _toastVersion;

            private OverlayRootView _overlay;
            private UIButton _backdrop;
            private UIView _panel;
            private UIView _inputBar;
            private UIButton _whisperChip;
            private UIView _whisperContainer;
            private UILabel _whisperPrefixLabel;
            private UITextField _whisperField;
            private UIView _inputDivider;
            private UITextField _messageField;
            private UIButton _cancelButton;
            private UIButton _sendButton;
            private UIScrollView _tabScroll;
            private readonly List<(MessageType Type, UIButton Button, UIView[] MenuBars)> _tabButtons = new();
            private UIView _tabBottomDivider;
            private UIView _logContainer;
            private UITableView _tableView;
            private UILabel _emptyLabel;
            private UILabel _toastLabel;

            private NSObject _showObserver;
            private NSObject _changeObserver;
            private NSObject _hideObserver;

            public bool IsDismissed => _dismissed;

            public ChatOverlayHost(
                UIWindow window,
                MobileChatOverlaySession session,
                Action<ChatOverlayHost> onDismissed)
            {
                _window = window;
                _session = session;
                _onDismissed = onDismissed;
                _activeChannel = session.InitialChannel;
            }

            public void Present()
            {
                if (!_window.IsKeyWindow && !_window.Hidden && _window.WindowScene != null)
                {
                    _window.MakeKeyAndVisible();
                }

                UIView hostView = _window.RootViewController?.View ?? _window;

                _overlay = new OverlayRootView(hostView.Bounds, () => LayoutPanel(_lastKeyboardFrame))
                {
                    AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
                    BackgroundColor = UIColor.Black.ColorWithAlpha(0.20f),
                    UserInteractionEnabled = true,
                    ExclusiveTouch = true
                };

                _backdrop = UIButton.FromType(UIButtonType.Custom);
                _backdrop.Frame = _overlay.Bounds;
                _backdrop.AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
                _backdrop.BackgroundColor = UIColor.Clear;
                _backdrop.ExclusiveTouch = true;
                _backdrop.TouchUpInside += (_, _) => Dismiss("backdrop");
                _overlay.AddSubview(_backdrop);

                _panel = new UIView
                {
                    BackgroundColor = ColorPanelBg,
                    ClipsToBounds = true,
                    UserInteractionEnabled = true,
                    ExclusiveTouch = true
                };
                _panel.Layer.CornerRadius = 6f;
                _panel.Layer.BorderWidth = 1f;
                _panel.Layer.BorderColor = UIColor.FromRGBA(255, 255, 255, 36).CGColor;
                _overlay.AddSubview(_panel);

                BuildInputBar();
                BuildTabBar();
                BuildMessageLog();

                _toastLabel = new UILabel
                {
                    BackgroundColor = UIColor.FromRGBA(48, 22, 18, 238),
                    TextColor = ColorGold,
                    Font = UIFont.SystemFontOfSize(11f, UIFontWeight.Medium),
                    TextAlignment = UITextAlignment.Center,
                    Hidden = true
                };
                _panel.AddSubview(_toastLabel);

                // Subscribe to live real messages from the game's single ChatLogWindow.
                _session.ChatLog.MessageAdded += OnGameMessageAdded;

                // Keyboard frame observers for exact safe-area positioning on all iPhone sizes.
                _showObserver = NSNotificationCenter.DefaultCenter.AddObserver(
                    UIKeyboard.WillShowNotification,
                    n => HandleKeyboardNotification(n, hiding: false));
                _changeObserver = NSNotificationCenter.DefaultCenter.AddObserver(
                    UIKeyboard.WillChangeFrameNotification,
                    n => HandleKeyboardNotification(n, hiding: false));
                _hideObserver = NSNotificationCenter.DefaultCenter.AddObserver(
                    UIKeyboard.WillHideNotification,
                    n => HandleKeyboardNotification(n, hiding: true));

                hostView.AddSubview(_overlay);
                hostView.BringSubviewToFront(_overlay);

                ApplyChannelState(_activeChannel, reloadMessages: true, scrollToBottom: true);
                UpdateWhisperChipTitle();
                UpdateSendButtonState();

                LayoutPanel(_lastKeyboardFrame);
                _overlay.LayoutIfNeeded();

                FocusInitialField(_session.FocusWhisperTargetOnOpen);
            }

            public void ApplySessionUpdate(MobileChatOverlaySession newSession)
            {
                if (_dismissed || newSession == null)
                    return;

                var oldLog = _session?.ChatLog;
                if (oldLog != null && !ReferenceEquals(oldLog, newSession.ChatLog))
                {
                    oldLog.MessageAdded -= OnGameMessageAdded;
                }
                _session = newSession;
                if (!ReferenceEquals(oldLog, newSession.ChatLog))
                {
                    newSession.ChatLog.MessageAdded += OnGameMessageAdded;
                }

                if (!string.IsNullOrEmpty(newSession.InitialWhisperTarget))
                {
                    _whisperField.Text = newSession.InitialWhisperTarget;
                    UpdateWhisperChipTitle();
                }

                ApplyChannelState(newSession.InitialChannel, reloadMessages: true, scrollToBottom: true);
                FocusInitialField(newSession.FocusWhisperTargetOnOpen);
            }

            private void BuildInputBar()
            {
                _inputBar = new UIView
                {
                    BackgroundColor = ColorInputBg,
                    UserInteractionEnabled = true,
                    ExclusiveTouch = true
                };
                _panel.AddSubview(_inputBar);

                _whisperChip = UIButton.FromType(UIButtonType.Custom);
                _whisperChip.BackgroundColor = UIColor.Clear;
                _whisperChip.TitleLabel.Font = UIFont.SystemFontOfSize(12.5f, UIFontWeight.Semibold);
                _whisperChip.TitleLabel.LineBreakMode = UILineBreakMode.TailTruncation;
                _whisperChip.SetTitleColor(UIColor.FromRGB(215, 218, 226), UIControlState.Normal);
                _whisperChip.HorizontalAlignment = UIControlContentHorizontalAlignment.Left;
                _whisperChip.ExclusiveTouch = true;
                _whisperChip.TouchUpInside += (_, _) =>
                {
                    SelectChannel(MessageType.Whisper);
                    if (string.IsNullOrWhiteSpace(_whisperField.Text))
                        _whisperField.BecomeFirstResponder();
                    else
                        _messageField.BecomeFirstResponder();
                };
                _inputBar.AddSubview(_whisperChip);

                _whisperContainer = new UIView
                {
                    BackgroundColor = UIColor.FromRGBA(42, 24, 38, 210),
                    Hidden = true
                };
                _whisperContainer.Layer.CornerRadius = 4f;
                _whisperContainer.Layer.BorderWidth = 1f;
                _whisperContainer.Layer.BorderColor = ColorWhisper.ColorWithAlpha(0.55f).CGColor;
                _inputBar.AddSubview(_whisperContainer);

                _whisperPrefixLabel = new UILabel
                {
                    Text = "To:",
                    Font = UIFont.SystemFontOfSize(11f, UIFontWeight.Semibold),
                    TextColor = ColorWhisper,
                    BackgroundColor = UIColor.Clear
                };
                _whisperContainer.AddSubview(_whisperPrefixLabel);

                _whisperField = CreateTextField(
                    placeholder: "Tên nhân vật",
                    initialText: _session.InitialWhisperTarget,
                    maxLength: _session.MaxWhisperNameLength,
                    returnKeyType: UIReturnKeyType.Next,
                    tintColor: ColorWhisper);
                _whisperField.Font = UIFont.SystemFontOfSize(12.5f, UIFontWeight.Medium);
                _whisperField.ShouldReturn = _ =>
                {
                    _messageField.BecomeFirstResponder();
                    return true;
                };
                _whisperField.EditingChanged += (_, _) =>
                {
                    if (_whisperField.MarkedTextRange != null)
                        return;

                    string value = (_whisperField.Text ?? string.Empty).Normalize(NormalizationForm.FormC);
                    if (_session.MaxWhisperNameLength > 0 && value.Length > _session.MaxWhisperNameLength)
                    {
                        value = value.Substring(0, _session.MaxWhisperNameLength);
                        _whisperField.Text = value;
                    }
                    UpdateWhisperChipTitle();
                    UpdateSendButtonState();
                    var sess = _session;
                    MuGame.ScheduleOnMainThread(() => sess?.WhisperTargetChanged?.Invoke(value));
                };
                _whisperContainer.AddSubview(_whisperField);

                _inputDivider = new UIView { BackgroundColor = ColorDivider };
                _inputBar.AddSubview(_inputDivider);

                _messageField = CreateTextField(
                    placeholder: GetPlaceholderForChannel(_activeChannel),
                    initialText: _session.InitialDraftText,
                    maxLength: _session.MaxMessageChars,
                    returnKeyType: UIReturnKeyType.Send,
                    tintColor: ColorGold);
                _messageField.Font = UIFont.SystemFontOfSize(13.5f);
                _messageField.ShouldReturn = _ =>
                {
                    TrySendCurrentMessage();
                    return false; // Keep chat overlay & keyboard open for rapid chatting.
                };
                _messageField.EditingChanged += (_, _) =>
                {
                    UpdateSendButtonState();
                    if (_messageField.MarkedTextRange != null)
                        return;

                    string value = (_messageField.Text ?? string.Empty).Normalize(NormalizationForm.FormC);
                    if (_session.MaxMessageChars > 0 && value.Length > _session.MaxMessageChars)
                    {
                        value = value.Substring(0, _session.MaxMessageChars);
                        _messageField.Text = value;
                    }
                    var sess = _session;
                    MuGame.ScheduleOnMainThread(() => sess?.DraftChanged?.Invoke(value));
                };
                _inputBar.AddSubview(_messageField);

                _cancelButton = UIButton.FromType(UIButtonType.System);
                _cancelButton.SetTitle("Cancel", UIControlState.Normal);
                _cancelButton.SetTitleColor(UIColor.FromRGB(210, 212, 220), UIControlState.Normal);
                _cancelButton.TitleLabel.Font = UIFont.SystemFontOfSize(12.5f, UIFontWeight.Medium);
                _cancelButton.ExclusiveTouch = true;
                _cancelButton.TouchUpInside += (_, _) => Dismiss("cancel");
                _inputBar.AddSubview(_cancelButton);

                _sendButton = UIButton.FromType(UIButtonType.System);
                _sendButton.SetTitle("Send", UIControlState.Normal);
                _sendButton.SetTitleColor(ColorGold, UIControlState.Normal);
                _sendButton.TitleLabel.Font = UIFont.BoldSystemFontOfSize(13f);
                _sendButton.ExclusiveTouch = true;
                _sendButton.TouchUpInside += (_, _) => TrySendCurrentMessage();
                _inputBar.AddSubview(_sendButton);
            }

            private void BuildTabBar()
            {
                _tabScroll = new UIScrollView
                {
                    BackgroundColor = ColorTabBarBg,
                    ShowsHorizontalScrollIndicator = false,
                    ShowsVerticalScrollIndicator = false,
                    Bounces = false,
                    AlwaysBounceHorizontal = false,
                    UserInteractionEnabled = true,
                    ExclusiveTouch = true
                };
                _panel.AddSubview(_tabScroll);

                _tabBottomDivider = new UIView { BackgroundColor = ColorDivider };
                _panel.AddSubview(_tabBottomDivider);

                for (int i = 0; i < s_channels.Length; i++)
                {
                    var ch = s_channels[i];
                    var btn = UIButton.FromType(UIButtonType.Custom);
                    btn.SetTitle(ch.Label, UIControlState.Normal);
                    btn.TitleLabel.Font = UIFont.SystemFontOfSize(11.5f, UIFontWeight.Semibold);
                    btn.TitleLabel.AdjustsFontSizeToFitWidth = true;
                    btn.TitleLabel.MinimumScaleFactor = 0.8f;
                    btn.BackgroundColor = ColorTabInactiveBg;
                    btn.ExclusiveTouch = true;

                    UIView[] menuBars = null;
                    if (ch.HasMenuIcon)
                    {
#pragma warning disable CA1422, CS0618
                        btn.TitleEdgeInsets = new UIEdgeInsets(0, 0, 0, 10);
#pragma warning restore CA1422, CS0618
                        menuBars = new UIView[3];
                        for (int b = 0; b < 3; b++)
                        {
                            var bar = new UIView
                            {
                                BackgroundColor = UIColor.White,
                                UserInteractionEnabled = false
                            };
                            btn.AddSubview(bar);
                            menuBars[b] = bar;
                        }
                    }

                    MessageType captured = ch.Type;
                    btn.TouchUpInside += (_, _) => SelectChannel(captured);
                    _tabScroll.AddSubview(btn);
                    _tabButtons.Add((captured, btn, menuBars));
                }
            }

            private void BuildMessageLog()
            {
                _logContainer = new UIView
                {
                    BackgroundColor = ColorLogBg,
                    ClipsToBounds = true,
                    UserInteractionEnabled = true,
                    ExclusiveTouch = true
                };
                _panel.AddSubview(_logContainer);

                _tableView = new UITableView(CGRect.Empty, UITableViewStyle.Plain)
                {
                    BackgroundColor = UIColor.Clear,
                    SeparatorStyle = UITableViewCellSeparatorStyle.None,
                    RowHeight = UITableView.AutomaticDimension,
                    EstimatedRowHeight = 18f,
                    KeyboardDismissMode = UIScrollViewKeyboardDismissMode.None,
                    IndicatorStyle = UIScrollViewIndicatorStyle.White,
                    ShowsHorizontalScrollIndicator = false,
                    ContentInset = new UIEdgeInsets(3, 0, 3, 0),
                    Source = new ChatTableSource(_displayedMessages, OnMessageRowTapped)
                };
                _logContainer.AddSubview(_tableView);

                _emptyLabel = new UILabel
                {
                    Text = "Chưa có tin nhắn",
                    TextColor = ColorMutedText.ColorWithAlpha(0.7f),
                    Font = UIFont.ItalicSystemFontOfSize(11.5f),
                    TextAlignment = UITextAlignment.Center,
                    Hidden = true
                };
                _logContainer.AddSubview(_emptyLabel);
            }

            private static UITextField CreateTextField(
                string placeholder,
                string initialText,
                int maxLength,
                UIReturnKeyType returnKeyType,
                UIColor tintColor)
            {
                var tf = new UITextField
                {
                    Text = initialText ?? string.Empty,
                    BorderStyle = UITextBorderStyle.None,
                    BackgroundColor = UIColor.Clear,
                    TextColor = UIColor.White,
                    TintColor = tintColor,
                    AutocorrectionType = UITextAutocorrectionType.No,
                    AutocapitalizationType = UITextAutocapitalizationType.None,
                    SpellCheckingType = UITextSpellCheckingType.No,
                    ClearButtonMode = UITextFieldViewMode.WhileEditing,
                    ReturnKeyType = returnKeyType,
                    EnablesReturnKeyAutomatically = false,
                    ExclusiveTouch = true
                };

                if (!string.IsNullOrEmpty(placeholder))
                {
                    var attrs = new UIStringAttributes
                    {
                        ForegroundColor = UIColor.FromRGB(148, 152, 162)
                    };
                    tf.AttributedPlaceholder = new NSAttributedString(placeholder, attrs.Dictionary);
                }

                if (maxLength > 0)
                {
                    tf.ShouldChangeCharacters = (field, range, replacementString) =>
                    {
                        // Allow active Vietnamese Telex/VNI IME composition before enforcing length limits.
                        if (field.MarkedTextRange != null)
                            return true;

                        string current = field.Text ?? string.Empty;
                        int start = (int)Math.Clamp((long)range.Location, 0L, (long)current.Length);
                        int len = (int)Math.Clamp((long)range.Length, 0L, (long)(current.Length - start));
                        int newLen = current.Length - len + (replacementString?.Length ?? 0);
                        return newLen <= maxLength;
                    };
                }

                return tf;
            }

            private void FocusInitialField(bool focusWhisper)
            {
                UITextField target = (focusWhisper && _activeChannel == MessageType.Whisper)
                    ? _whisperField
                    : _messageField;

                bool became = target.BecomeFirstResponder();
                MoveCaretToEnd(target);

                if (!became)
                {
                    UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
                    {
                        if (_dismissed)
                            return;
                        target.BecomeFirstResponder();
                        MoveCaretToEnd(target);
                    });
                }
            }

            private static void MoveCaretToEnd(UITextField field)
            {
                if (field?.EndOfDocument != null)
                {
                    field.SelectedTextRange = field.GetTextRange(field.EndOfDocument, field.EndOfDocument);
                }
            }

            private void SelectChannel(MessageType channel)
            {
                if (_dismissed)
                    return;

                bool changed = _activeChannel != channel;
                ApplyChannelState(channel, reloadMessages: changed, scrollToBottom: true);
                if (changed)
                {
                    var sess = _session;
                    MuGame.ScheduleOnMainThread(() => sess?.ChannelChanged?.Invoke(channel));
                }

                // Keep focus & keyboard smooth without dismissing.
                if (channel == MessageType.Whisper && string.IsNullOrWhiteSpace(_whisperField.Text))
                {
                    _whisperField.BecomeFirstResponder();
                }
                else if (!_messageField.IsFirstResponder && !_whisperField.IsFirstResponder)
                {
                    _messageField.BecomeFirstResponder();
                }
            }

            private void ApplyChannelState(MessageType channel, bool reloadMessages, bool scrollToBottom)
            {
                _activeChannel = channel;
                bool isWhisper = channel == MessageType.Whisper;

                _whisperContainer.Hidden = !isWhisper;
                _whisperChip.Hidden = isWhisper;
                _whisperChip.SetTitleColor(
                    !string.IsNullOrWhiteSpace(_whisperField.Text) ? ColorWhisper : UIColor.FromRGB(215, 218, 226),
                    UIControlState.Normal);

                var attrs = new UIStringAttributes
                {
                    ForegroundColor = UIColor.FromRGB(148, 152, 162)
                };
                _messageField.AttributedPlaceholder = new NSAttributedString(
                    GetPlaceholderForChannel(channel),
                    attrs.Dictionary);

                for (int i = 0; i < _tabButtons.Count; i++)
                {
                    var (type, btn, bars) = _tabButtons[i];
                    bool active = type == channel;
                    btn.BackgroundColor = active ? ColorTabActiveBg : ColorTabInactiveBg;
                    btn.SetTitleColor(active ? UIColor.White : ColorMutedText, UIControlState.Normal);
                    btn.TitleLabel.Font = UIFont.SystemFontOfSize(
                        11.5f,
                        active ? UIFontWeight.Bold : UIFontWeight.Medium);

                    if (bars != null)
                    {
                        var barColor = active ? UIColor.White : ColorMutedText;
                        for (int b = 0; b < bars.Length; b++)
                            bars[b].BackgroundColor = barColor;
                    }
                }

                UpdateWhisperChipTitle();
                UpdateSendButtonState();
                LayoutInputBar();

                if (reloadMessages)
                {
                    ReloadMessagesForActiveChannel(scrollToBottom);
                }
            }

            private void ReloadMessagesForActiveChannel(bool scrollToBottom)
            {
                _displayedMessages.Clear();
                var list = _session?.ChatLog?.GetMessagesForChannel(_activeChannel);
                if (list != null)
                {
                    int start = Math.Max(0, list.Count - MaxDisplayedMessages);
                    for (int i = start; i < list.Count; i++)
                    {
                        _displayedMessages.Add(list[i]);
                    }
                }

                _emptyLabel.Hidden = _displayedMessages.Count > 0;
                _tableView.ReloadData();
                if (scrollToBottom && _displayedMessages.Count > 0)
                {
                    ScrollTableToBottom(animated: false);
                }
            }

            private void OnGameMessageAdded(ChatMessage msg)
            {
                if (_dismissed || msg == null)
                    return;

                UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
                {
                    if (_dismissed || !ChatLogWindow.MatchesChannelFilter(_activeChannel, msg.Type))
                        return;

                    bool stickToBottom = IsNearBottom();
                    _displayedMessages.Add(msg);
                    if (_displayedMessages.Count > MaxDisplayedMessages)
                    {
                        _displayedMessages.RemoveRange(0, _displayedMessages.Count - MaxDisplayedMessages);
                    }

                    _emptyLabel.Hidden = _displayedMessages.Count > 0;
                    _tableView.ReloadData();
                    if (stickToBottom && _displayedMessages.Count > 0)
                    {
                        ScrollTableToBottom(animated: false);
                    }
                });
            }

            private void OnMessageRowTapped(ChatMessage msg)
            {
                if (_dismissed || !CanWhisperTo(msg, _session?.SelfCharacterName))
                    return;

                string target = msg.SenderID.Trim();
                if (_session.MaxWhisperNameLength > 0 && target.Length > _session.MaxWhisperNameLength)
                    target = target.Substring(0, _session.MaxWhisperNameLength);

                _whisperField.Text = target;
                UpdateWhisperChipTitle();
                var sess = _session;
                MuGame.ScheduleOnMainThread(() => sess?.WhisperTargetChanged?.Invoke(target));

                SelectChannel(MessageType.Whisper);
                _messageField.BecomeFirstResponder();
                MoveCaretToEnd(_messageField);
            }

            private void TrySendCurrentMessage()
            {
                if (_dismissed || _isSending)
                    return;

                // Commit any active Vietnamese IME composition cleanly.
                string rawMsg = (_messageField.Text ?? string.Empty).Normalize(NormalizationForm.FormC).Trim();
                if (string.IsNullOrEmpty(rawMsg))
                    return;

                string rawTarget = (_whisperField.Text ?? string.Empty).Normalize(NormalizationForm.FormC).Trim();
                MessageType channel = _activeChannel;

                if (channel == MessageType.Whisper && string.IsNullOrEmpty(rawTarget))
                {
                    ShowToast("Vui lòng nhập tên người nhận.");
                    _whisperField.BecomeFirstResponder();
                    return;
                }

                if (channel == MessageType.Whisper && Encoding.UTF8.GetByteCount(rawTarget) > _session.MaxWhisperNameLength)
                {
                    ShowToast("Tên nhân vật tối đa 10 ký tự.");
                    _whisperField.BecomeFirstResponder();
                    return;
                }

                if (Encoding.UTF8.GetByteCount(rawMsg) > _session.MaxMessageUtf8Bytes)
                {
                    ShowToast($"Tin nhắn quá dài (tối đa {_session.MaxMessageChars} ký tự).");
                    return;
                }

                _isSending = true;
                UpdateSendButtonState();
                var sess = _session;

                MuGame.ScheduleOnMainThread(() =>
                {
                    ChatSendResult result;
                    try
                    {
                        result = sess.SendRequested != null
                            ? sess.SendRequested(channel, rawMsg, rawTarget)
                            : ChatSendResult.Fail("Chat chưa sẵn sàng.");
                    }
                    catch (Exception ex)
                    {
                        IosStartupDiagnostics.LogException("[ChatFlow] IosChatOverlay.Send", ex);
                        result = ChatSendResult.Fail("Không thể gửi tin nhắn.");
                    }

                    UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
                    {
                        _isSending = false;
                        if (_dismissed)
                            return;

                        if (result.Success)
                        {
                            // End any lingering IME marked text before clearing so ghost Vietnamese syllables cannot reappear.
                            _messageField.UnmarkText();
                            _messageField.Text = string.Empty;
                            HideToast();
                        }
                        else
                        {
                            if (!string.IsNullOrEmpty(result.ErrorMessage))
                                ShowToast(result.ErrorMessage);
                            if (result.FocusWhisperTarget)
                                _whisperField.BecomeFirstResponder();
                        }

                        UpdateSendButtonState();
                    });
                });
            }

            private void UpdateWhisperChipTitle()
            {
                string target = (_whisperField?.Text ?? string.Empty).Trim();
                string title = string.IsNullOrEmpty(target) ? "Whisper" : $"→ {target}";
                _whisperChip?.SetTitle(title, UIControlState.Normal);
            }

            private void UpdateSendButtonState()
            {
                if (_sendButton == null)
                    return;

                bool hasText = !string.IsNullOrWhiteSpace(_messageField?.Text);
                bool enabled = !_isSending && hasText;
                _sendButton.Enabled = enabled;
                _sendButton.Alpha = enabled ? 1f : 0.45f;
            }

            private void ShowToast(string text)
            {
                if (_dismissed || string.IsNullOrEmpty(text))
                    return;

                _toastLabel.Text = text;
                _toastLabel.Hidden = false;
                int version = ++_toastVersion;

                _ = Task.Delay(2200).ContinueWith(_ =>
                {
                    UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
                    {
                        if (!_dismissed && _toastVersion == version)
                        {
                            HideToast();
                        }
                    });
                });
            }

            private void HideToast()
            {
                if (_toastLabel != null)
                    _toastLabel.Hidden = true;
            }

            private bool IsNearBottom()
            {
                if (_tableView == null)
                    return true;
                nfloat contentH = _tableView.ContentSize.Height;
                nfloat visibleH = _tableView.Bounds.Height - _tableView.ContentInset.Top - _tableView.ContentInset.Bottom;
                if (contentH <= visibleH + 12f)
                    return true;
                return _tableView.ContentOffset.Y + visibleH >= contentH - 36f;
            }

            private void ScrollTableToBottom(bool animated)
            {
                int count = _displayedMessages.Count;
                if (count <= 0 || _tableView == null)
                    return;

                _tableView.LayoutIfNeeded();
                var lastIndex = NSIndexPath.FromRowSection(count - 1, 0);
                _tableView.ScrollToRow(lastIndex, UITableViewScrollPosition.Bottom, animated);
            }

            private void HandleKeyboardNotification(NSNotification notification, bool hiding)
            {
                if (_dismissed)
                    return;

                if (hiding)
                {
                    _lastKeyboardFrame = null;
                }
                else if (notification?.UserInfo?[UIKeyboard.FrameEndUserInfoKey] is NSValue rectValue)
                {
                    _lastKeyboardFrame = rectValue.CGRectValue;
                }

                double duration = 0.2d;
                if (notification?.UserInfo?[UIKeyboard.AnimationDurationUserInfoKey] is NSNumber durationNumber)
                {
                    duration = durationNumber.DoubleValue;
                }

                bool stickToBottom = IsNearBottom();
                UIView.Animate(duration, () =>
                {
                    LayoutPanel(_lastKeyboardFrame);
                    _overlay?.LayoutIfNeeded();
                }, () =>
                {
                    if (!_dismissed && stickToBottom && _displayedMessages.Count > 0)
                    {
                        ScrollTableToBottom(animated: false);
                    }
                });
            }

            private void LayoutPanel(CGRect? keyboardScreenFrame)
            {
                if (_overlay == null || _panel == null)
                    return;

                var safe = _overlay.SafeAreaInsets;
                nfloat overlayW = _overlay.Bounds.Width;
                nfloat overlayH = _overlay.Bounds.Height;
                if (overlayW <= 0 || overlayH <= 0)
                    return;

                nfloat left = safe.Left;
                nfloat usableW = overlayW - safe.Left - safe.Right;
                if (usableW < (nfloat)240f)
                {
                    left = 0;
                    usableW = overlayW;
                }

                nfloat bottomOffset = safe.Bottom;
                if (keyboardScreenFrame.HasValue)
                {
                    CGRect kbInWindow = _window.ConvertRectFromWindow(keyboardScreenFrame.Value, null);
                    CGRect kbInOverlay = _overlay.ConvertRectFromView(kbInWindow, _window);
                    nfloat overlap = _overlay.Bounds.Bottom - kbInOverlay.Top;
                    if (overlap > bottomOffset)
                        bottomOffset = overlap;
                }

                // Centered responsive panel matching Ảnh 1 proportions across iPhone SE / Pro / Pro Max / iPad.
                nfloat targetW = (nfloat)Math.Clamp((double)usableW * 0.62, 340.0, 560.0);
                nfloat maxW = usableW - (nfloat)12f;
                nfloat panelW = targetW < maxW ? targetW : maxW;
                if (panelW < (nfloat)220f)
                    panelW = usableW;

                nfloat panelX = left + (usableW - panelW) * (nfloat)0.5f;
                nfloat availableH = overlayH - bottomOffset - safe.Top - (nfloat)8f;
                if (availableH < (nfloat)96f)
                    availableH = (nfloat)96f;

                nfloat inputBarH = (nfloat)38f;
                nfloat tabBarH = (nfloat)28f;
                nfloat dividerH = (nfloat)1f;
                nfloat idealLogH = (nfloat)132f;
                nfloat maxLogH = availableH - inputBarH - tabBarH - dividerH;
                if (maxLogH < (nfloat)30f)
                    maxLogH = (nfloat)30f;

                nfloat logH = idealLogH < maxLogH ? idealLogH : maxLogH;
                nfloat panelH = inputBarH + tabBarH + dividerH + logH;
                nfloat panelY = overlayH - bottomOffset - panelH - (nfloat)4f;
                nfloat minY = safe.Top + (nfloat)4f;
                if (panelY < minY)
                    panelY = minY;

                _panel.Frame = new CGRect(panelX, panelY, panelW, panelH);
                _inputBar.Frame = new CGRect(0, 0, panelW, inputBarH);
                _tabScroll.Frame = new CGRect(0, inputBarH, panelW, tabBarH);
                _tabBottomDivider.Frame = new CGRect(0, inputBarH + tabBarH, panelW, dividerH);
                _logContainer.Frame = new CGRect(0, inputBarH + tabBarH + dividerH, panelW, logH);
                _tableView.Frame = _logContainer.Bounds;
                _emptyLabel.Frame = _logContainer.Bounds;
                _toastLabel.Frame = new CGRect(0, inputBarH + tabBarH + dividerH, panelW, (nfloat)22f);

                LayoutInputBar();
                LayoutTabBar(panelW, tabBarH);
            }

            private void LayoutInputBar()
            {
                if (_inputBar == null)
                    return;

                nfloat w = _inputBar.Bounds.Width;
                nfloat h = _inputBar.Bounds.Height;
                nfloat pad = (nfloat)8f;
                nfloat cancelW = (nfloat)50f;
                nfloat sendW = (nfloat)46f;
                nfloat gap = (nfloat)6f;
                bool isWhisper = _activeChannel == MessageType.Whisper;

                nfloat leftW = isWhisper ? (nfloat)116f : (nfloat)74f;
                if (w < (nfloat)340f)
                    leftW = isWhisper ? (nfloat)96f : (nfloat)62f;

                if (isWhisper)
                {
                    _whisperContainer.Frame = new CGRect(pad, (nfloat)5f, leftW, h - (nfloat)10f);
                    _whisperPrefixLabel.Frame = new CGRect((nfloat)5f, 0, (nfloat)22f, _whisperContainer.Bounds.Height);
                    _whisperField.Frame = new CGRect((nfloat)27f, 0, _whisperContainer.Bounds.Width - (nfloat)31f, _whisperContainer.Bounds.Height);
                }
                else
                {
                    _whisperChip.Frame = new CGRect(pad, 0, leftW, h);
                }

                nfloat divX = pad + leftW + gap;
                _inputDivider.Frame = new CGRect(divX, (nfloat)8f, (nfloat)1f, h - (nfloat)16f);

                nfloat sendX = w - pad - sendW;
                nfloat cancelX = sendX - gap - cancelW;
                nfloat msgX = divX + (nfloat)8f;
                nfloat msgW = cancelX - gap - msgX;
                if (msgW < (nfloat)60f)
                    msgW = (nfloat)60f;

                _messageField.Frame = new CGRect(msgX, 0, msgW, h);
                _cancelButton.Frame = new CGRect(cancelX, 0, cancelW, h);
                _sendButton.Frame = new CGRect(sendX, 0, sendW, h);
            }

            private void LayoutTabBar(nfloat panelW, nfloat tabBarH)
            {
                int count = _tabButtons.Count;
                if (count == 0)
                    return;

                nfloat minTabW = (nfloat)54f;
                nfloat evenTabW = panelW / (nfloat)count;
                nfloat tabW = evenTabW > minTabW ? evenTabW : minTabW;
                nfloat x = 0;

                for (int i = 0; i < count; i++)
                {
                    var (_, btn, bars) = _tabButtons[i];
                    btn.Frame = new CGRect(x, 0, tabW, tabBarH);

                    if (bars != null)
                    {
                        nfloat iconX = tabW - (nfloat)14f;
                        nfloat startY = (tabBarH - (nfloat)9f) * (nfloat)0.5f;
                        for (int b = 0; b < bars.Length; b++)
                        {
                            bars[b].Frame = new CGRect(iconX, startY + b * (nfloat)4f, (nfloat)8f, (nfloat)1.5f);
                        }
                    }

                    x += tabW;
                }

                _tabScroll.ContentSize = new CGSize(x, tabBarH);
                _tabScroll.ScrollEnabled = x > panelW + (nfloat)1f;
            }

            public void Dismiss(string reason)
            {
                if (_dismissed)
                    return;
                _dismissed = true;
                _toastVersion++;

                IosStartupDiagnostics.Log($"[ChatFlow] IosChatOverlay.Dismiss: reason={reason}");

                try
                {
                    if (_session?.ChatLog != null)
                    {
                        _session.ChatLog.MessageAdded -= OnGameMessageAdded;
                    }
                }
                catch { }

                try
                {
                    if (_showObserver != null) { NSNotificationCenter.DefaultCenter.RemoveObserver(_showObserver); _showObserver.Dispose(); _showObserver = null; }
                    if (_changeObserver != null) { NSNotificationCenter.DefaultCenter.RemoveObserver(_changeObserver); _changeObserver.Dispose(); _changeObserver = null; }
                    if (_hideObserver != null) { NSNotificationCenter.DefaultCenter.RemoveObserver(_hideObserver); _hideObserver.Dispose(); _hideObserver = null; }
                }
                catch { }

                // Persist draft & whisper target cleanly on dismiss (never clear history or draft).
                string finalDraft = (_messageField?.Text ?? string.Empty).Normalize(NormalizationForm.FormC);
                string finalTarget = (_whisperField?.Text ?? string.Empty).Normalize(NormalizationForm.FormC);
                var sess = _session;

                try
                {
                    _whisperField?.ResignFirstResponder();
                    _messageField?.ResignFirstResponder();
                }
                catch { }

                try
                {
                    _overlay?.RemoveFromSuperview();
                }
                catch { }

                _onDismissed?.Invoke(this);

                MuGame.ScheduleOnMainThread(() =>
                {
                    sess?.DraftChanged?.Invoke(finalDraft);
                    sess?.WhisperTargetChanged?.Invoke(finalTarget);
                    sess?.Closed?.Invoke();
                });
            }
        }
    }
}
