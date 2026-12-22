using HexIDE.Debugging;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Debugging;

public sealed class RunScopeTests
{
    private const string StartingCode = "' starting code";
    private const string ChangedCode = "' Starting code";
    private readonly ProjectDefinition project = TestHelpers.CreateProject("P");
    private readonly ModuleDefinition module;
    private readonly RunScope scope = new();

    public RunScopeTests()
    {
        module = TestHelpers.CreateModule(project, "Module1");
        module.UpdateCode(StartingCode);
        project.AddModule(module);
        scope.Begin([project]);
    }

    [Fact]
    public void AStopTakesNoEditsByDefault() =>
        new StoppedInfo(StopReason.Breakpoint, "Module1", 1).TakesEditsOnResume.Should().BeFalse();

    [Fact]
    public void ReportingTheStartingCodeRemovesAnEditedDocument()
    {
        var document = DocumentIdentity.For(module);
        scope.RecordEdit(document, ChangedCode);
        scope.Note(false, false).Should().Contain("P.Module1");

        scope.RecordEdit(document, StartingCode);
        scope.Note(false, false).Should().BeNull();
    }

    [Fact]
    public void RestoringTheModelCodeRemovesAnEditedDocument()
    {
        module.UpdateCode(ChangedCode);
        scope.Note(false, false).Should().Contain("P.Module1");

        module.UpdateCode(StartingCode);
        scope.Note(false, false).Should().BeNull();
    }

    [Fact]
    public void ADocumentAddedDuringTheRunStaysNamedAfterItReports()
    {
        var added = TestHelpers.CreateModule(project, "Added");
        added.UpdateCode(StartingCode);
        project.AddModule(added);
        var document = DocumentIdentity.For(added);
        scope.RecordEdit(document, ChangedCode);
        scope.Note(false, false).Should().Contain("P.Added");

        scope.RecordEdit(document, StartingCode);
        scope.Note(false, false).Should().Contain("P.Added");
    }

    [Fact]
    public void ANewRunStartsWithNoChangedDocuments()
    {
        module.UpdateCode(ChangedCode);
        scope.Note(false, false).Should().Contain("P.Module1");

        scope.End();
        scope.Begin([project]);
        scope.Note(false, false).Should().BeNull();
    }
}
