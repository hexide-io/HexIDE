using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// The focus events of a move into, out of and inside a UserControl (#8063). Each line is what VB6 SP6 logged on 2026-12-23 with real keys and clicks, native
/// and p-code alike: the step, the form's ActiveControl after it, and the events (docs/vb6-fidelity-oracle/the-focus-inside-a-usercontrol.md). UCm holds TextA, TextB
/// and CommandC, UCe nothing, and UCn a UCe called in1 and TextD. The form's tab order is Text2, m1 (UCm), e1 (UCe), n1 (UCn), m2 (UCm), Command9.
/// </summary>
public class UserControlFocusTests
{
    private const string Steps = """
        Tab 1 | m1 | Text2 Validate; UCm EnterFocus; Text2 LostFocus; m1 GotFocus; UCm.TextA GotFocus
        Tab 2 | m1 | UCm.TextA Validate; UCm.TextA LostFocus; UCm.TextB GotFocus
        Tab 3 | m1 | UCm.TextB Validate; UCm.TextB LostFocus; UCm.CommandC GotFocus
        Tab 4 | e1 | m1 Validate; UCe EnterFocus; UCm.CommandC LostFocus; UCm ExitFocus; m1 LostFocus; e1 GotFocus; UCe GotFocus
        Tab 5 | n1 | e1 Validate; UCe EnterFocus; UCn EnterFocus; UCe LostFocus; UCe ExitFocus; e1 LostFocus; n1 GotFocus; UCn.in1 GotFocus; UCe GotFocus
        Tab 6 | n1 | UCe LostFocus; UCe ExitFocus; UCn.in1 LostFocus; UCn.TextD GotFocus
        Tab 7 | m2 | UCn.TextD Validate; n1 Validate; UCm EnterFocus; UCn.TextD LostFocus; UCn ExitFocus; n1 LostFocus; m2 GotFocus; UCm.TextA GotFocus
        Tab 8 | m2 | UCm.TextA Validate; UCm.TextA LostFocus; UCm.TextB GotFocus
        Tab 9 | m2 | UCm.TextB Validate; UCm.TextB LostFocus; UCm.CommandC GotFocus
        Tab 10 | Command9 | m2 Validate; UCm.CommandC LostFocus; UCm ExitFocus; m2 LostFocus; Command9 GotFocus
        Tab 11 | Text2 | Command9 LostFocus; Text2 GotFocus
        Shift+Tab 1 | Command9 | Text2 Validate; Text2 LostFocus; Command9 GotFocus
        Shift+Tab 2 | m2 | UCm EnterFocus; Command9 LostFocus; m2 GotFocus; UCm.TextA GotFocus
        Shift+Tab 3 | n1 | UCm.TextA Validate; m2 Validate; UCe EnterFocus; UCn EnterFocus; UCm.TextA LostFocus; UCm ExitFocus; m2 LostFocus; n1 GotFocus; UCn.in1 GotFocus; UCe GotFocus
        Shift+Tab 4 | e1 | n1 Validate; UCe EnterFocus; UCe LostFocus; UCe ExitFocus; UCn.in1 LostFocus; UCn ExitFocus; n1 LostFocus; e1 GotFocus; UCe GotFocus
        Shift+Tab 5 | m1 | e1 Validate; UCm EnterFocus; UCe LostFocus; UCe ExitFocus; e1 LostFocus; m1 GotFocus; UCm.TextA GotFocus
        Shift+Tab 6 | Text2 | UCm.TextA Validate; m1 Validate; UCm.TextA LostFocus; UCm ExitFocus; m1 LostFocus; Text2 GotFocus
        Shift+Tab 7 | Command9 | Text2 Validate; Text2 LostFocus; Command9 GotFocus
        Shift+Tab 8 | m2 | UCm EnterFocus; Command9 LostFocus; m2 GotFocus; UCm.TextA GotFocus
        Shift+Tab 9 | n1 | UCm.TextA Validate; m2 Validate; UCe EnterFocus; UCn EnterFocus; UCm.TextA LostFocus; UCm ExitFocus; m2 LostFocus; n1 GotFocus; UCn.in1 GotFocus; UCe GotFocus
        Shift+Tab 10 | e1 | n1 Validate; UCe EnterFocus; UCe LostFocus; UCe ExitFocus; UCn.in1 LostFocus; UCn ExitFocus; n1 LostFocus; e1 GotFocus; UCe GotFocus
        Shift+Tab 11 | m1 | e1 Validate; UCm EnterFocus; UCe LostFocus; UCe ExitFocus; e1 LostFocus; m1 GotFocus; UCm.TextA GotFocus
        Text2, then Form1.m1.SetFocus | m1 | UCm EnterFocus; Text2 LostFocus; m1 GotFocus; UCm.TextA GotFocus
        Tab inside m1 | m1 | UCm.TextA Validate; UCm.TextA LostFocus; UCm.TextB GotFocus
        Text2, then Form1.m1.SetFocus | m1 | UCm EnterFocus; Text2 LostFocus; m1 GotFocus; UCm.TextA GotFocus
        click m1's TextB | m1 | UCm.TextA Validate; UCm.TextA LostFocus; UCm.TextB GotFocus
        click m1's own area, the focus in its TextB | m1 |
        Text2, then click m1's own area, the focus in Text2 | m1 | Text2 Validate; UCm EnterFocus; Text2 LostFocus; m1 GotFocus; UCm.TextA GotFocus
        click m2's TextB, the focus in m1 | m2 | UCm.TextA Validate; m1 Validate; UCm EnterFocus; UCm.TextA LostFocus; UCm ExitFocus; m1 LostFocus; m2 GotFocus; UCm.TextB GotFocus
        click m2's CommandC | m2 | UCm.TextB Validate; UCm.TextB LostFocus; UCm.CommandC GotFocus; UCm.CommandC Click
        Text2, then Form1.n1.SetFocus | n1 | UCe EnterFocus; UCn EnterFocus; Text2 LostFocus; n1 GotFocus; UCn.in1 GotFocus; UCe GotFocus
        Tab inside n1 | n1 | UCe LostFocus; UCe ExitFocus; UCn.in1 LostFocus; UCn.TextD GotFocus
        Text2, then Form1.m2.SetFocus | m2 | UCm EnterFocus; Text2 LostFocus; m2 GotFocus; UCm.TextA GotFocus
        """;

