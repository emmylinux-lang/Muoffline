using Client.Data.BMD;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Graphics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Client.Main.Objects.Worlds.SelectWrold
{
    /// <summary>
    /// Waterfall sheet for SelectWorld. Uses SceneWater.fx (Waterfall) for dual-layer scrolling,
    /// wobble, streaks, lip foam, and mist fade when available on Medium/High; falls back cleanly
    /// to UV scrolling otherwise.
    /// </summary>
    public class WaterFallObject : ModelObject
    {
        private const float TEXTURE_SCROLL_SPEED = 0.5f;
        private static readonly int[] QuadCorners = { 0, 1, 2, 0, 2, 3 };

        private double _accumulatedTime;
        private BMDTexCoord[][] _originalTexCoords;
        private VertexPositionColorTexture[] _vertices;
        private Texture2D _texture;
        private WaterfallMist _mist;

        private bool UsesShader =>
            Constants.ENABLE_MENU_SCENE_EFFECTS &&
            Constants.ENABLE_WORLD_BLOOM &&
            _vertices != null &&
            _texture is { IsDisposed: false } &&
            GraphicsManager.Instance?.SceneWaterEffect is { IsDisposed: false };

        public override async Task Load()
        {
            var idx = (Type + 1).ToString().PadLeft(2, '0');
            Model = await BMDLoader.Instance.Prepare($"Object94/Object{idx}.bmd");
            await base.Load();

            if (Model?.Meshes != null && Model.Meshes.Length > 0)
            {
                _originalTexCoords = new BMDTexCoord[Model.Meshes.Length][];
                for (int meshIndex = 0; meshIndex < Model.Meshes.Length; meshIndex++)
                {
                    var mesh = Model.Meshes[meshIndex];
                    if (mesh.TexCoords != null && mesh.TexCoords.Length > 0)
                    {
                        _originalTexCoords[meshIndex] = new BMDTexCoord[mesh.TexCoords.Length];
                        Array.Copy(mesh.TexCoords, _originalTexCoords[meshIndex], mesh.TexCoords.Length);
                    }
                }

                string texturePath = BMDLoader.Instance.GetTexturePath(Model, Model.Meshes[0].TexturePath);
                if (!string.IsNullOrEmpty(texturePath))
                    _texture = await TextureLoader.Instance.PrepareAndGetTexture(texturePath);
            }
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            if (_vertices == null && Status == Models.GameControlStatus.Ready && Constants.ENABLE_WORLD_BLOOM)
                BuildGeometry();

            if (UsesShader)
                return;

            if (Model?.Meshes == null || Model.Meshes.Length == 0 || _originalTexCoords == null)
                return;

            _accumulatedTime += gameTime.ElapsedGameTime.TotalSeconds;
            float totalOffset = (float)(_accumulatedTime * TEXTURE_SCROLL_SPEED);

            for (int meshIndex = 0; meshIndex < Model.Meshes.Length; meshIndex++)
            {
                var mesh = Model.Meshes[meshIndex];
                if (mesh.TexCoords == null || _originalTexCoords[meshIndex] == null)
                    continue;

                int texCoordCount = Math.Min(mesh.TexCoords.Length, _originalTexCoords[meshIndex].Length);
                for (int i = 0; i < texCoordCount; i++)
                {
                    var newCoord = _originalTexCoords[meshIndex][i];
                    newCoord.V -= totalOffset;
                    mesh.TexCoords[i] = newCoord;
                }
            }

            InvalidateBuffers();
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            if (UsesShader && Camera.Instance != null)
            {
                var effect = GraphicsManager.Instance.SceneWaterEffect;
                var tech = effect?.Techniques["Waterfall"];
                if (tech != null)
                {
                    var gd = GraphicsDevice;
                    var prevBlend = gd.BlendState;
                    var prevDepth = gd.DepthStencilState;
                    var prevRaster = gd.RasterizerState;
                    try
                    {
                        effect.CurrentTechnique = tech;
                        effect.Parameters["WorldViewProjection"]?.SetValue(Camera.Instance.View * Camera.Instance.Projection);
                        effect.Parameters["Time"]?.SetValue((float)(gameTime.TotalGameTime.TotalSeconds % 3600.0));
                        effect.Parameters["Intensity"]?.SetValue(0.75f);
                        effect.Parameters["Tint"]?.SetValue(new Vector3(0.8f, 0.92f, 1.08f));
                        effect.Parameters["FoamColor"]?.SetValue(new Vector3(0.55f, 0.75f, 0.85f));
                        effect.Parameters["ScrollA"]?.SetValue(0.55f);
                        effect.Parameters["ScrollB"]?.SetValue(0.85f);
                        (effect.Parameters["WaterTexture"] ?? effect.Parameters["WaterSampler"])?.SetValue(_texture);

                        gd.BlendState = BlendState.Additive;
                        gd.DepthStencilState = DepthStencilState.DepthRead;
                        gd.RasterizerState = RasterizerState.CullNone;

                        foreach (var pass in effect.CurrentTechnique.Passes)
                        {
                            pass.Apply();
                            gd.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, 0, _vertices.Length / 3);
                        }
                    }
                    finally
                    {
                        gd.BlendState = prevBlend;
                        gd.DepthStencilState = prevDepth;
                        gd.RasterizerState = prevRaster;
                    }
                    return;
                }
            }

            var prevSamplerState = GraphicsDevice.SamplerStates[0];
            GraphicsDevice.SamplerStates[0] = SamplerState.LinearWrap;
            base.Draw(gameTime);
            GraphicsDevice.SamplerStates[0] = prevSamplerState;
        }

        public override void DrawAfter(GameTime gameTime)
        {
            if (!UsesShader)
                base.DrawAfter(gameTime);
        }

        private bool BuildGeometry()
        {
            var bones = BoneTransform;
            if (Model?.Meshes == null || bones == null)
                return false;

            Matrix world = WorldPosition;
            var positions = new List<Vector3>();
            var texCoords = new List<Vector2>();
            foreach (var mesh in Model.Meshes)
            {
                if (mesh?.Triangles == null || mesh.Vertices == null || mesh.TexCoords == null)
                    continue;

                foreach (var triangle in mesh.Triangles)
                {
                    int corners = triangle.Polygon == 4 ? 4 : 3;
                    for (int k = 0; k < (corners == 4 ? 6 : 3); k++)
                    {
                        int c = corners == 4 ? QuadCorners[k] : k;
                        var vertex = mesh.Vertices[triangle.VertexIndex[c]];
                        Matrix bone = vertex.Node >= 0 && vertex.Node < bones.Length ? bones[vertex.Node] : Matrix.Identity;
                        positions.Add(Vector3.Transform(Vector3.Transform(vertex.Position, bone), world));
                        var uv = mesh.TexCoords[triangle.TexCoordIndex[c]];
                        texCoords.Add(new Vector2(uv.U, uv.V));
                    }
                }
            }

            if (positions.Count == 0)
                return false;

            float top = float.MinValue, bottom = float.MaxValue;
            foreach (var p in positions)
            {
                top = MathF.Max(top, p.Z);
                bottom = MathF.Min(bottom, p.Z);
            }

            float height = MathF.Max(1f, top - bottom);
            _vertices = new VertexPositionColorTexture[positions.Count];
            for (int i = 0; i < positions.Count; i++)
            {
                float progress = (top - positions[i].Z) / height;
                float edge = MathHelper.Clamp(progress / 0.04f, 0f, 1f);
                _vertices[i] = new VertexPositionColorTexture(positions[i], new Color(0f, progress, 0f, edge), texCoords[i]);
            }

            SpawnMist(positions, bottom, height);
            return true;
        }

        private void SpawnMist(List<Vector3> positions, float bottom, float height)
        {
            if (_mist != null || World == null || !Constants.ENABLE_MENU_SCENE_EFFECTS)
                return;

            float top = bottom + height;
            if (!Band(positions, top - height * 0.62f, height * 0.08f, out Vector3 veilMin, out Vector3 veilMax) ||
                !Band(positions, top - height * 0.015f, height * 0.03f, out Vector3 lipMin, out Vector3 lipMax))
                return;

            _mist = new WaterfallMist(veilMin, veilMax, lipMin, lipMax, height) { World = World };
            World.Objects.Add(_mist);
            _ = _mist.Load();
        }

        private static bool Band(List<Vector3> positions, float z, float halfHeight, out Vector3 min, out Vector3 max)
        {
            min = new Vector3(float.MaxValue);
            max = new Vector3(float.MinValue);
            foreach (var p in positions)
            {
                if (MathF.Abs(p.Z - z) > halfHeight)
                    continue;
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            if (min.X == float.MaxValue)
                return false;
            min.Z = max.Z = z;
            return true;
        }

        public override void Dispose()
        {
            if (_mist != null)
            {
                World?.Objects.Remove(_mist);
                _mist.Dispose();
                _mist = null;
            }

            base.Dispose();
        }
    }
}
