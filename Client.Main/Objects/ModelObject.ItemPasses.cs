using Client.Main.Content;
using Client.Main.Graphics;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;

namespace Client.Main.Objects
{
    public partial class ModelObject
    {
        private static readonly ConcurrentDictionary<string, Texture2D> s_itemPassTextures = new();

        /// <summary>Loads (once) and returns an effect texture used by item passes; null until ready.</summary>
        protected static Texture2D GetItemPassTexture(string path)
        {
            if (s_itemPassTextures.TryGetValue(path, out var texture))
                return texture;

            s_itemPassTextures[path] = null;
            _ = LoadItemPassTextureAsync(path);
            return null;
        }

        private static async Task LoadItemPassTextureAsync(string path)
        {
            try
            {
                s_itemPassTextures[path] = await TextureLoader.Instance.PrepareAndGetTexture(path).ConfigureAwait(false);
            }
            catch
            {
                // A missing effect texture only skips the pass.
            }
        }

        /// <summary>
        /// RenderPartObjectBody (ZzzObject.cpp): Storm Crow, Thunder Hawk and Hurricane armor parts
        /// first draw an opaque RENDER_TEXTURE | RENDER_CHROME pass with BITMAP_CHROME+1 (bab2), then
        /// the regular texture on top, so the chrome shows through the cut-out parts.
        /// </summary>
        protected void DrawArmorSetChromeUnderlay()
        {
            if (MaterialItemGroup < 8 || MaterialItemGroup > 11 || Hidden || !Visible || Model?.Meshes == null)
                return;

            Vector3 tint;
            switch (MaterialItemIndex)
            {
                case 15: tint = Vector3.One; break;                       // Storm Crow
                case 20: tint = new Vector3(0.85f, 0.85f, 1.2f); break;   // Thunder Hawk
                case 23: tint = new Vector3(0.3f, 0.8f, 1f); break;       // Hurricane
                default: return;
            }

            Texture2D chrome = GetItemPassTexture("Effect/bab2.jpg");
            if (chrome == null)
                return;

            for (int mesh = 0; mesh < Model.Meshes.Length; mesh++)
            {
                DrawMeshItemOverlay(mesh, ItemOverlayMode.Chrome, tint, chrome, blend: ItemOverlayBlend.Opaque);
            }
        }

        // ───────────── RenderPartObjectBody passes of special items ─────────────

        private Player.WeaponMeshPasses.Spec SpecialItemSpec => Player.WeaponMeshPasses.Find(MaterialItemGroup, MaterialItemIndex);

        /// <summary>Meshes the original never draws in the base pass of a special item.</summary>
        protected bool IsSpecialItemOverlayOnlyMesh(int mesh) => SpecialItemSpec?.OverlayOnly(mesh) == true;

        /// <summary>Draws the extra RENDER_BRIGHT / chrome / metal passes of special items.</summary>
        protected void DrawSpecialItemPasses(GameTime gameTime)
        {
            var spec = SpecialItemSpec;
            if (spec == null || Hidden || !Visible || Model?.Meshes == null || Status != GameControlStatus.Ready)
                return;

            double time = gameTime.TotalGameTime.TotalMilliseconds;
            foreach (var pass in spec.Passes)
            {
                if (pass.Mesh < 0 || pass.Mesh >= Model.Meshes.Length)
                    continue;

                Texture2D texture = pass.Texture != null ? GetItemPassTexture(pass.Texture) : null;
                if (pass.Texture != null && texture == null)
                    continue;

                ItemOverlayMode mode = pass.Mode switch
                {
                    Player.WeaponMeshPasses.Mode.Chrome => ItemOverlayMode.Chrome,
                    Player.WeaponMeshPasses.Mode.ClampedTexture => ItemOverlayMode.ClampedTexture,
                    Player.WeaponMeshPasses.Mode.Metal => ItemOverlayMode.Metal,
                    Player.WeaponMeshPasses.Mode.Chrome4 => ItemOverlayMode.Chrome4,
                    Player.WeaponMeshPasses.Mode.Chrome5 => ItemOverlayMode.Chrome5,
                    _ => ItemOverlayMode.Texture,
                };
                ItemOverlayBlend blend = pass.Opaque ? ItemOverlayBlend.Opaque
                    : pass.BlendAlpha >= 0f ? ItemOverlayBlend.Alpha
                    : ItemOverlayBlend.Additive;
                DrawMeshItemOverlay(pass.Mesh, mode, pass.Color(time), texture, pass.Uv?.Invoke(time) ?? Vector2.Zero,
                    blend, pass.BlendAlpha >= 0f ? pass.BlendAlpha : 1f);
            }
        }

        /// <summary>
        /// Draws PC-room chrome/metal passes when enabled on a part.
        /// </summary>
        public bool PcRoomEffect
        {
            get => _pcRoomEffect;
            set
            {
                if (_pcRoomEffect == value)
                    return;
                _pcRoomEffect = value;
                InvalidateBuffers(BufferFlagAll);
            }
        }

        private bool _pcRoomEffect;

        protected void DrawPcRoomPasses()
        {
            if (!PcRoomEffect || Hidden || !Visible || Model?.Meshes == null || Model.Meshes.Length == 0 ||
                Status != GameControlStatus.Ready)
                return;

            var texture = GetItemPassTexture("Effect/eff_lighting.jpg");
            if (texture == null)
                return;

            var tint = new Vector3(0.9f, 0.7f, 1f);
            DrawMeshItemOverlay(0, ItemOverlayMode.Chrome, tint, texture);
            DrawMeshItemOverlay(0, ItemOverlayMode.Metal, tint, texture);
        }
    }
}
