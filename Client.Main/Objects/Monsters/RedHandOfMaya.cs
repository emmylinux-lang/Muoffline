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
    public class RedHandOfMaya : MonsterObject
    {
        public RedHandOfMaya()
        {
            Children.Add(new GlowingEyesEffect { LeftEyeBone = 20, RightEyeBone = 5, GlowColor = new Color(200, 60, 50) });
        }

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"Monster/Monster120.bmd");
            await base.Load();
        }
    }
}
