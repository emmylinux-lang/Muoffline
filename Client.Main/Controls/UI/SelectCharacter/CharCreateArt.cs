#nullable enable
using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using Client.Main.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.SelectCharacter
{
    /// <summary>
    /// Lazy loader and drawing helpers for Season 6 character selection/creation art
    /// embedded under Assets/Interface/CharCreate/*.OZT.
    /// Returns null until loaded so controls fall back gracefully with no flicker or crash.
    /// </summary>
    internal static class CharCreateArt
    {
        private const string Root = "Interface/CharCreate/";

        private static readonly ConcurrentDictionary<string, Task<Texture2D?>> Tasks =
            new(StringComparer.OrdinalIgnoreCase);

        private static bool _preloaded;

        public static Texture2D? CharSlots => Get("char_slots.OZT");
        public static Texture2D? SlotBorder => Get("borda_retangular.OZT");
        public static Texture2D? StartGame => Get("start_game.OZT");
        public static Texture2D? BackButton => Get("btn_back_new.OZT");
        public static Texture2D? DeleteButton => Get("btn_delete_new.OZT");
        public static Texture2D? PanelFrame => Get("panel_frame.OZT");
        public static Texture2D? NameDescription => Get("name_desc.OZT");
        public static Texture2D? NameInput => Get("name_input.OZT");
        public static Texture2D? NamePlate => Get("name_plate.OZT");
        public static Texture2D? OkCancel => Get("ok_cancel.OZT");
        public static Texture2D? ClassButton => Get("class_btn.OZT");
        public static Texture2D? DarkLabel => Get("dark_label.OZT");
        public static Texture2D? AttrRow => Get("attr_row.OZT");

        public static Texture2D? SpiderPortrait(int index) => index switch
        {
            0 => Get("spider_newface01.OZT"),
            1 => Get("spider_newface02.OZT"),
            2 => Get("spider_newface03.OZT"),
            3 => Get("spider_newface04.OZT"),
            4 => Get("spider_newface05.OZT"),
            5 => Get("spider_newface06.OZT"),
            _ => null
        };

        private static readonly string[] AllFiles =
        {
            "char_slots.OZT", "borda_retangular.OZT", "start_game.OZT",
            "btn_back_new.OZT", "btn_delete_new.OZT",
            "panel_frame.OZT", "name_desc.OZT", "name_input.OZT", "name_plate.OZT",
            "ok_cancel.OZT", "class_btn.OZT", "dark_label.OZT", "attr_row.OZT",
            "spider_newface01.OZT", "spider_newface02.OZT", "spider_newface03.OZT",
            "spider_newface04.OZT", "spider_newface05.OZT", "spider_newface06.OZT"
        };

        public static void Preload()
        {
            if (_preloaded)
                return;
            _preloaded = true;
            for (int i = 0; i < AllFiles.Length; i++)
                Tasks.GetOrAdd(AllFiles[i], Load);
        }

        private static Texture2D? Get(string file)
        {
            Task<Texture2D?> task = Tasks.GetOrAdd(file, Load);
            if (!task.IsCompletedSuccessfully)
                return null;
            Texture2D? tex = task.Result;
            return tex != null && !tex.IsDisposed ? tex : null;
        }

        private static async Task<Texture2D?> Load(string file)
        {
            try
            {
                return await TextureLoader.Instance.PrepareAndGetTexture(Root + file).ConfigureAwait(false);
            }
            catch
            {
                return null;
            }
        }

        public static bool IsUsable(Texture2D? texture) => texture != null && !texture.IsDisposed;

        public static Rectangle AspectFit(Rectangle destination, Rectangle source)
        {
            if (source.Width <= 0 || source.Height <= 0 || destination.Width <= 0 || destination.Height <= 0)
                return destination;

            float sourceAspect = source.Width / (float)source.Height;
            float destinationAspect = destination.Width / (float)destination.Height;
            Rectangle fitted = destination;

            if (destinationAspect > sourceAspect)
            {
                fitted.Width = Math.Max(1, (int)MathF.Round(destination.Height * sourceAspect));
                fitted.X = destination.Center.X - fitted.Width / 2;
            }
            else if (destinationAspect < sourceAspect)
            {
                fitted.Height = Math.Max(1, (int)MathF.Round(destination.Width / sourceAspect));
                fitted.Y = destination.Center.Y - fitted.Height / 2;
            }

            return fitted;
        }
    }
}
