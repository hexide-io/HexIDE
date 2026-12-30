using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using static HexIDE.Runtime.Integration.Tests.Views.UserControlKeyTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A project's own control that paints itself with something HexIDE can't do yet stays unpainted, and its program goes on (#9245). HexIDE
/// 0.12.0 never raised Paint, so these programs ran there, and with the event they ended as their form showed.
/// </summary>
public class UserControlPaintStopsTests
{
    private const string Api = "Private Declare Function GetSysColor Lib \"user32\" (ByVal nIndex As Long) As Long\n";
    private const string CantCall = "Calling GetSysColor in user32 isn't implemented yet: HexIDE doesn't call native code (#6383)";
    private const string Unpainted = "HexIDE can't paint Dial yet, so it stays unpainted. Dial, line 12: ";   // its file's, as the code window counts

    /// <summary>A control that counts what its handler reaches, with a line in the middle that can stop it.</summary>
    private static string Control(string line, string handler = "UserControl_Paint") => Api
        + $"Public Painted As String\nPublic Able As Boolean\nPrivate Sub {handler}()\nPainted = Painted & \"a\"\n{line}\nPainted = Painted & \"b\"\nEnd Sub\n"
        + "Public Sub Again()\nUserControl.Refresh\nEnd Sub\n";

    private static string OnClick(string lines) => $"Private Sub Command1_Click()\n{lines}\nEnd Sub\n";

    /// <summary>A program whose form is up in a real window, where the first Paint comes, with what it and HexIDE wrote in the Immediate window.</summary>
    internal sealed class Shown : IDisposable
    {
        private readonly CancellationTokenSource cancel = new();
        private readonly VBFormRuntime window;
        public string Written = "";
        public readonly List<Exception> Faults = [];
        public readonly List<VBRunTimeException> RunTimeErrors = [];
        public string[] Said => [.. Written.Split("\r\n").Where(line => line.StartsWith("HexIDE", StringComparison.Ordinal))];

        public Shown(string formCode, string controlCode, bool plain = false, string? blocks = null)
            : this(Run.BuildForm("", formCode, controlCode, "", plain, blocks, "", null, "Dial", null, "VB.Form"))
        {
        }

        public Shown(FormDefinition form)
        {
            VBDebugConsole.Emit(new Vb6Value(""));   // on a new line, whatever the last test left
            VBDebugConsole.Written += OnWritten;
            VBWindowContext.Faulted += OnFaulted;
            VBWindowContext.RunTimeError += OnRunTimeError;
            _ = VBLoader.RunForm(form, cancel.Token, out window);
            Pump();
        }

        public void Click()
        {
            window.GetLogicalDescendants().OfType<VBCommandButton>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
        }

        private static void Pump()
        {
            for (var i = 0; i < 10; i++)
                Dispatcher.UIThread.RunJobs();
        }

        private void OnWritten(string text) => Written += text;
        private void OnFaulted(VBWindowContext context, Exception e) => Faults.Add(e);
        private void OnRunTimeError(VBWindowContext context, VBRunTimeException e) => RunTimeErrors.Add(e);

        public void Dispose()
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Written -= OnWritten;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            cancel.Dispose();
        }
    }

    [AvaloniaTheory]
    [InlineData("UserControl.Line (0, 0)-(ScaleWidth, 0), GetSysColor(16)", CantCall)]
    [InlineData("Dim h As Long: h = UserControl.hWnd", "hWnd")]   // once HexIDE answers it, another member that it doesn't
    public void A_control_whose_Paint_cant_be_done_stays_unpainted_and_the_program_goes_on(string line, string why)
    {
        using var shown = new Shown(OnClick("Debug.Print \"clicked \" & uc1.Painted"), Control(line));

        shown.Said.Should().ContainSingle().Which.Should().StartWith(Unpainted).And.Contain(why);
        shown.Faults.Should().BeEmpty();
        shown.RunTimeErrors.Should().BeEmpty();
        shown.Click();
        shown.Written.Should().Contain("clicked a").And.NotContain("ab", "the handler stopped there, and what it did before stays");
    }

    // Off Windows there's no user32, and the call is error 53, which a program can handle (#4820). On Windows HexIDE can't make the call,
    // and that isn't the program's to handle.
    [AvaloniaTheory]
    [InlineData("On Error Resume Next: ForeColor = GetSysColor(16): Painted = Painted & Err.Number", "")]
    [InlineData("On Error Resume Next: Shade: Painted = Painted & Err.Number", "Private Sub Shade()\nForeColor = GetSysColor(16)\nEnd Sub\n")]
    [InlineData("On Error GoTo No: ForeColor = GetSysColor(16)\nNo: Painted = Painted & Err.Number", "")]
    public void A_handler_that_takes_the_error_paints_on_where_there_is_one(string line, string more)
    {
        using var shown = new Shown(OnClick("Debug.Print \"clicked \" & uc1.Painted"), Control(line) + more);

        shown.Click();

        shown.Faults.Should().BeEmpty();
        shown.RunTimeErrors.Should().BeEmpty();
        if (OperatingSystem.IsWindows())
        {
            shown.Said.Should().ContainSingle().Which.Should().EndWith(CantCall);
            shown.Written.Should().EndWith("\r\nclicked a\r\n");
        }
        else
            shown.Written.Should().Be("clicked a53b\r\n");
    }

    [AvaloniaFact]
    public void It_is_said_once_for_each_class_of_control()
    {
        using var shown = new Shown(OnClick("Debug.Print Len(uc1.Painted) & Len(uc2.Painted) & Len(uc3.Painted): uc1.Again: uc2.Again\n"
                + "Debug.Print Len(uc1.Painted) & Len(uc2.Painted) & Len(uc3.Painted)"),
            Control("Painted = Painted & GetSysColor(16)"), plain: true, blocks: Block("P.Dial", "uc1", 1) + Block("P.Dial", "uc2", 2)
                + Block("P.Plain", "uc3", 3) + Block("VB.CommandButton", "Command1", 4));

        shown.Click();

        shown.Written.Should().Contain("111\r\n221\r\n", "a Refresh paints each again, and the code that asked for it goes on");
        shown.Faults.Should().BeEmpty();
        shown.Said.Select(said => said[..said.IndexOf(" yet", StringComparison.Ordinal)])
            .Should().BeEquivalentTo("HexIDE can't paint Dial", "HexIDE can't paint Plain");
    }

    // The next run of the same project says it again.
    [AvaloniaFact]
    public void Every_run_says_it()
    {
        var form = Run.BuildForm("", "", Control("Painted = GetSysColor(16)"), "", false, null, "", null, "Dial", null, "VB.Form");
        for (var i = 0; i < 2; i++)
        {
            using var shown = new Shown(form);
            shown.Said.Should().ContainSingle();
        }
    }

    [AvaloniaFact]
    public void It_is_said_on_a_line_of_its_own()
    {
        using var shown = new Shown(OnClick("uc1.Able = False\nDebug.Print \"open\";\nuc1.Again\nDebug.Print \"next\""),
            Control("If Not Able Then Painted = GetSysColor(16)") + "Private Sub UserControl_Initialize()\nAble = True\nEnd Sub\n");
        shown.Said.Should().BeEmpty();

        shown.Click();

        shown.Written.Should().Be($"open\r\n{Unpainted}{CantCall}\r\nnext\r\n");
    }

    [AvaloniaFact]
    public void It_paints_again_as_soon_as_its_Paint_can()
    {
        using var shown = new Shown(OnClick("uc1.Able = True\nuc1.Again\nDebug.Print uc1.Painted"), Control("If Not Able Then Painted = GetSysColor(16)"));

        shown.Click();

        shown.Written.Should().EndWith("\r\naab\r\n");
        shown.Faults.Should().BeEmpty();
    }

    // VB6 refuses what a run-time error says as well, so it's the program's.
    [AvaloniaFact]
    public void A_run_time_error_in_Paint_is_reported_as_in_any_event()
    {
        using var shown = new Shown("", Control("Err.Raise 5"));

        shown.RunTimeErrors.Should().NotBeEmpty().And.OnlyContain(error => error.Error.ErrNo == 5);
        shown.Faults.Should().BeEmpty();
        shown.Written.Should().BeEmpty();
    }

    // These ran in 0.12.0 too, and what they work out is more than a picture.
    [AvaloniaTheory]
    [InlineData("UserControl_Resize", "")]
    [InlineData("UserControl_Show", "")]
    [InlineData("", "Form_Paint")]
    public void Any_other_event_still_ends_the_program(string ofTheControl, string ofTheForm)
    {
        using var shown = new Shown(ofTheForm == "" ? "" : Api + $"Private Sub {ofTheForm}()\nMe.ForeColor = GetSysColor(16)\nEnd Sub\n",
            ofTheControl == "" ? "" : Control("Painted = GetSysColor(16)", ofTheControl));

        ItEnded(shown);
    }

    [AvaloniaFact]
    public void So_does_one_that_comes_up_inside_a_Paint()
    {
        using var shown = new Shown("", Control("If Not Able Then Able = True: UserControl.Width = 3000")
            + "Private Sub UserControl_Resize()\nIf Able Then Painted = GetSysColor(16)\nEnd Sub\n");

        ItEnded(shown);
    }

    // Off Windows it's a run-time error, as it is wherever nothing handles error 53.
    private static void ItEnded(Shown shown)
    {
        if (OperatingSystem.IsWindows())
            shown.Faults.Should().NotBeEmpty().And.AllBeOfType<NotImplementedException>();
        else
        {
            shown.RunTimeErrors.Should().NotBeEmpty().And.OnlyContain(error => error.Error.ErrNo == 53);
            shown.Faults.Should().BeEmpty();
        }
        shown.Written.Should().BeEmpty();
    }

    // After something HexIDE can't do nothing terminates any more, as the program is over. This one isn't.
    [AvaloniaFact]
    public void What_the_program_lets_go_of_afterwards_still_terminates()
    {
        var form = Run.BuildForm("", OnClick("Dim t As New Thing\nt.Name = \"x\"\nSet t = Nothing"), Control("Painted = GetSysColor(16)"),
            "", false, null, "", null, "Dial", null, "VB.Form");
        var thing = new ModuleDefinition(form.Owner, "Thing", ModuleKind.ClassModule);
        thing.UpdateCode("Public Name As String\r\nPrivate Sub Class_Terminate()\r\nDebug.Print \"gone \" & Name\r\nEnd Sub\r\n");
        form.Owner.AddModule(thing);
        using var shown = new Shown(form);
        shown.Said.Should().ContainSingle();

        shown.Click();

        shown.Written.Should().EndWith("\r\ngone x\r\n");
    }
}
