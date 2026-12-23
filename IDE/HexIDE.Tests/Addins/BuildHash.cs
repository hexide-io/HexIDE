using System.Text;
using HexIDE.Addins;

namespace HexIDE.Tests.Addins;

/// <summary>A build hash for a made-up build, in the form a real one has: a list naming anything else is refused (#315).</summary>
internal static class BuildHash
{
    public static string Of(string name) => PackageCrypto.Sha256Hex(Encoding.UTF8.GetBytes(name));
}
