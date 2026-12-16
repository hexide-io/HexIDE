using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// #7130, oracle PR #7174: VB6 SP6 native and p-code agreed on each row.
public class UserControlEnumTests
{
    private const string ConstEnum = """
        Private Const K1 = 4
        Private Const K2 = 8
        Public Enum UcE
            eOne = K1
            eBoth = K1 Or K2
            eNext
        End Enum
        """;

    private const string PrivateEnum = """
        Private Enum UcP
            pA = 1
            pB = 2
            pC = pA Or pB
            pD = UcP.pA Or UcP.pB
        End Enum
        """;

    private const string BracketedEnum = """
        Private Enum eWhen
            [First] = 1 ' first flag
            [Second] = 2 ' second flag
            [Both] = First Or Second
            [Both2] = [First] Or [Second]
            [Both3] = eWhen.First Or eWhen.Second
        End Enum
        """;

    private const string ProjectConst = "Public Const KB As Long = &H8";

    private const string ProjectNames = ProjectConst + "\nPublic Enum OtherEnum\nM2 = 2\nEnd Enum";

    private const string MixedEnum = """
        Private Const K As Long = &H4
        Private Enum E
            eA = K
            eB
            [Br One] = K
            [Br Two]
            eC = KB
            [Br Three] = KB
        End Enum
        """;

    [AvaloniaTheory]
    [InlineData(ConstEnum, "eOne", 4L)]
    [InlineData(ConstEnum, "eBoth", 12L)]
    [InlineData(ConstEnum, "eNext", 13L)]
    [InlineData(PrivateEnum, "pC", 3L)]
    [InlineData(PrivateEnum, "pD", 3L)]
    [InlineData(BracketedEnum, "Both", 3L)]
    [InlineData(BracketedEnum, "eWhen.Both", 3L)]
    [InlineData(BracketedEnum, "[Both2]", 3L)]
    [InlineData(BracketedEnum, "Both3", 3L)]
    public async Task SubMain_reads_the_enum_through_a_placed_control(string declarations, string member, long expected)
    {
        var library = new UserControlKeyTests.Library();
        await Run(declarations, member, library);

        library.Printed.Should().ContainSingle().Which.Should().Be(new Vb6Value(expected));
    }

    // #7208, oracle PR #7206: VB6 SP6 native and p-code read these values through the placed control.
    [AvaloniaTheory]
    [InlineData("eA", 4L)]
    [InlineData("eB", 5L)]
    [InlineData("[Br One]", 4L)]
    [InlineData("[Br Two]", 5L)]
    [InlineData("eC", 8L)]
    [InlineData("[Br Three]", 8L)]
    public async Task SubMain_reads_the_measured_mixed_enum(string member, long expected)
    {
        var library = new UserControlKeyTests.Library();
        await Run(MixedEnum, member, library, ProjectConst);

        library.Printed.Should().ContainSingle().Which.Should().Be(new Vb6Value(expected));
    }

    [AvaloniaTheory]
    [InlineData("eC", "KB", 8L)]
    [InlineData("[Br Three]", "KB", 8L)]
    // Inferred from probe qp's measured `Module1.KB Or K`, 12, below.
    [InlineData("eC", "KB Or K", 12L)]
    public async Task The_first_deferred_member_can_read_a_bare_project_const(string member, string expression, long expected)
    {
        var library = new UserControlKeyTests.Library();
        await Run($"""
            Private Const K As Long = &H4
            Private Enum E
                {member} = {expression}
            End Enum
            """, member, library, ProjectConst);

        library.Printed.Should().ContainSingle().Which.Should().Be(new Vb6Value(expected));
    }

