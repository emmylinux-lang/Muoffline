using System.Reflection;

namespace Client.Main.Data;

/// <summary>
/// Provides fallback access to embedded Season 6 table files when external files
/// under <see cref="Constants.DataPath"/> are not present.
/// External files on disk MUST always be checked before calling this helper.
/// </summary>
internal static class EmbeddedS6Data
{
    private const string ResourcePrefix = "Client.Main.Data.S6.";

    public static Stream Open(string fileName)
    {
        var resourceName = ResourcePrefix + fileName;
        return Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
            ?? throw new FileNotFoundException($"Embedded S6 resource not found: {resourceName}", resourceName);
    }

    public static bool Exists(string fileName)
    {
        var resourceName = ResourcePrefix + fileName;
        var names = Assembly.GetExecutingAssembly().GetManifestResourceNames();
        return Array.IndexOf(names, resourceName) >= 0;
    }
}
