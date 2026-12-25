namespace HexIDE.Runtime.Tests;

/// <summary>
/// A record stored over another goes into the storage that's there, so a With and a ByRef parameter go on standing for the part of it they
/// were given (#8031). Every expected line is what the same program wrote on VB6 SP6 on 2026-12-24, native and p-code alike
/// (docs/vb6-fidelity-oracle/a-udt-copied-whole-and-arrays-of-a-udt.md).
/// </summary>
public class RecordStorageTests : BaseVBTestFixture
{
    private const string Before = """
        Public Type Inner
            X As Long
            Tag As String
        End Type
        Public Type Rec
            X As Long
            In1 As Inner
            A(1 To 2) As Inner
            N(1 To 2) As Long
            D() As Inner
            V As Variant
            O As Object
        End Type
        Public Type Flat
            X As Long
            Y As Long
        End Type
        Public Type Holder
            In2 As Rec
            B(1 To 2) As Rec
        End Type
        Public H As Holder, H2 As Holder
        Public U(1 To 2) As Rec, D() As Rec, E() As Rec, R As Rec, Other As Rec, Fresh As Inner, Fl As Flat, Fl2 As Flat
        ReDim D(1 To 2): ReDim E(1 To 2)
        Fill U(1), 7: Fill U(2), 40: Fill D(1), 7: Fill D(2), 7: Fill E(1), 40: Fill E(2), 40: Fill R, 7: Fill Other, 40
        Fresh.X = 40: Fl.X = 7: Fl2.X = 40

        """;

    private const string After = """

        Public Sub Fill(Z As Rec, ByVal n As Long)
            Dim i As Integer
            Z.X = n: Z.In1.X = n
            ReDim Z.D(1 To 2)
            For i = 1 To 2: Z.A(i).X = n: Z.N(i) = n: Z.D(i).X = n: Next
        End Sub
        Private Function MakeRec() As Rec
            Fill MakeRec, 40
        End Function

        """;

