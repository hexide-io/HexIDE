using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Debugging;

/// <summary>
/// A program ended while one of its forms is loading is over, and says nothing: the statement that wanted the form goes no further.
/// </summary>
public class EndWhileAFormLoadsTests
{
    private sealed class Sink : IDeserializeErrorSink { public void LogError(string message) => throw new Exception(message); }

    private static readonly string[] Ways =
    [
        "Form2.Show", "Form2.Show vbModal", "Form2.Visible = True", "Form2.Caption = \"x\"", "Load Form2", "Debug.Print Form2.Command1.Caption",
        "Dim f As New Form2: f.Show", "Dim o As Object: Set o = New Form2: o.Show", "With Form2: .Show: End With",
    ];

    public static TheoryData<string, string, string, bool> Cases()
    {
        var cases = new TheoryData<string, string, string, bool>();
        foreach (var way in Ways)
            foreach (var handler in new[] { "Form_Initialize", "Form_Load" })
                foreach (var from in new[] { "Main", "Click" })
                    foreach (var paused in new[] { true, false })
                        cases.Add(way, handler, from, paused);
        return cases;
    }

    // Paused, and ended from the IDE, or by an End of its own.
    [AvaloniaTheory]
    [MemberData(nameof(Cases))]
    public async Task Nothing_more_happens(string way, string handler, string from, bool paused)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode($"Sub Main()\r\n{(from == "Main" ? way.Replace(": ", "\r\n") + "\r\nDebug.Print \"after\"" : "Form1.Show")}\r\nEnd Sub\r\n");
        project.AddModule(module);
        foreach (var (name, code) in new[]
        {
            ("Form1", $"Private Sub Command1_Click()\n{way.Replace(": ", "\n")}\nDebug.Print \"after\"\nEnd Sub\n"),
            ("Form2", $"Private Sub {handler}()\nDebug.Print \"loading\"\n{(paused ? "Stop" : "End")}\nDebug.Print \"more\"\nEnd Sub\n"),
        })
            project.AddForm(new FormDeserializer().Deserialize(project,
                ($"VERSION 5.00\nBegin VB.Form {name}\n   Caption = \"{name}\"\n   ClientHeight = 3000\n   ClientWidth = 4000\n   Begin VB.CommandButton Command1\n"
                 + $"      Caption = \"go\"\n      Height = 400\n      Left = 100\n      TabIndex = 0\n      Top = 100\n      Width = 1000\n   End\nEnd\nAttribute VB_Name = \"{name}\"\n{code}")
                .ReplaceLineEndings("\r\n"), new Sink())!);

        var opened = new List<VBFormRuntime>();
        using var watch = Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((w, _) => opened.Add(w));
        var printed = new List<string>();
        void Print(string text) => printed.Add(text);
        VBDebugConsole.Output += Print;
        var icon = VBLoader.DefaultFormIcon;
        try
        {
            var debug = new DebugController();
            debug.Reset();
            var host = Substitute.For<IProgramHost>();
            host.NotImplementedYet.Returns("Not implemented: {0}");
            var start = new InterpreterRunEngine(new RunEngineServices(host, Substitute.For<IProgramDialogWindows>(), () => false, () => false), debug).Prepare(project);
            start.Failure.Should().BeNull();
            var ended = start.Run!.RunToEndAsync();
            if (from == "Click")
            {
                await WaitUntil(() => opened.Any(w => w is { Title: "Form1", IsVisible: true }), "the form shows");
                opened.Single().GetLogicalDescendants().OfType<VBCommandButton>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            if (paused)
            {
                await WaitUntil(() => debug.State == DebugState.Paused, "it pauses");
                start.Run.End();
            }

            var failure = await ended.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            for (var i = 0; i < 5; i++)
                await Task.Delay(10, TestContext.Current.CancellationToken);

            (failure?.Text).Should().BeNull();
            printed.Should().Equal("loading");
            opened.Should().NotContain(w => w.IsVisible);
        }
        finally
        {
            VBDebugConsole.Output -= Print;
            VBLoader.DefaultFormIcon = icon;
        }
    }

    // The startup form's own: "If App.PrevInstance Then End" in Form_Load is the commonest End there is.
    [AvaloniaTheory]
    [InlineData("Form_Load", false, false)]
    [InlineData("Form_Load", false, true)]
    [InlineData("Form_Load", true, false)]
    [InlineData("Form_Initialize", false, false)]
    [InlineData("Form_Initialize", false, true)]
    [InlineData("Form_Initialize", true, false)]
    public async Task Nor_when_it_is_the_startup_form(string handler, bool paused, bool made)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project,
            ($"VERSION 5.00\nBegin VB.Form Form2\n   Caption = \"Form2\"\n   ClientHeight = 3000\n   ClientWidth = 4000\nEnd\nAttribute VB_Name = \"Form2\"\n"
             + $"Private Sub {handler}()\nDebug.Print \"loading\"\n{(paused ? "Stop" : "If Not App.PrevInstance Then End")}\nDebug.Print \"more\"\nEnd Sub\n"
             + "Private Sub Form_Activate()\nDebug.Print \"active\"\nEnd Sub\n").ReplaceLineEndings("\r\n"), new Sink())!);
        project.StartupForm = project.Forms.Single();
        var opened = new List<VBFormRuntime>();
        using var watch = Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((w, _) => opened.Add(w));
        var printed = new List<string>();
        void Print(string text) => printed.Add(text);
        VBDebugConsole.Output += Print;
        var icon = VBLoader.DefaultFormIcon;
        try
        {
            var debug = new DebugController();
            debug.Reset();
            string? failed = null;
            if (made)
                await VBLoader.RunMadeProgram(project, TestContext.Current.CancellationToken, out _, debug).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            else
            {
                var host = Substitute.For<IProgramHost>();
                host.NotImplementedYet.Returns("Not implemented: {0}");
                var start = new InterpreterRunEngine(new RunEngineServices(host, Substitute.For<IProgramDialogWindows>(), () => false, () => false), debug).Prepare(project);
                start.Failure.Should().BeNull();
                var ended = start.Run!.RunToEndAsync();
                if (paused)
                {
                    await WaitUntil(() => debug.State == DebugState.Paused, "it pauses");
                    start.Run.End();
                }
                failed = (await ended.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken))?.Text;
            }
            for (var i = 0; i < 5; i++)
                await Task.Delay(10, TestContext.Current.CancellationToken);

            failed.Should().BeNull();
            printed.Should().Equal("loading");
            opened.Should().NotContain(w => w.IsVisible);
        }
        finally
        {
            VBDebugConsole.Output -= Print;
            VBLoader.DefaultFormIcon = icon;
        }
    }

    private static async Task WaitUntil(Func<bool> ready, string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (!ready() && DateTime.UtcNow < deadline)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        ready().Should().BeTrue(what);
    }
}
