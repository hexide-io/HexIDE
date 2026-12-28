using System.IO;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Projects;

namespace HexIDE.Tests.IDE;

/// <summary>
/// Covers saved-model and open-buffer classification paths.
/// </summary>
public class DirtyDetectorTests
{
    private static string P(string name) => Path.Combine(Path.GetTempPath(), "hexide-dirty-tests", name);

    private static ModuleDefinition Module(string code)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Proj")
        {
            Format = new StandInFormat { RendersCode = true }
        };
        var module = new ModuleDefinition(project, "Mod1", ModuleKind.StandardModule);
        module.UpdateCode(code);
        return module;
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpenModule_AppliedBufferStillUsesSavedBaseline(bool classModule)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Proj")
        {
            Format = new StandInFormat { RendersCode = true }
        };
        var module = new ModuleDefinition(project, "Mod1",
            classModule ? ModuleKind.ClassModule : ModuleKind.StandardModule);
        module.UpdateCode("Option Explicit\r\n");
        var baseline = new FileBaselineStore();
        var path = P(classModule ? "Mod1.cls" : "Mod1.bas");
        baseline.Record(path, ProjectFormats.Of(module.Owner).RenderModule(module, Path.GetFileName(path)).Text);
        var events = new EventBus();
        using var editor = HexIDE.Tests.Projects.ExternalFormChangeTests.Editor(Substitute.For<IProjectService>(), events)
            .Initialize(module);
        editor.Document.Text += "' edited\r\n";
        events.Publish(new HexIDE.Events.ApplyAllUnsavedChangesEvent());
        editor.BufferBody.Should().Be(module.Code);
        module.Code.Should().Contain("' edited");

