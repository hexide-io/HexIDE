using System.Reflection;
using HexIDE.Runtime.Serialization;
using Xunit.v3;

namespace HexIDE.Tests.Infrastructure;

/// <summary>Supplies VB6's format for a test that needs it in its body.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class Vb6FormatAttribute : BeforeAfterTestAttribute
{
    private IProjectFileFormat? _previous;

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        _previous = ProjectFormats.TestFixturesOnlyFallback;
        ProjectFormats.TestFixturesOnlyFallback = new Vb6ProjectFileFormat();
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test) =>
        ProjectFormats.TestFixturesOnlyFallback = _previous;
}
