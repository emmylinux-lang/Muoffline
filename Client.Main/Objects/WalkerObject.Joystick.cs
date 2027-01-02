using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Controls;
using Client.Main.Objects.Player;
using Microsoft.Xna.Framework;

namespace Client.Main.Objects
{
    public abstract partial class WalkerObject
    {
        private const float JoystickMaxCollisionSubStep = 18f;
        private const int JoystickMaxCollisionSubSteps = 8;

        private static readonly float[] JoystickSlideDeflectionAnglesRad =
        {
            MathHelper.ToRadians(30f),
            MathHelper.ToRadians(-30f),
            MathHelper.ToRadians(60f),
            MathHelper.ToRadians(-60f),
            MathHelper.ToRadians(90f),
            MathHelper.ToRadians(-90f)
        };

        private bool _isJoystickControlled;

        public bool IsJoystickControlled => _isJoystickControlled;

        /// <summary>
        /// Moves the walker continuously along a world-space XY direction with wall sliding and
        /// diagonal corner-cut protection. Cancels any pending click-to-move path so joystick
        /// never fights stale pathfinding orders.
        /// </summary>
        public void MoveWithDirection(Vector2 worldDirection, float magnitude, GameTime gameTime, WorldControl world)
        {
            if (world == null || !CanMove)
                return;

            float dirLenSq = worldDirection.LengthSquared();
            if (dirLenSq <= 0.0001f || magnitude <= 0f)
            {
                EndJoystickMovement();
                return;
            }

            Vector2 dir = worldDirection / MathF.Sqrt(dirLenSq);

            // Cancel any active click-to-move path without clearing _isJoystickControlled afterwards.
            if (!_isJoystickControlled || _awaitingPath || _currentPath is { Count: > 0 } || _remainingPath != null)
            {
                CancelMovement();
            }

            float deltaTime = MathF.Min(MathF.Max((float)gameTime.ElapsedGameTime.TotalSeconds, 0f), 0.1f);
            _isJoystickControlled = true;
            _walkDirection = Vector2.Zero;

            PrepareSpeedForMovement(world, deltaTime);

            if (this is PlayerObject player)
                player.OnPlayerMoved();

            // Always rotate toward the push direction, even when pressed against a wall.
            UpdateFacingFromVector(dir);

            if (MoveTargetPosition == Vector3.Zero)
                MoveTargetPosition = TargetPosition;

            float totalStep = MoveSpeed * deltaTime;
            float curX = MoveTargetPosition.X;
            float curY = MoveTargetPosition.Y;

            bool moved = false;
            float nextX = curX;
            float nextY = curY;

            if (totalStep > 0.0001f)
            {
                int subSteps = totalStep > JoystickMaxCollisionSubStep
                    ? Math.Min(JoystickMaxCollisionSubSteps, (int)MathF.Ceiling(totalStep / JoystickMaxCollisionSubStep))
                    : 1;
                float subStep = totalStep / subSteps;

                for (int i = 0; i < subSteps; i++)
                {
                    if (!TryResolveContinuousStep(world, nextX, nextY, dir, subStep, out float stepX, out float stepY))
                        break;

                    nextX = stepX;
                    nextY = stepY;
                    moved = true;
                }
            }

            _movementIntent = moved;

            if (!moved)
            {
                UpdateCameraPosition(MoveTargetPosition);
                return;
            }

            float terrainZ = world.Terrain?.RequestTerrainHeight(nextX, nextY) ?? MoveTargetPosition.Z;
            var newTarget = new Vector3(nextX, nextY, terrainZ);
            MoveTargetPosition = newTarget;
            _targetPositionDirty = true;

            int maxTile = Constants.TERRAIN_SIZE - 1;
            int prevTileX = Math.Clamp((int)_location.X, 0, maxTile);
            int prevTileY = Math.Clamp((int)_location.Y, 0, maxTile);
            int newTileX = Math.Clamp((int)(nextX / Constants.TERRAIN_SCALE), 0, maxTile);
            int newTileY = Math.Clamp((int)(nextY / Constants.TERRAIN_SCALE), 0, maxTile);

            if (newTileX != prevTileX || newTileY != prevTileY)
            {
                var prevPos = new Vector2(prevTileX, prevTileY);
                var newPos = new Vector2(newTileX, newTileY);
                _location = newPos;

                if (IsMainWalker &&
                    MuGame.AppSettings?.OfflineMode != true &&
                    Math.Abs(newTileX - prevTileX) <= 1 &&
                    Math.Abs(newTileY - prevTileY) <= 1)
                {
                    var expectedWorld = world;
                    uint version = _moveRequestVersion;
                    byte[] dirs = BuildServerDirections(new List<Vector2>(1) { newPos }, prevPos);
                    if (dirs.Length > 0)
                        _ = SendWalkDirectionsToServerSafelyAsync(dirs, prevPos, expectedWorld, version);
                }
            }

            UpdateCameraPosition(newTarget);
        }

