using Client.Main.Content;
using Client.Main.Objects.Effects;
using Microsoft.Xna.Framework;
using System.Threading.Tasks;

namespace Client.Main.Objects.Monsters
{
    [NpcInfo(576, "Narcondra")]
    public class NarCondra : MonsterObject
    {
        public NarCondra()
        {
            Children.Add(new GlowingEyesEffect { LeftEyeBone = 9, RightEyeBone = 9, GlowColor = new Color(60, 150, 255) });
        }

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"Monster/Monster217.bmd");
            await base.Load();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            BlendMesh = 4;
        }
    }
}
