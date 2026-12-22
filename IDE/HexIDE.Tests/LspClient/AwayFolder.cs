using HexIDE.IO;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.LspClient;

/// <summary>
/// A local folder that stands in for one on another computer once <see cref="Leave"/> is called: the walk can't read it,
/// as it can't read a host it won't contact. Anything that opens the folder without asking the walk still succeeds, so a
/// test fails by its result and needs no network (#6131).
/// </summary>
internal sealed class AwayFolder : IDisposable
{
    private readonly Func<string, FileAttributes> _attributesOf = LocalPath.Attributes;

    public string Path { get; } = Directory.CreateDirectory(
        System.IO.Path.Combine(ResolvedTemp.Root, "hexide-away-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Leave() => LocalPath.Attributes = path => path.StartsWith(Path, StringComparison.OrdinalIgnoreCase)
        ? throw new IOException("stands in for a computer the walk won't contact")
        : _attributesOf(path);

    public void Dispose()
    {
        LocalPath.Attributes = _attributesOf;
        Directory.Delete(Path, true);
    }
}
