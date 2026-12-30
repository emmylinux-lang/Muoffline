using Microsoft.Extensions.Logging;
using MUnique.OpenMU.Network;
using Client.Main.Networking.PacketHandling;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MUnique.OpenMU.Network.Packets.ClientToServer;
using MUnique.OpenMU.Network.Packets;
using Client.Main.Core.Client;

namespace Client.Main.Networking.Services
{
    public partial class CharacterService
    {
        internal bool UseLegacyChatRoomInvitationFormat { get; init; }
        public bool UseExtendedItemFormat { get; internal init; }
        private object _npcDialog;
        private CharacterState _characterState => MuGame.Network?.GetCharacterState();
        public bool IsNpcDialogOpen => NpcDialog != null;
        internal object NpcDialog => System.Threading.Volatile.Read(ref _npcDialog);
        internal void ResetNpcDialog() => System.Threading.Volatile.Write(ref _npcDialog, null);

        private static string FitField(string value, int maxBytes)
        {
            value ??= string.Empty;
            while (value.Length > 0 && System.Text.Encoding.UTF8.GetByteCount(value) > maxBytes)
                value = value[..^1];
            return value;
        }

        /// <summary>
        /// Output buffer of <paramref name="length"/> bytes, zeroed: the packet structs only write their fields and
        /// the pooled buffer may still hold old data (e.g. OpenMU rejects LetterDeleteRequest unless byte 3 is 0).
        /// </summary>
        private Memory<byte> GetClearedPacketMemory(int length)
        {
            var memory = _connectionManager.Connection.Output.GetMemory(length).Slice(0, length);
            memory.Span.Clear();
            return memory;
        }

        /// <summary>
        /// Sends a guild packet built by <paramref name="write"/>; returns false when it could not be sent.
        /// </summary>
        private async Task<bool> SendSimplePacketAsync(string description, Func<int> write)
        {
            if (!_connectionManager.IsConnected)
            {
                _logger.LogError("Not connected - cannot send {Description}.", description);
                return false;
            }

            try
            {
                await _connectionManager.Connection.SendAsync(write);
                _logger.LogInformation("{Description} sent.", description);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending {Description}.", description);
                return false;
            }
        }

        // ─────────────────────────── Messenger ───────────────────────────

        private int _nextLetterId;

        /// <summary>Asks another character to become a friend (0xC1).</summary>
        public Task<bool> SendFriendAddRequestAsync(string friendName)
            => SendSimplePacketAsync($"friend add request ({friendName})", () =>
            {
                var packet = new FriendAddRequest(GetClearedPacketMemory(FriendAddRequest.Length));
                packet.FriendName = FitField(friendName, 10);
                return FriendAddRequest.Length;
            });

        /// <summary>Answers a friend request (0xC2).</summary>
        public Task<bool> SendFriendAddResponseAsync(bool accepted, string requesterName)
            => SendSimplePacketAsync("friend add response", () =>
            {
                var packet = new FriendAddResponse(GetClearedPacketMemory(FriendAddResponse.Length));
                packet.Accepted = accepted;
                packet.FriendRequesterName = FitField(requesterName, 10);
                return FriendAddResponse.Length;
            });

        /// <summary>Removes a friend from the friend list (0xC3).</summary>
        public Task<bool> SendFriendDeleteAsync(string friendName)
            => SendSimplePacketAsync($"friend delete ({friendName})", () =>
            {
                var packet = new FriendDelete(GetClearedPacketMemory(FriendDelete.Length));
                packet.FriendName = FitField(friendName, 10);
                return FriendDelete.Length;
            });

        /// <summary>Shows the own character online or offline in the friend lists of others (0xC4).</summary>
        public Task<bool> SendSetFriendOnlineStateAsync(bool online)
            => SendSimplePacketAsync("friend online state", () =>
            {
                var packet = new SetFriendOnlineState(GetClearedPacketMemory(SetFriendOnlineState.Length));
                packet.OnlineState = online;
                return SetFriendOnlineState.Length;
            });

        /// <summary>Sends a letter (0xC5). Rotation/animation describe the sender pose shown to the receiver.</summary>
        public Task<bool> SendLetterAsync(string receiver, string title, string message, byte rotation = 0, byte animation = 0)
        {
            uint letterId = (uint)System.Threading.Interlocked.Increment(ref _nextLetterId);
            message ??= string.Empty;
            return SendSimplePacketAsync($"letter to {receiver}", () =>
            {
                int length = LetterSendRequest.GetRequiredSize(message);
                var packet = new LetterSendRequest(GetClearedPacketMemory(length));
                packet.LetterId = letterId;
                packet.Receiver = FitField(receiver, 10);
                packet.Title = FitField(title, 60);
                packet.Rotation = rotation;
                packet.Animation = animation;
                packet.MessageLength = (ushort)System.Text.Encoding.UTF8.GetByteCount(message);
                packet.Message = message;
                return length;
            });
        }

