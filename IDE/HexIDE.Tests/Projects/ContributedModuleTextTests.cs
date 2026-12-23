using System.Text;
using Avalonia.Headless.XUnit;
using HexIDE.Addins;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Recovery;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// The modules of a project an add-in's type opened keep their own text: VB6's format serves the VB6 files among them, and any
/// other is plain text, saved as the user sees it (#7797), with VB6's type registered or not (#7798).
/// </summary>
public sealed class ContributedModuleTextTests : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(false);
    private static readonly AddinOrigin Owner = new("acme", "Acme for HexIDE");

    public static bool HostIsCodePage1252 => Vb6TextEncoding.Ansi.CodePage == 1252;

    private readonly string _dir = Path.Join(Path.GetTempPath(), "hexide-moduletext-" + Guid.NewGuid().ToString("N"));
    private readonly List<ProjectDefinition> _loaded = [];
    private readonly IWindowManager _windows = Substitute.For<IWindowManager>();
    private readonly ContributedProjects _types = new();
    private readonly IDisposable _vb6;
    private readonly IProjectFileFormat? _fallback = ProjectFormats.TestFixturesOnlyFallback;
    private readonly ProjectService _service;

    public ContributedModuleTextTests()
    {
        // The product has no fallback, so nor has any project here.
        ProjectFormats.TestFixturesOnlyFallback = null;
        _vb6 = Vb6Types.Register(_types, new Vb6ProjectFileFormat());
        Directory.CreateDirectory(_dir);
        File.WriteAllText(ProjectFile, "");
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns(_ => _loaded);
        projects.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(call => _loaded.Add(call.Arg<ProjectDefinition>()));
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0}");
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(new List<HexIDE.Forms.ViewModels.BaseEditorWindowViewModel>());
        _service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), _windows, Substitute.For<IEventBus>(),
            projects, Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            Substitute.For<IUserSidecarService>(), new FileBaselineStore(), strings,
            new HeaderRefresher(new EventBus(), dock, new BreakpointService(), new BookmarkService()), InBoxRegistry.Create(),
            contributed: _types);
    }

    public void Dispose()
    {
        ProjectFormats.TestFixturesOnlyFallback = _fallback;
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }

    private string ProjectFile => Path.Join(_dir, "Ledger.acme");

    private string Write(string file, byte[] bytes)
    {
        var path = Path.Join(_dir, file);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private async Task<ProjectDefinition> Open(string? formFormat, params string[] paths)
    {
        _types.Register(new AddinProjectType("Acme projects")
        {
            FileNames = ["*.acme"],
            FormFormat = formFormat,
            OpenAsync = (_, _, _) => Task.FromResult(new AddinProjectContent("Ledger")
            {
                Members = [.. paths.Select(path => new AddinProjectMember(path,
                    path.EndsWith(".cls", StringComparison.Ordinal) ? AddinMemberKind.ClassModule : AddinMemberKind.StandardModule))],
            }),
        }, Owner);
        await _service.OpenProject(ProjectFile);
        return _loaded.Should().ContainSingle().Subject;
    }

    private async Task<ModuleDefinition> OpenOne(string file, byte[] bytes, string? formFormat = null) =>
        (await Open(formFormat, Write(file, bytes))).Modules.Should().ContainSingle().Subject;

    private async Task<byte[]> Saved(ModuleDefinition module)
    {
        await _service.SaveProject(module.Owner, saveAs: false);
        return File.ReadAllBytes(module.AbsolutePath!);
    }

    // ── Which format ───────────────────────────────────────────────

    private const string Class = "VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1  'True\r\nEND\r\nAttribute VB_Name = \"Account\"\r\nPublic Balance\r\n";

    private const string CommentFirst = "' Written by hand.\r\nAttribute VB_Name = \"Real\"\r\nSub Main()\r\nEnd Sub\r\n";

    // An extension alone says nothing: .cls is also Apex's, OpenEdge's and LaTeX's.
    [AvaloniaTheory]
    [InlineData("a.bas", "Attribute VB_Name = \"Real\"\r\nSub Main()\r\nEnd Sub\r\n", null, false, "Real")]
    [InlineData("a.txt", "\r\nAttribute VB_Name = \"Real\"\r\nSub Main()\r\nEnd Sub\r\n", null, false, "Real")]
    [InlineData("a.cls", Class, null, false, "Account")]
    [InlineData("a.bas", CommentFirst, null, false, "Real")]
    [InlineData("a.py", "' Attribute VB_Name = 1", null, true, "a")]
    [InlineData("a.bas", "Sub Main()\r\nEnd Sub\r\n", "vb6", false, "a")]
    [InlineData("a.CLS", "Public Balance\r\n", "vb6", false, "a")]
    [InlineData("a.py", "import os\n", "vb6", true, "a")]
    [InlineData("a.bas", "Sub Main()\r\nEnd Sub\r\n", null, true, "a")]
    [InlineData("a.cls", "public class Account { }\n", null, true, "a")]
    [InlineData("a.cls", "\\NeedsTeXFormat{LaTeX2e}\n% VERSION 1.0 CLASS\n", null, true, "a")]
    [InlineData("a.py", "VERSION = 1.0\n", null, true, "a")]
    [InlineData("a.py", "", null, true, "a")]
    public async Task A_module_is_a_VB6_file_only_where_something_says_so(string file, string text, string? formFormat, bool plain, string name)
    {
        var module = await OpenOne(file, Utf8.GetBytes(text), formFormat);

        module.IsPlainText.Should().Be(plain);
        module.Name.Should().Be(name);
        var window = DocumentContent.TextOf(DocumentIdentity.For(module), null);
        if (plain) (window.Text, window.PrefixLength).Should().Be((text, 0));
        else (window.PrefixLength > 0).Should().Be(text.Contains("Attribute VB_"), "what's read-only is the header it has");
        _service.HasUnsavedChanges(module).Should().BeFalse("opening a file changes nothing");
    }

    // One with no header gains it as it's saved, as in a .vbp, and only there.
    [AvaloniaTheory]
    [InlineData("vb6", "Attribute VB_Name = \"a\"\r\n")]
    [InlineData(null, "")]
    public async Task A_bas_with_no_header_gains_one_only_where_its_type_names_VB6s_format(string? formFormat, string header)
    {
        var module = await OpenOne("a.bas", Utf8.GetBytes("Sub Main()\r\nEnd Sub\r\n"), formFormat);

        module.UpdateCode(module.Code + "' more\r\n");

        (await Saved(module)).Should().Equal(Utf8.GetBytes(header + "Sub Main()\r\nEnd Sub\r\n' more\r\n"));
    }

    [AvaloniaTheory]
    [InlineData("import os\n\ndef run():\n    return 1\n", "# more\n")]
    [InlineData("import os\r\n\r\ndef run():\r\n    return 1\r\n", "# more\r\n")]
    [InlineData("no line end", " here")]
    public async Task A_plain_module_is_saved_as_its_text(string text, string more)
    {
        var module = await OpenOne("tool.py", Utf8.GetBytes(text));

        module.UpdateCode(module.Code + more);

        _service.HasUnsavedChanges(module).Should().BeTrue();
        (await Saved(module)).Should().Equal(Utf8.GetBytes(text + more));
        _service.HasUnsavedChanges(module).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_VB6_file_beside_a_plain_one_is_saved_as_before()
    {
        var project = await Open(null, Write("Account.cls", Utf8.GetBytes(Class)), Write("tool.py", Utf8.GetBytes("x = 1\n")));
        var account = project.Modules.Single(module => module.Name == "Account");

        account.UpdateCode(account.Code + "Public Name\r\n");

        (await Saved(account)).Should().Equal(Utf8.GetBytes(Class + "Public Name\r\n"));
        File.ReadAllText(Path.Join(_dir, "tool.py")).Should().Be("x = 1\n");

        account.UpdateCode("");
        account.IsPlainText.Should().BeFalse("only a read decides again");
        (await Saved(account)).Should().Equal(Utf8.GetBytes(Class.Replace("Public Balance\r\n", "")));
    }

    // The answer comes from the file, so an edit can't change it until the file is read again.
    [AvaloniaFact]
    public async Task An_edit_that_looks_like_a_VB6_header_is_only_text_until_the_file_is_read_again()
    {
        const string header = "Attribute VB_Name = \"x\"\r\n";
        var module = await OpenOne("tool.py", Utf8.GetBytes("import os\r\n"));

        module.UpdateCode(header + module.Code);
        var saved = await Saved(module);

        saved.Should().Equal(Utf8.GetBytes(header + "import os\r\n"));
        module.IsPlainText.Should().BeTrue();
        DocumentContent.TextOf(DocumentIdentity.For(module), null).PrefixLength.Should().Be(0, "the line can still be edited");

        (await _service.ReloadModuleFromDisk(module)).Should().BeTrue();
        module.IsPlainText.Should().BeFalse();
        module.Code.Should().Be("import os\r\n");
    }

    // ── How it's decoded ───────────────────────────────────────────

    public static TheoryData<string, byte[], string, byte[]> Encodings() => new()
    {
        { "UTF-8 with no mark", [0x23, 0xC3, 0xA9, 0x0A], "#é\n", [0x23, 0xC3, 0xA9, 0x0A, 0xC3, 0xA9] },
        { "ASCII", [0x23, 0x0A], "#\n", [0x23, 0x0A, 0xC3, 0xA9] },
        { "UTF-8 with a mark", [0xEF, 0xBB, 0xBF, 0x23, 0x0A], "#\n", [0xEF, 0xBB, 0xBF, 0x23, 0x0A, 0xC3, 0xA9] },
        { "the host's code page", [0x23, 0xE9, 0x0A], "#é\n", [0x23, 0xE9, 0x0A, 0xE9] },
    };

    [AvaloniaTheory(Skip = "the bytes are code page 1252's", SkipUnless = nameof(HostIsCodePage1252))]
    [MemberData(nameof(Encodings))]
    public async Task A_letter_typed_into_a_plain_module_is_saved_as_the_file_is_encoded(string because, byte[] bytes, string shown, byte[] expected)
    {
        var module = await OpenOne("tool.py", bytes);

        module.Code.Should().Be(shown, because);
        module.UpdateCode(module.Code + "é");

        (await Saved(module)).Should().Equal(expected, because);
    }

    // HexIDE can't write one, so it's shown and never written, rather than turned into another file. VB6 never writes a wide mark,
    // so that holds whatever else says it's a VB6 file.
    [AvaloniaTheory]
    [InlineData(1200, "tool.py", null)]
    [InlineData(1201, "tool.py", null)]
    [InlineData(12000, "tool.py", null)]
    [InlineData(1200, "a.bas", "vb6")]
    [InlineData(1201, "a.cls", "vb6")]
    [InlineData(12000, "a.bas", "vb6")]
    public async Task A_UTF16_module_is_shown_and_never_written(int codePage, string file, string? formFormat)
    {
        var encoding = Encoding.GetEncoding(codePage);
        byte[] bytes = [.. encoding.Preamble, .. encoding.GetBytes("naïve = 1\r\n")];
        var module = await OpenOne(file, bytes, formFormat);

        module.IsPlainText.Should().BeTrue();
        module.Code.Should().Be("naïve = 1\r\n");
        module.CanSaveFaithfully.Should().BeFalse();
        module.UnfaithfulSaveReason.Should().Be("Str.ContributedProject.Utf16ReadOnly " + file);
        module.UpdateCode("x = 2\r\n");

        (await Saved(module)).Should().Equal(bytes);
    }

    [AvaloniaFact]
    public async Task A_UTF16_module_can_be_edited_once_its_file_is_read_again_as_UTF8()
    {
        var module = await OpenOne("tool.py", [0xFF, 0xFE, 0x78, 0x00]);
        module.CanSaveFaithfully.Should().BeFalse();
        File.WriteAllText(module.AbsolutePath!, "x = 1\n");

        (await _service.ReloadModuleFromDisk(module)).Should().BeTrue();

        (module.CanSaveFaithfully, module.UnfaithfulSaveReason, module.Code).Should().Be((true, null, "x = 1\n"));
        module.UpdateCode("x = 2\n");
        (await Saved(module)).Should().Equal("x = 2\n"u8.ToArray());
    }

    // ── With no VB6 type (#7798) ───────────────────────────────────

    [AvaloniaTheory]
    [InlineData("a.bas", "Attribute VB_Name = \"Real\"\r\nSub Main()\r\nEnd Sub\r\n")]
    [InlineData("tool.py", "import os\n")]
    public async Task With_no_VB6_type_a_project_opens_edits_saves_and_reloads(string file, string text)
    {
        _vb6.Dispose();

        var module = await OpenOne(file, Utf8.GetBytes(text), "vb6");

        module.IsPlainText.Should().BeTrue();
        module.Code.Should().Be(text);
        module.UpdateCode(text + "more\n");
        (await Saved(module)).Should().Equal(Utf8.GetBytes(text + "more\n"));
        File.WriteAllText(module.AbsolutePath!, "changed\n");
        (await _service.ReloadModuleFromDisk(module)).Should().BeTrue();
        module.Code.Should().Be("changed\n");
        _service.ApplyRecovered(module, new UnsavedFile(file, "recovered\n")).Should().BeTrue();
        module.Code.Should().Be("recovered\n");
        await _windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
    }

    [Fact]
    public void Plain_text_is_never_asked_for_a_project_a_form_or_a_group()
    {
        var plain = PlainModuleFormat.Instance;
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        Action[] asked =
        [
            () => plain.RenderProject(project, "P.acme"), () => plain.RenderGroup("G", [project], null, null, null), () => plain.ReadGroup(""),
            () => plain.ReadProjectAsync("P", Vb6TextEncoding.Ansi, null, Substitute.For<IDeserializeErrorSink>()),
            () => plain.ReadForm(project, "", null, Substitute.For<IDeserializeErrorSink>()),
        ];
        foreach (var ask in asked) ask.Should().Throw<InvalidOperationException>().WithMessage("*Plain text*");
    }

    // ── Adding a module ────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("tool.py", "x = 1\n", null, false)]
    [InlineData("tool.py", "x = 1\n", "vb6", true)]
    [InlineData("a.bas", "Attribute VB_Name = \"A\"\r\n", null, true)]
    public async Task A_new_module_is_made_only_where_something_says_what_one_looks_like(string file, string text, string? formFormat, bool made)
    {
        var project = (await OpenOne(file, Utf8.GetBytes(text), formFormat)).Owner;
        project.Offers = project.Offers with { ChangesMembership = true };

        var add = () => _service.AddNewModule(project, "Module1", ModuleKind.StandardModule, interactive: false);

        if (made) (await add()).IsPlainText.Should().BeFalse();
        else
        {
            (await add.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Be("Str.ContributedProject.NoNewModule Ledger");
            project.Modules.Should().ContainSingle();
        }
    }

    // Its format was settled as it opened, and a type registered since doesn't change it.
    [AvaloniaFact]
    public async Task An_empty_project_opened_with_no_VB6_type_makes_no_module_once_there_is_one()
    {
        _vb6.Dispose();
        var project = await Open("vb6");
        project.Offers = project.Offers with { ChangesMembership = true };
        using var late = Vb6Types.Register(_types, new Vb6ProjectFileFormat());

        var add = () => _service.AddNewModule(project, "Module1", ModuleKind.StandardModule, interactive: false);

        await add.Should().ThrowAsync<InvalidOperationException>();
        project.Modules.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task An_existing_file_is_added_as_the_kind_it_is()
    {
        var project = (await OpenOne("tool.py", Utf8.GetBytes("x = 1\n"))).Owner;
        project.Offers = project.Offers with { ChangesMembership = true };

        var added = (await _service.AddExistingModule(project, Write("more.py", Utf8.GetBytes("# é\n")), ModuleKind.StandardModule)).Document!;

        added.IsPlainText.Should().BeTrue();
        (added.Name, added.Code).Should().Be(("more", "# é\n"));
    }
}
