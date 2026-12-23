using System.IO;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 SP6, native and p-code, 2026-12-23: https://github.com/hexide-io/HexIDE/issues/8021
public class PrivateTypeAndEnumScopeTests : BaseVBTestFixture
{
    private sealed record Owner(string Name, string FieldType, Vb6Value X, Vb6Value Zero,
        string S, long First, int PointLength, int SegLength, int PolyLength)
    {
        public long Last => First + 1;

        public string Declarations => $$"""
            Private Type Point
                X As {{FieldType}}
                S As String * {{S.Length}}
            End Type
            Private Enum E
                kA = {{First}}
                kB
            End Enum
            Private Type Seg
                A As Point
                B(1) As Point
                D() As Point
                K As E
            End Type
            Private Type Poly
                G As Seg
                H(1) As Seg
            End Type

            """;
    }

    private static readonly Owner Module1 = new("Module1", "Integer", 2, 0, "ab", 1, 4, 20, 60);
    private static readonly Owner Module2 = new("Module2", "Double", 2.5, 0d, "abcde", 10, 13, 47, 141);
    private static readonly Owner Class1 = new("Class1", "Single", new(2.5f), new(0f), "abc", 20, 7, 29, 87);
    private static readonly Owner Class2 = new("Class2", "Long", new(2L), new(0L), "abcdefg", 30, 11, 41, 123);
    private static readonly Owner[] Owners = [Module1, Module2, Class1, Class2];

    private const string Driver = """
        Sub Main()
            Module1.Report
            Module2.Report
            Dim first As New Class1
            Dim second As New Class2
            first.Report
            second.Report
        End Sub
        """;

    private const string Functions = """
        Private Function F() As Point
            F.X = 2.5
            F.S = "abcdefgh"
        End Function
        Private Property Get PG() As Point
            PG.X = 2.5
            PG.S = "abcdefgh"
        End Property
        Private Function FS() As Seg
            FS.A.X = 2.5
        End Function
        Private Sub Q(z As Point)
            Debug.Print z.X
        End Sub
        Private Sub T1(z As Seg)
            Debug.Print z.A.X
        End Sub
        Private Sub Opt(Optional n As Long = E.kB)
            Debug.Print n
        End Sub
        Private Function FE() As E
            FE = kB
        End Function
        """;

