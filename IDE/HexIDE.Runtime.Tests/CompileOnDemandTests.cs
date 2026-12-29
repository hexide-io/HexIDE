using HexIDE.IDE;
using HexIDE.Runtime.Debugging;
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
        error.Should().BeSameAs(vb.PrimaryModule.PrePass.Procedures["Bad"].DeferredCompile?.Error);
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

    // The rebuild contracts are from #7312. Compile-on-demand resume was measured in case C of the oracle above.
    [Fact]
    public async Task The_fixed_body_hoists_its_own_typed_local()
    {
        const string source = """
            Sub Main()
                Bad
            End Sub
            Sub Bad()
                Debug.Print TypeName(x)
                End If
            End Sub
            """;
        var vb = Build(source);
        var edit = source.Replace("End If", "Dim x As Integer\n    x = 40000");

        await ResumeWithEdit(vb, "Module1", source, edit, afterRun: async run =>
        {
            AssertDebugLog(["Integer"]);
            var error = (await run.Should().ThrowAsync<VBRunTimeException>()).Which;
            error.Error.ErrNo.Should().Be(6);
        });
    }

    [Fact]
    public async Task The_fixed_procedure_keeps_the_modules_DefType_signature()
    {
        const string source = """
            DefInt A-Z
            Sub Main()
                BadArg "5"
            End Sub
            Sub BadArg(ByVal v)
                Debug.Print TypeName(v)
                End If
            End Sub
            """;
        await ResumeWithEdit(Build(source), "Module1", source, source.Replace("End If", ""));

        AssertDebugLog(["Integer"]);
    }

    [Fact]
    public async Task A_fixed_procedures_sibling_keeps_its_Static()
    {
        const string source = """
            Sub Main()
                Counter
                Bad
                Counter
            End Sub
            Sub Counter()
                Static n As Integer
                n = n + 1
                Debug.Print n
            End Sub
            Sub Bad()
                End If
            End Sub
            """;
        await ResumeWithEdit(Build(source), "Module1", source, source.Replace("End If", ""));

        AssertDebugLog([1, 2]);
    }

    [Fact]
    public async Task A_rebuilt_class_method_is_shared_by_its_instances()
    {
        const string widget = """
            Sub Bad()
                Debug.Print "bad"
                End If
            End Sub
            """;
        var vb = Build("""
            Sub Main()
                Dim first As New Widget
                Dim second As New Widget
                first.Bad
                second.Bad
            End Sub
            """, ("Widget", widget));
        await ResumeWithEdit(vb, "Widget", widget, widget.Replace("End If", ""));

        AssertDebugLog(["bad", "bad"]);
    }

    [Fact]
    public async Task A_rebuilt_Property_Let_runs_on_both_assignments_and_keeps_its_Get()
    {
        const string widget = """
            Public Property Get X() As String
                X = "get"
            End Property
            Public Property Let X(ByVal value As Long)
                Debug.Print value
                End If
            End Property
            """;
        var vb = Build("""
            Sub Main()
                Dim c As New Widget
                c.X = 1
                c.X = 2
                Debug.Print c.X
            End Sub
            """, ("Widget", widget));
        await ResumeWithEdit(vb, "Widget", widget, widget.Replace("End If", ""));

        AssertDebugLog([new Vb6Value(1L), new Vb6Value(2L), "get"]);
    }

    // The existing build checks are measured in the oracle's a-name-declared-twice.md and issues #988, #5064 and #6602.
    [Theory]
    [InlineData("Dim a: Dim a", "Duplicate declaration in current scope")]
    [InlineData("Exit", "Syntax error")]
    [InlineData("Again: Debug.Print 1\nAgain: Debug.Print 2", "Duplicate declaration in current scope")]
    [InlineData("Access", "Syntax error")]
    [InlineData("Dim argument", "Duplicate declaration in current scope")]
    [InlineData("Dim Bad", "Duplicate declaration in current scope")]
    public async Task A_rebuild_uses_the_existing_compile_checks(string body, string message)
    {
        const string source = """
            Sub Main()
                Bad 1
            End Sub
            Function Bad(ByVal argument As Long) As Long
                End If
            End Function
            """;
        var edit = source.Replace("End If", body);
        var errorLine = 5 + body.Count(c => c == '\n');
        await ResumeWithEdit(Build(source), "Module1", source, edit, nextError: (message, errorLine));
        AssertDebugLog([]);
    }

    [Theory]
    [InlineData("ByVal v As Long", "ByVal v As Integer", "The edit changes text or line positions outside the deferred procedure's body.")]
    [InlineData("Attribute Bad.VB_Description = \"kept\"", "Attribute Bad.VB_Description = \"changed\"",
        "The edit changes an attribute of the deferred procedure.")]
    public async Task A_fix_must_keep_its_continued_header_and_member_attributes(string before, string after, string reason)
    {
        const string source = """
            Sub Main()
                Bad 1
            End Sub
            Sub Bad( _
                ByVal v As Long)
            Attribute Bad.VB_Description = "kept"
                End If
            End Sub
            """;
        var edit = source.Replace(before, after).Replace("End If", "");
        await ResumeWithEdit(Build(source), "Module1", source, edit, nextError: ("End If without block If", 7),
            refusalReason: reason);
        AssertDebugLog([]);
    }

    [Fact]
    public async Task A_fix_cannot_change_which_code_is_active_outside_its_body()
    {
        const string source = """
            Sub Main()
                Bad
                Other
            End Sub
            Sub Bad()
            #Const Changed = False
                End If
            End Sub
            #If Changed Then
            Sub Other()
                Debug.Print "changed"
            End Sub
            #Else
            Sub Other()
                Debug.Print "old"
            End Sub
            #End If
            """;
        var edit = source.Replace("Changed = False", "Changed = True").Replace("    End If", "");
        await ResumeWithEdit(Build(source), "Module1", source, edit, nextError: ("End If without block If", 7),
            refusalReason: "The edit changes which code is active outside the deferred procedure's body.",
            checkStops: (first, next) =>
            {
                first.EditableLines.Should().Be(new EditableLineRange(6, 7, false));
                next?.EditableLines.Should().Be(first.EditableLines);
            });
        AssertDebugLog([]);
    }

    [Fact]
    public async Task A_host_debug_gate_can_resume_a_fixed_deferred_procedure()
    {
        var source = BrokenSibling;
        var gate = Substitute.For<IDebugGate>();
        gate.CompileHaltHost.Returns((Func<VBCompileErrorException, Task<bool>>)(_ => Task.FromResult(true)));
        var halts = 0;
        gate.HaltOnCompileErrorAsync(Arg.Any<VBCompileErrorException>(), 8, "Module1", Arg.Any<IDebugFrame>(),
            Arg.Any<EditableLineRange?>()).Returns(_ =>
        {
            source = BrokenSibling.Replace("End If", "");
            return new ValueTask<bool>(++halts == 1);
        });
        var vb = Build(source);
        vb.ModuleText = _ => source;
        vb.DebugController = gate;

        await vb.RunStartupSubMain().Guarded();

        halts.Should().Be(1);
        AssertDebugLog(["good", "bad"]);
    }

    [Fact]
    public async Task Undoing_a_refused_fix_restores_the_original_compile_error()
    {
        var source = BrokenSibling;
        var errors = new List<VBCompileErrorException>();
        var secondDialog = new TaskCompletionSource<VBCompileErrorException>(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstStop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refusals = new List<ResumeRefusal>();
        var debugger = new DebugController
        {
            CompileHaltHost = error =>
            {
                errors.Add(error);
                if (errors.Count == 2)
                    secondDialog.TrySetResult(error);
                return Task.FromResult(true);
            },
        };
        debugger.Stopped += _ => firstStop.TrySetResult();
        debugger.ResumeRefused += refusals.Add;
        var vb = Build(source);
        vb.ModuleText = _ => source;
        vb.DebugController = debugger;
        var run = vb.RunStartupSubMain();
        try
        {
            await firstStop.Task.Guarded();
            source = BrokenSibling.Replace("End If", "Loop");
            debugger.Continue();
            refusals.Should().ContainSingle().Which.Reason.Should().Contain("Loop without Do");

            source = BrokenSibling;
            debugger.Continue();

            var afterUndo = await secondDialog.Task.Guarded();
            afterUndo.Message.Should().Contain("End If without block If");
            afterUndo.Should().BeSameAs(errors[0]);
        }
        finally
        {
            debugger.Stop();
            try { await run.Guarded(); }
            catch (StopExecutionSignal) { }
        }
    }

    // A Run To Cursor whose resume is refused never ran, so its target is dropped: the next Continue doesn't stop
    // there (#7615).
    [Fact]
    public async Task A_refused_Run_To_Cursor_leaves_no_target_for_the_next_resume()
    {
        const string original = """
            Sub Main()
                Bad
                Debug.Print "after"
            End Sub
            Sub Bad()
                Debug.Print "bad"
                End If
            End Sub
            """;
        var source = original;
        var stops = new List<StoppedInfo>();
        var firstStop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var laterStop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refusals = 0;
        var debugger = new DebugController { CompileHaltHost = _ => Task.FromResult(true) };
        debugger.ResumeRefused += _ => refusals++;
        debugger.Stopped += stop =>
        {
            stops.Add(stop);
            (stops.Count == 1 ? firstStop : laterStop).TrySetResult();
        };
        var vb = Build(source);
        vb.ModuleText = _ => source;
        vb.DebugController = debugger;
        var run = vb.RunStartupSubMain();
        try
        {
            await firstStop.Task.Guarded();
            source = original.Replace("End If", "Loop");
            debugger.RunToCursor("Module1", 3);
            debugger.Continue();
            refusals.Should().Be(1);

            source = original.Replace("End If", "");
            debugger.Continue();
            (await Task.WhenAny(run, laterStop.Task).Guarded()).Should().BeSameAs(run,
                $"the refused Run To Cursor's target must not stop the next resume; stops were {string.Join(", ", stops)}");
            await run.Guarded();
            AssertDebugLog(["bad", "after"]);
        }
        finally
        {
            debugger.Stop();
            try { await run.Guarded(); }
            catch (StopExecutionSignal) { }
        }
    }

    [Fact]
    public async Task A_refused_fix_keeps_the_first_stop()
    {
        var source = BrokenSibling;
        var errors = new List<string>();
        var stops = new List<StoppedInfo>();
        var firstStop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refused = new List<ResumeRefusal>();
        var debugger = new DebugController
        {
            CompileHaltHost = error =>
            {
                errors.Add(error.Message.ReplaceLineEndings(" "));
                return Task.FromResult(true);
            },
        };
        debugger.ResumeRefused += refused.Add;
        debugger.Stopped += stop =>
        {
            stops.Add(stop);
            firstStop.TrySetResult();
        };
        var vb = Build(source);
        vb.ModuleText = _ => source;
        vb.DebugController = debugger;
        var run = vb.RunStartupSubMain();
        try
        {
            await firstStop.Task.Guarded();
            source = BrokenSibling.Replace("End If", "Loop");
            debugger.Continue();

            stops.Should().ContainSingle($"the first stop should stay visible; compile dialogs were {string.Join(" / ", errors)}");
            errors.Should().Equal("Compile error:  End If without block If");
            var refusal = refused.Should().ContainSingle().Which;
            refusal.Reason.ReplaceLineEndings("\n").Should().Be("Compile error:\n\nLoop without Do");
            refusal.Module.Should().Be("Module1");
            refusal.Line.Should().Be(8);
            debugger.CurrentStop.Should().Be(stops[0]);
            debugger.State.Should().Be(DebugState.Paused);
            run.IsCompleted.Should().BeFalse();

            source = BrokenSibling.Replace("End If", "");
            debugger.Continue();
            await run.Guarded();
            AssertDebugLog(["good", "bad"]);
        }
        finally
        {
            debugger.Stop();
            try { await run.Guarded(); }
            catch (StopExecutionSignal) { }
        }
    }

    // The leading-tab literal probe measured two spaces: https://github.com/hexide-io/HexIDE/pull/7716
    [Fact]
    public async Task Tabs_in_a_reparsed_body_use_the_physical_column()
    {
        var edit = BrokenSibling.Replace("    End If", "\ts = \"a\tb\"\n    Debug.Print s", StringComparison.Ordinal);

        await ResumeWithEdit(Build(BrokenSibling), "Module1", BrokenSibling, edit);

        AssertDebugLog(["good", "bad", "a  b"]);
    }

    [Fact]
    public async Task With_no_text_host_the_same_compile_error_halts_again()
    {
        await ResumeWithEdit(Build(BrokenSibling), "Module1", BrokenSibling, BrokenSibling.Replace("End If", ""),
            nextError: ("End If without block If", 10), hosted: false,
            checkStops: (first, next) =>
            {
                first.EditableLines.Should().BeNull();
                next?.EditableLines.Should().BeNull();
            });
        AssertDebugLog(["good"]);
    }

    [Theory]
    [InlineData(5, true, false)]
    [InlineData(6, true, true)]
    [InlineData(7, false, true)]
    [InlineData(8, false, false)]
    public async Task The_editable_range_follows_the_edges_of_a_continued_declaration(int changedLine,
        bool errorIsFirst, bool accepted)
    {
        var lines = new[]
        {
            "Sub Main()", "    Bad 1", "End Sub", "Sub Bad( _", "    ByVal v As Long)",
            errorIsFirst ? "    End If" : "    Debug.Print \"fixed\"",
            errorIsFirst ? "    Debug.Print \"fixed\"" : "    End If",
            "End Sub",
        };
        var source = string.Join("\n", lines);
        lines[errorIsFirst ? 5 : 6] = "";
        lines[changedLine - 1] += " ' x";
        await ResumeWithEdit(Build(source), "Module1", source, string.Join("\n", lines),
            nextError: accepted ? null : ("End If without block If", errorIsFirst ? 6 : 7),
            refusalReason: accepted ? null : "The edit changes text or line positions outside the deferred procedure's body.",
            checkStops: (first, next) =>
            {
                first.EditableLines.Should().Be(new EditableLineRange(6, 7, true));
                if (!accepted)
                    next?.EditableLines.Should().BeNull();
            });
        AssertDebugLog(accepted ? ["fixed"] : []);
    }

    [Fact]
    public async Task A_still_broken_edit_updates_the_range_to_its_current_line_count()
    {
        var edit = BrokenSibling.Replace("End If", "Loop\n    x = 1");
        await ResumeWithEdit(Build(BrokenSibling), "Module1", BrokenSibling, edit, nextError: ("Loop without Do", 10),
            checkStops: (first, next) =>
            {
                first.EditableLines.Should().Be(new EditableLineRange(9, 10, true));
                next?.EditableLines.Should().Be(new EditableLineRange(9, 11, true));
            });
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("\nSub Later()\nEnd Sub", false)]
    [InlineData("\nPrivate Declare Sub Later Lib \"later.dll\" ()", false)]
    public async Task The_range_allows_line_count_changes_only_below_all_other_callable_declarations(
        string following, bool mayChange)
    {
        var source = BrokenSibling + following;
        await ResumeWithEdit(Build(source), "Module1", source, source, nextError: ("End If without block If", 10),
            checkStops: (first, next) =>
            {
                first.EditableLines.Should().Be(new EditableLineRange(9, 10, mayChange));
                next?.EditableLines.Should().Be(first.EditableLines);
            });
    }

    [Theory]
    [InlineData("Err.Raise 5")]
    [InlineData("NoSuchSub")]
    public async Task Breakpoints_steps_and_statement_error_halts_have_no_editable_range(string statement)
    {
        var source = $$"""
            Sub Main()
                Debug.Print "first"
                Debug.Print "second"
                {{statement}}
            End Sub
            """;
        var debugger = new DebugController
        {
            CompileHaltHost = _ => Task.FromResult(true),
            HaltHost = _ => Task.FromResult(true),
            ErrorTrapping = ErrorTrapping.BreakOnAllErrors,
        };
        var vb = Build(source);
        vb.DebugController = debugger;
        vb.ModuleText = _ => source;
        debugger.SetBreakpoints("Module1", [2]);
        var stopped = new TaskCompletionSource<StoppedInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        debugger.Stopped += info => stopped.TrySetResult(info);
        var run = vb.RunStartupSubMain();
        try
        {
            await CheckStop(StopReason.Breakpoint);
            debugger.StepInto();
            await CheckStop(StopReason.Step);
            debugger.Continue();
            await CheckStop(StopReason.RuntimeError);
        }
        finally
        {
            debugger.Stop();
            try { await run.Guarded(); }
            catch (StopExecutionSignal) { }
        }

        async Task CheckStop(StopReason reason)
        {
            var info = await stopped.Task.Guarded();
            info.Reason.Should().Be(reason);
            info.EditableLines.Should().BeNull();
            stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    private static async Task ResumeWithEdit(BasicInterpreter vb, string module, string source, string edit,
        (string Message, int Line)? nextError = null, Func<Func<Task>, Task>? afterRun = null, bool hosted = true,
        Action<StoppedInfo, StoppedInfo?>? checkStops = null, string? refusalReason = null)
    {
        var originalSource = source;
        var errors = new List<VBCompileErrorException>();
        var debugger = new DebugController
        {
            TimeSliceMs = -1,
            CompileHaltHost = error =>
            {
                errors.Add(error);
                return Task.FromResult(true);
            }
        };
        vb.DebugController = debugger;
        if (hosted)
            vb.ModuleText = name => name == module ? source : null;

        var stop = NextStop();
        var refusal = new TaskCompletionSource<ResumeRefusal>(TaskCreationOptions.RunContinuationsAsynchronously);
        debugger.ResumeRefused += detail => refusal.TrySetResult(detail);
        var run = vb.RunStartupSubMain();
        try
        {
            var stopped = await stop.Guarded();
            stopped.Reason.Should().Be(StopReason.RuntimeError);
            stopped.Module.Should().Be(module);
            errors.Should().ContainSingle();
            var resumedStop = NextStop();
            source = edit;
            debugger.Continue();
            var result = await Task.WhenAny(run, resumedStop, refusal.Task).Guarded();
            if (nextError is { } expected)
            {
                if (!hosted || source == originalSource)
                {
                    result.Should().BeSameAs(resumedStop);
                    errors.Should().HaveCount(2);
                    Check(errors[1], expected.Message, module, expected.Line);
                    errors[1].Should().BeSameAs(errors[0]);
                    checkStops?.Invoke(stopped, await resumedStop);
                    return;
                }
                result.Should().BeSameAs(refusal.Task, "the failed rebuild must report a refusal without a second stop");
                errors.Should().ContainSingle("only the original compile error opens a dialog");
                var replied = await refusal.Task;
                replied.Reason.ReplaceLineEndings("\n").Should().Be(refusalReason ?? $"Compile error:\n\n{expected.Message}");
                replied.Module.Should().Be(module);
                replied.Line.Should().Be(stopped.Line);
                debugger.State.Should().Be(DebugState.Paused);
                stopped.TakesEditsOnResume.Should().BeFalse();
                var currentError = vb.PrimaryModule.PrePass.Procedures["Bad"].DeferredCompile!.Error;
                Check(currentError, expected.Message, module, expected.Line);
                checkStops?.Invoke(stopped, debugger.CurrentStop);
            }
            else
            {
                result.Should().BeSameAs(run, "the fixed body should run without a refusal or another compile halt");
                errors.Should().ContainSingle();
                checkStops?.Invoke(stopped, null);
                if (afterRun is null)
                    await run;
                else
                    await afterRun(() => run);
            }
        }
        finally
        {
            if (!run.IsCompleted)
            {
                debugger.Stop();
                try { await run.Guarded(); }
                catch (StopExecutionSignal) { }
            }
        }

        Task<StoppedInfo> NextStop()
        {
            var pending = new TaskCompletionSource<StoppedInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Stopped(StoppedInfo info) { debugger.Stopped -= Stopped; pending.TrySetResult(info); }
            debugger.Stopped += Stopped;
            return pending.Task;
        }
    }

    // A line that calls one of VB6's statements with the wrong arguments parses, since the program may have a procedure of the name (#8845). It
    // waits for its procedure's call all the same.
    [Theory]
    [InlineData("Kill \"a\", 5", "Wrong number of arguments or invalid property assignment")]
    [InlineData("Load", "Argument not optional")]
    [InlineData("SaveSetting \"a\", \"b\", \"c\"", "Argument not optional")]
    [InlineData("Beep 1, 2", "Wrong number of arguments or invalid property assignment")]
    [InlineData("Access", "Syntax error")]
    public async Task A_statement_with_the_wrong_arguments_waits_for_the_call(string statement, string message)
    {
        var code = $"""
            Sub Main()
                Debug.Print "ran"
                Bad
            End Sub
            Sub Bad()
                Debug.Print "in it"
                {statement}
                {statement}
            End Sub
            """;
        var vb = Build(code);

        vb.DeferredProcedures.Should().ContainSingle().Which.Member.Should().Be("Bad");
        var error = await CompileError(() => vb.ExecuteSub("Main"));
        Check(error, message, "Module1", 7);
        ErrorPlace.Of(error)!.Value.Procedure.Should().Be("Bad");
        AssertDebugLog(["ran"]);
        var whole = () => new BasicInterpreter(new MockStdLib(debug), context, rootEnv, code, "Module1", null, null);
        whole.Should().Throw<VBCompileErrorException>().WithMessage("Compile error:\n\n" + message);
    }

    [Theory]
    [InlineData("Get", "Debug.Print CStr(c.P)")]
    [InlineData("Let", "c.P = 1")]
    [InlineData("Set", "Set c.P = c")]
    public async Task In_a_property_it_waits_for_that_accessor(string accessor, string use)
    {
        string Body(string of) => of == accessor ? "Kill \"a\", 5" : "Debug.Print \"fine\"";
        var vb = Build($"Sub Main()\nDim c As New C1\nDebug.Print \"ran\"\n{use}\nEnd Sub",
            ("C1", $"Property Get P()\n{Body("Get")}\nEnd Property\nProperty Let P(v)\n{Body("Let")}\nEnd Property\nProperty Set P(v)\n{Body("Set")}\nEnd Property"));

        vb.DeferredProcedures.Should().ContainSingle().Which.Member.Should().Be($"P({accessor})");
        Check(await CompileError(() => vb.ExecuteSub("Main")), "Wrong number of arguments or invalid property assignment", "C1", accessor switch { "Get" => 2, "Let" => 5, _ => 8 });
        AssertDebugLog(["ran"]);
    }
}
