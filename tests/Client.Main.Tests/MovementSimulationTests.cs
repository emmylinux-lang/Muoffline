using System;
using System.Collections.Generic;
using Client.Main;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;

internal static class MovementSimulationTests
{
    public static void RunAll(Action<string, Action> run, Action<bool, string> isTrue)
    {
        run("Movement: binary joystick deadzone and hysteresis", () => TestDeadzoneAndHysteresis(isTrue));
        run("Movement: 30% vs 100% joystick yields identical tiles/s (<3% diff)", () => TestJoystick30Vs100(isTrue));
        run("Movement: MU 5.2 field walk->run transition at 40 ticks (1.60s)", () => TestWalkToRunTransition(isTrue));
        run("Movement: straight vs diagonal Euclidean speed parity", () => TestStraightVsDiagonal(isTrue));
        run("Movement: safe zone walk vs field run matches OpenMU StepDelay", () => TestOpenMuStepDelayParity(isTrue));
        run("Movement: default multiplier is 1.0x and animation speed syncs", () => TestDefaultsAndAnimSync(isTrue));
        run("Movement: MovementDiagnostics emits zone, mode, cont, stick, tps, and animation", () => TestDiagnosticsLogFormat(isTrue));
    }

    private static void TestDeadzoneAndHysteresis(Action<bool, string> isTrue)
    {
        Vector2 belowStart = MovementSpeedConfig.NormalizeJoystickBinary(new Vector2(0.10f, 0f), wasActive: false, out float magBelow);
        isTrue(belowStart == Vector2.Zero, $"10% pull when idle must stay stopped, got {belowStart}");
        isTrue(MathF.Abs(magBelow - 0.10f) < 0.001f, $"Expected raw mag 0.10, got {magBelow}");

        Vector2 at30 = MovementSpeedConfig.NormalizeJoystickBinary(new Vector2(0.30f, 0f), wasActive: false, out float mag30);
        isTrue(MathF.Abs(at30.Length() - 1f) < 0.0001f, $"30% pull must output unit vector (1.0), got {at30.Length():F4}");
        isTrue(MathF.Abs(mag30 - 0.30f) < 0.001f, $"Expected raw mag 0.30, got {mag30}");

        Vector2 holdAt10 = MovementSpeedConfig.NormalizeJoystickBinary(new Vector2(0.10f, 0f), wasActive: true, out _);
        isTrue(MathF.Abs(holdAt10.Length() - 1f) < 0.0001f, $"10% pull while active should hold due to 8% release hysteresis");

        Vector2 releaseAt05 = MovementSpeedConfig.NormalizeJoystickBinary(new Vector2(0.05f, 0f), wasActive: true, out _);
        isTrue(releaseAt05 == Vector2.Zero, $"5% pull while active must stop (<8% release deadzone)");

        Vector2 beyondMax = MovementSpeedConfig.NormalizeJoystickBinary(new Vector2(0.90f, 0.90f), wasActive: true, out float magBeyond);
        isTrue(MathF.Abs(beyondMax.Length() - 1f) < 0.0001f, $"Over-radius pull must output unit vector (1.0), got {beyondMax.Length():F4}");
        isTrue(MathF.Abs(magBeyond - 1f) < 0.001f, $"Raw mag must clamp to 1.0, got {magBeyond}");
    }

    private static float SimulateTilesPerSecond(float pullMagnitude, Vector2 rawAngleDir, bool isInSafeZone, float initialRunFrames, float durationSeconds = 1f, float fps = 60f)
    {
        Vector2 unitAngle = Vector2.Normalize(rawAngleDir);
        Vector2 normalizedOffset = unitAngle * pullMagnitude;
        Vector2 stickDir = MovementSpeedConfig.NormalizeJoystickBinary(normalizedOffset, wasActive: false, out _);
        if (stickDir.LengthSquared() <= 0.0001f)
            return 0f;

        float speedUnits = MovementSpeedConfig.ResolveBaseGroundSpeedUnits(isInSafeZone, allowFieldRun: true, initialRunFrames, out _);
        float moveSpeedWorld = MovementSpeedConfig.UnitsToWorldSpeed(speedUnits, MovementSpeedConfig.DefaultSpeedMultiplier);

        Vector2 pos = Vector2.Zero;
        int frames = (int)MathF.Round(durationSeconds * fps);
        float dt = 1f / fps;
        for (int i = 0; i < frames; i++)
        {
            pos += stickDir * (moveSpeedWorld * dt);
        }

        float totalTiles = pos.Length() / Constants.TERRAIN_SCALE;
        return totalTiles / (frames * dt);
    }

