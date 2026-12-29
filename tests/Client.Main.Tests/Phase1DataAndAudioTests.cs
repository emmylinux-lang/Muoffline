using System.IO;
using System.Reflection;
using System.Text;
using Client.Data;
using Client.Data.OZB;
using Client.Data.Texture;
using Client.Main.Core.Utilities;

internal static class Phase1DataAndAudioTests
{
    public static void RunAll(Action<string, Action> run, Action<bool, string> isTrue)
    {
        run("OZBReader reads raw 256x256 heightmap without BMP header", () => TestRawOzbHeightmap(isTrue));
        run("BinaryReaderExtensions throws on truncated string/struct", () => TestTruncatedBinaryReader(isTrue));
        run("OZDReader validates DDS header and splits DXT1 mip levels", () => TestOzdMipSplit(isTrue));
        run("BaseReader.Load(Stream) supports seekable and non-seekable streams", () => TestBaseReaderStream(isTrue));
        run("Embedded S6 fallback resources are bundled and readable", () => TestEmbeddedS6Resources(isTrue));
        run("WorldAudioDatabase returns default map music and ambient", () => TestWorldAudioDatabase(isTrue));
    }

    private static void TestRawOzbHeightmap(Action<bool, string> isTrue)
    {
        const int headerSize = 4 + 1080;
        const int mapPixels = 256 * 256;
        byte[] buffer = new byte[headerSize + mapPixels];
        buffer[headerSize] = 42;
        buffer[headerSize + 1024] = 199;
        buffer[^1] = 255;

        var reader = new OZBReader();
        using var ms = new MemoryStream(buffer);
        var ozb = reader.Load(ms).GetAwaiter().GetResult();

        isTrue(ozb.Width == 256 && ozb.Height == 256, "Expected 256x256 OZB");
        isTrue(ozb.Data.Length == mapPixels, "Expected 65536 height pixels");
        isTrue(ozb.Data[0].R == 42, "First pixel height mismatch");
        isTrue(ozb.Data[1024].R == 199, "Middle pixel height mismatch");
        isTrue(ozb.Data[^1].R == 255, "Last pixel height mismatch");
    }

    private static void TestTruncatedBinaryReader(Action<bool, string> isTrue)
    {
        using var ms = new MemoryStream([1, 2, 3]);
        using var br = new BinaryReader(ms);

        bool stringThrew = false;
        try { _ = br.ReadString(10); }
        catch (EndOfStreamException) { stringThrew = true; }
        isTrue(stringThrew, "ReadString should throw EndOfStreamException when truncated");

        ms.Position = 0;
        bool structThrew = false;
        try { _ = br.ReadStruct<int>(); }
        catch (EndOfStreamException) { structThrew = true; }
        isTrue(structThrew, "ReadStruct should throw EndOfStreamException when truncated");
    }

    private static void TestOzdMipSplit(Action<bool, string> isTrue)
    {
        // Build an unencrypted 8x8 DXT1 DDS payload with 2 mip levels:
        // Level 0 (8x8) = 2x2 blocks * 8 bytes = 32 bytes
        // Level 1 (4x4) = 1x1 block  * 8 bytes = 8 bytes
        byte[] dds = new byte[128 + 32 + 8];
        Encoding.ASCII.GetBytes("DDS ").CopyTo(dds, 0);
        BitConverter.GetBytes(124).CopyTo(dds, 4);  // dwSize
        BitConverter.GetBytes(8).CopyTo(dds, 12);   // dwHeight
        BitConverter.GetBytes(8).CopyTo(dds, 16);   // dwWidth
        BitConverter.GetBytes(2).CopyTo(dds, 28);   // dwMipMapCount
        Encoding.ASCII.GetBytes("DXT1").CopyTo(dds, 84);
        dds[128] = 0xAA;
        dds[128 + 32] = 0x55;

        var reader = new OZDReader();
        var readDds = typeof(OZDReader).GetMethod("ReadDDS", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("OZDReader.ReadDDS method not found.");
        var tex = (TextureData)readDds.Invoke(reader, [dds])!;

        isTrue(tex.Width == 8 && tex.Height == 8, "DDS dimensions mismatch");
        isTrue(tex.Format == TextureSurfaceFormat.Dxt1, "DDS format mismatch");
        isTrue(tex.MipData.Length == 2, "Expected 2 mip levels");
        isTrue(tex.Data.Length == 32 && tex.Data[0] == 0xAA, "Level 0 data mismatch");
        isTrue(tex.MipData[1].Length == 8 && tex.MipData[1][0] == 0x55, "Level 1 data mismatch");
        isTrue(!tex.MipDataGenerated, "MipDataGenerated should be false for asset mipmaps");
    }

    private static void TestBaseReaderStream(Action<bool, string> isTrue)
    {
        byte[] buffer = new byte[4 + 1080 + 256 * 256];
        buffer[^1] = 77;
        using var nonSeekable = new NonSeekableMemoryStream(buffer);
        var ozb = new OZBReader().Load(nonSeekable).GetAwaiter().GetResult();
        isTrue(ozb.Data[^1].R == 77, "Non-seekable stream read mismatch");
    }

    private static void TestEmbeddedS6Resources(Action<bool, string> isTrue)
    {
        var asm = typeof(WorldAudioDatabase).Assembly;
        string[] expected = ["item.bmd", "mix.bmd", "movereq_eng.bmd", "skill_eng.bmd"];
        foreach (string name in expected)
        {
            string res = "Client.Main.Data.S6." + name;
            using var stream = asm.GetManifestResourceStream(res);
            isTrue(stream != null && stream.Length > 0, $"Missing embedded S6 resource: {res}");
        }
    }

    private static void TestWorldAudioDatabase(Action<bool, string> isTrue)
    {
        isTrue(WorldAudioDatabase.GetMusic(0) == "Music/main_theme.mp3", "Lorencia default music mismatch");
        isTrue(WorldAudioDatabase.GetAmbient(7) == "Sound/aWater.wav", "Atlans default ambient mismatch");
        isTrue(WorldAudioDatabase.GetMusic(9999) == null, "Unknown map should return null music");
    }

    private sealed class NonSeekableMemoryStream : MemoryStream
    {
        public NonSeekableMemoryStream(byte[] data) : base(data, writable: false) { }
        public override bool CanSeek => false;
    }
}
