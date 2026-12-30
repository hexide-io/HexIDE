using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A made program's <c>Clipboard</c> and <c>Screen</c> came from the window of its first form, and a splash or login form's has closed by the time the main form
/// uses them. The program ended there then (#9253).
/// </summary>
public class ClipboardAfterTheFirstFormTests
{
    private const string Uses = "Clipboard.Clear: Clipboard.SetText \"put\": Debug.Print Clipboard.GetText & Clipboard.GetFormat(vbCFText) & (Screen.Width > 0)";

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    [AvaloniaTheory]
    // The first form never shows, or shows and goes later, before or after the other one is there.
    [InlineData("Form2.Show: Unload Me", "", Uses)]
    [InlineData("Load Form2: Unload Me: Form2.Show", "", Uses)]
    [InlineData("", "Form2.Show: Unload Me", Uses)]
    [InlineData("", "Load Form2: Unload Me: Form2.Show", Uses)]
    [InlineData("", "Unload Me: Form2.Show vbModal", Uses)]
    [InlineData("", "Me.Hide: Form2.Show vbModal: Unload Me", Uses)]
    // No form is on the screen then, so none is active.
    [InlineData("Load Form2: Unload Me", "", Uses)]
    [InlineData("", "Load Form2: Unload Me", Uses)]
    [InlineData("", "Form2.Show: Unload Me", "Me.Hide: " + Uses)]
    // No form is loaded any more, and the handler still runs.
    [InlineData("", "Form2.Show: Unload Me", "Unload Me: " + Uses)]
    [InlineData("", "Form2.Show: Unload Me", "Unload Me: DoEvents: " + Uses)]
    [InlineData("", "Unload Me: Form2.Show vbModal: " + Uses, "Unload Me")]
    public async Task They_work_once_the_first_form_has_gone(string firstLoad, string firstTimer, string mainTimer)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        Form("Form1", firstLoad, firstTimer);
        Form("Form2", "", mainTimer);
        project.StartupForm = project.Forms[0];
        List<string> log = [];
        List<Window> opened = [];
        void Faulted(VBWindowContext _, Exception error) => log.Add(error.Message);
        VBDebugConsole.Output += log.Add;
        VBWindowContext.Faulted += Faulted;
        using var watch = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => opened.Add(window));
        using var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunMadeProgram(project, cancel.Token, out _);
            // Timers tick only while the dispatcher itself runs.
            for (var waited = Stopwatch.StartNew(); log.Count == 0 && waited.Elapsed < TimeSpan.FromSeconds(20);)
                await Task.Delay(10);
            log.Should().Equal("putTrueTrue");
        }
        finally
        {
            VBDebugConsole.Output -= log.Add;
            VBWindowContext.Faulted -= Faulted;
            cancel.Cancel();
            OptionTabStopTests.Pump();
            foreach (var window in opened)
                window.Close();
            var clean = new Window();
            await clean.Clipboard!.ClearAsync();
            clean.Close();
        }

        void Form(string name, string load, string timer) => project.AddForm(new FormDeserializer().Deserialize(project,
            ($"VERSION 5.00\nBegin VB.Form {name}\nBegin VB.Timer Timer1\nInterval = 20\nEnd\nEnd\nAttribute VB_Name = \"{name}\"\nPrivate Sub Form_Load()\n{load}\nEnd Sub\n"
             + $"Private Sub Timer1_Timer()\nTimer1.Enabled = False\n{timer}\nEnd Sub\n").ReplaceLineEndings("\r\n"), new Sink())!);
    }
}
