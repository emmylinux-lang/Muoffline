#nullable enable
using System;
using Client.Main.Controllers;
using Microsoft.Xna.Framework;

namespace Client.Main.Helpers
{
    /// <summary>
    /// Toggleable per-frame movement and camera diagnostic logger.
    /// Disabled by default (zero overhead in normal gameplay).
    /// Enable <see cref="Enabled"/> during device testing to capture dt, position, camera, and delta spikes.
    /// </summary>
    public static class MovementDiagnostics
    {
        /// <summary>
        /// Set to true to emit per-frame movement/camera diagnostics via <see cref="MuGame.DiagnosticLog"/> (or stdout fallback).
        /// </summary>
        public static bool Enabled { get; set; } = false;

        /// <summary>
        /// Minimum frame delta (ms) that flags a timing spike in the diagnostic line.
        /// </summary>
        public static float SpikeThresholdMs { get; set; } = 20f;

        private static bool _hasPrev;
        private static Vector3 _prevPos;
        private static Vector3 _prevCamTarget;

        public static void Reset()
        {
            _hasPrev = false;
            _prevPos = Vector3.Zero;
            _prevCamTarget = Vector3.Zero;
        }

        public static void RecordFrame(
            int frameIndex,
            float dtSeconds,
            Vector3 heroPos,
            Vector3 camTarget,
            float moveSpeed,
            float animSpeed,
            float speedMultiplier,
            float stickMagnitude,
            int currentAction)
        {
            if (!Enabled)
                return;

            float dtMs = dtSeconds * 1000f;
            Vector3 dPos = _hasPrev ? heroPos - _prevPos : Vector3.Zero;
            Vector3 dCam = _hasPrev ? camTarget - _prevCamTarget : Vector3.Zero;
            _prevPos = heroPos;
            _prevCamTarget = camTarget;
            _hasPrev = true;

            float dPosXY = MathF.Sqrt(dPos.X * dPos.X + dPos.Y * dPos.Y);
            float dCamXY = MathF.Sqrt(dCam.X * dCam.X + dCam.Y * dCam.Y);
            float camDiff = MathF.Abs(dPosXY - dCamXY);

            string flags = string.Empty;
            if (dtMs > SpikeThresholdMs)
                flags += " [DT_SPIKE]";
            if (stickMagnitude > 0.05f && dPosXY < 0.01f)
                flags += " [STALL]";
            if (camDiff > 1.0f)
                flags += " [CAM_LAG]";

            double fps = FPSCounter.Instance.FPS_AVG > 0 ? FPSCounter.Instance.FPS_AVG : FPSCounter.Instance.FPS;
            double ups = UPSCounter.Instance.UPS_AVG > 0 ? UPSCounter.Instance.UPS_AVG : UPSCounter.Instance.UPS;

            string line =
                $"[MOVE_DIAG] f={frameIndex} dt={dtMs:F2}ms fps={fps:F1} ups={ups:F1} " +
                $"pos=({heroPos.X:F2},{heroPos.Y:F2},{heroPos.Z:F2}) dPos=({dPos.X:F2},{dPos.Y:F2},{dPos.Z:F2}|{dPosXY:F2}) " +
                $"cam=({camTarget.X:F2},{camTarget.Y:F2},{camTarget.Z:F2}) dCam=({dCam.X:F2},{dCam.Y:F2},{dCam.Z:F2}|{dCamXY:F2}) " +
                $"spd={moveSpeed:F1} anim={animSpeed:F1} mult={speedMultiplier:F2} stick={stickMagnitude:F2} act={currentAction}{flags}";

            var sink = MuGame.DiagnosticLog;
            if (sink != null)
                sink(line);
            else
                Console.WriteLine(line);
        }
    }
}
