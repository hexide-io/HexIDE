using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A variable written with its module's name is the variable itself to a ByRef parameter, as the bare name is (#7920). VB6
/// SP6, native and p-code, 2026-12-23: the rows on #7920, and docs/vb6-fidelity-oracle/another-modules-public-names-bare.md, "A
/// variable written with its module's name, passed ByRef".
/// </summary>
public class ModuleQualifiedByRefTests : BaseVBTestFixture
{
    private const string Module2 = """
        Public Type Deep
            Y As Long
        End Type
        Public Type Rec
            X As Long
            Inner As Deep
            A(1) As Long
        End Type
        Public Const K As Long = 5
        Public G As Long, V As Variant, S As String, R As Rec, U(1) As Rec, A() As Long, O As Holder, Thing As Object
        Sub Prepare()
            G = 7
            V = 7
            S = "a"
            R.X = 7
            R.Inner.Y = 7
            R.A(1) = 7
            U(1).X = 7
            ReDim A(1)
            A(1) = 7
            Set O = New Holder
            O.G = 7
        End Sub
        Property Get Prop() As Long
            Prop = G
        End Property
        Function Func() As Long
            Func = G
        End Function
        Sub RewriteOwn()
            Rewrite R.X
        End Sub
        Sub Inside()
            Bump Module2.G
        End Sub
        """;

    private const string Procedures = """
        Public Own As Long
        Dim calls As Long
        Sub Bump(n As Long)
            n = n + 1
        End Sub
        Sub BumpVariant(n As Variant)
            n = n + 1
        End Sub
        Sub Tag(s As String)
            s = s & "!"
        End Sub
        Sub Grow(a() As Long)
            ReDim Preserve a(UBound(a) + 1)
            a(UBound(a)) = 99
        End Sub
        Sub Fill(r As Rec)
            r.X = r.X + 1
        End Sub
        Sub Swap(o As Holder)
            Set o = New Holder
            o.G = 50
        End Sub
        Sub See(n As Long)
            n = 40
            Debug.Print Module2.G
            Module2.G = 41
            Debug.Print n
        End Sub
        Sub Rewrite(n As Long)
            Dim other As Rec
            other.X = 40
            Module2.R = other
            Debug.Print n
            n = 50
        End Sub
        Sub Fails(n As Long)
            n = 50
            Err.Raise 5
        End Sub
        Function Twice(n As Long) As Long
            n = n * 2
            Twice = n
        End Function
        Function NextIndex() As Long
            calls = calls + 1
            NextIndex = 1
        End Function

        """;

    private Task RunWith(string statements) => RunModulesAndClasses(Procedures + $"""
        Sub Main()
            Dim x As Long, c As Holder, o As Object
            Set c = New Holder
            Set o = c
            Module2.Prepare
            {statements}
        End Sub
        Main

        """, [("Module2", Module2)], [("Holder", "Public G As Long\n")]);

    [Theory]
    [InlineData("Bump Module2.G", "Module2.G")]
    [InlineData("Call Bump(Module2.G)", "Module2.G")]
    [InlineData("Bump Module2.G&", "Module2.G")]
    [InlineData("Bump Project1.Module2.G", "Module2.G")]
    [InlineData("Bump Project1.G", "Module2.G")]
    [InlineData("BumpVariant Module2.G", "Module2.G")]
    [InlineData("BumpVariant Module2.V", "Module2.V")]
    [InlineData("Module2.Inside", "Module2.G")]
    [InlineData("Module1.Own = 7: Bump Module1.Own", "Module1.Own")]
    [InlineData("Bump Module2.R.X", "Module2.R.X")]
    [InlineData("Fill Module2.R", "Module2.R.X")]
    [InlineData("Bump Module2.R.Inner.Y", "Module2.R.Inner.Y")]
    [InlineData("Bump Module2.R.A(1)", "Module2.R.A(1)")]
    [InlineData("Bump Module2.A(1)", "Module2.A(1)")]
    [InlineData("Bump Module2.U(1).X", "Module2.U(1).X")]
    [InlineData("Bump Project1.Module2.U(1).X", "Module2.U(1).X")]
    public async Task A_procedure_changes_the_variable_itself(string statement, string read)
    {
        await RunWith($"{statement}\n    x = {read}\n    Debug.Print x");

        AssertDebugLog([new Vb6Value(8L)]);
    }

    [Theory]
    [InlineData("Bump (Module2.G)", "Module2.G", 7)]
    [InlineData("Bump Module2.G + 0", "Module2.G", 7)]
    [InlineData("Bump c.G", "c.G", 7)]
    [InlineData("BumpVariant o.G", "c.G", 7)]
    [InlineData("Bump Module2.O.G", "Module2.O.G", 7)]
    [InlineData("Bump Module2.K", "Module2.K", 5)]
    [InlineData("Bump Module2.Prop", "Module2.G", 7)]
    [InlineData("Bump Module2.Func", "Module2.G", 7)]
    public async Task What_VB6_passes_as_a_copy_is_not_changed(string statement, string read, long expected)
    {
        await RunWith($"c.G = 7\n    {statement}\n    x = {read}\n    Debug.Print x");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Fact]
    public async Task Both_names_see_a_store_at_once_and_a_failure_afterwards_keeps_it()
    {
        await RunWith("""
            See Module2.G
                Debug.Print Module2.G
                On Error Resume Next
                Fails Module2.G
                Debug.Print Module2.G
                Debug.Print Err.Number
            """);

        AssertDebugLog([new Vb6Value(40L), new Vb6Value(41L), new Vb6Value(41L), new Vb6Value(50L), new Vb6Value(5L)]);
    }

