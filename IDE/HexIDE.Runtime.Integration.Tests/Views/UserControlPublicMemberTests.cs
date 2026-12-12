using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

public partial class UserControlKeyTests
{
    // #6555, oracle PR #6559: vb6.exe SP6, native and p-code.
    private const string PublicMemberCode = """
        Private m_Shade As Long
        Private m_Enabled As Boolean
        Public Count As Long

        Private Sub UserControl_Initialize()
            m_Enabled = True
        End Sub

        Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
            m_Shade = PropBag.ReadProperty("Shade", 0)
        End Sub

        Private Sub UserControl_WriteProperties(PropBag As PropertyBag)
            PropBag.WriteProperty "Shade", m_Shade, 0
        End Sub

        Public Property Get Shade() As Long
            Shade = m_Shade
        End Property

        Public Property Let Shade(ByVal value As Long)
            m_Shade = value
            PropertyChanged "Shade"
        End Property

        Public Property Get Enabled() As Boolean
            Enabled = m_Enabled
        End Property

        Public Property Let Enabled(ByVal value As Boolean)
            m_Enabled = value
        End Property

        Public Function Twice(ByVal n As Long) As Long
            Twice = n * 2
        End Function

        Public Sub Hello()
            Debug.Print m_Shade
        End Sub

        Private Function Hidden() As Long
            Hidden = 1
        End Function

        Friend Function Fr() As Long
            Fr = 2
        End Function

        Public Property Get Boom5() As Long
            Err.Raise 5
        End Property

        Public Property Get BoomObj() As Long
            Err.Raise vbObjectError + 513, , "boom"
        End Property
        """;

    private static Run PublicMemberRun(string body, string? blocks = null, int savedShade = 4) => new("",
        formCode: "Private Sub Form_Load()\n" + body + "\nEnd Sub\n", controlCode: PublicMemberCode,
        blocks: blocks ?? (Block("P.Dial", "uc1", 0, extra: $"Shade = {savedShade}") + Block("P.Dial", "uc2", 1, extra: "Shade = 9")));

    [AvaloniaFact] // M1
    public void Placed_controls_read_their_own_saved_properties_in_Load()
    {
        using var run = PublicMemberRun("Debug.Print uc1.Shade\nDebug.Print uc2.Shade");
        run.Lib.Printed.Should().Equal(new Vb6Value(4L), new Vb6Value(9L));
    }

    [AvaloniaFact] // M2
    public void Placed_control_function_takes_arguments_and_returns_a_value()
    {
        using var run = PublicMemberRun("Debug.Print uc1.Twice(2)");
        run.Lib.Printed.Should().Equal(new Vb6Value(4L));
    }

    [AvaloniaTheory] // M3
    [InlineData("uc1.Hello")]
    [InlineData("Call uc1.Hello()")]
    public void Placed_control_sub_runs_on_its_instance(string statement)
    {
        using var run = PublicMemberRun(statement);
        run.Lib.Printed.Should().Equal(new Vb6Value(4L));
    }

