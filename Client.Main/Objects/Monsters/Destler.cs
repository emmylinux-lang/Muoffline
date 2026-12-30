using Client.Main.Content;
using Microsoft.Xna.Framework;
using Client.Main.Objects.Effects;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Client.Main.Objects.Monsters
{
    public class Destler : MonsterObject
    {
        public Destler()
        {
            Children.Add(new GlowingEyesEffect { LeftEyeBone = 15, RightEyeBone = 14, GlowColor = new Color(40, 100, 255) });
        }

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"Monster/Monster169.bmd");
            await base.Load();
        }
    }
}