    public static IEnumerable<object[]> MainRows()
    {
        foreach (var reverse in new[] { false, true })
        {
            yield return [reverse, "fields", """
                Dim s As Seg
                ReDim s.D(2)
                s.A.X = 2.5: s.B(1).X = 2.5: s.D(1).X = 2.5
                s.A.S = "abcdefgh": s.B(1).S = "abcdefgh": s.D(1).S = "abcdefgh"
                Debug.Print s.A.X, s.B(1).X, s.D(1).X, s.A.S, s.B(1).S, s.D(1).S
                """];
            yield return [reverse, "nested fields, copy and With", """
                Dim s As Seg, t As Seg, o As Poly, z(1) As Seg
                o.G.A.X = 2.5: o.H(1).B(1).X = 2.5: z(1).A.X = 2.5
                s.A.X = 2.5
                t = s
                With s.A
                    .X = 2.5
                    Debug.Print .X
                End With
                Debug.Print o.G.A.X, o.H(1).B(1).X, z(1).A.X, t.A.X
                """];
            yield return [reverse, "Static and ByRef", """
                Static saved As Seg
                Dim s As Seg
                saved.A.X = 2.5: s.A.X = 2.5
                Debug.Print saved.A.X
                Q s.A
                T1 s
                """];
            yield return [reverse, "Erase and ReDim Preserve", """
                Dim s As Seg
                ReDim s.D(2)
                s.B(1).X = 2.5: s.D(1).X = 2.5
                Erase s.B
                ReDim Preserve s.D(3)
                Debug.Print s.B(1).X, s.D(3).X
                """];
            yield return [reverse, "Len", """
                Dim s As Seg, o As Poly
                ReDim s.D(2)
                Debug.Print Len(s.A), Len(s), Len(o)
                """];
            yield return [reverse, "Put", """
                Dim s As Seg, h As Integer
                s.A.X = 2.5: s.A.S = "abcdefgh"
                h = FreeFile
                Open "$file$" For Binary As #h
                Put #h, 1, s.A
                Debug.Print LOF(h)
                Close #h
                Kill "$file$"
                """];
            yield return [reverse, "Function", """
                Dim s As Seg, p As Point
                Debug.Print F().X, F().S
                p = F(): s.A = F()
                Debug.Print p.X, p.S, s.A.X, s.A.S
                """];
            yield return [reverse, "Property Get", """
                Dim s As Seg, p As Point
                Debug.Print PG().X, PG().S
                p = PG(): s.A = PG()
                Debug.Print p.X, p.S, s.A.X, s.A.S
                """];
            yield return [reverse, "Function returning nested fields", "Debug.Print FS().A.X"];
            yield return [reverse, "Enum members and field", """
                Dim s As Seg
                Debug.Print E.kA, E.kB
                s.K = E.kB
                Debug.Print s.K
                """];
            yield return [reverse, "Enum optional default", "Opt"];
            yield return [reverse, "Enum procedure array bound", "Dim z(E.kB) As Long\nDebug.Print UBound(z)"];
            yield return [reverse, "Enum Case", """
                Select Case kB
                    Case E.kB
                        Debug.Print kB
                End Select
                """];
            yield return [reverse, "Enum local Const", "Const localValue = E.kB\nDebug.Print localValue"];
            yield return [reverse, "Enum module Const", "Debug.Print moduleValue"];
            yield return [reverse, "already scoped", """
                Dim p As Point, points() As Point
                p.X = 2.5
                Debug.Print p.X
                Q p
                ReDim points(1)
                points(1).X = 2.5
                Debug.Print points(1).X, kA
                """];
            yield return [reverse, "Enum return", "Debug.Print FE()"];
            yield return [reverse, "assign local record to field", """
                Dim s As Seg, p As Point
                p.X = 2.5
                s.A = p
                Debug.Print s.A.X
                """];
        }
    }

    [Theory]
    [MemberData(nameof(MainRows))]
    public async Task Each_module_and_class_reads_its_own_declarations(bool reverse, string row, string body)
    {
        using var temporary = row == "Put" ? new TemporaryDirectory() : null;
        var modules = Ordered(Module1, Module2).Select(Module).ToArray();
        var classes = Ordered(Class1, Class2).Select(Module).ToArray();
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, Driver, "Startup", modules, classes);
        try { await vb.RunStartupSubMain(); }
        finally { vb.BuiltIns.Files.CloseAll(); }
        AssertDebugLog(Owners.SelectMany(Expected).ToList());

        Owner[] Ordered(Owner first, Owner second) => reverse ? [second, first] : [first, second];

        (string Name, string Code) Module(Owner owner)
        {
            var constant = row == "Enum module Const" ? "Private Const moduleValue = E.kB\n" : "";
            var report = temporary is null ? body : body.Replace("$file$", Path.Combine(temporary.Path, owner.Name + ".dat"));
            return (owner.Name, $"{owner.Declarations}{constant}Public Sub Report()\n{report}\nEnd Sub\n{Functions}\n");
        }

