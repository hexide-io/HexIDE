using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace HexIDE.IDE;

/// <summary>Where the versions go that a save replaces in a folder that isn't HexIDE's own: a folder in the profile for each file (#8520, #9021).</summary>
internal static class RecoveryFolder
{
    /// <summary>The one for the file at <paramref name="path"/>, by its full path, or null where <paramref name="root"/> is.</summary>
    public static string? For(string? root, string path)
    {
        if (root is null)
            return null;
        var key = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows()) key = key.ToUpperInvariant();
        return Path.Combine(root, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))));
    }
}
