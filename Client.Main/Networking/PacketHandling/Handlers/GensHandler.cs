using System;
using System.Threading.Tasks;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using GensType = MUnique.OpenMU.Network.Packets.ClientToServer.GensType;

namespace Client.Main.Networking.PacketHandling.Handlers
{
    /// <summary>
    /// Handles OpenMU gameserver membership and dispatches NPC dialogs to Gens or quests.
    /// </summary>
    public class GensHandler : IGamePacketHandler
    {
        private const ushort DuprianNpcNumber = 543;
        private const ushort VanertNpcNumber = 544;

        private readonly ILogger<GensHandler> _logger;
        private readonly NetworkManager _networkManager;

        public GensHandler(ILoggerFactory loggerFactory, NetworkManager networkManager)
        {
            _logger = loggerFactory.CreateLogger<GensHandler>();
            _networkManager = networkManager;
        }

        private GensManager Gens => _networkManager.GetGensManager();

        /// <summary>OpenNpcDialog (0xF9 01): NpcNumber @4 (LE short), gens contribution @8 (LE int).</summary>
        [PacketHandler(0xF9, 0x01)]
        public async Task HandleOpenNpcDialogAsync(Memory<byte> packet)
        {
            if (packet.Length != OpenNpcDialog.Length)
                return;

            OpenNpcDialog dialog = packet;
            GensType gens = dialog.NpcNumber switch
            {
                DuprianNpcNumber => GensType.Duprian,
                VanertNpcNumber => GensType.Vanert,
                _ => GensType.Undefined,
            };
            if (gens != GensType.Undefined)
                MuGame.ScheduleOnMainThread(() => Gens.RaiseNpcDialog(gens));
            else
                await _networkManager.GetCharacterService().SendAvailableQuestsRequestAsync();
        }

        /// <summary>GensJoinResponse (0xF8 02): result @4, gens @5.</summary>
        [PacketHandler(0xF8, 0x02)]
        public Task HandleJoinResponseAsync(Memory<byte> packet)
        {
            if (packet.Length < 6)
                return Task.CompletedTask;

            string text = packet.Span[4] switch
            {
                0 => "You have joined the gens.",
                1 => "You are already a member of a gens.",
                2 => "You left a gens recently. Try again later.",
                3 => "Your level is too low to join a gens.",
                4 => "Your guild belongs to a different gens.",
                5 => "Your guild master is not a member of the gens.",
                6 => "You can't join a gens while in a party.",
                7 => "Members of a guild alliance can't join a gens.",
                var r => $"Joining the gens failed ({r}).",
            };
            MuGame.ScheduleOnMainThread(() => Gens.RaiseResult(text));
            return Task.CompletedTask;
        }

        /// <summary>GensLeaveResponse (0xF8 04): result @4.</summary>
        [PacketHandler(0xF8, 0x04)]
        public Task HandleLeaveResponseAsync(Memory<byte> packet)
        {
            if (packet.Length < 5)
                return Task.CompletedTask;

            string text = packet.Span[4] switch
            {
                0 => "You have left the gens.",
                1 => "You are not a member of a gens.",
                2 => "A guild master can't leave the gens.",
                3 => "You are a member of a different gens than this NPC.",
                var r => $"Leaving the gens failed ({r}).",
            };
            MuGame.ScheduleOnMainThread(() => Gens.RaiseResult(text));
            return Task.CompletedTask;
        }

        /// <summary>GensRewardResponse (0xF8 0A): result @4.</summary>
        [PacketHandler(0xF8, 0x0A)]
        public Task HandleRewardResponseAsync(Memory<byte> packet)
        {
            if (packet.Length < 5)
                return Task.CompletedTask;

            string text = packet.Span[4] switch
            {
                0 => "You received the gens reward.",
                1 => "Rewards are only given out during the reward period.",
                2 => "You are not eligible for a reward.",
                3 => "Your inventory has not enough space for the reward.",
                4 => "You already received the reward.",
                5 => "You are a member of a different gens than this NPC.",
                6 => "You are not a member of a gens.",
                var r => $"Gens reward failed ({r}).",
            };
            MuGame.ScheduleOnMainThread(() => Gens.RaiseResult(text));
            return Task.CompletedTask;
        }

        /// <summary>AssignCharactersToGens (C2 0xF8 05): PlayerCount @5, then 16 byte entries from @6: gens @0,
        /// player id @1 (BE), ranking position @4, rank @8, contribution @12 (LE ints).</summary>
        [PacketHandler(0xF8, 0x05)]
        public Task HandleAssignCharactersToGensAsync(Memory<byte> packet)
        {
            var span = packet.Span;
            if (span.Length < 6)
                return Task.CompletedTask;

            int count = span[5];
            int required = 6 + count * 16;
            if (span.Length < required)
                return Task.CompletedTask;

            for (int i = 0; i < count; i++)
            {
                var entry = span.Slice(6 + i * 16, 16);
                byte gensType = entry[0];
                ushort playerId = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(entry.Slice(1, 2));
                uint rank = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(entry.Slice(8, 4));
                Gens.AssignPlayer((ushort)(playerId & 0x7FFF), (GensType)gensType, rank);
            }
            return Task.CompletedTask;
        }

        /// <summary>GensInfo (0xF8 07): gens @4, ranking position @8, rank @12, contribution @16, missing points for next rank @20 (LE ints).</summary>
        [PacketHandler(0xF8, 0x07)]
        public Task HandleGensInfoAsync(Memory<byte> packet)
        {
            var span = packet.Span;
            if (span.Length < 24)
            {
                _logger.LogWarning("GensInfo packet too short: {Length}", packet.Length);
                return Task.CompletedTask;
            }

            var gens = (GensType)span[4];
            uint position = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8, 4));
            uint rank = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(12, 4));
            uint contribution = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(16, 4));
            uint next = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(20, 4));
            MuGame.ScheduleOnMainThread(() => Gens.SetInfo(gens, position, rank, contribution, next));
            return Task.CompletedTask;
        }
    }
}