    // Oracle PR #7218, probe qp (2026-12-16), VB6 SP6 native and p-code: one Enum in the control, `eD = Module1.KB` first, then
    // `eA = K` and the rest. Each value is a Long. Here each is read both as the Enum's first member and after `eA = K`.
    [AvaloniaTheory]
    [InlineData("eD", "Module1.KB", 8L, "")]
    [InlineData("eD", "Module1.KB", 8L, "eA = K")]
    [InlineData("eE", "P.KB", 8L, "")]
    [InlineData("eE", "P.KB", 8L, "eA = K")]
    [InlineData("eF", "M2", 2L, "")]
    [InlineData("eF", "M2", 2L, "eA = K")]
    [InlineData("eG", "OtherEnum.M2", 2L, "")]
    [InlineData("eG", "OtherEnum.M2", 2L, "eA = K")]
    [InlineData("eH", "Module1.M2", 2L, "")]
    [InlineData("eH", "Module1.M2", 2L, "eA = K")]
    [InlineData("eI", "P.Module1.KB", 8L, "")]
    [InlineData("eI", "P.Module1.KB", 8L, "eA = K")]
    [InlineData("eJ", "Module1.KB Or K", 12L, "")]
    [InlineData("eJ", "Module1.KB Or K", 12L, "eA = K")]
    public async Task Another_modules_public_names_read_bare_or_qualified(string member, string expression, long expected,
        string precedingMember)
    {
        var library = new UserControlKeyTests.Library();
        await Run($"""
            Private Const K As Long = &H4
            Private Enum E
                {precedingMember}
                {member} = {expression}
            End Enum
            """, member, library, ProjectNames);

        library.Printed.Should().ContainSingle().Which.Should().Be(new Vb6Value(expected));
    }

    // #4914, oracle PR #7224 (2026-12-16): VB6 SP6 native and p-code read these Long values through the placed control.
    [AvaloniaTheory]
    [InlineData("U1", "M", "vbRed", 3L, "", null, "Private Const vbRed As Long = 3")]
    [InlineData("U1", "M", "vbRed", 3L, "eA = K", null, "Private Const vbRed As Long = 3")]
    [InlineData("U2", "N", "vbBlue", 16711680L, "", null, "Private Const vbRed As Long = 3")]
    [InlineData("U2", "N", "vbBlue", 16711680L, "eA = K", null, "Private Const vbRed As Long = 3")]
    [InlineData("U3", "M", "vbRed", 3L, "", "Module1", "Public Const vbRed As Long = 3")]
    [InlineData("U3", "M", "vbRed", 3L, "eA = K", "Module1", "Public Const vbRed As Long = 3")]
    [InlineData("U4", "G", "vbGreen", 5L, "", "Module2", "Public Enum O\nvbGreen = 5\nEnd Enum")]
    [InlineData("U4", "G", "vbGreen", 5L, "eA = K", "Module2", "Public Enum O\nvbGreen = 5\nEnd Enum")]
    [InlineData("U5", "B", "ColorConstants.vbBlue", 4L, "", "Module2", "Public Enum ColorConstants\nvbBlue = 4\nEnd Enum")]
    [InlineData("U5", "B", "ColorConstants.vbBlue", 4L, "eA = K", "Module2", "Public Enum ColorConstants\nvbBlue = 4\nEnd Enum")]
    [InlineData("U6", "D", "VbCompareMethod.vbDatabaseCompare", 7L, "", "VbCompareMethod", "Public Const vbDatabaseCompare As Long = 7")]
    [InlineData("U6", "D", "VbCompareMethod.vbDatabaseCompare", 7L, "eA = K", "VbCompareMethod", "Public Const vbDatabaseCompare As Long = 7")]
    // Inferred from U1, whose Const is As Long: the untyped Const of the refusal test this replaced.
    [InlineData("U1, untyped Const", "M", "vbRed", 3L, "", null, "Private Const vbRed = 3")]
    public async Task A_library_name_the_project_also_declares_reads_VB6s_value(string row, string member, string expression,
        long expected, string precedingMember, string? moduleName, string declarations)
    {
        var library = new UserControlKeyTests.Library();
        await Run($"""
            {(moduleName is null ? declarations : "")}
            Private Const K As Long = &H4
            Private Enum E
                {precedingMember}
                {member} = {expression}
            End Enum
            """, member, library, moduleDeclarations: moduleName == "Module1" ? declarations : "",
            additionalModules: moduleName is null or "Module1" ? [] : [(moduleName, declarations)]);

        library.Printed.Should().ContainSingle().Which.Should().Be(new Vb6Value(expected), row);
    }

