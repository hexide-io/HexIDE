using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Runtime.Tests;
using HexIDE.Tests.Infrastructure;
using static HexIDE.Runtime.Integration.Tests.Views.UserControlKeyTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

// #6916: these tests record HexIDE's attachment and unload paths. VB6's own Tag getter through .Object
// is covered separately in UserControlPublicMemberTests (oracle PR #6559).
public class UserControlObjectLifetimeTests : IDisposable
{
    private readonly string directory = ResolvedTemp.CreateDirectory("hexide-uc-object-");

    private const string StalePlacementUnmeasured = "#6916: VB6's .Object result for a stale UserControl placement is unmeasured.";

    private const string TagGetter = """
        Public Property Get Tag() As String
            Tag = "own tag"
        End Property
        """;

    private const string ReadObjectInFormLoad = """
        Private Sub Form_Load()
            Debug.Print "reading"
            Debug.Print UC1.Object.Tag
        End Sub
        """;

    private async Task<FormDefinition> ReadForm(string formCode, bool includeControl = true, bool array = false)
    {
        NestedUserControlProject.Write(directory, "Dial.ctl", NestedUserControlProject.Control("Dial", code: TagGetter));
        var path = NestedUserControlProject.WriteProject(directory, "Dial", includeControl ? ["Dial"] : [], formCode,
            formPlacements: NestedUserControlProject.Placed("Dial", "uc1", array: array));
        var loaded = await new ProjectLoader().LoadAsync(path, Substitute.For<IDeserializeErrorSink>());
        return loaded.Project.StartupForm!;
    }

    [AvaloniaFact]
    public async Task Opening_a_project_without_the_placed_type_refuses_before_Form_Load()
    {
        var form = await ReadForm(ReadObjectInFormLoad, includeControl: false);
        var library = new Library();
        var prepare = () => VBLoader.PrepareForm(form, new VBWindowContext(library), _ => { }, null);

        form.UnknownChildSubtreeTexts.Should().ContainSingle().Which.Should().Contain("Begin p6584.Dial uc1");
        prepare.Should().Throw<NotImplementedException>().WithMessage("HexIDE cannot create uc1 (p6584.Dial).");
        library.Printed.Should().BeEmpty();
    }

    // Removing the .ctl member or renaming its root in an open project leaves the already-read placement behind.
    [AvaloniaTheory]
    [InlineData(false, Skip = StalePlacementUnmeasured)]
    [InlineData(true, Skip = StalePlacementUnmeasured)]
    public async Task A_stale_placement_reaches_the_Object_refusal_in_Form_Load(bool rename)
    {
        var form = await ReadForm(ReadObjectInFormLoad);
        var project = form.Owner;
        var module = project.Modules.Single();
        if (rename)
        {
            module.FormPart!.Components[0].SetProperty(VBProperties.NameProperty, "Renamed");
            module.Name = "Renamed";
        }
        else
            project.DeleteModule(module);

        using var run = new Run(form);

        run.Context.Interpreter!.Modules.Contains("Dial").Should().BeFalse();
        ((VBUserControl)run.Named("uc1")).Context.Should().BeNull();
        AssertObjectReadWasRefused(run);
    }

    [AvaloniaFact(Skip = StalePlacementUnmeasured)]
    public async Task Load_from_a_stale_template_creates_an_element_that_reaches_the_Object_refusal()
    {
        var form = await ReadForm("""
            Private Sub Form_Load()
                Load UC1(1)
                Debug.Print "reading"
                Debug.Print UC1(1).Object.Tag
            End Sub
            """, array: true);
        form.Owner.DeleteModule(form.Owner.Modules.Single());

        using var run = new Run(form);

        var loaded = run.Context.FormInstance!.Controls!.All.OfType<VBUserControl>().Single(control => VBProps.GetIndex(control) == 1);
        loaded.Context.Should().BeNull();
        AssertObjectReadWasRefused(run);
    }

    private static void AssertObjectReadWasRefused(Run run)
    {
        run.Lib.Printed.Should().Equal(new Vb6Value("reading"));
        run.Faults.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be("The UserControl extender's Object is not implemented without a control instance (#6916)");
    }

    [AvaloniaFact]
    public void A_nested_control_has_an_Object_when_Form_Load_calls_the_outer_control()
    {
        using var run = new Run(Block("P.Inner", "Inner1", 0), innerCode: TagGetter, controlCode: """
            Public Function ReadInnerTag() As String
                ReadInnerTag = Inner1.Object.Tag
            End Function
            """, formCode: """
            Private Sub Form_Load()
                Debug.Print UC1.Object.ReadInnerTag()
            End Sub
            """);

        run.Lib.Printed.Should().Equal(new Vb6Value("own tag"));
    }

    [AvaloniaFact]
    public void A_nested_control_has_an_Object_during_Load_of_its_outer_array_element()
    {
        using var run = new Run(Block("P.Inner", "Inner1", 0), innerCode: TagGetter,
            blocks: Block("P.Dial", "UCArr", 0, extra: "Index = 0"), controlCode: """
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                If Extender.Index = 1 Then Debug.Print Inner1.Object.Tag
            End Sub
            """, formCode: """
            Private Sub Form_Load()
                Debug.Print "before load"
                Load UCArr(1)
                Debug.Print "after load"
            End Sub
            """);

        run.Lib.Printed.Should().Equal(new Vb6Value("before load"), new Vb6Value("own tag"), new Vb6Value("after load"));
    }

    [AvaloniaFact]
    public void A_loaded_array_element_has_its_own_Object_when_Load_returns()
    {
        using var run = new Run("", blocks: Block("P.Dial", "UCArr", 0, extra: "Index = 0"), controlCode: """
            Public Property Get Tag() As String
                Tag = "own " & Extender.Index
            End Property
            """, formCode: """
            Private Sub Form_Load()
                Load UCArr(1)
                Debug.Print UCArr(1).Object.Tag
            End Sub
            """);

        run.Lib.Printed.Should().Equal(new Vb6Value("own 1"));
    }

    [AvaloniaFact]
    public async Task A_reference_kept_across_form_Unload_can_still_read_Object()
    {
        var form = await ReadForm("""
            Private Sub Form_Unload(Cancel As Integer)
                Debug.Print "unloaded"
            End Sub
            """);
        var project = form.Owner;
        var main = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        main.UpdateCode("""
            Sub Main()
                Dim o As Object
                Load Form1
                Set o = Form1.UC1
                Unload Form1
                Debug.Print o.Object.Tag
            End Sub
            """);
        project.AddModule(main);
        var library = new Library();
        var program = new VBProgram(project, new VBWindowContext(library), null, VBLoader.OpenWindow);

        await VBLoader.RunSubMain(program, TestContext.Current.CancellationToken);

        library.Printed.Should().Equal(new Vb6Value("unloaded"), new Vb6Value("own tag"));
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