        /// <summary>Requests the text of a letter (0xC7).</summary>
        public Task<bool> SendLetterReadRequestAsync(ushort letterIndex)
            => SendSimplePacketAsync($"letter read ({letterIndex})", () =>
            {
                var packet = new LetterReadRequest(GetClearedPacketMemory(LetterReadRequest.Length));
                packet.LetterIndex = letterIndex;
                return LetterReadRequest.Length;
            });

        /// <summary>Deletes a letter (0xC8).</summary>
        public Task<bool> SendLetterDeleteRequestAsync(ushort letterIndex)
            => SendSimplePacketAsync($"letter delete ({letterIndex})", () =>
            {
                var packet = new LetterDeleteRequest(GetClearedPacketMemory(LetterDeleteRequest.Length));
                packet.LetterIndex = letterIndex;
                return LetterDeleteRequest.Length;
            });

        /// <summary>Opens a chat room with an online friend (0xCA); answered with ChatRoomConnectionInfo.</summary>
        public Task<bool> SendChatRoomCreateRequestAsync(string friendName)
            => SendSimplePacketAsync($"chat room create ({friendName})", () =>
            {
                var packet = new ChatRoomCreateRequest(GetClearedPacketMemory(ChatRoomCreateRequest.Length));
                packet.FriendName = FitField(friendName, 10);
                return ChatRoomCreateRequest.Length;
            });

        /// <summary>Invites another friend into an existing chat room (0xCB).</summary>
        public Task<bool> SendChatRoomInvitationAsync(string friendName, ushort roomId, uint requestId)
            => SendSimplePacketAsync($"chat room invitation ({friendName})", () =>
            {
                const int legacyLength = 19;
                int length = UseLegacyChatRoomInvitationFormat ? legacyLength : ChatRoomInvitationRequest.Length;
                var memory = GetClearedPacketMemory(length);
                var packet = new ChatRoomInvitationRequest(memory);
                packet.FriendName = FitField(friendName, 10);

                if (UseLegacyChatRoomInvitationFormat)
                {
                    BinaryPrimitives.WriteUInt16BigEndian(memory.Span[13..], roomId);
                    BinaryPrimitives.WriteUInt32BigEndian(memory.Span[15..], requestId);
                }
                else
                {
                    packet.RoomId = roomId;
                    packet.RequestId = requestId;
                }

                return length;
            });

        /// <summary>Asks when a mini game opens (0x91): 1 DS, 2 BC, 4 CC, 5 IT, 6 Doppelganger.</summary>
        public Task<bool> SendMiniGameOpeningStateRequestAsync(byte miniGameType, byte eventLevel)
            => SendSimplePacketAsync("mini game opening state request", () =>
            {
                var span = GetClearedPacketMemory(5).Span;
                span[0] = 0xC1; span[1] = 5; span[2] = 0x91; span[3] = miniGameType; span[4] = eventLevel;
                return 5;
            });

        /// <summary>Enters Chaos Castle with the ticket in the given inventory slot (0xAF/0x01).</summary>
        public Task<bool> SendChaosCastleEnterRequestAsync(byte castleLevel, byte ticketSlot)
            => SendSimplePacketAsync("chaos castle enter request", () =>
            {
                var span = GetClearedPacketMemory(6).Span;
                span[0] = 0xC1; span[1] = 6; span[2] = 0xAF; span[3] = 0x01; span[4] = castleLevel; span[5] = ticketSlot;
                return 6;
            });

        /// <summary>Requests level/experience of a Dark Raven (0) or Dark Horse (1) item (0xA9).</summary>
        public Task<bool> SendPetInfoRequestAsync(byte petType, byte storage, byte slot)
            => SendSimplePacketAsync("pet info request", () =>
            {
                var memory = GetClearedPacketMemory(6);
                var span = memory.Span;
                span[0] = 0xC1;
                span[1] = 6;
                span[2] = 0xA9;
                span[3] = petType;
                span[4] = storage;
                span[5] = slot;
                return 6;
            });

        /// <summary>Saves the key configuration on the server (0xF3/0x30), see <see cref="KeyConfiguration"/>.</summary>
        public Task<bool> SendSaveKeyConfigurationAsync(byte[] configuration)
            => SendSimplePacketAsync("key configuration", () =>
            {
                int length = 4 + configuration.Length;
                var memory = GetClearedPacketMemory(length);
                var span = memory.Span;
                span[0] = 0xC1;
                span[1] = (byte)length;
                span[2] = 0xF3;
                span[3] = 0x30;
                configuration.CopyTo(span[4..]);
                return length;
            });

