using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Core.Utilities;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Objects.Monsters;
using Client.Main.Objects.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Client.Main.Objects
{
    public abstract class WalkerObject : ModelObject
    {
        internal static double LastPathSendScheduleMs => 0;
        internal static double LastPathQueueMs => 0;
        internal static int LastPathLength => 0;
        internal static double LastPathFacingMs => 0;
        internal static double LastPathBuildDirectionsMs => 0;
        internal static double LastPathApplyMs => 0;
        protected override bool RequiresPerFrameAnimation => true;

        public override float VisualScaleMultiplier =>
            Client.Main.Controls.UI.Mobile.VirtualJoystickControl.IsSupportedPlatform
                ? Client.Main.Controls.UI.Mobile.MobileHudMetrics.WalkerVisualScale
                : 1f;

        // Fields: rotation and movement
        private Vector3 _targetAngle;
        private Direction _direction;
        private Vector2 _location;
        protected Queue<Vector2> _currentPath;   // FIFO – cheaper removal than List.RemoveAt(0)
        private uint _moveRequestVersion;
        private bool _isPathPending;

        // Camera control
        private float _currentCameraDistance = Constants.DEFAULT_CAMERA_DISTANCE;
        private float _targetCameraDistance = Constants.DEFAULT_CAMERA_DISTANCE;
        private const float _minCameraDistance = 950f;
        private const float _maxCameraDistance = 2450f;
        private const float _zoomSpeed = Constants.ZOOM_SPEED;
        private int _lastAppliedCameraZoomPercent = -1;
        private int _previousScrollValue;
        bool _mouseScroolToZoom = true;
        public bool MouseScroolToZoom
        {
            get => _mouseScroolToZoom;
            set => _mouseScroolToZoom = value;
        }

        // Camera rotation
        private float _cameraYaw = Constants.CAMERA_YAW;
        private float _cameraPitch = Constants.CAMERA_PITCH;
        private const float _rotationSensitivity = Constants.ROTATION_SENSITIVITY;
        private bool _isRotating;
        private bool _wasRotating;

        // Default camera angles
        private const float _defaultCameraDistance = Constants.DEFAULT_CAMERA_DISTANCE;
        private static readonly float _defaultCameraPitch = Constants.DEFAULT_CAMERA_PITCH;
        private static readonly float _defaultCameraYaw = Constants.DEFAULT_CAMERA_YAW;

        // Rotation limits
        private static readonly float _maxPitch = Constants.MAX_PITCH;
        private static readonly float _minPitch = Constants.MIN_PITCH;

        private const float RotationSpeed = 10f;
        private int _previousActionForSound = -1;
        private bool _serverControlledAnimation = false;

        // Properties
        public bool IsMainWalker => World is WalkableWorldControl walkableWorld && walkableWorld.Walker == this;

        public Vector2 Location
        {
            get => _location;
            set => OnLocationChanged(_location, value);
        }

        public float ExtraHeight { get; set; }

        public Direction Direction
        {
            get => _direction;
            set
            {
                if (_direction != value)
                {
                    _direction = value;
                    OnDirectionChanged();
                }
            }
        }

        public Vector3 TargetPosition
        {
            get
            {
                var x = Location.X * Constants.TERRAIN_SCALE + 0.5f * Constants.TERRAIN_SCALE;
                var y = Location.Y * Constants.TERRAIN_SCALE + 0.5f * Constants.TERRAIN_SCALE;
                var z = World is null ? 0 : World.Terrain.RequestTerrainHeight(x, y);
                return new Vector3(x, y, z);
            }
        }

        public Vector3 MoveTargetPosition { get; set; }
        public float MoveSpeed { get; set; } = Constants.MOVE_SPEED * Constants.MOVE_SPEED_MULTIPLIER;
        public bool IsMoving => !(_holdPosition && MoveTargetPosition != Vector3.Zero) &&
                                Vector3.DistanceSquared(MoveTargetPosition, TargetPosition) > 0.01f;
        public new ushort NetworkId { get; set; }

        public ushort idanim = 0;

        // Public Methods
        protected readonly AnimationController _animationController;

        public bool IsOneShotPlaying => _animationController?.IsOneShotPlaying ?? false;

        public bool IsAttackOrSkillAnimationPlaying()
        {
            if (!IsOneShotPlaying)
                return false;

            var type = _animationController.GetAnimationType((ushort)CurrentAction);
            return type == AnimationType.Attack || type == AnimationType.Skill;
        }

        internal void NotifyOneShotAnimationCompleted()
        {
            _animationController.NotifyAnimationCompleted();
        }

        protected WalkerObject()
        {
            _animationController = new AnimationController(this);
            UseSunLight = false; // Characters (players/NPCs/monsters) rely on dynamic lights only, no sun-tint
            RenderShadow = true; // All walkers (players, NPCs, monsters) should cast shadows
            BoundingBoxLocal = new BoundingBox(new Vector3(-40, -40, 0), new Vector3(40, 40, 180));
        }

        public new virtual async Task Load()
        {
            MoveTargetPosition = Vector3.Zero;
            _previousScrollValue = MuGame.Instance.Mouse.ScrollWheelValue;
            _cameraYaw = _defaultCameraYaw;
            _cameraPitch = _defaultCameraPitch;

            await base.Load();
        }

        public void Reset()
        {
            _isPathPending = false;
            _moveRequestVersion++;
            _currentPath = null;
            MoveTargetPosition = Vector3.Zero;
            _movementIntent = false;
            _holdPosition = false;
            _isJoystickControlled = false;
            _lastRawStickMagnitude = 0f;
            ActiveMoveSpeedMultiplier = 1f;
            _cameraFollowInitialized = false;
            _walkDirection = Vector2.Zero;
            _smoothedCameraHeight = float.NaN;
            _cameraHeightFrame = int.MinValue;

            // Reset animation state to clear any stuck death animations
            _animationController?.Reset();
        }

        /// <summary>
        /// Immediately stops any ongoing movement for this walker.
        /// Clears the current path and locks the movement target to the
        /// current world position so the object stays exactly where it is.
        /// The logical <see cref="Location"/> is also synchronized without
        /// triggering direction changes.
        /// </summary>
        public void StopMovement()
        {
            _isPathPending = false;
            _moveRequestVersion++;
            _currentPath?.Clear();
            _currentPath = null;
            _movementIntent = false;
            _isJoystickControlled = false;
            _walkDirection = Vector2.Zero;
            _lastRawStickMagnitude = 0f;
            ActiveMoveSpeedMultiplier = 1f;

            // Freeze the object at its current rendered XY position on raw terrain Z
            // and hold position so IsMoving/UpdateMoveTargetPosition never pull it back to tile center.
            float terrainZ = World?.Terrain?.RequestTerrainHeight(Position.X, Position.Y) ?? Position.Z;
            MoveTargetPosition = new Vector3(Position.X, Position.Y, terrainZ);
            _holdPosition = true;

            // Update the logical tile position without invoking OnLocationChanged
            _location = new Vector2(
                Math.Clamp((int)(Position.X / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1),
                Math.Clamp((int)(Position.Y / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1));

            // Align target angle with current rotation to prevent snapping
            _targetAngle = Angle;
        }

        private const float JoystickEntityBlockRadius = 52f;
        private const float MaxCollisionSubStep = 25f; // 0.25 tile max per collision check
        private const int MaxCollisionSubSteps = 16;
        private const float CameraFollowSharpness = 32f;
        private const float CameraSnapDistance = 300f;
        private const float HeightLerpSharpness = 25f;
        private const float HeightFollowRate = 16f;
        private const float HeightSnapDistance = 250f;
        private const float PathCornerRadius = 45f;
        private const float PathTurnRate = 7.5f;
        private Vector2 _walkDirection;
        private Vector3 _smoothedCameraTarget;
        private bool _cameraFollowInitialized;
        private float _smoothedCameraHeight = float.NaN;
        private float _cameraHeightFrom;
        private int _cameraHeightFrame = int.MinValue;
        private float _lastRawStickMagnitude;

        private static Vector2 TurnTowards(Vector2 from, Vector2 to, float maxAngle)
        {
            float a = MathF.Atan2(from.Y, from.X);
            float b = MathF.Atan2(to.Y, to.X);
            float diff = MathHelper.WrapAngle(b - a);
            // A reversal (new order behind the walker) turns at once instead of circling.
            if (MathF.Abs(diff) > MathHelper.PiOver2 + 0.3f)
                return to;
            float angle = a + MathHelper.Clamp(diff, -maxAngle, maxAngle);
            return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }

        private float SmoothCameraHeight(float height)
        {
            if (!Constants.SMOOTH_CAMERA_HEIGHT || float.IsNaN(_smoothedCameraHeight) || MathF.Abs(height - _smoothedCameraHeight) > HeightSnapDistance)
            {
                _smoothedCameraHeight = _cameraHeightFrom = height;
                _cameraHeightFrame = MuGame.FrameIndex;
                return height;
            }

            if (_cameraHeightFrame != MuGame.FrameIndex)
            {
                _cameraHeightFrame = MuGame.FrameIndex;
                _cameraHeightFrom = _smoothedCameraHeight;
            }

            float deltaTime = (float)(MuGame.Instance?.GameTime?.ElapsedGameTime.TotalSeconds ?? 0.016);
            _smoothedCameraHeight = MathHelper.Lerp(_cameraHeightFrom, height, 1f - MathF.Exp(-HeightFollowRate * deltaTime));
            return _smoothedCameraHeight;
        }
        private static readonly float[] SlideDeflectionAnglesRad =
        {
            MathHelper.ToRadians(30f),
            MathHelper.ToRadians(-30f),
            MathHelper.ToRadians(60f),
            MathHelper.ToRadians(-60f),
            MathHelper.ToRadians(90f),
            MathHelper.ToRadians(-90f)
        };

        public float ActiveMoveSpeedMultiplier { get; protected set; } = 1f;

        /// <summary>
        /// Moves the walker continuously along a world-space XY direction with obstacle/entity avoidance and wall sliding.
        /// Joystick is binary (direction-only): <paramref name="magnitude"/> is recorded solely for diagnostic logging
        /// and never scales movement speed. Straight and diagonal movement share the exact same Euclidean speed.
        /// Cancels any active tap-to-move pathfinding to prevent rubber-banding.
        /// </summary>
        public void MoveWithDirection(Vector2 worldDirection, float magnitude, GameTime gameTime, WorldControl world)
        {
            if (world == null || !this.IsAlive())
                return;

            if (IsMainWalker && MuGame.Network?.GetCharacterState()?.IsTeleporting == true)
                return;

            float dirLenSq = worldDirection.LengthSquared();
            if (dirLenSq <= 0.0001f || magnitude <= 0f)
            {
                EndJoystickMovement();
                return;
            }

            Vector2 dir = worldDirection / MathF.Sqrt(dirLenSq);
            _lastRawStickMagnitude = Math.Clamp(magnitude, 0f, 1f);

            // Cancel any pending/queued tap-to-move pathfinding so joystick never fights old clicks.
            _isPathPending = false;
            _moveRequestVersion++;
            if (_currentPath != null && _currentPath.Count > 0)
                _currentPath.Clear();
            _currentPath = null;
            _holdPosition = false;

            float deltaTime = MathF.Min(MathF.Max((float)gameTime.ElapsedGameTime.TotalSeconds, 0f), 0.1f);

            // Direction-only joystick: never scale speed by stick deflection.
            _isJoystickControlled = true;
            _walkDirection = Vector2.Zero;
            ActiveMoveSpeedMultiplier = 1f;

            PrepareSpeedForMovement(world, deltaTime);

            if (this is PlayerObject player)
                player.OnPlayerMoved();

            // Always rotate toward push direction, even if completely blocked against a wall/obstacle.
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
                int subSteps = totalStep > MaxCollisionSubStep
                    ? Math.Min(MaxCollisionSubSteps, (int)MathF.Ceiling(totalStep / MaxCollisionSubStep))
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
                return;

            float terrainZ = world.Terrain.RequestTerrainHeight(nextX, nextY);
            MoveTargetPosition = new Vector3(nextX, nextY, terrainZ);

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
                    var stepPath = new List<Vector2>(1) { newPos };
                    _ = Task.Run(() => SendWalkPathToServerAsync(stepPath, prevPos));
                }
            }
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

            // 2. Axis-aligned sliding scaled by projected component so wall-sliding never exceeds push speed.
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

            // 3. Gentle forward deflection around round entities/corners without turning backward.
            for (int i = 0; i < SlideDeflectionAnglesRad.Length; i++)
            {
                float angle = SlideDeflectionAnglesRad[i];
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

        private bool CanStepToWorldPoint(WorldControl world, float curX, float curY, float nextX, float nextY)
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

            return !world.IsBlockedByDynamicEntity(this, curX, curY, nextX, nextY, JoystickEntityBlockRadius);
        }

        /// <summary>
        /// Stops continuous joystick movement cleanly so the walker stays put with exact facing and enters idle immediately.
        /// </summary>
        public void EndJoystickMovement()
        {
            _lastRawStickMagnitude = 0f;
            ActiveMoveSpeedMultiplier = 1f;

            if (!_isJoystickControlled)
                return;

            _isJoystickControlled = false;
            _movementIntent = false;
            _holdPosition = true;
            OnMovementStateReset();

            float terrainZ = World?.Terrain?.RequestTerrainHeight(Position.X, Position.Y) ?? Position.Z;
            MoveTargetPosition = new Vector3(Position.X, Position.Y, terrainZ);
            _location = new Vector2(
                Math.Clamp((int)(Position.X / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1),
                Math.Clamp((int)(Position.Y / Constants.TERRAIN_SCALE), 0, Constants.TERRAIN_SIZE - 1));
            _targetAngle = Angle;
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

        public void OnDirectionChanged()
        {
            if (World is WalkableWorldControl)
            {
                // While walking a smoothed click-to-move/AI path, facing follows _walkDirection;
                // joystick movement is strictly excluded so turning stays instant and responsive.
                if (!_isJoystickControlled && _walkDirection != Vector2.Zero && Constants.SMOOTH_PATH_CORNERS)
                    return;
                _targetAngle = _direction.ToAngle();
            }
            else
                Angle = _direction.ToAngle();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            _animationController?.Update((float)gameTime.ElapsedGameTime.TotalSeconds);

            // --- animation test ---
            // if (IsMainWalker)
            // {
            //     KeyboardState currentKeyboardState = Keyboard.GetState();
            //     if (currentKeyboardState.IsKeyDown(Keys.A) && _previousKeyboardState_WalkerTest.IsKeyUp(Keys.A))
            //     {
            //         idanim += 1;
            //         Debug.WriteLine($"[WALKER_ANIM_TEST] Key 'A' pressed. Changing animation to ID: {idanim}");
            //         PlayAction((ushort)idanim);
            //     }

            //     if (currentKeyboardState.IsKeyDown(Keys.B) && _previousKeyboardState_WalkerTest.IsKeyUp(Keys.B)) 
            //     {
            //         idanim -= 1;
            //         Debug.WriteLine($"[WALKER_ANIM_TEST] Key 'A' pressed. Changing animation to ID: {idanim}");
            //         PlayAction((ushort)idanim);
            //     }
            //     _previousKeyboardState_WalkerTest = currentKeyboardState;
            // }
            // -----------------------------------------


            if (IsMainWalker)
                HandleMouseInput();

            BeforeUpdatePosition(gameTime);
            UpdatePosition(gameTime);

            // Animation handled centrally to preserve cross-action blending

            if (_currentPath != null && _currentPath.Count > 0 && !IsMoving)
            {
                var next = _currentPath.Dequeue();
                MoveTowards(next, gameTime);
            }

            if (CurrentAction != _previousActionForSound)
            {
                if (this is MonsterObject)
                {
                    // Monster-specific sound methods are called in PlayAction
                }
                _previousActionForSound = CurrentAction;
            }
        }

        /// <summary>
        /// Plays the specified action using the centralized animation controller.
        /// </summary>
        public void PlayAction(ushort actionIndex, bool fromServer = false)
        {
            TryPlayAction(actionIndex, fromServer);
        }

        internal bool TryPlayAction(ushort actionIndex, bool fromServer = false)
        {
            // If we re-trigger a one-shot while already in the same action, restart it.
            // This avoids "stuck" or jittery attacks/skills at low FPS / packet bursts.
            if (_priorActionIndex == actionIndex && _animationController != null)
            {
                var kind = _animationController.GetAnimationType(actionIndex);
                if (kind is AnimationType.Attack or AnimationType.Skill or AnimationType.Emote or AnimationType.Appear)
                {
                    _animTime = 0.0;
                }
            }

            _serverControlledAnimation = fromServer;
            return _animationController?.TryPlayAnimation(actionIndex, fromServer) ?? false;
        }

        // Overload for backward compatibility
        public void PlayAction(ushort actionIndex)
        {
            PlayAction(actionIndex, false);
        }

        public virtual void MoveTo(Vector2 targetLocation, bool sendToServer = true, bool usePathfinding = true)
        {
            if (World == null) return;

            if (targetLocation == Location)
                return;

            // Don't allow movement if player is dead
            if (!this.IsAlive()) return;

            // Don't allow movement while teleporting (waiting for server response)
            if (IsMainWalker && MuGame.Network?.GetCharacterState()?.IsTeleporting == true)
                return;

            _movementIntent = true;

            UpdateFacingFromVector(targetLocation - Location);

            if (this is PlayerObject player)
            {
                player.OnPlayerMoved();
            }

            Vector2 startPos = new Vector2((int)Location.X, (int)Location.Y);
            WorldControl currentWorld = World;
            uint requestVersion = 0;
            if (sendToServer && IsMainWalker)
            {
                requestVersion = ++_moveRequestVersion;
            }

            if (!usePathfinding)
            {
                _isPathPending = false;
                var path = Pathfinding.BuildDirectPath(startPos, targetLocation);
                ApplyPathOnMainThread(path, sendToServer, currentWorld, startPos, requestVersion);
                return;
            }

            // Snapshot dynamic entity blockers on the main thread before dispatching A* to a background thread.
            HashSet<Vector2> blockedTiles = currentWorld.SnapshotBlockedTiles(this, startPos, targetLocation);

            _isPathPending = true;
            _ = Task.Run(() =>
            {
                List<Vector2> path = usePathfinding
                    ? Pathfinding.FindPath(startPos, targetLocation, currentWorld, blockedTiles)
                    : Pathfinding.BuildDirectPath(startPos, targetLocation);

                // If no path was found for a remote object, fall back to a simple
                // straight-line path so that the character still moves visibly
                if ((path == null || path.Count == 0) && !sendToServer && usePathfinding)
                {
                    path = Pathfinding.BuildDirectPath(startPos, targetLocation);
                }

                MuGame.ScheduleOnMainThread(() =>
                {
                    ApplyPathOnMainThread(path, sendToServer, currentWorld, startPos, requestVersion);
                });
            });
        }

        protected void ApplyPathOnMainThread(List<Vector2> path, bool sendToServer, WorldControl expectedWorld, Vector2? pathStart = null, uint requestVersion = 0)
        {
            if (MuGame.Instance.ActiveScene?.World != expectedWorld || Status == GameControlStatus.Disposed)
            {
                _isPathPending = false;
                return;
            }

            if (sendToServer && IsMainWalker && requestVersion != 0 && requestVersion != _moveRequestVersion)
            {
                // Ignore stale async path results from older click requests.
                return;
            }

            _isPathPending = false;

            if (path == null || path.Count == 0)
            {
                _currentPath?.Clear();
                _movementIntent = false;
                return;
            }

            bool wasHeldOffCenter = _holdPosition && MoveTargetPosition != Vector3.Zero &&
                                    Vector3.DistanceSquared(MoveTargetPosition, TargetPosition) > 0.01f;
            _holdPosition = false;
            _isJoystickControlled = false;
            ActiveMoveSpeedMultiplier = 1f;

            _currentPath = new Queue<Vector2>(path);

            // When resuming from an off-center stop inside the start tile, advance straight
            // toward the first path tile instead of walking backward to the start tile center.
            if (wasHeldOffCenter && _currentPath.Count > 0)
            {
                MoveTowards(_currentPath.Dequeue(), null);
            }

            UpdateFacingFromVector(path[0] - (wasHeldOffCenter && pathStart.HasValue ? pathStart.Value : Location));

            if (sendToServer && IsMainWalker && MuGame.AppSettings?.OfflineMode != true)
            {
                var start = pathStart ?? new Vector2((int)Location.X, (int)Location.Y);
                Task.Run(() => SendWalkPathToServerAsync(path, start));
            }
        }

        public void FaceTowards(Vector2 targetLocation, bool immediate = false)
        {
            UpdateFacingFromVector(targetLocation - Location, immediate);
        }

        private async Task SendWalkPathToServerAsync(List<Vector2> path, Vector2 startPos)
        {
            if (path == null || path.Count == 0) return;
            var net = MuGame.Network;
            if (net == null) return;

            byte startX = (byte)startPos.X;
            byte startY = (byte)startPos.Y;

            //    Function returning CLIENT CODE (0-7) according to MU Online documentation
            //    W=0, SW=1, S=2, SE=3, E=4, NE=5, N=6, NW=7
            static byte GetClientDirectionCode(Vector2 from, Vector2 to)
            {
                int dx = (int)(to.X - from.X); // Horizontal (X): left / right – works correctly
                int dy = (int)(to.Y - from.Y); // Vertical (Y): up / down – correction here

                return (dx, dy) switch
                {
                    (-1, 0) => 0,  // West
                    (-1, 1) => 1,  // South-West
                    (0, 1) => 2,  // South
                    (1, 1) => 3,  // South-East
                    (1, 0) => 4,  // East
                    (1, -1) => 5,  // North-East
                    (0, -1) => 6,  // North
                    (-1, -1) => 7,  // North-West
                    _ => 0xFF      // Invalid direction
                };
            }

            // stackalloc: no GC pressure for  ≤15-step MU packet
            Span<byte> clientDirs = stackalloc byte[15];
            int dirLen = 0;
            Vector2 currentPos = startPos;
            foreach (var step in path)
            {
                byte dirCode = GetClientDirectionCode(currentPos, step);
                if (dirCode > 7) break;
                clientDirs[dirLen++] = dirCode;
                currentPos = step;
                if (dirLen == 15) break;
            }
            if (dirLen == 0) return;

            var directionMap = MuGame.Network?.GetDirectionMap();
            Span<byte> serverDirs = stackalloc byte[dirLen];
            for (int i = 0; i < dirLen; i++)
            {
                byte cd = clientDirs[i];
                serverDirs[i] = directionMap != null && directionMap.TryGetValue(cd, out byte sd) ? sd : cd;
            }

            // Network API requires array – copy once, still cheaper than per-step List allocations
            await net.SendWalkRequestAsync(startX, startY, serverDirs.ToArray());
        }

        /// <summary>
        /// Smoothly reconciles this walker to an authoritative server position (e.g. ObjectMoved 0x15).
        /// Large teleports snap immediately; small rejections lerp smoothly without jitter.
        /// </summary>
        public void ApplyServerPositionCorrection(byte x, byte y)
        {
            var serverTile = new Vector2(x, y);
            _isPathPending = false;
            _moveRequestVersion++;
            _currentPath?.Clear();
            _currentPath = null;
            _isJoystickControlled = false;
            ActiveMoveSpeedMultiplier = 1f;
            _holdPosition = false;

            float distTiles = Vector2.Distance(Location, serverTile);
            _location = serverTile;

            if (distTiles > 6f || MoveTargetPosition == Vector3.Zero)
            {
                Vector3 snapped = TargetPosition;
                UpdateCameraPosition(snapped, snapCamera: true);
                Position = snapped;
                _movementIntent = false;
            }
            else if (Vector3.DistanceSquared(MoveTargetPosition, TargetPosition) > 0.01f)
            {
                _movementIntent = true;
            }
            else
            {
                _movementIntent = false;
            }
        }

        // Private Methods
        protected virtual void OnLocationChanged(Vector2 oldLocation, Vector2 newLocation)
        {
            if (oldLocation == newLocation) return;
            _holdPosition = false;
            _location = new Vector2((int)newLocation.X, (int)newLocation.Y);

            if (oldLocation == Vector2.Zero)
                return;

            var oldX = oldLocation.X;
            var oldY = oldLocation.Y;
            var newX = newLocation.X;
            var newY = newLocation.Y;

            // Use helper that already maps delta → Direction enum
            Direction = DirectionExtensions.GetDirectionFromMovementDelta(
                            (int)(newLocation.X - oldLocation.X),
                            (int)(newLocation.Y - oldLocation.Y));
        }

        public void UpdatePosition(GameTime gameTime)
        {
            if (World is not WalkableWorldControl walkableWorld)
                return;

            UpdateMoveTargetPosition(gameTime);

            float worldExtraHeight = walkableWorld.ExtraHeight;
            float deltaTime = MathF.Min(MathF.Max((float)gameTime.ElapsedGameTime.TotalSeconds, 0f), 0.1f);

            if (IsMainWalker)
            {
                int zoomPct = Configuration.GameSettingsStore.Current.CameraZoomPercent;
                if (zoomPct != _lastAppliedCameraZoomPercent)
                {
                    _lastAppliedCameraZoomPercent = zoomPct;
                    _targetCameraDistance = MathHelper.Clamp(
                        Constants.DEFAULT_CAMERA_DISTANCE * (zoomPct / 100f),
                        _minCameraDistance,
                        _maxCameraDistance);
                    Constants.FOV_SCALE = MathHelper.Clamp(1.0f + (zoomPct - 100) * 0.0012f, 0.94f, 1.06f);
                    if (_currentCameraDistance <= 0f)
                        _currentCameraDistance = _targetCameraDistance;
                }
            }

            float zoomAlpha = deltaTime > 0f ? 1f - MathF.Exp(-_zoomSpeed * deltaTime) : 0f;
            _currentCameraDistance = MathHelper.Lerp(
                _currentCameraDistance,
                _targetCameraDistance,
                zoomAlpha);
            _currentCameraDistance = MathHelper.Clamp(
                _currentCameraDistance,
                _minCameraDistance,
                _maxCameraDistance);

            if (_targetAngle != Angle)
            {
                float deltaZ = MathHelper.WrapAngle(_targetAngle.Z - Angle.Z);
                float maxStep = RotationSpeed * deltaTime;
                float nextZ = MathF.Abs(deltaZ) <= maxStep
                    ? _targetAngle.Z
                    : MathHelper.WrapAngle(Angle.Z + MathHelper.Clamp(deltaZ, -maxStep, maxStep));

                Angle = new Vector3(_targetAngle.X, _targetAngle.Y, nextZ);
            }

            float heightScaleFactor = 0.5f;
            float terrainHeightAtMoveTarget = MoveTargetPosition.Z + worldExtraHeight + ExtraHeight;
            float desiredHeightOffset = heightScaleFactor * terrainHeightAtMoveTarget;
            float targetHeight = terrainHeightAtMoveTarget + desiredHeightOffset;

            float zAlpha = deltaTime > 0f ? 1f - MathF.Exp(-HeightLerpSharpness * deltaTime) : 0f;
            float newZ = MathHelper.Lerp(Position.Z, targetHeight, zAlpha);

            Position = new Vector3(MoveTargetPosition.X, MoveTargetPosition.Y, newZ);

            if (IsMainWalker)
            {
                UpdateCameraFollow(deltaTime, snap: false);
                if (MovementDiagnostics.Enabled)
                {
                    bool isInSafeZone = walkableWorld.Terrain
                        .RequestTerrainFlag((int)Location.X, (int)Location.Y)
                        .HasFlag(Client.Data.ATT.TWFlags.SafeZone);
                    MovementDiagnostics.RecordFrame(
                        MuGame.FrameIndex,
                        (float)gameTime.ElapsedGameTime.TotalSeconds,
                        Position,
                        Camera.Instance.Target,
                        MoveSpeed,
                        AnimationSpeed,
                        ActiveMoveSpeedMultiplier,
                        _isJoystickControlled ? _lastRawStickMagnitude : 0f,
                        CurrentAction,
                        isInSafeZone,
                        IsCurrentlyRunning,
                        ContinuousMoveSeconds);
                }
            }
        }


        private void UpdateMoveTargetPosition(GameTime time)
        {
            if (_isJoystickControlled)
                return;

            if (_holdPosition && MoveTargetPosition != Vector3.Zero)
                return;

            if (MoveTargetPosition == Vector3.Zero)
            {
                _holdPosition = false;
                _walkDirection = Vector2.Zero;
                MoveTargetPosition = TargetPosition;
                UpdateCameraPosition(MoveTargetPosition, snapCamera: true);
                return;
            }

            float deltaTime = MathF.Min(MathF.Max((float)time.ElapsedGameTime.TotalSeconds, 0f), 0.1f);
            float remainingDistance = MoveSpeed * deltaTime;
            bool smooth = Constants.SMOOTH_PATH_CORNERS;
            bool continuous = Constants.CONTINUOUS_PATH_WALK;

            const int maxWaypointsPerFrame = 8;
            Vector3 position = MoveTargetPosition;
            for (int i = 0; i < maxWaypointsPerFrame && remainingDistance > 0.0001f; i++)
            {
                Vector3 targetPosition = TargetPosition;
                Vector3 toTarget = targetPosition - position;
                float distanceSq = toTarget.LengthSquared();
                bool hasNext = continuous && _currentPath != null && _currentPath.Count > 0;

                if (hasNext && distanceSq <= (smooth ? PathCornerRadius * PathCornerRadius : 0.01f))
                {
                    MoveTowards(_currentPath.Dequeue(), time);
                    continue;
                }

                if (distanceSq <= 0.01f)
                {
                    position = targetPosition;
                    if (_currentPath != null && _currentPath.Count > 0)
                    {
                        MoveTowards(_currentPath.Dequeue(), time);
                        continue;
                    }

                    _walkDirection = Vector2.Zero;
                    if (!_isPathPending)
                        _movementIntent = false;
                    MoveTargetPosition = position;
                    UpdateCameraFollow(0f, snap: false);
                    return;
                }

                float distance = MathF.Sqrt(distanceSq);
                Vector2 desired = new Vector2(toTarget.X, toTarget.Y) / distance;
                Vector2 direction = desired;

                // Curve corners only while walking a multi-tile path; go straight to the final tile.
                if (smooth && _walkDirection != Vector2.Zero && (hasNext || distance > PathCornerRadius * 2f))
                    direction = TurnTowards(_walkDirection, desired, PathTurnRate * deltaTime);

                if (!hasNext && remainingDistance >= distance)
                {
                    position = targetPosition;
                    remainingDistance -= distance;

                    if (_currentPath != null && _currentPath.Count > 0)
                    {
                        MoveTowards(_currentPath.Dequeue(), time);
                        if (remainingDistance <= 0.0001f)
                        {
                            _walkDirection = direction;
                            UpdateFacingFromVector(_walkDirection);
                            MoveTargetPosition = position;
                            UpdateCameraFollow(0f, snap: false);
                            return;
                        }
                        continue;
                    }

                    _walkDirection = Vector2.Zero;
                    if (!_isPathPending)
                        _movementIntent = false;
                    MoveTargetPosition = position;
                    UpdateCameraFollow(0f, snap: false);
                    return;
                }

                float move = hasNext
                    ? MathF.Min(remainingDistance, MathF.Max(distance - (smooth ? PathCornerRadius : 0f) + 0.5f, 0.5f))
                    : MathF.Min(remainingDistance, distance);
                position += new Vector3(direction * move, toTarget.Z / distance * move);
                _walkDirection = direction;
                remainingDistance -= move;
            }

            if (_walkDirection != Vector2.Zero)
                UpdateFacingFromVector(_walkDirection);

            MoveTargetPosition = position;
            UpdateCameraFollow(0f, snap: false);
        }

        private void UpdateCameraPosition(Vector3 position, bool snapCamera = false)
        {
            MoveTargetPosition = position;
            if (!IsMainWalker) return;

            UpdateCameraFollow(0f, snap: snapCamera);
        }

        /// <summary>
        /// Immediately snaps the follow camera and its smoothing state to the walker's current world position.
        /// Used after map warps so the camera never drags from (0,0,0) or the previous map.
        /// </summary>
        public void SnapCameraToCurrentPosition()
        {
            if (MoveTargetPosition == Vector3.Zero)
                MoveTargetPosition = Position;
            _cameraFollowInitialized = false;
            _smoothedCameraHeight = float.NaN;
            _cameraHeightFrame = int.MinValue;
            UpdateCameraFollow(0f, snap: true);
        }

        private void UpdateCameraFollow(float deltaTime, bool snap)
        {
            if (!IsMainWalker) return;

            Vector3 desiredTarget = MoveTargetPosition;
            if (snap || !_cameraFollowInitialized || Vector3.DistanceSquared(_smoothedCameraTarget, desiredTarget) > CameraSnapDistance * CameraSnapDistance)
            {
                _smoothedCameraTarget = desiredTarget;
                _smoothedCameraHeight = _cameraHeightFrom = desiredTarget.Z;
                _cameraHeightFrame = MuGame.FrameIndex;
                _cameraFollowInitialized = true;
            }
            else
            {
                float targetZ = SmoothCameraHeight(desiredTarget.Z);
                if (deltaTime > 0f)
                {
                    float alpha = 1f - MathF.Exp(-CameraFollowSharpness * deltaTime);
                    _smoothedCameraTarget.X = MathHelper.Lerp(_smoothedCameraTarget.X, desiredTarget.X, alpha);
                    _smoothedCameraTarget.Y = MathHelper.Lerp(_smoothedCameraTarget.Y, desiredTarget.Y, alpha);
                    if (MathF.Abs(_smoothedCameraTarget.X - desiredTarget.X) < 0.05f) _smoothedCameraTarget.X = desiredTarget.X;
                    if (MathF.Abs(_smoothedCameraTarget.Y - desiredTarget.Y) < 0.05f) _smoothedCameraTarget.Y = desiredTarget.Y;
                }
                _smoothedCameraTarget.Z = targetZ;
            }

            float x = _currentCameraDistance * MathF.Cos(_cameraPitch) * MathF.Sin(_cameraYaw);
            float y = _currentCameraDistance * MathF.Cos(_cameraPitch) * MathF.Cos(_cameraYaw);
            float z = _currentCameraDistance * MathF.Sin(_cameraPitch);
            var cameraOffset = new Vector3(x, y, z);

            Vector3 camPos = _smoothedCameraTarget + cameraOffset;
            if (World?.Terrain != null)
            {
                float terrainZ = World.Terrain.RequestTerrainHeight(camPos.X, camPos.Y);
                float minCamZ = terrainZ + 120f;
                if (camPos.Z < minCamZ)
                    camPos.Z = minCamZ;
            }

            Camera.Instance.FOV = 35 * Constants.FOV_SCALE;
            Camera.Instance.Position = camPos;
            Camera.Instance.Target = _smoothedCameraTarget;
        }

        private void MoveTowards(Vector2 target, GameTime gameTime)
        {
            _holdPosition = false;
            Location = target;

            if (this is MonsterObject monster)
            {
                // Check if a one-shot animation is currently playing
                if (_animationController?.IsOneShotPlaying == true)
                {
                    // Don't override the animation if a one-shot is playing
                    // Debug.WriteLine($"[WalkerObject] Monster one-shot animation is playing, not overriding with walk animation");
                    return;
                }

                const int MONSTER_ACTION_WALK = (int)MonsterActionType.Walk;
                int moveAction = MONSTER_ACTION_WALK;
                if (Model?.Actions?.Length > (int)MonsterActionType.Run &&
                    Model.Actions[(int)MonsterActionType.Run]?.NumAnimationKeys > 0)
                {
                    // Optionally choose run instead of walk here
                }

                if (CurrentAction != moveAction)
                {
                    // Debug.WriteLine($"[WalkerObject] Monster starting walk animation: {moveAction}");
                    PlayAction((byte)moveAction);
                }
            }
        }

        private void HandleMouseInput()
        {
            var mouseState = MuGame.Instance.Mouse;
            int currentScroll = mouseState.ScrollWheelValue;
            int scrollDiff = currentScroll - _previousScrollValue;
            if (scrollDiff != 0 && _mouseScroolToZoom)
            {
                float zoomChange = scrollDiff / 120f * 100f;
                _targetCameraDistance = MathHelper.Clamp(
                    _targetCameraDistance - zoomChange,
                    _minCameraDistance,
                    _maxCameraDistance);
            }
            _previousScrollValue = currentScroll;

            if (mouseState.MiddleButton == ButtonState.Pressed)
            {
                if (!_isRotating)
                {
                    _isRotating = true;
                    _wasRotating = false;
                }
                else
                {
                    var delta = (mouseState.Position - MuGame.Instance.PrevMouseState.Position).ToVector2();
                    if (delta.LengthSquared() > 0)
                    {
                        _cameraYaw -= delta.X * _rotationSensitivity;
                        _cameraPitch = MathHelper.Clamp(_cameraPitch - delta.Y * _rotationSensitivity, _minPitch, _maxPitch);
                        _cameraYaw = MathHelper.WrapAngle(_cameraYaw);
                        _wasRotating = true;
                    }
                }
            }
            else if (mouseState.MiddleButton == ButtonState.Released &&
                     MuGame.Instance.PrevMouseState.MiddleButton == ButtonState.Pressed)
            {
                if (!_wasRotating)
                {
                    _targetCameraDistance = _defaultCameraDistance;
                    _cameraYaw = _defaultCameraYaw;
                    _cameraPitch = _defaultCameraPitch;
                }
                _isRotating = false;
                _wasRotating = false;
            }
        }

        /// <summary>
        /// Hook for derived walkers to run logic after input but before position/rotation updates.
        /// </summary>
        protected virtual void BeforeUpdatePosition(GameTime gameTime)
        {
        }

        /// <summary>
        /// Hook for derived walkers to refresh MoveSpeed before stepping continuous movement on the same frame.
        /// </summary>
        protected virtual void PrepareSpeedForMovement(WorldControl world, float deltaSeconds)
        {
        }

        /// <summary>
        /// Sets a continuous facing angle (Z, in radians) without changing <see cref="Direction"/>.
        /// Useful for MU-like stand rotation behaviors which are not limited to 8 directions.
        /// </summary>
        protected void SetFacingAngleZ(float angleZ, bool immediate = false)
        {
            angleZ = MathHelper.WrapAngle(angleZ);
            _targetAngle = new Vector3(_targetAngle.X, _targetAngle.Y, angleZ);

            if (immediate)
            {
                Angle = new Vector3(Angle.X, Angle.Y, angleZ);
            }
        }

        protected void SnapFacingAngle(Vector3 angle)
        {
            Angle = angle;
            _targetAngle = angle;
        }

        private void UpdateFacingFromVector(Vector2 direction, bool immediate = false)
        {
            if (direction.LengthSquared() <= 0.0001f) return;

            float angleDeg = AngleUtils.CreateAngleDegrees(0f, 0f, direction.X, direction.Y);
            SetFacingAngleZ(MathHelper.ToRadians(angleDeg), immediate);
        }

        protected bool _movementIntent;
        protected bool _isJoystickControlled;
        protected bool _holdPosition;
        public bool MovementIntent => _movementIntent;

        // protected override void Dispose(bool disposing)
        // {
        //     if (disposing)
        //     {
        //         _animationController?.Dispose();
        //     }
        //     base.Dispose(disposing);
        // }

        protected virtual bool IsCurrentlyRunning => false;
        protected virtual float ContinuousMoveSeconds => 0f;

        /// <summary>
        /// Hook for derived walkers to reset walk-to-run timers when stopping, changing map, or entering safe zone.
        /// </summary>
        protected virtual void OnMovementStateReset()
        {
        }

        protected override void OnWorldChanged(WorldControl newWorld, WorldControl prevWorld)
        {
            base.OnWorldChanged(newWorld, prevWorld);
            OnMovementStateReset();
            UpdateCameraPosition(Position, snapCamera: true);
            UpdatePosition(new GameTime());
        }
    }
}
