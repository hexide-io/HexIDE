using System.IO;
using System.Text;
using Serilog;

namespace HexIDE.Addins;

/// <summary>
/// The trust files embedded in this assembly, each read by its whole resource name (#314). A match on the end of a name
/// could pick another resource, and which one would depend on an order the runtime doesn't promise. Two resources can't
/// share a whole name: the compiler refuses that.
/// </summary>
internal static class TrustResources
{
    internal const string Prefix = "HexIDE.Addins.Trust.";

    /// <summary>The file's bytes, or null, with an error logged, when this build doesn't have it.</summary>
    public static byte[]? ReadBytes(string fileName)
    {
        using var stream = typeof(TrustResources).Assembly.GetManifestResourceStream(Prefix + fileName);
        if (stream is null)
        {
            Log.Error("TrustResources: this build has no embedded {File}", fileName);
            return null;
        }
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    public static string? ReadText(string fileName) =>
        ReadBytes(fileName) is { } bytes ? Encoding.UTF8.GetString(bytes).Trim() : null;
}
