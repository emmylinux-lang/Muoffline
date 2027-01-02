using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace Client.Main.Controls.UI
{
    public class ChatInputBoxControl : UIControl, IUiTexturePreloadable
    {
        // Fields
        public const int CHATBOX_WIDTH = 281;
        public const int CHATBOX_HEIGHT = 47;
        public const int MaxChatMessageChars = 60;
        public const int MaxChatMessageUtf8Bytes = 180; // Safely fits inside C1 255-byte packet with header + prefix for Vietnamese UTF-8.
        public const int MaxWhisperNameLength = 10;     // MU Season 6 fixed 10-byte character name field.

        /// <summary>
        /// Platform handler (e.g., iOS UIKit full chat overlay) invoked when opening chat on mobile.
        /// When null, falls back to the docked ChatInputBoxControl + single-line TextFieldControl keyboard prompt.
        /// </summary>
        public static Action<MobileChatOverlaySession> PlatformChatOverlayHandler { get; set; }

        /// <summary>
        /// Optional platform hook to dismiss any active native full chat overlay (e.g. on scene dispose/logout).
        /// </summary>
        public static Action ClosePlatformChatOverlayHandler { get; set; }

        private const int BUTTON_WIDTH = 27;
        private const int BUTTON_HEIGHT = 26;
        private const int GROUP_SEPARATING_WIDTH = 6;
        private const int INPUT_MESSAGE_TYPE_COUNT = 4;

        // Button X positions
        private const int INPUT_TYPE_START_X = 0;
        private const int BLOCK_WHISPER_START_X = INPUT_MESSAGE_TYPE_COUNT * BUTTON_WIDTH + GROUP_SEPARATING_WIDTH; // 4 * 27 + 6 = 114
        private const int SYSTEM_ON_START_X = BLOCK_WHISPER_START_X + BUTTON_WIDTH; // 114 + 27 = 141
        private const int CHATLOG_ON_START_X = SYSTEM_ON_START_X + BUTTON_WIDTH; // 141 + 27 = 168
        private const int FRAME_ON_START_X = CHATLOG_ON_START_X + BUTTON_WIDTH + GROUP_SEPARATING_WIDTH; // 168 + 27 + 6 = 201
        private const int FRAME_RESIZE_START_X = FRAME_ON_START_X + BUTTON_WIDTH; // 201 + 27 = 228
        private const int TRANSPARENCY_START_X = FRAME_RESIZE_START_X + BUTTON_WIDTH; // 228 + 27 = 255

        private const int MAX_CHAT_HISTORY = 12;
        private const int MAX_WHISPER_HISTORY = 5;

        private static readonly string[] s_typeButtonTextures =
        {
            "Interface/newui_chat_normal_on.jpg",
            "Interface/newui_chat_party_on.jpg",
            "Interface/newui_chat_guild_on.jpg",
            "Interface/newui_chat_gens_on.jpg"
        };

        private static readonly string[] s_toggleButtonTextures =
        {
            "Interface/newui_chat_whisper_on.jpg",
            "Interface/newui_chat_system_on.jpg",
            "Interface/newui_chat_chat_on.jpg",
            "Interface/newui_chat_frame_on.jpg",
            "Interface/newui_chat_btn_size.jpg",
            "Interface/newui_chat_btn_alpha.jpg"
        };

        private static readonly string[] s_baseChatTextures =
        {
            "Interface/newui_chat_back.jpg"
        };

        // Child Controls
        private TextureControl _background;
        private TextFieldControl _chatInput;
        private TextFieldControl _whisperIdInput;
        private SpriteControl[] _typeButtons = new SpriteControl[4]; // Normal, Party, Guild, Gens
        private SpriteControl _whisperToggleButton;
        private SpriteControl _systemToggleButton;
        private SpriteControl _chatLogToggleButton;
        private SpriteControl _frameToggleButton;
        private SpriteControl _sizeButton;
        private SpriteControl _transparencyButton;

        // State
        private InputMessageType _currentInputType = InputMessageType.Chat;
        private MessageType _mobileActiveChannel = MessageType.All;
        private string _mobileDraftText = string.Empty;
        private bool _isChatOverlayOpen;
        private bool _isWhisperLocked = false; // Corresponds to m_bBlockWhisper
        private bool _isWhisperSendMode = true; // Corresponds to m_bWhisperSend (true = show ID box)
        private bool _suppressNextEnter;
        private readonly ChatLogWindow _chatLogWindowRef; // Reference to the chat log

        // History
        private List<string> _chatHistory = new List<string>();
        private List<string> _whisperIdHistory = new List<string>();
        private int _currentChatHistoryIndex = 0;
        private int _currentWhisperHistoryIndex = 0;
        private MessageType finalType;

        // Cooldown for chat messages
        private const long ChatCooldownMs = 1000; // 1 Second
        private long _lastChatTime = 0;

        private readonly ILogger<ChatInputBoxControl> _logger;

        // Properties
        public InputMessageType CurrentInputType => _currentInputType;
        public bool IsWhisperLocked => _isWhisperLocked;
        public bool IsChatOverlayOpen => _isChatOverlayOpen;
        public MessageType MobileActiveChannel => _mobileActiveChannel;

        // Event for sending messages
        public event EventHandler<ChatMessageEventArgs> MessageSendRequested;
        public event Action ChatOverlayStateChanged;

        // Constructors
        public ChatInputBoxControl(ChatLogWindow chatLogWindow, ILoggerFactory loggerFactory)
        {
            if (loggerFactory == null) throw new ArgumentNullException(nameof(loggerFactory));
            _logger = loggerFactory.CreateLogger<ChatInputBoxControl>();

            _chatLogWindowRef = chatLogWindow ?? throw new ArgumentNullException(nameof(chatLogWindow));
            AutoViewSize = false;
            ViewSize = new Point(CHATBOX_WIDTH, CHATBOX_HEIGHT);
            ControlSize = ViewSize;
            Visible = false; // Start hidden.
            Interactive = true; // Needs mouse interaction.
        }

        // Methods
        public IEnumerable<string> GetPreloadTexturePaths()
        {
            foreach (var texture in s_baseChatTextures)
            {
                yield return texture;
            }

            foreach (var texture in s_typeButtonTextures)
            {
                yield return texture;
            }

            foreach (var texture in s_toggleButtonTextures)
            {
                yield return texture;
            }
        }

        public override async Task Load()
        {
            // 1. Background
            _background = new TextureControl
            {
                TexturePath = "Interface/newui_chat_back.jpg",
                BlendState = BlendState.AlphaBlend, // Assuming JPG might need alpha blend if it has a transparency layer, otherwise Opaque.
                ViewSize = ViewSize,
                AutoViewSize = false
            };
            Controls.Add(_background);

            // 2. Text Input Fields
            _chatInput = TextFieldControl.Create();
            _chatInput.X = 72;
            _chatInput.Y = 30;
            _chatInput.ViewSize = new Point(176, 14);
            _chatInput.FontSize = 10f;
            _chatInput.BackgroundColor = Color.Black * 0.1f;
            _chatInput.TextColor = new Color(230, 210, 255);
            _chatInput.Label = "Chat";
            _chatInput.Placeholder = "Enter message";
            _chatInput.MaxLength = MaxChatMessageChars;
            _chatInput.SubmitOnKeyboardConfirm = true;
            _chatInput.MobileKeyboardDismissed += (_, _) =>
            {
                if (Visible && Client.Main.Controls.UI.Mobile.VirtualJoystickControl.IsSupportedPlatform)
                {
                    Hide();
                }
            };

            _whisperIdInput = TextFieldControl.Create();
            _whisperIdInput.X = 5;
            _whisperIdInput.Y = 30;
            _whisperIdInput.ViewSize = new Point(60, 14);
            _whisperIdInput.FontSize = 10f;
            _whisperIdInput.BackgroundColor = Color.Black * 0.1f;
            _whisperIdInput.TextColor = new Color(200, 200, 200, 255);
            _whisperIdInput.Label = "Whisper";
            _whisperIdInput.Placeholder = "Character name";
            _whisperIdInput.MaxLength = MaxWhisperNameLength;
            _whisperIdInput.Visible = false;

            Controls.Add(_chatInput);
            Controls.Add(_whisperIdInput);

            // --- Buttons --------------------------------------------------------------

            // Type Buttons (Normal, Party, Guild, Gens)
            for (int i = 0; i < _typeButtons.Length; i++)
            {
                _typeButtons[i] = CreateButton(INPUT_TYPE_START_X + i * BUTTON_WIDTH, 0,
                                               s_typeButtonTextures[i], $"TypeBtn_{i}");
                int typeIdx = i;
                _typeButtons[i].Click += (s, e) =>
                {
                    SetInputType((InputMessageType)typeIdx);
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
                };
                Controls.Add(_typeButtons[i]);
            }

            // Whisper-Lock
            _whisperToggleButton = CreateButton(BLOCK_WHISPER_START_X, 0,
                                                s_toggleButtonTextures[0], "WhisperToggle");
            _whisperToggleButton.Click += (s, e) =>
            {
                ToggleWhisperLock();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_whisperToggleButton);

            // System-Messages ON/OFF
            _systemToggleButton = CreateButton(SYSTEM_ON_START_X, 0,
                                               s_toggleButtonTextures[1], "SystemToggle");
            _systemToggleButton.Click += (s, e) =>
            {
                ToggleSystemMessages();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_systemToggleButton);

            // Chat-Log ON/OFF
            _chatLogToggleButton = CreateButton(CHATLOG_ON_START_X, 0,
                                                s_toggleButtonTextures[2], "ChatLogToggle");
            _chatLogToggleButton.Click += (s, e) =>
            {
                ToggleChatLogVisibility();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_chatLogToggleButton);

            // Show / hide frame (scrollbar, resize etc.)
            _frameToggleButton = CreateButton(FRAME_ON_START_X, 0,
                                              s_toggleButtonTextures[3], "FrameToggle");
            _frameToggleButton.Click += (s, e) =>
            {
                _chatLogWindowRef.ToggleFrame();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_frameToggleButton);

            // Size-cycle (F4)
            _sizeButton = CreateButton(FRAME_RESIZE_START_X, 0,
                                       s_toggleButtonTextures[4], "SizeButton");
            _sizeButton.Click += (s, e) =>
            {
                _chatLogWindowRef.CycleSize();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_sizeButton);

            // Transparency-cycle
            _transparencyButton = CreateButton(TRANSPARENCY_START_X, 0,
                                               s_toggleButtonTextures[5], "AlphaButton");
            _transparencyButton.Click += (s, e) =>
            {
                _chatLogWindowRef.CycleBackgroundAlpha();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_transparencyButton);

            // Subscribe to EnterKeyPressed event
            _chatInput.EnterKeyPressed += (s, e) =>
            {
                if (_suppressNextEnter)
                {
                    _suppressNextEnter = false; // consume the suppression flag first

                    // If after consuming suppression, the input field is truly empty (and whisper not active or empty)
                    // then this Enter press (which was originally to open the chat) should now close it.
                    if (string.IsNullOrEmpty(_chatInput.Value.Trim()) &&
                        (!_isWhisperSendMode || string.IsNullOrEmpty(_whisperIdInput.Value.Trim())))
                    {
                        Hide();
                        if (Scene != null) Scene.ConsumeKeyboardEnter(); // explicitly consume
                    }
                    // If text was entered after opening and before this Enter, do nothing; suppression worked.
                }
                else
                {
                    // Normal Enter press, not suppressed. Let ProcessEnterKey decide to send or hide.
                    ProcessEnterKey();
                }
            };

            // Load textures for all children.
            await base.Load(); // This initializes children, including loading their textures.

            // Initial visual state update.
            UpdateVisualStates();
        }

        private SpriteControl CreateButton(int x, int y, string texturePath, string name)
        {
            return new SpriteControl
            {
                X = x,
                Y = y,
                TexturePath = texturePath,
                TileWidth = BUTTON_WIDTH,
                TileHeight = BUTTON_HEIGHT,
                ViewSize = new Point(BUTTON_WIDTH, BUTTON_HEIGHT),
                BlendState = BlendState.AlphaBlend, // Use AlphaBlend for JPG/TGA with potential transparency.
                Interactive = true,
                Name = name,
                Visible = false // Start hidden, shown based on parent's state.
            };
        }

        public void Show()
        {
            Visible = true;
            _chatInput.Visible = true;
            _whisperIdInput.Visible = _isWhisperSendMode;

            _suppressNextEnter = !OperatingSystem.IsIOS() && !OperatingSystem.IsAndroid();
            foreach (var btn in GetAllButtons()) btn.Visible = true;

            _chatInput.Value = string.Empty; // Clear text on show.
            _chatInput.Focus();
            if (Scene != null)
                Scene.FocusControl = _chatInput;
            _chatInput.MoveCursorToEnd();

            // Reset history navigation.
            _currentChatHistoryIndex = _chatHistory.Count;
            _currentWhisperHistoryIndex = _whisperIdHistory.Count;

            UpdateVisualStates();

            // Play sound on opening.
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        public void OpenChatKeyboard()
        {
            if (TryOpenMobileChatOverlay())
                return;

#if DEBUG
            MuGame.DiagnosticLog?.Invoke(
                $"[ChatFlow] ChatInputBoxControl.OpenChatKeyboard: " +
                $"chatInputNull={_chatInput == null}, visible={_chatInput?.Visible}, " +
                $"sceneNull={Scene == null}, handlerSet={TextFieldControl.PlatformKeyboardHandler != null}");
#endif

#if DEBUG
            bool opened = _chatInput?.OpenMobileKeyboard() == true;
            MuGame.DiagnosticLog?.Invoke($"[ChatFlow] ChatInputBoxControl.OpenChatKeyboard: OpenMobileKeyboard returned {opened}");
#else
            _ = _chatInput?.OpenMobileKeyboard();
#endif
        }

        /// <summary>
        /// Opens the platform-native full chat overlay (when registered, e.g. iOS UIKit).
        /// Reuses the single ChatLogWindow instance and preserves channel, draft text, and whisper target.
        /// </summary>
        public bool TryOpenMobileChatOverlay(
            MessageType? overrideChannel = null,
            string whisperTarget = null,
            bool focusWhisperTarget = false)
        {
            var handler = PlatformChatOverlayHandler;
            if (handler == null || _chatLogWindowRef == null)
                return false;

            if (overrideChannel.HasValue)
            {
                _mobileActiveChannel = NormalizeOverlayChannel(overrideChannel.Value);
            }

            if (!string.IsNullOrWhiteSpace(whisperTarget))
            {
                string trimmedTarget = whisperTarget.Trim();
                if (trimmedTarget.Length > MaxWhisperNameLength)
                    trimmedTarget = trimmedTarget.Substring(0, MaxWhisperNameLength);
                _whisperIdInput.Value = trimmedTarget;
                _isWhisperSendMode = true;
            }

            // Avoid duplicating visuals on the underlying docked MonoGame controls.
            Visible = false;
            _chatInput.Visible = false;
            _whisperIdInput.Visible = false;
            foreach (var btn in GetAllButtons()) btn.Visible = false;

            if (!_isChatOverlayOpen)
            {
                _isChatOverlayOpen = true;
                _chatLogWindowRef.SuppressVisualsForOverlay = true;
                TextFieldControl.SetExternalMobileKeyboardOpen(true);
                ChatOverlayStateChanged?.Invoke();
            }

            string selfName = MuGame.Network?.GetCharacterState()?.Name ?? string.Empty;
            var session = new MobileChatOverlaySession(
                chatLog: _chatLogWindowRef,
                initialChannel: _mobileActiveChannel,
                initialDraftText: _mobileDraftText,
                initialWhisperTarget: _whisperIdInput?.Value ?? string.Empty,
                selfCharacterName: selfName,
                focusWhisperTargetOnOpen: focusWhisperTarget,
                maxMessageChars: MaxChatMessageChars,
                maxMessageUtf8Bytes: MaxChatMessageUtf8Bytes,
                maxWhisperNameLength: MaxWhisperNameLength,
                sendRequested: SendFromOverlay,
                channelChanged: HandleOverlayChannelChanged,
                draftChanged: draft => _mobileDraftText = draft ?? string.Empty,
                whisperTargetChanged: target =>
                {
                    if (_whisperIdInput != null)
                        _whisperIdInput.Value = (target ?? string.Empty).Normalize(NormalizationForm.FormC);
                },
                closed: HandleOverlayClosed);

            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            handler(session);
            return true;
        }

        public void CloseMobileChatOverlay()
        {
            if (!_isChatOverlayOpen)
                return;

            ClosePlatformChatOverlayHandler?.Invoke();
            HandleOverlayClosed();
        }

        private void HandleOverlayChannelChanged(MessageType channel)
        {
            MessageType normalized = NormalizeOverlayChannel(channel);
            _mobileActiveChannel = normalized;
            _chatLogWindowRef?.ChangeViewType(normalized);

            switch (normalized)
            {
                case MessageType.Party:
                    _currentInputType = InputMessageType.Party;
                    break;
                case MessageType.Guild:
                    _currentInputType = InputMessageType.Guild;
                    break;
                case MessageType.Union:
                    _currentInputType = InputMessageType.Union;
                    break;
                case MessageType.Gens:
                    _currentInputType = InputMessageType.Gens;
                    break;
                case MessageType.GlobalPost:
                    _currentInputType = InputMessageType.GlobalPost;
                    break;
                case MessageType.Chat:
                    _currentInputType = InputMessageType.Chat;
                    break;
            }
        }

        private void HandleOverlayClosed()
        {
            if (!_isChatOverlayOpen)
                return;

            _isChatOverlayOpen = false;
            if (_chatLogWindowRef != null)
            {
                _chatLogWindowRef.SuppressVisualsForOverlay = false;
            }
            TextFieldControl.SetExternalMobileKeyboardOpen(false);
            ChatOverlayStateChanged?.Invoke();
        }

        private static MessageType NormalizeOverlayChannel(MessageType channel)
        {
            return channel switch
            {
                MessageType.All => MessageType.All,
                MessageType.Chat => MessageType.Chat,
                MessageType.GlobalPost => MessageType.GlobalPost,
                MessageType.Party => MessageType.Party,
                MessageType.Guild => MessageType.Guild,
                MessageType.Union => MessageType.Union,
                MessageType.System or MessageType.Error or MessageType.Info or MessageType.GM => MessageType.System,
                MessageType.Whisper => MessageType.Whisper,
                _ => MessageType.All
            };
        }

        internal void EditCommand(string command)
        {
            _whisperIdInput.Value = string.Empty;
            SetInputType(InputMessageType.Chat);
            Show();
            _suppressNextEnter = false;
            _chatInput.Value = command;
            _chatInput.MoveCursorToEnd();
        }

        public void StartWhisperTo(string targetName)
        {
            if (string.IsNullOrWhiteSpace(targetName))
            {
                return;
            }

            string trimmedTarget = targetName.Trim();
            if (trimmedTarget.Length > MaxWhisperNameLength)
                trimmedTarget = trimmedTarget.Substring(0, MaxWhisperNameLength);

            if (PlatformChatOverlayHandler != null)
            {
                TryOpenMobileChatOverlay(
                    overrideChannel: MessageType.Whisper,
                    whisperTarget: trimmedTarget,
                    focusWhisperTarget: false);
                return;
            }

            if (!Visible)
            {
                Show();
            }

            _isWhisperSendMode = true;
            _whisperIdInput.Visible = true;
            _whisperIdInput.Value = trimmedTarget;
            UpdateVisualStates();

            _whisperIdInput.Blur();
            _chatInput.Focus();
            if (Scene != null)
            {
                Scene.FocusControl = _chatInput;
            }
            _chatInput.MoveCursorToEnd();
        }

        public void Hide()
        {
            if (_isChatOverlayOpen)
            {
                CloseMobileChatOverlay();
            }

            Visible = false;
            _chatInput.Visible = false;
            _whisperIdInput.Visible = false;
            foreach (var btn in GetAllButtons()) btn.Visible = false;

            if (Scene?.FocusControl == _chatInput || Scene?.FocusControl == _whisperIdInput)
            {
                Scene.FocusControl = null; // Remove focus.
            }

            // Play sound on closing.
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible) return;

            base.Update(gameTime); // Update children (buttons, text fields).
            HandleKeyboardInput();
            UpdateVisualStates(); // Keep visual state consistent.
        }

        private void HandleKeyboardInput()
        {
            if (!Visible) return;

            var keyboard = MuGame.Instance.Keyboard;
            var prevKeyboard = MuGame.Instance.PrevKeyboard;

            // Handle Enter key FIRST (with suppression of the first Enter after Show) ---
            // This allows Enter to close an empty chat even if the container has focus.
            if (keyboard.IsKeyDown(Keys.Enter) && prevKeyboard.IsKeyUp(Keys.Enter))
            {
                if (_suppressNextEnter)
                {
                    _suppressNextEnter = false;
                }
                else
                {
                    ProcessEnterKey();
                    // After Enter, usually focus is lost or window closes, so further key processing might not be needed.
                    // However, if ProcessEnterKey decided not to close, other keys might still be relevant.
                    // For safety, we can return here if Enter was the action.
                    return;
                }
            }

            // --- Handle Escape key to hide the chat box ---
            if (keyboard.IsKeyDown(Keys.Escape) && prevKeyboard.IsKeyUp(Keys.Escape))
            {
                Hide();
                return;
            }

            // proceed with other inputs only if input fields have focus.
            bool chatFocus = Scene.FocusControl == _chatInput;
            bool whisperFocus = Scene.FocusControl == _whisperIdInput && _whisperIdInput.Visible;

            if (!chatFocus && !whisperFocus) // only proceed if one of the text fields has focus
                return; // neither text field has focus, don't process Tab, Up, Down, F-keys related to chat functionality

            // --- Tab key to switch focus between input fields ---
            if (keyboard.IsKeyDown(Keys.Tab) && prevKeyboard.IsKeyUp(Keys.Tab))
            {
                if (_isWhisperSendMode)
                {
                    if (chatFocus)
                    {
                        _chatInput.Blur();
                        _whisperIdInput.Focus();
                        Scene.FocusControl = _whisperIdInput;
                        _whisperIdInput.MoveCursorToEnd();
                    }
                    else if (whisperFocus)
                    {
                        _whisperIdInput.Blur();
                        _chatInput.Focus();
                        Scene.FocusControl = _chatInput;
                        _chatInput.MoveCursorToEnd();
                    }
                }
            }
            // --- Navigate message history ---
            else if (keyboard.IsKeyDown(Keys.Up) && prevKeyboard.IsKeyUp(Keys.Up))
            {
                NavigateHistory(-1);
            }
            else if (keyboard.IsKeyDown(Keys.Down) && prevKeyboard.IsKeyUp(Keys.Down))
            {
                NavigateHistory(1);
            }
            // --- Toggle whisper mode ---
            else if (keyboard.IsKeyDown(Keys.F3) && prevKeyboard.IsKeyUp(Keys.F3))
            {
                ToggleWhisperSendMode();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            }
            // --- Cycle chat size ---
            else if (keyboard.IsKeyDown(Keys.F4) && prevKeyboard.IsKeyUp(Keys.F4))
            {
                if (_chatLogWindowRef.IsFrameVisible)
                {
                    _chatLogWindowRef.CycleSize();
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                }
            }
            // --- Toggle chat frame ---
            else if (keyboard.IsKeyDown(Keys.F5) && prevKeyboard.IsKeyUp(Keys.F5))
            {
                _chatLogWindowRef.ToggleFrame();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            }
        }

        private static MessageType MapInputTypeToMessageType(InputMessageType inputType)
        {
            return inputType switch
            {
                InputMessageType.Party => MessageType.Party,
                InputMessageType.Guild => MessageType.Guild,
                InputMessageType.Union => MessageType.Union,
                InputMessageType.Gens => MessageType.Gens,
                InputMessageType.GlobalPost => MessageType.GlobalPost,
                _ => MessageType.Chat
            };
        }

        private static bool ResolveOutgoingMessage(
            string rawMessage,
            MessageType baseChannel,
            out MessageType resolvedType,
            out string wireMessage,
            out string errorMessage)
        {
            resolvedType = MessageType.Chat;
            wireMessage = string.Empty;
            errorMessage = null;

            string trimmed = (rawMessage ?? string.Empty).Normalize(NormalizationForm.FormC).Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                return false;
            }

            // Explicit MU protocol prefixes take priority in any channel tab.
            if (trimmed.StartsWith("@@", StringComparison.Ordinal))
            {
                string body = trimmed[2..].Trim();
                if (string.IsNullOrEmpty(body))
                {
                    errorMessage = "Vui lòng nhập nội dung Liên minh.";
                    return false;
                }
                resolvedType = MessageType.Union;
                wireMessage = "@@" + body;
            }
            else if (trimmed.StartsWith("~", StringComparison.Ordinal))
            {
                string body = trimmed[1..].Trim();
                if (string.IsNullOrEmpty(body))
                {
                    errorMessage = "Vui lòng nhập nội dung Nhóm.";
                    return false;
                }
                resolvedType = MessageType.Party;
                wireMessage = "~" + body;
            }
            else if (trimmed.StartsWith("@", StringComparison.Ordinal))
            {
                string body = trimmed[1..].Trim();
                if (string.IsNullOrEmpty(body))
                {
                    errorMessage = "Vui lòng nhập nội dung Guild.";
                    return false;
                }
                resolvedType = MessageType.Guild;
                wireMessage = "@" + body;
            }
            else if (trimmed.StartsWith("$", StringComparison.Ordinal))
            {
                string body = trimmed[1..].Trim();
                if (string.IsNullOrEmpty(body))
                {
                    errorMessage = "Vui lòng nhập nội dung Gens.";
                    return false;
                }
                resolvedType = MessageType.Gens;
                wireMessage = "$" + body;
            }
            else if (trimmed.StartsWith("/post ", StringComparison.OrdinalIgnoreCase))
            {
                string body = trimmed[6..].Trim();
                if (string.IsNullOrEmpty(body))
                {
                    errorMessage = "Vui lòng nhập nội dung Global Post.";
                    return false;
                }
                resolvedType = MessageType.GlobalPost;
                wireMessage = "/post " + body;
            }
            else
            {
                switch (baseChannel)
                {
                    case MessageType.Party:
                        resolvedType = MessageType.Party;
                        wireMessage = "~" + trimmed;
                        break;
                    case MessageType.Guild:
                        resolvedType = MessageType.Guild;
                        wireMessage = "@" + trimmed;
                        break;
                    case MessageType.Union:
                        resolvedType = MessageType.Union;
                        wireMessage = "@@" + trimmed;
                        break;
                    case MessageType.Gens:
                        resolvedType = MessageType.Gens;
                        wireMessage = "$" + trimmed;
                        break;
                    case MessageType.GlobalPost:
                        resolvedType = MessageType.GlobalPost;
                        wireMessage = "/post " + trimmed;
                        break;
                    default:
                        resolvedType = MessageType.Chat;
                        wireMessage = trimmed;
                        break;
                }
            }

            if (wireMessage.Length > MaxChatMessageChars + 6 || Encoding.UTF8.GetByteCount(wireMessage) > MaxChatMessageUtf8Bytes)
            {
                errorMessage = $"Tin nhắn quá dài (tối đa {MaxChatMessageChars} ký tự).";
                return false;
            }

            return true;
        }

        private ChatSendResult SendFromOverlay(MessageType activeChannel, string rawMessage, string rawWhisperTarget)
        {
            string messageText = (rawMessage ?? string.Empty).Normalize(NormalizationForm.FormC).Trim();
            if (string.IsNullOrEmpty(messageText))
            {
                return ChatSendResult.Fail(null);
            }

            long currentTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (currentTime - _lastChatTime < ChatCooldownMs)
            {
                return ChatSendResult.Fail("Gửi quá nhanh, vui lòng chờ một chút.");
            }

            if (messageText.Length > MaxChatMessageChars)
            {
                messageText = messageText.Substring(0, MaxChatMessageChars);
            }

            if (activeChannel == MessageType.Whisper)
            {
                string whisperTarget = (rawWhisperTarget ?? string.Empty).Normalize(NormalizationForm.FormC).Trim();
                if (string.IsNullOrEmpty(whisperTarget))
                {
                    return ChatSendResult.Fail("Vui lòng nhập tên người nhận.", focusWhisperTarget: true);
                }

                if (whisperTarget.Length > MaxWhisperNameLength)
                {
                    whisperTarget = whisperTarget.Substring(0, MaxWhisperNameLength);
                }

                if (Encoding.UTF8.GetByteCount(whisperTarget) > MaxWhisperNameLength)
                {
                    return ChatSendResult.Fail("Tên nhân vật tối đa 10 ký tự.", focusWhisperTarget: true);
                }

                if (Encoding.UTF8.GetByteCount(messageText) > MaxChatMessageUtf8Bytes)
                {
                    return ChatSendResult.Fail($"Tin nhắn quá dài (tối đa {MaxChatMessageChars} ký tự).");
                }

                finalType = MessageType.Whisper;
                if (_whisperIdInput != null)
                    _whisperIdInput.Value = whisperTarget;
                _isWhisperSendMode = true;
                AddWhisperIdHistory(whisperTarget);
                AddChatHistory(messageText);
                _mobileDraftText = string.Empty;
                _lastChatTime = currentTime;

                MessageSendRequested?.Invoke(this, new ChatMessageEventArgs(messageText, MessageType.Whisper, whisperTarget));
                return ChatSendResult.Ok();
            }

            MessageType baseChannel = activeChannel switch
            {
                MessageType.Party => MessageType.Party,
                MessageType.Guild => MessageType.Guild,
                MessageType.Union => MessageType.Union,
                MessageType.Gens => MessageType.Gens,
                MessageType.GlobalPost => MessageType.GlobalPost,
                _ => MessageType.Chat
            };

            if (!ResolveOutgoingMessage(messageText, baseChannel, out MessageType resolvedType, out string wireMessage, out string error))
            {
                return ChatSendResult.Fail(error);
            }

            finalType = resolvedType;
            AddChatHistory(messageText);
            _mobileDraftText = string.Empty;
            _lastChatTime = currentTime;

            MessageSendRequested?.Invoke(this, new ChatMessageEventArgs(wireMessage, resolvedType));
            return ChatSendResult.Ok();
        }

        private void ProcessEnterKey()
        {
            long currentTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (currentTime - _lastChatTime < ChatCooldownMs)
            {
                if (!Visible)
                {
                    Show();
                }
                _logger.LogDebug("Chat cooldown active, message blocked.");
                return;
            }

            string messageText = (_chatInput.Value ?? string.Empty).Normalize(NormalizationForm.FormC).Trim();
            string whisperTarget = (_whisperIdInput.Value ?? string.Empty).Normalize(NormalizationForm.FormC).Trim();

            // If both inputs are empty, just hide/show the box.
            if (string.IsNullOrEmpty(messageText) && (string.IsNullOrEmpty(whisperTarget) || !_isWhisperSendMode))
            {
                if (!Visible)
                {
                    Show();
                }
                else
                {
                    Hide();
                    if (Scene != null) Scene.ConsumeKeyboardEnter();
                }
                return;
            }

            // Only send whisper when on Normal Chat input type and whisper send mode has a target;
            // never hijack Party/Guild/Alliance/Gens/GlobalPost messages!
            if (_currentInputType == InputMessageType.Chat && _isWhisperSendMode && !string.IsNullOrEmpty(whisperTarget))
            {
                if (string.IsNullOrEmpty(messageText))
                {
                    Hide();
                    if (Scene != null) Scene.ConsumeKeyboardEnter();
                    return;
                }
                if (whisperTarget.Length > MaxWhisperNameLength)
                    whisperTarget = whisperTarget.Substring(0, MaxWhisperNameLength);
                finalType = MessageType.Whisper;
                AddWhisperIdHistory(whisperTarget);
                MessageSendRequested?.Invoke(this, new ChatMessageEventArgs(messageText, finalType, whisperTarget));
            }
            else
            {
                if (string.IsNullOrEmpty(messageText))
                {
                    Hide();
                    if (Scene != null) Scene.ConsumeKeyboardEnter();
                    return;
                }

                MessageType baseChannel = MapInputTypeToMessageType(_currentInputType);
                if (!ResolveOutgoingMessage(messageText, baseChannel, out MessageType resolvedType, out string wireMessage, out string error))
                {
                    if (!string.IsNullOrEmpty(error))
                        _chatLogWindowRef?.AddMessage("System", error, MessageType.Error);
                    return;
                }

                finalType = resolvedType;
                MessageSendRequested?.Invoke(this, new ChatMessageEventArgs(wireMessage, resolvedType));
            }

            // Add to chat history (only the message text, not the prefix).
            AddChatHistory(messageText);

            // Clear input and hide AFTER ensuring the send task is initiated.
            _chatInput.Value = "";
            Hide();
            if (Scene != null) Scene.ConsumeKeyboardEnter();

            // Update cooldown timer AFTER successful send attempt initiation.
            _lastChatTime = currentTime;
        }

        private void NavigateHistory(int direction)
        {
            bool chatFocus = Scene.FocusControl == _chatInput;
            bool whisperFocus = Scene.FocusControl == _whisperIdInput && _whisperIdInput.Visible;

            if (chatFocus && _chatHistory.Count > 0)
            {
                _currentChatHistoryIndex = Math.Clamp(_currentChatHistoryIndex + direction, 0, _chatHistory.Count);
                _chatInput.Value = (_currentChatHistoryIndex < _chatHistory.Count) ? _chatHistory[_currentChatHistoryIndex] : "";
                _chatInput.MoveCursorToEnd();
            }
            else if (whisperFocus && _whisperIdHistory.Count > 0)
            {
                _currentWhisperHistoryIndex = Math.Clamp(_currentWhisperHistoryIndex + direction, 0, _whisperIdHistory.Count);
                _whisperIdInput.Value = (_currentWhisperHistoryIndex < _whisperIdHistory.Count) ? _whisperIdHistory[_currentWhisperHistoryIndex] : "";
                _whisperIdInput.MoveCursorToEnd();
            }
        }

        private void AddChatHistory(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            _chatHistory.Remove(text); // Remove duplicates.
            _chatHistory.Add(text);
            if (_chatHistory.Count > MAX_CHAT_HISTORY)
            {
                _chatHistory.RemoveAt(0);
            }
            _currentChatHistoryIndex = _chatHistory.Count; // Reset index to bottom.
        }

        private void AddWhisperIdHistory(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            _whisperIdHistory.Remove(id); // Remove duplicates.
            _whisperIdHistory.Add(id);
            if (_whisperIdHistory.Count > MAX_WHISPER_HISTORY)
            {
                _whisperIdHistory.RemoveAt(0);
            }
            _currentWhisperHistoryIndex = _whisperIdHistory.Count; // Reset index to bottom.
        }

        private void SetInputType(InputMessageType type)
        {
            if (_currentInputType != type)
            {
                _currentInputType = type;
                UpdateVisualStates();
                Console.WriteLine($"[Chat] Input type set to: {type}");
            }
        }

        private void ToggleWhisperLock()
        {
            _isWhisperLocked = !_isWhisperLocked;
            UpdateVisualStates();
            Console.WriteLine($"[Chat] Whisper Lock: {_isWhisperLocked}");
        }

        private void ToggleWhisperSendMode()
        {
            _isWhisperSendMode = !_isWhisperSendMode;
            _whisperIdInput.Visible = _isWhisperSendMode;

            if (_isWhisperSendMode && Visible)
            {
                _chatInput.Blur();
                _whisperIdInput.Focus();
                Scene.FocusControl = _whisperIdInput;
                _whisperIdInput.MoveCursorToEnd();
            }
            else if (!_isWhisperSendMode && Visible)
            {
                _whisperIdInput.Blur();
                _chatInput.Focus();
                Scene.FocusControl = _chatInput;
                _chatInput.MoveCursorToEnd();
            }
            Console.WriteLine($"[Chat] Whisper Send Mode: {_isWhisperSendMode}");
        }

        private void ToggleSystemMessages()
        {
            // This state is managed by ChatLogWindow, but we keep the button visual update.
            bool newState = !_chatLogWindowRef.IsSysMsgVisible;
            _chatLogWindowRef.ShowSystemMessages(newState);
            UpdateVisualStates();
            Console.WriteLine($"[Chat] System Messages Visible: {newState}");
        }

        private void ToggleChatLogVisibility()
        {
            // This state is managed by ChatLogWindow.
            bool newState = !_chatLogWindowRef.IsChatLogVisible;
            _chatLogWindowRef.ShowChatLogMessages(newState);
            UpdateVisualStates();
            Console.WriteLine($"[Chat] Chat Log Visible: {newState}");
        }

        private void UpdateVisualStates()
        {
            if (!Visible) return;

            for (int i = 0; i < _typeButtons.Length; i++)
                _typeButtons[i].Visible = true;

            _whisperToggleButton.Visible = true;
            _systemToggleButton.Visible = true;
            _chatLogToggleButton.Visible = true;
            _frameToggleButton.Visible = true;

            bool showFrameButtons = _chatLogWindowRef.IsFrameVisible;
            _sizeButton.Visible = showFrameButtons;
            _transparencyButton.Visible = showFrameButtons;

            _whisperIdInput.Visible = _isWhisperSendMode;
        }

        // Helper to get all buttons for visibility toggling.
        private IEnumerable<SpriteControl> GetAllButtons()
        {
            foreach (var btn in _typeButtons) yield return btn;
            yield return _whisperToggleButton;
            yield return _systemToggleButton;
            yield return _chatLogToggleButton;
            yield return _frameToggleButton;
            yield return _sizeButton;
            yield return _transparencyButton;
        }

        private static Texture2D _mobilePanelTex;
        private static Texture2D _mobileBtnTex;
        private static GraphicsDevice _mobileTexDevice;
        private static readonly string[] s_mobileBtnGlyphs = { "Chung", "Nhóm", "Guild", "Gens", "Mật", "HT", "Chat", "Khung", "Cỡ", "Mờ" };

        private static void EnsureMobileTextures(GraphicsDevice gd)
        {
            if (gd == null || gd.IsDisposed)
                return;

            if (_mobileTexDevice == gd &&
                _mobilePanelTex != null && !_mobilePanelTex.IsDisposed &&
                _mobileBtnTex != null && !_mobileBtnTex.IsDisposed)
            {
                return;
            }

            _mobilePanelTex?.Dispose();
            _mobileBtnTex?.Dispose();
            _mobilePanelTex = Client.Main.Controls.UI.Mobile.MobileHudTheme.CreateRoundedRectTexture(gd, 128, 48, 8f);
            _mobileBtnTex = Client.Main.Controls.UI.Mobile.MobileHudTheme.CreateRoundedRectTexture(gd, 32, 32, 6f);
            _mobileTexDevice = gd;
        }

        private static void DrawDisabledOverlay(SpriteControl btn)
        {
            var sb = GraphicsManager.Instance.Sprite;
            sb.Draw(GraphicsManager.Instance.Pixel, btn.DisplayRectangle, Color.Black * 0.55f);
        }

        private void DrawMobileToolbar(GameTime gameTime, SpriteBatch sb, Texture2D pixel, SpriteFont font)
        {
            Rectangle frame = DisplayRectangle;
            if (_mobilePanelTex != null)
                sb.Draw(_mobilePanelTex, frame, Client.Main.Controls.UI.Mobile.MobileHudTheme.PanelBg);
            else
                sb.Draw(pixel, frame, Client.Main.Controls.UI.Mobile.MobileHudTheme.PanelBg);

            // Draw rounded flat toolbar buttons with gold highlight for active states.
            int idx = 0;
            foreach (var btn in GetAllButtons())
            {
                if (btn == null || !btn.Visible)
                {
                    idx++;
                    continue;
                }

                bool active = idx switch
                {
                    0 => _currentInputType == InputMessageType.Chat,
                    1 => _currentInputType == InputMessageType.Party,
                    2 => _currentInputType == InputMessageType.Guild,
                    3 => _currentInputType == InputMessageType.Gens,
                    4 => _isWhisperLocked,
                    5 => _chatLogWindowRef.IsSysMsgVisible,
                    6 => _chatLogWindowRef.IsChatLogVisible,
                    7 => _chatLogWindowRef.IsFrameVisible,
                    _ => false
                };

                Rectangle r = btn.DisplayRectangle;
                var inset = new Rectangle(r.X + 1, r.Y + 1, Math.Max(4, r.Width - 2), Math.Max(4, r.Height - 2));
                Color bg = active
                    ? Client.Main.Controls.UI.Mobile.MobileHudTheme.PanelBgActive
                    : Client.Main.Controls.UI.Mobile.MobileHudTheme.ChatInputFieldBg;
                Color fg = active
                    ? Client.Main.Controls.UI.Mobile.MobileHudTheme.GoldText
                    : Client.Main.Controls.UI.Mobile.MobileHudTheme.MutedGray;

                if (_mobileBtnTex != null)
                    sb.Draw(_mobileBtnTex, inset, bg);
                else
                    sb.Draw(pixel, inset, bg);

                if (font != null && (uint)idx < (uint)s_mobileBtnGlyphs.Length)
                {
                    string glyph = s_mobileBtnGlyphs[idx];
                    Vector2 raw = font.MeasureString(glyph);
                    float maxW = MathF.Max(6f, inset.Width - 4f);
                    float maxH = MathF.Max(6f, inset.Height - 4f);
                    float scale = 0.36f;
                    if (raw.X * scale > maxW && raw.X > 0f)
                        scale *= maxW / (raw.X * scale);
                    if (raw.Y * scale > maxH && raw.Y > 0f)
                        scale *= maxH / (raw.Y * scale);
                    Vector2 sz = raw * scale;
                    Vector2 pos = new(inset.X + (inset.Width - sz.X) * 0.5f, inset.Y + (inset.Height - sz.Y) * 0.5f);
                    sb.DrawString(font, glyph, pos, fg, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                }

                idx++;
            }

            // Rounded input field backdrops + subtle gold bottom line when focused.
            if (_chatInput != null && _chatInput.Visible)
            {
                Rectangle ci = _chatInput.DisplayRectangle;
                if (_mobileBtnTex != null)
                    sb.Draw(_mobileBtnTex, ci, Client.Main.Controls.UI.Mobile.MobileHudTheme.ChatInputFieldBg);
                else
                    sb.Draw(pixel, ci, Client.Main.Controls.UI.Mobile.MobileHudTheme.ChatInputFieldBg);
                if (Scene?.FocusControl == _chatInput)
                    sb.Draw(pixel, new Rectangle(ci.X + 2, ci.Bottom - 1, Math.Max(1, ci.Width - 4), 1), Client.Main.Controls.UI.Mobile.MobileHudTheme.GoldText);
                _chatInput.Draw(gameTime);
            }

            if (_whisperIdInput != null && _whisperIdInput.Visible)
            {
                Rectangle wi = _whisperIdInput.DisplayRectangle;
                if (_mobileBtnTex != null)
                    sb.Draw(_mobileBtnTex, wi, Client.Main.Controls.UI.Mobile.MobileHudTheme.ChatInputFieldBg);
                else
                    sb.Draw(pixel, wi, Client.Main.Controls.UI.Mobile.MobileHudTheme.ChatInputFieldBg);
                if (Scene?.FocusControl == _whisperIdInput)
                    sb.Draw(pixel, new Rectangle(wi.X + 2, wi.Bottom - 1, Math.Max(1, wi.Width - 4), 1), Client.Main.Controls.UI.Mobile.MobileHudTheme.GoldText);
                _whisperIdInput.Draw(gameTime);
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            var sb = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            if (Client.Main.Controls.UI.Mobile.VirtualJoystickControl.IsSupportedPlatform)
            {
                EnsureMobileTextures(GraphicsManager.Instance.GraphicsDevice);
                DrawMobileToolbar(gameTime, sb, pixel, GraphicsManager.Instance.Font);
                return;
            }

            base.Draw(gameTime);

            for (int i = 0; i < _typeButtons.Length; i++)
            {
                if (i != (int)_currentInputType)
                    DrawDisabledOverlay(_typeButtons[i]);
            }

            if (!_isWhisperLocked) DrawDisabledOverlay(_whisperToggleButton);
            if (!_chatLogWindowRef.IsSysMsgVisible) DrawDisabledOverlay(_systemToggleButton);
            if (!_chatLogWindowRef.IsChatLogVisible) DrawDisabledOverlay(_chatLogToggleButton);
            if (!_chatLogWindowRef.IsFrameVisible) DrawDisabledOverlay(_frameToggleButton);

            if (!_isWhisperSendMode && _whisperIdInput != null)
            {
                sb.Draw(
                    pixel,
                    _whisperIdInput.DisplayRectangle,
                    Color.Black * 0.5f);
            }
        }

        public override bool OnClick()
        {
            // If the main chat input box area is clicked (not a button within it),
            // and it's visible, set focus to the chat input field.
            if (Visible && _chatInput != null && _chatInput.Visible)
            {
                _chatInput.Focus(); // this will also set Scene.FocusControl
            }
            return base.OnClick(); // allow base to fire Click event if any subscribers
        }
    }
}