        /// <summary>Requests name and mark of a guild that is not cached yet (0x66).</summary>
        public Task<bool> SendGuildInfoRequestAsync(uint guildId)
            => SendSimplePacketAsync($"guild info request ({guildId})", () =>
            {
                var packet = new GuildInfoRequest(GetClearedPacketMemory(GuildInfoRequest.Length));
                packet.GuildId = guildId;
                return GuildInfoRequest.Length;
            });

        /// <summary>Requests the member list of the own guild (0x52).</summary>
        public Task<bool> SendGuildListRequestAsync()
            => SendSimplePacketAsync("guild list request", () =>
            {
                _ = new GuildListRequest(GetClearedPacketMemory(GuildListRequest.Length));
                return GuildListRequest.Length;
            });

        /// <summary>
        /// Kicks a member (guild master), leaves the guild (own name) or disbands it (guild master, own name) (0x53).
        /// </summary>
        public Task<bool> SendGuildKickPlayerAsync(string playerName, string securityCode)
            => SendSimplePacketAsync("guild kick request", () =>
            {
                securityCode ??= string.Empty;
                int length = GuildKickPlayerRequest.GetRequiredSize(securityCode);
                var packet = new GuildKickPlayerRequest(GetClearedPacketMemory(length));
                packet.PlayerName = FitField(playerName, 10);
                packet.SecurityCode = securityCode;
                return length;
            });

        /// <summary>Answers the guild master NPC dialog: proceed to the creation window or cancel (0x54).</summary>
        public Task<bool> SendGuildMasterAnswerAsync(bool showCreationDialog)
            => SendSimplePacketAsync("guild master answer", () =>
            {
                var packet = new GuildMasterAnswer(GetClearedPacketMemory(GuildMasterAnswer.Length));
                packet.ShowCreationDialog = showCreationDialog;
                return GuildMasterAnswer.Length;
            });

        /// <summary>Creates a guild with the given name and packed 32-byte mark (0x55).</summary>
        public Task<bool> SendGuildCreateAsync(string guildName, byte[] packedMark)
            => SendSimplePacketAsync("guild create request", () =>
            {
                var packet = new GuildCreateRequest(GetClearedPacketMemory(GuildCreateRequest.Length));
                packet.GuildName = FitField(guildName, 8);
                packedMark.AsSpan(0, Math.Min(packedMark.Length, packet.GuildEmblem.Length)).CopyTo(packet.GuildEmblem);
                return GuildCreateRequest.Length;
            });

        /// <summary>Cancels the guild creation window (0x57).</summary>
        public Task<bool> SendCancelGuildCreationAsync()
            => SendSimplePacketAsync("guild creation cancel", () =>
            {
                _ = new CancelGuildCreation(GetClearedPacketMemory(CancelGuildCreation.Length));
                return CancelGuildCreation.Length;
            });

        /// <summary>Starts (<paramref name="pause"/> false) or stops the MU Helper (0xBF 0x51); answered by MuHelperStatusUpdate.</summary>
        public Task<bool> SendMuHelperStatusChangeAsync(bool pause)
            => SendSimplePacketAsync($"MU Helper status change (pause={pause})", () =>
            {
                new MuHelperStatusChangeRequest(GetClearedPacketMemory(MuHelperStatusChangeRequest.Length)).PauseStatus = pause;
                return MuHelperStatusChangeRequest.Length;
            });

        /// <summary>Saves the 257-byte MU Helper configuration (0xAE); the server echoes it with MuHelperConfigurationData.</summary>
        public Task<bool> SendMuHelperSaveDataAsync(byte[] data)
            => SendSimplePacketAsync("MU Helper configuration", () =>
            {
                var packet = new MuHelperSaveDataRequest(GetClearedPacketMemory(MuHelperSaveDataRequest.Length));
                data.AsSpan(0, Math.Min(data.Length, packet.HelperData.Length)).CopyTo(packet.HelperData);
                return MuHelperSaveDataRequest.Length;
            });

        /// <summary>Requests to join a gens at the opened gens NPC (0xF8 01).</summary>
        public Task<bool> SendGensJoinRequestAsync(GensType gens)
            => SendSimplePacketAsync("gens join request", () =>
            {
                new GensJoinRequest(GetClearedPacketMemory(GensJoinRequest.Length)).GensType = gens;
                return GensJoinRequest.Length;
            });