        Vb6Value[] Expected(Owner owner) => row switch
        {
            "fields" => [owner.X, owner.X, owner.X, owner.S, owner.S, owner.S],
            "nested fields, copy and With" => [owner.X, owner.X, owner.X, owner.X, owner.X],
            "Static and ByRef" => [owner.X, owner.X, owner.X],
            "Erase and ReDim Preserve" => [owner.Zero, owner.Zero],
            "Len" => [owner.PointLength, owner.SegLength, owner.PolyLength],
            "Put" => [new((long)owner.PointLength)],
            "Function" or "Property Get" => [owner.X, owner.S, owner.X, owner.S, owner.X, owner.S],
            "Function returning nested fields" or "assign local record to field" => [owner.X],
            "Enum members and field" => [new(owner.First), new(owner.Last), new(owner.Last)],
            "already scoped" => [owner.X, owner.X, owner.X, new(owner.First)],
            _ => [new(owner.Last)],
        };
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("hexide-private-types-").FullName;
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    [Fact]
    public async Task Both_forms_read_their_own_declarations_in_either_order()
    {
        Owner[] forms = [Class1 with { Name = "Form1" }, Class2 with { Name = "Form2" }];
        foreach (var order in new[] { forms, forms.Reverse().ToArray() })
        {
            var vb = new BasicInterpreter(new MockStdLib(debug), new ModuleExecutionContext(), new ExecutionEnvironment(),
                "", formModules: order.Select(owner => (owner.Name, owner.Declarations + """
                    Public Sub Report()
                        Dim s As Seg, z(E.kB) As Long
                        s.A.X = 2.5: s.B(1).X = 2.5: s.K = E.kB
                        Debug.Print s.A.X, s.B(1).X, F().X, E.kA, E.kB, s.K, UBound(z)
                    End Sub

                    """ + Functions)).ToArray());
            foreach (var owner in forms)
            {
                vb.Modules.TryGet(owner.Name, out var module).Should().BeTrue();
                var form = vb.NewFormInstance(module);
                await vb.RunFormDeclarations(form);
                await vb.RunProcedure(module, module.PrePass.Procedures["Report"], [], form.InstanceEnv, Vb6Value.NewObject(form));
            }
        }
        AssertDebugLog([.. forms.Concat(forms).SelectMany(owner => new Vb6Value[]
            { owner.X, owner.X, owner.X, new(owner.First), new(owner.Last), new(owner.Last), new(owner.Last) })]);
    }

    [Theory]
    [InlineData("Private z(E.kB) As Long", "Debug.Print UBound(z)")]
    [InlineData("Private Type T\nQ(E.kB) As Long\nEnd Type", "Dim s As T\nDebug.Print UBound(s.Q)")]
    [InlineData("Private Const c = E.kB\nPrivate Type T\nS As String * c\nEnd Type", "Dim s As T\nDebug.Print Len(s.S)")]
    public async Task Enum_members_supply_module_bounds_and_fixed_string_widths(string declaration, string body)
    {
        await RunModules($"{EnumDeclaration(2)}{declaration}\nMain\nSub Main()\n{body}\nEnd Sub\n", ("Module2", EnumDeclaration(11)));
        AssertDebugLog([new(2L)]);
    }

    [Fact]
    public async Task A_nested_types_bound_uses_its_own_modules_constant()
    {
        static string PointWithBound(int bound) => $"Private Const kN = {bound}\nPrivate Type Point\nX(kN) As Integer\nEnd Type\n";
        await RunModules(PointWithBound(2) + "Private Type Seg\nA As Point\nEnd Type\nDim s As Seg\nDebug.Print UBound(s.A.X)\n",
            ("Module2", PointWithBound(5)));
        AssertDebugLog([new(2L)]);
    }

    [Theory]
    [InlineData("Dim s As Seg\ns.A.X = 2.5\nDebug.Print s.A.X")]
    [InlineData("Debug.Print F().X")]
    public async Task A_private_type_wins_over_two_public_types(string body)
    {
        await RunModules(Point("Private", "Integer") + "Private Type Seg\nA As Point\nEnd Type\n" + body +
            "\nPrivate Function F() As Point\nF.X = 2.5\nEnd Function\n",
            ("Module2", Point("Public", "Single")), ("Module3", Point("Public", "Double")));
        AssertDebugLog([2]);
    }

