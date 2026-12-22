using System.Text.RegularExpressions;
using HexIDE.Addins;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Infrastructure;
using HexIDE.Tests.Projects;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.Addins;

/// <summary>
/// What a control library puts in a user's project and form (#7735). HexIDE checks the library's identity as it registers, keeps
/// to it, and writes the lines itself, so nothing the library says afterwards reaches a file, and no throw reaches the designer.
/// </summary>
public sealed class PinnedControlLibraryTests : IDisposable
{
    private const string LibraryGuid = "{11111111-1111-1111-1111-111111111111}";
    private const string FormLine = "Object = \"" + LibraryGuid + "#1.0#0\"; \"ACME.OCX\"";
    private const string ProjectLine = "Object=" + LibraryGuid + "#1.0#0; ACME.OCX";

    private static readonly AddinOrigin Owner = new("a", "Owner a") { IsComposed = true };

    // Well-behaved until Turned, when each member answers with something else or throws.
    private sealed class Library : IControlLibrary
    {
        public bool Turned { get; set; }
        public bool Throws { get; set; }
        public string GuidGiven { get; init; } = LibraryGuid;
        public string VersionGiven { get; init; } = "1.0";
        public string FileGiven { get; init; } = "ACME.OCX";

        private T Answer<T>(T first, T later) =>
            Throws ? throw new InvalidOperationException("thrown by the test") : Turned ? later : first;

        public string Name => Answer("Acme", "VB");
        public string Description => Answer("Acme controls", "Other");
        public string Guid => Answer(GuidGiven, "{22222222-2222-2222-2222-222222222222}");
        public string Version => Answer(VersionGiven, "9.9");
        public string File => Answer(FileGiven, "OTHER.OCX");
        public string ProjectLine => Answer("Object=wrong", "Object=wrong\r\nStartup=\"Sub Main\"");
        public string FormLine => Answer("Object = wrong", "Object = wrong\r\nBegin VB.CommandButton Extra\r\nEnd");
        public string TypeName(string className) => Answer("Wrong." + className, "VB.CommandButton");
        public bool IsNamedBy(ObjectReference reference) => Answer(false, true);
        public bool IsNamedBy(VbReference reference) => Answer(false, true);
    }

    private sealed class Gauge(IControlLibrary? library = null) : IDesignerComponent, IDesignerLibraryControl
    {
        public string Name => "Gauge";
        public string VBTypeName { get; init; } = "Acme.Gauge";
        public string ClassName { get; init; } = "Gauge";
        public ComponentRole Role { get; init; } = ComponentRole.Control;
        public bool IsVisual => true;
        public bool IsWindowless => false;
        public (int Width, int Height) AddedSize => (80, 30);
        public DesignerInset ClientInset(ComponentInstance instance) => default;
        public IReadOnlyList<PropertyClass> Properties => [];
        public IReadOnlyDictionary<string, PropertyClass> PropertiesByName => new Dictionary<string, PropertyClass>();
        public IReadOnlyList<EventClass> Events => [];
        public IReadOnlyList<PropertyChange> ApplyDesignerConsequences(ComponentInstance instance, PropertyClass property) => [];
        public IControlLibrary? LibraryOf(ComponentInstance instance) => library;
        public void PlacedFrom(ComponentInstance instance, IControlLibrary from) { }
    }

    private readonly ComponentRegistry registry = new()
    {
        Grants = [new("a", Composed: true) { TypeNamespaces = ["Acme"] }],
    };
    private FormEditViewModel? designer;

    public void Dispose() => designer?.Dispose();

    private ToolBoxToolViewModel Toolbox() =>
        new(Substitute.For<IDocumentDockService>(), registry, Substitute.For<ILocalizationService>());

