using HexIDE.Tests.Projects;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// The class-level counterpart of <see cref="StandInProjectFormatAttribute"/>: it sets <see cref="StandInFormat"/> as the
/// fallback that <see cref="Vb6FormatFixture"/> sets to VB6's, for a test class whose tests need a project format only because
/// the IDE asks a document's project for one, and check nothing VB6's format decides. It is set before the class's
/// constructor runs, so a class that builds a code window there gets it too, and it binds no provider type (#3663).
/// </summary>
internal sealed class StandInFormatFixture : IDisposable
{
    private readonly IProjectFileFormat? _previous;

    public StandInFormatFixture()
    {
        _previous = ProjectFormats.TestFixturesOnlyFallback;
        ProjectFormats.TestFixturesOnlyFallback = new StandInFormat();
    }

    public void Dispose() => ProjectFormats.TestFixturesOnlyFallback = _previous;
}
