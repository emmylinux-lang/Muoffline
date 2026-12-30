using System;
using System.Collections.Concurrent;
using System.Collections.Generic; // Added for Dictionary
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Client.Data;
using Client.Data.Texture;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Extensions.Logging;

namespace Client.Main.Content
{
    public class TextureLoader
    {
        public static string NormalizeTextureKey(string path) => (path ?? string.Empty).Replace('\\', '/').TrimStart('/').ToLowerInvariant();
        public Texture2D GetTexture2DByKey(string key) => GetTexture2D(key);
        public Task<Texture2D[]> ReloadRemasteredAsync() => Task.FromResult(Array.Empty<Texture2D>());
        public static TextureLoader Instance { get; } = new TextureLoader();

        public Func<TextureData, byte[]> CustomDecompressFunction = null;

        private readonly ConcurrentDictionary<string, Lazy<Task<TextureData>>> _textureTasks = new();
        private readonly ConcurrentDictionary<string, ClientTexture> _textures = new();

        // Remastered world textures (Assets/Remaster/<folder>/<name>.webp), used instead of the Data file of the same name.
        private static readonly Lazy<Dictionary<string, string>> _remasterResources = new(() =>
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in typeof(TextureLoader).Assembly.GetManifestResourceNames())
            {
                string normalizedName = name.Replace('\\', '/');
                if (!normalizedName.StartsWith("Remaster/", StringComparison.OrdinalIgnoreCase) ||
                    normalizedName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string key = RemasterKey(normalizedName["Remaster/".Length..]);
                if (!string.IsNullOrEmpty(key))
                    dict[key] = name;
            }
            return dict;
        });

        private static string RemasterKey(string path)
        {
            path = path.Replace('\\', '/');
            string name = Path.GetFileNameWithoutExtension(path);
            string folder = Path.GetFileName(Path.GetDirectoryName(path)?.Replace('\\', '/') ?? string.Empty);
            return NormalizePathKey(string.IsNullOrEmpty(folder) ? name : folder + "/" + name);
        }

        private static readonly StraightWebPReader _remasterReader = new();

        private static readonly Lazy<Dictionary<string, int[]>> _remasterSizes = new(() =>
        {
            string resourceName = typeof(TextureLoader).Assembly.GetManifestResourceNames()
                .FirstOrDefault(n => string.Equals(n.Replace('\\', '/'), "Remaster/sizes.json", StringComparison.OrdinalIgnoreCase));
            if (resourceName == null)
                return new Dictionary<string, int[]>();

            using var stream = typeof(TextureLoader).Assembly.GetManifestResourceStream(resourceName);
            if (stream == null)
                return new Dictionary<string, int[]>();

            var sizes = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int[]>>(stream) ?? new();
            return sizes.ToDictionary(pair => NormalizePathKey(pair.Key), pair => pair.Value);
        });