    private async Task Check(string main, string subs, string expected)
    {
        await Run(Before + main + After + subs);
        string.Join(" ", written.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Should().Be(expected);
    }

    // `store` replaces the whole record while the parameter stands for `part` of it. It reads 40 and keeps 50.
    [Theory]
    [InlineData("R.X", "R = Other")]
    [InlineData("U(1).X", "U(1) = Other")]
    [InlineData("D(1).X", "D(1) = Other")]
    [InlineData("R.In1.X", "R = Other")]
    [InlineData("R.In1.X", "R.In1 = Fresh")]
    [InlineData("R.A(1).X", "R = Other")]
    [InlineData("R.A(1).X", "R.A(1) = Fresh")]
    [InlineData("R.N(1)", "R = Other")]
    [InlineData("U(1).In1.X", "U(1) = Other")]
    [InlineData("U(1).A(1).X", "U(1) = Other")]
    [InlineData("D(1).In1.X", "D(1) = Other")]
    [InlineData("D(1).In1.X", "D(1).In1 = Fresh")]
    [InlineData("U(1).X", "U(1) = U(2)")]
    [InlineData("R.In1.X", "R = MakeRec()")]
    [InlineData("Module1.U(1).X", "Module1.U(1) = Other")]
    public Task A_ByRef_field_is_still_the_variables(string part, string store) =>
        Check($"P {part}\nDebug.Print {part}\n", $"Sub P(n As Long)\n{store}\nDebug.Print n\nn = 50\nEnd Sub\n", "40 50");

    [Theory]
    [InlineData("R.In1", "R = Other")]
    [InlineData("R.In1", "R.In1 = Fresh")]
    [InlineData("R.A(1)", "R = Other")]
    [InlineData("R.A(1)", "R.A(1) = Fresh")]
    [InlineData("U(1).In1", "U(1) = Other")]
    [InlineData("D(1).In1", "D(1) = Other")]
    public Task A_ByRef_record_is_still_the_variables(string part, string store) =>
        Check($"P {part}\nDebug.Print {part}.X\n", $"Sub P(q As Inner)\n{store}\nDebug.Print q.X\nq.X = 50\nEnd Sub\n", "40 50");

    [Theory]
    [InlineData("R.A", "R = Other")]
    [InlineData("U(1).A", "U(1) = Other")]
    public Task A_ByRef_array_is_still_the_variables(string part, string store) =>
        Check($"P {part}()\nDebug.Print {part}(1).X\n", $"Sub P(q() As Inner)\n{store}\nDebug.Print q(1).X\nq(1).X = 50\nEnd Sub\n", "40 50");

    [Theory]
    [InlineData("R", "R = Other")]
    [InlineData("U(1)", "U(1) = Other")]
    [InlineData("D(1)", "D(1) = Other")]
    [InlineData("U(1)", "U(1) = U(2)")]
    [InlineData("R.In1", "R = Other")]
    [InlineData("R.In1", "R.In1 = Fresh")]
    [InlineData("R.A(1)", "R = Other")]
    [InlineData("R.A(1)", "R.A(1) = Fresh")]
    [InlineData("U(1).In1", "U(1) = Other")]
    [InlineData("D(1).In1", "D(1) = Other")]
    [InlineData("D(1).A(2)", "D(1) = Other")]
    [InlineData("R", "R = MakeRec()")]
    [InlineData("R.In1", "R = MakeRec()")]
    [InlineData("R", "Module1.R = Other")]
    public Task A_With_is_still_the_variables(string part, string store) =>
        Check($"With {part}\n{store}\nDebug.Print .X\n.X = 50\nEnd With\nDebug.Print {part}.X\n", "", "40 50");

    // A dynamic array in the record is another array afterwards, so what stood for its element is left with the old one.
    [Theory]
    [InlineData("P R.D(1).X", "Sub P(n As Long)\nR = Other\nDebug.Print n\nn = 50\nEnd Sub\n")]
    [InlineData("P R.D(1)", "Sub P(q As Inner)\nR = Other\nDebug.Print q.X\nq.X = 50\nEnd Sub\n")]
    [InlineData("With R.D(1)\nR = Other\nDebug.Print .X\n.X = 50\nEnd With", "")]
    public Task An_element_of_a_dynamic_array_in_it_is_left_behind(string main, string subs) =>
        Check(main + "\nDebug.Print R.D(1).X\n", subs, "7 40");

    [Theory]
    [InlineData("With U(1)\nErase U\nDebug.Print .X\n.X = 50\nEnd With\nDebug.Print U(1).X", "")]
    [InlineData("With U(1).In1\nErase U\nDebug.Print .X\n.X = 50\nEnd With\nDebug.Print U(1).In1.X", "")]
    [InlineData("With R.A(1)\nErase R.A\nDebug.Print .X\n.X = 50\nEnd With\nDebug.Print R.A(1).X", "")]
    [InlineData("P U(1).X\nDebug.Print U(1).X", "Sub P(n As Long)\nErase U\nDebug.Print n\nn = 50\nEnd Sub\n")]
    [InlineData("P R.A(1).X\nDebug.Print R.A(1).X", "Sub P(n As Long)\nErase R.A\nDebug.Print n\nn = 50\nEnd Sub\n")]
    public Task Erase_of_a_fixed_array_empties_its_records_where_they_are(string main, string subs) =>
        Check(main + "\n", subs, "0 50");

    [Theory]
    [InlineData("With Fl\nLSet Fl = Fl2\nDebug.Print .X\n.X = 50\nEnd With\nDebug.Print Fl.X", "")]
    [InlineData("P Fl.X\nDebug.Print Fl.X", "Sub P(n As Long)\nLSet Fl = Fl2\nDebug.Print n\nn = 50\nEnd Sub\n")]
    [InlineData("Debug.Print Result().X", "Function Result() As Rec\nFill Result, 7\nWith Result\nResult = Other\nDebug.Print .X\n.X = 50\nEnd With\nEnd Function\n")]
    public Task LSet_and_a_Functions_result_too(string main, string subs) => Check(main + "\n", subs, "40 50");

    // The call holds an element of an array in a Variant field, so the record it's in can't be replaced.
    [Theory]
    [InlineData("R.V(0)", "R = Other", "10 7 50")]
    [InlineData("U(1).V(0)", "U(1) = Other", "10 7 50")]
    [InlineData("D(1).V(0)", "D(1) = Other", "10 7 50")]
    [InlineData("H.In2.V(0)", "H.In2 = Other", "10 7 50")]
    [InlineData("H.In2.V(0)", "H = H2", "10 7 50")]
    [InlineData("H.B(1).V(0)", "H = H2", "10 7 50")]
    [InlineData("U(1).V(0)", "Erase U", "10 7 50")]
    [InlineData("U(1).V(0)", "U(2) = Other", "0 7 50")]
    public Task An_array_a_call_is_using_keeps_the_record(string element, string store, string expected) =>
        Check($"{element[..^3]} = Array(7, 7)\nP {element}\nDebug.Print {element}\n",
            $"Sub P(q As Variant)\nOn Error Resume Next\n{store}\nDebug.Print Err.Number\nDebug.Print q\nq = 50\nEnd Sub\n", expected);

    [Fact]
    public async Task The_old_records_object_ends_at_the_store_and_the_new_one_is_held_once()
    {
        await RunClasses(Before + """
            Dim c As Thing
            Set c = New Thing: c.Nm = "old": Set R.O = c
            Set c = New Thing: c.Nm = "new": Set Other.O = c
            Set c = Nothing
            With R
                Debug.Print "storing"
                R = Other
                Debug.Print "stored, With holds " & .O.Nm
                Set .O = Nothing
                Debug.Print "R.O Is Nothing=" & (R.O Is Nothing) & " Other.O Is Nothing=" & (Other.O Is Nothing)
            End With
            Set Other.O = Nothing
            Debug.Print "end"
            """ + After, ("Thing", "Public Nm As String\nPrivate Sub Class_Terminate()\nDebug.Print Nm & \" ends\"\nEnd Sub\n"));

        AssertDebugLog(["storing", "old ends", "stored, With holds new", "R.O Is Nothing=True Other.O Is Nothing=False", "new ends", "end"]);
    }

    [Fact]
    public async Task A_classs_own_record()
    {
        await RunClasses("Dim c As New Keeper\nc.WithStore\n", ("Keeper", """
            Private Type Inner
                X As Long
            End Type
            Private Type Rec
                X As Long
                In1 As Inner
            End Type
            Private M As Rec, Other As Rec
            Public Sub WithStore()
                M.In1.X = 7: Other.In1.X = 40
                With M.In1
                    M = Other
                    Debug.Print "reads " & .X
                    .X = 50
                End With
                Debug.Print "after " & M.In1.X
            End Sub
            """));

        AssertDebugLog(["reads 40", "after 50"]);
    }

    // A held element of a Variant field's array keeps every record and array around it as it is, a dynamic array's included. A whole
    // record held keeps a dynamic array, and not a fixed one: VB6 empties that where it is. Measured native and p-code (#8031).
    [Theory]
    [InlineData("HoldV C.List(1).Payload(0)", "C = B", 10, 7)]
    [InlineData("HoldV C.List(1).Payload(0)", "Erase C.List", 10, 7)]
    [InlineData("HoldV C.List(1).Payload(0)", "ReDim C.List(1 To 3)", 10, 7)]
    [InlineData("HoldV C.List(1).Payload(0)", "C.List(1) = B.List(1)", 10, 7)]
    [InlineData("HoldV C.List(1).Payload(0)", "C.List = B.List", 10, 7)]
    [InlineData("HoldV C.List(1).Payload(0)", "C.List(1).Payload = 5", 10, 7)]
    [InlineData("HoldV F.List(1).Payload(0)", "F = G", 10, 7)]
    [InlineData("HoldV DI(1).Payload(0)", "DI = EI", 10, 7)]
    [InlineData("HoldV DI(1).Payload(0)", "DI(1) = EI(1)", 10, 7)]
    [InlineData("HoldV DI(1).Payload(0)", "Erase DI", 10, 7)]
    [InlineData("HoldR P(1)", "Erase P", 0, 0)]
    [InlineData("HoldR P(1)", "P(1) = P(2)", 0, 40)]
    [InlineData("HoldR D(1)", "Erase D", 10, 7)]
    [InlineData("HoldR D(1)", "D = E", 10, 7)]
    [InlineData("HoldI Items(1)", "Erase Items", 0, 0)]
    [InlineData("HoldI F.List(1)", "Erase F.List", 0, 0)]
    public async Task What_is_held_decides_which_stores_are_locked(string hold, string store, int error, int reads)
    {
        await Run($$"""
            Private Type Item
                Payload As Variant
                X As Long
            End Type
            Private Type Box
                List() As Item
                X As Long
            End Type
            Private Type FixedBox
                List(1 To 2) As Item
                X As Long
            End Type
            Private Type Plain
                X As Long
            End Type
            Private C As Box, B As Box, F As FixedBox, G As FixedBox
            Private Items(1 To 2) As Item, P(1 To 2) As Plain, D() As Plain, E() As Plain, DI() As Item, EI() As Item
            ReDim C.List(1 To 2): ReDim B.List(1 To 2): ReDim D(1 To 2): ReDim E(1 To 2): ReDim DI(1 To 2): ReDim EI(1 To 2)
            C.List(1).Payload = Array(7, 8): B.List(1).Payload = Array(40, 41)
            F.List(1).Payload = Array(7, 8): G.List(1).Payload = Array(40, 41): F.List(1).X = 7
            Items(1).Payload = Array(7, 8): Items(1).X = 7: P(1).X = 7: P(2).X = 40: D(1).X = 7: E(1).X = 40
            DI(1).Payload = Array(7, 8): EI(1).Payload = Array(40, 41)
            {{hold}}
            Debug.Print CStr({{hold[6..]}}{{(hold.StartsWith("HoldV") ? "" : ".X")}})
            Private Sub HoldV(ByRef r As Variant)
                Store
                Debug.Print CStr(r)
                r = 50
            End Sub
            Private Sub HoldR(ByRef r As Plain)
                Store
                Debug.Print CStr(r.X)
                r.X = 50
            End Sub
            Private Sub HoldI(ByRef r As Item)
                Store
                Debug.Print CStr(r.X)
                r.X = 50
            End Sub
            Private Sub Store()
                Dim er As Long
                On Error Resume Next
                {{store}}
                er = Err.Number
                Debug.Print CStr(er)
            End Sub
            """);

        AssertDebugLog([error.ToString(), reads.ToString(), "50"]);
    }
}
