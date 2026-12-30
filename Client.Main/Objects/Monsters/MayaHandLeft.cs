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
    [NpcInfo(362, "Maya Hand Left")]
    public class MayaHandLeft : MonsterObject
    {
        public MayaHandLeft()
        {
            Children.Add(new GlowingEyesEffect { LeftEyeBone = 11, RightEyeBone = 5, GlowColor = new Color(30, 100, 255) });
        }

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"Monster/Monster119.bmd");
            await base.Load();
        }
    }
}