using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Projects;

// #6004: load and Save As measured in docs/vb6-fidelity-oracle/how-deep-controls-nest-in-a-form.md.
public class FormNestingSaveTests : IDisposable
{
    private readonly string dir = Path.Join(Path.GetTempPath(), "hexide-form-nesting-" + Guid.NewGuid().ToString("N"));
    private readonly List<ProjectDefinition> loaded = new();
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();

    public FormNestingSaveTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    private ProjectService MakeService()
    {
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(_ => loaded);
        manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var localization = Substitute.For<HexIDE.Localization.ILocalizationService>();
        localization.GetString("Str.ProjectLoad.NestingLimit")
            .Returns("Line {0}: Maximum nesting level for controls exceeded with {1}.");
        return new ProjectService(
            () => throw new InvalidOperationException("new-project dialog must not be reached"), windows,
            Substitute.For<IEventBus>(), manager, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(), localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
    }

    private (string Project, string Form) WriteProject()
    {
        var project = Path.Join(dir, "P.vbp");
        var form = Path.Join(dir, "Form1.frm");
        File.WriteAllText(project, "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n");
        var source = new StringBuilder("VERSION 5.00\r\nBegin VB.Form Form1\r\nCaption = \"Form1\"\r\n"
            + "ClientHeight = 3000\r\nClientLeft = 0\r\nClientTop = 0\r\nClientWidth = 3000\r\n"
            + "ScaleHeight = 3000\r\nScaleWidth = 3000\r\nStartUpPosition = 3\r\n");
        for (var i = 1; i <= 25; i++)
            source.Append($"Begin VB.PictureBox PictureBox{i}\r\nHeight = 2000\r\nLeft = 10\r\nTop = 10\r\nWidth = 2000\r\nTabIndex = {i - 1}\r\n");
        for (var i = 0; i <= 25; i++) source.Append("End\r\n");
        File.WriteAllText(form, source.Append("Attribute VB_Name = \"Form1\"\r\n").ToString());
        return (project, form);
    }

    [Fact]
    public async Task Opening_a_saved_project_shows_the_nesting_line_and_keeps_the_original()
    {
        var (project, path) = WriteProject();
        var bytes = File.ReadAllBytes(path);
        var time = File.GetLastWriteTimeUtc(path);
        await MakeService().OpenProject(project);
        var opened = loaded.Single().Forms.Single();
        opened.LoadedWithErrors.Should().BeTrue();
        opened.CanSaveFaithfully.Should().BeTrue();
        opened.Components.Should().HaveCount(25);
        await windows.Received().MessageBox(Arg.Is<string>(message => message.Contains(
            "Line 161: Maximum nesting level for controls exceeded with PictureBox25.")), Arg.Any<string>(),
            Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>());
        File.ReadAllBytes(path).Should().Equal(bytes);
        File.GetLastWriteTimeUtc(path).Should().Be(time);
    }

    [Fact]
    public async Task Plain_Save_uses_the_picker_and_writes_only_kept_controls()
    {
        var (project, path) = WriteProject();
        var bytes = File.ReadAllBytes(path);
        var time = File.GetLastWriteTimeUtc(path);
        var service = MakeService();
        await service.OpenProject(project);
        var opened = loaded.Single().Forms.Single();
        var copy = Path.Join(dir, "Recovered.frm");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>())
            .Returns(Task.FromResult<string?>(copy));
        (await service.SaveForm(opened, false)).Should().BeTrue();
        await windows.Received(1).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
        File.ReadAllBytes(path).Should().Equal(bytes);
        File.GetLastWriteTimeUtc(path).Should().Be(time);
        var saved = File.ReadAllText(copy);
        saved.Should().Contain("PictureBox24").And.NotContain("PictureBox25");
        saved.ReplaceLineEndings("\n").Split('\n').Count(line => line.TrimStart().StartsWith("Begin ", StringComparison.Ordinal))
            .Should().Be(25);
        opened.LoadedWithErrors.Should().BeFalse();
    }
}