    [AvaloniaFact] // M4
    public void Placed_control_property_assignment_changes_only_that_instance()
    {
        using var run = PublicMemberRun("uc1.Shade = 5\nDebug.Print uc1.Shade\nDebug.Print uc2.Shade");
        run.CompileErrors.Should().BeEmpty();
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(5L), new Vb6Value(9L));
    }

    // #4741, a-usercontrols-own-propertybag.md: neither the bare calls nor Unload raised WriteProperties.
    // #6555 round 2 applies the same rule to the qualified call and the explicit Call syntax.
    [AvaloniaTheory]
    [InlineData("PropertyChanged")]
    [InlineData("UserControl.PropertyChanged")]
    [InlineData("UserControl.PropertyChanged \"Shade\"")]
    [InlineData("Call propertychanged(\"Shade\")")]
    public async Task PropertyChanged_returns_without_raising_WriteProperties_even_on_unload(string statement)
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 0), controlCode: $$"""
            Public Sub Change()
                {{statement}}
                Debug.Print "changed"
            End Sub

            Private Sub UserControl_WriteProperties(PropBag As PropertyBag)
                Debug.Print "write"
            End Sub
            """, formCode: """
            Private Sub Form_Load()
                uc1.Change
                Debug.Print "loaded"
            End Sub

            Private Sub Form_Unload(Cancel As Integer)
                Debug.Print "unloaded"
            End Sub
            """);
        run.CompileErrors.Should().BeEmpty();
        run.Faults.Should().BeEmpty();
        (await run.Context.UnloadAsync(1)).Should().BeTrue();
        run.Lib.Printed.Should().Equal(new Vb6Value("changed"), new Vb6Value("loaded"), new Vb6Value("unloaded"));
    }

    // #6555 round 2 requires argument evaluation and leaves an unknown property name as a no-op.
    [AvaloniaTheory]
    [InlineData("PropertyChanged")]
    [InlineData("UserControl.PropertyChanged")]
    public void PropertyChanged_evaluates_its_argument_in_a_UserControl_event(string method)
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 0), controlCode: $$"""
            Private Sub UserControl_Initialize()
                {{method}} PropertyName()
                Debug.Print "initialized"
            End Sub

            Private Function PropertyName() As String
                Debug.Print "argument"
                PropertyName = "Nope"
            End Function
            """);
        run.Lib.Printed.Should().Equal(new Vb6Value("argument"), new Vb6Value("initialized"));
    }

    [AvaloniaTheory]
    [InlineData("PropertyChanged \"Shade\"")]
    [InlineData("Call PropertyChanged(\"Shade\")")]
    public void PropertyChanged_in_a_form_keeps_the_undefined_procedure_error(string statement)
    {
        using var run = PublicMemberRun(statement);
        run.CompileErrors.Should().ContainSingle().Which.Should().BeOfType<VBSubOrFunctionNotDefinedException>();
    }

    [AvaloniaFact] // M5
    public void Placed_control_public_field_is_writable_and_per_instance()
    {
        using var run = PublicMemberRun("uc1.Count = 3\nDebug.Print uc1.Count\nDebug.Print uc2.Count");
        run.Lib.Printed.Should().Equal(new Vb6Value(3L), new Vb6Value(0L));
    }

    [AvaloniaFact] // M6
    public void Placed_control_can_define_its_own_Enabled()
    {
        using var run = PublicMemberRun("Debug.Print uc1.Enabled\nuc1.Enabled = False\nDebug.Print uc1.Enabled");
        run.Lib.Printed.Should().Equal(new Vb6Value(true), new Vb6Value(false));
    }

    [AvaloniaFact] // M7
    public void Object_alias_can_read_write_and_call_the_placed_control_members()
    {
        using var run = PublicMemberRun("""
            Dim o As Object
            Set o = uc1
            Debug.Print o.Shade
            Debug.Print o.Twice(3)
            o.Hello
            o.Count = 8
            Debug.Print o.Count
            """, savedShade: 5);
        run.Lib.Printed.Should().Equal(new Vb6Value(5L), new Vb6Value(6L), new Vb6Value(5L), new Vb6Value(8L));
    }

    [AvaloniaTheory] // M8
    [InlineData("Nope")]
    [InlineData("Hidden")]
    [InlineData("Fr")]
    [InlineData("m_Shade")]
    public void Object_alias_cannot_read_a_missing_or_nonpublic_member(string member)
        => CheckUnexposedMember($"Debug.Print o.{member}");

    [AvaloniaTheory] // #6555 applies M8's missing-member classification to writes and statement calls too.
    [InlineData("o.Nope = 1")]
    [InlineData("o.Hidden")]
    [InlineData("Call o.Fr()")]
    public void Object_alias_cannot_write_or_call_a_missing_or_nonpublic_member(string statement)
        => CheckUnexposedMember(statement);

    private static void CheckUnexposedMember(string statement)
    {
        using var run = PublicMemberRun($"""
            Dim o As Object
            Set o = uc1
            On Error Resume Next
            {statement}
            Debug.Print Err.Number
            Debug.Print Err.Description
            """);
        run.Lib.Printed.Should().Equal(new Vb6Value(438L), new Vb6Value("Object doesn't support this property or method"));
    }

    [AvaloniaFact] // M9
    public void Control_alias_reads_the_placed_controls_property()
    {
        using var run = PublicMemberRun("Dim c As Control\nSet c = uc1\nDebug.Print c.Shade", savedShade: 5);
        run.Lib.Printed.Should().Equal(new Vb6Value(5L));
    }

    [AvaloniaFact] // M10
    public void Each_control_array_element_dispatches_to_its_own_instance()
    {
        using var run = PublicMemberRun("Debug.Print uca(1).Shade\nDebug.Print uca(0).Shade\nuca(1).Hello",
            Block("P.Dial", "uca", 0, extra: "Index = 0\nShade = 1") + Block("P.Dial", "uca", 1, extra: "Index = 1\nShade = 2"));
        run.Lib.Printed.Should().Equal(new Vb6Value(2L), new Vb6Value(1L), new Vb6Value(2L));
    }

    [AvaloniaTheory] // M11–M12
    [InlineData("uc1.Boom5", 5, "Invalid procedure call or argument")]
    [InlineData("o.Boom5", 5, "Invalid procedure call or argument")]
    [InlineData("uc1.BoomObj", unchecked((int)0x80040000) + 513, "boom")]
    public void Caller_traps_the_original_error_from_a_placed_control_member(string expression, int number, string description)
    {
        using var run = PublicMemberRun($"""
            Dim o As Object
            Set o = uc1
            On Error Resume Next
            Debug.Print {expression}
            Debug.Print Err.Number
            Debug.Print Err.Description
            """);
        run.Lib.Printed.Should().Equal(new Vb6Value((long)number), new Vb6Value(description));
    }

    [AvaloniaFact] // M13
    public void TypeName_uses_the_placed_controls_module_name()
    {
        using var run = PublicMemberRun("Dim o As Object\nSet o = uc1\nDebug.Print TypeName(uc1)\nDebug.Print TypeName(o)");
        run.Lib.Printed.Should().Equal(new Vb6Value("Dial"), new Vb6Value("Dial"));
    }

    [AvaloniaFact] // M14
    public void Alias_declared_as_the_UserControl_type_reads_the_placed_controls_property()
    {
        using var run = PublicMemberRun("Dim d As Dial\nSet d = uc1\nDebug.Print d.Shade");
        run.Lib.Printed.Should().Equal(new Vb6Value(4L));
    }

    [AvaloniaFact] // M15
    public void Early_bound_Friend_member_uses_the_compile_error_path()
    {
        using var run = PublicMemberRun("Debug.Print uc1.Fr");
        run.CompileErrors.Should().ContainSingle().Which.Message.Should().Contain("Method or data member not found");
    }

    // #6562, oracle PR #6578: VB6 SP6 native and p-code agree on the three missing extender names.
    [AvaloniaTheory]
    [InlineData("MousePointer")]
    [InlineData("KeyPreview")]
    [InlineData("RightToLeft")]
    public void Missing_extender_property_uses_the_compile_error_path(string member)
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 0), formCode: $"""
            Private Sub Form_Load()
                Debug.Print uc1.{member}
            End Sub
            """);
        run.CompileErrors.Should().ContainSingle().Which.Message.Should().Contain("Method or data member not found");
    }

    [AvaloniaTheory]
    [InlineData("MousePointer")]
    [InlineData("KeyPreview")]
    [InlineData("RightToLeft")]
    public void Missing_extender_property_through_Object_raises_438(string member)
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 0), formCode: $"""
            Private Sub Probe()
                Dim o As Object
                Set o = uc1
                On Error Resume Next
                Debug.Print o.{member}
                Debug.Print Err.Number
                Debug.Print Err.Description
                Debug.Print uc1.Tag
                Debug.Print uc1.Visible
            End Sub
            """);
        run.Context.ExecuteSub("Probe");
        run.Lib.Printed.Should().Equal(new Vb6Value(438L), new Vb6Value("Object doesn't support this property or method"),
            new Vb6Value(""), new Vb6Value(true));
    }

    [AvaloniaTheory]
    [InlineData("MousePointer")]
    [InlineData("KeyPreview")]
    [InlineData("RightToLeft")]
    public void Missing_extender_property_through_CallByName_raises_438(string member)
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 0), formCode: $"""
            Private Sub Form_Load()
                On Error Resume Next
                Debug.Print CallByName(uc1, "{member}", VbGet)
                Debug.Print Err.Number
            End Sub
            """);
        run.Lib.Printed.Should().Equal(new Vb6Value(438L));
    }

    [AvaloniaFact] // #6562, a name absent from the extender reaches the getter the test declares.
    public void Placed_control_can_define_its_own_MousePointer()
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 0), controlCode: """
            Public Property Get MousePointer() As Long
                MousePointer = 7
            End Property
            """, formCode: """
            Private Sub Form_Load()
                Debug.Print uc1.MousePointer
            End Sub
            """);
        run.Lib.Printed.Should().Equal(new Vb6Value(7L));
    }

    // #6561, oracle PR #6559: .Object exposes the placed instance and its own members.
    [AvaloniaFact]
    public void Extender_Object_reads_the_placed_controls_property()
    {
        using var run = PublicMemberRun("Debug.Print uc1.Object.Shade", savedShade: 5);
        run.Lib.Printed.Should().Equal(new Vb6Value(5L));
    }

    [AvaloniaFact]
    public void TypeName_of_Extender_Object_uses_the_controls_module_name()
    {
        using var run = PublicMemberRun("Debug.Print TypeName(uc1.Object)");
        run.Lib.Printed.Should().Equal(new Vb6Value("Dial"));
    }

    [AvaloniaFact]
    public void Extender_Object_can_be_assigned_to_a_UserControl_typed_variable()
    {
        using var run = PublicMemberRun("""
            Dim d As Dial
            On Error Resume Next
            Set d = uc1.Object
            Debug.Print Err.Number
            Debug.Print d.Shade
            """);
        run.Lib.Printed.Should().Equal(new Vb6Value(0L), new Vb6Value(4L));
    }

    // #6561, oracle PR #6559 measured 438 for missing, Private and Friend members through an Object
    // assigned from uc1. Applying that rule to .Object, including the missing Width, is reasoned, not measured.
    [AvaloniaTheory]
    [InlineData("uc1.Object.HiddenSub")]
    [InlineData("Call uc1.Object.HiddenSub")]
    [InlineData("uc1.Object.FrSub")]
    [InlineData("Debug.Print uc1.Object.HiddenFn")]
    [InlineData("Debug.Print uc1.Object.Width")]
    public void Extender_Object_rejects_missing_and_nonpublic_members(string statement)
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 0), controlCode: """
            Private Sub HiddenSub()
                Debug.Print "HiddenSub ran"
            End Sub

            Friend Sub FrSub()
                Debug.Print "FrSub ran"
            End Sub

            Private Function HiddenFn() As Long
                Debug.Print "HiddenFn ran"
                HiddenFn = 1
            End Function
            """, formCode: $"""
            Private Sub Form_Load()
                On Error Resume Next
                {statement}
                Debug.Print Err.Number
                Debug.Print Err.Description
            End Sub
            """);
        run.Lib.Printed.Should().Equal(new Vb6Value(438L), new Vb6Value("Object doesn't support this property or method"));
    }

    [AvaloniaTheory] // C1–C3, measured after the form is shown.
    [InlineData("Tag", "String", "\"ownTag\"")]
    [InlineData("Visible", "String", "\"ownVis\"")]
    [InlineData("Left", "Long", "777")]
    public void Extender_properties_take_precedence_over_the_controls_own_property(string member, string type, string value)
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 0, extra: "Tag = \"saved\""),
            controlCode: $"Public Property Get {member}() As {type}\n{member} = {value}\nEnd Property\n",
            formCode: $"Private Sub Probe()\nDim o As Object\nSet o = uc1\nDebug.Print uc1.{member}\nDebug.Print o.{member}\nEnd Sub\n");
        run.Context.ExecuteSub("Probe");
        var expected = member switch
        {
            "Tag" => new Vb6Value("saved"),
            "Visible" => new Vb6Value(true),
            _ => new Vb6Value(120f),
        };
        run.Lib.Printed.Should().Equal(expected, expected);
    }

    [AvaloniaTheory] // #6561, the .Object column of C1–C3 in oracle PR #6559.
    [InlineData("Tag", "String", "\"ownTag\"", "ownTag")]
    [InlineData("Visible", "String", "\"ownVis\"", "ownVis")]
    [InlineData("Left", "Long", "777", 777L)]
    public void Extender_Object_reads_the_own_property_even_when_the_extender_has_it(string member, string type, string value, object expected)
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 0, extra: "Tag = \"saved\""),
            controlCode: $"Public Property Get {member}() As {type}\n{member} = {value}\nEnd Property\n",
            formCode: $"Private Sub Probe()\nDebug.Print uc1.Object.{member}\nEnd Sub\n");
        run.Context.ExecuteSub("Probe");
        var expectedValue = expected is string text ? new Vb6Value(text) : new Vb6Value((long)expected);
        run.Lib.Printed.Should().Equal(expectedValue);
    }
}
