#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Data.BMD;
using Client.Main.Content;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Skills
{
    public enum SkillIconAtlasType : byte
    {
        None = 0,
        Skill1 = 1,
        Skill2 = 2,
        Skill3 = 3,
        Command = 4,
        Master = 5
    }

    public readonly struct SkillIconCoord
    {
        public readonly SkillIconAtlasType Atlas;
        public readonly int Column;
        public readonly int Row;
        public readonly bool Usable;
        public readonly int CellWidth;
        public readonly int CellHeight;
        public readonly int ExpectedAtlasWidth;
        public readonly int ExpectedAtlasHeight;
        public readonly string AtlasPath;

        public SkillIconCoord(
            SkillIconAtlasType atlas,
            int column,
            int row,
            bool usable,
            int cellWidth,
            int cellHeight,
            int expectedAtlasWidth,
            int expectedAtlasHeight,
            string atlasPath)
        {
            Atlas = atlas;
            Column = column;
            Row = row;
            Usable = usable;
            CellWidth = cellWidth;
            CellHeight = cellHeight;
            ExpectedAtlasWidth = expectedAtlasWidth;
            ExpectedAtlasHeight = expectedAtlasHeight;
            AtlasPath = atlasPath;
        }

        public bool IsValid => Atlas != SkillIconAtlasType.None && Column >= 0 && Row >= 0 && !string.IsNullOrEmpty(AtlasPath);
    }

    public readonly struct SkillIconSprite
    {
        public readonly Texture2D Texture;
        public readonly Rectangle SourceRect;
        public readonly string AtlasPath;

        public SkillIconSprite(Texture2D texture, Rectangle sourceRect, string atlasPath)
        {
            Texture = texture;
            SourceRect = sourceRect;
            AtlasPath = atlasPath;
        }
    }

    /// <summary>
    /// Resolves and loads authentic MU Online skill icons from original Data/Interface sprite atlases
    /// following Webzen Main 5.2 <c>CNewUISkillList::RenderSkillIcon</c> cell coordinates.
    /// Never generates fake or procedural fallback icons.
    /// </summary>
    public static partial class SkillIconAtlas
    {
        public const int DefaultCellWidth = 20;
        public const int DefaultCellHeight = 28;
        public const int StandardAtlasSize = 256;
        public const int MasterAtlasSize = 512;
        public const int MasterAtlasColumns = 25;

        // Exact Season 6 / Main 5.2 skill ID constants for atlas cell selection
        private const int AtPetCommandDefault = 120;
        private const int AtPetCommandEnd = 124;
        private const int AtSkillSpiralSlash = 57;
        private const int AtSkillPlasmaStormFenrir = 76;
        private const int AtSkillAliceDrainLife = 214;
        private const int AtSkillAliceThorns = 217;
        private const int AtSkillAliceBerserker = 218;
        private const int AtSkillAliceSleep = 219;
        private const int AtSkillAliceBlind = 220;
        private const int AtSkillAliceWeakness = 221;
        private const int AtSkillAliceEnervation = 222;
        private const int AtSkillSummonExplosion = 223;
        private const int AtSkillSummonRequiem = 224;
        private const int AtSkillSummonPollution = 225;
        private const int AtSkillLightningShock = 230;
        private const int AtSkillStrikeOfDestruction = 232;
        private const int AtSkillExpansionOfWizardry = 233;
        private const int AtSkillRecover = 234;
        private const int AtSkillMultiShot = 235;
        private const int AtSkillFlameStrike = 236;
        private const int AtSkillGiganticStorm = 237;
        private const int AtSkillChaoticDiseier = 238;
        private const int AtSkillKillingBlow = 260;
        private const int AtSkillMasterBegin = 300;

        private static readonly string[] AllAtlasPaths =
        {
            "Interface/newui_skill.jpg",
            "Interface/newui_non_skill.jpg",
            "Interface/newui_skill2.jpg",
            "Interface/newui_non_skill2.jpg",
            "Interface/newui_skill3.jpg",
            "Interface/newui_non_skill3.jpg",
            "Interface/newui_command.jpg",
            "Interface/newui_non_command.jpg",
            "Interface/new_Master_Icon.jpg",
            "Interface/new_Master_non_Icon.jpg"
        };

        private static readonly ILogger? s_logger = MuGame.AppLoggerFactory?.CreateLogger("SkillIconAtlas");
        private static readonly HashSet<string> s_requestedPaths = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> s_missingLoggedPaths = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<long, Texture2D> s_croppedIconCache = new();
        private static readonly HashSet<long> s_cropFailedKeys = new();
        private static GraphicsDevice? s_cacheDevice;
        private static bool s_preloadStarted;

        public static string GetAtlasPath(SkillIconAtlasType atlas, bool usable) => atlas switch
        {
            SkillIconAtlasType.Skill1 => usable ? "Interface/newui_skill.jpg" : "Interface/newui_non_skill.jpg",
            SkillIconAtlasType.Skill2 => usable ? "Interface/newui_skill2.jpg" : "Interface/newui_non_skill2.jpg",
            SkillIconAtlasType.Skill3 => usable ? "Interface/newui_skill3.jpg" : "Interface/newui_non_skill3.jpg",
            SkillIconAtlasType.Command => usable ? "Interface/newui_command.jpg" : "Interface/newui_non_command.jpg",
            SkillIconAtlasType.Master => usable ? "Interface/new_Master_Icon.jpg" : "Interface/new_Master_non_Icon.jpg",
            _ => string.Empty
        };

        /// <summary>
        /// Pure Main 5.2 cell mapping (free of GraphicsDevice so it can be unit-tested directly).
        /// </summary>
        public static SkillIconCoord ResolveCoord(ushort skillId, ushort magicIcon, byte skillUseType, bool usable = true)
        {
            if (skillId == 0)
                return default;

            if (skillId >= AtSkillMasterBegin)
            {
                return MakeCoord(SkillIconAtlasType.Master, magicIcon % MasterAtlasColumns, magicIcon / MasterAtlasColumns, usable, MasterAtlasSize);
            }

            if (skillId >= AtPetCommandDefault && skillId <= AtPetCommandEnd)
            {
                int cmd = skillId - AtPetCommandDefault;
                return MakeCoord(SkillIconAtlasType.Command, cmd % 8, cmd / 8, usable, StandardAtlasSize);
            }

            if (skillId == AtSkillPlasmaStormFenrir)
                return MakeCoord(SkillIconAtlasType.Command, 4, 0, usable, StandardAtlasSize);

            if (skillId >= AtSkillAliceDrainLife && skillId <= AtSkillAliceThorns)
                return MakeCoord(SkillIconAtlasType.Skill2, (skillId - AtSkillAliceDrainLife) % 8, 3, usable, StandardAtlasSize);

            if (skillId >= AtSkillAliceSleep && skillId <= AtSkillAliceBlind)
                return MakeCoord(SkillIconAtlasType.Skill2, (skillId - AtSkillAliceSleep + 4) % 8, 3, usable, StandardAtlasSize);

            if (skillId == AtSkillAliceBerserker)
                return MakeCoord(SkillIconAtlasType.Skill2, 10, 3, usable, StandardAtlasSize);

            if (skillId >= AtSkillAliceWeakness && skillId <= AtSkillAliceEnervation)
                return MakeCoord(SkillIconAtlasType.Skill2, skillId - AtSkillAliceWeakness + 8, 3, usable, StandardAtlasSize);

            if (skillId >= AtSkillSummonExplosion && skillId <= AtSkillSummonRequiem)
                return MakeCoord(SkillIconAtlasType.Skill2, (skillId - AtSkillSummonExplosion + 6) % 8, 3, usable, StandardAtlasSize);

            if (skillId == AtSkillSummonPollution)
                return MakeCoord(SkillIconAtlasType.Skill2, 11, 3, usable, StandardAtlasSize);

            if (skillId == AtSkillStrikeOfDestruction)
                return MakeCoord(SkillIconAtlasType.Skill2, 7, 2, usable, StandardAtlasSize);

            if (skillId == AtSkillChaoticDiseier)
                return MakeCoord(SkillIconAtlasType.Skill2, 3, 8, usable, StandardAtlasSize);

            if (skillId == AtSkillRecover)
                return MakeCoord(SkillIconAtlasType.Skill2, 9, 2, usable, StandardAtlasSize);

            if (skillId == AtSkillMultiShot)
                return MakeCoord(SkillIconAtlasType.Skill2, 0, 8, usable, StandardAtlasSize);

            if (skillId == AtSkillFlameStrike)
                return MakeCoord(SkillIconAtlasType.Skill2, 1, 8, usable, StandardAtlasSize);

            if (skillId == AtSkillGiganticStorm)
                return MakeCoord(SkillIconAtlasType.Skill2, 2, 8, usable, StandardAtlasSize);

            if (skillId == AtSkillLightningShock)
                return MakeCoord(SkillIconAtlasType.Skill2, 2, 3, usable, StandardAtlasSize);

            if (skillId == AtSkillExpansionOfWizardry)
                return MakeCoord(SkillIconAtlasType.Skill2, 8, 2, usable, StandardAtlasSize);

            if (skillUseType == (byte)SkillUseType.MasterActive)
                return MakeCoord(SkillIconAtlasType.Skill2, magicIcon % 12, magicIcon / 12 + 4, usable, StandardAtlasSize);

            if (skillId >= AtSkillKillingBlow)
            {
                int idx = skillId - AtSkillKillingBlow;
                return MakeCoord(SkillIconAtlasType.Skill3, idx % 12, idx / 12, usable, StandardAtlasSize);
            }

            if (skillId >= AtSkillSpiralSlash)
            {
                int idx = skillId - AtSkillSpiralSlash;
                return MakeCoord(SkillIconAtlasType.Skill2, idx % 8, idx / 8, usable, StandardAtlasSize);
            }

            int baseIdx = skillId - 1;
            return MakeCoord(SkillIconAtlasType.Skill1, baseIdx % 8, baseIdx / 8, usable, StandardAtlasSize);
        }

        private static SkillIconCoord MakeCoord(SkillIconAtlasType atlas, int col, int row, bool usable, int expectedSize)
            => new(
                atlas,
                col,
                row,
                usable,
                DefaultCellWidth,
                DefaultCellHeight,
                expectedSize,
                expectedSize,
                GetAtlasPath(atlas, usable));

        /// <summary>
        /// Triggers background loading of the original MU skill icon atlases from <c>Data/Interface/</c>.
        /// Safe to call multiple times (runs once per session).
        /// </summary>
        public static void PreloadAtlases()
        {
            if (s_preloadStarted)
                return;
            s_preloadStarted = true;

            for (int i = 0; i < AllAtlasPaths.Length; i++)
            {
                RequestAtlasAsync(AllAtlasPaths[i]);
            }
        }

        private static void RequestAtlasAsync(string atlasPath)
        {
            if (string.IsNullOrEmpty(atlasPath))
                return;

            lock (s_requestedPaths)
            {
                if (!s_requestedPaths.Add(atlasPath))
                    return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    var tex = await TextureLoader.Instance.PrepareAndGetTexture(atlasPath);
                    if (tex == null)
                    {
                        lock (s_missingLoggedPaths)
                        {
                            if (s_missingLoggedPaths.Add(atlasPath))
                            {
                                s_logger?.LogWarning("Original MU skill icon atlas missing or failed to load: {Path}", atlasPath);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    lock (s_missingLoggedPaths)
                    {
                        if (s_missingLoggedPaths.Add(atlasPath))
                        {
                            s_logger?.LogWarning(ex, "Error loading MU skill icon atlas: {Path}", atlasPath);
                        }
                    }
                }
            });
        }

        private static void EnsureCacheDevice(GraphicsDevice gd)
        {
            if (ReferenceEquals(s_cacheDevice, gd))
                return;

            foreach (var tex in s_croppedIconCache.Values)
            {
                if (tex != null && !tex.IsDisposed)
                    tex.Dispose();
            }
            s_croppedIconCache.Clear();
            s_cropFailedKeys.Clear();
            s_cacheDevice = gd;
        }

        /// <summary>
        /// Attempts to obtain the authentic MU skill icon sprite for <paramref name="skillId"/>.
        /// Extracts the exact cell pixels once per GraphicsDevice to eliminate atlas neighbor bleed under LinearClamp.
        /// Falls back to a sub-rectangle of the original atlas if pixel extraction is unsupported.
        /// Returns false (with NO fake icon) when the atlas is missing or still loading.
        /// </summary>
        public static bool TryGetSkillIcon(
            GraphicsDevice gd,
            ushort skillId,
            ushort magicIcon,
            byte skillUseType,
            bool usable,
            out SkillIconSprite sprite,
            out string missingAtlasPath)
        {
            sprite = default;
            missingAtlasPath = string.Empty;

            if (gd == null || gd.IsDisposed || skillId == 0)
                return false;

            EnsureCacheDevice(gd);

            var coord = ResolveCoord(skillId, magicIcon, skillUseType, usable);
            if (!coord.IsValid)
                return false;

            // Load lit atlas as fallback only if grey twin isn't present yet (same authentic skill icon, tinted grey by caller).
            Texture2D? atlasTex = TextureLoader.Instance.GetTexture2D(coord.AtlasPath);
            string resolvedPath = coord.AtlasPath;
            if (atlasTex == null || atlasTex.IsDisposed)
            {
                RequestAtlasAsync(coord.AtlasPath);

                if (!usable)
                {
                    string litPath = GetAtlasPath(coord.Atlas, usable: true);
                    var litTex = TextureLoader.Instance.GetTexture2D(litPath);
                    if (litTex != null && !litTex.IsDisposed)
                    {
                        atlasTex = litTex;
                        resolvedPath = litPath;
                    }
                    else
                    {
                        RequestAtlasAsync(litPath);
                    }
                }
            }

            if (atlasTex == null || atlasTex.IsDisposed)
            {
                missingAtlasPath = coord.AtlasPath;
                return false;
            }

            Rectangle srcRect = ComputeSourceRect(coord, atlasTex.Width, atlasTex.Height);
            if (srcRect.Width <= 0 || srcRect.Height <= 0)
            {
                missingAtlasPath = resolvedPath;
                return false;
            }

            bool usingLitFallback = !usable && !string.Equals(resolvedPath, coord.AtlasPath, StringComparison.OrdinalIgnoreCase);
            long cacheKey = BuildCacheKey(coord.Atlas, coord.Column, coord.Row, !usingLitFallback && usable, atlasTex.Width, atlasTex.Height);
            if (s_croppedIconCache.TryGetValue(cacheKey, out var cropped) && cropped != null && !cropped.IsDisposed)
            {
                sprite = new SkillIconSprite(cropped, cropped.Bounds, resolvedPath);
                return true;
            }

            if (!s_cropFailedKeys.Contains(cacheKey) && atlasTex.Format == SurfaceFormat.Color)
            {
                try
                {
                    var extracted = ExtractCellTexture(gd, atlasTex, srcRect);
                    s_croppedIconCache[cacheKey] = extracted;
                    sprite = new SkillIconSprite(extracted, extracted.Bounds, resolvedPath);
                    return true;
                }
                catch (Exception ex)
                {
                    s_cropFailedKeys.Add(cacheKey);
                    s_logger?.LogDebug(ex, "Falling back to direct atlas source rect for {Path}", resolvedPath);
                }
            }

            sprite = new SkillIconSprite(atlasTex, srcRect, resolvedPath);
            return true;
        }

        public static Rectangle ComputeSourceRect(SkillIconCoord coord, int textureWidth, int textureHeight)
        {
            if (textureWidth <= 0 || textureHeight <= 0 || coord.ExpectedAtlasWidth <= 0 || coord.ExpectedAtlasHeight <= 0)
                return Rectangle.Empty;

            float sx = (float)textureWidth / coord.ExpectedAtlasWidth;
            float sy = (float)textureHeight / coord.ExpectedAtlasHeight;

            int x = (int)MathF.Round(coord.Column * coord.CellWidth * sx);
            int y = (int)MathF.Round(coord.Row * coord.CellHeight * sy);
            int w = Math.Max(1, (int)MathF.Round(coord.CellWidth * sx));
            int h = Math.Max(1, (int)MathF.Round(coord.CellHeight * sy));

            if (x < 0 || y < 0 || x >= textureWidth || y >= textureHeight)
                return Rectangle.Empty;

            if (x + w > textureWidth)
                w = textureWidth - x;
            if (y + h > textureHeight)
                h = textureHeight - y;

            return new Rectangle(x, y, w, h);
        }

        /// <summary>
        /// Fits a skill icon inside <paramref name="bounds"/> preserving its native aspect ratio (zero distortion).
        /// </summary>
        public static Rectangle ComputeAspectFitRect(Rectangle bounds, int srcWidth, int srcHeight, float fillRatio = 1f)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0 || srcWidth <= 0 || srcHeight <= 0)
                return bounds;

            float availW = bounds.Width * fillRatio;
            float availH = bounds.Height * fillRatio;
            float scale = MathF.Min(availW / srcWidth, availH / srcHeight);
            int dw = Math.Max(1, (int)MathF.Round(srcWidth * scale));
            int dh = Math.Max(1, (int)MathF.Round(srcHeight * scale));
            return new Rectangle(
                bounds.X + (bounds.Width - dw) / 2,
                bounds.Y + (bounds.Height - dh) / 2,
                dw,
                dh);
        }

        private static Texture2D ExtractCellTexture(GraphicsDevice gd, Texture2D atlas, Rectangle srcRect)
        {
            var data = new Color[srcRect.Width * srcRect.Height];
            atlas.GetData(0, srcRect, data, 0, data.Length);
            var cell = new Texture2D(gd, srcRect.Width, srcRect.Height, mipmap: false, SurfaceFormat.Color);
            cell.SetData(data);
            return cell;
        }

        private static long BuildCacheKey(SkillIconAtlasType atlas, int col, int row, bool usable, int texW, int texH)
            => ((long)atlas << 40) | ((long)(usable ? 1 : 0) << 39) | ((long)(col & 0x3F) << 33) | ((long)(row & 0x3F) << 27) | ((long)(texW & 0x1FFF) << 14) | (long)(texH & 0x3FFF);

        /// <summary>
        /// Returns true when the given atlas path has already been reported missing on disk.
        /// </summary>
        public static bool IsAtlasReportedMissing(string atlasPath)
        {
            if (string.IsNullOrEmpty(atlasPath))
                return false;
            lock (s_missingLoggedPaths)
            {
                return s_missingLoggedPaths.Contains(atlasPath);
            }
        }
    }
}
