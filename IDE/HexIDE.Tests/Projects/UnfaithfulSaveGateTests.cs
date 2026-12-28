using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Guards the refuse-to-save gate for forms HexIDE cannot reproduce (issues #21, #22).
///
/// HexIDE flattens nested Begin blocks, so a container's children are re-parented to the form. Writing
/// that would move the defect to outcome 3 (works here, fails in VB6), the worst kind because it is
/// silent.
///
/// Menu hierarchies used to be gated for the same reason and no longer are — they survive a round-trip
/// as of #83, so the fixtures here use container nesting, which is still flattened (#84).
///
/// Refusing moves it to outcome 0 instead: the operation fails, the file is untouched, and the developer
/// finds out immediately. See docs/serialization-outcomes.md.
/// </summary>
public class UnfaithfulSaveGateTests : IDisposable
{
    // #4459: a Module= declaration must not let the module writer reorder designer text.
    [Theory]
    [InlineData("VB.Form", false)]
    [InlineData("VB.UserControl", false)]
    [InlineData("VB.Form", true)]
    public async Task Designer_text_listed_as_a_vbp_module_is_never_written(string root, bool ocx)
    {
        var text = "VERSION 5.00\r\n" + (ocx ? "Object = \"X\"; \"X.OCX\"\r\n" : "")
            + $"Begin {root} Form1\r\n   Caption = \"Form1\"\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\nOption Explicit\r\n";
        var path = Path.Join(dir, "Form1.frm");
        File.WriteAllText(path, text);
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nModule=Listed; Form1.frm\r\nName=\"Test\"\r\n");
        var svc = MakeService();
        await svc.OpenProject(vbp);
        loaded.Single().Modules.Single().Name.Should().Be("Form1");
        var before = File.ReadAllBytes(path);

        await svc.SaveAllProjects(saveAs: false);

        File.ReadAllBytes(path).Should().Equal(before);
        var module = loaded.Single().Modules.Single();
        module.OriginalHeader.Should().BeEmpty();
        module.Code.Should().Be(text);
        warningsShown.Should().Be(0);
        (await svc.SaveModule(module, saveAs: true)).Should().BeFalse();
        warningsShown.Should().Be(1);
        await lastWindowManager!.DidNotReceive().SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
    }

    private readonly string dir = Path.Join(Path.GetTempPath(), "hexide-gate-" + Guid.NewGuid().ToString("N"));

    public UnfaithfulSaveGateTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    private readonly List<ProjectDefinition> loaded = new();
    private int warningsShown;
    private readonly List<string> requestedKeys = new();
    private IWindowManager? lastWindowManager;

    private ProjectService MakeService()
    {
        var projectManager = Substitute.For<IProjectManager>();
        projectManager.LoadedProjects.Returns(_ => loaded);
        projectManager.When(m => m.AddProject(Arg.Any<ProjectDefinition>()))
                      .Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));

        var windowManager = Substitute.For<IWindowManager>();
        lastWindowManager = windowManager;
        windowManager.ShowDialog(Arg.Any<IDialog>()).Returns(ci =>
        {
            if (ci.Arg<IDialog>() is SaveChangesViewModel vm) vm.Yes();
            return Task.FromResult(true);
        });
        windowManager.MessageBox(Arg.Any<string>(), Arg.Any<string>(),
                                 Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>())
                     .Returns(_ => { warningsShown++; return Task.FromResult(MessageBoxResult.Ok); });

        var localization = Substitute.For<HexIDE.Localization.ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(ci => { requestedKeys.Add(ci.Arg<string>()); return "{0}"; });

        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);

        return new ProjectService(            () => throw new InvalidOperationException("new-project dialog must not be reached"),
            windowManager,
            Substitute.For<IEventBus>(),
            projectManager,
            Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(),
            sidecar,
            new FileBaselineStore(),
            localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
    }

    private const string FlatForm =
        "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n" +
        "   Begin VB.TextBox Text1 \r\n      Left            =   120\r\n   End\r\n" +
        "End\r\nAttribute VB_Name = \"Form1\"\r\n";

    /// <summary>
    /// A control inside a container — still flattened on save, so still gated.
    ///
    /// This fixture used to be a nested menu, which is no longer gated: menu hierarchies survive a
    /// round-trip as of #83, so a menu form would exercise nothing here. Container nesting is #84.
    /// </summary>
    /// <summary>
    /// A form the gate still refuses. It used to be a CommandButton inside a Frame, which was the canonical
    /// unreproducible shape; containers now round-trip, so the fixture moved to what remains — a control
    /// nested under a class that is not a container.
    ///
    /// The format permits writing this and VB6 loads it without complaint, so it is corrupt input rather than
    /// an exotic container: HexIDE has nowhere to host the button, records no containment link for it, and a
    /// save would re-parent it onto the form still carrying its container-relative coordinates.
    /// </summary>
    private const string NestedContainerForm =
        "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n" +
        "   Begin VB.ListBox List1 \r\n" +
        "      Begin VB.CommandButton Command1 \r\n         Caption         =   \"Command1\"\r\n" +
        "      End\r\n   End\r\n" +
        "End\r\nAttribute VB_Name = \"Form1\"\r\n";

    private string Stage(string formText)
    {
        File.WriteAllText(Path.Join(dir, "Form1.frm"), formText);
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nForm=Form1.frm\r\nName=\"Test\"\r\n");
        return vbp;
    }

    [Fact]
    public async Task A_nested_form_is_left_untouched_by_a_save()
    {
        var svc = MakeService();
        await svc.OpenProject(Stage(NestedContainerForm));
        var formPath = Path.Join(dir, "Form1.frm");
        var before = await File.ReadAllTextAsync(formPath, TestContext.Current.CancellationToken);

        await svc.SaveProject(loaded.Single(), saveAs: false);

        (await File.ReadAllTextAsync(formPath, TestContext.Current.CancellationToken)).Should().Be(before,
            "a form HexIDE cannot reproduce must not be rewritten");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_project_save_reports_an_unfaithful_form_only_if_edited(bool edited)
    {
        // Silence would be the worst outcome: the file is protected but the user believes it was written.
        var svc = MakeService();
        await svc.OpenProject(Stage(NestedContainerForm));
        var project = loaded.Single();
        var form = project.Forms.Single();
        form.CanSaveFaithfully.Should().BeFalse();
        if (edited)
            form.UpdateCode(form.Code + "' edited\r\n");

        await svc.SaveProject(project, saveAs: false);

        warningsShown.Should().Be(edited ? 1 : 0);
        svc.HasUnsavedChanges(form).Should().Be(edited);
    }

    [Fact]
    public async Task A_flat_form_still_saves_normally()
    {
        // The gate must be narrow. A form with no nesting past root->child is reproducible and unaffected.
        var svc = MakeService();
        await svc.OpenProject(Stage(FlatForm));
        var form = loaded.Single().Forms.Single();

        form.CanSaveFaithfully.Should().BeTrue();
        await svc.SaveProject(loaded.Single(), saveAs: false);

        warningsShown.Should().Be(0);
        (await File.ReadAllTextAsync(Path.Join(dir, "Form1.frm"), TestContext.Current.CancellationToken)).Should().Contain("Begin VB.TextBox Text1");
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task A_form_holding_a_slider_saves_code_edits(string lineEnding)
    {
        var svc = MakeService();
        var text = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n"
            + "   Begin MSComctlLib.Slider Slider1 \r\n"
            + "      Height          =   675\r\n      Width           =   4500\r\n"
            + "      _ExtentX        =   7938\r\n      _ExtentY        =   1191\r\n"
            + "      _Version        =   393216\r\n      Value           =   6\r\n"
            + "   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";
        text = text.ReplaceLineEndings(lineEnding);
        await svc.OpenProject(Stage(text));
        requestedKeys.Clear(); // Opening looks texts up as well, with no box.
        var form = loaded.Single().Forms.Single();
        form.UpdateCode(form.Code + "' edited code\r\n");

        await svc.SaveProject(loaded.Single(), saveAs: false);

        // Only the notice that LF became CRLF (#8336), which comes once the files are written.
        requestedKeys.Should().Equal(lineEnding == "\n" ? ["Str.Dialog.LineEndsChanged"] : Array.Empty<string>());
        warningsShown.Should().Be(requestedKeys.Count);
        (await File.ReadAllTextAsync(Path.Join(dir, "Form1.frm"),
            TestContext.Current.CancellationToken)).Should().Contain("' edited code");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_slider_corpus_saves_byte_for_byte_with_only_the_code_edit(bool editCode)
    {
        var original = File.ReadAllBytes(Path.Join(RepoTree.Root(), "corpus", "inbox-controls", "saved", "slider", "Form1.frm"));
        var text = System.Text.Encoding.Latin1.GetString(original);
        var svc = MakeService();
        await svc.OpenProject(Stage(text));
        var form = loaded.Single().Forms.Single();
        var events = Substitute.For<IEventBus>();
        events.Subscribe<HexIDE.Events.CreateOrNavigateToSubEvent>(Arg.Any<Action<HexIDE.Events.CreateOrNavigateToSubEvent>>())
            .Returns(Substitute.For<IDisposable>());
        using (var editor = new CodeEditorViewModel(
            Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(), svc,
            events, Substitute.For<HexIDE.Lsp.ILspClient>(), Substitute.For<ISettingsService>(), Substitute.For<IStatusBarService>(),
            Substitute.For<HexIDE.Bookmarks.IBookmarkService>(), Substitute.For<HexIDE.Debugging.IBreakpointService>(),
            Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(), Substitute.For<HexIDE.Debugging.IRunScope>(),
            Substitute.For<HexIDE.Localization.ILocalizationService>()).Initialize(form))
        {
            editor.IsReadOnly.Should().BeFalse("the corpus must open without the read-only banner");
            editor.ReadOnlyReason.Should().BeNull();
        }
        // Close the untouched buffer before editing the model; otherwise disposal restores its old code
        // and #3071 retains that unsaved buffer as a project-owned language-server session.
        const string edit = "' edited code\r\n";
        if (editCode) form.UpdateCode(form.Code + edit);

        (await svc.SaveForm(form, saveAs: false)).Should().BeTrue();

        warningsShown.Should().Be(0);
        File.ReadAllBytes(Path.Join(dir, "Form1.frm")).Should().Equal(editCode
            ? original.Concat(System.Text.Encoding.Latin1.GetBytes(edit)).ToArray()
            : original);
    }

    [Fact]
    public async Task The_reason_names_what_is_wrong()
    {
        var svc = MakeService();
        await svc.OpenProject(Stage(NestedContainerForm));

        // The wording moved with the gate: "flatten onto the form" described what a save did to a container's
        // children, which no longer happens. What is left is re-parenting a control out of a class that cannot
        // host it.
        loaded.Single().Forms.Single().UnfaithfulSaveReason
            .Should().Contain("nests").And.Contain("not a container").And.Contain("re-parent");
    }

    [Fact]
    public async Task The_message_is_localized_and_agrees_in_number()
    {
        // The first version injected an English reason string into an English frame:
        // "These forms were not saved, because it contains…" — plural frame, singular reason, and the
        // reason itself was a hardcoded literal that appeared untranslated in every language.
        var svc = MakeService();
        await svc.OpenProject(Stage(NestedContainerForm));
        var form = loaded.Single().Forms.Single();
        form.UpdateCode(form.Code + "' edited\r\n");

        await svc.SaveProject(loaded.Single(), saveAs: false);

        requestedKeys.Should().Contain("Str.Dialog.UnfaithfulSave.Body.One",
            "one refused form must use the singular message");
        requestedKeys.Should().NotContain("Str.Dialog.UnfaithfulSave.Body.Many");
    }

    [Fact]
    public async Task Two_refused_forms_use_the_plural_message()
    {
        File.WriteAllText(Path.Join(dir, "Form1.frm"), NestedContainerForm);
        File.WriteAllText(Path.Join(dir, "Form2.frm"), NestedContainerForm.Replace("Form1", "Form2"));
        File.WriteAllText(Path.Join(dir, "Test.vbp"),
            "Type=Exe\r\nForm=Form1.frm\r\nForm=Form2.frm\r\nName=\"Test\"\r\n");

        var svc = MakeService();
        await svc.OpenProject(Path.Join(dir, "Test.vbp"));
        foreach (var form in loaded.Single().Forms)
            form.UpdateCode(form.Code + "' edited\r\n");
        await svc.SaveProject(loaded.Single(), saveAs: false);

        requestedKeys.Should().Contain("Str.Dialog.UnfaithfulSave.Body.Many");
        requestedKeys.Should().NotContain("Str.Dialog.UnfaithfulSave.Body.One");
    }

    [Fact]
    public async Task One_message_covers_a_whole_batch()
    {
        // Two unfaithful forms must not produce two dialogs.
        File.WriteAllText(Path.Join(dir, "Form1.frm"), NestedContainerForm);
        File.WriteAllText(Path.Join(dir, "Form2.frm"), NestedContainerForm.Replace("Form1", "Form2"));
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nForm=Form1.frm\r\nForm=Form2.frm\r\nName=\"Test\"\r\n");

        var svc = MakeService();
        await svc.OpenProject(vbp);
        foreach (var form in loaded.Single().Forms)
            form.UpdateCode(form.Code + "' edited\r\n");
        await svc.SaveProject(loaded.Single(), saveAs: false);

        warningsShown.Should().Be(1);
    }

    // ── Save As is gated too (#143) ──────────────────────────────────────────────────────────────────
    //
    // These are the cases that were missing. The suite drove `saveAs: false` exclusively, so the bypass
    // — `!form.CanSaveFaithfully && !saveAs` — was invisible to it.
    //
    // The bypass was not merely a hole in the gate. A copy written at a new path loses its blobs, because
    // WriteCompanionBinary can only protect a companion that already exists; and it then REOPENS AS
    // FAITHFUL, because the citations that flagged it are exactly what went missing. A recoverable
    // refusal turned into a file that looks clean and is not.

    [Fact]
    public async Task Save_as_refuses_a_form_it_cannot_reproduce()
    {
        var svc = MakeService();
        await svc.OpenProject(Stage(NestedContainerForm));
        var form = loaded.Single().Forms.Single();
        var target = Path.Join(dir, "Copy.frm");

        await svc.SaveForm(form, saveAs: true);

        File.Exists(target).Should().BeFalse("a copy HexIDE cannot reproduce must not be written either");
        Directory.GetFiles(dir, "*.frm").Should().ContainSingle(
            "Save As must not have produced a second, degraded form");
    }

    [Fact]
    public async Task Save_as_leaves_the_original_untouched()
    {
        var svc = MakeService();
        await svc.OpenProject(Stage(NestedContainerForm));
        var formPath = Path.Join(dir, "Form1.frm");
        var before = await File.ReadAllTextAsync(formPath, TestContext.Current.CancellationToken);

        await svc.SaveForm(loaded.Single().Forms.Single(), saveAs: true);

        (await File.ReadAllTextAsync(formPath, TestContext.Current.CancellationToken)).Should().Be(before);
    }

    [Fact]
    public async Task Save_as_tells_the_developer_at_the_moment_it_refuses()
    {
        // The lone-save path used not to report at all: the refusal sat in the pending list and surfaced
        // during the NEXT unrelated Save Project, naming a file that was not in that batch.
        var svc = MakeService();
        await svc.OpenProject(Stage(NestedContainerForm));

        await svc.SaveForm(loaded.Single().Forms.Single(), saveAs: true);

        warningsShown.Should().Be(1, "a refusal must be reported when it happens, not banked for a later batch");
    }

    [Fact]
    public async Task Save_as_on_a_form_refuses_before_asking_for_a_destination()
    {
        // The form half of the UserControl test below. The tests above hold whether or not the picker opens,
        // because the gate refuses after it as well.
        var svc = MakeService();
        await svc.OpenProject(Stage(NestedContainerForm));

        var written = await svc.SaveForm(loaded.Single().Forms.Single(), saveAs: true);

        written.Should().BeFalse();
        await lastWindowManager!.DidNotReceive().SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
    }

    [Fact]
    public async Task A_lone_refusal_is_not_replayed_into_the_next_save()
    {
        // The consequence of banking it: a second, unrelated save reported a file it had not been asked
        // to write. Draining at the point of refusal is what stops that.
        var svc = MakeService();
        await svc.OpenProject(Stage(NestedContainerForm));
        var project = loaded.Single();

        await svc.SaveForm(project.Forms.Single(), saveAs: false);
        warningsShown.Should().Be(1);

        await svc.SaveProject(project, saveAs: false);

        warningsShown.Should().Be(1, "the project save left the unchanged form on disk");
    }

    [Fact]
    public async Task A_faithful_form_still_saves_as_normally()
    {
        // The gate must not have swallowed the ordinary path: a reproducible form still writes.
        var svc = MakeService();
        await svc.OpenProject(Stage(FlatForm));
        var form = loaded.Single().Forms.Single();

        await svc.SaveForm(form, saveAs: false);

        warningsShown.Should().Be(0, "nothing was refused");
        File.Exists(Path.Join(dir, "Form1.frm")).Should().BeTrue();
    }

    // ── #147: the gate applies to a UserControl, and refuses ABOVE its picker ────────────────
    //
    // A .ctl has a designer half and a companion beside it, so everything above applies to it — and until
    // now none of it was tested here. The repo carries no .ctl or .ctx fixture anywhere, so this path had
    // never been exercised at all.

    private const string NestedContainerUserControl =
        "VERSION 5.00\r\nBegin VB.UserControl UserControl1 \r\n   ClientHeight    =   3000\r\n" +
        "   Begin VB.ListBox List1 \r\n" +
        "      Begin VB.CommandButton Command1 \r\n         Caption         =   \"Command1\"\r\n" +
        "      End\r\n   End\r\n" +
        "End\r\nAttribute VB_Name = \"UserControl1\"\r\n";

    private const string FlatUserControl =
        "VERSION 5.00\r\nBegin VB.UserControl UserControl1 \r\n   ClientHeight    =   3000\r\n" +
        "   Begin VB.TextBox Text1 \r\n      Left            =   120\r\n   End\r\n" +
        "End\r\nAttribute VB_Name = \"UserControl1\"\r\n";

    private string StageUserControl(string ctlText)
    {
        File.WriteAllText(Path.Join(dir, "UserControl1.ctl"), ctlText);
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nUserControl=UserControl1.ctl\r\nName=\"Test\"\r\n");
        return vbp;
    }

    [Fact]
    public async Task A_UserControl_the_gate_refuses_is_left_untouched_by_a_save()
    {
        var svc = MakeService();
        await svc.OpenProject(StageUserControl(NestedContainerUserControl));
        var ctlPath = Path.Join(dir, "UserControl1.ctl");
        var before = await File.ReadAllTextAsync(ctlPath, TestContext.Current.CancellationToken);

        await svc.SaveProject(loaded.Single(), saveAs: false);

        (await File.ReadAllTextAsync(ctlPath, TestContext.Current.CancellationToken)).Should().Be(before,
            "a .ctl HexIDE cannot reproduce is left alone, exactly as a .frm is");
    }

    [Fact]
    public async Task Save_as_on_a_UserControl_refuses_before_asking_for_a_destination()
    {
        // The refusal used to sit BELOW the picker, so the developer was asked where to put a file that
        // was never going to be written. The merged requirement rules that out in terms — "no destination
        // is asked for" — and it was honoured for forms and not for modules.
        var svc = MakeService();
        await svc.OpenProject(StageUserControl(NestedContainerUserControl));

        var written = await svc.SaveModule(loaded.Single().Modules.Single(), saveAs: true);

        written.Should().BeFalse();
        await lastWindowManager!.DidNotReceive().SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
    }

    [Fact]
    public async Task SaveModule_reports_a_refusal_to_its_caller()
    {
        // Not cosmetic: the MCP write tools answered MutateResult(true, null) after any save that did not
        // throw, so a refused write was reported to an agent as success. An agent has no dialog to read
        // and will build on the answer.
        var svc = MakeService();
        await svc.OpenProject(StageUserControl(NestedContainerUserControl));

        var written = await svc.SaveModule(loaded.Single().Modules.Single(), saveAs: false);

        written.Should().BeFalse("the file was not written, and the caller has no other way to tell");
    }

    [Fact]
    public async Task A_lone_UserControl_refusal_is_reported_when_it_happens()
    {
        var svc = MakeService();
        await svc.OpenProject(StageUserControl(NestedContainerUserControl));

        await svc.SaveModule(loaded.Single().Modules.Single(), saveAs: false);

        warningsShown.Should().Be(1,
            "a lone module refusal is reported at the moment it happens, like a lone form refusal — "
          + "otherwise it survives to surface during the next unrelated save");
    }

    [Fact]
    public async Task A_faithful_UserControl_still_saves()
    {
        // The over-reach guard: hoisting the gate above the picker must not refuse an ordinary .ctl.
        var svc = MakeService();
        await svc.OpenProject(StageUserControl(FlatUserControl));

        var written = await svc.SaveModule(loaded.Single().Modules.Single(), saveAs: false);

        written.Should().BeTrue();
        warningsShown.Should().Be(0, "nothing was refused");
        File.Exists(Path.Join(dir, "UserControl1.ctl")).Should().BeTrue();
    }

    // ── A document that changes on disk while a picker is open ──────────────────────────────
    //
    // A picker is an await, and the file watcher reloads a document changed outside the IDE while one is
    // open. Whether a document could be written used to be decided only before an operation's later
    // pickers, so it could pass the gate, become one HexIDE cannot reproduce, and be written all the same.

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_UserControl_that_becomes_unfaithful_while_the_project_picker_is_open_is_not_written(bool edited)
    {
        var svc = MakeService();
        await svc.OpenProject(StageUserControl(FlatUserControl));
        var project = loaded.Single();
        var control = project.Modules.Single();
        var ctlPath = Path.Join(dir, "UserControl1.ctl");
        lastWindowManager!.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(async _ =>
        {
            File.WriteAllText(ctlPath, NestedContainerUserControl);
            await svc.ReloadModuleFromDisk(control);
            if (edited)
                control.UpdateCode(control.Code + "' edited\r\n");
            return (string?)Path.Join(dir, "Copy.vbp");
        });

        await svc.SaveProject(project, saveAs: true);

        control.FormPart!.CanSaveFaithfully.Should().BeFalse("the premise: the reload adopted what is now on disk");
        (await File.ReadAllTextAsync(ctlPath, TestContext.Current.CancellationToken)).Should().Be(
            NestedContainerUserControl, "a .ctl HexIDE cannot reproduce is not rewritten");
        warningsShown.Should().Be(edited ? 1 : 0);
    }

    [Fact]
    public async Task A_form_that_becomes_unfaithful_while_its_picker_is_open_is_reported_as_not_written()
    {
        var svc = MakeService();
        await svc.OpenProject(Stage(FlatForm));
        var form = loaded.Single().Forms.Single();
        var copy = Path.Join(dir, "Copy.frm");
        lastWindowManager!.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(async _ =>
        {
            File.WriteAllText(Path.Join(dir, "Form1.frm"), NestedContainerForm);
            await svc.ReloadFormFromDisk(form);
            return (string?)copy;
        });

        var written = await svc.SaveForm(form, saveAs: true);

        form.CanSaveFaithfully.Should().BeFalse("the premise: the reload adopted what is now on disk");
        written.Should().BeFalse("nothing was written, and an automation caller has no other way to tell");
        File.Exists(copy).Should().BeFalse();
        warningsShown.Should().Be(1);
    }

    [Fact]
    public async Task Make_names_every_member_it_cannot_reproduce_before_asking_where_to_put_the_program()
    {
        File.WriteAllText(Path.Join(dir, "Form1.frm"), NestedContainerForm);
        File.WriteAllText(Path.Join(dir, "UserControl1.ctl"), NestedContainerUserControl);
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nForm=Form1.frm\r\nUserControl=UserControl1.ctl\r\nName=\"Test\"\r\n");
        var svc = MakeService().WithMaker(dir);
        await svc.OpenProject(vbp);

        var make = async () => await svc.MakeProject(loaded.Single());

        (await make.Should().ThrowAsync<OperationCanceledException>()).Which.Should().NotBeOfType<SourceEncodingRefusal>();
        await lastWindowManager!.DidNotReceive().SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
        warningsShown.Should().Be(1);
        requestedKeys.Should().Contain("Str.Dialog.UnfaithfulSave.Body.Many", "both are named in the one warning");
    }

    // ── #149: a project written elsewhere takes its modules with it ─────────────────────────
    //
    // Forms and the .vbp were written; modules were not. And because every item is recorded in the .vbp by
    // AbsolutePath, leaving a module on its original path made ProjectSerializer emit it relative to the
    // NEW directory — so the project file both named files that were not beside it and published a path
    // back to the developer's own source tree.

    private string StageProjectWithModule()
    {
        File.WriteAllText(Path.Join(dir, "Form1.frm"), FlatForm);
        File.WriteAllText(Path.Join(dir, "Module1.bas"),
            "Attribute VB_Name = \"Module1\"\r\nOption Explicit\r\n\r\nPublic Sub Go()\r\nEnd Sub\r\n");
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp,
            "Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nName=\"Test\"\r\n");
        return vbp;
    }

    [Fact]
    public async Task Saving_a_project_to_a_directory_writes_its_modules()
    {
        var svc = MakeService();
        await svc.OpenProject(StageProjectWithModule());
        var target = Path.Join(dir, "out");

        await svc.SaveProjectToDirectory(loaded.Single(), target);

        File.Exists(Path.Join(target, "Form1.frm")).Should().BeTrue();
        File.Exists(Path.Join(target, "Module1.bas")).Should()
            .BeTrue("a project written elsewhere is not a project without its modules");
    }

    [Fact]
    public async Task The_written_vbp_names_a_module_beside_it_not_where_it_came_from()
    {
        // The leak. With the module left on its original path, the emitted line was
        // `Module=Module1; ..\..\..\<the developer's source tree>\Module1.bas`.
        var svc = MakeService();
        await svc.OpenProject(StageProjectWithModule());
        var target = Path.Join(dir, "out");

        await svc.SaveProjectToDirectory(loaded.Single(), target);

        var vbp = await File.ReadAllTextAsync(Path.Join(target, "Test.vbp"), TestContext.Current.CancellationToken);
        vbp.Should().Contain("Module1.bas");
        vbp.Should().NotContain("..",
            "every item must be named relative to the project file beside it — a path that climbs out of "
          + "the directory names a file that is not in it and discloses where the original lives");
    }

    [Fact]
    public async Task A_refused_UserControl_stops_a_directory_save()
    {
        // The gate reaches this path too: a module HexIDE cannot reproduce must not be written to a new
        // location any more than to its own, and the .vbp must not be written naming it.
        File.WriteAllText(Path.Join(dir, "UserControl1.ctl"), NestedContainerUserControl);
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nUserControl=UserControl1.ctl\r\nName=\"Test\"\r\n");

        var svc = MakeService();
        await svc.OpenProject(vbp);
        var target = Path.Join(dir, "out");

        var act = async () => await svc.SaveProjectToDirectory(loaded.Single(), target);

        await act.Should().ThrowAsync<InvalidOperationException>();
        File.Exists(Path.Join(target, "Test.vbp")).Should()
            .BeFalse("no project file may name a control that was refused");
    }
    [Fact]
    public async Task A_refused_directory_save_writes_nothing_at_all()
    {
        // Refused before the first file rather than after the forms: a directory holding some of a project
        // and no project file is not one anybody asked for.
        File.WriteAllText(Path.Join(dir, "Form2.frm"), FlatForm.Replace("Form1", "Form2"));
        File.WriteAllText(Path.Join(dir, "UserControl1.ctl"), NestedContainerUserControl);
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nForm=Form2.frm\r\nUserControl=UserControl1.ctl\r\nName=\"Test\"\r\n");

        var svc = MakeService();
        await svc.OpenProject(vbp);
        var target = Path.Join(dir, "out");

        var act = async () => await svc.SaveProjectToDirectory(loaded.Single(), target);

        await act.Should().ThrowAsync<InvalidOperationException>();
        Directory.Exists(target).Should().BeFalse("nothing is written, so no directory is made for it");
    }

    [Fact]
    public async Task An_automation_save_HexIDE_refuses_shows_no_dialog_and_is_not_reported_by_the_next_save()
    {
        // A dialog would hold an automation caller's reply until a person closed it. The refusal is in the
        // result instead, and it is not left banked for the next save to report under another name.
        File.WriteAllText(Path.Join(dir, "Form1.frm"), NestedContainerForm);
        File.WriteAllText(Path.Join(dir, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nPublic Sub One()\r\nEnd Sub\r\n");
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nName=\"Test\"\r\n");
        var svc = MakeService();
        await svc.OpenProject(vbp);
        var project = loaded.Single();

        (await svc.SaveForm(project.Forms.Single(), false, interactive: false)).Should().BeFalse();
        warningsShown.Should().Be(0);

        (await svc.SaveModule(project.Modules.Single(), false)).Should().BeTrue();
        warningsShown.Should().Be(0, "Form1 was not part of this save");
    }
}