        /// <summary>Requests to leave the gens at the opened gens NPC (0xF8 03).</summary>
        public Task<bool> SendGensLeaveRequestAsync()
            => SendSimplePacketAsync("gens leave request", () =>
            {
                _ = new GensLeaveRequest(GetClearedPacketMemory(GensLeaveRequest.Length));
                return GensLeaveRequest.Length;
            });

        /// <summary>Requests the ranking reward at the opened gens NPC (0xF8 09).</summary>
        public Task<bool> SendGensRewardRequestAsync(GensType gens)
            => SendSimplePacketAsync("gens reward request", () =>
            {
                new GensRewardRequest(GetClearedPacketMemory(GensRewardRequest.Length)).GensType = gens;
                return GensRewardRequest.Length;
            });

        /// <summary>Requests the own gens info (0xF8 0B); OpenMU answers with GensInfo (0xF8 07).</summary>
        public Task<bool> SendGensRankingRequestAsync()
            => SendSimplePacketAsync("gens ranking request", () =>
            {
                _ = new GensRankingRequest(GetClearedPacketMemory(GensRankingRequest.Length));
                return GensRankingRequest.Length;
            });

        /// <summary>Answers a guild war / battle soccer request of another guild master (0x61).</summary>
        public Task<bool> SendGuildWarResponseAsync(bool accepted)
            => SendSimplePacketAsync("guild war response", () =>
            {
                new GuildWarResponse(GetClearedPacketMemory(GuildWarResponse.Length)).Accepted = accepted;
                return GuildWarResponse.Length;
            });

        public const int GuildRelationshipChangeResponseLength = 8;

        /// <summary>Answers an alliance / hostility request (0xE6); type values must echo the request (0xE5).</summary>
        public Task<bool> SendGuildRelationshipChangeResponseAsync(byte relationshipType, byte requestType, bool accepted, ushort targetPlayerId)
            => SendSimplePacketAsync("guild relationship response", () =>
            {
                WriteGuildRelationshipChangeResponse(GetClearedPacketMemory(GuildRelationshipChangeResponseLength).Span,
                    relationshipType, requestType, accepted, targetPlayerId);
                return GuildRelationshipChangeResponseLength;
            });

        /// <summary>
        /// Written by hand: the OpenMU 0.9.8 struct writes TargetPlayerId little endian, the server definition is ShortBigEndian.
        /// </summary>
        public static void WriteGuildRelationshipChangeResponse(Span<byte> packet, byte relationshipType, byte requestType, bool accepted, ushort targetPlayerId)
        {
            packet[0] = 0xC1;
            packet[1] = GuildRelationshipChangeResponseLength;
            packet[2] = 0xE6;
            packet[3] = relationshipType;
            packet[4] = requestType;
            packet[5] = (byte)(accepted ? 1 : 0);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(packet[6..], targetPlayerId);
        }

        public const int GuildRelationshipChangeRequestLength = 7;

        /// <summary>Asks the guild master <paramref name="targetPlayerId"/> (in scope) for an alliance / hostility change (0xE5).</summary>
        public Task<bool> SendGuildRelationshipChangeRequestAsync(byte relationshipType, byte requestType, ushort targetPlayerId)
            => SendSimplePacketAsync("guild relationship request", () =>
            {
                WriteGuildRelationshipChangeRequest(GetClearedPacketMemory(GuildRelationshipChangeRequestLength).Span,
                    relationshipType, requestType, targetPlayerId);
                return GuildRelationshipChangeRequestLength;
            });

        /// <summary>Written by hand for the same reason as the 0xE6 response: TargetPlayerId is ShortBigEndian on the server.</summary>
        public static void WriteGuildRelationshipChangeRequest(Span<byte> packet, byte relationshipType, byte requestType, ushort targetPlayerId)
        {
            packet[0] = 0xC1;
            packet[1] = GuildRelationshipChangeRequestLength;
            packet[2] = 0xE5;
            packet[3] = relationshipType;
            packet[4] = requestType;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(packet[5..], targetPlayerId);
        }

        /// <summary>Requests the guilds of the own alliance (0xE9); answered with AllianceList.</summary>
        public Task<bool> SendAllianceListRequestAsync()
            => SendSimplePacketAsync("alliance list request", () =>
            {
                _ = new RequestAllianceList(GetClearedPacketMemory(RequestAllianceList.Length));
                return RequestAllianceList.Length;
            });

        /// <summary>Removes a guild from the alliance (alliance master), or leaves it with the own guild name (0xEB 0x01).</summary>
        public Task<bool> SendRemoveAllianceGuildAsync(string guildName)
            => SendSimplePacketAsync("remove alliance guild request", () =>
            {
                new RemoveAllianceGuildRequest(GetClearedPacketMemory(RemoveAllianceGuildRequest.Length)).GuildName = FitField(guildName, 8);
                return RemoveAllianceGuildRequest.Length;
            });


