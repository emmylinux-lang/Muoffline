using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Client.Data.BMD;
using Client.Main.Graphics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Content
{
    public partial class BMDLoader
    {
        public int LastFrameCacheBypasses => 0;
        public int LastFrameCacheMissAsset => 0;
        public int LastFrameCacheMissColor => 0;
        public int LastFrameCacheMissIndexUpload => 0;
        public int LastFrameCacheMissInvalidEntry => 0;
        public int LastFrameCacheMissMesh => 0;
        public int LastFrameCacheMissMissingEntry => 0;
        public int LastFrameCacheMissOwner => 0;
        public int LastFrameCacheMissPose => 0;
        public int LastFrameCacheMissVertexCount => 0;
        public int LastFrameGpuBatchBuffersPruned => 0;
        public int LastFrameGpuMeshBuffersPruned => 0;
        public int LastFrameMeshTopologiesPruned => 0;
        public int LastFrameTopCacheMissModelCount => 0;
        public string LastFrameTopCacheMissModelName => string.Empty;
        public int MeshTopologyCacheCount => _gpuSkinBuffers.Count;
        public int GpuMeshBufferCacheCount => _gpuSkinBuffers.Count;
        public int GpuBatchBufferCacheCount => 0;

        private readonly struct GpuMeshCorner : IEquatable<GpuMeshCorner>
        {
            public readonly int VertexIndex;
            public readonly int NormalIndex;
            public readonly int TexCoordIndex;

            public GpuMeshCorner(int vertexIndex, int normalIndex, int texCoordIndex)
            {
                VertexIndex = vertexIndex;
                NormalIndex = normalIndex;
                TexCoordIndex = texCoordIndex;
            }

            public bool Equals(GpuMeshCorner other) =>
                VertexIndex == other.VertexIndex &&
                NormalIndex == other.NormalIndex &&
                TexCoordIndex == other.TexCoordIndex;

            public override bool Equals(object obj) => obj is GpuMeshCorner other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(VertexIndex, NormalIndex, TexCoordIndex);
        }

        private sealed class GpuSkinEntry
        {
            public VertexBuffer VertexBuffer;
            public IndexBuffer IndexBuffer;
            public int BoneCount;
        }

        private readonly object _gpuSkinBufferLock = new();
        private readonly Dictionary<MeshCacheKey, GpuSkinEntry> _gpuSkinBuffers = new();

        /// <summary>
        /// CPU copy of GPU-skinned geometry for a mesh (used by player composite merging).
        /// </summary>
        public bool TryGetSkinnedMeshGeometry(
            BMD asset,
            int meshIndex,
            out SkinnedVertexPositionColorNormalTexture[] vertices,
            out int[] indices,
            out int boneCount)
        {
            vertices = null;
            indices = null;
            boneCount = 0;

            if (asset?.Meshes == null || meshIndex < 0 || meshIndex >= asset.Meshes.Length)
                return false;

            var mesh = asset.Meshes[meshIndex];
            if (mesh?.Triangles == null || mesh.Vertices == null || mesh.Normals == null || mesh.TexCoords == null)
                return false;

            var cornerMap = new Dictionary<GpuMeshCorner, int>(mesh.Triangles.Length * 3);
            var cornerList = new List<GpuMeshCorner>(mesh.Triangles.Length * 3);
            var indexList = new List<int>(mesh.Triangles.Length * 3);

            for (int t = 0; t < mesh.Triangles.Length; t++)
            {
                var tri = mesh.Triangles[t];
                if (tri.Polygon < 3)
                    continue;

                int[] triIdx = new int[tri.Polygon];
                for (int k = 0; k < tri.Polygon; k++)
                {
                    var corner = new GpuMeshCorner(tri.VertexIndex[k], tri.NormalIndex[k], tri.TexCoordIndex[k]);
                    if (!cornerMap.TryGetValue(corner, out int idx))
                    {
                        idx = cornerList.Count;
                        cornerMap[corner] = idx;
                        cornerList.Add(corner);
                    }
                    triIdx[k] = idx;
                }

                indexList.Add(triIdx[0]);
                indexList.Add(triIdx[1]);
                indexList.Add(triIdx[2]);
                if (tri.Polygon == 4)
                {
                    indexList.Add(triIdx[0]);
                    indexList.Add(triIdx[2]);
                    indexList.Add(triIdx[3]);
                }
            }

            if (cornerList.Count == 0 || indexList.Count == 0)
                return false;

            vertices = new SkinnedVertexPositionColorNormalTexture[cornerList.Count];
            int maxBoneIndex = 0;
            for (int i = 0; i < cornerList.Count; i++)
            {
                var c = cornerList[i];
                var v = mesh.Vertices[c.VertexIndex];
                int posBone = v.Node >= 0 ? v.Node : 0;
                int nrmBone = mesh.Normals[c.NormalIndex].Node >= 0 ? mesh.Normals[c.NormalIndex].Node : posBone;
                if (posBone > maxBoneIndex) maxBoneIndex = posBone;
                if (nrmBone > maxBoneIndex) maxBoneIndex = nrmBone;

                var uv = mesh.TexCoords[c.TexCoordIndex];
                vertices[i] = new SkinnedVertexPositionColorNormalTexture(
                    v.Position,
                    Color.White,
                    mesh.Normals[c.NormalIndex].Normal,
                    new Vector2(uv.U, uv.V),
                    new Vector2(posBone, nrmBone));
            }

            indices = indexList.ToArray();
            boneCount = maxBoneIndex + 1;
            return true;
        }

        /// <summary>
        /// Builds or retrieves cached GPU-skinned vertex/index buffers for a mesh.
        /// Returns false on backends without GPU skinning support (e.g. OpenGL ES / iOS).
        /// </summary>
        public bool TryGetGpuSkinnedMeshBuffers(
            BMD asset,
            int meshIndex,
            out VertexBuffer vertexBuffer,
            out IndexBuffer indexBuffer,
            out int boneCount)
        {
            vertexBuffer = null;
            indexBuffer = null;
            boneCount = 0;

            if (asset?.Meshes == null || _graphicsDevice == null || _graphicsDevice.IsDisposed ||
                meshIndex < 0 || meshIndex >= asset.Meshes.Length)
                return false;

            var key = new MeshCacheKey(RuntimeHelpers.GetHashCode(asset), meshIndex);
            lock (_gpuSkinBufferLock)
            {
                if (_gpuSkinBuffers.TryGetValue(key, out var cached) &&
                    cached.VertexBuffer != null && !cached.VertexBuffer.IsDisposed &&
                    cached.IndexBuffer != null && !cached.IndexBuffer.IsDisposed)
                {
                    vertexBuffer = cached.VertexBuffer;
                    indexBuffer = cached.IndexBuffer;
                    boneCount = cached.BoneCount;
                    return true;
                }
            }

            if (!TryGetSkinnedMeshGeometry(asset, meshIndex, out var verts, out var inds, out boneCount))
                return false;

            try
            {
                var vb = new VertexBuffer(_graphicsDevice, SkinnedVertexPositionColorNormalTexture.VertexDeclaration, verts.Length, BufferUsage.WriteOnly);
                vb.SetData(verts);

                IndexBuffer ib;
                if (verts.Length <= ushort.MaxValue)
                {
                    var inds16 = new ushort[inds.Length];
                    for (int i = 0; i < inds.Length; i++)
                        inds16[i] = (ushort)inds[i];
                    ib = new IndexBuffer(_graphicsDevice, IndexElementSize.SixteenBits, inds16.Length, BufferUsage.WriteOnly);
                    ib.SetData(inds16);
                }
                else
                {
                    ib = new IndexBuffer(_graphicsDevice, IndexElementSize.ThirtyTwoBits, inds.Length, BufferUsage.WriteOnly);
                    ib.SetData(inds);
                }

                lock (_gpuSkinBufferLock)
                {
                    _gpuSkinBuffers[key] = new GpuSkinEntry
                    {
                        VertexBuffer = vb,
                        IndexBuffer = ib,
                        BoneCount = boneCount
                    };
                }

                vertexBuffer = vb;
                indexBuffer = ib;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