    private static void TestJoystick30Vs100(Action<bool, string> isTrue)
    {
        float safe30 = SimulateTilesPerSecond(0.30f, new Vector2(1f, 0f), isInSafeZone: true, initialRunFrames: 0f);
        float safe100 = SimulateTilesPerSecond(1.00f, new Vector2(1f, 0f), isInSafeZone: true, initialRunFrames: 0f);
        float safeDiffPct = MathF.Abs(safe100 - safe30) / safe100 * 100f;

        float fieldWalk30 = SimulateTilesPerSecond(0.30f, new Vector2(1f, 0f), isInSafeZone: false, initialRunFrames: 0f);
        float fieldWalk100 = SimulateTilesPerSecond(1.00f, new Vector2(1f, 0f), isInSafeZone: false, initialRunFrames: 0f);
        float fieldWalkDiffPct = MathF.Abs(fieldWalk100 - fieldWalk30) / fieldWalk100 * 100f;

        float fieldRun30 = SimulateTilesPerSecond(0.30f, new Vector2(1f, 0f), isInSafeZone: false, initialRunFrames: MovementSpeedConfig.RunActivationFrames);
        float fieldRun100 = SimulateTilesPerSecond(1.00f, new Vector2(1f, 0f), isInSafeZone: false, initialRunFrames: MovementSpeedConfig.RunActivationFrames);
        float fieldRunDiffPct = MathF.Abs(fieldRun100 - fieldRun30) / fieldRun100 * 100f;

        Console.WriteLine($"    [SIM] SAFE       30%={safe30:F3}, 100%={safe100:F3}, diff={safeDiffPct:F3}%");
        Console.WriteLine($"    [SIM] FIELD WALK 30%={fieldWalk30:F3}, 100%={fieldWalk100:F3}, diff={fieldWalkDiffPct:F3}%");
        Console.WriteLine($"    [SIM] FIELD RUN  30%={fieldRun30:F3}, 100%={fieldRun100:F3}, diff={fieldRunDiffPct:F3}%");

        isTrue(safeDiffPct < 3f, $"Safe zone 30% vs 100% diff {safeDiffPct:F3}% exceeds 3%");
        isTrue(fieldWalkDiffPct < 3f, $"Field walk 30% vs 100% diff {fieldWalkDiffPct:F3}% exceeds 3%");
        isTrue(fieldRunDiffPct < 3f, $"Field run 30% vs 100% diff {fieldRunDiffPct:F3}% exceeds 3%");
        isTrue(MathF.Abs(safe30 - 3.00f) < 0.01f, $"Expected safe zone 3.00 tiles/s, got {safe30:F3}");
        isTrue(MathF.Abs(fieldWalk30 - 3.00f) < 0.01f, $"Expected field walk 3.00 tiles/s, got {fieldWalk30:F3}");
        isTrue(MathF.Abs(fieldRun30 - 3.75f) < 0.01f, $"Expected field run 3.75 tiles/s, got {fieldRun30:F3}");
    }

    private static void TestWalkToRunTransition(Action<bool, string> isTrue)
    {
        isTrue(MathF.Abs(MovementSpeedConfig.RunActivationFrames - 40f) < 0.001f, "RunActivationFrames must be 40 ticks (MU 5.2)");
        isTrue(MathF.Abs(MovementSpeedConfig.RunActivationSeconds - 1.60f) < 0.001f, "RunActivationSeconds must be 1.60s (40 / 25 FPS)");

        float runFrames = 0f;
        float dt = 1f / 60f;
        float transitionTime = -1f;
        for (int frame = 1; frame <= 180; frame++)
        {
            runFrames = MathF.Min(runFrames + dt * MovementSpeedConfig.ReferenceFps, MovementSpeedConfig.RunActivationFrames);
            float units = MovementSpeedConfig.ResolveBaseGroundSpeedUnits(isInSafeZone: false, allowFieldRun: true, runFrames, out bool isRunning);
            if (isRunning && transitionTime < 0f)
            {
                transitionTime = frame * dt;
                isTrue(MathF.Abs(units - MovementSpeedConfig.RunSpeedUnits) < 0.001f, "Speed and isRunning must switch atomically");
            }
            if (!isRunning)
            {
                isTrue(MathF.Abs(units - MovementSpeedConfig.WalkSpeedUnits) < 0.001f, "Walk speed must stay 12 units before 40 ticks");
            }
        }

        Console.WriteLine($"    [SIM] Field walk->run transition at t={transitionTime:F3}s (expected ~1.600s)");
        isTrue(transitionTime >= 1.58f && transitionTime <= 1.63f, $"Expected transition near 1.60s, got {transitionTime:F3}s");

        float safeEvenAfter40 = MovementSpeedConfig.ResolveBaseGroundSpeedUnits(isInSafeZone: true, allowFieldRun: true, MovementSpeedConfig.RunActivationFrames, out bool safeRunning);
        isTrue(!safeRunning && MathF.Abs(safeEvenAfter40 - 12f) < 0.001f, "Safe zone must never enter RUN mode");
    }

