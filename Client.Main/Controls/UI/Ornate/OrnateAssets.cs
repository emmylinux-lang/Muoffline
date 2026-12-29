using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Ornate
{
    /// <summary>
    /// Textures of the ornate (MU-styled) UI kit: WebP files embedded from Assets/Interface/Ornate.
    /// Loaded lazily via TextureLoader (BundledUi fallback), returning null until ready so UI falls back cleanly.
    /// </summary>
    public static class OrnateAssets
    {
        public const string Root = "Interface/Ornate/";

        private static readonly ConcurrentDictionary<string, Task<Texture2D>> Tasks = new(StringComparer.OrdinalIgnoreCase);

        public static Texture2D Corner => Get("Frame/corner");
        public static Texture2D Background => Get("Frame/background");
        public static Texture2D Title => Get("Frame/title");
        public static Texture2D Divider => Get("Frame/divider");
        public static Texture2D Button => Get("Controls/button");
        public static Texture2D ButtonHover => Get("Controls/button_hover");
        public static Texture2D ButtonPrimary => Get("Controls/button_primary");
        public static Texture2D ButtonPrimaryHover => Get("Controls/button_primary_hover");
        public static Texture2D Card => Get("Controls/card");
        public static Texture2D CardSelected => Get("Controls/card_selected");
        public static Texture2D ProgressFrame => Get("Controls/progress_frame");
        public static Texture2D LoadingSigil => Get("Controls/loading_sigil");
        public static Texture2D ToggleOn => Get("Controls/toggle_on");
        public static Texture2D ToggleOff => Get("Controls/toggle_off");
        public static Texture2D SliderKnob => Get("Controls/slider_knob");
        public static Texture2D ArrowLeft => Get("Controls/arrow_left");
        public static Texture2D Close => Get("Controls/close");
        public static Texture2D HudBar => Get("Hud/bar");
        public static Texture2D HudOrbRing => Get("Hud/orb_ring");
        public static Texture2D HudSlot => Get("Hud/slot");
        public static Texture2D HudSlotActive => Get("Hud/slot_active");
        public static Texture2D HudLiquid => Get("Hud/liquid");

        private static readonly string[] KitPaths =
        {
            "Frame/corner", "Frame/background", "Frame/title", "Frame/divider",
            "Controls/button", "Controls/button_hover", "Controls/button_primary", "Controls/button_primary_hover",
            "Controls/card", "Controls/card_selected", "Controls/toggle_on", "Controls/toggle_off",
            "Controls/slider_knob", "Controls/arrow_left", "Controls/close",
            "Hud/bar", "Hud/orb_ring", "Hud/slot", "Hud/slot_active", "Hud/liquid"
        };

        public static Texture2D Icon(string name) => string.IsNullOrEmpty(name) ? null : Get("Icons/" + name);
        public static Texture2D Emblem(string name) => string.IsNullOrEmpty(name) ? null : Get("Emblems/" + name);

        public static Texture2D Get(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;

            Task<Texture2D> task = Tasks.GetOrAdd(path, Load);
            if (!task.IsCompletedSuccessfully)
                return null;

            Texture2D texture = task.Result;
            return texture != null && !texture.IsDisposed ? texture : null;
        }

        public static Task PreloadAsync(IEnumerable<string> paths = null)
        {
            var tasks = new List<Task>(KitPaths.Length);
            foreach (string path in KitPaths)
                tasks.Add(Tasks.GetOrAdd(path, Load));
            if (paths != null)
            {
                foreach (string path in paths)
                    tasks.Add(Tasks.GetOrAdd(path, Load));
            }
            return Task.WhenAll(tasks);
        }

        private static async Task<Texture2D> Load(string path)
        {
            try
            {
                return await TextureLoader.Instance.PrepareAndGetTexture(Root + path + ".webp").ConfigureAwait(false);
            }
            catch
            {
                return null;
            }
        }
    }
}