        private static readonly Lazy<Dictionary<string, string>> _bundledUiResources = new(() =>
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in typeof(TextureLoader).Assembly.GetManifestResourceNames())
            {
                string normalizedName = name.Replace('\\', '/');
                if (!normalizedName.StartsWith("BundledUi/", StringComparison.OrdinalIgnoreCase))
                    continue;
                dict[NormalizePathKey(normalizedName["BundledUi/".Length..])] = name;
            }
            return dict;
        });

        /// <summary>Size a texture is laid out at: the original's for a remastered texture, else its own.</summary>
        public static Point LogicalSize(Texture2D texture) =>
            texture?.Tag is Point size ? size : new Point(texture?.Width ?? 0, texture?.Height ?? 0);

        // Cache: Key -> Resolved Full Path (or empty if not found)
        private readonly ConcurrentDictionary<string, string> _pathResolutionCache = new();

        // Cache: DXT format -> whether current GraphicsDevice supports native upload
        private readonly ConcurrentDictionary<TextureSurfaceFormat, bool> _compressedFormatSupport = new();

        private readonly ConcurrentQueue<UploadRequest> _pendingUploads = new();
        private readonly CancellationTokenSource _cleanupCts = new();
        private readonly TimeSpan _cleanupInterval = TimeSpan.FromSeconds(60);
        private readonly TimeSpan _textureTtl = TimeSpan.FromMinutes(5);
        private GraphicsDevice _graphicsDevice;
        private int _mainThreadId;
        private int _uploadsThisFrame;

        /// <summary>
        /// Maximum number of queued/DXT GPU texture uploads performed per frame on the main thread.
        /// </summary>
        public int MaxUploadsPerFrame { get; set; } = 4;

        private readonly struct UploadRequest
        {
            public readonly string Path;
            public readonly ClientTexture ClientTexture;

            public UploadRequest(string path, ClientTexture clientTexture)
            {
                Path = path;
                ClientTexture = clientTexture;
            }
        }

        private readonly Dictionary<string, BaseReader<TextureData>> _readers = new()
        {
            { ".ozt", new OZTReader() },
            { ".tga", new OZTReader() },
            { ".ozj", new OZJReader() },
            { ".jpg", new OZJReader() },
            { ".ozp", new OZPReader() },
            { ".png", new OZPReader() },
            { ".webp", new WebPReader() },
            { ".ozd", new OZDReader() },
            { ".dds", new OZDReader() }
        };

        private ILogger _logger = MuGame.AppLoggerFactory?.CreateLogger<TextureLoader>();

        // Precompiled logging messages
        private static readonly Action<ILogger, string, Exception> _logUnsupportedExt =
            LoggerMessage.Define<string>(LogLevel.Debug, new EventId(1001, nameof(_logUnsupportedExt)), "Unsupported file extension: {Ext}");
        private static readonly Action<ILogger, string, Exception> _logFailedLoadData =
            LoggerMessage.Define<string>(LogLevel.Debug, new EventId(1002, nameof(_logFailedLoadData)), "Failed to load texture data from: {Path}");
        private static readonly Action<ILogger, string, Exception> _logFileNotFound =
            LoggerMessage.Define<string>(LogLevel.Debug, new EventId(1003, nameof(_logFileNotFound)), "Texture file not found: {Path}");
        private static readonly Action<ILogger, string, Exception> _logFailedAsset =
            LoggerMessage.Define<string>(LogLevel.Debug, new EventId(1004, nameof(_logFailedAsset)), "Failed to load asset {Path}");

        private TextureLoader()
        {
            Task.Run(() => CleanupLoopAsync(_cleanupCts.Token));
        }

        public void SetGraphicsDevice(GraphicsDevice graphicsDevice)
        {
            _mainThreadId = Environment.CurrentManagedThreadId;

            if (!ReferenceEquals(_graphicsDevice, graphicsDevice))
            {
                _graphicsDevice = graphicsDevice;
                _compressedFormatSupport.Clear();

                // Probe compressed texture support upfront on the main thread so background
                // InternalPrepare calls know whether to decompress DXT off the render thread.
                if (_graphicsDevice != null && !_graphicsDevice.IsDisposed)
                {
                    _ = IsCompressedFormatSupported(TextureSurfaceFormat.Dxt1);
                    _ = IsCompressedFormatSupported(TextureSurfaceFormat.Dxt3);
                    _ = IsCompressedFormatSupported(TextureSurfaceFormat.Dxt5);
                }
            }
        }

        /// <summary>
        /// Resets the per-frame GPU texture upload budget and drains queued background-decompressed
        /// textures on the main thread without stalling the frame.
        /// </summary>
        public void BeginFrame()
        {
            _mainThreadId = Environment.CurrentManagedThreadId;
            Volatile.Write(ref _uploadsThisFrame, 0);

            if (_graphicsDevice == null || _graphicsDevice.IsDisposed)
                return;

            int limit = Math.Max(1, MaxUploadsPerFrame);
            int remainingChecks = _pendingUploads.Count;
            while (_uploadsThisFrame < limit && remainingChecks-- > 0 && _pendingUploads.TryDequeue(out var request))
            {
                var clientTexture = request.ClientTexture;
                if (clientTexture == null)
                    continue;

                if (clientTexture.LoadFailed)
                {
                    Volatile.Write(ref clientTexture.UploadQueued, 0);
                    clientTexture.CompleteUpload(null);
                    continue;
                }

                if (clientTexture.Texture != null && !clientTexture.Texture.IsDisposed)
                {
                    Volatile.Write(ref clientTexture.UploadQueued, 0);
                    clientTexture.CompleteUpload(clientTexture.Texture);
                    continue;
                }

                var info = clientTexture.Info;
                if (info == null || info.Width <= 0 || info.Height <= 0 || info.Data == null)
                {
                    Volatile.Write(ref clientTexture.UploadQueued, 0);
                    clientTexture.LoadFailed = true;
                    clientTexture.CompleteUpload(null);
                    continue;
                }

                // Wait until background decompression has produced RGBA bytes before consuming upload budget.
                if (NeedsCpuDecompression(info.Format, info.IsCompressed) && clientTexture.DecompressedData == null)
                {
                    Volatile.Write(ref clientTexture.UploadQueued, 0);
                    ScheduleBackgroundDecompress(request.Path, clientTexture);
                    continue;
                }

                Volatile.Write(ref clientTexture.UploadQueued, 0);
                UploadTextureOnMainThread(request.Path, clientTexture, countAgainstBudget: true);
            }
        }

        public Task<TextureData> Prepare(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Path cannot be null or whitespace.", nameof(path));

            string normalizedKey = NormalizePathKey(path);
            var lazyTextureTask = _textureTasks.GetOrAdd(
                normalizedKey,
                key => new Lazy<Task<TextureData>>(() => Task.Run(() => InternalPrepare(path)))); // Pass original path to InternalPrepare

            return lazyTextureTask.Value;
        }

        public async Task<Texture2D> PrepareAndGetTexture(string path)
        {
            await Prepare(path).ConfigureAwait(false);
            var immediate = GetTexture2D(path);
            if (immediate != null)
                return immediate;

            if (string.IsNullOrWhiteSpace(path))
                return null;

            string normalizedKey = NormalizePathKey(path);
            if (!_textures.TryGetValue(normalizedKey, out var clientTexture) || clientTexture.LoadFailed)
                return null;

            if (_graphicsDevice == null || _graphicsDevice.IsDisposed)
                return null;

            var tcs = clientTexture.GetOrCreateUploadTcs();
            if (clientTexture.Texture != null && !clientTexture.Texture.IsDisposed)
                return clientTexture.Texture;
            if (clientTexture.LoadFailed)
                return null;

            if (clientTexture.Info != null &&
                NeedsCpuDecompression(clientTexture.Info.Format, clientTexture.Info.IsCompressed) &&
                clientTexture.DecompressedData == null)
            {
                ScheduleBackgroundDecompress(path, clientTexture);
            }
            else
            {
                EnqueueUpload(path, clientTexture);
            }

            return await tcs.Task.ConfigureAwait(false);
        }

        private async Task<TextureData> InternalPrepare(string path)
        {
            try
            {
                // Note: path is relative here (e.g. "Interface/GF_logo.ozj")
                path = path.Replace('\\', '/');
                var dataPath = Path.Combine(Constants.DataPath, path);
                string ext = Path.GetExtension(path)?.ToLowerInvariant();

                if (string.IsNullOrEmpty(ext) || !_readers.TryGetValue(ext, out var reader))
                {
                    if (_logger != null && _logger.IsEnabled(LogLevel.Debug)) _logUnsupportedExt(_logger, ext ?? string.Empty, null);
                    return null;
                }

                TextureData data;
                string fullPath = null;
                bool isRemastered = false;
                string remasterKey = RemasterKey(path);
                if (Constants.REMASTERED_TEXTURES &&
                    _remasterResources.Value.TryGetValue(remasterKey, out string remasterResource))
                {
                    using var stream = typeof(TextureLoader).Assembly.GetManifestResourceStream(remasterResource);
                    data = stream != null ? await _remasterReader.Load(stream).ConfigureAwait(false) : null;
                    if (data != null &&
                        _remasterSizes.Value.TryGetValue(remasterKey, out int[] logical) &&
                        logical.Length == 2)
                    {
                        data.LogicalWidth = logical[0];
                        data.LogicalHeight = logical[1];
                    }
                    fullPath = remasterResource;
                    isRemastered = data != null;
                }
                else
                {
                    fullPath = FindTexturePath(dataPath, ext);
                    if (fullPath != null)
                    {
                        data = await reader.Load(fullPath).ConfigureAwait(false);
                    }
                    else
                    {
                        string resourcePath = Path.ChangeExtension(path, reader.GetType().Name.Replace("Reader", ""));
                        if (!_bundledUiResources.Value.TryGetValue(NormalizePathKey(path), out string resourceName) &&
                            !_bundledUiResources.Value.TryGetValue(NormalizePathKey(resourcePath), out resourceName))
                        {
                            return null;
                        }

                        using var stream = typeof(TextureLoader).Assembly.GetManifestResourceStream(resourceName);
                        data = stream != null ? await reader.Load(stream).ConfigureAwait(false) : null;
                        fullPath = resourceName;
                    }
                }

                if (data == null)
                {
                    if (_logger != null && _logger.IsEnabled(LogLevel.Debug)) _logFailedLoadData(_logger, fullPath, null);
                    return null;
                }

                BleedTransparentColor(data, path);
                PrepareMipData(data, path, isRemastered);

                var clientTexture = new ClientTexture
                {
                    Info = data,
                    Script = ParseScript(path),
                    LastAccessUtc = DateTime.UtcNow
                };

                if (data.IsCompressed && ShouldPreDecompressOnBackground(data.Format))
                {
                    if (Interlocked.CompareExchange(ref clientTexture.DecompressState, 1, 0) == 0)
                    {
                        TryDecompressOnBackgroundThread(path, clientTexture);
                    }
                }

                _textures.TryAdd(NormalizePathKey(path), clientTexture);

                // Proactively queue pre-decompressed textures so BeginFrame uploads them smoothly
                // on the main thread within MaxUploadsPerFrame before draw calls request them.
                if (clientTexture.DecompressedData != null && !clientTexture.LoadFailed)
                {
                    EnqueueUpload(path, clientTexture);
                }

                return clientTexture.Info;
            }
            catch (Exception ex)
            {
                if (_logger != null && _logger.IsEnabled(LogLevel.Debug)) _logFailedAsset(_logger, path ?? string.Empty, ex);
                return null;
            }
        }

        private string FindTexturePath(string fullPath, string ext)
        {
            if (!_readers.TryGetValue(ext, out var reader)) return null;

            // Determine expected extension based on reader type logic (legacy MU logic)
            string expectedExtension = reader.GetType().Name.ToLowerInvariant().Replace("reader", "");

            // 1. Try path with correct extension
            string expectedFilePath = Path.ChangeExtension(fullPath, expectedExtension);
            string actualPath = ResolveCaseInsensitivePath(expectedFilePath);

            if (actualPath != null)
                return actualPath;

            // 2. Try MU specific fallback: look in "texture" subdirectory of the parent
            // e.g., if looking for Data/World1/Terrain.jpg, look in Data/World1/texture/Terrain.jpg
            string parentFolder = Path.GetDirectoryName(expectedFilePath);
            if (!string.IsNullOrEmpty(parentFolder))
            {
                string fileName = Path.GetFileName(expectedFilePath);
                string fallbackPath = Path.Combine(parentFolder, "texture", fileName);
                actualPath = ResolveCaseInsensitivePath(fallbackPath);

                if (actualPath != null)
                    return actualPath;
            }

            if (_logger != null && _logger.IsEnabled(LogLevel.Debug)) _logFileNotFound(_logger, expectedFilePath, null);
            return null;
        }

        /// <summary>
        /// Resolves a file path on a case-sensitive file system by finding the actual existing file 
        /// matching the path case-insensitively. Handles both mixed-case directories and filenames.
        /// </summary>
        private string ResolveCaseInsensitivePath(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return null;

            string cacheKey = NormalizePathKey(fullPath);

            // Check cache
            if (_pathResolutionCache.TryGetValue(cacheKey, out var cachedPath))
                return string.IsNullOrEmpty(cachedPath) ? null : cachedPath;

            // Fast path: Check if file exists exactly as requested
            if (File.Exists(fullPath))
            {
                _pathResolutionCache.TryAdd(cacheKey, fullPath);
                return fullPath;
            }

            // Slow path: Resolve path components
            string resolvedPath = RecursiveResolvePath(fullPath);

            // Update cache (store empty string for failure to avoid repeated failed lookups)
            _pathResolutionCache.TryAdd(cacheKey, resolvedPath ?? string.Empty);

            return resolvedPath;
        }

        private string RecursiveResolvePath(string path)
        {
            // If the path points to an existing directory or file, we are good.
            if (File.Exists(path) || Directory.Exists(path))
                return path;

            // Get the parent directory
            string parent = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(parent))
                return null; // Root reached and not found

            // Recursively resolve the parent first
            // This ensures we find the "Anchor" (e.g. Constants.DataPath) correctly
            string resolvedParent = RecursiveResolvePath(parent);
            if (resolvedParent == null)
                return null; // Parent chain broken

            // Now that we have a valid parent, try to find the child (file or dir) ignoring case
            string childName = Path.GetFileName(path);

            try
            {
                // Check files in the resolved parent
                var files = Directory.GetFiles(resolvedParent);
                foreach (var file in files)
                {
                    if (string.Equals(Path.GetFileName(file), childName, StringComparison.OrdinalIgnoreCase))
                        return file;
                }

                // Check directories in the resolved parent
                var dirs = Directory.GetDirectories(resolvedParent);
                foreach (var dir in dirs)
                {
                    if (string.Equals(Path.GetFileName(dir), childName, StringComparison.OrdinalIgnoreCase))
                        return dir;
                }
            }
            catch (Exception ex)
            {
                // Access denied or IO error (common on Android root dirs)
                // We ignore this and return null because we can't search here.
                _logger?.LogTrace($"Error listing directory {resolvedParent}: {ex.Message}");
            }

            return null;
        }

        private static string NormalizePathKey(string path)
        {
            return string.IsNullOrWhiteSpace(path)
                ? string.Empty
                : path.Trim().Replace('\\', '/').ToLowerInvariant();
        }

        private static TextureScript ParseScript(string fileName)
        {
            if (fileName.Contains("mu_rgb_lights.jpg", StringComparison.OrdinalIgnoreCase))
                return new TextureScript { Bright = true };

            var tokens = Path.GetFileNameWithoutExtension(fileName).Split('_');

            if (tokens.Length > 1)
            {
                var script = new TextureScript();
                var token = tokens[^1].ToLowerInvariant();

                switch (token)
                {
                    case "a": script.Alpha = true; break;
                    case "r": script.Bright = true; break;
                    case "h": script.HiddenMesh = true; break;
                    case "s": script.StreamMesh = true; break;
                    case "n": script.NoneBlendMesh = true; break;
                    case "dc": script.ShadowMesh = 1; break; // NoneTexture
                    case "dt": script.ShadowMesh = 2; break; // Texture
                    default: return null;
                }

                return script;
            }

            return null;
        }

        public TextureData Get(string path) =>
            string.IsNullOrWhiteSpace(path) ? null :
            _textures.TryGetValue(NormalizePathKey(path), out var value) ? TouchAndReturn(value).Info : null;

        public TextureScript GetScript(string path) =>
            string.IsNullOrWhiteSpace(path) ? null :
            _textures.TryGetValue(NormalizePathKey(path), out var value) ? TouchAndReturn(value).Script : null;

        public Texture2D GetTexture2D(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            string normalizedKey = NormalizePathKey(path);

            if (!_textures.TryGetValue(normalizedKey, out ClientTexture clientTexture))
                return null;

            Touch(clientTexture);

            if (clientTexture.LoadFailed)
                return null;

            if (clientTexture.Texture != null && !clientTexture.Texture.IsDisposed)
                return clientTexture.Texture;

            if (_graphicsDevice == null || _graphicsDevice.IsDisposed)
                return null;

            var textureInfo = clientTexture.Info;
            if (textureInfo == null || textureInfo.Width <= 0 || textureInfo.Height <= 0 || textureInfo.Data == null)
            {
                clientTexture.LoadFailed = true;
                clientTexture.CompleteUpload(null);
                return null;
            }

            bool isMainThread = _mainThreadId == 0 || Environment.CurrentManagedThreadId == _mainThreadId;

            if (textureInfo.IsCompressed)
            {
                bool needsCpuDecompress = NeedsCpuDecompression(textureInfo.Format, isCompressed: true);
                if (!needsCpuDecompress && !_compressedFormatSupport.ContainsKey(textureInfo.Format))
                {
                    if (!isMainThread)
                    {
                        EnqueueUpload(path, clientTexture);
                        return null;
                    }

                    needsCpuDecompress = !IsCompressedFormatSupported(textureInfo.Format);
                }

                if (needsCpuDecompress && clientTexture.DecompressedData == null)
                {
                    ScheduleBackgroundDecompress(path, clientTexture);
                    return null;
                }

                if (!isMainThread || Volatile.Read(ref _uploadsThisFrame) >= Math.Max(1, MaxUploadsPerFrame))
                {
                    EnqueueUpload(path, clientTexture);
                    return null;
                }

                return UploadTextureOnMainThread(path, clientTexture, countAgainstBudget: true);
            }

            if (!isMainThread)
            {
                EnqueueUpload(path, clientTexture);
                return null;
            }

            return UploadTextureOnMainThread(path, clientTexture, countAgainstBudget: false);
        }

        private Texture2D UploadTextureOnMainThread(string path, ClientTexture clientTexture, bool countAgainstBudget)
        {
            if (clientTexture.Texture != null && !clientTexture.Texture.IsDisposed)
            {
                clientTexture.CompleteUpload(clientTexture.Texture);
                return clientTexture.Texture;
            }

            var textureInfo = clientTexture.Info;
            if (textureInfo == null || textureInfo.Width <= 0 || textureInfo.Height <= 0 || textureInfo.Data == null)
            {
                clientTexture.LoadFailed = true;
                clientTexture.CompleteUpload(null);
                return null;
            }

            Texture2D texture = null;
            try
            {
                if (textureInfo.IsCompressed)
                {
                    if (clientTexture.DecompressedData != null)
                    {
                        byte[] decompressedData = clientTexture.DecompressedData;
                        texture = new Texture2D(_graphicsDevice, textureInfo.Width, textureInfo.Height, false, SurfaceFormat.Color);
                        texture.SetData(decompressedData);
                        clientTexture.DecompressedData = null;
                    }
                    else if (NeedsCpuDecompression(textureInfo.Format, isCompressed: true))
                    {
                        ScheduleBackgroundDecompress(path, clientTexture);
                        return null;
                    }
                    else
                    {
                        try
                        {
                            texture = new Texture2D(_graphicsDevice, textureInfo.Width, textureInfo.Height, false, textureInfo.Format.ToXNA());
                            texture.SetData(textureInfo.Data);
                        }
                        catch (Exception ex) when (IsFormatNotSupportedException(ex) ||
                                                   (ex is ArgumentException && ((textureInfo.Width & 3) != 0 || (textureInfo.Height & 3) != 0)))
                        {
                            texture?.Dispose();
                            texture = null;

                            if (IsFormatNotSupportedException(ex) &&
                                ex.Message != null &&
                                ex.Message.Contains("SurfaceFormat", StringComparison.OrdinalIgnoreCase))
                            {
                                _compressedFormatSupport[textureInfo.Format] = false;
                            }

                            _logger?.LogWarning(
                                "GPU failed to upload {Format} texture for {Path} ({Message}); scheduling background CPU decompression.",
                                textureInfo.Format, path, ex.Message);
                            MuGame.DiagnosticLog?.Invoke(
                                $"[TextureLoader] GPU upload failed for {textureInfo.Format} ({path}): {ex.Message}; scheduling background CPU decompression.");

                            ScheduleBackgroundDecompress(path, clientTexture);
                            return null;
                        }
                    }
                }
                else
                {
                    texture = CreateColorTexture(textureInfo, path);
                    if (texture == null)
                    {
                        clientTexture.LoadFailed = true;
                        clientTexture.CompleteUpload(null);
                        return null;
                    }
                }

                if (textureInfo.LogicalWidth > 0 && textureInfo.LogicalHeight > 0)
                    texture.Tag = new Point(textureInfo.LogicalWidth, textureInfo.LogicalHeight);

                if (textureInfo.MipDataGenerated)
                {
                    textureInfo.MipData = Array.Empty<byte[]>();
                    textureInfo.MipDataGenerated = false;
                }

                if (countAgainstBudget)
                    Interlocked.Increment(ref _uploadsThisFrame);

                clientTexture.Texture = texture;
                clientTexture.CompleteUpload(texture);
                return texture;
            }
            catch (Exception ex)
            {
                texture?.Dispose();
                clientTexture.DecompressedData = null;
                clientTexture.LoadFailed = true;
                clientTexture.CompleteUpload(null);
                _logger?.LogError(ex, "Failed creating Texture2D for {Path}", path);
                return null;
            }
        }

        private bool ShouldPreDecompressOnBackground(TextureSurfaceFormat format)
        {
            if (CustomDecompressFunction != null)
                return true;

            return _compressedFormatSupport.TryGetValue(format, out bool supported) && !supported;
        }

        private bool NeedsCpuDecompression(TextureSurfaceFormat format, bool isCompressed)
        {
            if (!isCompressed)
                return false;

            if (CustomDecompressFunction != null)
                return true;

            return _compressedFormatSupport.TryGetValue(format, out bool supported) && !supported;
        }

        private void ScheduleBackgroundDecompress(string path, ClientTexture clientTexture)
        {
            if (clientTexture == null || clientTexture.LoadFailed || clientTexture.DecompressedData != null)
                return;

            if (Interlocked.CompareExchange(ref clientTexture.DecompressState, 1, 0) != 0)
                return;

            _ = Task.Run(() =>
            {
                try
                {
                    TryDecompressOnBackgroundThread(path, clientTexture);
                    if (clientTexture.DecompressedData != null && !clientTexture.LoadFailed)
                        EnqueueUpload(path, clientTexture);
                    else if (clientTexture.LoadFailed)
                        clientTexture.CompleteUpload(null);
                }
                catch (Exception ex)
                {
                    clientTexture.LoadFailed = true;
                    clientTexture.CompleteUpload(null);
                    _logger?.LogError(ex, "Background DXT decompression failed for {Path}", path);
                }
            });
        }

        private void TryDecompressOnBackgroundThread(string path, ClientTexture clientTexture)
        {
            var textureInfo = clientTexture.Info;
            if (textureInfo == null || textureInfo.Width <= 0 || textureInfo.Height <= 0 || textureInfo.Data == null)
            {
                clientTexture.LoadFailed = true;
                Volatile.Write(ref clientTexture.DecompressState, 2);
                return;
            }

            try
            {
                byte[] decompressedData = CustomDecompressFunction != null
                    ? CustomDecompressFunction(textureInfo)
                    : DecompressDxtToRgba(textureInfo);

                if (decompressedData == null || decompressedData.Length == 0)
                {
                    clientTexture.LoadFailed = true;
                    _logger?.LogError("CPU decompressor returned empty data for {Path} ({Format})", path, textureInfo.Format);
                }
                else
                {
                    clientTexture.DecompressedData = decompressedData;
                }
            }
            catch (Exception ex)
            {
                clientTexture.LoadFailed = true;
                _logger?.LogError(ex, "CPU decompression failed for {Path} ({Format})", path, textureInfo.Format);
            }
            finally
            {
                Volatile.Write(ref clientTexture.DecompressState, 2);
            }
        }

        private void EnqueueUpload(string path, ClientTexture clientTexture)
        {
            if (clientTexture == null || clientTexture.LoadFailed)
                return;

            if (clientTexture.Texture != null && !clientTexture.Texture.IsDisposed)
                return;

            if (Interlocked.CompareExchange(ref clientTexture.UploadQueued, 1, 0) == 0)
            {
                _pendingUploads.Enqueue(new UploadRequest(path, clientTexture));
            }
        }

        private bool IsCompressedFormatSupported(TextureSurfaceFormat format)
        {
            if (_compressedFormatSupport.TryGetValue(format, out bool supported))
                return supported;

            supported = ProbeCompressedFormatSupport(format);
            _compressedFormatSupport[format] = supported;
            return supported;
        }

        private bool ProbeCompressedFormatSupport(TextureSurfaceFormat format)
        {
            if (format is not (TextureSurfaceFormat.Dxt1 or TextureSurfaceFormat.Dxt3 or TextureSurfaceFormat.Dxt5))
                return false;

            try
            {
                using var probe = new Texture2D(_graphicsDevice, 4, 4, false, format.ToXNA());
                int blockSize = format == TextureSurfaceFormat.Dxt1 ? 8 : 16;
                probe.SetData(new byte[blockSize]);
                return true;
            }
            catch (Exception ex) when (IsFormatNotSupportedException(ex))
            {
                _logger?.LogWarning(
                    "GPU does not support {Format} ({Message}); using background CPU decompression to SurfaceFormat.Color.",
                    format, ex.Message);
                MuGame.DiagnosticLog?.Invoke(
                    $"[TextureLoader] GPU does not support {format} ({ex.Message}); using background CPU decompression to SurfaceFormat.Color.");
                return false;
            }
        }

        private static bool IsFormatNotSupportedException(Exception ex) =>
            ex is NotSupportedException ||
            (ex.Message != null && ex.Message.Contains("not supported", StringComparison.OrdinalIgnoreCase));

        private static byte[] DecompressDxtToRgba(TextureData textureInfo)
        {
            byte[] decompressedData = textureInfo.Format switch
            {
                TextureSurfaceFormat.Dxt1 => DxtDecoder.DecompressDXT1(textureInfo.Data, textureInfo.Width, textureInfo.Height),
                TextureSurfaceFormat.Dxt3 => DxtDecoder.DecompressDXT3(textureInfo.Data, textureInfo.Width, textureInfo.Height),
                TextureSurfaceFormat.Dxt5 => DxtDecoder.DecompressDXT5(textureInfo.Data, textureInfo.Width, textureInfo.Height),
                _ => throw new NotSupportedException($"Unsupported compressed texture format for CPU decompression: {textureInfo.Format}")
            };

            if (decompressedData.Length == 0)
                throw new InvalidOperationException($"CPU decompression returned empty data for {textureInfo.Format} ({textureInfo.Width}x{textureInfo.Height}).");

            return decompressedData;
        }

        private Texture2D CreateColorTexture(TextureData textureInfo, string path)
        {
            int components = textureInfo.Components;
            if (components != 3 && components != 4)
            {
                _logger?.LogDebug("Unsupported texture components: {Components} for texture {Path}", components, path);
                return null;
            }

            byte[][] levels = textureInfo.MipData is { Length: > 0 } ? textureInfo.MipData : new[] { textureInfo.Data };
            bool useMipMaps = IsPowerOfTwo(textureInfo.Width) &&
                              IsPowerOfTwo(textureInfo.Height) &&
                              HasCompleteMipChain(textureInfo.Width, textureInfo.Height, levels.Length);

            if (useMipMaps)
            {
                Texture2D mipTexture = TryUploadColorLevels(textureInfo.Width, textureInfo.Height, components, levels, useMipMaps: true, path);
                if (mipTexture != null)
                    return mipTexture;
            }

            return TryUploadColorLevels(textureInfo.Width, textureInfo.Height, components, levels, useMipMaps: false, path);
        }

        private Texture2D TryUploadColorLevels(int width, int height, int components, byte[][] levels, bool useMipMaps, string path)
        {
            Texture2D texture = null;
            try
            {
                texture = new Texture2D(_graphicsDevice, width, height, useMipMaps, SurfaceFormat.Color);
                int levelWidth = width;
                int levelHeight = height;
                int uploadLevels = useMipMaps ? levels.Length : 1;

                for (int level = 0; level < uploadLevels; level++)
                {
                    byte[] levelData = levels[level];
                    int pixelCount = checked(levelWidth * levelHeight);
                    int requiredBytes = checked(pixelCount * components);
                    if (levelData == null || levelData.Length < requiredBytes)
                    {
                        texture.Dispose();
                        return null;
                    }

                    if (components == 4)
                        texture.SetData(level, null, levelData, 0, requiredBytes);
                    else
                        UploadRgbLevel(texture, level, levelData, pixelCount);

                    levelWidth = Math.Max(1, levelWidth / 2);
                    levelHeight = Math.Max(1, levelHeight / 2);
                }

                return texture;
            }
            catch (Exception ex)
            {
                texture?.Dispose();
                if (useMipMaps)
                {
                    _logger?.LogDebug(ex, "Mipmapped upload failed for {Path}; falling back to single mip level.", path);
                    return null;
                }
                throw;
            }
        }

        private static void UploadRgbLevel(Texture2D texture, int level, byte[] data, int pixelCount)
        {
            var pool = System.Buffers.ArrayPool<Color>.Shared;
            Color[] pixels = pool.Rent(pixelCount);
            try
            {
                for (int i = 0; i < pixelCount; i++)
                {
                    int src = i * 3;
                    pixels[i] = new Color(data[src], data[src + 1], data[src + 2], (byte)255);
                }
                texture.SetData(level, null, pixels, 0, pixelCount);
            }
            finally
            {
                pool.Return(pixels);
            }
        }

        private static bool IsPowerOfTwo(int value) => value > 0 && (value & (value - 1)) == 0;

        private static bool HasCompleteMipChain(int width, int height, int mipCount) =>
            mipCount > 1 && mipCount == GetExpectedMipCount(width, height);

        private static int GetExpectedMipCount(int width, int height)
        {
            int count = 1;
            while (width > 1 || height > 1)
            {
                width = Math.Max(1, width / 2);
                height = Math.Max(1, height / 2);
                count++;
            }
            return count;
        }

        private static bool ContainsPathSegment(string normalizedPath, string segment) =>
            normalizedPath.StartsWith(segment + "/", StringComparison.Ordinal) ||
            normalizedPath.Contains("/" + segment + "/", StringComparison.Ordinal);

        private static void BleedTransparentColor(TextureData textureInfo, string path)
        {
            if (textureInfo == null || textureInfo.IsCompressed || textureInfo.Components != 4 ||
                textureInfo.Data == null || textureInfo.Width < 2 || textureInfo.Height < 2)
            {
                return;
            }

            string normalized = NormalizePathKey(path);
            if (string.IsNullOrEmpty(normalized) || ContainsPathSegment(normalized, "interface"))
                return;

            byte[] px = textureInfo.Data;
            int w = textureInfo.Width, h = textureInfo.Height, count = w * h;
            if (px.Length < count * 4)
                return;

            const byte VisibleAlpha = 32;
            var known = new bool[count];
            int unknown = 0;
            for (int i = 0; i < count; i++)
            {
                known[i] = px[i * 4 + 3] >= VisibleAlpha;
                if (!known[i])
                    unknown++;
            }

            if (unknown == 0 || unknown == count)
                return;

            var frontier = new List<int>();
            var colors = new List<int>();
            for (int ring = 0; ring < 16 && unknown > 0; ring++)
            {
                frontier.Clear();
                colors.Clear();
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        if (known[i])
                            continue;

                        int r = 0, g = 0, b = 0, n = 0;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int ny = y + dy;
                            if ((uint)ny >= (uint)h)
                                continue;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = x + dx;
                                if ((uint)nx >= (uint)w)
                                    continue;
                                int j = ny * w + nx;
                                if (!known[j])
                                    continue;
                                r += px[j * 4];
                                g += px[j * 4 + 1];
                                b += px[j * 4 + 2];
                                n++;
                            }
                        }

                        if (n == 0)
                            continue;
                        frontier.Add(i);
                        colors.Add(((r / n) << 16) | ((g / n) << 8) | (b / n));
                    }
                }

                if (frontier.Count == 0)
                    break;

                for (int k = 0; k < frontier.Count; k++)
                {
                    int i = frontier[k], c = colors[k];
                    px[i * 4] = (byte)(c >> 16);
                    px[i * 4 + 1] = (byte)(c >> 8);
                    px[i * 4 + 2] = (byte)c;
                    known[i] = true;
                }
                unknown -= frontier.Count;
            }
        }

        private static void PrepareMipData(TextureData textureInfo, string path, bool isRemastered)
        {
            if (textureInfo == null || textureInfo.IsCompressed ||
                textureInfo.MipData is { Length: > 0 } ||
                !ShouldGenerateMipMaps(path, textureInfo, isRemastered))
            {
                return;
            }

            textureInfo.MipData = GenerateMipChain(
                textureInfo.Data,
                textureInfo.Width,
                textureInfo.Height,
                textureInfo.Components);
            textureInfo.MipDataGenerated = textureInfo.MipData.Length > 1;
        }

        private static bool ShouldGenerateMipMaps(string path, TextureData textureInfo, bool isRemastered)
        {
            if (textureInfo == null || textureInfo.IsCompressed ||
                (textureInfo.Width <= 1 && textureInfo.Height <= 1) ||
                textureInfo.Components is not (3 or 4) ||
                textureInfo.Data == null)
            {
                return false;
            }

            // Restrict runtime mip chains to power-of-two textures for full OpenGL ES / Metal safety.
            if (!IsPowerOfTwo(textureInfo.Width) || !IsPowerOfTwo(textureInfo.Height))
                return false;

            if (!Constants.HIGH_QUALITY_TEXTURES && !isRemastered)
                return false;

            string normalized = NormalizePathKey(path);
            if (string.IsNullOrEmpty(normalized))
                return false;

            return !ContainsPathSegment(normalized, "interface") &&
                   !ContainsPathSegment(normalized, "ui") &&
                   !ContainsPathSegment(normalized, "font") &&
                   !ContainsPathSegment(normalized, "fonts") &&
                   !ContainsPathSegment(normalized, "cursor");
        }

        private static byte[][] GenerateMipChain(byte[] baseData, int width, int height, int components)
        {
            int baseBytes = checked(width * height * components);
            if (baseData == null || baseData.Length < baseBytes)
                return Array.Empty<byte[]>();

            int expectedLevels = GetExpectedMipCount(width, height);
            var levels = new byte[expectedLevels][];
            levels[0] = baseData;

            byte[] source = baseData;
            int sourceWidth = width;
            int sourceHeight = height;

            for (int level = 1; level < expectedLevels; level++)
            {
                int targetWidth = Math.Max(1, sourceWidth / 2);
                int targetHeight = Math.Max(1, sourceHeight / 2);
                byte[] target = new byte[checked(targetWidth * targetHeight * components)];

                DownsampleMip(source, sourceWidth, sourceHeight, target, targetWidth, targetHeight, components);

                levels[level] = target;
                source = target;
                sourceWidth = targetWidth;
                sourceHeight = targetHeight;
            }

            return levels;
        }

        private static void DownsampleMip(
            byte[] source,
            int sourceWidth,
            int sourceHeight,
            byte[] target,
            int targetWidth,
            int targetHeight,
            int components)
        {
            for (int y = 0; y < targetHeight; y++)
            {
                int y0 = Math.Min(sourceHeight - 1, y * 2);
                int y1 = Math.Min(sourceHeight - 1, y0 + 1);

                for (int x = 0; x < targetWidth; x++)
                {
                    int x0 = Math.Min(sourceWidth - 1, x * 2);
                    int x1 = Math.Min(sourceWidth - 1, x0 + 1);

                    int i00 = (y0 * sourceWidth + x0) * components;
                    int i10 = (y0 * sourceWidth + x1) * components;
                    int i01 = (y1 * sourceWidth + x0) * components;
                    int i11 = (y1 * sourceWidth + x1) * components;
                    int dst = (y * targetWidth + x) * components;

                    if (components == 3)
                    {
                        for (int channel = 0; channel < 3; channel++)
                        {
                            int sum = source[i00 + channel] + source[i10 + channel] +
                                      source[i01 + channel] + source[i11 + channel];
                            target[dst + channel] = (byte)((sum + 2) / 4);
                        }
                        continue;
                    }

                    int a00 = source[i00 + 3];
                    int a10 = source[i10 + 3];
                    int a01 = source[i01 + 3];
                    int a11 = source[i11 + 3];
                    int alphaSum = a00 + a10 + a01 + a11;

                    target[dst + 3] = (byte)((alphaSum + 2) / 4);
                    if (alphaSum == 0)
                    {
                        for (int channel = 0; channel < 3; channel++)
                        {
                            int sum = source[i00 + channel] + source[i10 + channel] +
                                      source[i01 + channel] + source[i11 + channel];
                            target[dst + channel] = (byte)((sum + 2) / 4);
                        }
                        continue;
                    }

                    for (int channel = 0; channel < 3; channel++)
                    {
                        int weighted = source[i00 + channel] * a00 +
                                       source[i10 + channel] * a10 +
                                       source[i01 + channel] * a01 +
                                       source[i11 + channel] * a11;
                        target[dst + channel] = (byte)((weighted + alphaSum / 2) / alphaSum);
                    }
                }
            }
        }

        private ClientTexture TouchAndReturn(ClientTexture texture)
        {
            Touch(texture);
            return texture;
        }

        private void Touch(ClientTexture texture)
        {
            if (texture != null)
            {
                texture.LastAccessUtc = DateTime.UtcNow;
            }
        }

        private async Task CleanupLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(_cleanupInterval, token).ConfigureAwait(false);
                    CleanupStaleTextures();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "TextureLoader cleanup loop error.");
                }
            }
        }

        private void CleanupStaleTextures()
        {
            var cutoff = DateTime.UtcNow - _textureTtl;
            var staleKeys = _textures
                .Where(kvp =>
                    kvp.Value != null &&
                    kvp.Value.LastAccessUtc <= cutoff &&
                    (kvp.Value.Texture == null || kvp.Value.Texture.IsDisposed))
                .Select(kvp => kvp.Key)
                .ToArray();

            if (staleKeys.Length == 0)
            {
                return;
            }

            // Dispose GPU resources on the main thread
            Client.Main.MuGame.ScheduleOnMainThread(() =>
            {
                foreach (var key in staleKeys)
                {
                    if (_textures.TryRemove(key, out var removed))
                    {
                        try
                        {
                            removed.DecompressedData = null;
                            if (removed.Texture != null && !removed.Texture.IsDisposed)
                                removed.Texture.Dispose();
                            removed.Texture = null;
                            removed.CompleteUpload(null);
                        }
                        catch (Exception ex)
                        {
                            _logger?.LogDebug(ex, "Failed disposing texture {Path} during cleanup.", key);
                        }

                        _textureTasks.TryRemove(key, out _);
                        _pathResolutionCache.TryRemove(key, out _); // Clean cache too
                    }
                }
            });
        }
    }
}