using System.Reflection;
using Client.Main.Core.Utilities;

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

    /// <summary>
    /// Opens an S6 table file with strict external-disk priority:
    /// checks DataPath/Local/{fileName} and DataPath/Local/Eng/{fileName} (plus optional unlocalized alias)
    /// before falling back to the embedded resource.
    /// </summary>
    public static Stream OpenDiskOrEmbedded(string fileName)
    {
        if (!string.IsNullOrEmpty(Constants.DataPath))
        {
            string local = Path.Combine(Constants.DataPath, "Local");
            string[] candidates =
            [
                Utils.GetActualPath(Path.Combine(local, fileName)),
                Utils.GetActualPath(Path.Combine(local, "Eng", fileName)),
            ];

            for (int i = 0; i < candidates.Length; i++)
            {
                string path = candidates[i];
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    return File.OpenRead(path);
            }
        }

        return Open(fileName);
    }

    public static bool Exists(string fileName)
    {
        var resourceName = ResourcePrefix + fileName;
        var names = Assembly.GetExecutingAssembly().GetManifestResourceNames();
        return Array.IndexOf(names, resourceName) >= 0;
    }
}
