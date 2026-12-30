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
    public class GrandWizard : MonsterObject
    {
        public GrandWizard()
        {
            Children.Add(new GlowingEyesEffect { LeftEyeBone = 33, RightEyeBone = 79, GlowColor = new Color(60, 140, 255) });
        }

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"Monster/Monster176.bmd");
            await base.Load();
        }
    }
}
