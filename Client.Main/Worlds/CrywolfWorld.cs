using Client.Main.Controls;
using Client.Main.Core.Utilities;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Client.Main.Worlds
{
    [WorldInfo(34, "Crywolf")]
    internal class CrywolfWorld : WalkableWorldControl
    {
        protected override void ConfigureWorldGlow(Client.Main.Graphics.SceneBloom glow)
        {
            glow.Tint = new Microsoft.Xna.Framework.Vector3(0.950f, 0.900f, 1.000f);
            glow.Saturation = 1.00f;
            glow.Contrast = 1.06f;
            glow.Lift = new Microsoft.Xna.Framework.Vector3(0.005f, 0.000f, 0.012f);
            glow.Vignette = 0.26f;
        }

        public override Client.Main.Graphics.HeightFogPreset HeightFog { get; } =
            new(new Microsoft.Xna.Framework.Vector3(0.300f, 0.300f, 0.350f), 0.38f);

        public CrywolfWorld() : base(worldIndex: 35) // CRYWOLF
        {

        }

        public override void AfterLoad()
        {
            Vector2 defaultSpawn = new Vector2(121, 25);
            Walker.Reset();
            bool shouldUseDefaultSpawn = false;
            if (MuGame.Network == null ||
                MuGame.Network.CurrentState == Core.Client.ClientConnectionState.Initial ||
                MuGame.Network.CurrentState == Core.Client.ClientConnectionState.Disconnected)
            {
                shouldUseDefaultSpawn = true;
            }
            else if (Walker.Location == Vector2.Zero)
            {
                shouldUseDefaultSpawn = true;
            }
            if (shouldUseDefaultSpawn)
            {
                Walker.Location = defaultSpawn;
            }
            Walker.MoveTargetPosition = Walker.TargetPosition;
            Walker.Position = Walker.TargetPosition;
            
            base.AfterLoad();
        }
    }
}
