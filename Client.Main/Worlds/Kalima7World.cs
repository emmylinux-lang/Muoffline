using Client.Main.Core.Utilities;

namespace Client.Main.Worlds
{
    [WorldInfo(36, "Kalima 7")]
    public class Kalima7World : S6EventWorldBase
    {
        protected override void ConfigureWorldGlow(Client.Main.Graphics.SceneBloom glow)
        {
            glow.Tint = new Microsoft.Xna.Framework.Vector3(0.850f, 1.000f, 0.950f);
            glow.Saturation = 0.95f;
            glow.Contrast = 1.06f;
            glow.Lift = new Microsoft.Xna.Framework.Vector3(0.000f, 0.010f, 0.010f);
            glow.Vignette = 0.30f;
        }

        public override Client.Main.Graphics.HeightFogPreset HeightFog { get; } =
            new(new Microsoft.Xna.Framework.Vector3(0.120f, 0.180f, 0.180f), 0.45f);

        public Kalima7World() : base(worldIndex: 25, name: "Kalima 7")
        {
        }
    }
}
