using System.Threading;
using System.Threading.Tasks;
using Client.Data.Texture;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Content
{
    public class ClientTexture
    {
        public TextureData Info { get; set; }
        public TextureScript Script { get; set; }
        public Texture2D Texture { get; set; }
        public byte[] DecompressedData { get; set; }
        public bool LoadFailed { get; set; }
        public DateTime LastAccessUtc { get; set; } = DateTime.UtcNow;

        // 0 = idle, 1 = background decompression running, 2 = completed
        internal int DecompressState;
        // 0 = not queued for main-thread upload, 1 = queued
        internal int UploadQueued;
        private TaskCompletionSource<Texture2D> _uploadTcs;

        internal TaskCompletionSource<Texture2D> GetOrCreateUploadTcs()
        {
            var existing = Volatile.Read(ref _uploadTcs);
            if (existing != null)
                return existing;

            var created = new TaskCompletionSource<Texture2D>(TaskCreationOptions.RunContinuationsAsynchronously);
            return Interlocked.CompareExchange(ref _uploadTcs, created, null) ?? created;
        }

        internal void CompleteUpload(Texture2D texture)
        {
            var tcs = Interlocked.Exchange(ref _uploadTcs, null);
            tcs?.TrySetResult(texture);
        }
    }
}
