using Client.Main.Controllers;
using Client.Main.Objects;
using Client.Main.Objects.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;

namespace Client.Main.Controls.UI.Game
{
    public class VirtualJoystickControl : GameControl
    {
        private Vector2 _center;
        private Vector2 _thumbPosition;
        private bool _isDragging;
        private float _radius = 50f;

        public Vector2 DirectionVector { get; private set; }
        public bool IsActive => _isDragging;

        public VirtualJoystickControl()
        {
            Interactive = true;
            ControlSize = new Point(120, 120);
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            var mouse = MuGame.Instance.Mouse;
            Point displayPos = DisplayPosition;
            _center = new Vector2(displayPos.X + ControlSize.X * 0.5f, displayPos.Y + ControlSize.Y * 0.5f);

            bool leftPressed = mouse.LeftButton == ButtonState.Pressed;
            Vector2 mousePos = new Vector2(mouse.X, mouse.Y);

            if (leftPressed)
            {
                float dist = Vector2.Distance(mousePos, _center);
                if (!_isDragging && dist <= _radius * 1.5f)
                {
                    _isDragging = true;
                }

                if (_isDragging)
                {
                    Vector2 offset = mousePos - _center;
                    float currentDist = offset.Length();
                    if (currentDist > _radius)
                    {
                        offset = Vector2.Normalize(offset) * _radius;
                    }
                    _thumbPosition = offset;
                    
                    const float deadzone = 5f;
                    if (currentDist > deadzone)
                    {
                        DirectionVector = Vector2.Normalize(offset);
                        var scene = Scene as BaseScene;
                        if (scene?.World is WalkableWorldControl walkableWorld && walkableWorld.Walker is PlayerObject player && player.IsMainWalker)
                        {
                            player.MoveWithDirection(DirectionVector, 1.0f);
                        }
                    }
                    else
                    {
                        DirectionVector = Vector2.Zero;
                        var scene = Scene as BaseScene;
                        if (scene?.World is WalkableWorldControl walkableWorld && walkableWorld.Walker is PlayerObject player && player.IsMainWalker)
                        {
                            player.StopMovement();
                        }
                    }
                }
            }
            else
            {
                if (_isDragging)
                {
                    _isDragging = false;
                    _thumbPosition = Vector2.Zero;
                    DirectionVector = Vector2.Zero;
                    
                    var scene = Scene as BaseScene;
                    if (scene?.World is WalkableWorldControl walkableWorld && walkableWorld.Walker is PlayerObject player && player.IsMainWalker)
                    {
                        player.StopMovement();
                    }
                }
            }
        }

        // No override Draw needed if base GameControl doesn't define it or virtual Draw is not declared with SpriteBatch.

    }
}
