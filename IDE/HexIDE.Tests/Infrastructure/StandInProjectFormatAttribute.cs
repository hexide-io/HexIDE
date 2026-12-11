using System.Reflection;
using HexIDE.Tests.Projects;
using Xunit.v3;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// Supplies <see cref="StandInFormat"/> for a test that needs a project format only because the IDE asks a document's
/// project for one, and that checks nothing VB6's format decides. It sets the same fallback as
/// <see cref="Vb6FormatAttribute"/>, so a code window built without a project gets it too, and it binds no provider type
/// (#3663).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class StandInProjectFormatAttribute : BeforeAfterTestAttribute
{
    private IProjectFileFormat? _previous;

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        _previous = ProjectFormats.TestFixturesOnlyFallback;
        ProjectFormats.TestFixturesOnlyFallback = new StandInFormat();
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test) =>
        ProjectFormats.TestFixturesOnlyFallback = _previous;
}