    [AvaloniaFact]
    public void Every_step_raises_what_VB6_raised()
    {
        using var run = new Run();
        run.Call("SetText2");
        var logged = new List<string>();
        foreach (var line in Steps.Split('\n', StringSplitOptions.TrimEntries))
        {
            var step = line.Split(" | ")[0];
            var what = step;
            if (step.StartsWith("Text2, then "))
            {
                run.Call("SetText2");
                what = step["Text2, then ".Length..];
            }
            run.Printed.Clear();
            if (what.StartsWith("Form1."))
                run.Call("Set" + what.Split('.')[1]);
            else if (what.StartsWith("click "))
                run.Click(what switch
                {
                    "click m1's TextB" => new Point(100, 20),
                    "click m2's TextB, the focus in m1" => new Point(100, 116),
                    "click m2's CommandC" => new Point(20, 153),
                    _ => new Point(80, 80),
                });
            else
                run.Tab(what.StartsWith("Shift") ? RawInputModifiers.Shift : RawInputModifiers.None);
            var events = string.Join("; ", run.Printed);
            run.Call("Which");
            logged.Add($"{step} | {run.Printed[^1]} | {events}".TrimEnd());
        }
        string.Join("\n", logged.Select(line => line.TrimEnd())).Should().Be(string.Join("\n", Steps.Split('\n', StringSplitOptions.TrimEntries)));
        run.Errors.Should().BeEmpty();
    }

    // What's typed after Tab or SetFocus goes into the UserControl's first box.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Typing_after_the_focus_goes_to_a_UserControl_reaches_its_text_box(bool tab)
    {
        using var run = new Run();
        run.Call("SetText2");
        if (tab)
            run.Tab(RawInputModifiers.None);
        else
            run.Call("Setm1");
        run.Window.KeyTextInput("k");
        run.Call("Typed");
        run.Printed[^1].Should().Be("k");
        run.Errors.Should().BeEmpty();
    }

    // Tab on a form with a UserControl also goes to a control that isn't VB6's own, such as a grid.
    [AvaloniaFact]
    public void Tab_goes_from_a_UserControl_to_a_grid_and_on()
    {
        using var run = new Run(grid: true);
        run.Call("Setm2");
        for (var i = 0; i < 4; i++)
            run.Tab(RawInputModifiers.None);
        run.Window.FocusManager!.GetFocusedElement().Should().BeOfType<VBMSFlexGrid>();
        run.Tab(RawInputModifiers.None);
        run.Call("Which");
        run.Printed[^1].Should().Be("Text2");
        run.Errors.Should().BeEmpty();
    }

    private sealed class Run : IDisposable
    {
        private readonly CancellationTokenSource cancel = new();
        public readonly List<string> Printed = [];
        public readonly List<Exception> Errors = [];
        public readonly VBFormRuntime Window;

        public Run(bool grid = false)
        {
            VBDebugConsole.Output += Printed.Add;
            VBWindowContext.Faulted += Faulted;
            VBWindowContext.RunTimeError += Faulted;
            VBWindowContext.CompileError += Faulted;
            _ = VBLoader.RunForm(BuildForm(grid), cancel.Token, out Window);
            Dispatcher.UIThread.RunJobs();
        }

