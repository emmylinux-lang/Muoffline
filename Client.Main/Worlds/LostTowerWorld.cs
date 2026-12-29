using Client.Main.Controls;
using Client.Main.Core.Utilities;
using Client.Main.Objects.Worlds.LostTower;
using Microsoft.Xna.Framework;

namespace Client.Main.Worlds
{
    [WorldInfo(4, "Lost Tower")]
    public class LostTowerWorld : WalkableWorldControl
    {
        protected override void ConfigureWorldGlow(Client.Main.Graphics.SceneBloom glow)
        {
            glow.Tint = new Microsoft.Xna.Framework.Vector3(0.850f, 0.850f, 1.000f);
            glow.Saturation = 0.95f;
            glow.Contrast = 1.08f;
            glow.Lift = new Microsoft.Xna.Framework.Vector3(0.000f, 0.000f, 0.020f);
            glow.Vignette = 0.30f;
        }

        public override Client.Main.Graphics.HeightFogPreset HeightFog { get; } =
            new(new Microsoft.Xna.Framework.Vector3(0.140f, 0.110f, 0.200f), 0.42f, Falloff: 1f / 110f);

        public LostTowerWorld() : base(worldIndex: 5)
        {
            Terrain.AmbientLight = 0f;
            BackgroundMusicPath = "Music/lost_tower_b.mp3";
            AmbientSoundPath = "Sound/aTower.wav"; // Tower atmosphere
            Name = "Lost Tower";
        }

        public override void AfterLoad()
        {
            Vector2 defaultSpawn = new Vector2(208, 81);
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

        protected override void CreateMapTileObjects()
        {
            base.CreateMapTileObjects();
            MapTileObjects[18] = typeof(LightBeamObject);
        }
    }
}
