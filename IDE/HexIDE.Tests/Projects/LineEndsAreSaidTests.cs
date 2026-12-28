using System.IO;
using System.Text;
using Avalonia.Headless.XUnit;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A save writes CRLF to files that had LF line ends, which VB6 needs. It says so once for a project, since one changed line then
/// shows as every line of the file in git (#8336).
/// </summary>
public sealed class LineEndsAreSaidTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-line-ends-").FullName;
    private readonly List<ProjectDefinition> loaded = [];
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly List<string> said = [];
    private ProjectService service;

    public LineEndsAreSaidTests() => service = Start();

    /// <summary>HexIDE as it starts, with what it keeps in the profile.</summary>
    private ProjectService Start()
    {
        loaded.Clear();
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(loaded);
        manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(call => loaded.Add(call.Arg<ProjectDefinition>()));
        manager.When(m => m.UnloadAllProjects()).Do(_ => loaded.Clear());
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        localization.GetString("Str.Dialog.LineEndsChanged").Returns("CRLF now:{0}");
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            said.Add(call.ArgAt<string>(0));
            return MessageBoxResult.Ok;
        });
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            call.Arg<SaveChangesViewModel>().Yes();
            return true;
        });
        return new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, new EventBus(), manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(),
            localization, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), runRecords: new ProjectRunRecords(FileOf("records")));
    }

    public void Dispose()
    {
        AtomicFileWriter.OpenStream.Value = null;
        DirectoryCleanup.DeleteWhenReleased(directory);
    }

    private string FileOf(string name) => Path.Join(directory, name);

    private static string Said(params string[] files) => "CRLF now:" + string.Join("\n", files.Select(file => "  • " + file));

    private bool HasOnlyCrlf(string name) =>
        File.ReadAllText(FileOf(name)) is var text && text.Contains('\n') && !text.Replace("\r\n", "").Contains('\n');

    private async Task<ProjectDefinition> Open(string lineEnd, int modules = 2, string name = "P")
    {
        void Write(string file, string text) => File.WriteAllText(FileOf(file), text.Replace("\r\n", lineEnd));
        Write(name + "Form.frm", $"VERSION 5.00\r\nBegin VB.Form {name}Form \r\n   Caption         =   \"One\"\r\nEnd\r\nAttribute VB_Name = \"{name}Form\"\r\nOption Explicit\r\n");
        var lines = $"Type=Exe\r\nForm={name}Form.frm\r\n";
        for (var i = 1; i <= modules; i++)
        {
            Write($"{name}{i}.bas", $"Attribute VB_Name = \"{name}{i}\"\r\nPublic Sub Eins{i}()\r\nEnd Sub\r\n");
            lines += $"Module={name}{i}; {name}{i}.bas\r\n";
        }
        Write(name + ".vbp", lines + $"Startup=\"{name}Form\"\r\nName=\"{name}\"\r\n");
        await service.OpenProject(FileOf(name + ".vbp"));
        return loaded.Last();
    }

    private static ModuleDefinition Edited(ProjectDefinition project, int index)
    {
        var module = project.Modules[index];
        module.UpdateCode(module.Code + "' edited\r\n");
        return module;
    }

    [AvaloniaFact]
    public async Task The_first_save_that_changes_line_ends_names_the_files_and_later_ones_say_nothing()
    {
        var project = await Open("\n");
        Edited(project, 0);

        await service.SaveProject(project, saveAs: false);

        said.Should().Equal(Said("P1.bas", "P.vbp"));
        HasOnlyCrlf("P1.bas").Should().BeTrue();
        HasOnlyCrlf("P2.bas").Should().BeFalse("nothing in it changed, so it isn't written");

        await service.SaveModule(Edited(project, 1), saveAs: false);
        HasOnlyCrlf("P2.bas").Should().BeTrue();
        said.Should().ContainSingle("it's said once for a project");
    }

    [AvaloniaTheory]
    [InlineData("form")]
    [InlineData("module")]
    public async Task A_member_saved_alone_says_it_too(string kind)
    {
        var project = await Open("\n");
        if (kind == "form")
        {
            var form = project.Forms.Single();
            form.UpdateCode(form.Code + "' edited\r\n");
            await service.SaveForm(form, saveAs: false);
        }
        else
            await service.SaveModule(Edited(project, 0), saveAs: false);

        said.Should().Equal(Said(kind == "form" ? "PForm.frm" : "P1.bas"));
    }

    // Git checks the files out with LF again, and a day later there's nothing new to tell.
    [AvaloniaFact]
    public async Task Each_project_is_told_about_once_and_in_no_later_session_again()
    {
        for (var session = 1; session <= 2; session++)
        {
            foreach (var name in new[] { "P", "Q" })
            {
                var project = await Open("\n", name: name);
                await service.SaveModule(Edited(project, 0), saveAs: false);
                HasOnlyCrlf(name + "1.bas").Should().BeTrue();
            }
            service = Start();
        }

        said.Should().Equal(Said("P1.bas"), Said("Q1.bas"));
    }

    [AvaloniaTheory]
    [InlineData("the project")]
    [InlineData("every project")]
    public async Task A_save_on_the_way_out_leaves_it_to_another_save(string closes)
    {
        var project = await Open("\n");
        Edited(project, 0);

        await (closes == "the project" ? service.UnloadProject(project) : service.UnloadAllProjects());
        HasOnlyCrlf("P1.bas").Should().BeTrue("it was saved");
        said.Should().BeEmpty("nobody should have to press OK to get out");

        loaded.Clear();
        project = await Open("\n");
        await service.SaveModule(Edited(project, 1), saveAs: false);
        said.Should().Equal(Said("P2.bas"));
    }

    [AvaloniaFact]
    public async Task A_file_that_couldnt_be_written_isnt_said_to_be_saved()
    {
        var project = await Open("\n");
        Edited(project, 0);
        Edited(project, 1);
        AtomicFileWriter.OpenStream.Value = temporary => temporary.StartsWith(FileOf("P2.bas."), StringComparison.Ordinal)
            ? throw new UnauthorizedAccessException("denied") : new FileStream(temporary, FileMode.CreateNew, FileAccess.Write);

        var save = () => service.SaveProject(project, saveAs: false);

        await save.Should().ThrowAsync<Exception>();
        HasOnlyCrlf("P1.bas").Should().BeTrue();
        HasOnlyCrlf("P2.bas").Should().BeFalse();
        said.Where(text => text.StartsWith("CRLF now", StringComparison.Ordinal)).Should().Equal(Said("P1.bas"));
    }

    [AvaloniaFact]
    public async Task A_long_list_is_cut()
    {
        var project = await Open("\n", modules: 12);
        for (var i = 0; i < 12; i++)
            Edited(project, i);

        await service.SaveProject(project, saveAs: false);

        said.Should().ContainSingle().Which.Should().EndWith("  • P10.bas\n  …").And.NotContain("P11.bas");
    }

    [AvaloniaTheory]
    [InlineData("CRLF files")]
    [InlineData("Save As")]
    public async Task Nothing_is_said_where_no_file_got_other_line_ends(string how)
    {
        var project = await Open(how == "CRLF files" ? "\r\n" : "\n");
        var module = Edited(project, 0);
        if (how == "Save As")
        {
            windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>())
                .Returns(Task.FromResult<string?>(FileOf("Copy.bas")));
            (await service.SaveModule(module, saveAs: true)).Should().BeTrue();
            File.Exists(FileOf("Copy.bas")).Should().BeTrue();
            HasOnlyCrlf("P1.bas").Should().BeFalse("the old file stays as it was");
        }
        else
            await service.SaveProject(project, saveAs: false);

        said.Should().BeEmpty();
    }

    // The next save by a person still says it: only an agent has read the reply.
    [AvaloniaFact]
    public async Task An_automation_caller_reads_it_in_its_reply()
    {
        var project = await Open("\n");
        var reply = new SaveRewriteReport();

        (await service.SaveModule(Edited(project, 0), saveAs: false, interactive: false, rewrites: reply)).Should().BeTrue();

        said.Should().BeEmpty();
        reply.Note.Should().Be(" P1.bas had LF line ends, and was saved with CRLF, since the project's format needs that.");
        await service.SaveModule(Edited(project, 1), saveAs: false);
        said.Should().Equal(Said("P2.bas"));
    }
}