    [Fact]
    public async Task A_function_a_string_an_array_and_an_object_variable()
    {
        await RunWith("""
            x = Twice(Module2.G)
                Debug.Print x & " " & Module2.G
                Tag Module2.S
                Debug.Print Module2.S
                Grow Module2.A
                Debug.Print UBound(Module2.A) & " " & Module2.A(2)
                Grow Module2.A()
                Debug.Print UBound(Module2.A)
                Swap Module2.O
                Debug.Print Module2.O.G
            """);

        AssertDebugLog(["14 14", "a!", "2 99", new Vb6Value(3L), new Vb6Value(50L)]);
    }

    [Theory]
    [InlineData("Bump Module2.R.X&", "Module2.R.X")]
    [InlineData("Dim r As Rec: r.X = 7: Bump r.X&", "r.X")]
    public async Task A_fields_type_character_does_not_make_it_a_copy(string statement, string read)
    {
        await RunWith($"{statement}\n    Debug.Print {read}");

        AssertDebugLog([new Vb6Value(8L)]);
    }

    // VB6 copies a whole record into the variable's own storage, so the field keeps its address (measured, #7577) and the
    // parameter goes on being that field.
    [Theory]
    [InlineData("Rewrite Module2.R.X")]
    [InlineData("Rewrite Project1.Module2.R.X")]
    [InlineData("Module2.RewriteOwn")]
    public async Task A_field_stays_the_field_when_the_whole_record_is_replaced(string statement)
    {
        await RunWith($"{statement}\n    Debug.Print Module2.R.X");

        AssertDebugLog([new Vb6Value(40L), new Vb6Value(50L)]);
    }

    // Only Module2 has a G. VB6 doesn't compile the calls, "Method or data member not found" (measured). The read is the same name.
    [Theory]
    [InlineData("Bump Module1.G")]
    [InlineData("Bump Project1.Module1.G")]
    [InlineData("Debug.Print Module1.G")]
    public async Task A_name_the_module_does_not_declare_is_not_another_modules(string statement)
    {
        Func<Task> run = () => RunWith($"On Error Resume Next\n    {statement}\n    Debug.Print \"went on\"");

        await run.Should().ThrowAsync<VBMethodOrDataMemberNotFoundException>();
        AssertDebugLog([]);
    }

    // The caller's own G isn't Project1's.
    [Theory]
    [InlineData("")]
    [InlineData("Dim G As Long: G = 31")]
    public async Task A_project_name_that_is_ambiguous_is_refused_as_a_read_of_it_is(string local)
    {
        Func<Task> run = () => RunModulesAndClasses($"""
            Sub Bump(n As Long)
                n = n + 1
            End Sub
            Sub Main()
                {local}
                Module2.G = 7
                Bump Project1.G
                Debug.Print Module2.G
            End Sub
            Main

            """, [("Module2", "Public G As Long\n"), ("Module3", "Property Get G() As Long\n    G = 1\nEnd Property\n")], []);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Ambiguous name detected: G");
        AssertDebugLog([]);
    }

    [Fact]
    public async Task An_array_of_records_in_a_Variant_is_passed_as_a_copy_with_its_subscript_evaluated_once()
    {
        await RunWith("Module2.V = Module2.U\n    Bump Module2.V(NextIndex()).X\n    Debug.Print Module2.V(1).X & \" \" & calls");

        AssertDebugLog(["7 1"]);
    }

    // docs/vb6-fidelity-oracle/random-and-binary-files-get-put-and-len.md: Get and Put refuse an object variable.
    [Theory]
    [InlineData("Get #1, 1, Module2.Thing")]
    [InlineData("Put #1, 1, Module2.Thing")]
    [InlineData("Get #1, 1, o")]
    [InlineData("Put #1, 1, o")]
    public async Task A_file_record_is_not_read_into_an_object_variable(string statement)
    {
        var folder = Directory.CreateTempSubdirectory("hexide-records-").FullName;
        var path = Path.Combine(folder, "object.dat");
        try
        {
            Func<Task> run = () => RunWith($"Open \"{path}\" For Binary As #1\n    {statement}\n    Debug.Print \"went on\"");

            (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("object reference variable");
            AssertDebugLog([]);
        }
        finally
        {
            // The refused program never reached its Close.
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task An_elements_subscript_is_evaluated_once()
    {
        await RunWith("Bump Module2.A(NextIndex())\n    Debug.Print Module2.A(1) & \" \" & calls");

        AssertDebugLog(["8 1"]);
    }
}
