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
    public class Medusa : MonsterObject
    {
        public Medusa()
        {
            Children.Add(new GlowingEyesEffect { LeftEyeBone = 35, RightEyeBone = 34, GlowColor = new Color(70, 160, 255) });
        }

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"Monster/Monster193.bmd");
            await base.Load();
        }
    }
}