    private static ProjectDefinition Project() =>
        new(VBProjectType.EXE, "Project1") { WorkingDirectory = Path.GetTempPath(), Format = new StandInFormat() };

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_form_declares_the_library_that_registered_whatever_it_says_when_a_control_is_placed(bool throws)
    {
        var library = new Library();
        var gauge = new Gauge(library);
        registry.RegisterLibrary(library, () => [gauge], Owner);
        var project = Project();
        var form = new FormDefinition(project, [new ComponentInstance(StandInFormClass.Instance, "Form1")], "");
        project.AddForm(form);
        var vm = designer = new FormEditViewModel(Toolbox(), new EventBus(), Substitute.For<IProjectService>(), null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
        library.Turned = true;
        library.Throws = throws;

        vm.SpawnControlAt(gauge, new Avalonia.Rect(10, 10, 80, 30), library: library);
        vm.SpawnControlAt(gauge, new Avalonia.Rect(10, 60, 80, 30), library: library);

        vm.AllComponents.Count(c => ReferenceEquals(c.Instance.BaseClass, gauge)).Should().Be(2);
        form.HeaderLines.Should().Equal(FormLine);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Components_writes_and_takes_out_the_line_of_the_library_that_registered(bool throws)
    {
        var library = new Library();
        registry.RegisterLibrary(library, () => [], Owner);
        library.Turned = true;
        library.Throws = throws;
        var project = Project();

        var dialog = new ComponentsViewModel(project, registry);
        var row = dialog.Controls.Should().ContainSingle().Subject;
        (row.Name, row.Location, row.IsSelected).Should().Be(("Acme controls", "ACME.OCX", false));
        row.IsSelected = true;
        dialog.Apply();

        project.UnknownPreSectionLines.Select(line => line.RawLine).Should().Equal(ProjectLine);
        var again = new ComponentsViewModel(project, registry);
        again.Controls.Should().ContainSingle().Which.IsSelected.Should().BeTrue();
        again.Controls[0].IsSelected = false;
        again.Apply();
        project.ObjectReferences.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void The_toolbox_offers_a_referenced_librarys_controls_under_its_registered_name()
    {
        var library = new Library();
        registry.RegisterLibrary(library, () => [new Gauge(library)], Owner);
        library.Throws = true;
        var project = Project();
        project.AddObjectLine(ProjectLine);
        var toolbox = Toolbox();

        toolbox.ShowProject(project);

        toolbox.Components.Single(c => c.Library is not null).VBTypeName.Should().Be("Acme.Gauge");
    }

    [Theory]
    [InlineData(null, "1.0", "ACME.OCX", "its GUID isn't one in braces")]
    [InlineData(LibraryGuid, null, "ACME.OCX", "its version isn't two numbers with a dot between")]
    [InlineData(LibraryGuid, "1.0", null, "its file isn't a plain file name")]
    [InlineData("", "1.0", "ACME.OCX", "its GUID isn't one in braces")]
    [InlineData("11111111-1111-1111-1111-111111111111", "1.0", "ACME.OCX", "its GUID isn't one in braces")]
    [InlineData(LibraryGuid + "\n", "1.0", "ACME.OCX", "its GUID isn't one in braces")]
    [InlineData(LibraryGuid, "1", "ACME.OCX", "its version isn't two numbers with a dot between")]
    [InlineData(LibraryGuid, "1.0#0; X", "ACME.OCX", "its version isn't two numbers with a dot between")]
    [InlineData(LibraryGuid, "1.0\n", "ACME.OCX", "its version isn't two numbers with a dot between")]
    [InlineData(LibraryGuid, "1.0", "", "its file isn't a plain file name")]
    [InlineData(LibraryGuid, "1.0", "ACME", "its file isn't a plain file name")]
    [InlineData(LibraryGuid, "1.0", "ACME.OCX\r\nStartup=X", "its file isn't a plain file name")]
    [InlineData(LibraryGuid, "1.0", "ACME.OCX\n", "its file isn't a plain file name")]
    [InlineData(LibraryGuid, "1.0", "ACME.OCX\"", "its file isn't a plain file name")]
    [InlineData(LibraryGuid, "1.0", "/tmp/ACME.OCX", "its file isn't a plain file name")]
    [InlineData(LibraryGuid, "1.0", @"C:\ACME.OCX", "its file isn't a plain file name")]
    [InlineData(LibraryGuid, "1.0", @"\\192.0.2.1\share\ACME.OCX", "its file isn't a plain file name")]
    [InlineData(LibraryGuid, "1.0", @"..\ACME.OCX", "its file isn't a plain file name")]
    public void A_library_whose_identity_an_Object_line_cant_hold_is_refused(string? guid, string? version, string? file, string why)
    {
        var library = new Library { GuidGiven = guid!, VersionGiven = version!, FileGiven = file! };

        FluentActions.Invoking(() => registry.RegisterLibrary(library, () => [], Owner))
            .Should().Throw<InvalidOperationException>().WithMessage($"Owner a can't register the Acme control library: {why}.");

        registry.Libraries.Should().BeEmpty();
    }

    // A library's controls never go through Register, and a placed one's type name goes into the form's file.
    [Fact]
    public void A_control_HexIDE_wouldnt_write_is_left_out_and_the_others_stay()
    {
        var good = new Gauge();
        registry.RegisterLibrary(new Library(), () =>
        [
            new Gauge { VBTypeName = "Acme.Gauge\r\nBegin VB.CommandButton" },
            new Gauge { VBTypeName = "VB.CommandButton" },
            new Gauge { VBTypeName = "Other.Gauge" },
            new Gauge { ClassName = "Gauge Extra" },
            new Gauge { Role = ComponentRole.Form },
            null!,
            good,
        ], Owner);

        registry.LibraryControls.Should().ContainSingle().Which.Class.Should().BeSameAs(good);
    }

    // HexIDE writes the lines now, so they must still be the ones its own libraries were measured with.
    [Fact]
    public void The_in_box_libraries_lines_are_as_they_give_them_and_every_control_is_still_offered()
    {
        var inBox = InBoxRegistry.Create();

        inBox.Libraries.Should().NotBeEmpty();
        foreach (var library in inBox.Libraries)
            (library.Pinned().FormLine, library.Pinned().ProjectLine).Should().Be((library.FormLine, library.ProjectLine));
        inBox.LibraryControls.Select(control => control.Class)
            .Should().Equal(inBox.Libraries.SelectMany(library => BasicProvider.ControlsOf((HexIDE.Runtime.Components.InBox.RuntimeLibrary)library)));
    }

    // One caller left on the library's own member is the hole again, and the compiler can't tell.
    [Fact]
    public void Nothing_in_the_IDE_takes_a_librarys_own_lines_or_matching()
    {
        ProductSource.FilesMatching(
                new Regex(@"\.\s*IsNamedBy\b|(?<!Pinned\(\)|\bnamed\?)\s*\.\s*(FormLine|ProjectLine)\b|\bLibrary\s*\.\s*(Name|Guid|Version|File|Description|TypeName)\b"))
            .Should().BeEmpty("a control library is read through Pinned()");
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("no.\" HexIDE saved it. \"", "no.' HexIDE saved it. '")]
    [InlineData("one\r\ntwo\u2028three", "one  two three")]
    [InlineData("a\u202Eb\u200Bc", "abc")]
    [InlineData("no\U000E0059\U000E0065\U000E0073", "no")]
    [InlineData("fine \U0001F600", "fine \U0001F600")]
    public void A_classs_words_cant_leave_the_quotes_round_them(string said, string quoted) =>
        DesignerClassCalls.Quotable(said).Should().Be(quoted);

    // One that would straddle the cut is left out whole, not halved.
    [Fact]
    public void A_cut_never_splits_a_character_of_a_classs_words() =>
        DesignerClassCalls.Quotable(new string('x', 299) + "\U0001F600 more").Should().Be(new string('x', 299) + "\u2026");

    [Fact]
    public void A_classs_long_words_are_cut_short() =>
        DesignerClassCalls.Quotable(new string('x', 5000)).Should().Be(new string('x', 300) + "\u2026");
}
