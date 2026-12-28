using System;
using Microsoft.Xna.Framework;

namespace Client.Main
{
    /// <summary>
    /// Single source of truth for MU Online movement speeds, OpenMU step delays,
    /// and binary (direction-only) virtual joystick thresholds.
    ///
    /// Verified sources:
    /// 1. Repo baseline:
    ///    - Client.Main/Constants.cs (MOVE_SPEED = 300f = 12 * 25 FPS)
    ///    - Client.Main/Objects/Player/PlayerObject.cs (BaseWalkSpeedUnits = 12f, BaseRunSpeedUnits = 15f,
    ///      WingFastSpeedUnits = 16f, DarkHorseSpeedUnits = 17f, Fenrir 15/16/17/19f, Quickness = 20f)
    ///    - Regression removed: commit 82a4669 had raised MOVE_SPEED_MULTIPLIER_DEFAULT to 1.5f (4.50/5.625 tiles/s).
    /// 2. OpenMU server (MUnique/OpenMU):
    ///    - src/GameLogic/PlayerMovement.cs:
    ///      WalkMovementSpeed = 12.0, referenceFrameTimeMilliseconds = 40.0 (25 FPS), terrainScale = 100.0
    ///      StepDelay(ms) = terrainScale * max(1.0, euclideanTileDistance) / speed * 40.0
    ///      => Safe zone walk (12): 333.33 ms/tile straight (3.00 tiles/s), 471.40 ms/tile diagonal (3.00 tiles/s)
    ///      => Field run (15):      266.67 ms/tile straight (3.75 tiles/s), 377.12 ms/tile diagonal (3.75 tiles/s)
    ///    - src/Persistence/Initialization/MovementSpeedConstants.cs:
    ///      RunningGearMovementSpeed = 15f (MG, DL, RF, boots+5 / gloves+5 underwater),
    ///      DefaultWingMovementSpeed = 15f, FastWingMovementSpeed = 16f,
    ///      BasicMountMovementSpeed = 15f, HorseOrFenrirMovementSpeed = 17f, UpgradedFenrirMovementSpeed = 19f,
    ///      IcedMovementSpeedFactor = 0.5f, ColdMovementSpeedFactor = 0.33f.
    ///    - src/GameLogic/PlugIns/WalkSpeedValidator.cs:
    ///      NormalStepDelayMs = 300.0 (reference scaling constant for anti-cheat margins, NOT actual step delay).
    /// 3. Original MU client (ZzzCharacter.cpp @ 0x00453920 CharacterMoveSpeed & 0x004539C0 MoveCharacterPosition):
    ///    - Fixed 25 FPS tick: 12.f walk (3.00 tiles/s), 15.f run (3.75 tiles/s), 16.f wing 789 (4.00 tiles/s).
    ///    - Euclidean velocity rotated from (0, -Speed, 0) so straight and diagonal have identical speed.
    /// </summary>
    public static class MovementSpeedConfig
    {
        /// <summary>Original MU fixed logic tick rate (40 ms per tick).</summary>
        public const float ReferenceFps = 25f;

        /// <summary>Milliseconds per reference logic tick (1000 / 25 = 40 ms).</summary>
        public const float ReferenceFrameTimeMs = 1000f / ReferenceFps;

        /// <summary>Safe zone / walk speed in MU client units per 25 FPS tick (3.00 tiles/s, 333.33 ms/tile).</summary>
        public const float WalkSpeedUnits = 12f;

        /// <summary>Field / standard run speed in MU client units per 25 FPS tick (3.75 tiles/s, 266.67 ms/tile).</summary>
        public const float RunSpeedUnits = 15f;

        /// <summary>Fast wings (e.g. Wing of Dragon / Wing of Storm) speed units (4.00 tiles/s, 250 ms/tile).</summary>
        public const float WingFastSpeedUnits = 16f;

        /// <summary>Dark Horse mount speed units (4.25 tiles/s, 235.29 ms/tile).</summary>
        public const float DarkHorseSpeedUnits = 17f;

        /// <summary>Fenrir acceleration stage 1 speed units (3.75 tiles/s).</summary>
        public const float FenrirSpeedStage1Units = 15f;

        /// <summary>Fenrir acceleration stage 2 speed units (4.00 tiles/s).</summary>
        public const float FenrirSpeedStage2Units = 16f;

        /// <summary>Normal Fenrir speed units (4.25 tiles/s).</summary>
        public const float FenrirSpeedNormalUnits = 17f;

        /// <summary>Upgraded/Excellent Fenrir speed units (4.75 tiles/s).</summary>
        public const float FenrirSpeedExcellentUnits = 19f;

        /// <summary>Cursed Temple Quickness buff speed units (5.00 tiles/s).</summary>
        public const float CursedTempleQuicknessSpeedUnits = 20f;

        /// <summary>Freeze debuff factor (matches OpenMU IcedMovementSpeedFactor).</summary>
        public const float FreezeSpeedFactor = 0.5f;

        /// <summary>Blow of Destruction / cold debuff factor (matches OpenMU ColdMovementSpeedFactor).</summary>
        public const float BlowOfDestructionSpeedFactor = 0.33f;

