using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Running;
using HexIDE.Runtime;
using HexIDE.Runtime.Serialization;
using HexIDE.Runtime.Tests;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 native and p-code, measured in #6584 and recorded in oracle PR #6627.
public partial class UserControlKeyTests
{
    private const string InnerCode = UserControlEventCode + """
        Public Shade As Long

        Private Sub UserControl_Initialize()
            FireNow 101
        End Sub
        Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
            Shade = PropBag.ReadProperty("Shade", 0)
            FireNow 103
        End Sub
        Private Sub UserControl_Resize()
            FireNow 105
        End Sub
        Private Sub UserControl_Show()
            FireNow 104
        End Sub
        Private Sub UserControl_Hide()
            Debug.Print "IN Hide"
        End Sub
        Private Sub UserControl_Terminate()
            Debug.Print "IN Terminate"
        End Sub
        """;

    private const string OuterCode = """
        Private Sub Inner1_Changed(ByVal n As Long)
            Debug.Print "Inner1_Changed " & n
        End Sub
        Private Sub ina_Changed(Index As Integer, ByVal n As Long)
            Debug.Print "ina_Changed " & Index & " " & n
        End Sub
        Private Sub UserControl_Initialize()
            Debug.Print "OUT Initialize"
        End Sub
        Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
            Debug.Print "OUT ReadProperties"
            Inner1.FireNow 31
        End Sub
        Private Sub UserControl_Resize()
            Debug.Print "OUT Resize"
        End Sub
        Private Sub UserControl_Show()
            Debug.Print "OUT Show"
            Inner1.FireNow 32
        End Sub
        Private Sub UserControl_Hide()
            Debug.Print "OUT Hide"
        End Sub
        Private Sub UserControl_Terminate()
            Debug.Print "OUT Terminate"
        End Sub

        """;

    private const string FormCode = """
        Private Sub Form_Initialize()
            Debug.Print "FORM Initialize"
        End Sub
        Private Sub Form_Load()
            Debug.Print "FORM Load"
        End Sub
        Private Sub Form_Activate()
            Debug.Print "FORM Activate"
        End Sub
        """;

    private const string ProbeCode = """
        Public Sub Probe()
            Debug.Print "OUT Poke Shade=" & Inner1.Shade
            Inner1.FireNow 33
            ina(0).FireNow 34
        End Sub
        """;

    private static Run RunNested(string outerMethods = "") =>
        new(Block("P.Inner", "Inner1", 0, extra: "Shade = 4") + Block("P.Inner", "ina", 1, extra: "Index = 0\nShade = 7"),
            controlName: "Outer", innerCode: InnerCode, controlCode: OuterCode + outerMethods,
            blocks: Block("P.Outer", "uc1", 0),
            activate: true, formCode: FormCode);

    [AvaloniaFact]
    public void Nested_UserControls_start_before_outer_ReadProperties_and_show_before_outer_Show()
    {
        using var run = RunNested();
        AssertNestedLoadAndShow(run);
    }

    private static void AssertNestedLoadAndShow(Run run)
    {
        run.Lib.Printed.Select(v => v.Value).Should().Equal(
            "FORM Initialize", "OUT Initialize",
            "before101", "after101", "before103", "after103", "before105", "after105",
            "before101", "after101", "before103", "after103", "before105", "after105",
            "OUT ReadProperties", "before31", "Inner1_Changed 31", "after31", "OUT Resize", "FORM Load",
            "before104", "Inner1_Changed 104", "after104",
            "before104", "ina_Changed 0 104", "after104",
            "OUT Show", "before32", "Inner1_Changed 32", "after32", "FORM Activate");
    }

    [AvaloniaFact]
    public async Task Outer_methods_read_the_inner_saved_property_and_receive_events_synchronously()
    {
        using var run = RunNested(ProbeCode);
        await AssertNestedProbe(run);
    }

