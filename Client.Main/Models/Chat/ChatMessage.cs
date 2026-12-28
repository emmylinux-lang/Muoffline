using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;

namespace Client.Main.Models
{
    public class ChatMessage
    {
        public string SenderID { get; }
        public string Text { get; }
        public MessageType Type { get; }
        public bool IsOutgoing { get; }
        public DateTime Timestamp { get; }

        public string DisplayText { get; private set; }
        public string PrefixText { get; private set; } = string.Empty;

        public ChatMessage(string senderId, string text, MessageType type, bool isOutgoing = false)
        {
            SenderID = senderId ?? string.Empty;
            Text = text ?? string.Empty;
            Type = type;
            IsOutgoing = isOutgoing;
            Timestamp = DateTime.UtcNow;
            UpdateDisplayText();
        }

        public void UpdateDisplayText()
        {
            switch (Type)
            {
                case MessageType.System:
                    PrefixText = "[Hệ thống] ";
                    DisplayText = string.IsNullOrEmpty(SenderID) || string.Equals(SenderID, "System", StringComparison.OrdinalIgnoreCase)
                        ? $"{PrefixText}{Text}"
                        : $"{PrefixText}{SenderID}: {Text}";
                    break;

                case MessageType.Whisper:
                    if (!string.IsNullOrEmpty(SenderID))
                    {
                        PrefixText = IsOutgoing ? $"[Thì thầm] Đến {SenderID}: " : $"[Thì thầm] Từ {SenderID}: ";
                        DisplayText = $"{PrefixText}{Text}";
                    }
                    else
                    {
                        PrefixText = "[Thì thầm] ";
                        DisplayText = $"{PrefixText}{Text}";
                    }
                    break;

                case MessageType.Party:
                    PrefixText = string.IsNullOrEmpty(SenderID) ? "[Nhóm] " : $"[Nhóm] {SenderID}: ";
                    DisplayText = $"{PrefixText}{Text}";
                    break;

                case MessageType.Guild:
                    PrefixText = string.IsNullOrEmpty(SenderID) ? "[Guild] " : $"[Guild] {SenderID}: ";
                    DisplayText = $"{PrefixText}{Text}";
                    break;

                case MessageType.Union:
                    PrefixText = string.IsNullOrEmpty(SenderID) ? "[Liên minh] " : $"[Liên minh] {SenderID}: ";
                    DisplayText = $"{PrefixText}{Text}";
                    break;

                case MessageType.Gens:
                    PrefixText = string.IsNullOrEmpty(SenderID) ? "[Gens] " : $"[Gens] {SenderID}: ";
                    DisplayText = $"{PrefixText}{Text}";
                    break;

                case MessageType.GlobalPost:
                    PrefixText = string.IsNullOrEmpty(SenderID) ? "[GPost] " : $"[GPost] {SenderID}: ";
                    DisplayText = $"{PrefixText}{Text}";
                    break;

                default:
                    if (!string.IsNullOrEmpty(SenderID))
                    {
                        PrefixText = $"{SenderID} : ";
                        DisplayText = $"{PrefixText}{Text}";
                    }
                    else
                    {
                        PrefixText = string.Empty;
                        DisplayText = Text;
                    }
                    break;
            }
        }

        public Vector2 Measure(SpriteFont font, float scale)
        {
            if (font != null && !string.IsNullOrEmpty(DisplayText))
            {
                return font.MeasureString(DisplayText) * scale;
            }
            return Vector2.Zero;
        }
    }

    public class ChatMessageEventArgs : EventArgs
    {
        public string Message { get; }
        public string Receiver { get; } // Null for public/group messages
        public MessageType MessageType { get; }

        public ChatMessageEventArgs(string message, MessageType type, string receiver = null)
        {
            Message = message;
            MessageType = type;
            Receiver = receiver;
        }
    }
}