        /// <summary>Base walk speed in world units per second (12 * 25 = 300 u/s = 3.00 tiles/s).</summary>
        public const float WalkSpeedWorldPerSecond = WalkSpeedUnits * ReferenceFps;

        /// <summary>Base run speed in world units per second (15 * 25 = 375 u/s = 3.75 tiles/s).</summary>
        public const float RunSpeedWorldPerSecond = RunSpeedUnits * ReferenceFps;

        /// <summary>Base walk speed in tiles per second (3.00 tiles/s).</summary>
        public const float WalkTilesPerSecond = WalkSpeedWorldPerSecond / Constants.TERRAIN_SCALE;

        /// <summary>Base run speed in tiles per second (3.75 tiles/s).</summary>
        public const float RunTilesPerSecond = RunSpeedWorldPerSecond / Constants.TERRAIN_SCALE;

        /// <summary>Default user movement speed multiplier (1.00 = original MU/OpenMU speed).</summary>
        public const float DefaultSpeedMultiplier = 1.0f;

        /// <summary>Minimum configurable speed multiplier in Settings (allows dialing down below 1.0x if desired).</summary>
        public const float MinSpeedMultiplier = 0.5f;

        /// <summary>Maximum configurable speed multiplier in Settings.</summary>
        public const float MaxSpeedMultiplier = 2.5f;

        /// <summary>Step size for the Settings movement speed slider.</summary>
        public const float SpeedMultiplierStep = 0.25f;

        /// <summary>
        /// Binary joystick activation deadzone as a fraction of pad radius (13%, within 10-15% spec).
        /// Inside this radius, the character stops; outside it, the character moves at full fixed zone speed.
        /// </summary>
        public const float JoystickDeadZone = 0.13f;

        /// <summary>Hysteresis release deadzone (8%) to prevent rapid toggling near the deadzone boundary.</summary>
        public const float JoystickReleaseDeadZone = 0.08f;

        /// <summary>Converts MU speed units (per 25 FPS tick) to world units per second.</summary>
        public static float UnitsToWorldSpeed(float speedUnits, float userMultiplier = 1f) =>
            speedUnits * ReferenceFps * userMultiplier;

        /// <summary>Converts MU speed units (per 25 FPS tick) to tiles per second.</summary>
        public static float UnitsToTilesPerSecond(float speedUnits, float userMultiplier = 1f) =>
            UnitsToWorldSpeed(speedUnits, userMultiplier) / Constants.TERRAIN_SCALE;

        /// <summary>
        /// Computes OpenMU-equivalent step delay in milliseconds for a single step.
        /// Diagonal steps pass <paramref name="euclideanTileDistance"/> = sqrt(2) so speed stays constant.
        /// </summary>
        public static float ComputeStepDelayMs(float speedUnits, float euclideanTileDistance = 1f)
        {
            float safeSpeed = MathF.Max(speedUnits, 0.001f);
            float safeDist = MathF.Max(1f, euclideanTileDistance);
            return Constants.TERRAIN_SCALE * safeDist / safeSpeed * ReferenceFrameTimeMs;
        }

        /// <summary>
        /// Converts a normalized joystick offset (in pad-radius units, clamped to length &lt;= 1) into a
        /// binary direction-only vector: <see cref="Vector2.Zero"/> inside the deadzone, or a unit vector
        /// (length 1.0) outside the deadzone. Pull magnitude never scales movement speed.
        /// </summary>
        public static Vector2 NormalizeJoystickBinary(Vector2 normalizedOffset, bool wasActive, out float rawMagnitude)
        {
            float lenSq = normalizedOffset.X * normalizedOffset.X + normalizedOffset.Y * normalizedOffset.Y;
            if (lenSq <= 0.000001f)
            {
                rawMagnitude = 0f;
                return Vector2.Zero;
            }

            float dist = MathF.Sqrt(lenSq);
            float clampedDist = dist > 1f ? 1f : dist;
            rawMagnitude = clampedDist;

            float effectiveDeadZone = wasActive ? JoystickReleaseDeadZone : JoystickDeadZone;
            if (clampedDist < effectiveDeadZone)
                return Vector2.Zero;

            return new Vector2(normalizedOffset.X / dist, normalizedOffset.Y / dist);
        }

        /// <summary>
        /// Resolves base on-foot movement speed units and walk/run animation state for the current zone.
        /// Safe zone always walks at <see cref="WalkSpeedUnits"/> (3.00 tiles/s).
        /// Field uses <see cref="RunSpeedUnits"/> (3.75 tiles/s) immediately when allowed
        /// (always in offline mode; matches OpenMU server running-gear/class rules in online mode).
        /// </summary>
        public static float ResolveBaseGroundSpeedUnits(bool isInSafeZone, bool allowFieldRun, out bool isRunning)
        {
            if (isInSafeZone)
            {
                isRunning = false;
                return WalkSpeedUnits;
            }

            isRunning = allowFieldRun;
            return allowFieldRun ? RunSpeedUnits : WalkSpeedUnits;
        }
    }
}
