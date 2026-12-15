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

    private static async Task Run(string declarations, string member, UserControlKeyTests.Library library)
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
            + UserControlKeyTests.Block("P.UserCtl1", "uc1", 0) + "End\nAttribute VB_Name = \"Form1\"\n",
            sink, extraComponents: components)!);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("""
            Sub Main()
                Load Form1
                Debug.Print Form1.uc1.ReadMember()
                Unload Form1
            End Sub
            """);
        project.AddModule(module);

        var program = new VBProgram(project, new VBWindowContext(library), null, VBLoader.OpenWindow);
        await VBLoader.RunSubMain(program, CancellationToken.None);
    }
}
