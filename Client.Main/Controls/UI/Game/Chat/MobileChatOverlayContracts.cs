using System;
using Client.Main.Models;

namespace Client.Main.Controls.UI
{
    public readonly struct ChatSendResult
    {
        public bool Success { get; }
        public string ErrorMessage { get; }
        public bool FocusWhisperTarget { get; }

        public ChatSendResult(bool success, string errorMessage = null, bool focusWhisperTarget = false)
        {
            Success = success;
            ErrorMessage = errorMessage;
            FocusWhisperTarget = focusWhisperTarget;
        }

        public static ChatSendResult Ok() => new(true);
        public static ChatSendResult Fail(string errorMessage, bool focusWhisperTarget = false)
            => new(false, errorMessage, focusWhisperTarget);
    }

    /// <summary>
    /// Session bridge passed to a platform-native full chat overlay (e.g., iOS UIKit chat panel).
    /// Backs directly onto the game's single ChatLogWindow and ChatInputBoxControl instance.
    /// </summary>
    public sealed class MobileChatOverlaySession
    {
        public ChatLogWindow ChatLog { get; }
        public MessageType InitialChannel { get; }
        public string InitialDraftText { get; }
        public string InitialWhisperTarget { get; }
        public string SelfCharacterName { get; }
        public bool FocusWhisperTargetOnOpen { get; }
        public int MaxMessageChars { get; }
        public int MaxMessageUtf8Bytes { get; }
        public int MaxWhisperNameLength { get; }

        public Func<MessageType, string, string, ChatSendResult> SendRequested { get; }
        public Action<MessageType> ChannelChanged { get; }
        public Action<string> DraftChanged { get; }
        public Action<string> WhisperTargetChanged { get; }
        public Action Closed { get; }

        public MobileChatOverlaySession(
            ChatLogWindow chatLog,
            MessageType initialChannel,
            string initialDraftText,
            string initialWhisperTarget,
            string selfCharacterName,
            bool focusWhisperTargetOnOpen,
            int maxMessageChars,
            int maxMessageUtf8Bytes,
            int maxWhisperNameLength,
            Func<MessageType, string, string, ChatSendResult> sendRequested,
            Action<MessageType> channelChanged,
            Action<string> draftChanged,
            Action<string> whisperTargetChanged,
            Action closed)
        {
            ChatLog = chatLog ?? throw new ArgumentNullException(nameof(chatLog));
            InitialChannel = initialChannel;
            InitialDraftText = initialDraftText ?? string.Empty;
            InitialWhisperTarget = initialWhisperTarget ?? string.Empty;
            SelfCharacterName = selfCharacterName ?? string.Empty;
            FocusWhisperTargetOnOpen = focusWhisperTargetOnOpen;
            MaxMessageChars = maxMessageChars;
            MaxMessageUtf8Bytes = maxMessageUtf8Bytes;
            MaxWhisperNameLength = maxWhisperNameLength;
            SendRequested = sendRequested;
            ChannelChanged = channelChanged;
            DraftChanged = draftChanged;
            WhisperTargetChanged = whisperTargetChanged;
            Closed = closed;
        }
    }
}