        public async Task SendDarkRavenCommandAsync(PetCommandMode commandMode, ushort targetId)
        {
            if (!_connectionManager.IsConnected)
            {
                _logger.LogError("Not connected — cannot send Dark Raven command.");
                return;
            }

            try
            {
                await _connectionManager.Connection.SendPetCommandRequestAsync(
                    PetType.DarkRaven,
                    commandMode,
                    targetId);
                _logger.LogDebug(
                    "Dark Raven command sent: Mode={Mode}, TargetId={TargetId:X4}.",
                    commandMode,
                    targetId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending Dark Raven command {Mode}.", commandMode);
            }
        }

        /// <summary>AvailableQuestsRequest (F6 30): asks the opened quest NPC for its quests, answered by AvailableQuests (F6 0A).</summary>
        public Task<bool> SendAvailableQuestsRequestAsync()
            => SendSimplePacketAsync("AvailableQuestsRequest (F6 30)", () =>
            {
                _ = new AvailableQuestsRequest(GetClearedPacketMemory(AvailableQuestsRequest.Length));
                return AvailableQuestsRequest.Length;
            });

        /// <summary>QuestSelectRequest (F6 0A): the player picked a quest (its starting number) from the NPC quest list.</summary>
        public Task<bool> SendQuestSelectRequestAsync(ushort questNumber, ushort questGroup)
            => SendSimplePacketAsync($"QuestSelectRequest (F6 0A) {questGroup}/{questNumber}", () =>
            {
                var packet = new QuestSelectRequest(GetClearedPacketMemory(QuestSelectRequest.Length));
                packet.QuestNumber = questNumber;
                packet.QuestGroup = questGroup;
                return QuestSelectRequest.Length;
            });

        /// <summary>QuestProceedRequest (F6 0B): accepts or refuses the quest whose starting step is shown.</summary>
        public Task<bool> SendQuestProceedRequestAsync(ushort questNumber, ushort questGroup, bool accept)
            => SendSimplePacketAsync($"QuestProceedRequest (F6 0B) {questGroup}/{questNumber} accept={accept}", () =>
            {
                var packet = new QuestProceedRequest(GetClearedPacketMemory(QuestProceedRequest.Length));
                packet.QuestNumber = questNumber;
                packet.QuestGroup = questGroup;
                packet.ProceedAction = accept
                    ? QuestProceedRequest.QuestProceedAction.AcceptQuest
                    : QuestProceedRequest.QuestProceedAction.RefuseQuest;
                return QuestProceedRequest.Length;
            });

        /// <summary>QuestCompletionRequest (F6 0D): hands in the active quest of the group.</summary>
        public Task<bool> SendQuestCompletionRequestAsync(ushort questNumber, ushort questGroup)
            => SendSimplePacketAsync($"QuestCompletionRequest (F6 0D) {questGroup}/{questNumber}", () =>
            {
                var packet = new QuestCompletionRequest(GetClearedPacketMemory(QuestCompletionRequest.Length));
                packet.QuestNumber = questNumber;
                packet.QuestGroup = questGroup;
                return QuestCompletionRequest.Length;
            });

        // MasterSkillLevelUpdate supplies the authoritative level and remaining points.
        public Task<bool> SendAddMasterSkillPointRequestAsync(ushort skillId)
            => SendSimplePacketAsync($"AddMasterSkillPoint {skillId}", () =>
            {
                var packet = new AddMasterSkillPoint(GetClearedPacketMemory(AddMasterSkillPoint.Length));
                packet.SkillId = skillId;
                return AddMasterSkillPoint.Length;
            });

        /// <summary>ActiveQuestListRequest (F6 1A): OpenMU answers with QuestStateList (F6 1A).</summary>
        public Task<bool> SendActiveQuestListRequestAsync()
            => SendSimplePacketAsync("ActiveQuestListRequest (F6 1A)", () =>
            {
                _ = new ActiveQuestListRequest(GetClearedPacketMemory(ActiveQuestListRequest.Length));
                return ActiveQuestListRequest.Length;
            });

        /// <summary>QuestStateRequest (F6 1B): OpenMU answers with QuestState (F6 1B) if the quest is in progress.</summary>
        public Task<bool> SendQuestStateRequestAsync(ushort questNumber, ushort questGroup)
            => SendSimplePacketAsync($"QuestStateRequest (F6 1B) {questGroup}/{questNumber}", () =>
            {
                var packet = new QuestStateRequest(GetClearedPacketMemory(QuestStateRequest.Length));
                packet.QuestNumber = questNumber;
                packet.QuestGroup = questGroup;
                return QuestStateRequest.Length;
            });

        /// <summary>QuestCancelRequest (F6 0F): OpenMU resets the active quest and answers with QuestCancelled (F6 0F).</summary>
        public Task<bool> SendQuestCancelRequestAsync(ushort questNumber, ushort questGroup)
            => SendSimplePacketAsync($"QuestCancelRequest (F6 0F) {questGroup}/{questNumber}", () =>
            {
                var packet = new QuestCancelRequest(GetClearedPacketMemory(QuestCancelRequest.Length));
                packet.QuestNumber = questNumber;
                packet.QuestGroup = questGroup;
                return QuestCancelRequest.Length;
            });

        public static int WriteLahapJewelMixRequest(Span<byte> span, LahapJewelMixRequest.MixType operation,
            LahapJewelMixRequest.ItemType item, LahapJewelMixRequest.StackSize stackSize, byte unmixSourceSlot)
        {
            _ = new LahapJewelMixRequestRef(span)
            {
                Operation = operation,
                Item = item,
                MixingStackSize = stackSize,
                UnmixingSourceSlot = unmixSourceSlot,
            };
            return LahapJewelMixRequestRef.Length;
        }

        public Task<bool> SendLahapJewelMixRequestAsync(LahapJewelMixRequest.MixType operation,
            LahapJewelMixRequest.ItemType item, LahapJewelMixRequest.StackSize stackSize, byte unmixSourceSlot)
            => IsNpcDialogOpen
                ? SendSimplePacketAsync("Lahap jewel mix", () => WriteLahapJewelMixRequest(
                    GetClearedPacketMemory(LahapJewelMixRequestRef.Length).Span, operation, item, stackSize, unmixSourceSlot))
                : Task.FromResult(false);


        public async Task<bool> SendStorageItemMoveAsync(
            ItemStorageKind fromStorage,
            byte fromSlot,
            ItemStorageKind toStorage,
            byte toSlot,
            TargetProtocolVersion version,
            byte[] itemData)
        {
            var pending = _characterState.PendingStorageMove;
            if (pending != null && (pending.Source != fromStorage || pending.From != fromSlot ||
                pending.Target != toStorage || pending.To != toSlot))
                return false;

            bool queued = false;
            try
            {
                if (!_connectionManager.IsConnected || itemData == null || itemData.Length == 0)
                    return false;
                var connection = _connectionManager.Connection;
                using var outputLock = await connection.OutputLock.LockAsync(CancellationToken.None).ConfigureAwait(false);
                if (!connection.Connected || !ReferenceEquals(connection, _connectionManager.Connection) ||
                    !ReferenceEquals(pending, _characterState.PendingStorageMove))
                    return false;

                // Extended items may themselves be 12-15 bytes. Their length does not select the wire format.
                var output = connection.Output;
                bool extended = version == TargetProtocolVersion.Season6 && UseExtendedItemFormat;
                int length;
                if (fromStorage == ItemStorageKind.PlayerShop || toStorage == ItemStorageKind.PlayerShop)
                    length = PacketBuilder.BuildPlayerShopMovePacket(output, fromSlot, toSlot, extended ? null : itemData, version);
                else if (extended)
                    length = PacketBuilder.BuildItemMoveRequestExtendedPacket(output, fromStorage, fromSlot, toStorage, toSlot);
                else
                    length = PacketBuilder.BuildItemMoveRequestPacket(output, fromStorage, fromSlot, itemData, toStorage, toSlot);

                output.Advance(length);
                queued = true;
                var result = await output.FlushAsync().ConfigureAwait(false);
                if (result.IsCanceled || result.IsCompleted || !connection.Connected)
                    _logger.LogWarning("Storage move delivery uncertain. Waiting for authoritative storage data.");
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending storage item move {FromStore}[{From}] -> {ToStore}[{To}]",
                    fromStorage, fromSlot, toStorage, toSlot);
                return queued;
            }
            finally
            {
                // Once advanced, the output might reach the server even when flushing fails.
                if (!queued && pending != null)
                    _characterState.TryFinishStorageMove(null, 0, null, out _, pending);
            }
        }

