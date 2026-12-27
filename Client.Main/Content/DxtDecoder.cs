using System;
using Microsoft.Xna.Framework;

namespace Client.Main.Content
{
    /// <summary>
    /// Software DXT (S3TC) texture decompression for platforms that don't support it natively (e.g., Android).
    /// Supports DXT1, DXT3, and DXT5 formats.
    /// </summary>
    public static class DxtDecoder
    {
        /// <summary>
        /// Decompresses DXT1 compressed texture data to RGBA8888 format.
        /// </summary>
        public static byte[] DecompressDXT1(byte[] data, int width, int height)
        {
            if (data == null || width <= 0 || height <= 0)
                return [];

            byte[] rgba = new byte[width * height * 4];
            int offset = 0;

            for (int y = 0; y < height; y += 4)
            {
                for (int x = 0; x < width; x += 4)
                {
                    if (offset + 8 > data.Length)
                        return rgba;

                    DecompressBlockDXT1(x, y, data, offset, rgba, width, height);
                    offset += 8; // DXT1 block is 8 bytes
                }
            }
            return rgba;
        }

        /// <summary>
        /// Decompresses DXT3 compressed texture data to RGBA8888 format.
        /// </summary>
        public static byte[] DecompressDXT3(byte[] data, int width, int height)
        {
            if (data == null || width <= 0 || height <= 0)
                return [];

            byte[] rgba = new byte[width * height * 4];
            int offset = 0;

            for (int y = 0; y < height; y += 4)
            {
                for (int x = 0; x < width; x += 4)
                {
                    if (offset + 16 > data.Length)
                        return rgba;

                    DecompressBlockDXT3(x, y, data, offset, rgba, width, height);
                    offset += 16; // DXT3 block is 16 bytes (8 alpha + 8 color)
                }
            }
            return rgba;
        }

        /// <summary>
        /// Decompresses DXT5 compressed texture data to RGBA8888 format.
        /// </summary>
        public static byte[] DecompressDXT5(byte[] data, int width, int height)
        {
            if (data == null || width <= 0 || height <= 0)
                return [];

            byte[] rgba = new byte[width * height * 4];
            int offset = 0;

            for (int y = 0; y < height; y += 4)
            {
                for (int x = 0; x < width; x += 4)
                {
                    if (offset + 16 > data.Length)
                        return rgba;

                    DecompressBlockDXT5(x, y, data, offset, rgba, width, height);
                    offset += 16; // DXT5 block is 16 bytes (8 alpha + 8 color)
                }
            }
            return rgba;
        }

        private static void DecompressBlockDXT1(int x, int y, byte[] data, int offset, byte[] rgba, int width, int height)
        {
            ushort c0 = BitConverter.ToUInt16(data, offset);
            ushort c1 = BitConverter.ToUInt16(data, offset + 2);
            uint lookup = BitConverter.ToUInt32(data, offset + 4);

            Span<Color> colors = stackalloc Color[4];
            colors[0] = Unpack565(c0);
            colors[1] = Unpack565(c1);

            if (c0 > c1)
            {
                colors[2] = LerpOneThird(colors[0], colors[1]);
                colors[3] = LerpOneThird(colors[1], colors[0]);
            }
            else
            {
                colors[2] = LerpHalf(colors[0], colors[1]);
                colors[3] = new Color(0, 0, 0, 0); // Transparent
            }

            for (int by = 0; by < 4; by++)
            {
                for (int bx = 0; bx < 4; bx++)
                {
                    int code = (int)(lookup & 3);
                    lookup >>= 2;

                    SetPixel(rgba, x + bx, y + by, width, height, colors[code]);
                }
            }
        }

