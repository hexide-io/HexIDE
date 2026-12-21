using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

public class UnreadLibraryCallTests : BaseVBTestFixture
{
    private const string Dao = @"Reference=*\G{00025E01-0000-0000-C000-000000000046}#5.0#0#dao360.dll#Microsoft DAO 3.6 Object Library";

    // #7132 records OpenDatabase in projects that reference DAO and specifies the refusal while it is unread.
    [Theory]
    [InlineData("Set db = OpenDatabase(\"x\")")]
    [InlineData("OpenDatabase \"x\"")]
    [InlineData("Call OpenDatabase(\"x\")")]
    public async Task UnqualifiedCall_WithDaoReference_RefusesWithoutResuming(string call)
    {
        var run = () => RunProject(Dao, call);

        await run.Should().ThrowAsync<NotImplementedException>()
            .WithMessage("OpenDatabase isn't defined in the project; it may come from a referenced library HexIDE can't read (#7120)");
        AssertDebugLog([new Vb6Value("before")]);
    }

    [Theory]
    [InlineData("", "Set db = OpenDatabase(\"x\")")]
    [InlineData("", "OpenDatabase \"x\"")]
    [InlineData("", "Call OpenDatabase(\"x\")")]
    [InlineData(@"Reference=*\G{00020430-0000-0000-C000-000000000046}#2.0#0#stdole2.tlb#OLE Automation", "Set db = OpenDatabase(\"x\")")]
    [InlineData(Dao, "Call Project1.OpenDatabase(\"x\")")]
    public async Task CallOutsideUnreadLibraryLookup_KeepsCompileError(string reference, string call)
    {
        var run = () => RunProject(reference, call);

        await run.Should().ThrowAsync<VBSubOrFunctionNotDefinedException>()
            .WithMessage("*Sub or Function not defined (OpenDatabase)*");
        AssertDebugLog([new Vb6Value("before")]);
    }

    [Fact]
    public async Task KnownIntrinsic_WithDaoReference_KeepsItsOwnDiagnostic()
    {
        var run = () => RunProject(Dao, "Set db = GetObject(\"x\")");

        await run.Should().ThrowAsync<VBSubOrFunctionNotDefinedException>()
            .WithMessage("*Sub or Function not defined (GetObject)*");
    }

    private async Task RunProject(string reference, string call)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-unread-library-");
        try
        {
            var path = Path.Combine(directory.FullName, "Project1.vbp");
            await File.WriteAllTextAsync(path, $"Type=Exe\r\n{reference}\r\nName=\"Project1\"\r\n",
                TestContext.Current.CancellationToken);
            var sink = new Sink();
            var project = (await new ProjectLoader().LoadAsync(path, sink)).Project;
            sink.Errors.Should().BeEmpty();
            var interpreter = new BasicInterpreter(new MockStdLib(debug, written, dialogs, SettingsStore), context, rootEnv, $"""
                Sub Main()
                    Dim db As Object
                    On Error Resume Next
                    Debug.Print "before"
                    {call}
                    Debug.Print "after"
                End Sub
                """);
            VBLoader.DescribeProject(interpreter, project);
            await interpreter.RunStartupSubMain();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }
}