        /// <summary>
        /// Stops continuous joystick movement cleanly so the walker stays put with exact facing.
        /// </summary>
        public void EndJoystickMovement()
        {
            if (!_isJoystickControlled)
                return;

            _isJoystickControlled = false;
            _movementIntent = false;
            _walkDirection = Vector2.Zero;

            float terrainZ = World?.Terrain?.RequestTerrainHeight(Position.X, Position.Y) ?? Position.Z;
            MoveTargetPosition = new Vector3(Position.X, Position.Y, terrainZ);
            _cachedTargetPosition = MoveTargetPosition;
            _targetPositionDirty = false;
            _location = new Vector2(
                Math.Clamp((int)(Position.X / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1),
                Math.Clamp((int)(Position.Y / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1));
            _targetAngle = Angle;
        }

        private bool TryResolveContinuousStep(WorldControl world, float curX, float curY, Vector2 dir, float step, out float nextX, out float nextY)
        {
            nextX = curX;
            nextY = curY;

            if (step <= 0.0001f)
                return false;

            float dx = dir.X * step;
            float dy = dir.Y * step;

            // 1. Direct step along desired direction.
            if (CanStepToWorldPoint(world, curX, curY, curX + dx, curY + dy))
            {
                nextX = curX + dx;
                nextY = curY + dy;
                return true;
            }

            // 2. Axis-aligned sliding so walking along walls feels smooth.
            bool tryXFirst = MathF.Abs(dx) >= MathF.Abs(dy);
            if (tryXFirst)
            {
                if (MathF.Abs(dx) > 0.001f && CanStepToWorldPoint(world, curX, curY, curX + dx, curY))
                {
                    nextX = curX + dx;
                    return true;
                }
                if (MathF.Abs(dy) > 0.001f && CanStepToWorldPoint(world, curX, curY, curX, curY + dy))
                {
                    nextY = curY + dy;
                    return true;
                }
            }
            else
            {
                if (MathF.Abs(dy) > 0.001f && CanStepToWorldPoint(world, curX, curY, curX, curY + dy))
                {
                    nextY = curY + dy;
                    return true;
                }
                if (MathF.Abs(dx) > 0.001f && CanStepToWorldPoint(world, curX, curY, curX + dx, curY))
                {
                    nextX = curX + dx;
                    return true;
                }
            }

            // 3. Gentle forward deflection around corners without reversing direction.
            for (int i = 0; i < JoystickSlideDeflectionAnglesRad.Length; i++)
            {
                float angle = JoystickSlideDeflectionAnglesRad[i];
                float cos = MathF.Cos(angle);
                float sin = MathF.Sin(angle);
                var candidateDir = new Vector2(dir.X * cos - dir.Y * sin, dir.X * sin + dir.Y * cos);
                float dot = Vector2.Dot(candidateDir, dir);
                if (dot <= 0.05f)
                    continue;

                float candStep = step * MathF.Max(dot, 0.5f);
                float candX = curX + candidateDir.X * candStep;
                float candY = curY + candidateDir.Y * candStep;
                if (CanStepToWorldPoint(world, curX, curY, candX, candY))
                {
                    nextX = candX;
                    nextY = candY;
                    return true;
                }
            }

            return false;
        }

        private static bool CanStepToWorldPoint(WorldControl world, float curX, float curY, float nextX, float nextY)
        {
            if (!IsWorldPointWalkable(world, nextX, nextY))
                return false;

            // Prevent diagonal corner-cutting across unwalkable terrain tiles.
            int curTileX = Math.Clamp((int)(curX / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
            int curTileY = Math.Clamp((int)(curY / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
            int nextTileX = Math.Clamp((int)(nextX / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
            int nextTileY = Math.Clamp((int)(nextY / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
            if (nextTileX != curTileX && nextTileY != curTileY)
            {
                if (!world.IsWalkable(new Vector2(nextTileX, curTileY)) ||
                    !world.IsWalkable(new Vector2(curTileX, nextTileY)))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsWorldPointWalkable(WorldControl world, float worldX, float worldY)
        {
            float maxWorld = Constants.TERRAIN_SIZE * Constants.TERRAIN_SCALE - 1f;
            if (worldX < 0f || worldY < 0f || worldX > maxWorld || worldY > maxWorld)
                return false;

            int tileX = Math.Clamp((int)(worldX / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
            int tileY = Math.Clamp((int)(worldY / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1);
            return world.IsWalkable(new Vector2(tileX, tileY));
        }
    }
}