        var projectService = Substitute.For<IProjectService>();
        projectService.HasUnsavedChanges(module).Returns(true);
        new DirtyDetector(baseline, projectService)
            .Classify(new WatchedFileTarget(path, null, module, editor, null))
            .Should().Be(ReloadDecision.Conflict);
    }

    [Fact]
    public void NotOpenModule_ModelMatchesBaseline_IsCleanReload()
    {
        var baseline = new FileBaselineStore();
        var path = P("a.bas");
        var module = Module("Public Sub Foo()\nEnd Sub");
        // The on-disk baseline is the full file (header + body); .bas/.cls keep the header out of Code,
        // so reconstruct the disk form to model "disk == model, no unsaved edits".
        baseline.Record(path, ProjectFormats.Of(module.Owner).RenderModule(module, Path.GetFileName(path)).Text);

        var sut = new DirtyDetector(baseline, Substitute.For<IProjectService>());
        sut.Classify(new WatchedFileTarget(path, null, module, null, null))
            .Should().Be(ReloadDecision.CleanReload);
    }

    [Theory]
    [InlineData(ModuleKind.StandardModule, 1252, false, "café")]
    [InlineData(ModuleKind.ClassModule, 1252, false, "café")]
    [InlineData(ModuleKind.StandardModule, 1252, false, "€")]
    [InlineData(ModuleKind.ClassModule, 1252, false, "€")]
    [InlineData(ModuleKind.StandardModule, 65001, true, "café")]
    [InlineData(ModuleKind.ClassModule, 65001, true, "café")]
    public void NotOpenModule_EncodedModelMatchesByteBaseline_IsCleanReload(
        ModuleKind kind, int codePage, bool bom, string comment)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Proj")
        {
            Format = new StandInFormat { RendersCode = true }
        };
        var module = new ModuleDefinition(project, "Mod1", kind)
        {
            TextEncoding = new Vb6TextEncoding(codePage, bom)
        };
        module.UpdateCode($"' {comment}\r\nPublic Sub Foo()\r\nEnd Sub");
        var path = P("encoded.bas");
        var baseline = new FileBaselineStore();
        baseline.Record(path, Vb6TextFile.Encode(
            ProjectFormats.Of(module.Owner).RenderModule(module, Path.GetFileName(path)).Text, module.TextEncoding));

        var sut = new DirtyDetector(baseline, Substitute.For<IProjectService>());
        sut.Classify(new WatchedFileTarget(path, null, module, null, null))
            .Should().Be(ReloadDecision.CleanReload);
    }

    [Theory]
    [InlineData(ModuleKind.UserControl, false)]
    [InlineData(ModuleKind.PropertyPage, false)]
    [InlineData(ModuleKind.UserControl, true)]
    [InlineData(ModuleKind.PropertyPage, true)]
    public void NotOpenDesignerModule_UsesRenderComparison(ModuleKind kind, bool dirty)
    {
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "Proj"), "Control1", kind);
        var path = P("Control1.ctl");
        var baseline = new FileBaselineStore();
        // Deliberately disagree with the render verdict: raw bytes cannot answer this question.
        baseline.Record(path, dirty ? module.Code : "designer block and code");
        var projectService = Substitute.For<IProjectService>();
        projectService.HasUnsavedChanges(module).Returns(dirty);

        var sut = new DirtyDetector(baseline, projectService);
        sut.Classify(new WatchedFileTarget(path, null, module, null, null))
            .Should().Be(dirty ? ReloadDecision.Conflict : ReloadDecision.CleanReload);
    }

    // One without its name line is written with it, so what a save would write differs from the disk with no edit at all (#8595).
    [Theory]
    [InlineData(true, ReloadDecision.Conflict)]
    [InlineData(false, ReloadDecision.CleanReload)]
    public void NotOpenModule_ModelDiffersFromBaseline_IsJudgedByItsUnsavedEdits(bool unsaved, ReloadDecision expected)
    {
        var baseline = new FileBaselineStore();
        var path = P("a.bas");
        baseline.Record(path, "Public Sub OnDisk()\nEnd Sub"); // last-known disk
        var module = Module("Public Sub InIde()\nEnd Sub");
        var projectService = Substitute.For<IProjectService>();
        projectService.HasUnsavedChanges(module).Returns(unsaved);

        var sut = new DirtyDetector(baseline, projectService);
        sut.Classify(new WatchedFileTarget(path, null, module, null, null))
            .Should().Be(expected);
    }

    // Skipping it left the old text in the project after the file had gone and come back, for the next save to write (#8607).
    [Theory]
    [InlineData(true, ReloadDecision.Conflict)]
    [InlineData(false, ReloadDecision.CleanReload)]
    public void NotOpenModule_NoBaseline_IsJudgedByItsUnsavedEdits(bool unsaved, ReloadDecision expected)
    {
        var module = Module("Public Sub Foo()\nEnd Sub");
        var projectService = Substitute.For<IProjectService>();
        projectService.HasUnsavedChanges(module).Returns(unsaved);

        new DirtyDetector(new FileBaselineStore(), projectService)
            .Classify(new WatchedFileTarget(P("a.bas"), null, module, null, null)).Should().Be(expected);
    }

    // ── not-open forms (issue #23) ────────────────────────────────────────────
    // A .frm can't be hashed against an editor buffer, so a not-open form is classified by asking the
    // project service whether the model has unsaved edits. Skipping instead left the cached model stale,
    // and SaveProject — which writes every form unconditionally — then wrote it back over the external
    // change, silently discarding pulled work.

    private static FormDefinition Form()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Proj");
        return new FormDefinition(project, StandInFormClass.Instance, "Form1");
    }

    [Fact]
    public void NotOpenForm_ModelHasNoUnsavedEdits_IsCleanReload()
    {
        var form = Form();
        var projectService = Substitute.For<IProjectService>();
        projectService.HasUnsavedChanges(form).Returns(false);

        var sut = new DirtyDetector(new FileBaselineStore(), projectService);
        sut.Classify(new WatchedFileTarget(P("Form1.frm"), form, null, null, null))
            .Should().Be(ReloadDecision.CleanReload);
    }

    [Fact]
    public void NotOpenForm_ModelHasUnsavedEdits_IsConflict()
    {
        var form = Form();
        var projectService = Substitute.For<IProjectService>();
        projectService.HasUnsavedChanges(form).Returns(true);

        var sut = new DirtyDetector(new FileBaselineStore(), projectService);
        sut.Classify(new WatchedFileTarget(P("Form1.frm"), form, null, null, null))
            .Should().Be(ReloadDecision.Conflict);
    }
}