    private static async Task AssertNestedProbe(Run run)
    {
        run.Lib.Printed.Clear();

        await run.Code("uc1.Probe");

        run.Lib.Printed.Select(v => v.Value).Should().Equal(
            "OUT Poke Shade=4", "before33", "Inner1_Changed 33", "after33",
            "before34", "ina_Changed 0 34", "after34");
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nested_UserControls_loaded_from_a_vbp_run_in_the_measured_order(bool innerFirst)
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-nested-uc-");
        try
        {
            var path = NestedUserControlProject.WritePair(dir, innerFirst, InnerCode, OuterCode + ProbeCode, FormCode);
            var loaded = await new ProjectLoader().LoadAsync(path, Substitute.For<IDeserializeErrorSink>());
            using var run = new Run(loaded.Project.StartupForm!, activate: true);

            run.Faults.Should().BeEmpty();
            AssertNestedLoadAndShow(run);
            await AssertNestedProbe(run);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_cyclic_UserControl_project_refuses_to_run(bool mutual)
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-nested-uc-");
        try
        {
            NestedUserControlProject.Write(dir, "A.ctl", NestedUserControlProject.Control("A",
                mutual ? NestedUserControlProject.Placed("B", "B1") : NestedUserControlProject.Placed("A", "A1")));
            if (mutual)
                NestedUserControlProject.Write(dir, "B.ctl", NestedUserControlProject.Control("B", NestedUserControlProject.Placed("A", "A1")));
            var path = NestedUserControlProject.WriteProject(dir, "A", mutual ? ["A", "B"] : ["A"]);
            var loaded = await new ProjectLoader().LoadAsync(path, Substitute.For<IDeserializeErrorSink>());
            var context = new VBWindowContext(new Library());

            var start = () => VBLoader.PrepareForm(loaded.Project.StartupForm!, context, _ => { }, null);
            start.Should().Throw<NotImplementedException>().WithMessage(mutual
                ? "HexIDE cannot create ?1 (p6584.?)." : "HexIDE cannot create A1 (p6584.A).");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_UserControl_project_past_a_HexIDE_expansion_limit_refuses_to_run(bool fanOut)
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-nested-uc-");
        try
        {
            var path = fanOut ? NestedUserControlProject.WriteFanOut(dir, inForm: true) : NestedUserControlProject.WriteChain(dir);
            var loaded = await new ProjectLoader().LoadAsync(path, Substitute.For<IDeserializeErrorSink>());
            var form = loaded.Project.StartupForm!;
            var context = new VBWindowContext(new Library());

            // Check the reader's gate before attempting to build the expanded array of controls.
            if (fanOut)
                form.UnknownChildSubtreeTexts.Should().HaveCount(2);
            var start = () => VBLoader.PrepareForm(form, context, _ => { }, null);
            start.Should().Throw<NotImplementedException>().WithMessage(fanOut
                ? "*Branch9 (p6584.Branch) exceeds HexIDE's UserControl expansion limit of 10,000 controls. The nesting limit is 24 levels.*"
                : "*Child6 (p6584.Level6) exceeds HexIDE's UserControl nesting limit of 24 levels. The expansion limit is 10,000 controls.*");

            var host = Substitute.For<IProgramHost>();
            var name = fanOut ? "Branch9" : "Child6";
            var type = fanOut ? "p6584.Branch" : "p6584.Level6";
            host.UserControlLimitExceeded(name, type, !fanOut, 24, 10_000).Returns("Translated limit detail");
            host.NotImplementedYet.Returns("Not implemented: {0}");
            host.StartupFormFailedToLoad("Form1", Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
            using var engine = new InterpreterRunEngine(new RunEngineServices(host, Substitute.For<IProgramDialogWindows>(),
                () => false, () => false));
            engine.Prepare(loaded.Project).Failure!.Text.Should().Contain("Translated limit detail");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task A_fan_out_of_UserControls_with_Labels_refuses_before_the_run_expands_it()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-nested-uc-");
        try
        {
            var path = NestedUserControlProject.WriteLabelFanOut(dir, inForm: true, labels: 100);
            var loaded = await new ProjectLoader().LoadAsync(path, Substitute.For<IDeserializeErrorSink>());
            var form = loaded.Project.StartupForm!;
            form.UnknownChildSubtreeTexts.Should().ContainSingle().Which.Should().Contain("Begin p6584.Branch Branch9");

            var start = () => VBLoader.PrepareForm(form, new VBWindowContext(new Library()), _ => { }, null);
            start.Should().Throw<NotImplementedException>().WithMessage("*Branch9 (p6584.Branch) exceeds HexIDE's UserControl expansion limit*");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Rereading_a_leaf_with_more_Labels_refuses_the_expansion_and_keeps_the_Labels()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-nested-uc-");
        try
        {
            var path = NestedUserControlProject.WriteLabelFanOut(dir, inForm: true, labels: 0);
            var loaded = await new ProjectLoader().LoadAsync(path, Substitute.For<IDeserializeErrorSink>());
            var project = loaded.Project;
            var form = project.StartupForm!;
            form.UnknownChildSubtreeTexts.Should().BeEmpty();
            var leaf = project.Modules.Single(m => m.Name == "Leaf");
            NestedUserControlProject.Write(dir, "Leaf.ctl", NestedUserControlProject.Control("Leaf", NestedUserControlProject.Labels(100)));

            var reader = (IFormFileReader)new Vb6ProjectFileFormat();
            var reread = reader.ReadDesignerPart(leaf, File.ReadAllText(leaf.AbsolutePath!), null, Substitute.For<IDeserializeErrorSink>())!;
            leaf.FormPart!.UpdateComponents(reread.Components);

            leaf.FormPart.Components.Count(c => c.BaseClass is LabelComponentClass).Should().Be(100);
            var placement = project.Modules.Single(m => m.Name == "Branch").FormPart!.Components
                .First(c => c.BaseClass is UserControlComponentClass);
            var preview = (VBUserControl)((UserControlComponentClass)placement.BaseClass).InstantiateForDesigner(placement);
            ((Canvas)((Grid)((Decorator)preview.Child!).Child!).Children[0]).Children.Count.Should().Be(0);
            var start = () => VBLoader.PrepareForm(form, new VBWindowContext(new Library()), _ => { }, null);
            start.Should().Throw<NotImplementedException>().WithMessage("*Branch9 (p6584.Branch) exceeds HexIDE's UserControl expansion limit*");

            var smallerForm = new Vb6ProjectFileFormat().ReadForm(project, NestedUserControlProject.Form("Leaf"),
                null, Substitute.For<IDeserializeErrorSink>())!;
            using var run = new Run(smallerForm);
            run.Faults.Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task A_carried_project_UserControl_does_not_run_as_an_in_box_control_with_the_same_type_name()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-nested-uc-");
        try
        {
            var path = NestedUserControlProject.WriteFanOut(dir, inForm: true);
            File.WriteAllText(path, File.ReadAllText(path).Replace("p6584", "MSComCtl2", StringComparison.Ordinal));
            foreach (var file in Directory.EnumerateFiles(dir, "*.*").Where(f => Path.GetExtension(f) is ".ctl" or ".frm"))
                File.WriteAllText(file, File.ReadAllText(file).Replace("p6584", "MSComCtl2", StringComparison.Ordinal)
                    .Replace("Branch", "UpDown", StringComparison.Ordinal));
            var loaded = await new ProjectLoader().LoadAsync(path, Substitute.For<IDeserializeErrorSink>());
            var form = loaded.Project.StartupForm!;
            form.UnknownChildSubtreeTexts.Should().Contain(block => block.Contains("Begin MSComCtl2.UpDown UpDown9"));
            var context = new VBWindowContext(new Library());

            var start = () => VBLoader.PrepareForm(form, context, _ => { }, null);
            start.Should().Throw<NotImplementedException>().WithMessage("*UpDown9 (MSComCtl2.UpDown) exceeds HexIDE's UserControl expansion limit*");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Nested_array_elements_only_deliver_raises_after_Load()
    {
        using var run = RunNested("""
            Public Sub Probe()
                Load ina(1)
                Debug.Print "Load returned"
                ina(1).FireNow 35
            End Sub
            """);
        run.Lib.Printed.Clear();

        await run.Code("uc1.Probe");

        var printed = run.Lib.Printed.Select(v => v.Value).ToArray();
        printed.Take(6).Should().BeEquivalentTo(["before101", "after101", "before103", "after103", "before105", "after105"]);
        printed.Skip(6).Should().Equal("Load returned", "before35", "ina_Changed 1 35", "after35");
    }

    [AvaloniaFact]
    public async Task Changing_inner_Width_raises_Resize_inside_the_assignment()
    {
        using var run = RunNested("""
            Public Sub Probe()
                Debug.Print "before width"
                Inner1.Width = 2400
                Debug.Print "after width"
            End Sub
            """);
        run.Lib.Printed.Clear();

        await run.Code("uc1.Probe");

        run.Lib.Printed.Select(v => v.Value).Should().Equal(
            "before width", "before105", "Inner1_Changed 105", "after105", "after width");
    }

    // #6685, docs/vb6-fidelity-oracle/a-usercontrols-extender-read-from-inside-it.md.
    [AvaloniaFact]
    public async Task Outer_Terminate_precedes_all_inner_Terminates_on_form_unload()
    {
        using var run = RunNested("""
            Public Sub Probe()
                Load ina(1)
            End Sub
            """);
        await run.Code("uc1.Probe");
        run.Lib.Printed.Clear();

        await run.Code("Unload Form1");
        Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal(
            "OUT Hide", "OUT Terminate", "IN Hide", "IN Terminate", "IN Hide", "IN Terminate", "IN Hide", "IN Terminate");
    }

    // #6685, docs/vb6-fidelity-oracle/a-usercontrols-extender-read-from-inside-it.md.
    private static Run RunOuterArray() => new(Block("P.Inner", "Inner1", 0, extra: "Value = 42"), controlName: "Outer",
        blocks: Block("P.Outer", "OuterA", 0, extra: "Index = 0"), controlCode: """
            Public Sub MoveInner()
                Inner1.Left = 777
            End Sub
            Private Sub UserControl_Initialize()
                Debug.Print "outer initialize"
            End Sub
            Private Sub UserControl_InitProperties()
                Debug.Print "outer initproperties"
            End Sub
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Debug.Print "outer read " & Inner1.Value
                Debug.Print Inner1.Left
            End Sub
            Private Sub UserControl_Resize()
                Debug.Print "outer resize"
            End Sub
            Private Sub UserControl_Show()
                Debug.Print "outer show"
            End Sub
            Private Sub UserControl_Hide()
                Debug.Print "outer hide " & Extender.Index
            End Sub
            Private Sub UserControl_Terminate()
                Debug.Print "outer terminate " & Extender.Index
            End Sub
            Private Sub Inner1_Changed(ByVal n As Long)
                Debug.Print "inner changed " & n
            End Sub
            """, innerCode: """
            Public Value As Long
            Public Event Changed(ByVal n As Long)

            Private Sub UserControl_Initialize()
                Debug.Print "inner initialize"
            End Sub
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Value = PropBag.ReadProperty("Value", 0)
                Debug.Print "inner read " & Value
            End Sub
            Private Sub UserControl_Resize()
                Debug.Print "inner resize"
            End Sub
            Private Sub UserControl_Show()
                Debug.Print "inner show"
            End Sub
            Private Sub UserControl_Hide()
                Debug.Print "inner hide"
            End Sub
            Private Sub UserControl_Terminate()
                Debug.Print "inner terminate"
                RaiseEvent Changed(99)
                Debug.Print "inner raise returned"
            End Sub
            """);

    [AvaloniaFact]
    public async Task Loaded_outer_array_element_starts_and_shows_its_own_inner_control()
    {
        using var run = RunOuterArray();
        run.Lib.Printed.Clear();

        await run.Code("OuterA(0).MoveInner\nLoad OuterA(1)\nDebug.Print \"loaded\"\nOuterA(1).Visible = True\nDebug.Print \"visible returned\"");

        Dispatcher.UIThread.RunJobs();
        run.Lib.Printed.Select(v => v.Value).Should().Equal(
            "outer initialize", "inner initialize", "inner read 42", "inner resize", "outer read 42", 120f,
            "outer resize", "loaded", "visible returned", "inner show", "outer show");

        run.Lib.Printed.Clear();
        await run.Code("Unload Form1");
        Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal(
            "outer hide 0", "outer terminate 0", "inner hide", "inner terminate", "inner raise returned",
            "outer hide 1", "outer terminate 1", "inner hide", "inner terminate", "inner raise returned");
    }

    [AvaloniaFact]
    public async Task An_event_raised_by_inner_Terminate_does_not_reach_its_outer_control()
    {
        using var run = RunOuterArray();
        run.Lib.Printed.Clear();

        await run.Code("Unload Form1");
        Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().NotContain("inner changed 99")
            .And.EndWith(new object[] { "inner terminate", "inner raise returned" });
    }
}