        /// <summary>Sends KanturuEnterRequest (0xD1/0x01) from the Gateway Machine dialog.</summary>
        public async Task SendKanturuEnterRequestAsync()
        {
            if (!_connectionManager.IsConnected) return;
            try
            {
                await _connectionManager.Connection.SendAsync(() =>
                {
                    _ = new KanturuEnterRequest(_connectionManager.Connection.Output.GetMemory(KanturuEnterRequest.Length).Slice(0, KanturuEnterRequest.Length));
                    return KanturuEnterRequest.Length;
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending Kanturu enter request.");
            }
        }

        /// <summary>Sends CrywolfChaosRateBenefitRequest (0xBD/0x09); the server answers with the chaos rate benefit of the Crywolf result.</summary>
        public async Task SendCrywolfChaosRateBenefitRequestAsync()
        {
            if (!_connectionManager.IsConnected) return;
            try
            {
                await _connectionManager.Connection.SendAsync(() =>
                {
                    _ = new CrywolfChaosRateBenefitRequest(_connectionManager.Connection.Output.GetMemory(CrywolfChaosRateBenefitRequest.Length).Slice(0, CrywolfChaosRateBenefitRequest.Length));
                    return CrywolfChaosRateBenefitRequest.Length;
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending Crywolf chaos rate benefit request.");
            }
        }

        // Event NPC dialogs. The Write* methods build the packets into a cleared span of the packet length
        // and are public for the offline packet checks.

        /// <summary>DoppelgangerEnterRequest (0xBF/0x0E); slot 0xFF lets the server find the ticket.</summary>
        public static int WriteDoppelgangerEnterRequest(Span<byte> span, byte ticketSlot)
        {
            _ = new DoppelgangerEnterRequestRef(span) { TicketItemSlot = ticketSlot };
            return DoppelgangerEnterRequestRef.Length;
        }

        /// <summary>IllusionTempleEnterRequest (0xBF/0x00) for temple 1-6; slot 0xFF lets the server find the scroll.</summary>
        public static int WriteIllusionTempleEnterRequest(Span<byte> span, byte temple, byte ticketSlot)
        {
            _ = new IllusionTempleEnterRequestRef(span) { MapNumber = temple, ItemSlot = ticketSlot };
            return IllusionTempleEnterRequestRef.Length;
        }

        public const int IllusionTempleSkillRequestLength = 9;

        // The 0.11.0 packet definition omits the opcode. OpenMU reads both IDs in big-endian order.
        public static int WriteIllusionTempleSkillRequest(Span<byte> span, ushort skill, ushort targetId, byte distance)
        {
            span[0] = 0xC1;
            span[1] = IllusionTempleSkillRequestLength;
            span[2] = 0xBF;
            span[3] = 0x02;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(span[4..], skill);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(span[6..], (ushort)(targetId & 0x7FFF));
            span[8] = distance;
            return IllusionTempleSkillRequestLength;
        }

        public static int WriteCrywolfContractRequest(Span<byte> span, ushort altarId)
        {
            _ = new CrywolfContractRequestRef(span) { StatueId = (ushort)(altarId & 0x7FFF) };
            return CrywolfContractRequestRef.Length;
        }

        /// <summary>LuckyCoinCountRequest (0xBF/0x0B).</summary>
        public static int WriteLuckyCoinCountRequest(Span<byte> span)
        {
            _ = new LuckyCoinCountRequestRef(span);
            return LuckyCoinCountRequestRef.Length;
        }

        /// <summary>LuckyCoinRegistrationRequest (0xBF/0x0C): registers one coin of the inventory.</summary>
        public static int WriteLuckyCoinRegistrationRequest(Span<byte> span)
        {
            _ = new LuckyCoinRegistrationRequestRef(span);
            return LuckyCoinRegistrationRequestRef.Length;
        }

        /// <summary>LuckyCoinExchangeRequest (0xBF/0x0D) for 10, 20 or 30 coins.</summary>
        public static int WriteLuckyCoinExchangeRequest(Span<byte> span, uint coinCount)
        {
            _ = new LuckyCoinExchangeRequestRef(span) { CoinCount = coinCount };
            return LuckyCoinExchangeRequestRef.Length;
        }

        /// <summary>EventChipRegistrationRequest (0x95) at the Golden Archer; OpenMU ignores type and item index.</summary>
        public static int WriteEventChipRegistrationRequest(Span<byte> span)
        {
            _ = new EventChipRegistrationRequestRef(span);
            return EventChipRegistrationRequestRef.Length;
        }

        public Task<bool> SendDoppelgangerEnterRequestAsync(byte ticketSlot = 0xFF)
            => SendSimplePacketAsync("doppelganger enter request", () => WriteDoppelgangerEnterRequest(GetClearedPacketMemory(DoppelgangerEnterRequestRef.Length).Span, ticketSlot));

        public Task<bool> SendIllusionTempleEnterRequestAsync(byte temple, byte ticketSlot = 0xFF)
            => SendSimplePacketAsync("illusion temple enter request", () => WriteIllusionTempleEnterRequest(GetClearedPacketMemory(IllusionTempleEnterRequestRef.Length).Span, temple, ticketSlot));

        public Task<bool> SendIllusionTempleSkillRequestAsync(ushort skill, ushort targetId, byte distance)
            => SendSimplePacketAsync("illusion temple skill request", () => WriteIllusionTempleSkillRequest(GetClearedPacketMemory(IllusionTempleSkillRequestLength).Span, skill, targetId, distance));

        public Task<bool> SendLuckyCoinCountRequestAsync()
            => SendSimplePacketAsync("lucky coin count request", () => WriteLuckyCoinCountRequest(GetClearedPacketMemory(LuckyCoinCountRequestRef.Length).Span));

        public Task<bool> SendLuckyCoinRegistrationRequestAsync()
            => SendSimplePacketAsync("lucky coin registration request", () => WriteLuckyCoinRegistrationRequest(GetClearedPacketMemory(LuckyCoinRegistrationRequestRef.Length).Span));

        public Task<bool> SendLuckyCoinExchangeRequestAsync(uint coinCount)
            => SendSimplePacketAsync("lucky coin exchange request", () => WriteLuckyCoinExchangeRequest(GetClearedPacketMemory(LuckyCoinExchangeRequestRef.Length).Span, coinCount));

        public Task<bool> SendEventChipRegistrationRequestAsync()
            => SendSimplePacketAsync("event chip registration request", () => WriteEventChipRegistrationRequest(GetClearedPacketMemory(EventChipRegistrationRequestRef.Length).Span));

        /// <summary>

        /// <summary>
        /// Opens a personal shop with the given store name.
        /// </summary>
        public async Task SendPlayerShopOpenAsync(string storeName)
        {
            if (!_connectionManager.IsConnected)
            {
                _logger.LogError("Not connected - cannot open shop.");
                return;
            }

            _logger.LogInformation("Opening personal shop: {StoreName}", storeName);
            try
            {
                await _connectionManager.Connection.SendAsync(() =>
                {
                    var len = PlayerShopOpen.Length;
                    var packet = new PlayerShopOpen(
                        _connectionManager.Connection.Output.GetMemory(len).Slice(0, len));
                    packet.StoreName = storeName ?? string.Empty;
                    return len;
                });
                _logger.LogInformation("Personal shop open request sent.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error opening personal shop.");
            }
        }

        /// <summary>
        /// Closes the personal shop.
        /// </summary>
        public async Task SendPlayerShopCloseAsync()
        {
            if (!_connectionManager.IsConnected)
            {
                _logger.LogError("Not connected - cannot close shop.");
                return;
            }

            _logger.LogInformation("Closing personal shop.");
            try
            {
                await _connectionManager.Connection.SendAsync(() =>
                {
                    return PacketBuilder.BuildPlayerShopClosePacket(_connectionManager.Connection.Output);
                });
                _logger.LogInformation("Personal shop close request sent.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error closing personal shop.");
            }
        }

        /// <summary>
        /// Sets the price of an item in the personal shop.
        /// </summary>
        public async Task<bool> SendPlayerShopSetItemPriceAsync(byte itemSlot, uint price, ushort? currency = null)
        {
            if (currency is ushort type && (!UseExtendedItemFormat || !PlayerShopCurrency.IsValid(type, price)))
                return false;
            if (!_connectionManager.IsConnected)
            {
                _logger.LogError("Not connected - cannot set shop item price.");
                return false;
            }

            _logger.LogInformation("Setting shop item price: slot={Slot}, price={Price}", itemSlot, price);
            try
            {
                await _connectionManager.Connection.SendAsync(() =>
                {
                    if (currency is ushort payment)
                    {
                        const int size = PlayerShopCurrency.PricePacketLength;
                        PlayerShopCurrency.WritePrice(_connectionManager.Connection.Output.GetMemory(size).Span[..size], itemSlot, payment, price);
                        return size;
                    }

                    var len = PlayerShopSetItemPrice.Length;
                    var packet = new PlayerShopSetItemPrice(
                        _connectionManager.Connection.Output.GetMemory(len).Slice(0, len));
                    packet.ItemSlot = itemSlot;
                    packet.Price = price;
                    return len;
                });
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error setting shop item price.");
                return false;
            }
        }

        public Task<bool> SendPlayerShopMoveAsync(byte fromSlot, byte toSlot, TargetProtocolVersion version, byte[] itemData)
            => fromSlot < 204 && toSlot < 204
                ? Task.FromResult(false)
                : SendStorageItemMoveAsync(fromSlot >= 204 ? ItemStorageKind.PlayerShop : ItemStorageKind.Inventory, fromSlot,
                    toSlot >= 204 ? ItemStorageKind.PlayerShop : ItemStorageKind.Inventory, toSlot, version, itemData);

        /// <summary>
        /// Notifies the server that another player's shop is no longer being viewed.
    }
}
