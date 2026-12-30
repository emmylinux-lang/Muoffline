using Client.Main.Configuration;
using Client.Main.Controls;
using Client.Main.Core.Utilities;
using Client.Main.Objects.Worlds.Devias;
using Microsoft.Xna.Framework;
using System.Threading.Tasks;

namespace Client.Main.Worlds
{
    [WorldInfo(2, "Devias")]
    public class DeviasWorld : WalkableWorldControl
    {
        protected override void ConfigureWorldGlow(Client.Main.Graphics.SceneBloom glow)
        {
            glow.Tint = new Microsoft.Xna.Framework.Vector3(0.850f, 0.920f, 1.000f);
            glow.Saturation = 0.98f;
            glow.Contrast = 1.06f;
            glow.Lift = new Microsoft.Xna.Framework.Vector3(0.010f, 0.015f, 0.030f);
            glow.Vignette = 0.22f;
        }

        public override Client.Main.Graphics.HeightFogPreset HeightFog { get; } =
            new(new Microsoft.Xna.Framework.Vector3(0.750f, 0.800f, 0.880f), 0.40f);

        private DeviasSnowAmbientEffect _snowEffect;
        public DeviasWorld() : base(worldIndex: 3)
        {
            BackgroundMusicPath = "Music/Devias.mp3";
            AmbientSoundPath = "Sound/aWind.wav"; // Wind ambient for open spaces
            Name = "Devias";
        }

        public override async Task Load()
        {
            var snowSettings = MuGame.AppSettings?.Environment?.DeviasSnow;
            if (snowSettings?.Enabled != false)
            {
                _snowEffect = new DeviasSnowAmbientEffect(this, snowSettings ?? new DeviasSnowEffectSettings());
                Objects.Add(_snowEffect);
            }

            await base.Load();
        }

        public override void AfterLoad()
        {
            Vector2 defaultSpawn = new Vector2(219, 24);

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

            Terrain.ConfigureGrass(brightness: 1.0f, textureIndices: new byte[] { 1 });
            Terrain.ConfigureDeviasSnow(MuGame.AppSettings?.Environment?.DeviasGroundSnow ?? new DeviasGroundSnowSettings());

            base.AfterLoad();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (Status == Models.GameControlStatus.Ready)
                Terrain.UpdateDeviasSnow(gameTime, this);
        }

        protected override void CreateMapTileObjects()
        {
            base.CreateMapTileObjects();

            MapTileObjects[0] = typeof(TreeObject);
            MapTileObjects[75] = typeof(TreeObject);

            MapTileObjects[19] = typeof(AuroraObject);
            MapTileObjects[20] = typeof(SteelDoorObject);

            MapTileObjects[65] = typeof(SteelDoorObject);
            MapTileObjects[67] = typeof(SteelDoorObject);

            MapTileObjects[86] = typeof(SteelDoorObject); // Sliding doors

            for (var i = 76; i < 79; i++)
                MapTileObjects[i] = typeof(HouseWallObject); // Wall

            for (var i = 81; i < 83; i++)
                MapTileObjects[i] = typeof(HouseWallObject); // Roof

            for (var i = 83; i < 86; i++)
                MapTileObjects[i] = typeof(FlagObject);

            for (var i = 88; i < 89; i++)
                MapTileObjects[i] = typeof(SteelDoorObject);

            MapTileObjects[91] = typeof(RestPlaceObject);

            MapTileObjects[98] = typeof(HouseWallObject); // Roof
            MapTileObjects[99] = typeof(HouseWallObject); // Roof
        }

        public override void Dispose()
        {
            if (_snowEffect != null)
            {
                Objects.Remove(_snowEffect);
                _snowEffect.Dispose();
                _snowEffect = null;
            }

            base.Dispose();
        }
    }
}
