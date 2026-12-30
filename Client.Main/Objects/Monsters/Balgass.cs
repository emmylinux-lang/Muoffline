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
    [NpcInfo(349, "Balgass")]
    public class Balgass : MonsterObject
    {
        public Balgass()
        {
            Children.Add(new GlowingEyesEffect { LeftEyeBone = 10, RightEyeBone = 9, GlowColor = new Color(50, 130, 255) });
        }

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"Monster/Monster90.bmd");
            await base.Load();
        }
    }
}