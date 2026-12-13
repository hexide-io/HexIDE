using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Guards the real <see cref="ProjectService"/> load → save cycle for UserControls and PropertyPages.
///
/// The serializer was never at fault here and is pinned by its own unit tests, which hand it code-only
/// input. The defect (issue #12) lived entirely in the wiring: the loader stored the *whole* .ctl file in
/// <c>ModuleDefinition.Code</c>, and <see cref="FormSerializer"/> regenerates the Begin..End header before
/// appending Code verbatim — so a plain Ctrl+S emitted the header twice and grew the file on every save.
/// Nothing exercised the two ends together, which is why it survived. These tests do exactly that.
/// </summary>
public class UserControlSaveRoundTripTests : IDisposable
{
    private readonly string dir = Path.Join(Path.GetTempPath(), "hexide-uc-" + Guid.NewGuid().ToString("N"));

    public UserControlSaveRoundTripTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    private IFileBaselineStore baselineStore = null!;

    private ProjectService MakeService(out Func<ProjectDefinition> loadedProject, IHeaderRefresher? headerRefresher = null)
    {
        var projectManager = Substitute.For<IProjectManager>();
        projectManager.LoadedProjects.Returns(Array.Empty<ProjectDefinition>());

        ProjectDefinition? captured = null;
        projectManager.When(m => m.AddProject(Arg.Any<ProjectDefinition>()))
                      .Do(ci => captured = ci.Arg<ProjectDefinition>());

        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);

        baselineStore = new FileBaselineStore();

        loadedProject = () => captured ?? throw new InvalidOperationException("project was never loaded");

        return new ProjectService(            () => throw new InvalidOperationException("new-project dialog must not be reached"),
            Substitute.For<IWindowManager>(),
            Substitute.For<IEventBus>(),
            projectManager,
            Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(),
            sidecar,
            baselineStore,
            Substitute.For<HexIDE.Localization.ILocalizationService>(),
            headerRefresher ?? Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
    }