        public void Call(string sub)
        {
            Window.Context.ExecuteSub(sub);
            Dispatcher.UIThread.RunJobs();
        }

        public void Tab(RawInputModifiers modifiers)
        {
            Window.KeyPressQwerty(PhysicalKey.Tab, modifiers);
            Window.KeyReleaseQwerty(PhysicalKey.Tab, modifiers);
            Dispatcher.UIThread.RunJobs();
        }

        public void Click(Point at)
        {
            Window.MouseDown(at, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Window.MouseUp(at, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }

        private void Faulted(VBWindowContext context, Exception e) => Errors.Add(e);

        public void Dispose()
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= Printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }

    private static string Block(string type, string name, int tab, int left, int top, int width, int height, string more = "") =>
        $"Begin {type} {name}\nHeight = {height}\nLeft = {left}\nTabIndex = {tab}\nTop = {top}\nWidth = {width}\n{more}End\n";

    private static string Handlers(string prefix, params string[] controls) => string.Concat(controls.Select(name =>
        $"Private Sub {name}_GotFocus()\nDebug.Print \"{prefix}{name} GotFocus\"\nEnd Sub\nPrivate Sub {name}_LostFocus()\nDebug.Print \"{prefix}{name} LostFocus\"\nEnd Sub\n"
        + $"Private Sub {name}_Validate(Cancel As Boolean)\nDebug.Print \"{prefix}{name} Validate\"\nEnd Sub\n"));

    private static FormDefinition BuildForm(bool grid)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var registry = new Dictionary<string, ComponentBaseClass>();
        void Control(string name, string blocks, string code)
        {
            code = $"Attribute VB_Name = \"{name}\"\n" + string.Concat(new[] { "GotFocus", "LostFocus", "EnterFocus", "ExitFocus" }.Select(e =>
                $"Private Sub UserControl_{e}()\nDebug.Print \"{name} {e}\"\nEnd Sub\n")) + code;
            var definition = new FormDeserializer().Deserialize(project,
                $"VERSION 5.00\nBegin VB.UserControl {name}\nClientHeight = 1200\nClientWidth = 2400\n{blocks}End\n{code}", new UserControlKeyTests.Sink(), extraComponents: registry)!;
            var module = new ModuleDefinition(project, name, ModuleKind.UserControl);
            module.UpdateCode(code);
            module.UpdateFormPart(definition);
            project.AddModule(module);
            registry["P." + name] = UserControlComponentClass.ForModule("P." + name, definition, registry);
        }
        Control("UCm", Block("VB.TextBox", "TextB", 1, 1320, 120, 900, 300) + Block("VB.TextBox", "TextA", 0, 120, 120, 900, 300)
            + Block("VB.CommandButton", "CommandC", 2, 120, 600, 900, 375), Handlers("UCm.", "TextA", "TextB", "CommandC")
            + "Private Sub CommandC_Click()\nDebug.Print \"UCm.CommandC Click\"\nEnd Sub\nPublic Function Shown() As String\nShown = TextA.Text\nEnd Function\n");
        Control("UCe", "", "");
        Control("UCn", Block("P.UCe", "in1", 0, 120, 120, 1200, 600) + Block("VB.TextBox", "TextD", 1, 1500, 120, 900, 300), Handlers("UCn.", "in1", "TextD").Replace("in1_Validate", "Unused"));
        var form = new FormDeserializer().Deserialize(project, "VERSION 5.00\nBegin VB.Form Form1\nClientWidth = 9000\nClientHeight = 6000\n"
            + Block("VB.TextBox", "Text2", 0, 5400, 4800, 900, 300) + Block("P.UCm", "m1", 1, 120, 120, 2400, 1200) + Block("P.UCe", "e1", 2, 2760, 120, 2400, 1200)
            + Block("P.UCn", "n1", 3, 5400, 120, 2400, 1200) + Block("P.UCm", "m2", 4, 120, 1560, 2400, 1200) + Block("VB.CommandButton", "Command9", 5, 2760, 4800, 1200, 420)
            + (grid ? Block("MSFlexGridLib.MSFlexGrid", "Grid1", 6, 5400, 3000, 1800, 900) : "")
            + "End\nAttribute VB_Name = \"Form1\"\n" + Handlers("", "Text2", "m1", "e1", "n1", "m2") + Handlers("", "Command9")
            + "Public Sub Which()\nDebug.Print Me.ActiveControl.Name\nEnd Sub\nPublic Sub Typed()\nDebug.Print m1.Shown\nEnd Sub\n"
            + string.Concat(new[] { "Text2", "m1", "m2", "n1" }.Select(c => $"Public Sub Set{c}()\n{c}.SetFocus\nEnd Sub\n")),
            new UserControlKeyTests.Sink(), extraComponents: registry)!;
        project.AddForm(form);
        return form;
    }
}
