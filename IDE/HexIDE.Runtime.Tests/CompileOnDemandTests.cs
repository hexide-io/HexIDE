using HexIDE.IDE;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// #7204 and #833, docs/vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md.
public class CompileOnDemandTests : BaseVBTestFixture
{
    private const string BrokenSibling = """
        Sub Main()
            Good
            Bad
        End Sub
        Sub Good()
            Debug.Print "good"
        End Sub
        Sub Bad()
            Debug.Print "bad"
            End If
        End Sub
        """;

    private BasicInterpreter Build(string code, params (string Name, string Code)[] classes) =>
        new(new MockStdLib(debug), context, rootEnv, code, "Module1", null, classes,
            InterpreterModuleKind.Standard, null, null, null, compileOnDemand: true);

    private static async Task<VBCompileErrorException> CompileError(Func<Task> run) =>
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which;

    private static void Check(VBCompileErrorException error, string message, string module, int line)
    {
        error.Message.ReplaceLineEndings("\n").Should().Be($"Compile error:\n\n{message}");
        ErrorLocation.Of(error).Should().Be(new ErrorLocation(module, line));
    }

    [Theory]
    [InlineData(false, 10)]
    [InlineData(true, 11)]
    public async Task A_sibling_runs_before_a_broken_Sub_is_called(bool continued, int line)
    {
        var code = continued
            ? BrokenSibling.Replace("Sub Bad()", "Private Static Sub Bad( _\n    )").ReplaceLineEndings("\r\n")
            : BrokenSibling;
        var vb = Build(code);
        var error = await CompileError(() => vb.ExecuteSub("Main"));

        Check(error, "End If without block If", "Module1", line);
        error.Should().BeSameAs(vb.PrimaryModule.PrePass.Procedures["Bad"].DeferredCompileError);
        error.ParserDetail.Should().Contain($"line {line}:");
        AssertDebugLog(["good"]);
    }

    [Fact]
    public async Task An_argument_is_evaluated_once_before_the_error()
    {
        var vb = Build("""
            Sub Main()
                BadArg Side("x")
            End Sub
            Function Side(ByVal v As String) As String
                Debug.Print "arg " & v
                Side = v
            End Function
            Sub BadArg(ByVal v As String)
                End If
            End Sub
            """);

        Check(await CompileError(() => vb.ExecuteSub("Main")), "End If without block If", "Module1", 9);
        AssertDebugLog(["arg x"]);
    }

    [Fact]
    public async Task A_broken_procedure_reports_its_compile_error_before_binding_arguments()
    {
        var vb = Build("""
            Sub Main()
                Bad "abc"
            End Sub
            Sub Bad(ByVal n As Integer)
                End If
            End Sub
            """);

        Check(await CompileError(() => vb.ExecuteSub("Main")), "End If without block If", "Module1", 5);
    }

    // The message and its line are measured in /make, in
    // docs/vb6-fidelity-oracle/what-make-says-for-a-syntax-error-or-an-unbalanced-block.md.
    // The agreed isolation rule defers this shape; VB6 at F5 with an open If is unmeasured.
    [Fact]
    public async Task An_open_If_within_a_complete_extent_waits_for_the_call()
    {
        var vb = Build("""
            Sub A()
                Debug.Print "bad"
                If True Then
            End Sub
            Sub B()
                Debug.Print "good"
            End Sub
            Sub Main()
                B
                A
            End Sub
            """);

        Check(await CompileError(() => vb.ExecuteSub("Main")), "Block If without End If", "Module1", 4);
        AssertDebugLog(["good"]);
    }

    [Fact]
    public void An_open_If_with_no_procedure_end_fails_the_build()
    {
        var build = () => Build("""
            Sub A()
                Debug.Print "bad"
                If True Then
            Sub B()
                Debug.Print "good"
            End Sub
            """);

        Check(build.Should().Throw<VBCompileErrorException>().Which, "Syntax error", "Module1", 4);
    }

    // #4415, docs/vb6-fidelity-oracle/what-make-says-for-a-syntax-error-or-an-unbalanced-block.md.
    [Theory]
    [InlineData("End Sub\nSub A()\nEnd Sub", "Invalid outside procedure", 1)]
    [InlineData("Private Sub Foo(\nEnd Sub", "Expected: identifier", 1)]
    public void An_error_outside_a_body_fails_the_build(string code, string message, int line)
    {
        var build = () => Build(code);

        Check(build.Should().Throw<VBCompileErrorException>().Which, message, "Module1", line);
    }

