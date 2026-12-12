using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Projects;

// #6229: z7's own save writes the derived rectangle (oracle PRs #6648 and #6698).
// Save Project in the edited-module probe left the untouched form alone (oracle PR #6712).
public class OuterLineFormSaveTests : IDisposable
{
    private readonly string dir = Path.Join(Path.GetTempPath(), "hexide-outer-lines-" + Guid.NewGuid().ToString("N"));
    private readonly List<ProjectDefinition> loaded = new();
    private readonly IWindowManager picker = Substitute.For<IWindowManager>();
    private readonly IEventBus events = Substitute.For<IEventBus>();
    private ProjectGroupDefinition? group;

    private const string OuterLines = "Height = 5000\r\nLeft = 1200\r\nTop = 1200\r\nWidth = 8000\r\n";
    private const string ClientSize = "ClientWidth = 4560\r\nClientHeight = 3015\r\n";

    public OuterLineFormSaveTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        Directory.Delete(dir, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string ProjectPath => Path.Join(dir, "P.vbp");
    private string FormPath => Path.Join(dir, "Form1.frm");
    private string PlainPath => Path.Join(dir, "Form2.frm");
    private string CompanionPath => Path.Join(dir, "Form1.frx");

    private static string FormSource(string name, string size, string picture = "") =>
        $"VERSION 5.00\r\nBegin VB.Form {name}\r\nCaption = \"{name}\"\r\nClientLeft = 60\r\nClientTop = 345\r\n"
        + size + picture + $"End\r\nAttribute VB_Name = \"{name}\"\r\n";

    private void WriteForm1(string size) =>
        File.WriteAllText(FormPath, FormSource("Form1", size, "Icon = \"Form1.frx\":0000\r\nStartUpPosition = 3\r\n"));

    private async Task<(ProjectService Service, ProjectDefinition Project, FormDefinition Form)> Open(
        bool outerLines = true, string borderStyle = "")
    {
        WriteForm1((outerLines ? OuterLines : ClientSize) + borderStyle);
        File.WriteAllBytes(CompanionPath, [4, 0, 0, 0, 1, 2, 3, 4]);
        File.WriteAllText(PlainPath, FormSource("Form2", ClientSize));
        File.WriteAllText(ProjectPath, "Type=Exe\r\nForm=Form1.frm\r\nForm=Form2.frm\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n");

        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(loaded);
        manager.CurrentGroup.Returns(_ => group);
        manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(new List<BaseEditorWindowViewModel>());
        var localization = Substitute.For<HexIDE.Localization.ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(ci => ci.Arg<string>());
        var service = new ProjectService(
            () => throw new InvalidOperationException("new-project dialog must not be reached"),
            picker, events, manager, Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            sidecar, new FileBaselineStore(), localization,
            new HeaderRefresher(events, dock, new BreakpointService(), new BookmarkService()), InBoxRegistry.Create());

        await service.OpenProject(ProjectPath);
        var project = loaded.Single();
        return (service, project, project.Forms.Single(f => f.Name == "Form1"));
    }

    private static DateTime Backdate(string path)
    {
        File.SetLastWriteTimeUtc(path, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        return File.GetLastWriteTimeUtc(path);
    }

    private static void CheckClientLines(string path)
    {
        var properties = File.ReadAllLines(path).Where(line => line.StartsWith("   ", StringComparison.Ordinal)
            && line.Contains('=')).Select(line => line.Split('=', 2))
            .ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim());
        properties.Should().Contain("ClientLeft", "1320").And.Contain("ClientTop", "1665")
            .And.Contain("ClientWidth", "7755").And.Contain("ClientHeight", "4410")
            .And.Contain("ScaleWidth", "7755").And.Contain("ScaleHeight", "4410");
        properties.Should().NotContainKeys("Left", "Top", "Width", "Height");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_project_or_group_save_leaves_a_clean_outer_line_form_and_its_companion_on_disk(bool saveGroup)
    {
        var (service, project, form) = await Open();
        var plain = project.Forms.Single(f => f.Name == "Form2");
        plain.UpdateCode(plain.Code + "' edited\r\n");
        var frmTime = Backdate(FormPath);
        var frxTime = Backdate(CompanionPath);
        var plainTime = Backdate(PlainPath);
        var projectTime = Backdate(ProjectPath);
        var frm = File.ReadAllBytes(FormPath);
        var frx = File.ReadAllBytes(CompanionPath);

        if (saveGroup)
        {
            group = new ProjectGroupDefinition("Group1") { AbsolutePath = Path.Join(dir, "Group1.vbg") };
            await service.SaveAllProjects(false);
            File.ReadAllText(group.AbsolutePath!).Should().Contain("P.vbp");
        }
        else
            await service.SaveProject(project, false);

        File.GetLastWriteTimeUtc(FormPath).Should().Be(frmTime);
        File.GetLastWriteTimeUtc(CompanionPath).Should().Be(frxTime);
        File.ReadAllBytes(FormPath).Should().Equal(frm);
        File.ReadAllBytes(CompanionPath).Should().Equal(frx);
        File.GetLastWriteTimeUtc(PlainPath).Should().BeAfter(plainTime);
        File.GetLastWriteTimeUtc(ProjectPath).Should().BeAfter(projectTime);
        File.ReadAllText(ProjectPath).Should().Contain("Form=Form1.frm");
        events.DidNotReceive().Publish(Arg.Is<DocumentSavedEvent>(saved => saved.Form == form));
        events.Received(1).Publish(Arg.Is<DocumentSavedEvent>(saved => saved.Form == plain));
    }

    // Case f1 (oracle PR #6748), using the clean-save rule from z7 (oracle PR #6712).
    [Fact]
    public async Task Save_Project_leaves_a_clean_fixed_frame_form_on_disk()
    {
        var (service, project, _) = await Open(borderStyle: "BorderStyle = 1  'Fixed Single\r\n");
        var time = Backdate(FormPath);
        var original = File.ReadAllBytes(FormPath);

        await service.SaveProject(project, false);

        File.GetLastWriteTimeUtc(FormPath).Should().Be(time);
        File.ReadAllBytes(FormPath).Should().Equal(original);
    }

    [Fact]
    public async Task Save_Project_normalizes_an_edited_outer_line_form()
    {
        var (service, project, form) = await Open();
        var time = Backdate(FormPath);
        form.UpdateCode(form.Code + "' edited\r\n");

        await service.SaveProject(project, false);

        File.GetLastWriteTimeUtc(FormPath).Should().BeAfter(time);
        File.ReadAllText(FormPath).Should().Contain("' edited");
        CheckClientLines(FormPath);
        events.Received(1).Publish(Arg.Is<DocumentSavedEvent>(saved => saved.Form == form));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_forms_own_Save_normalizes_even_when_it_is_clean(bool saveAs)
    {
        var (service, _, form) = await Open();
        var time = Backdate(FormPath);
        var original = File.ReadAllBytes(FormPath);
        var path = saveAs ? Path.Join(dir, "Copy.frm") : FormPath;
        if (saveAs)
            picker.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(Task.FromResult<string?>(path));

        (await service.SaveForm(form, saveAs)).Should().BeTrue();

        CheckClientLines(path);
        if (saveAs)
        {
            File.GetLastWriteTimeUtc(FormPath).Should().Be(time);
            File.ReadAllBytes(FormPath).Should().Equal(original);
        }
    }

    [Fact]
    public async Task Save_Project_leaves_the_form_unchanged_after_its_own_Save()
    {
        var (service, project, form) = await Open();
        (await service.SaveForm(form, false)).Should().BeTrue();
        var time = Backdate(FormPath);

        await service.SaveProject(project, false);

        File.GetLastWriteTimeUtc(FormPath).Should().Be(time);
        CheckClientLines(FormPath);
    }

    [Fact]
    public async Task Reload_adopts_the_outer_lines_from_disk()
    {
        var (service, project, form) = await Open(outerLines: false);
        WriteForm1(OuterLines);
        var time = Backdate(FormPath);
        var original = File.ReadAllBytes(FormPath);

        (await service.ReloadFormFromDisk(form)).Should().BeTrue();
        await service.SaveProject(project, false);

        File.GetLastWriteTimeUtc(FormPath).Should().Be(time);
        File.ReadAllBytes(FormPath).Should().Equal(original);
    }
}
