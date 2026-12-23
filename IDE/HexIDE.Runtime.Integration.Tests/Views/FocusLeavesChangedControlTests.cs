using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Where the focus goes when code disables, hides or unloads the control that has it, on a form with no Validate handler (#7978). Each row is a program run on
/// VB6 SP6 on 2026-12-23 or 24, native and p-code alike, and its lines are what that program wrote. From "next" on they are a later event's
/// (docs/vb6-fidelity-oracle/setfocus.md).
/// </summary>
public class FocusLeavesChangedControlTests
{
    // Whether the form's own focus events are logged, whether it loads with every control disabled, what's set up, who gets the focus, the statements, and
    // VB6's lines.
    public static TheoryData<bool, bool, string, string, string, string> Programs => new()
    {
        // The focus goes on.
        { false, false, "", "Cmd1.SetFocus", "Cmd1.Enabled = False", "at Cmd1|after it, Text1|Cmd1 LostFocus|Text1 GotFocus|next, Text1" },
        { false, false, "", "Last1.SetFocus", "Last1.Enabled = False", "at Last1|after it, Cmd1|Last1 LostFocus|Cmd1 GotFocus|next, Cmd1" },
        { false, false, "Text2.Enabled = False\nIn1.TabStop = False", "Text1.SetFocus", "Text1.Enabled = False", "at Text1|after it, In2|Text1 LostFocus|In2 GotFocus|next, In2" },
        { false, false, "Text2.Visible = False\nFrame1.Enabled = False", "Text1.SetFocus", "Text1.Visible = False", "at Text1|after it, Pic1|Text1 LostFocus|Pic1 GotFocus|next, Pic1" },
        { false, false, "", "In1.SetFocus", "Frame1.Enabled = False", "at In1|after it, Pic1|In1 LostFocus|Pic1 GotFocus|next, Pic1" },
        { false, false, "", "In1.SetFocus", "Frame1.Visible = False", "at In1|after it, Pic1|In1 LostFocus|Pic1 GotFocus|next, Pic1" },
        { false, false, "", "PIn1.SetFocus", "Pic1.Enabled = False", "at PIn1|after it, Opt1|PIn1 LostFocus|Opt1 GotFocus|next, Opt1" },
        { false, false, "", "PIn1.SetFocus", "Pic1.Visible = False", "at PIn1|after it, Opt1|PIn1 LostFocus|Opt1 GotFocus|next, Opt1" },
        { false, false, "Opt1.Value = True", "Opt1.SetFocus", "Opt1.Enabled = False", "at Opt1|after it, Opt2|Opt1 LostFocus|Opt2 GotFocus|next, Opt2" },
        { false, false, "", "Text1.SetFocus", "Text1.Enabled = False\nText1.Enabled = True", "at Text1|after it, Text2|Text1 LostFocus|Text2 GotFocus|next, Text2" },
        { false, false, "Load Arr(2)\nArr(2).Visible = True\nArr(2).Top = 3960", "Arr(2).SetFocus", "Unload Arr(2)", "at Arr2|after it, Cmd1|Cmd1 GotFocus|next, Cmd1" },
        { false, false, "Dim c As Control\nFor Each c In Controls\nIf c.Name <> \"Text1\" And c.Name <> \"Timer1\" Then c.Enabled = False\nNext", "Text1.SetFocus", "Text1.Enabled = False", "at Text1|after it, none|Text1 LostFocus|next, none" },
        { false, false, "", "Text1.SetFocus", "Text1.Enabled = False\nLg \"then \" & Act\nLast1.SetFocus", "at Text1|then Text2|after it, Last1|Text1 LostFocus|Text2 GotFocus|Text2 LostFocus|Last1 GotFocus|next, Last1" },
        { false, false, "", "Text2.SetFocus", "Text1.Enabled = False", "at Text2|after it, Text2|next, Text2" },
        { false, false, "Cmd1.TabStop = False", "Last1.SetFocus", "Last1.Visible = False", "at Last1|after it, Text1|Last1 LostFocus|Text1 GotFocus|next, Text1" },
        { false, false, "", "Pic1.SetFocus", "Pic1.Enabled = False", "at Pic1|after it, Opt1|Pic1 LostFocus|Opt1 GotFocus|next, Opt1" },
        { false, false, "", "Text1.SetFocus", "Text1.Enabled = False\nText2.Enabled = False", "at Text1|after it, In1|Text1 LostFocus|Text2 GotFocus|Text2 LostFocus|In1 GotFocus|next, In1" },
        { false, false, "Text2.TabIndex = 0", "Text1.SetFocus", "Text1.Enabled = False", "at Text1|after it, In1|Text1 LostFocus|In1 GotFocus|next, In1" },
        { false, false, "", "Text1.SetFocus", "Text1.Visible = False", "at Text1|after it, Text2|Text1 LostFocus|Text2 GotFocus|next, Text2" },
        { false, false, "", "Cmd1.SetFocus", "Cmd1.Visible = False\nLg \"then \" & Act\nCmd1.Visible = True", "at Cmd1|then Text1|after it, Text1|Cmd1 LostFocus|Text1 GotFocus|next, Text1" },
        { false, false, "", "Text1.SetFocus", "Text1.Enabled = False\nText1.Enabled = True\nText1.SetFocus", "at Text1|after it, Text1|Text1 LostFocus|Text2 GotFocus|Text2 LostFocus|Text1 GotFocus|next, Text1" },
        { false, false, "Load Arr(2)\nArr(2).Visible = True", "Arr(2).SetFocus", "Arr(2).Enabled = False\nLg \"then \" & Act\nUnload Arr(2)\nLg \"count \" & Arr.Count", "at Arr2|then Cmd1|count 2|after it, Cmd1|Cmd1 GotFocus|next, Cmd1" },
        { false, false, "", "Text1.SetFocus", "Text1.Enabled = True\nText1.Visible = True\nCmd1.Enabled = False\nText2.Visible = False", "at Text1|after it, Text1|next, Text1" },
        { false, false, "Dim c As Control\nFor Each c In Controls\nIf c.Name <> \"Text1\" And c.Name <> \"Timer1\" Then c.Enabled = False\nNext", "Text1.SetFocus", "Text1.Visible = False\nText1.Visible = True\nLg \"then \" & Act\nText1.SetFocus", "at Text1|then Text1|after it, Text1|Text1 LostFocus|Text1 GotFocus|next, Text1" },
        // No control is left, and then one is again.
        { false, false, "Dim c As Control\nFor Each c In Controls\nIf c.Name <> \"Text1\" And c.Name <> \"Timer1\" Then c.Enabled = False\nNext", "Text1.SetFocus", "Text1.Enabled = False\nLg \"then \" & Act\nText1.Enabled = True\nLg \"then \" & Act", "at Text1|then none|then Text1|after it, Text1|Text1 LostFocus|Text1 GotFocus|next, Text1" },
        { false, false, "Dim c As Control\nFor Each c In Controls\nIf c.Name <> \"Text1\" And c.Name <> \"Timer1\" Then c.Enabled = False\nNext", "Text1.SetFocus", "Text1.Visible = False\nLg \"then \" & Act\nText1.Visible = True\nLg \"then \" & Act", "at Text1|then none|then Text1|after it, Text1|Text1 LostFocus|Text1 GotFocus|next, Text1" },
        { false, false, "Dim c As Control\nFor Each c In Controls\nIf c.Name <> \"Text1\" And c.Name <> \"Timer1\" Then c.Enabled = False\nNext", "Text1.SetFocus", "Text1.Enabled = False\nLg \"then \" & Act\nText2.Enabled = True\nLg \"then \" & Act\nText1.Enabled = True\nLg \"then \" & Act", "at Text1|then none|then Text2|then Text2|after it, Text2|Text1 LostFocus|Text2 GotFocus|next, Text2" },
        { false, false, "Dim c As Control\nFor Each c In Controls\nIf c.Name <> \"Text1\" And c.Name <> \"Timer1\" Then c.Enabled = False\nNext", "Text1.SetFocus", "Text1.Enabled = False\nDoEvents\nLg \"then \" & Act\nText2.Enabled = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Text1|Text1 LostFocus|then none|then Text2|Text2 GotFocus|then Text2|after it, Text2|next, Text2" },
        { false, false, "Dim c As Control", "Text1.SetFocus", "For Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = False\nNext\nLg \"then \" & Act\nFor Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = True\nNext\nLg \"then \" & Act", "at Text1|then none|then Cmd1|after it, Cmd1|Text1 LostFocus|Text2 GotFocus|Text2 LostFocus|In1 GotFocus|In1 LostFocus|Pic1 GotFocus|Pic1 LostFocus|Opt1 GotFocus|Opt1 LostFocus|Opt2 GotFocus|Opt2 LostFocus|Arr0 GotFocus|Arr0 LostFocus|Arr1 GotFocus|Arr1 LostFocus|Last1 GotFocus|Last1 LostFocus|Cmd1 GotFocus|next, Cmd1" },
        { false, false, "Dim c As Control", "Text1.SetFocus", "For Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = False\nNext\nDoEvents\nLg \"then \" & Act\nFor Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = True\nNext\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Text1|Text1 LostFocus|Text2 GotFocus|Text2 LostFocus|In1 GotFocus|In1 LostFocus|Pic1 GotFocus|Pic1 LostFocus|Opt1 GotFocus|Opt1 LostFocus|Opt2 GotFocus|Opt2 LostFocus|Arr0 GotFocus|Arr0 LostFocus|Arr1 GotFocus|Arr1 LostFocus|Last1 GotFocus|Last1 LostFocus|then none|then Cmd1|Cmd1 GotFocus|then Cmd1|after it, Cmd1|next, Cmd1" },
        { false, false, "Dim c As Control", "Last1.SetFocus", "For Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = False\nNext\nDoEvents\nLg \"then \" & Act\nFor Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = True\nNext\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Last1|Last1 LostFocus|then none|then Cmd1|Cmd1 GotFocus|then Cmd1|after it, Cmd1|next, Cmd1" },
        { false, false, "Dim c As Control", "Cmd1.SetFocus", "For Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = False\nNext\nDoEvents\nLg \"then \" & Act\nFor Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = True\nNext\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Cmd1|Cmd1 LostFocus|Text1 GotFocus|Text1 LostFocus|Text2 GotFocus|Text2 LostFocus|In1 GotFocus|In1 LostFocus|Pic1 GotFocus|Pic1 LostFocus|Opt1 GotFocus|Opt1 LostFocus|Opt2 GotFocus|Opt2 LostFocus|Arr0 GotFocus|Arr0 LostFocus|Arr1 GotFocus|Arr1 LostFocus|Last1 GotFocus|Last1 LostFocus|then none|then Cmd1|Cmd1 GotFocus|then Cmd1|after it, Cmd1|next, Cmd1" },
        { false, false, "Dim c As Control", "Text2.SetFocus", "Frame1.Visible = False\nPic1.Visible = False\nFor Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = False\nNext\nDoEvents\nLg \"then \" & Act\nFrame1.Visible = True\nLg \"then \" & Act\nIn2.Enabled = True\nLg \"then \" & Act\nFrame1.Enabled = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Text2|Text2 LostFocus|Opt1 GotFocus|Opt1 LostFocus|Opt2 GotFocus|Opt2 LostFocus|Arr0 GotFocus|Arr0 LostFocus|Arr1 GotFocus|Arr1 LostFocus|Last1 GotFocus|Last1 LostFocus|then none|then none|then none|then In2|In2 GotFocus|then In2|after it, In2|next, In2" },
        { false, false, "Dim c As Control\nFor Each c In Controls\nIf c.Name <> \"Text1\" And c.Name <> \"Timer1\" Then c.Enabled = False\nNext\nText2.TabStop = False", "Text1.SetFocus", "Text1.Enabled = False\nDoEvents\nLg \"then \" & Act\nText2.Enabled = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Text1|Text1 LostFocus|then none|then Text2|Text2 GotFocus|then Text2|after it, Text2|next, Text2" },
        { false, false, "Dim c As Control\nFor Each c In Controls\nIf c.Name <> \"Text1\" And c.Name <> \"Timer1\" Then c.Enabled = False\nNext", "Text1.SetFocus", "Text1.Enabled = False\nDoEvents\nLg \"then \" & Act\nText2.Visible = False\nText2.Enabled = True\nLg \"then \" & Act\nText2.Visible = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Text1|Text1 LostFocus|then none|then none|then Text2|Text2 GotFocus|then Text2|after it, Text2|next, Text2" },
        { false, false, "Dim c As Control\nFor Each c In Controls\nIf c.Name <> \"Text1\" And c.Name <> \"Timer1\" Then c.Enabled = False\nNext", "Text1.SetFocus", "Text1.Enabled = False\nDoEvents\nLg \"then \" & Act\nText2.Text = \"x\"\nText2.Left = Text2.Left + 15\nLg \"then \" & Act\nOpt2.Enabled = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Text1|Text1 LostFocus|then none|then none|then Opt2|Opt2 GotFocus|then Opt2|after it, Opt2|next, Opt2" },
        // The same with the form's own events, and three that start with every control disabled.
        { true, false, "Dim c As Control", "Text1.SetFocus", "For Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = False\nNext\nDoEvents\nLg \"then \" & Act\nText2.Enabled = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Text1|Text1 LostFocus|Text2 GotFocus|Text2 LostFocus|In1 GotFocus|In1 LostFocus|Pic1 GotFocus|Pic1 LostFocus|Opt1 GotFocus|Opt1 LostFocus|Opt2 GotFocus|Opt2 LostFocus|Arr0 GotFocus|Arr0 LostFocus|Arr1 GotFocus|Arr1 LostFocus|Last1 GotFocus|Last1 LostFocus|Form GotFocus|then none|then Text2|Form LostFocus|Text2 GotFocus|then Text2|after it, Text2|next, Text2" },
        { true, true, "Dim c As Control", "", "Lg \"then \" & Act\nText2.Enabled = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at none|then none|then Text2|Form LostFocus|Text2 GotFocus|then Text2|after it, Text2|next, Text2" },
        { true, true, "Dim c As Control", "", "Lg \"then \" & Act\nFor Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = True\nNext\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at none|then none|then Cmd1|Form LostFocus|Cmd1 GotFocus|then Cmd1|after it, Cmd1|next, Cmd1" },
        { true, false, "Dim c As Control", "Text1.SetFocus", "For Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = False\nNext\nDoEvents\nIn2.TabIndex = 4\nIn1.Enabled = True\nIn2.Enabled = True\nLg \"then \" & Act\nFrame1.Enabled = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Text1|Text1 LostFocus|Text2 GotFocus|Text2 LostFocus|In1 GotFocus|In1 LostFocus|Pic1 GotFocus|Pic1 LostFocus|Opt1 GotFocus|Opt1 LostFocus|Opt2 GotFocus|Opt2 LostFocus|Arr0 GotFocus|Arr0 LostFocus|Arr1 GotFocus|Arr1 LostFocus|Last1 GotFocus|Last1 LostFocus|Form GotFocus|then none|then In2|Form LostFocus|In2 GotFocus|then In2|after it, In2|next, In2" },
        { true, false, "Dim c As Control", "Text1.SetFocus", "For Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = False\nNext\nDoEvents\nIn1.TabStop = False\nIn1.Enabled = True\nLg \"then \" & Act\nFrame1.Enabled = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Text1|Text1 LostFocus|Text2 GotFocus|Text2 LostFocus|In1 GotFocus|In1 LostFocus|Pic1 GotFocus|Pic1 LostFocus|Opt1 GotFocus|Opt1 LostFocus|Opt2 GotFocus|Opt2 LostFocus|Arr0 GotFocus|Arr0 LostFocus|Arr1 GotFocus|Arr1 LostFocus|Last1 GotFocus|Last1 LostFocus|Form GotFocus|then none|then In1|Form LostFocus|In1 GotFocus|then In1|after it, In1|next, In1" },
        { true, false, "Dim c As Control", "Text1.SetFocus", "For Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = False\nNext\nDoEvents\nPIn1.Enabled = True\nLg \"then \" & Act\nPic1.Enabled = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Text1|Text1 LostFocus|Text2 GotFocus|Text2 LostFocus|In1 GotFocus|In1 LostFocus|Pic1 GotFocus|Pic1 LostFocus|Opt1 GotFocus|Opt1 LostFocus|Opt2 GotFocus|Opt2 LostFocus|Arr0 GotFocus|Arr0 LostFocus|Arr1 GotFocus|Arr1 LostFocus|Last1 GotFocus|Last1 LostFocus|Form GotFocus|then none|then Pic1|Form LostFocus|Pic1 GotFocus|then Pic1|after it, Pic1|next, Pic1" },
        { true, false, "Dim c As Control", "Text1.SetFocus", "For Each c In Controls\nIf c.Name <> \"Timer1\" Then c.Enabled = False\nNext\nDoEvents\nText1.TabStop = False\nText1.Enabled = True\nLg \"then \" & Act\nText1.Enabled = False\nLg \"then \" & Act\nLast1.Enabled = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at Text1|Text1 LostFocus|Text2 GotFocus|Text2 LostFocus|In1 GotFocus|In1 LostFocus|Pic1 GotFocus|Pic1 LostFocus|Opt1 GotFocus|Opt1 LostFocus|Opt2 GotFocus|Opt2 LostFocus|Arr0 GotFocus|Arr0 LostFocus|Arr1 GotFocus|Arr1 LostFocus|Last1 GotFocus|Last1 LostFocus|Form GotFocus|then Text1|then none|then Last1|Form LostFocus|Text1 GotFocus|Text1 LostFocus|Form GotFocus|Form LostFocus|Last1 GotFocus|then Last1|after it, Last1|next, Last1" },
        { true, true, "Dim c As Control", "", "Lg \"then \" & Act\nText2.Visible = False\nText2.Enabled = True\nLg \"then \" & Act\nText2.Visible = True\nLg \"then \" & Act\nDoEvents\nLg \"then \" & Act", "at none|then none|then none|then Text2|Form LostFocus|Text2 GotFocus|then Text2|after it, Text2|next, Text2" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Programs))]
    public async Task The_focus_goes_where_VB6_sends_it(bool formEvents, bool startsDisabled, string setup, string focus, string code, string expected)
    {
        using var run = new Run(setup, focus, code, formEvents, startsDisabled);
        run.Call("Change");
        // A DoEvents gives the rest of the statements to a later turn.
        for (var waited = Stopwatch.StartNew(); run.Errors.Count == 0 && !run.Printed.Any(line => line.StartsWith("after it")) && waited.Elapsed < TimeSpan.FromSeconds(20);)
        {
            await Task.Delay(10);
            Run.Pump();
        }
        run.Call("NextEvent");
        run.Errors.Should().BeEmpty();
        string.Join("|", run.Printed).Should().Be(expected);
    }

    // What it's for: a button that disables itself in its own Click, and typing straight after.
    [AvaloniaFact]
    public void What_is_typed_after_a_button_disables_itself_reaches_the_next_box()
    {
        using var run = new Run("", "Last1.SetFocus", "Cmd1.Enabled = False");
        var button = run.Window.GetVisualDescendants().OfType<VBCommandButton>().Single();
        var at = button.TranslatePoint(new Point(20, 10), run.Window)!.Value;
        run.Window.MouseDown(at, MouseButton.Left);
        run.Window.MouseUp(at, MouseButton.Left);
        Run.Pump();
        run.Window.KeyTextInput("a");
        Run.Pump();
        run.Errors.Should().BeEmpty();
        run.Window.GetVisualDescendants().OfType<VBTextBox>().Single(box => VBProps.GetName(box) == "Text1").Text.Should().Be("a");
    }

    private sealed class Run : IDisposable
    {
        private readonly CancellationTokenSource cancel = new();
        public readonly VBFormRuntime Window;
        public readonly List<string> Printed = [];
        public readonly List<Exception> Errors = [];

        public Run(string setup, string focus, string code, bool formEvents = false, bool startsDisabled = false)
        {
            VBDebugConsole.Output += Print;
            VBWindowContext.Faulted += Faulted;
            VBWindowContext.RunTimeError += Faulted;
            VBWindowContext.CompileError += Faulted;
            var project = new ProjectDefinition(VBProjectType.EXE, "P");
            var form = new FormDeserializer().Deserialize(project, Source(setup, focus, code, formEvents, startsDisabled).ReplaceLineEndings("\r\n"), new Sink())!;
            project.AddForm(form);
            _ = VBLoader.RunForm(form, cancel.Token, out Window);
            Pump();
            Call("SetUp");
            Printed.Clear();
        }

        public void Call(string sub)
        {
            Window.Context.ExecuteSub(sub);
            Pump();
        }

        public static void Pump()
        {
            for (var i = 0; i < 6; i++)
                Dispatcher.UIThread.RunJobs();
        }

        private void Print(string line) => Printed.Add(line);
        private void Faulted(VBWindowContext context, Exception e) => Errors.Add(e);

        public void Dispose()
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Output -= Print;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }

    private static string Control(string type, string name, int tab, int top, string inner = "", int left = 120, string more = "") =>
        $"Begin VB.{type} {name}\nHeight = {(inner == "" ? 375 : 1500)}\nLeft = {left}\nTabIndex = {tab}\nTop = {top}\nWidth = {(inner == "" ? 1500 : 3000)}\n{more}{inner}End\n";

    // The tab order: Cmd1, Text1, Text2, Frame1 with In1 and In2, Pic1 with PIn1 and PIn2, Opt1, Opt2, Arr(0), Arr(1), Last1.
    private static string Source(string setup, string focus, string code, bool formEvents, bool startsDisabled)
    {
        var controls = Control("CommandButton", "Cmd1", 0, 120) + Control("TextBox", "Text1", 1, 600) + Control("TextBox", "Text2", 2, 1080)
            + Control("Frame", "Frame1", 3, 120, Control("TextBox", "In1", 4, 240) + Control("TextBox", "In2", 5, 720), 2400)
            + Control("PictureBox", "Pic1", 6, 1800, Control("TextBox", "PIn1", 7, 120) + Control("TextBox", "PIn2", 8, 600), 2400)
            + Control("OptionButton", "Opt1", 9, 1560) + Control("OptionButton", "Opt2", 10, 2040)
            + Control("TextBox", "Arr", 11, 2520, more: "Index = 0\n") + Control("TextBox", "Arr", 12, 3000, more: "Index = 1\n") + Control("TextBox", "Last1", 13, 3480);
        var events = string.Concat(new[] { "Cmd1", "Text1", "Text2", "In1", "In2", "Pic1", "PIn1", "PIn2", "Opt1", "Opt2", "Last1", "Arr" }.SelectMany(name =>
            new[] { "GotFocus", "LostFocus" }.Select(e => name == "Arr"
                ? $"Private Sub Arr_{e}(Index As Integer)\nLg \"Arr\" & Index & \" {e}\"\nEnd Sub\n"
                : $"Private Sub {name}_{e}()\nLg \"{name} {e}\"\nEnd Sub\n")));
        if (formEvents)
            events += "Private Sub Form_GotFocus()\nLg \"Form GotFocus\"\nEnd Sub\nPrivate Sub Form_LostFocus()\nLg \"Form LostFocus\"\nEnd Sub\n";
        if (startsDisabled)
            events += "Private Sub Form_Load()\nDim c As Control\nFor Each c In Controls\nc.Enabled = False\nNext\nEnd Sub\n";
        return $"""
            VERSION 5.00
            Begin VB.Form Form1
            ClientHeight = 4500
            ClientWidth = 6000
            {controls}End
            Attribute VB_Name = "Form1"
            Private Sub Lg(ByVal s As String)
            Debug.Print s
            End Sub
            Private Function Act() As String
            If Me.ActiveControl Is Nothing Then
            Act = "none"
            ElseIf Me.ActiveControl.Name = "Arr" Then
            Act = "Arr" & Me.ActiveControl.Index
            Else
            Act = Me.ActiveControl.Name
            End If
            End Function
            Public Sub SetUp()
            {setup}
            {focus}
            End Sub
            Public Sub Change()
            Dim c As Control
            Lg "at " & Act
            {code}
            Lg "after it, " & Act
            End Sub
            Public Sub NextEvent()
            Lg "next, " & Act
            End Sub
            Private Sub Cmd1_Click()
            Change
            End Sub
            {events}
            """;
    }
}
