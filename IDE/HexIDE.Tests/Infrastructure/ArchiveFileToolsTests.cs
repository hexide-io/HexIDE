using System.Text;
using System.Text.Json;
using HexIDE.Desktop.Server;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.Infrastructure;

public sealed class ArchiveFileToolsTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-1118-" + Guid.NewGuid().ToString("N"));
    private readonly IDocumentDockService dock = Substitute.For<IDocumentDockService>();
    private readonly IProjectManager projects = Substitute.For<IProjectManager>();
    private readonly List<BaseEditorWindowViewModel> tabs = [];
    private readonly ArchiveProjectService archives;
    private readonly IdeContext context;
    private readonly HexIdeTools tools;
    private readonly EditorService editors;

    public ArchiveFileToolsTests()
    {
        Directory.CreateDirectory(directory);
        projects.LoadedProjects.Returns(Array.Empty<ProjectDefinition>());
        dock.OpenDocuments.Returns(tabs);
        dock.AllTabs.Returns(_ => tabs.ToArray());
        dock.When(d => d.OpenDocument(Arg.Any<BaseEditorWindowViewModel>(), Arg.Any<bool>()))
            .Do(call => tabs.Add(call.Arg<BaseEditorWindowViewModel>()));
        dock.TryActivate(Arg.Any<Func<ProjectFileDocumentViewModel, bool>>(), Arg.Any<bool>())
            .Returns(call => tabs.OfType<ProjectFileDocumentViewModel>().Any(call.Arg<Func<ProjectFileDocumentViewModel, bool>>()));
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        archives = new ArchiveProjectService(dock, Substitute.For<IRecentProjectsService>(), localization,
            Substitute.For<IWindowManager>(), InBoxRegistry.LanguageEditing());
        editors = new EditorService(Substitute.For<HexIDE.IDE.IWindowManager>(), new HexIDE.Debugging.RunScope(), dock, () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException(), () => new ProjectDocumentViewModel(localization),
            () => throw new InvalidOperationException(), () => projects, localization,
            projects: () => Substitute.For<IProjectService>());
        context = new IdeContext(projects, dock, Substitute.For<ILspClient>(), editors, null!, null!, null!, null!,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, archives: archives);
        tools = new HexIdeTools(context);
    }

    [AvaloniaFact]
    public async Task Office_modules_are_listed_and_opened_readonly_by_automation()
    {
        var path = HexIDE.Tests.Projects.OfficeProjectBrowsingTests.CorpusFile("basic.xlsm");
        await archives.Open(path);
        var reply = await tools.GetProjectInfoAsync(TestContext.Current.CancellationToken);
        var listed = JsonSerializer.SerializeToElement(reply).GetProperty("Projects")[0];
        listed.GetProperty("Path").GetString().Should().Be(path);
        listed.GetProperty("Entries").EnumerateArray().Select(e => e.GetString()).Should().Contain("/Standard/Module1");
        var opened = await tools.OpenFileAsync("/Standard/Module1", project: path, line: 1);
        opened.Success.Should().BeTrue(opened.Error);
        opened.Note.Should().Contain("Language servers know it as Module1.bas");
        var tab = tabs.OfType<ArchiveDocumentViewModel>().Single();
        tab.Document.Text.Should().Contain("Option Explicit");
        tab.IsReadOnlyDocument.Should().BeTrue();
        var entryUris = listed.GetProperty("EntryUris").EnumerateArray();
        entryUris.Single(e => e.GetProperty("Path").GetString() == "/Standard/Module1")
            .GetProperty("Uri").GetString().Should().Be(tab.DocumentUri);
        tab.DocumentUri.Should().Contain("/Standard/Module1.bas?");
    }

    [AvaloniaTheory]
    [InlineData("Example.vbp", false)]
    [InlineData("Group.vbg", true)]
    [InlineData("Example.rdproj", false)]
    public async Task Open_file_opens_the_project_or_group_file_in_its_editor(string filename, bool groupFile)
    {
        var path = Path.Combine(directory, filename);
        var contributed = filename.EndsWith(".rdproj", StringComparison.Ordinal);
        var text = contributed ? "own file text: café" : "own file text";
        File.WriteAllText(path, text);
        if (groupFile)
            projects.CurrentGroup.Returns(new ProjectGroupDefinition("Group") { AbsolutePath = path });
        else
            projects.LoadedProjects.Returns([new ProjectDefinition(VBProjectType.EXE, "Example")
            {
                AbsolutePath = path,
                ContributedBy = contributed ? "test.project-type" : null,
                Offers = contributed ? ProjectOffers.Nothing : ProjectOffers.Everything,
            }]);
        var reply = await tools.OpenFileAsync(Path.GetFileName(path));
        reply.Success.Should().BeTrue(reply.Error);
        reply.Document.Should().Be(Path.GetFileName(path));
        var readOnly = groupFile || contributed;
        reply.Note.Should().Contain(readOnly ? "read-only" : "editing");
        var tab = tabs.Should().ContainSingle().Which.Should().BeOfType<ProjectFileDocumentViewModel>().Which;
        tab.Document.Text.Should().Be(text);
        tab.IsReadOnlyDocument.Should().Be(readOnly);
        var again = await tools.OpenFileAsync(Path.GetFileName(path), line: 1, column: 3);
        again.Success.Should().BeTrue(again.Error);
        again.Note.Should().Contain("line 1, column 3");
        tab.CaretOffset.Should().Be(2);
        tabs.Should().ContainSingle();
    }

    [AvaloniaFact]
    public async Task Duplicate_project_filenames_need_an_owner_and_misses_list_files()
    {
        var first = Path.Combine(directory, "first", "Example.vbp");
        var second = Path.Combine(directory, "second", "Example.vbp");
        Directory.CreateDirectory(Path.GetDirectoryName(first)!);
        Directory.CreateDirectory(Path.GetDirectoryName(second)!);
        File.WriteAllText(first, "first");
        File.WriteAllText(second, "second");
        projects.LoadedProjects.Returns([
            new ProjectDefinition(VBProjectType.EXE, "First") { AbsolutePath = first },
            new ProjectDefinition(VBProjectType.EXE, "Second") { AbsolutePath = second }]);
        var ambiguous = await tools.OpenFileAsync("Example.vbp");
        ambiguous.Success.Should().BeFalse();
        ambiguous.Error.Should().Contain(first).And.Contain(second);
        tabs.Should().BeEmpty();
        var miss = await tools.OpenFileAsync("missing");
        miss.Error.Should().Contain(first).And.Contain(second);
        var chosen = await tools.OpenFileAsync("Example.vbp", project: "Second");
        chosen.Success.Should().BeTrue(chosen.Error);
        chosen.Project.Should().Be("Second");
        tabs.OfType<ProjectFileDocumentViewModel>().Single().Document.Text.Should().Be("second");
    }

    [AvaloniaFact]
    public async Task Info_lists_archive_paths_entries_and_each_ordinary_projects_own_file()
    {
        var path = Write("one.twinproj", "main.twin");
        await archives.Open(path);
        var ordinary = new ProjectDefinition(VBProjectType.EXE, "VBProject") { AbsolutePath = Path.Combine(directory, "VBProject.vbp") };
        projects.LoadedProjects.Returns([ordinary]);
        var reply = await tools.GetProjectInfoAsync(TestContext.Current.CancellationToken);
        var json = JsonSerializer.SerializeToElement(reply);
        var listed = json.GetProperty("Projects").EnumerateArray().ToArray();
        listed.Should().HaveCount(2);
        listed[0].GetProperty("ProjectFile").GetString().Should().Be(ordinary.AbsolutePath);
        listed[1].GetProperty("Path").GetString().Should().Be(path);
        listed[1].GetProperty("ProjectFile").GetString().Should().Be(path);
        listed[1].GetProperty("Entries").EnumerateArray().Select(e => e.GetString()).Should().Equal("/main.twin");
        listed[1].GetProperty("EntryUris")[0].GetProperty("Path").GetString().Should().Be("/main.twin");
        listed[1].GetProperty("EntryUris")[0].GetProperty("Uri").GetString().Should().Be(
            ArchiveEntryUri.ForEntry(path, ["main.twin"]));
        reply.Note.Should().Contain("archive").And.NotContain("No project is loaded");
    }

    [AvaloniaFact]
    public async Task A_project_with_no_chosen_home_reports_no_project_file()
    {
        // Never saved, and held only as a working copy: neither file is the project's own.
        var unsaved = new ProjectDefinition(VBProjectType.EXE, "Unsaved");
        var scratch = Path.Combine(directory, "scratch");
        var working = new ProjectDefinition(VBProjectType.EXE, "Working")
        {
            WorkingDirectory = scratch,
            AbsolutePath = Path.Combine(scratch, "Working.vbp"),
        };
        projects.LoadedProjects.Returns([unsaved, working]);
        var json = JsonSerializer.SerializeToElement(await tools.GetProjectInfoAsync(TestContext.Current.CancellationToken));
        var listed = json.GetProperty("Projects").EnumerateArray().ToArray();
        listed.Should().HaveCount(2);
        listed.Select(p => p.GetProperty("ProjectFile").ValueKind).Should().AllBeEquivalentTo(JsonValueKind.Null);
        var open = await tools.OpenFileAsync("Working.vbp");
        open.Success.Should().BeFalse();
        tabs.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task A_miss_names_at_most_twenty_archive_entries_and_counts_the_rest()
    {
        var path = WriteMany("many.twinproj", 25);
        await archives.Open(path);
        var reply = await tools.OpenFileAsync("missing");
        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain("/e20.twin").And.NotContain("/e21.twin")
            .And.Contain("5 more entries, which get_project_info lists");
    }

    [AvaloniaFact]
    public async Task A_source_entry_opens_for_editing_and_the_reply_names_its_container_and_entry()
    {
        var path = Write("one.twinproj", "main.twin");
        await archives.Open(path);
        var reply = await tools.OpenFileAsync("/main.twin");
        reply.Success.Should().BeTrue(reply.Error);
        reply.Project.Should().Be(path);
        reply.Document.Should().Be("/main.twin");
        reply.Note.Should().Contain("editable").And.Contain("language server");
        var tab = tabs.Should().ContainSingle().Which.Should().BeOfType<ArchiveDocumentViewModel>().Which;
        tab.Document.Text.Should().Be("first\nsecond");
        tab.IsReadOnlyDocument.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData(8u, "linked file", "(Linked)")]
    [InlineData(4u, "in a way HexIDE doesn't know", "(UnknownFlags)")]
    public async Task An_entry_that_holds_no_text_of_its_own_says_so_to_automation(uint flags, string note, string status)
    {
        var path = Path.Combine(directory, "links.twinproj");
        using (var output = File.Create(path))
            HexIDE.TwinBasic.TwinBasicContainerWriter.Write(new(1, new("Project", 0, 0, 0,
                [new HexIDE.TwinBasic.TwinBasicFile("main.twin", 0, flags, 0, [.. "outside.twin"u8], [])])), output);
        await archives.Open(path);
        var atLine = await tools.OpenFileAsync("/main.twin", line: 1);
        atLine.Success.Should().BeFalse();
        atLine.Error.Should().Contain(status).And.NotContain("outside.twin");
        tabs.Should().BeEmpty();
        var reply = await tools.OpenFileAsync("/main.twin");
        reply.Success.Should().BeTrue(reply.Error);
        reply.Note.Should().Contain(note).And.Contain("read-only").And.NotContain("editable").And.NotContain("language server");
        tabs.OfType<ArchiveDocumentViewModel>().Single().Document.Text.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task Duplicate_entry_paths_refuse_without_opening_and_project_selects_the_archive()
    {
        var one = Write("one.twinproj", "main.twin");
        var two = Write("two.twinproj", "main.twin");
        await archives.Open(one);
        await archives.Open(two);
        var ambiguous = await tools.OpenFileAsync("/main.twin");
        ambiguous.Success.Should().BeFalse();
        ambiguous.Error.Should().Contain(one).And.Contain(two).And.Contain("project");
        tabs.Should().BeEmpty();
        var chosen = await tools.OpenFileAsync("/main.twin", project: two);
        chosen.Success.Should().BeTrue(chosen.Error);
        chosen.Project.Should().Be(two);
        tabs.Should().ContainSingle().Which.Should().BeOfType<ArchiveDocumentViewModel>().Which.Entry.Identity.ContainerPath.Should().Be(two);
    }

    [AvaloniaFact]
    public async Task An_unknown_name_lists_archive_paths_it_can_open()
    {
        var path = Write("one.twinproj", "main.twin");
        await archives.Open(path);
        var reply = await tools.OpenFileAsync("missing");
        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain(path).And.Contain("/main.twin").And.Contain("get_project_info")
            .And.NotContain("No project loaded");
        projects.LoadedProjects.Returns([new ProjectDefinition(VBProjectType.EXE, "Ordinary")]);
        var scoped = await tools.OpenFileAsync("missing", project: path);
        scoped.Success.Should().BeFalse();
        scoped.Error.Should().Contain(path).And.Contain("/main.twin").And.NotContain("No loaded project");
        tabs.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(2, 3, true)]
    [InlineData(3, 1, false)]
    public async Task Entry_caret_is_validated_before_opening(int line, int column, bool valid)
    {
        await archives.Open(Write("one.twinproj", "main.twin"));
        var reply = await tools.OpenFileAsync("/main.twin", line: line, column: column);
        reply.Success.Should().Be(valid, reply.Error);
        if (valid)
        {
            var tab = tabs.Should().ContainSingle().Which.Should().BeOfType<ArchiveDocumentViewModel>().Which;
            tab.CaretOffset.Should().Be(8);
            reply.Note.Should().Contain("line 2, column 3");
        }
        else
        {
            reply.Error.Should().Contain("line 3");
            tabs.Should().BeEmpty();
        }
    }

    [AvaloniaFact]
    public async Task Entry_paths_escape_segment_separators_and_round_trip_through_info()
    {
        await archives.Open(Write("one.twinproj", "a/b%.twin"));
        var info = JsonSerializer.SerializeToElement(await tools.GetProjectInfoAsync(TestContext.Current.CancellationToken));
        var path = info.GetProperty("Projects")[0].GetProperty("Entries")[0].GetString()!;
        path.Should().Be("/a%2Fb%25.twin");
        var reply = await tools.OpenFileAsync(path);
        reply.Success.Should().BeTrue(reply.Error);
        tabs.Should().ContainSingle().Which.Should().BeOfType<ArchiveDocumentViewModel>().Which.Entry.Name.Should().Be("a/b%.twin");
    }

    [AvaloniaTheory]
    [InlineData("one.twinproj")]
    [InlineData("Project")]
    public async Task Archive_project_selector_accepts_the_file_or_stored_name(string selector)
    {
        await archives.Open(Write("one.twinproj", "main.twin"));
        var reply = await tools.OpenFileAsync("/main.twin", project: selector);
        reply.Success.Should().BeTrue(reply.Error);
        tabs.Should().ContainSingle();
    }

    [AvaloniaFact]
    public async Task Unsupported_preview_can_be_inspected_but_not_given_a_caret()
    {
        await archives.Open(Write("one.twinproj", "form.tbform"));
        var refused = await tools.OpenFileAsync("/form.tbform", line: 1);
        refused.Success.Should().BeFalse();
        refused.Error.Should().Contain("UnsupportedType");
        tabs.Should().BeEmpty();
        var opened = await tools.OpenFileAsync("/form.tbform");
        opened.Success.Should().BeTrue(opened.Error);
        tabs.Should().ContainSingle().Which.Should().BeOfType<ArchiveDocumentViewModel>().Which.Notice.Should().Contain("UnsupportedType");
    }

    [AvaloniaFact]
    public async Task Archive_tab_info_uses_the_same_identity_as_open_file()
    {
        await archives.Open(Write("one.twinproj", "a/b%.twin"));
        var opened = await tools.OpenFileAsync("/a%2Fb%25.twin");

        var reply = JsonSerializer.SerializeToElement(
            await tools.GetDocumentTabsAsync(TestContext.Current.CancellationToken), ReplyJson.Options);
        var tab = reply.GetProperty("tabs")[0];
        tab.GetProperty("project").GetString().Should().Be(opened.Project);
        tab.GetProperty("document").GetString().Should().Be(opened.Document);
        tab.GetProperty("type").GetString().Should().Be("archive");
        tab.GetProperty("isModified").GetBoolean().Should().BeFalse();
        tabs.OfType<ArchiveDocumentViewModel>().Single().Document.Insert(0, "edit");
        var modified = await tools.GetDocumentTabsAsync(TestContext.Current.CancellationToken);
        modified.Tabs.Single().IsModified.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Equal_entry_paths_in_two_archives_keep_distinct_tab_projects()
    {
        var one = Write("one.twinproj", "main.twin");
        var two = Write("two.twinproj", "main.twin");
        await archives.Open(one);
        await archives.Open(two);
        await tools.OpenFileAsync("/main.twin", project: one);
        await tools.OpenFileAsync("/main.twin", project: two);

        var reply = await tools.GetDocumentTabsAsync(TestContext.Current.CancellationToken);
        reply.Tabs.Select(tab => tab.Project).Should().Equal(one, two);
        reply.Tabs.Select(tab => tab.Document).Should().Equal("/main.twin", "/main.twin");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Archive_type_is_accepted_by_tab_actions(bool close)
    {
        await archives.Open(Write("one.twinproj", "main.twin"));
        await tools.OpenFileAsync("/main.twin");
        var tab = tabs.Should().ContainSingle().Which;
        dock.TryActivateAny(Arg.Any<Func<Dock.Model.Core.IDockable, bool>>())
            .Returns(call => call.Arg<Func<Dock.Model.Core.IDockable, bool>>()(tab));
        dock.TryCloseAny(Arg.Any<Func<Dock.Model.Core.IDockable, bool>>())
            .Returns(call => call.Arg<Func<Dock.Model.Core.IDockable, bool>>()(tab));

        var reply = close
            ? await tools.CloseDocumentTabAsync(title: tab.Title, type: "archive")
            : await tools.ActivateDocumentTabAsync(title: tab.Title, type: "archive");

        reply.Success.Should().BeTrue(reply.Error);
        if (close)
            dock.Received(1).TryCloseAny(Arg.Any<Func<Dock.Model.Core.IDockable, bool>>());
        else
            dock.Received(1).TryActivateAny(Arg.Any<Func<Dock.Model.Core.IDockable, bool>>());
    }

    private string Write(string file, string entry)
    {
        var path = Path.Combine(directory, file);
        using var writer = new BinaryWriter(File.Create(path), Encoding.UTF8);
        writer.Write(0xEA0BA51Cu);
        Header("Project");
        writer.Write(1u);
        Header(entry);
        var bytes = Encoding.UTF8.GetBytes("first\nsecond");
        writer.Write((uint)bytes.Length);
        writer.Write(bytes);
        writer.Write(0u);
        return path;

        void Header(string name)
        {
            writer.Write((short)1);
            var bytes = Encoding.UTF8.GetBytes(name);
            writer.Write((uint)bytes.Length);
            writer.Write(bytes);
            writer.Write(1ul);
            writer.Write(0u);
            writer.Write((byte)0);
        }
    }

    // An archive of entries e01.twin to eNN.twin, in that order, laid out as Write lays out one.
    private string WriteMany(string file, int count)
    {
        var path = Path.Combine(directory, file);
        using var writer = new BinaryWriter(File.Create(path), Encoding.UTF8);
        writer.Write(0xEA0BA51Cu);
        Header("Project");
        writer.Write((uint)count);
        for (var i = 1; i <= count; i++)
        {
            Header($"e{i:D2}.twin");
            var bytes = Encoding.UTF8.GetBytes("text");
            writer.Write((uint)bytes.Length);
            writer.Write(bytes);
            writer.Write(0u);
        }
        return path;

        void Header(string name)
        {
            writer.Write((short)1);
            var bytes = Encoding.UTF8.GetBytes(name);
            writer.Write((uint)bytes.Length);
            writer.Write(bytes);
            writer.Write(1ul);
            writer.Write(0u);
            writer.Write((byte)0);
        }
    }

    public void Dispose()
    {
        foreach (var tab in tabs) tab.Dispose();
        context.Dispose();
        Directory.Delete(directory, recursive: true);
    }
}
