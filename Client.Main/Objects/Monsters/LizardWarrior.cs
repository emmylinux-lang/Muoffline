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
    [NpcInfo(290, "Lizard Warrior")]
    public class LizardWarrior : MonsterObject
    {
        public LizardWarrior()
        {
            Children.Add(new GlowingEyesEffect { LeftEyeBone = 42, RightEyeBone = 43, GlowColor = new Color(70, 180, 255) });
        }

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"Monster/Monster82.bmd");
            await base.Load();
        }
    }
}