    [Fact]
    public void A_second_declaration_instead_of_an_end_fails_the_build()
    {
        var build = () => Build("""
            Sub A()
                Debug.Print "bad"
            Sub B()
            End Sub
            """);

        Check(build.Should().Throw<VBCompileErrorException>().Which, "Syntax error", "Module1", 3);
    }

    [Fact]
    public void A_dialect_refusal_in_an_uncalled_procedure_fails_the_build()
    {
        var build = () => Build("Sub A()\n    x += 2\nEnd Sub");

        Check(build.Should().Throw<VBCompileErrorException>().Which,
            "+= isn't part of VB6, VBA or VBScript, so this interpreter doesn't run it.", "Module1", 2);
    }

    [Fact]
    public void Excessive_nesting_in_an_uncalled_procedure_fails_the_build()
    {
        var build = () => Build("Sub A()\n    x = " + new string('(', 10000) + "1" + new string(')', 10000) + "\nEnd Sub");

        var error = build.Should().Throw<VBCompileErrorException>().Which;
        error.Message.Should().Contain("Expression or block nesting too deep");
        ErrorLocation.Of(error).Should().Be(new ErrorLocation("Module1", 2));
    }

    [Fact]
    public async Task Two_broken_procedures_keep_their_own_errors_and_a_sibling_runs()
    {
        var vb = Build("""
            Sub First()
                End If
            End Sub
            Sub Good()
                Debug.Print "good"
            End Sub
            Sub Last()
                Next
            End Sub
            """);

        var first = await CompileError(() => vb.ExecuteSub("First"));
        Check(first, "End If without block If", "Module1", 2);
        await vb.ExecuteSub("Good");
        Check(await CompileError(() => vb.ExecuteSub("Last")), "Next without For", "Module1", 8);
        (await CompileError(() => vb.ExecuteSub("First"))).Should().BeSameAs(first);
        AssertDebugLog(["good"]);
    }

    // #7204 extends the procedure rule to Property accessors by design.
    [Fact]
    public async Task A_broken_Get_does_not_defer_the_Let_of_the_same_property()
    {
        var vb = Build("""
            Sub Main()
                Dim c As New Widget
                c.X = 1
                Debug.Print c.X
            End Sub
            """, ("Widget", """
            Public Property Get X() As Long
                End If
            End Property
            Public Property Let x(ByVal value As Long)
                Debug.Print "let"
            End Property
            """));

        Check(await CompileError(() => vb.ExecuteSub("Main")), "End If without block If", "Widget", 2);
        AssertDebugLog(["let"]);
    }

    [Fact]
    public async Task A_broken_default_Get_keeps_its_member_Attribute()
    {
        var vb = Build("""
            Sub Main()
                Dim c As New Widget
                Dim n As Long
                n = c
            End Sub
            """, ("Widget", """
            Public Property Get Value() As Long
            Attribute Value.VB_UserMemId = 0
                End If
            End Property
            """));

        Check(await CompileError(() => vb.ExecuteSub("Main")), "End If without block If", "Widget", 3);
    }

    [Fact]
    public async Task An_error_below_a_blanked_body_keeps_its_line()
    {
        var vb = Build("""
            Sub Bad()
                Debug.Print "bad"
                End If
            End Sub
            Sub Main()
                Dim d As Integer
                Debug.Print 1 \ d
            End Sub
            """);

        Func<Task> run = () => vb.ExecuteSub("Main");
        var error = (await run.Should().ThrowAsync<VBRunTimeException>()).Which;
        ErrorLocation.Of(error).Should().Be(new ErrorLocation("Module1", 7));
    }

    [Fact]
    public void The_existing_constructor_still_fails_the_build()
    {
        var build = () => new BasicInterpreter(new MockStdLib(debug), context, rootEnv, BrokenSibling);

        Check(build.Should().Throw<VBCompileErrorException>().Which, "End If without block If", "Module1", 10);
    }

    [Fact]
    public void A_misclassified_error_does_not_defer_a_procedure_that_parses_alone()
    {
        var vb = Build("");
        const string source = """
            Sub A()
                Debug.Print "a"
            End Sub
            Sub B()
                Debug.Print "b"
            End Sub
            """;

        vb.IsolateProcedure(source, 5, 5).Should().BeNull();
    }
}
