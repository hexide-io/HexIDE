using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// Test fixtures build projects by hand, with no project type to set their format, so they get VB6's (#3411 slice 10b-3).
/// The product sets every project's format where it opens or makes it, and never sets this.
/// </summary>
internal sealed class Vb6FormatFixture : IDisposable
{
    private readonly IProjectFileFormat? _previous;

    public Vb6FormatFixture()
    {
        _previous = ProjectFormats.TestFixturesOnlyFallback;
        ProjectFormats.TestFixturesOnlyFallback = new Vb6ProjectFileFormat();
    }

    public void Dispose() => ProjectFormats.TestFixturesOnlyFallback = _previous;
}
