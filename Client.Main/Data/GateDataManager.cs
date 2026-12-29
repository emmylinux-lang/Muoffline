using Client.Data.BMD;
using Client.Main.Core.Utilities;
using Client.Main.Models;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace Client.Main.Data
{
    public class GateTeleport
    {
        public ushort Index { get; set; }
        public BMDGate Source { get; set; }
        public BMDGate Target { get; set; }
    }
    public class GateDataManager
    {
        private static GateDataManager _instance;
        public static GateDataManager Instance => _instance ??= new GateDataManager();

        private BMDGate[] _gates;

        private Dictionary<byte, BMDGate[]> _gatesByMap = [];

        public async Task LoadData()
        {
            var reader = new BMDGateReader();
            var gatesPath = Utils.GetActualPath(Path.Combine(Constants.DataPath, "Gate.bmd"));
            var gates = await reader.Load(gatesPath) ?? [];

            // Group gates by map for faster access
            var gatesByMap = gates
                .GroupBy(g => g.Map)
                .ToDictionary(g => g.Key, g => g.ToArray());

            _gates = gates;
            _gatesByMap = gatesByMap;
        }

        public bool TryGetGateByIndex(int gateIndex, out BMDGate gate)
        {
            var gates = _gates;
            if (gates == null || gateIndex < 0 || gateIndex >= gates.Length)
            {
                gate = default;
                return false;
            }
            gate = gates[gateIndex];
            return true;
        }

        public GateTeleport GetTeleport(byte mapId, byte x, byte y)
        {
            var gates = _gates;
            var gatesByMap = _gatesByMap;
            if (gates == null || gates.Length == 0 || gatesByMap == null)
                return null;

            if (!gatesByMap.TryGetValue(mapId, out var gatesInMap) || gatesInMap == null || gatesInMap.Length == 0)
                return null;

            for (int i = 0; i < gatesInMap.Length; i++)
            {
                var sourceGate = gatesInMap[i];
                if (sourceGate.Flag != 1 || x < sourceGate.X1 || x > sourceGate.X2 || y < sourceGate.Y1 || y > sourceGate.Y2)
                    continue;

                if (sourceGate.Target >= gates.Length)
                    return null;

                var index = Array.IndexOf(gates, sourceGate);
                if (index < 0)
                    return null;

                return new GateTeleport
                {
                    Index = (ushort)index,
                    Source = sourceGate,
                    Target = gates[sourceGate.Target]
                };
            }

            return null;
        }
    }
}