    private static void TestStraightVsDiagonal(Action<bool, string> isTrue)
    {
        float safeStraight = SimulateTilesPerSecond(0.80f, new Vector2(1f, 0f), isInSafeZone: true, initialRunFrames: 0f);
        float safeDiag = SimulateTilesPerSecond(0.80f, new Vector2(1f, 1f), isInSafeZone: true, initialRunFrames: 0f);
        float fieldStraight = SimulateTilesPerSecond(0.80f, new Vector2(0f, 1f), isInSafeZone: false, initialRunFrames: MovementSpeedConfig.RunActivationFrames);
        float fieldDiag = SimulateTilesPerSecond(0.80f, new Vector2(-1f, 1f), isInSafeZone: false, initialRunFrames: MovementSpeedConfig.RunActivationFrames);

        float safeDiffPct = MathF.Abs(safeStraight - safeDiag) / safeStraight * 100f;
        float fieldDiffPct = MathF.Abs(fieldStraight - fieldDiag) / fieldStraight * 100f;

        Console.WriteLine($"    [SIM] SAFE  straight={safeStraight:F3}, diag={safeDiag:F3}, diff={safeDiffPct:F3}%");
        Console.WriteLine($"    [SIM] FIELD straight={fieldStraight:F3}, diag={fieldDiag:F3}, diff={fieldDiffPct:F3}%");

        isTrue(safeDiffPct < 0.1f, $"Safe zone straight vs diag diff {safeDiffPct:F3}% too high");
        isTrue(fieldDiffPct < 0.1f, $"Field straight vs diag diff {fieldDiffPct:F3}% too high");
    }

    private static void TestOpenMuStepDelayParity(Action<bool, string> isTrue)
    {
        float sqrt2 = MathF.Sqrt(2f);
        float walkStraightMs = MovementSpeedConfig.ComputeStepDelayMs(MovementSpeedConfig.WalkSpeedUnits, 1f);
        float walkDiagMs = MovementSpeedConfig.ComputeStepDelayMs(MovementSpeedConfig.WalkSpeedUnits, sqrt2);
        float runStraightMs = MovementSpeedConfig.ComputeStepDelayMs(MovementSpeedConfig.RunSpeedUnits, 1f);
        float runDiagMs = MovementSpeedConfig.ComputeStepDelayMs(MovementSpeedConfig.RunSpeedUnits, sqrt2);

        Console.WriteLine($"    [OPENMU] Walk: straight={walkStraightMs:F2}ms/tile, diag={walkDiagMs:F2}ms/tile");
        Console.WriteLine($"    [OPENMU] Run:  straight={runStraightMs:F2}ms/tile, diag={runDiagMs:F2}ms/tile");

        isTrue(MathF.Abs(walkStraightMs - 333.333f) < 0.1f, $"Expected walk straight 333.33ms, got {walkStraightMs:F2}ms");
        isTrue(MathF.Abs(walkDiagMs - 471.405f) < 0.1f, $"Expected walk diag 471.40ms, got {walkDiagMs:F2}ms");
        isTrue(MathF.Abs(runStraightMs - 266.667f) < 0.1f, $"Expected run straight 266.67ms, got {runStraightMs:F2}ms");
        isTrue(MathF.Abs(runDiagMs - 377.124f) < 0.1f, $"Expected run diag 377.12ms, got {runDiagMs:F2}ms");
    }

