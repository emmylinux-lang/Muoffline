#nullable enable
using System;
using System.Globalization;
using System.Text;
using Client.Main.Controllers;
using Microsoft.Xna.Framework;

namespace Client.Main.Helpers
{
    /// <summary>
    /// Toggleable movement and camera diagnostic logger.
    /// Disabled by default (zero overhead in normal gameplay).
    /// When <see cref="Enabled"/> is true, emits a 1-second summary line via <see cref="MuGame.DiagnosticLog"/>
    /// (tiles/sec, joystick magnitude 0-1, average dt, UPS, tile coordinates) without per-frame allocations.
    /// Set <see cref="PerFrameEnabled"/> to true only when capturing individual frame spikes.
    /// </summary>
    public static class MovementDiagnostics
    {
        /// <summary>
        /// Set to true to emit 1-second movement telemetry summaries via <see cref="MuGame.DiagnosticLog"/> (or stdout fallback).
        /// </summary>
        public static bool Enabled { get; set; } = false;

        /// <summary>
        /// Set to true to additionally emit per-frame movement/camera diagnostics (verbose; requires <see cref="Enabled"/>).
        /// </summary>
        public static bool PerFrameEnabled { get; set; } = false;

        /// <summary>
        /// Minimum frame delta (ms) that flags a timing spike in per-frame diagnostic lines.
        /// </summary>
        public static float SpikeThresholdMs { get; set; } = 20f;

        /// <summary>
        /// Most recent 1-second telemetry summary (updated only when <see cref="Enabled"/> is true).
        /// </summary>
        public static string LastSummary { get; private set; } = string.Empty;

        /// <summary>
        /// Compact two-line telemetry summary formatted to fit inside the Options panel.
        /// </summary>
        public static string LastSummaryCompact { get; private set; } = string.Empty;

        private const double SummaryIntervalSeconds = 1.0;

        private static bool _hasPrev;
        private static Vector3 _prevPos;
        private static Vector3 _prevCamTarget;

        private static double _windowSeconds;
        private static double _windowDistUnits;
        private static double _windowStickSum;
        private static int _windowStickFrames;
        private static float _windowStickMax;
        private static int _windowUpdates;
        private static double _windowDtMsSum;
        private static float _windowDtMsMax;
        private static readonly StringBuilder _sb = new(220);

        public static void Reset()
        {
            _hasPrev = false;
            _prevPos = Vector3.Zero;
            _prevCamTarget = Vector3.Zero;
            ResetWindow();
        }

        private static void ResetWindow()
        {
            _windowSeconds = 0.0;
            _windowDistUnits = 0.0;
            _windowStickSum = 0.0;
            _windowStickFrames = 0;
            _windowStickMax = 0f;
            _windowUpdates = 0;
            _windowDtMsSum = 0.0;
            _windowDtMsMax = 0f;
        }

