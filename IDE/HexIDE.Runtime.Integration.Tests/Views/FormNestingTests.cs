using System.Threading;
using Avalonia.Threading;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Runtime.Tests;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 keeps level 24, depth 25 counting the form: docs/vb6-fidelity-oracle/how-deep-controls-nest-in-a-form.md (#6004).
public class FormNestingTests
{
    // #5937: use ControlPositionTests' runtime route. Avalonia owns this dispatcher thread,
    // so its stack size cannot be selected with new Thread as in the reader/writer test.
    [AvaloniaFact]
    public void Depth_25_spawns_the_deepest_PictureBox_at_run_time()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var sink = Substitute.For<IDeserializeErrorSink>();
        var form = new FormDeserializer().Deserialize(project, NestedPictureBoxForm.Source(25)
            + "Private Sub Form_Load()\r\nDebug.Print Picture25.Name\r\nEnd Sub\r\n", sink);
        form.Should().NotBeNull();
        project.AddForm(form!);
        var printed = new List<string>();
        var errors = new List<Exception>();
        void OnFaulted(VBWindowContext _, Exception error) => errors.Add(error);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException error) => errors.Add(error);
        void OnCompileError(VBWindowContext _, VBCompileErrorException error) => errors.Add(error);
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        try
        {
            VBLoader.RunForm(form!, CancellationToken.None, out var window);
            try
            {
                Dispatcher.UIThread.RunJobs();
                errors.Should().BeEmpty();
                printed.Should().Equal("Picture25");
            }
            finally { window.Close(); }
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        }
    }
}