    private static void TestDefaultsAndAnimSync(Action<bool, string> isTrue)
    {
        isTrue(MathF.Abs(Constants.MOVE_SPEED_MULTIPLIER_DEFAULT - 1.0f) < 0.0001f, $"Default multiplier must be 1.0, got {Constants.MOVE_SPEED_MULTIPLIER_DEFAULT}");
        isTrue(MathF.Abs(Constants.MOVE_SPEED - 300f) < 0.0001f, $"Base MOVE_SPEED must be 300 u/s, got {Constants.MOVE_SPEED}");
        isTrue(MathF.Abs(Constants.ClampMoveSpeedMultiplier(float.NaN) - 1.0f) < 0.0001f, "NaN multiplier must fall back to 1.0");
        isTrue(MathF.Abs(Constants.ClampMoveSpeedMultiplier(0.75f) - 0.75f) < 0.0001f, "0.75x multiplier should be allowed for tuning");

        float walkAnimSpeed = MovementSpeedConfig.ReferenceFps * (MovementSpeedConfig.WalkSpeedWorldPerSecond / MovementSpeedConfig.WalkSpeedWorldPerSecond);
        float runAnimSpeed = MovementSpeedConfig.ReferenceFps * (MovementSpeedConfig.RunSpeedWorldPerSecond / MovementSpeedConfig.WalkSpeedWorldPerSecond);
        isTrue(MathF.Abs(walkAnimSpeed - 25.0f) < 0.001f, $"Walk anim speed should be 25.0, got {walkAnimSpeed}");
        isTrue(MathF.Abs(runAnimSpeed - 31.25f) < 0.001f, $"Run anim speed should be 31.25, got {runAnimSpeed}");

        float walkUnits = MovementSpeedConfig.ResolveBaseGroundSpeedUnits(isInSafeZone: true, allowFieldRun: true, runFrames: 0f, out bool walkIsRunning);
        float fieldEarlyUnits = MovementSpeedConfig.ResolveBaseGroundSpeedUnits(isInSafeZone: false, allowFieldRun: true, runFrames: 10f, out bool fieldEarlyRunning);
        float fieldLateUnits = MovementSpeedConfig.ResolveBaseGroundSpeedUnits(isInSafeZone: false, allowFieldRun: true, runFrames: 40f, out bool fieldLateRunning);
        isTrue(!walkIsRunning && MathF.Abs(walkUnits - 12f) < 0.001f, "Safe zone must walk at 12 units");
        isTrue(!fieldEarlyRunning && MathF.Abs(fieldEarlyUnits - 12f) < 0.001f, "Field < 40 ticks must stay at walk 12 units");
        isTrue(fieldLateRunning && MathF.Abs(fieldLateUnits - 15f) < 0.001f, "Field >= 40 ticks must run at 15 units");

        float fieldOnlineNoGear = MovementSpeedConfig.ResolveBaseGroundSpeedUnits(isInSafeZone: false, allowFieldRun: false, runFrames: 40f, out bool onlineNoGearRunning);
        isTrue(!onlineNoGearRunning && MathF.Abs(fieldOnlineNoGear - 12f) < 0.001f, "Online without run gear must stay at 12 units to match OpenMU");
    }

    private static void TestDiagnosticsLogFormat(Action<bool, string> isTrue)
    {
        var captured = new List<string>();
        var prevSink = MuGame.DiagnosticLog;
        bool prevEnabled = MovementDiagnostics.Enabled;
        try
        {
            MuGame.DiagnosticLog = captured.Add;
            MovementDiagnostics.Enabled = true;
            MovementDiagnostics.Reset();

            float dt = 1f / 60f;
            float speed = MovementSpeedConfig.RunSpeedWorldPerSecond;
            for (int i = 0; i <= 61; i++)
            {
                var pos = new Vector3(14000f + speed * dt * i, 12000f, 0f);
                MovementDiagnostics.RecordFrame(
                    frameIndex: i,
                    dtSeconds: dt,
                    heroPos: pos,
                    camTarget: pos,
                    moveSpeed: speed,
                    animSpeed: 31.25f,
                    speedMultiplier: 1f,
                    rawStickMagnitude: 0.30f,
                    currentAction: (int)PlayerAction.PlayerRunSword,
                    isInSafeZone: false,
                    isRunning: true,
                    continuousMoveSeconds: 2.15f);
            }

            isTrue(captured.Count >= 1, "Expected at least one 1-second [MOVE_STAT] summary");
            string line = captured[0];
            Console.WriteLine($"    [DIAG] {line}");
            isTrue(line.Contains("tps=3.75", StringComparison.Ordinal), $"Missing tps=3.75 in: {line}");
            isTrue(line.Contains("zone=FIELD", StringComparison.Ordinal), $"Missing zone=FIELD in: {line}");
            isTrue(line.Contains("mode=RUN", StringComparison.Ordinal), $"Missing mode=RUN in: {line}");
            isTrue(line.Contains("cont=2.15s", StringComparison.Ordinal), $"Missing cont=2.15s in: {line}");
            isTrue(line.Contains("stick=0.30", StringComparison.Ordinal), $"Missing stick=0.30 in: {line}");
            isTrue(line.Contains("anim=PlayerRunSword(", StringComparison.Ordinal), $"Missing animation name in: {line}");
        }
        finally
        {
            MovementDiagnostics.Enabled = prevEnabled;
            MovementDiagnostics.Reset();
            MuGame.DiagnosticLog = prevSink;
        }
    }
}
