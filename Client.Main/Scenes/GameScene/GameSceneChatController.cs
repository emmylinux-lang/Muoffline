using System;
using System.Threading.Tasks;
using Client.Main.Controls.UI;
using Client.Main.Models;
using Microsoft.Extensions.Logging;

namespace Client.Main.Scenes
{
    internal sealed class GameSceneChatController
    {
        private readonly GameSceneMapController _mapController;
        private readonly GameSceneDuelController _duelController;
        private readonly ChatLogWindow _chatLog;
        private readonly ILogger _logger;

        public GameSceneChatController(
            GameSceneMapController mapController,
            GameSceneDuelController duelController,
            ChatLogWindow chatLog,
            ILogger logger)
        {
            _mapController = mapController;
            _duelController = duelController;
            _chatLog = chatLog;
            _logger = logger;
        }

        public void OnChatMessageSendRequested(object sender, ChatMessageEventArgs e)
        {
            string msg = e.Message?.Trim() ?? string.Empty;
            if (msg.StartsWith("/") && MuGame.AppSettings?.OfflineMode == true)
            {
                var parts = msg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string cmd = parts.Length > 0 ? parts[0].ToLowerInvariant() : string.Empty;
                int val = parts.Length > 1 && int.TryParse(parts[1], out var parsed) ? parsed : 0;
                var state = MuGame.Network?.GetCharacterState();
                var saveService = MuGame.OfflineSaveService;

                if (state != null)
                {
                    switch (cmd)
                    {
                        case "/str":
                            state.Strength = (ushort)Math.Clamp(val, 0, 65535);
                            Core.Utilities.CharacterStatCalculator.RecalculateDerivedOffline(state);
                            saveService?.RequestAutoSave(state);
                            _chatLog?.AddMessage("System", $"Strength set to {state.Strength}.", MessageType.System);
                            return;
                        case "/agi":
                            state.Agility = (ushort)Math.Clamp(val, 0, 65535);
                            Core.Utilities.CharacterStatCalculator.RecalculateDerivedOffline(state);
                            saveService?.RequestAutoSave(state);
                            _chatLog?.AddMessage("System", $"Agility set to {state.Agility}.", MessageType.System);
                            return;
                        case "/vit":
                            state.Vitality = (ushort)Math.Clamp(val, 0, 65535);
                            Core.Utilities.CharacterStatCalculator.RecalculateDerivedOffline(state);
                            saveService?.RequestAutoSave(state);
                            _chatLog?.AddMessage("System", $"Vitality set to {state.Vitality}.", MessageType.System);
                            return;
                        case "/ene":
                            state.Energy = (ushort)Math.Clamp(val, 0, 65535);
                            Core.Utilities.CharacterStatCalculator.RecalculateDerivedOffline(state);
                            saveService?.RequestAutoSave(state);
                            _chatLog?.AddMessage("System", $"Energy set to {state.Energy}.", MessageType.System);
                            return;
                        case "/cmd":
                            state.Leadership = (ushort)Math.Clamp(val, 0, 65535);
                            Core.Utilities.CharacterStatCalculator.RecalculateDerivedOffline(state);
                            saveService?.RequestAutoSave(state);
                            _chatLog?.AddMessage("System", $"Leadership set to {state.Leadership}.", MessageType.System);
                            return;
                        case "/zen":
                            state.UpdateInventoryZen((uint)Math.Clamp(val, 0, 2000000000));
                            saveService?.RequestAutoSave(state);
                            _chatLog?.AddMessage("System", $"Zen set to {state.InventoryZen}.", MessageType.System);
                            return;
                        case "/reset":
                            state.UpdateLevelAndExperience(1, 0, 100, (ushort)Math.Min(ushort.MaxValue, state.LevelUpPoints + 1000));
                            Core.Utilities.CharacterStatCalculator.RecalculateDerivedOffline(state);
                            saveService?.RequestAutoSave(state, (saveService.Current?.Character?.Resets ?? 0) + 1);
                            _chatLog?.AddMessage("System", "Character reset! Level set to 1.", MessageType.System);
                            return;
                        case "/save":
                            saveService?.SaveNow(state);
                            _chatLog?.AddMessage("System", "Offline progress saved successfully.", MessageType.System);
                            return;
                    }
                }
            }

            if (MuGame.AppSettings?.OfflineMode == true)
            {
                string selfName = MuGame.Network?.GetCharacterState()?.Name ?? "Hero";
                if (e.MessageType == MessageType.Whisper && !string.IsNullOrWhiteSpace(e.Receiver))
                {
                    _chatLog?.AddMessage(e.Receiver, e.Message, MessageType.Whisper, isOutgoing: true);
                }
                else if (e.MessageType == MessageType.GlobalPost)
                {
                    _chatLog?.AddMessage("System", "Global Post (GPost) cần kết nối máy chủ trực tuyến.", MessageType.System);
                }
                else
                {
                    string displayMsg = StripChannelPrefix(e.Message, e.MessageType);
                    if (!string.IsNullOrWhiteSpace(displayMsg))
                    {
                        MessageType localType = e.MessageType is MessageType.Party or MessageType.Guild or MessageType.Union or MessageType.Gens
                            ? e.MessageType
                            : MessageType.Chat;
                        _chatLog?.AddMessage(selfName, displayMsg, localType);
                    }
                }
                return;
            }
            if (_mapController?.IsChangingWorld == true || MuGame.Network == null || !MuGame.Network.IsConnected)
            {
                _chatLog.AddMessage("System", "Cannot send message while disconnected or changing maps.", MessageType.Error);
                return;
            }

            if (e.MessageType != MessageType.Whisper && _duelController?.TryHandleDuelChatCommand(e.Message) == true)
            {
                return;
            }
            if (e.MessageType == MessageType.Whisper)
            {
                string receiver = e.Receiver;
                string message = e.Message;
                if (string.IsNullOrWhiteSpace(receiver) || string.IsNullOrWhiteSpace(message))
                {
                    _chatLog?.AddMessage("System", "Vui lòng nhập tên người nhận và nội dung thì thầm.", MessageType.Error);
                    return;
                }

                Task.Run(async () =>
                {
                    try
                    {
                        bool sent = await MuGame.Network.SendWhisperMessageResultAsync(receiver, message);
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            if (sent)
                                _chatLog?.AddMessage(receiver, message, MessageType.Whisper, isOutgoing: true);
                            else
                                _chatLog?.AddMessage("System", "Không thể gửi tin nhắn thì thầm.", MessageType.Error);
                        });
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogError(ex, "Failed to send whisper message");
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            _chatLog?.AddMessage("System", "Failed to send whisper message.", MessageType.Error);
                        });
                    }
                });
            }
            else
            {
                Task.Run(async () =>
                {
                    try
                    {
                        await MuGame.Network.SendPublicChatMessageAsync(e.Message);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogError(ex, "Failed to send chat message");
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            _chatLog?.AddMessage("System", "Failed to send message.", MessageType.Error);
                        });
                    }
                });
            }
        }

        private static string StripChannelPrefix(string message, MessageType type)
        {
            if (string.IsNullOrEmpty(message))
                return string.Empty;

            return type switch
            {
                MessageType.Union when message.StartsWith("@@", StringComparison.Ordinal) => message[2..].TrimStart(),
                MessageType.Party when message.StartsWith("~", StringComparison.Ordinal) => message[1..].TrimStart(),
                MessageType.Guild when message.StartsWith("@", StringComparison.Ordinal) => message[1..].TrimStart(),
                MessageType.Gens when message.StartsWith("$", StringComparison.Ordinal) => message[1..].TrimStart(),
                MessageType.GlobalPost when message.StartsWith("/post ", StringComparison.OrdinalIgnoreCase) => message[6..].TrimStart(),
                _ => message
            };
        }
    }
}
