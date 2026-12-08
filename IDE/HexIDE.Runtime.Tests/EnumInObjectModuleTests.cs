using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Measured with vb6.exe SP6 /make, native and p-code, in #6510 and
// docs/vb6-fidelity-oracle/what-an-enum-members-value-and-a-types-bounds-may-name.md.
public class EnumInObjectModuleTests : BaseVBTestFixture
{
    private const string EnumFromProject = "Enum E\nM = K\nEnd Enum\n";
    private const string ProjectConst = "Public Const K = 5\n";
    private const string Report = "Public Sub Report()\nDebug.Print M, TypeName(M)\nEnd Sub\n";
    private const string OneInstance = "Dim obj As Class1\nSet obj = New Class1\nobj.Report\n";

    [Theory]
    [InlineData("P1", "K", "Private Const K = 5\n", "")]
    [InlineData("P2", "Module2.K", "", ProjectConst)]
    [InlineData("P3", "K", "", ProjectConst)]
    [InlineData("P4", "O.K", "", "Public Enum O\nK = 5\nEnd Enum\n")]
    public async Task Class_enum_reads_project_value(string row, string expression, string before, string other)
    {
        await RunModulesAndClasses(OneInstance, [("Module2", other)],
            [("Class1", before + $"Enum E\nM = {expression}\nEnd Enum\n" + Report)]);
        debug.Should().Equal([new Vb6Value(5L), new Vb6Value("Long")], row);
    }

    [Theory]
    [InlineData("FP1", "K", "Private Const K = 5\n", "")]
    [InlineData("FP2", "Module2.K", "", ProjectConst)]
    [InlineData("FP3", "K", "", ProjectConst)]
    [InlineData("FP4", "O.K", "", "Public Enum O\nK = 5\nEnd Enum\n")]
    public async Task Form_enum_reads_project_value(string row, string expression, string before, string other)
    {
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv,
            before + $"Enum E\nM = {expression}\nEnd Enum\n" + Report,
            primaryName: "Form1", primaryKind: InterpreterModuleKind.Form, additionalModules: [("Module2", other)]);
        var form = vb.NewFormInstance(vb.PrimaryModule);
        await vb.RunFormDeclarations(form);
        await vb.RunProcedure(form.ClassDef, form.ClassDef.PrePass.Procedures["Report"], [],
            form.InstanceEnv, Vb6Value.NewObject(form));
        debug.Should().Equal([new Vb6Value(5L), new Vb6Value("Long")], row);
    }

    [Theory]
    [InlineData("R1", "", "M", 5L)]
    [InlineData("R2", "", "E.M", 5L)]
    [InlineData("R3", "Const C = M + 1\n", "C", 6L)]
    public async Task Standard_module_reads_class_enum_without_instance(string row, string declaration, string expression, long expected)
    {
        await RunModulesAndClasses(declaration + $"Sub Main()\nDebug.Print {expression}, TypeName({expression})\nEnd Sub\nMain\n",
            [("Module2", ProjectConst)], [("Class1", EnumFromProject)]);
        debug.Should().Equal([new Vb6Value(expected), new Vb6Value("Long")], row);
    }

    [Fact]
    public async Task R4_Class_enum_sizes_module_array_without_instance()
    {
        await RunModulesAndClasses("Dim d(M) As Long\nSub Main()\nDebug.Print LBound(d), UBound(d), TypeName(M)\nEnd Sub\nMain\n",
            [("Module2", ProjectConst)], [("Class1", EnumFromProject)]);
        AssertDebugLog([new Vb6Value(0L), new Vb6Value(5L), new Vb6Value("Long")]);
    }

    [Theory]
    [InlineData("R5", "", "M", 5L)]
    [InlineData("FR2", "", "E.M", 5L)]
    [InlineData("FR3", "Const C = M + 1\n", "C", 6L)]
    public async Task Standard_module_reads_form_enum_without_instance(string row, string declaration, string expression, long expected)
    {
        await RunStandardModuleBesideForm(declaration + $"Sub Report()\nDebug.Print {expression}, TypeName({expression})\nEnd Sub\n");
        debug.Should().Equal([new Vb6Value(expected), new Vb6Value("Long")], row);
    }

    [Fact]
    public async Task FR4_Form_enum_sizes_module_array_without_instance()
    {
        await RunStandardModuleBesideForm("Dim d(M) As Long\nSub Report()\nDebug.Print LBound(d), UBound(d), TypeName(M)\nEnd Sub\n");
        AssertDebugLog([new Vb6Value(0L), new Vb6Value(5L), new Vb6Value("Long")]);
    }

    private async Task RunStandardModuleBesideForm(string source)
    {
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, EnumFromProject,
            primaryName: "Form1", primaryKind: InterpreterModuleKind.Form,
            additionalModules: [("Module1", source), ("Module2", ProjectConst)]);
        await vb.RunModuleDeclarations();
        vb.Modules.TryGet("Module1", out var reader).Should().BeTrue();
        await vb.RunProcedure(reader, reader.PrePass.Procedures["Report"], []);
    }

    [Fact]
    public async Task R6_Standard_module_reads_class_enums_project_value_without_instance()
    {
        await RunModulesAndClasses("Sub Main()\nDebug.Print M, TypeName(M)\nEnd Sub\nMain\n",
            [("Module2", "Public Const vbRed = 3\n")], [("Class1", "Enum E\nM = vbRed\nEnd Enum\n")]);
        AssertDebugLog([new Vb6Value(3L), new Vb6Value("Long")]);
    }

    [Fact]
    public async Task R7_Two_instances_and_the_standard_module_read_the_same_value()
    {
        await RunModulesAndClasses(OneInstance + "Dim other As Class1\nSet other = New Class1\nother.Report\nDebug.Print M, TypeName(M)\n",
            [("Module2", ProjectConst)], [("Class1", EnumFromProject + Report)]);
        AssertDebugLog([new Vb6Value(5L), new Vb6Value("Long"), new Vb6Value(5L), new Vb6Value("Long"),
            new Vb6Value(5L), new Vb6Value("Long")]);
    }

    [Fact]
    public async Task Host_can_create_a_class_before_program_start()
    {
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, "", additionalModules: [("Module2", ProjectConst)],
            classModules: [("Class1", EnumFromProject + Report)]);
        var obj = await vb.NewObject("Class1");
        await vb.RunProcedure(obj.ClassDef, obj.ClassDef.PrePass.Procedures["Report"], [], obj.InstanceEnv, Vb6Value.NewObject(obj));
        AssertDebugLog([new Vb6Value(5L), new Vb6Value("Long")]);
    }
}