    /// <summary>Writes a canonical .ctl (via the serializer, so the on-disk format is real VB6) plus a .vbp.</summary>
    private string WriteProject(string code, byte[][]? companionBlobs = null)
    {
        var scratch = new ProjectDefinition(VBProjectType.EXE, "Test");
        var formPart = new FormDefinition(scratch, FormComponentClass.Instance, "UserControl1");
        formPart.UpdateRootTypeName("VB.UserControl");

        var (ctl, _) = new FormSerializer().Serialize(formPart, code, "UserControl1.ctl");
        File.WriteAllText(Path.Join(dir, "UserControl1.ctl"), ctl);

        if (companionBlobs is not null)
        {
            var (ctx, _) = FrxSerializer.Write(companionBlobs);
            File.WriteAllBytes(Path.Join(dir, "UserControl1.ctx"), ctx);
        }

        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nUserControl=UserControl1.ctl\r\nName=\"Test\"\r\n");
        return vbp;
    }

    private const string LabelLine = "      Label           =   \"hello\"\r\n";
    private const string LevelLine = "      Level           =   7\r\n";
    private const string ExtentYLine = "      _ExtentY        =   1058\r\n";

    // VB6 SP6's two saves: docs/vb6-fidelity-oracle/a-usercontrols-own-propertybag.md (#5844, oracle PR #5848).
    private static string Form5(string ownProperties) =>
        "VERSION 5.00\r\nBegin VB.Form Form5 \r\n"
        + "   Caption         =   \"Form5\"\r\n   ClientHeight    =   1500\r\n   ClientWidth     =   3000\r\n"
        + "   ScaleHeight     =   1500\r\n   ScaleWidth      =   3000\r\n"
        + "   Begin MvceUc.UserControl1 Widget1 \r\n"
        + "      Height          =   600\r\n      Left            =   120\r\n      TabIndex        =   0\r\n"
        + "      Top             =   120\r\n      Width           =   1500\r\n      _ExtentX        =   2646\r\n"
        + ExtentYLine + ownProperties + "   End\r\nEnd\r\nAttribute VB_Name = \"Form5\"\r\n";

    private string WriteHostedUserControlProject(string form, bool levelFirst = false)
    {
        const string writeLabel = "    PropBag.WriteProperty \"Label\", mLabel, \"\"\r\n";
        const string writeLevel = "    PropBag.WriteProperty \"Level\", mLevel, 0\r\n";
        var ctl = """
            VERSION 5.00
            Begin VB.UserControl UserControl1
            End
            Attribute VB_Name = "UserControl1"

            Private mLabel As String
            Private mLevel As Long

            Public Property Get Label() As String
                Label = mLabel
            End Property

            Public Property Let Label(ByVal value As String)
                mLabel = value
                PropertyChanged "Label"
            End Property

            Public Property Get Level() As Long
                Level = mLevel
            End Property

            Public Property Let Level(ByVal value As Long)
                mLevel = value
                PropertyChanged "Level"
            End Property

            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                mLabel = PropBag.ReadProperty("Label", "")
                mLevel = PropBag.ReadProperty("Level", 0)
            End Sub

            Private Sub UserControl_WriteProperties(PropBag As PropertyBag)
            """.ReplaceLineEndings("\r\n") + "\r\n"
            + (levelFirst ? writeLevel + writeLabel : writeLabel + writeLevel) + "End Sub\r\n";
        File.WriteAllText(Path.Join(dir, "UserControl1.ctl"), ctl);
        File.WriteAllText(Path.Join(dir, "Form5.frm"), form);
        var vbp = Path.Join(dir, "MvceUc.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nForm=Form5.frm\r\nUserControl=UserControl1.ctl\r\nStartup=\"Form5\"\r\nName=\"MvceUc\"\r\n");
        return vbp;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Project_save_keeps_UserControl_own_properties_in_file_order(bool levelFirst)
    {
        var vbp = WriteHostedUserControlProject(Form5(levelFirst ? LevelLine + LabelLine : LabelLine + LevelLine), levelFirst);
        var svc = MakeService(out var project);

        await svc.OpenProject(vbp);
        var form = project().Forms.Single();
        form.Components.Single(c => c.BaseClass is UserControlComponentClass).UnknownRawProperties
            .Select(p => p.Name).Should().Equal("TabIndex", "_ExtentX", "_ExtentY",
                levelFirst ? "Level" : "Label", levelFirst ? "Label" : "Level");
        var original = File.ReadAllBytes(form.AbsolutePath!);

        svc.SerializeFormToFile(form, form.AbsolutePath!).Should().BeTrue();

        File.ReadAllBytes(form.AbsolutePath!).Should().Equal(original);
    }

    [Fact]
    public void Reading_Form5_on_its_own_preserves_the_carried_block()
    {
        var original = Form5(LabelLine + LevelLine);
        var project = new ProjectDefinition(VBProjectType.EXE, "MvceUc");
        var form = new FormDeserializer().Deserialize(project, original, Substitute.For<IDeserializeErrorSink>())!;

        form.Components.Single().PreservedChildSubtrees.Should().ContainSingle();
        var (saved, _) = new FormSerializer().Serialize(form, "Form5.frm");
        Encoding.ASCII.GetBytes(saved).Should().Equal(Encoding.ASCII.GetBytes(original));
    }

    [Fact]
    public async Task Reloading_a_UserControl_models_its_placed_project_UserControl()
    {
        // #6584: the class name comes from Inner's Begin line, even when the .ctl filename differs.
        File.WriteAllText(Path.Join(dir, "ControlFile.ctl"),
            "VERSION 5.00\r\nBegin VB.UserControl Inner \r\nEnd\r\nAttribute VB_Name = \"Inner\"\r\n");
        File.WriteAllText(Path.Join(dir, "Outer.ctl"), """
            VERSION 5.00
            Begin VB.UserControl Outer
               Begin P.Inner Inner1
               End
            End
            Attribute VB_Name = "Outer"
            """.ReplaceLineEndings("\r\n"));
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nUserControl=Outer.ctl\r\nUserControl=ControlFile.ctl\r\nName=\"P\"\r\n");
        var svc = MakeService(out var project);
        await svc.OpenProject(vbp);
        var outer = project().Modules.Single(m => m.Name == "Outer");

        (await svc.ReloadModuleFromDisk(outer)).Should().BeTrue();

        outer.FormPart!.Components.Should().Contain(c => c.BaseClass is UserControlComponentClass && c.BaseClass.VBTypeName == "P.Inner");
        outer.FormPart.UnknownChildSubtreeTexts.Should().BeEmpty();
    }

    [Fact]
    public async Task Reloading_a_renamed_UserControl_keeps_a_back_edge_carried()
    {
        var innerPath = Path.Join(dir, "Inner.ctl");
        File.WriteAllText(innerPath, "VERSION 5.00\r\nBegin VB.UserControl Inner \r\nEnd\r\nAttribute VB_Name = \"Inner\"\r\n");
        File.WriteAllText(Path.Join(dir, "Outer.ctl"), """
            VERSION 5.00
            Begin VB.UserControl Outer
               Begin P.Inner Inner1
               End
            End
            Attribute VB_Name = "Outer"
            """.ReplaceLineEndings("\r\n"));
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nUserControl=Outer.ctl\r\nUserControl=Inner.ctl\r\nName=\"P\"\r\n");
        var svc = MakeService(out var project);
        await svc.OpenProject(vbp);
        var inner = project().Modules.Single(m => m.Name == "Inner");
        File.WriteAllText(innerPath, """
            VERSION 5.00
            Begin VB.UserControl Renamed
               Begin P.Outer Outer1
               End
            End
            Attribute VB_Name = "Renamed"
            """.ReplaceLineEndings("\r\n"));

        (await svc.ReloadModuleFromDisk(inner)).Should().BeTrue();

        inner.FormPart!.UnknownChildSubtreeTexts.Should().ContainSingle().Which.Should().Contain("Begin P.Outer Outer1");
    }

    [Fact]
    public async Task Project_save_keeps_the_measured_ProgressBar_form()
    {
        var path = Path.Join(dir, "Form1.frm");
        File.Copy(Path.Join(RepoTree.Root(), "corpus", "inbox-controls", "saved", "window", "Form1.frm"), path);
        var original = File.ReadAllBytes(path);
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"Test\"\r\n");
        var svc = MakeService(out var project);

        await svc.OpenProject(vbp);
        var form = project().Forms.Single();
        form.Components.Should().Contain(c => c.BaseClass is HexIDE.Runtime.Components.InBox.ProgressBarComponentClass);
        svc.SerializeFormToFile(form, path).Should().BeTrue();

        File.ReadAllBytes(path).Should().Equal(original);
    }

    [Fact]
    public async Task Without_ExtentY_a_UserControl_keeps_the_existing_sorted_save()
    {
        var source = Form5(LevelLine + LabelLine).Replace(ExtentYLine, "");
        var vbp = WriteHostedUserControlProject(source, levelFirst: true);
        var svc = MakeService(out var project);

        await svc.OpenProject(vbp);
        var form = project().Forms.Single();
        svc.SerializeFormToFile(form, form.AbsolutePath!).Should().BeTrue();

        // Guard HexIDE's existing save for this shape, which #5844 did not measure in VB6.
        var expected = source.Replace(LabelLine, "").Replace(LevelLine, "")
            .Replace("      Left", LabelLine + "      Left")
            .Replace("      TabIndex", LevelLine + "      TabIndex");
        File.ReadAllBytes(form.AbsolutePath!).Should().Equal(Encoding.ASCII.GetBytes(expected));
    }

    // #1631 supervisor live-check regression, 2026-10-27: hand-written instances may lack extents.
    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("_ExtentX = 3175")]
    [InlineData("_ExtentY = 1588")]
    public async Task Invisible_instance_without_both_extents_opens_read_only_and_refuses_save(string extents)
    {
        var vbp = WriteProject("");
        var ctlPath = Path.Join(dir, "UserControl1.ctl");
        File.WriteAllText(ctlPath, File.ReadAllText(ctlPath).Replace("Begin VB.UserControl UserControl1",
            "Begin VB.UserControl UserControl1\r\n   InvisibleAtRuntime = -1"));
        var formPath = Path.Join(dir, "Form1.frm");
        var original = $"VERSION 5.00\r\nBegin VB.Form Form1\r\n   Begin Test.UserControl1 Dial1\r\n      Height = 900\r\n      Width = 1800\r\n      {extents}\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";
        File.WriteAllText(formPath, original);
        File.AppendAllText(vbp, "Form=Form1.frm\r\n");
        var svc = MakeService(out var loaded);
        await svc.OpenProject(vbp);
        var form = loaded().Forms.Single();
        using var designer = new HexIDE.VisualDesigner.FormEditViewModel(null!, new EventBus(), svc,
            null!, null!, Substitute.For<ISettingsService>(),
            Substitute.For<HexIDE.Localization.ILocalizationService>()).Initialize(form);

        designer.IsReadOnly.Should().BeTrue();
        designer.ReadOnlyReason.Should().Contain("extents");
        svc.HasUnsavedChanges(form); // Rendering for a read-only query must also be safe.
        (await svc.SaveForm(form, saveAs: false, interactive: false)).Should().BeFalse();
        File.ReadAllBytes(formPath).Should().Equal(System.Text.Encoding.UTF8.GetBytes(original));
    }

    private static int Occurrences(string haystack, string needle)
    {
        var n = 0;
        for (var i = haystack.IndexOf(needle, StringComparison.Ordinal); i >= 0;
             i = haystack.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
            n++;
        return n;
    }

    [Theory]
    [InlineData("Module=Gone; Gone.bas", "Gone.bas")]
    [InlineData("Class=Gone; Gone.cls", "Gone.cls")]
    [InlineData("Form=Gone.frm", "Gone.frm")]
    [InlineData("UserControl=Gone.ctl", "Gone.ctl")]
    [InlineData("PropertyPage=Gone.pag", "Gone.pag")]
    public async Task A_missing_member_is_marked_and_save_never_creates_its_file(string line, string file)
    {
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, $"Type=Exe\r\n{line}\r\nName=\"Test\"\r\n");
        var svc = MakeService(out var loaded);

        await svc.OpenProject(vbp);
        var project = loaded();
        project.Forms.Should().BeEmpty();
        project.Modules.Should().BeEmpty();
        project.PreservedItemLines.Should().Equal(line);
        var tool = new HexIDE.Tools.ProjectToolViewModel(new HexIDE.Debugging.RunScope(), Substitute.For<IProjectManager>(),
            Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), Substitute.For<IEditorService>(),
            Substitute.For<HexIDE.Localization.ILocalizationService>());
        using var tree = new HexIDE.Tools.ProjectViewModel(tool, project);
        tree.Elements.OfType<HexIDE.Tools.PreservedItemViewModel>().Should().ContainSingle()
            .Which.IsMissing.Should().BeTrue();

        await svc.SaveProject(project, saveAs: false);

        File.Exists(Path.Join(dir, file)).Should().BeFalse();
        File.ReadAllText(vbp).ReplaceLineEndings("\n").Should().Contain(line + "\n");
    }

    [Fact]
    public async Task A_UserControl_after_a_module_keeps_its_project_line_in_place()
    {
        var vbp = WriteProject("");
        File.WriteAllText(Path.Join(dir, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n");
        var original = "Type=Exe\r\nModule=Module1; Module1.bas\r\nUserControl=UserControl1.ctl\r\nName=\"Test\"\r\n";
        File.WriteAllText(vbp, original);
        var svc = MakeService(out var project);

        await svc.OpenProject(vbp);
        await svc.SaveProject(project(), saveAs: false);

        (await File.ReadAllBytesAsync(vbp, TestContext.Current.CancellationToken)).Should().Equal(System.Text.Encoding.ASCII.GetBytes(original));
    }

    [Fact]
    public async Task A_missing_form_before_a_loaded_form_keeps_its_slot_when_rebased()
    {
        var vbp = Path.Join(dir, "Test.vbp");
        var scratch = new ProjectDefinition(VBProjectType.EXE, "Test");
        var form = new FormDefinition(scratch, FormComponentClass.Instance, "Loaded");
        var (frm, _) = new FormSerializer().Serialize(form, "Loaded.frm");
        File.WriteAllText(Path.Join(dir, "Loaded.frm"), frm);
        var original = "Type=Exe\r\nForm=Missing.frm\r\nObject=kept\r\nForm=Loaded.frm\r\nStartup=\"Loaded\"\r\nName=\"Test\"\r\n";
        File.WriteAllText(vbp, original);
        var svc = MakeService(out var project);

        await svc.OpenProject(vbp);
        await svc.SaveProject(project(), saveAs: false);
        (await File.ReadAllBytesAsync(vbp, TestContext.Current.CancellationToken)).Should().Equal(System.Text.Encoding.ASCII.GetBytes(original));

        var target = Path.Join(dir, "sub", "Test.vbp");
        var rebased = original.Replace("Form=Missing.frm", @"Form=..\Missing.frm")
            .Replace("Form=Loaded.frm", @"Form=..\Loaded.frm");
        new ProjectSerializer().Serialize(project(), target).Should().Be(rebased);
    }

    [Fact]
    public async Task Adding_a_middle_kept_member_preserves_the_other_lines_slots()
    {
        var vbp = Path.Join(dir, "Test.vbp");
        var original = "Type=Exe\r\nForm=Before.frm\r\nObject=before\r\nForm=Restored.frm\r\nObject=after\r\nForm=After.frm\r\nStartup=\"Sub Main\"\r\nName=\"Test\"\r\n";
        File.WriteAllText(vbp, original);
        var svc = MakeService(out var project);
        await svc.OpenProject(vbp);

        var path = Path.Join(dir, "Restored.frm");
        var form = new FormDefinition(project(), FormComponentClass.Instance, "Restored");
        var (frm, _) = new FormSerializer().Serialize(form, "Restored.frm");
        File.WriteAllText(path, frm);
        (await svc.AddExistingForm(project(), path)).Document.Should().NotBeNull();
        await svc.SaveProject(project(), saveAs: false);

        var saved = await File.ReadAllTextAsync(vbp, TestContext.Current.CancellationToken);
        saved.ReplaceLineEndings("\n").Should().Be(original.ReplaceLineEndings("\n"));
        project().PreservedItemLineSlots.Should().BeEquivalentTo(new System.Collections.Generic.Dictionary<int, int>
        {
            [0] = 1,
            [1] = 3,
        });
    }

    [Fact]
    public async Task Saving_a_loaded_UserControl_writes_the_visual_header_exactly_once()
    {
        var vbp = WriteProject("Public Sub Hello()\r\nEnd Sub\r\n");
        var ctlPath = Path.Join(dir, "UserControl1.ctl");
        var svc = MakeService(out var project);

        await svc.OpenProject(vbp);
        await svc.SaveProject(project(), saveAs: false);

        var saved = await File.ReadAllTextAsync(ctlPath, TestContext.Current.CancellationToken);
        Occurrences(saved, "Begin VB.UserControl").Should().Be(1);
        saved.Should().Contain("Public Sub Hello()");
    }

    // #6858: changing the length of the written code must not shift the designer/code boundary.
    [Theory]
    [InlineData("UserControl", "ctl", "\n")]
    [InlineData("PropertyPage", "pag", "\n")]
    [InlineData("UserControl", "ctl", "\r\n")]
    public async Task Saving_a_loaded_designer_module_adopts_only_the_written_header(string kind, string extension, string lineEnding)
    {
        var name = $"Probe.{extension}";
        var vbp = Path.Join(dir, "Test.vbp");
        var path = Path.Join(dir, name);
        var header = $"VERSION 5.00\r\nBegin VB.{kind} Probe \r\nEnd\r\n";
        const string code = "\r\nAttribute VB_Name = \"Probe\"\r\n\r\nOption Explicit\r\n";
        File.WriteAllText(path, (header + code).ReplaceLineEndings(lineEnding));
        File.WriteAllText(vbp, $"Type=Control\r\n{kind}={name}\r\nName=\"Test\"\r\n");
        var refresher = Substitute.For<IHeaderRefresher>();
        var service = MakeService(out var openedProject, refresher);

        await service.OpenProject(vbp);

        var module = openedProject().Modules.Single();
        service.HasUnsavedChanges(module).Should().BeFalse();
        module.Code.Should().Be(code);
        if (lineEnding == "\r\n")
            new Vb6ProjectFileFormat().RenderModule(module, name).Text.Should().Be(File.ReadAllText(path));

        // Save Project leaves an unedited member's file as it was read (#6711), whatever its line ends.
        var asRead = File.ReadAllBytes(path);
        await service.SaveProject(openedProject(), saveAs: false);
        File.ReadAllBytes(path).Should().Equal(asRead, "a project save leaves an unchanged member alone");

        // Its own Save writes it, CRLF throughout, and adopts only the header it wrote.
        await service.SaveModuleCore(module, saveAs: false);

        refresher.Received(1).Saved(DocumentIdentity.For(module), header);
        File.ReadAllBytes(path).Should().Equal(Encoding.ASCII.GetBytes(header + code));
    }

    [Fact]
    public async Task Repeated_saves_do_not_grow_the_file()
    {
        var vbp = WriteProject("Public Sub Hello()\r\nEnd Sub\r\n");
        var ctlPath = Path.Join(dir, "UserControl1.ctl");
        var svc = MakeService(out var project);

        await svc.OpenProject(vbp);
        await svc.SaveProject(project(), saveAs: false);
        var afterFirst = await File.ReadAllTextAsync(ctlPath, TestContext.Current.CancellationToken);
        await svc.SaveProject(project(), saveAs: false);
        var afterSecond = await File.ReadAllTextAsync(ctlPath, TestContext.Current.CancellationToken);

        afterSecond.Should().Be(afterFirst, "a save must be idempotent, not additive");
    }

    [Fact]
    public async Task Opening_a_UserControl_reads_its_ctx_companion_not_a_frx()
    {
        // The load path used to hardcode ".frx", so a UserControl's .ctx was never read — which left the
        // save path with no blobs and made it delete the companion it had never opened.
        var vbp = WriteProject("Public Sub Hello()\r\nEnd Sub\r\n",
                               companionBlobs: [[1, 2, 3, 4], [9, 9, 9]]);
        var ctxPath = Path.Join(dir, "UserControl1.ctx");
        var svc = MakeService(out _);

        await svc.OpenProject(vbp);

        // A baseline is recorded for every file the loader reads, so its presence proves the .ctx was read.
        baselineStore.TryGet(ctxPath).Should().NotBeNull();
    }

    [Fact]
    public async Task An_unparseable_ctl_round_trips_verbatim_rather_than_being_mangled()
    {
        var junk = "this is not a VB6 user control\r\n";
        var ctlPath = Path.Join(dir, "UserControl1.ctl");
        File.WriteAllText(ctlPath, junk);
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nUserControl=UserControl1.ctl\r\nName=\"Test\"\r\n");
        var svc = MakeService(out var project);

        await svc.OpenProject(vbp);
        await svc.SaveProject(project(), saveAs: false);

        (await File.ReadAllTextAsync(ctlPath, TestContext.Current.CancellationToken)).Should().Be(junk);
    }
}