    [Fact]
    public async Task A_local_enum_field_outranks_a_foreign_private_type()
    {
        await RunModules("Private Enum Kind\nkA = 1\nEnd Enum\nPrivate Type Seg\nK As Kind\nEnd Type\n" +
            "Dim s As Seg\ns.K = 2.6\nDebug.Print s.K\n", ("Module2", "Private Type Kind\nX As Double\nEnd Type\n"));
        AssertDebugLog([new(3L)]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_local_type_outranks_a_foreign_enum_or_class(bool projectClass)
    {
        const string source = """
            Private Type Kind
                X As Integer
            End Type
            Private Type Seg
                K As Kind
            End Type
            Dim s As Seg
            s.K.X = 2.5
            Debug.Print s.K.X, F().X
            Private Function F() As Kind
                F.X = 2.5
            End Function
            """;
        if (projectClass)
            await RunClasses(source, ("Kind", ""));
        else
            await RunModules(source, ("Module2", "Private Enum Kind\nkA = 1\nEnd Enum\n"));
        AssertDebugLog([2, 2]);
    }

    [Fact]
    public async Task A_class_field_ignores_a_foreign_private_type()
    {
        await RunModulesAndClasses("""
            Private Type Seg
                K As Kind
            End Type
            Dim s As Seg
            Set s.K = New Kind
            Debug.Print TypeName(s.K)
            """, [("Module2", "Private Type Kind\nX As Double\nEnd Type\n")], [("Kind", "")]);
        AssertDebugLog(["Kind"]);
    }

    [Fact]
    public async Task Nested_fields_use_the_module_that_declared_each_type()
    {
        await RunModules(Point("Private", "Integer") + """
            Private Type Pair
                Mine As Point
                Theirs As Seg
            End Type
            Dim q As Pair, s As Seg
            q.Mine.X = 2.5: q.Theirs.A.X = 2.5: s.A.X = 2.5
            Debug.Print q.Mine.X, q.Theirs.A.X, s.A.X
            """, ("Module2", Point("Private", "Double") + "Public Type Seg\nA As Point\nEnd Type\n"));
        AssertDebugLog([2, 2.5, 2.5]);
    }

    [Fact]
    public async Task A_with_relative_for_counter_and_named_next_agree_on_the_field_owner()
    {
        // The named Next compares the field's declaring Type, measured in oracle PR #6959.
        await RunModules("""
            Private Type Inner
                X As Long
            End Type
            Private Type T
                In1 As Inner
            End Type
            Dim p As T, r As Inner
            With p
                For .In1.X = 1 To 3
                    Debug.Print .In1.X
                Next r.X
            End With
            Debug.Print p.In1.X
            """, ("Module2", "Private Type Inner\nX As Double\nEnd Type\n"));
        AssertDebugLog([new(1L), new(2L), new(3L), new(4L)]);
    }

    [Fact]
    public async Task Public_function_returns_the_declaring_modules_public_type()
    {
        // #8021 retains HexIDE's 2.5; VB6 p-code reads this result with the caller's layout and gives 0.
        await RunModules(Point("Private", "Integer") + "Debug.Print One().X\n",
            ("Module2", Point("Public", "Double") + "Public Function One() As Point\nOne.X = 2.5\nEnd Function\n"));
        AssertDebugLog([2.5]);
    }

    // The caller loaded last, since a table filled in load order answered with the last module's.
    [Fact]
    public async Task Public_function_returns_the_declaring_modules_public_type_to_a_later_module()
    {
        await RunModules(Point("Public", "Double") + "Public Function One() As Point\nOne.X = 2.5\nEnd Function\nModule2.Go\n",
            ("Module2", Point("Private", "Integer") + "Public Sub Go()\nDebug.Print One().X\nEnd Sub\n"));
        AssertDebugLog([2.5]);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task A_foreign_public_type_can_qualify_scalar_and_array_fields(bool local, bool secondExporter)
    {
        var qualified = (secondExporter ? "Module3" : "Module2") + ".Point";
        var source = (local ? Point("Private", "Integer") : "") + $"""
            Private Type Seg
                A As {qualified}
                B(1) As {qualified}
            End Type
            Dim s As Seg
            s.A.X = 2.5: s.B(1).X = 2.5
            Debug.Print s.A.X, s.B(1).X
            """;
        (string, string)[] modules = secondExporter
            ? [("Module2", Point("Public", "Integer")), ("Module3", Point("Public", "Double"))]
            : [("Module2", Point("Public", "Double"))];
        await RunModules(source, modules);
        AssertDebugLog([2.5, 2.5]);
    }

    [Theory]
    [InlineData(false, "Function")]
    [InlineData(true, "Function")]
    [InlineData(false, "Property Get")]
    [InlineData(true, "Property Get")]
    public async Task A_foreign_public_type_can_qualify_results(bool local, string accessor)
    {
        var end = accessor == "Function" ? "Function" : "Property";
        await RunModules((local ? Point("Private", "Integer") : "") + $"""
            Debug.Print F().X
            Private {accessor} F() As Module2.Point
                F.X = 2.5
            End {end}
            """, ("Module2", Point("Public", "Double")));
        AssertDebugLog([2.5]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_qualified_dim_and_parameter_still_use_the_named_module(bool local)
    {
        await RunModules((local ? Point("Private", "Integer") : "") + """
            Dim p As Module2.Point
            p.X = 2.5
            Debug.Print p.X
            Q p
            Private Sub Q(z As Module2.Point)
                Debug.Print z.X
            End Sub
            """, ("Module2", Point("Public", "Double")));
        AssertDebugLog([2.5, 2.5]);
    }

    [Theory]
    [InlineData("field", false, "User-defined type not defined")]
    [InlineData("result", false, "User-defined type not defined")]
    [InlineData("enum field", false, "User-defined type not defined")]
    [InlineData("field", true, "Ambiguous name detected: Point")]
    [InlineData("result", true, "Ambiguous name detected: Point")]
    public async Task An_invisible_or_ambiguous_type_is_refused(string use, bool ambiguous, string message)
    {
        var source = use switch
        {
            "field" => "Private Type Seg\nA As Point\nEnd Type\nDim s As Seg\n",
            "result" => "Debug.Print F().X\nPrivate Function F() As Point\nF.X = 2.5\nEnd Function\n",
            _ => "Private Type Seg\nK As E\nEnd Type\nDim s As Seg\n",
        };
        var declaration = use == "enum field" ? EnumDeclaration(2) : Point(ambiguous ? "Public" : "Private", "Double");
        var act = () => RunModules(source, ("Module2", declaration), ("Module3", ambiguous ? Point("Public", "Integer") : ""));
        await act.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*" + message + "*");
    }

    [Theory]
    [InlineData("E.kA", "Variable not defined")]
    [InlineData("Module2.E.kA", "Method or data member not found")]
    [InlineData("Project1.Module2.E.kA", "Method or data member not found")]
    public async Task A_foreign_private_enum_cannot_supply_a_member(string expression, string message)
    {
        var act = () => RunModules($"Option Explicit\nDim r As Long\nr = {expression}\n", ("Module2", EnumDeclaration(2)));
        await act.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*" + message + "*");
    }

    [Fact]
    public async Task A_foreign_private_enum_without_option_explicit_is_object_required()
    {
        await RunModules("On Error Resume Next\nr = E.kA\nDebug.Print Err.Number\n", ("Module2", EnumDeclaration(2)));
        AssertDebugLog([new(424L)]);
    }

    [Fact]
    public async Task Public_and_own_private_enum_qualifiers_still_work()
    {
        await RunModules("Debug.Print Pub.One, Module2.Pub.One, One\nModule2.Report\n", ("Module2", EnumDeclaration(2) + """
            Public Enum Pub
                One = kB
            End Enum
            Public Sub Report()
                Debug.Print Module2.E.kA
            End Sub
            """));
        // The public value is arbitrary here. kB and kA are the measured private members.
        AssertDebugLog([new(2L), new(2L), new(2L), new(1L)]);
    }

    [Theory]
    [InlineData("Debug.Print VbMsgBoxResult.vbCancel")]
    [InlineData("Const C1 = VbMsgBoxResult.vbCancel\nDebug.Print C1")]
    public async Task A_foreign_private_enum_does_not_hide_the_library(string source)
    {
        await RunModules(source + "\nModule2.Report\n", ("Module2", """
            Private Enum VbMsgBoxResult
                vbCancel = 42
            End Enum
            Private Const C1 = VbMsgBoxResult.vbCancel
            Public Sub Report()
                Debug.Print VbMsgBoxResult.vbCancel, C1
            End Sub
            """));
        AssertDebugLog([new(2L), new(42L), new(42L)]);
    }

    [Fact]
    public async Task An_enum_member_and_const_still_read_the_library_when_unshadowed()
    {
        await Run("""
            Private Enum E
                M = VbMsgBoxResult.vbCancel
            End Enum
            Private Const C1 = VbMsgBoxResult.vbCancel
            Debug.Print E.M, C1
            """);
        AssertDebugLog([new(2L), new(2L)]);
    }

    private const string OwnMsgBoxResult = "Private Enum VbMsgBoxResult\nvbCancel = 42\nEnd Enum\n";

    // A library's Enum types a field and a result as it does a variable, whether or not another module has a Private one of its name.
    [Theory]
    [InlineData("")]
    [InlineData(OwnMsgBoxResult)]
    public async Task A_librarys_Enum_types_a_field_and_a_result(string other)
    {
        await RunModules("""
            Private Type Seg
                K As VbMsgBoxResult
                Q As VBA.VbMsgBoxResult
                L(2) As VbMsgBoxResult
            End Type
            Dim s As Seg
            s.K = 2.6: s.Q = 2.6: s.L(1) = 2.6
            Debug.Print s.K, s.Q, s.L(1), F(), G(), TypeName(s.K), TypeName(F()), TypeName(G())
            Private Function F() As VbMsgBoxResult
            End Function
            Private Function G() As VbMsgBoxResult
                G = 2.6
            End Function
            """, ("Module2", other));
        AssertDebugLog([new(3L), new(3L), new(3L), new(0L), new(3L), "Long", "Long", "Long"]);
    }

    // A module's own Enum hides another's Type of the name, Public or not, wherever a Type can be named.
    [Theory]
    [InlineData("Public")]
    [InlineData("Private")]
    public async Task A_modules_own_Enum_hides_anothers_Type(string visibility)
    {
        await RunModules("""
            Private Enum Kind
                Mine = 1
            End Enum
            Private Type Seg
                K As Kind
            End Type
            Dim s As Seg, k As Kind
            s.K = 2.6: k = 2.6
            Debug.Print s.K, k, G(), P(2.6)
            Private Function G() As Kind
                G = 2.6
            End Function
            Private Function P(ByVal z As Kind) As Long
                P = z
            End Function
            """, ("Module2", $"{visibility} Type Kind\nX As Double\nEnd Type\n"));
        AssertDebugLog([new(3L), new(3L), new(3L), new(3L)]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_fixed_String_field_takes_its_width_from_its_own_modules_Const_in_either_order(bool otherFirst)
    {
        const string width = "Private Enum E\nkB = 2\nEnd Enum\nPrivate Const c = E.kB\nPublic Type Point\nS As String * c\nEnd Type\n";
        string Reader(string other) => $"Private Type Seg\nA As {other}.Point\nEnd Type\nPrivate s As Seg\n";
        if (otherFirst)
            await RunModules(width + "Module2.Go\n", ("Module2", Reader("Module1") + "Public Sub Go()\nDebug.Print Len(s.A.S)\nEnd Sub\n"));
        else
            await RunModules(Reader("Module2") + "Debug.Print Len(s.A.S)\n", ("Module2", width));
        AssertDebugLog([new(2L)]);
    }

    // An array result starts with no elements and holds what's assigned, whether it's of a Type or of an Enum, which is a Long.
    [Theory]
    [InlineData("Point", "Function", 2)]
    [InlineData("Point", "Property Get", 2)]
    [InlineData("Module2.Point", "Function", 2.5)]
    [InlineData("Module2.Point", "Property Get", 2.5)]
    [InlineData("E", "Function", 3L)]
    [InlineData("E", "Property Get", 3L)]
    [InlineData("VbMsgBoxResult", "Function", 3L)]
    [InlineData("Long", "Function", 3L)]
    public async Task An_array_result_starts_unallocated_and_takes_an_array(string type, string accessor, object element)
    {
        var record = type.EndsWith("Point", StringComparison.Ordinal);
        var end = accessor.Split(' ')[0];
        await RunModules($$"""
            {{Point("Private", "Integer")}}{{EnumDeclaration(2)}}
            Dim b() As {{type}}
            On Error Resume Next
            b = Never()
            Debug.Print Err.Number
            Err.Clear
            Debug.Print UBound(b)
            Debug.Print Err.Number
            Err.Clear
            b = Full()
            Debug.Print Err.Number, UBound(b), b(1){{(record ? ".X" : "")}}
            {{(record ? "" : "Debug.Print IsArray(Never()), TypeName(Never()), TypeName(Full())")}}
            Private {{accessor}} Never() As {{type}}()
            End {{end}}
            Private {{accessor}} Full() As {{type}}()
                Dim a() As {{type}}
                ReDim a(1)
                a(1){{(record ? ".X = 2.5" : " = 2.6")}}
                Full = a
            End {{end}}
            """, ("Module2", Point("Public", "Double")));
        var value = element switch { int i => new Vb6Value(i), double d => new Vb6Value(d), _ => new Vb6Value((long)element) };
        List<Vb6Value> expected = [new(0L), new(9L), new(0L), new(1L), value];
        if (!record)
            expected.AddRange([true, "Long()", "Long()"]);
        AssertDebugLog([.. expected]);
    }

    // The bound is in a Type the variable's own Type has a field of, and all of them are below the variable.
    [Theory]
    [InlineData("Private Const kN = 2\nPrivate s As Seg\n", "s")]
    [InlineData("Private s As Seg\nPrivate Const kN = 2\n", "s")]
    [InlineData("Private Const kN = 2\nPrivate s(3) As Seg\n", "s(2)")]
    public async Task A_nested_Types_bound_is_found_from_a_variable_above_it(string declarations, string record)
    {
        await RunModules(declarations + $$"""
            Private Type Point
                X(kN) As Integer
            End Type
            Private Type Seg
                A As Point
            End Type
            Debug.Print UBound({{record}}.A.X)
            """, ("Module2", "Public Type Point\nX(5) As Integer\nEnd Type\n"));
        AssertDebugLog([new(2L)]);
    }

    [Theory]
    [InlineData("Private Const C1 = Module2.E.kA\n")]
    [InlineData("Private a(Module2.E.kA) As Long\n")]
    public async Task A_foreign_private_enum_cannot_supply_a_module_level_constant(string declaration)
    {
        var act = () => RunModules(declaration, ("Module2", EnumDeclaration(2)));
        await act.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*Method or data member not found*");
    }

    private static string Point(string visibility, string fieldType) => $"{visibility} Type Point\nX As {fieldType}\nEnd Type\n";

    private static string EnumDeclaration(long last) => $"Private Enum E\nkA = {last - 1}\nkB\nEnd Enum\n";
}
