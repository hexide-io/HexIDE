using System.IO;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 /make, native and p-code: https://github.com/hexide-io/HexIDE/pull/7009.
// The round 2 decision in #6864 applies the same lookup to locals and module-level variables.
public class StdoleReferenceTests : BaseVBTestFixture
{
    public static TheoryData<string?, string, string, bool> Declarations(bool referencesStdole) => new()
    {
        { null, "OLE_COLOR", "Long", referencesStdole },
        { null, "OLE_HANDLE", "Long", referencesStdole },
        { null, "Picture", "Nothing", referencesStdole },
        { null, "StdPicture", "Nothing", referencesStdole },
        { null, "IPictureDisp", "Nothing", referencesStdole },
        { null, "Font", "Nothing", referencesStdole },
        { null, "IFontDisp", "Nothing", referencesStdole },
        { null, "StdFont", "Nothing", referencesStdole },
        { null, "stdole.StdPicture", "Nothing", referencesStdole },
        { null, "StDoLe.sTdPiCtUrE", "Nothing", referencesStdole },
        { "Private", "StdFont", "Nothing", referencesStdole },
        { "Public", "OLE_HANDLE", "Long", referencesStdole },
        { "Dim", "Picture", "Nothing", referencesStdole },
    };

    [Theory]
    [MemberData(nameof(Declarations), false)]
    [MemberData(nameof(Declarations), true)]
    public async Task A_stdole_variable_needs_the_reference(string? moduleDeclaration, string type, string valueType,
        bool referencesStdole)
    {
        var interpreter = Create(Program(moduleDeclaration, type), referencesStdole);
        if (referencesStdole)
        {
            await interpreter.Execute();
            AssertDebugLog([valueType]);
            return;
        }

        var run = interpreter.Execute;
        await run.Should().ThrowAsync<VBCompileErrorException>()
            .WithMessage("*User-defined type not defined: " + type.Split('.')[^1]);
    }

    private static string Program(string? moduleDeclaration, string type) => moduleDeclaration is null ? $"""
        Sub Main()
            Dim value As {type}
            Debug.Print TypeName(value)
        End Sub
        Main
        """ : $"""
        {moduleDeclaration} value As {type}
        Sub Main()
            Debug.Print TypeName(value)
        End Sub
        Main
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoadPicture_is_available_either_way(bool referencesStdole)
    {
        await Create("""
            Sub Main()
                Dim o As Object
                Set o = LoadPicture()
                Debug.Print TypeName(o) & " " & o.Type
            End Sub
            Main
            """, referencesStdole).Execute();

        AssertDebugLog(["Picture 0"]);
    }

    [Fact]
    public async Task Out_of_scope_type_spellings_and_fields_keep_their_existing_behavior()
    {
        await Create("""
            Private Type Swatch
                Shade As OLE_COLOR
            End Type
            Sub Main()
                Dim x As OLE_XPOS_PIXELS
                Dim s As Swatch
                Dim p As Project1.Picture
                Debug.Print TypeName(x)
                Debug.Print TypeName(s.Shade)
                Debug.Print TypeName(p)
            End Sub
            Main
            """, referencesStdole: false).Execute();

        AssertDebugLog(["Long", "Long", "Nothing"]);
    }

    [Fact]
    public async Task OLE_COLOR_runs_when_no_project_is_described()
    {
        await Run(Program(null, "OLE_COLOR"));

        AssertDebugLog(["Long"]);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(@"Reference=*\G{00020430-0000-0000-c000-000000000046}#2.0#0#stdole2.tlb#OLE Automation", true)]
    [InlineData(@"Reference=*\G{420B2830-E718-11CF-893D-00A0C9054228}#1.0#0#scrrun.dll#Scripting", false)]
    public async Task A_vbp_supplies_its_reference_list(string reference, bool expectedStdole)
    {
        var dir = Directory.CreateTempSubdirectory("hexide-stdole-");
        try
        {
            var path = Path.Combine(dir.FullName, "Project1.vbp");
            await File.WriteAllTextAsync(path, $"Type=Exe\r\n{reference}\r\nName=\"Project1\"\r\n",
                TestContext.Current.CancellationToken);
            var sink = new Sink();
            var project = (await new ProjectLoader().LoadAsync(path, sink)).Project;
            var interpreter = Create(Program(null, "Picture"), referencesStdole: !expectedStdole);

            VBLoader.DescribeProject(interpreter, project);

            sink.Errors.Should().BeEmpty();
            interpreter.ReferencesStdole.Should().Be(expectedStdole);
            project.ReferencesRead.Should().BeTrue();
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_project_built_in_code_keeps_stdole_available()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var interpreter = Create(Program(null, "OLE_COLOR"), referencesStdole: true);

        VBLoader.DescribeProject(interpreter, project);
        await interpreter.Execute();

        project.ReferencesRead.Should().BeFalse();
        interpreter.ReferencesStdole.Should().BeTrue();
        AssertDebugLog(["Long"]);
    }

    private BasicInterpreter Create(string code, bool referencesStdole) =>
        new(new MockStdLib(debug, written, dialogs, SettingsStore), context, rootEnv, code)
        {
            ReferencesStdole = referencesStdole
        };

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }
}
