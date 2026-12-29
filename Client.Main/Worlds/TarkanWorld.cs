using Client.Main.Controls;
using Client.Main.Core.Utilities;
using Client.Main.Objects.Worlds.Tarkan;
using Microsoft.Xna.Framework;

namespace Client.Main.Worlds
{
    [WorldInfo(8, "Tarkan")]
    public class TarkanWorld : WalkableWorldControl
    {
        protected override void ConfigureWorldGlow(Client.Main.Graphics.SceneBloom glow)
        {
            glow.Tint = new Microsoft.Xna.Framework.Vector3(1.000f, 0.850f, 0.650f);
            glow.Saturation = 1.02f;
            glow.Contrast = 1.06f;
            glow.Lift = new Microsoft.Xna.Framework.Vector3(0.025f, 0.015f, 0.000f);
            glow.Vignette = 0.24f;
        }

        public override Client.Main.Graphics.HeightFogPreset HeightFog { get; } =
            new(new Microsoft.Xna.Framework.Vector3(0.600f, 0.450f, 0.300f), 0.45f);

        public TarkanWorld() : base(worldIndex: 9) // TARKAN
        {
            Name = "Tarkan";
            BackgroundMusicPath = "Music/tarkan.mp3";
        }

        public override void AfterLoad()
        {
            Vector2 defaultSpawn = new Vector2(200, 58);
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

            // SourceMain WaterMove: WD_8TARKAN = (WorldTime % 40000) * 0.000025f -> 0.025 UV/s
            Terrain.WaterSpeed = 0.025f;

            base.AfterLoad();
        }

        protected override void CreateMapTileObjects()
        {
            base.CreateMapTileObjects();
            MapTileObjects[82] = typeof(LightBeamObject);
            MapTileObjects[7] = typeof(LavaObject);
            MapTileObjects[8] = typeof(FlagObject);
            MapTileObjects[6] = typeof(GrassObject);
            MapTileObjects[15] = typeof(GrassObject);
            MapTileObjects[16] = typeof(GrassObject);
            MapTileObjects[17] = typeof(GrassObject);
            MapTileObjects[18] = typeof(GrassObject);
            MapTileObjects[19] = typeof(GrassObject);
            MapTileObjects[22] = typeof(GrassObject);
            MapTileObjects[33] = typeof(TreeObject);
            MapTileObjects[35] = typeof(GrassObject);
        }
    }
}