    // Unmeasured: the walk refuses a form's or a class's Private Const by name, as it does for a class's Enum.
    [AvaloniaTheory]
    [InlineData("Form1.KF")]
    [InlineData("Class1.KC")]
    public async Task An_object_modules_private_const_is_refused(string expression)
    {
        var library = new UserControlKeyTests.Library();
        var run = () => Run($"Private Enum E\neD = {expression}\nEnd Enum", "eD", library,
            formDeclarations: "Private Const KF = 4", classDeclarations: "Private Const KC = 4");

        (await run.Should().ThrowAsync<NotImplementedException>()).Which.Message.Should()
            .Be($"Enum member eD reads {expression}, which HexIDE does not read in a module-level Const or array bound.");
        library.Printed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task A_public_variable_is_not_a_constant_expression()
    {
        var library = new UserControlKeyTests.Library();
        var run = () => Run("Private Enum E\neE = PV\nEnd Enum", "eE", library, "Public PV As Long");

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should()
            .Contain("Constant expression required");
        library.Printed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task An_enum_member_cannot_read_a_later_const()
    {
        var library = new UserControlKeyTests.Library();
        var run = () => Run("""
            Public Enum UcE
                eLater = K3
            End Enum
            Private Const K3 = 16
            """, "eLater", library);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should()
            .Contain("Constant expression required (Enum UcE, member 'eLater': 'K3')");
        library.Printed.Should().BeEmpty();
    }

    private static async Task Run(string declarations, string member, UserControlKeyTests.Library library,
        string moduleDeclarations = "", string formDeclarations = "", string classDeclarations = "",
        params (string Name, string Declarations)[] additionalModules)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var deserializer = new FormDeserializer();
        var sink = new UserControlKeyTests.Sink();
        var control = new ModuleDefinition(project, "UserCtl1", ModuleKind.UserControl);
        control.UpdateFormPart(deserializer.Deserialize(project,
            "VERSION 5.00\nBegin VB.UserControl UserCtl1\nClientWidth = 1200\nEnd\nAttribute VB_Name = \"UserCtl1\"\n", sink)!);
        control.UpdateCode($"""
            Attribute VB_Name = "UserCtl1"
            Option Explicit
            {declarations}
            Public Function ReadMember() As Variant
                ReadMember = {member}
            End Function
            """);
        project.AddModule(control);
        var components = new Dictionary<string, ComponentBaseClass>();
        components.Add("P.UserCtl1", UserControlComponentClass.ForModule("P.UserCtl1", control.FormPart!, components));
        project.AddForm(deserializer.Deserialize(project,
            "VERSION 5.00\nBegin VB.Form Form1\nClientWidth = 6000\nClientHeight = 4000\n"
            + UserControlKeyTests.Block("P.UserCtl1", "uc1", 0) + "End\nAttribute VB_Name = \"Form1\"\n"
            + formDeclarations,
            sink, extraComponents: components)!);
        if (classDeclarations.Length != 0)
        {
            var cls = new ModuleDefinition(project, "Class1", ModuleKind.ClassModule);
            cls.UpdateCode(classDeclarations);
            project.AddModule(cls);
        }
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode($"""
            {moduleDeclarations}
            Sub Main()
                Load Form1
                Debug.Print Form1.uc1.ReadMember()
                Unload Form1
            End Sub
            """);
        project.AddModule(module);
        foreach (var (name, source) in additionalModules)
        {
            var additionalModule = new ModuleDefinition(project, name, ModuleKind.StandardModule);
            additionalModule.UpdateCode(source);
            project.AddModule(additionalModule);
        }

        var program = new VBProgram(project, new VBWindowContext(library), null, VBLoader.OpenWindow);
        await VBLoader.RunSubMain(program, CancellationToken.None);
    }
}
