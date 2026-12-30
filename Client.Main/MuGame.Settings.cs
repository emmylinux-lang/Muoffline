using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Client.Main
{
    public partial class MuGame
    {
        public readonly record struct DrawExceptionSnapshot(
            long Sequence,
            long FrameIndex,
            long ObservedTimestamp,
            string Phase,
            string ExceptionType,
            string Message);

        public readonly record struct SlowFrameSnapshot(
            long Sequence,
            long FrameIndex,
            long ObservedTimestamp,
            double CpuFrameMs,
            double UpdateMs,
            double DrawMs,
            double AllocatedKb,
            double UpdateAllocatedKb,
            double DrawAllocatedKb,
            double ProcessAllocatedKb,
            Controllers.UpdatePassProfiler.Snapshot UpdatePasses,
            Controllers.RenderPassProfiler.Snapshot RenderPasses,
            double LongestObjectUpdateMs,
            string LongestObjectUpdateType,
            string LongestObjectUpdateName,
            ushort LongestObjectUpdateNetworkId);

        public readonly record struct SlowActionSnapshot(
            long Sequence,
            string Name,
            int Priority,
            double DurationMs,
            double QueueMs,
            long ObservedTimestamp);

        public bool IsVSyncEnabled => _graphics?.SynchronizeWithVerticalRetrace ?? false;
        public static DrawExceptionSnapshot LatestDrawException { get; internal set; }
        public static SlowFrameSnapshot LatestSlowFrame => default;
        public static SlowActionSnapshot MainThreadLatestSlowAction => default;
        public static Controllers.FrameProfiler.Snapshot FramePerformance => default;
        public static double LastSimulationAcceptedElapsedMs => 0;
        public static double LastSimulationAccumulationAlpha => 0;
        public static int LastSimulationStepCount => 0;
        public static int MainThreadPendingActions => 0;
        public static int MainThreadProcessedActionsLastFrame => 0;
        public static double MainThreadProcessingMs => 0;
        public static double MainThreadLongestActionMs => 0;
        public static double MainThreadLongestActionQueueMs => 0;
        public static string MainThreadLongestActionName => string.Empty;
        public static bool MainThreadBudgetExceeded => false;
        public static double MainThreadBudgetOverrunMs => 0;

        private static string GetLocalSettingsPath()
        {
#if IOS
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
#else
            string dir = AppContext.BaseDirectory;
#endif
            return Path.Combine(dir, "appsettings.local.json");
        }

        internal static void PersistSettingsSection(string name, JsonObject values)
        {
            if (string.IsNullOrEmpty(name))
                return;

            try
            {
                string path = GetLocalSettingsPath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                JsonObject root = File.Exists(path)
                    ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject()
                    : new JsonObject();

                if (root["MuOnlineSettings"] is not JsonObject muSettings)
                {
                    muSettings = new JsonObject();
                    root["MuOnlineSettings"] = muSettings;
                }

                muSettings[name] = values?.DeepClone();
                File.WriteAllText(path, root.ToJsonString());
            }
            catch (Exception ex)
            {
                DiagnosticException?.Invoke($"PersistSettingsSection({name})", ex);
            }
        }

        internal static JsonObject ReadSettingsSection(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;

            try
            {
                string path = GetLocalSettingsPath();
                if (!File.Exists(path))
                    return null;

                var root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
                return (root?["MuOnlineSettings"] as JsonObject)?[name]?.DeepClone() as JsonObject;
            }
            catch
            {
                return null;
            }
        }

        public static void PersistDisplaySettings(int width, int height, bool isFullScreen, bool isBorderless)
            => PersistDisplaySettings(width, height, isFullScreen);

        public static void PersistRemasteredTextures(bool enabled) { }
        public static void PersistMonsterShadowMode(bool forceMeshShadows) { }
        public static void PersistGraphicsPerformanceCaps(int dynamicLightFps, int animationFps) { }

        internal static bool TryLoadQuickSlotAssignments(
            string characterName,
            out int activeSkillSlot,
            out ushort?[] skillSlots,
            out (byte Group, int Id)?[] potionSlots)
        {
            activeSkillSlot = 0;
            skillSlots = null;
            potionSlots = null;
            return false;
        }

        internal static void PersistQuickSlotAssignments(
            string characterName,
            int activeSkillSlot,
            ushort?[] skillSlots,
            (byte Group, int Id)?[] potionSlots) { }

        public static void ScheduleOnMainThread(Func<Task> asyncAction, string name)
        {
            if (asyncAction == null) return;
            ScheduleOnMainThread(() => _ = asyncAction());
        }
    }
}