        public static void RecordFrame(
            int frameIndex,
            float dtSeconds,
            Vector3 heroPos,
            Vector3 camTarget,
            float moveSpeed,
            float animSpeed,
            float speedMultiplier,
            float rawStickMagnitude,
            int currentAction,
            bool isInSafeZone = false,
            bool isRunning = false,
            float continuousMoveSeconds = 0f)
        {
            if (!Enabled)
                return;

            if (!_hasPrev)
            {
                _prevPos = heroPos;
                _prevCamTarget = camTarget;
                _hasPrev = true;
                return;
            }

            float safeDt = dtSeconds > 0f ? dtSeconds : 0f;
            float dtMs = safeDt * 1000f;
            Vector3 dPos = heroPos - _prevPos;
            Vector3 dCam = camTarget - _prevCamTarget;
            _prevPos = heroPos;
            _prevCamTarget = camTarget;

            float dPosXY = MathF.Sqrt(dPos.X * dPos.X + dPos.Y * dPos.Y);

            _windowSeconds += safeDt;
            _windowDistUnits += dPosXY;
            _windowUpdates++;
            _windowDtMsSum += dtMs;
            if (dtMs > _windowDtMsMax)
                _windowDtMsMax = dtMs;

            if (rawStickMagnitude > 0.001f)
            {
                _windowStickSum += rawStickMagnitude;
                _windowStickFrames++;
                if (rawStickMagnitude > _windowStickMax)
                    _windowStickMax = rawStickMagnitude;
            }

            if (_windowSeconds >= SummaryIntervalSeconds)
            {
                double invWindow = _windowSeconds > 0.0001 ? 1.0 / _windowSeconds : 0.0;
                double unitsPerSec = _windowDistUnits * invWindow;
                double tilesPerSec = unitsPerSec / Constants.TERRAIN_SCALE;
                double avgDtMs = _windowUpdates > 0 ? _windowDtMsSum / _windowUpdates : 0.0;
                double updatesPerSec = _windowUpdates * invWindow;
                double avgStick = _windowStickFrames > 0 ? _windowStickSum / _windowStickFrames : 0.0;
                int tileX = Math.Clamp((int)(heroPos.X / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
                int tileY = Math.Clamp((int)(heroPos.Y / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
                string zoneTag = isInSafeZone ? "SAFE" : "FIELD";
                string modeTag = isRunning ? "RUN" : "WALK";
                string animName = Enum.IsDefined(typeof(Client.Main.Models.PlayerAction), currentAction)
                    ? ((Client.Main.Models.PlayerAction)currentAction).ToString()
                    : currentAction.ToString(CultureInfo.InvariantCulture);

                _sb.Clear()
                    .Append("[MOVE_STAT] tps=").Append(tilesPerSec.ToString("F2", CultureInfo.InvariantCulture))
                    .Append(" (").Append(unitsPerSec.ToString("F0", CultureInfo.InvariantCulture)).Append("u/s)")
                    .Append(" zone=").Append(zoneTag)
                    .Append(" mode=").Append(modeTag)
                    .Append(" cont=").Append(continuousMoveSeconds.ToString("F2", CultureInfo.InvariantCulture)).Append('s')
                    .Append(" stick=").Append(avgStick.ToString("F2", CultureInfo.InvariantCulture))
                    .Append(" (max=").Append(_windowStickMax.ToString("F2", CultureInfo.InvariantCulture)).Append(')')
                    .Append(" anim=").Append(animName).Append('(').Append(currentAction).Append(')')
                    .Append(" dt=").Append(avgDtMs.ToString("F2", CultureInfo.InvariantCulture))
                    .Append("ms (max=").Append(_windowDtMsMax.ToString("F1", CultureInfo.InvariantCulture)).Append("ms)")
                    .Append(" ups=").Append(updatesPerSec.ToString("F1", CultureInfo.InvariantCulture))
                    .Append(" tile=(").Append(tileX).Append(',').Append(tileY).Append(')')
                    .Append(" spd=").Append(moveSpeed.ToString("F0", CultureInfo.InvariantCulture))
                    .Append(" mult=").Append(Constants.MOVE_SPEED_MULTIPLIER.ToString("F2", CultureInfo.InvariantCulture)).Append('x')
                    .Append(" animSpd=").Append(animSpeed.ToString("F1", CultureInfo.InvariantCulture));

                string summary = _sb.ToString();
                LastSummary = summary;
                _sb.Clear()
                    .Append(tilesPerSec.ToString("F2", CultureInfo.InvariantCulture)).Append(" o/s | ")
                    .Append(isInSafeZone ? "Trong thanh" : "Ngoai thanh").Append(" | ")
                    .Append(isRunning ? "CHAY" : "DI BO").Append(" (")
                    .Append(continuousMoveSeconds.ToString("F1", CultureInfo.InvariantCulture)).Append("s)\n")
                    .Append("stick=").Append(avgStick.ToString("F2", CultureInfo.InvariantCulture))
                    .Append(" | ").Append(animName)
                    .Append(" | tile=(").Append(tileX).Append(',').Append(tileY).Append(')');
                LastSummaryCompact = _sb.ToString();
                Emit(summary);
                ResetWindow();
            }

            if (!PerFrameEnabled)
                return;

            float dCamXY = MathF.Sqrt(dCam.X * dCam.X + dCam.Y * dCam.Y);
            float camDiff = MathF.Abs(dPosXY - dCamXY);

            _sb.Clear()
                .Append("[MOVE_DIAG] f=").Append(frameIndex)
                .Append(" dt=").Append(dtMs.ToString("F2", CultureInfo.InvariantCulture)).Append("ms")
                .Append(" fps=").Append((FPSCounter.Instance.FPS_AVG > 0 ? FPSCounter.Instance.FPS_AVG : FPSCounter.Instance.FPS).ToString("F1", CultureInfo.InvariantCulture))
                .Append(" ups=").Append((UPSCounter.Instance.UPS_AVG > 0 ? UPSCounter.Instance.UPS_AVG : UPSCounter.Instance.UPS).ToString("F1", CultureInfo.InvariantCulture))
                .Append(" zone=").Append(isInSafeZone ? "SAFE" : "FIELD")
                .Append(" mode=").Append(isRunning ? "RUN" : "WALK")
                .Append(" cont=").Append(continuousMoveSeconds.ToString("F2", CultureInfo.InvariantCulture)).Append('s')
                .Append(" pos=(").Append(heroPos.X.ToString("F1", CultureInfo.InvariantCulture)).Append(',').Append(heroPos.Y.ToString("F1", CultureInfo.InvariantCulture)).Append(')')
                .Append(" dPos=").Append(dPosXY.ToString("F2", CultureInfo.InvariantCulture))
                .Append(" dCam=").Append(dCamXY.ToString("F2", CultureInfo.InvariantCulture))
                .Append(" spd=").Append(moveSpeed.ToString("F1", CultureInfo.InvariantCulture))
                .Append(" animSpd=").Append(animSpeed.ToString("F1", CultureInfo.InvariantCulture))
                .Append(" mult=").Append(speedMultiplier.ToString("F2", CultureInfo.InvariantCulture))
                .Append(" stick=").Append(rawStickMagnitude.ToString("F2", CultureInfo.InvariantCulture))
                .Append(" act=").Append(currentAction);

            if (dtMs > SpikeThresholdMs)
                _sb.Append(" [DT_SPIKE]");
            if (rawStickMagnitude > 0.05f && dPosXY < 0.01f)
                _sb.Append(" [STALL]");
            if (camDiff > 1.0f)
                _sb.Append(" [CAM_LAG]");

            Emit(_sb.ToString());
        }

        private static void Emit(string line)
        {
            var sink = MuGame.DiagnosticLog;
            if (sink != null)
                sink(line);
            else
                Console.WriteLine(line);
        }
    }
}