        private static void DecompressBlockDXT3(int x, int y, byte[] data, int offset, byte[] rgba, int width, int height)
        {
            // Alpha block (8 bytes) - 4-bit alpha per pixel
            ulong alphaData = BitConverter.ToUInt64(data, offset);

            // Color block starts after 8 bytes of alpha
            int colorOffset = offset + 8;
            ushort c0 = BitConverter.ToUInt16(data, colorOffset);
            ushort c1 = BitConverter.ToUInt16(data, colorOffset + 2);
            uint lookup = BitConverter.ToUInt32(data, colorOffset + 4);

            Span<Color> colors = stackalloc Color[4];
            colors[0] = Unpack565(c0);
            colors[1] = Unpack565(c1);
            colors[2] = LerpOneThird(colors[0], colors[1]);
            colors[3] = LerpOneThird(colors[1], colors[0]);

            for (int by = 0; by < 4; by++)
            {
                for (int bx = 0; bx < 4; bx++)
                {
                    int code = (int)(lookup & 3);
                    lookup >>= 2;

                    // Extract 4-bit alpha
                    int alphaIndex = (by * 4) + bx;
                    int alpha4 = (int)((alphaData >> (alphaIndex * 4)) & 0xF);
                    int alpha8 = (alpha4 << 4) | alpha4; // Expand to 8-bit

                    Color final = colors[code];
                    final.A = (byte)alpha8;

                    SetPixel(rgba, x + bx, y + by, width, height, final);
                }
            }
        }

        private static void DecompressBlockDXT5(int x, int y, byte[] data, int offset, byte[] rgba, int width, int height)
        {
            // Alpha block (8 bytes) - interpolated alpha
            byte a0 = data[offset];
            byte a1 = data[offset + 1];
            ulong alphaLookup = BitConverter.ToUInt64(data, offset) >> 16; // Skip a0, a1

            Span<byte> alphas = stackalloc byte[8];
            alphas[0] = a0;
            alphas[1] = a1;

            if (a0 > a1)
            {
                for (int i = 2; i < 8; i++)
                    alphas[i] = (byte)(((8 - i) * a0 + (i - 1) * a1 + 3) / 7);
            }
            else
            {
                for (int i = 2; i < 6; i++)
                    alphas[i] = (byte)(((6 - i) * a0 + (i - 1) * a1 + 2) / 5);
                alphas[6] = 0;
                alphas[7] = 255;
            }

            // Color block starts after 8 bytes of alpha
            int colorOffset = offset + 8;
            ushort c0 = BitConverter.ToUInt16(data, colorOffset);
            ushort c1 = BitConverter.ToUInt16(data, colorOffset + 2);
            uint colorLookup = BitConverter.ToUInt32(data, colorOffset + 4);

            Span<Color> colors = stackalloc Color[4];
            colors[0] = Unpack565(c0);
            colors[1] = Unpack565(c1);
            colors[2] = LerpOneThird(colors[0], colors[1]);
            colors[3] = LerpOneThird(colors[1], colors[0]);

            for (int by = 0; by < 4; by++)
            {
                for (int bx = 0; bx < 4; bx++)
                {
                    int alphaCode = (int)(alphaLookup & 7);
                    alphaLookup >>= 3;

                    int colorCode = (int)(colorLookup & 3);
                    colorLookup >>= 2;

                    Color final = colors[colorCode];
                    final.A = alphas[alphaCode];

                    SetPixel(rgba, x + bx, y + by, width, height, final);
                }
            }
        }

        /// <summary>
        /// Unpacks RGB565 format to Color (RGBA8888) with bit replication for exact 0..255 endpoints.
        /// </summary>
        private static Color Unpack565(ushort c)
        {
            int r = (c >> 11) & 0x1F;
            int g = (c >> 5) & 0x3F;
            int b = c & 0x1F;
            return new Color(
                (r << 3) | (r >> 2),
                (g << 2) | (g >> 4),
                (b << 3) | (b >> 2)
            );
        }

        private static Color LerpOneThird(Color c0, Color c1)
        {
            return new Color(
                (2 * c0.R + c1.R + 1) / 3,
                (2 * c0.G + c1.G + 1) / 3,
                (2 * c0.B + c1.B + 1) / 3
            );
        }

        private static Color LerpHalf(Color c0, Color c1)
        {
            return new Color(
                (c0.R + c1.R) >> 1,
                (c0.G + c1.G) >> 1,
                (c0.B + c1.B) >> 1
            );
        }

        /// <summary>
        /// Sets a pixel in the RGBA output buffer, clipping padded 4x4 block edges.
        /// </summary>
        private static void SetPixel(byte[] rgba, int x, int y, int width, int height, Color c)
        {
            if ((uint)x >= (uint)width || (uint)y >= (uint)height)
                return;

            int idx = (y * width + x) * 4;
            if (idx + 3 < rgba.Length)
            {
                rgba[idx] = c.R;
                rgba[idx + 1] = c.G;
                rgba[idx + 2] = c.B;
                rgba[idx + 3] = c.A;
            }
        }
    }
}
