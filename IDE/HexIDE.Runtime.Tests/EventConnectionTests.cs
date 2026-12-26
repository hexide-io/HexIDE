namespace HexIDE.Runtime.Tests;

/// <summary>
/// Which <c>WithEvents</c> variables hear an object, whoever sets them, and what the listeners share (#8018). Each expected line is what
/// the same program wrote on VB6 SP6 on 2026-12-24, native and p-code alike
/// (docs/vb6-fidelity-oracle/custom-events--event--raiseevent--withevents.md).
/// </summary>
public class EventConnectionTests : BaseVBTestFixture
{
    private const string Events = """
        Public Event Ev()
        Public Event Tick(ByRef Cancel As Boolean)
        Public Event Num(ByRef n As Long)
        Public Event NumV(ByVal n As Long)
        Public Event Txt(ByRef s As String)
        Public Event Vr(ByRef v As Variant)
        Public Event Ob(ByRef o As Thing)
        Public Event ObMe(ByRef o As Source)
        Public Event Any(ByRef o As Object)
        Public Tag As String
        Public Sub Fire()
            RaiseEvent Ev
        End Sub

        """;

    private const string Source = Events + """
        Private Type Rec
            F As String * 2
            C As Collection
        End Type
        Private Const K As Long = 3
        Private fs As String * 2, fa(1 To 2) As String * 2, ca(1 To 2) As Collection, r As Rec
        Public Counter As Long
        Public Property Get P() As Long
            P = 40
        End Property
        Public Sub FireWith(ByVal what As String)
            Dim b As Boolean, n As Long, s As String, v As Variant, t As Thing, c As Collection
            Select Case what
            Case "Tick(False)": RaiseEvent Tick(False)
            Case "Tick(0)": RaiseEvent Tick(0)
            Case "Tick(b)": RaiseEvent Tick(b)
                Lg "after " & b
            Case "Tick((b))": RaiseEvent Tick((b))
                Lg "after " & b
            Case "Num(5)": RaiseEvent Num(5)
            Case "Num(n + 1)": RaiseEvent Num(n + 1)
                Lg "after " & n
            Case "Num(Me.P)": RaiseEvent Num(Me.P)
            Case "Num(text)": RaiseEvent Num("7")
            Case "Num(2.6)": RaiseEvent Num(2.6)
            Case "Num(K)": RaiseEvent Num(K)
            Case "NumV(5)": RaiseEvent NumV(5)
            Case "Txt(text)": RaiseEvent Txt("x")
            Case "Txt(s & b)": s = "a": RaiseEvent Txt(s & "b")
                Lg "after " & s
            Case "Txt(12)": RaiseEvent Txt(12)
            Case "Vr(5)": RaiseEvent Vr(5)
            Case "Vr(v)": v = 5: RaiseEvent Vr(v)
                Lg "after " & v
            Case "Ob(New Thing)": RaiseEvent Ob(New Thing)
                Lg "after"
            Case "Ob(t)": Set t = New Thing: RaiseEvent Ob(t)
                Lg "after " & (t Is Nothing)
            Case "ObMe(Me)": RaiseEvent ObMe(Me)
            Case "Any(c)": Set c = New Collection: c.Add New Thing: RaiseEvent Any(c)
                Lg "after " & (c Is Nothing)
            Case "Any(ca(1))": Set ca(1) = New Collection: ca(1).Add New Thing: RaiseEvent Any(ca(1))
                Lg "after " & (ca(1) Is Nothing)
            Case "Any(r.C)": Set r.C = New Collection: r.C.Add New Thing: RaiseEvent Any(r.C)
                Lg "after " & (r.C Is Nothing)
            Case "NumV(Counter)": Counter = 5: RaiseEvent NumV(Counter)
                Lg "after " & Counter
            Case "Txt(fa(1))": fa(1) = "hi": RaiseEvent Txt(fa(1))
                Lg "after " & fa(1)
            Case "Txt(r.F)": r.F = "hi": RaiseEvent Txt(r.F)
                Lg "after " & r.F
            Case "Txt(fixed)": fs = "hi": RaiseEvent Txt(fs)
                Lg "after " & fs
            End Select
        End Sub

        """;

    private const string Listener = """
        Public WithEvents A As Source
        Public Nm As String, FireLast As Boolean, DropOb As Boolean, Act As String, Times As Integer
        Public Oth As Listener, Src As Source
        Public Sub OwnObject(ByVal o As Object)
            Set A = o
        End Sub
        Public Sub Inside(ByVal s As Source)
            Set Me.A = s
        End Sub
        Private Sub A_Ev()
            Lg Nm
            If Times = 0 Then Exit Sub
            Times = Times - 1
            Select Case Act
            Case "let go": Set Oth.A = Nothing
            Case "connect": Set Oth.A = Src
            Case "reconnect": Set Oth.A = Nothing: Set Oth.A = Src
            Case "again": Set Oth.A = Src
            Case "another": Another
            Case "end": Set Keeper.L = Nothing
            End Select
        End Sub
        Private Sub Another()
            Dim n As Listener
            Set n = New Listener: n.Nm = Nm & "+": Set n.Src = Src: n.Times = Times: n.Act = "another"
            Set n.A = Src
            Keep.Add n
        End Sub
        Private Sub A_Tick(Cancel As Boolean)
            Lg Nm & " " & Cancel: Cancel = True
        End Sub
        Private Sub A_Num(n As Long)
            Lg Nm & " " & n: n = n + 1
        End Sub
        Private Sub A_NumV(ByVal n As Long)
            Lg Nm & " " & n: n = n + 1: A.Counter = 42
        End Sub
        Private Sub A_Txt(s As String)
            Lg Nm & " " & s: s = IIf(s = "hi", "xy", s & "!")
        End Sub
        Private Sub A_Vr(v As Variant)
            Lg Nm & " " & TypeName(v) & " " & v: v = "[" & v & "]"
        End Sub
        Private Sub A_Ob(o As Thing)
            Lg Nm & " " & (o Is Nothing)
            If DropOb Then Set o = Nothing: Lg Nm & " dropped it"
        End Sub
        Private Sub A_ObMe(o As Source)
            Lg Nm & " " & (o Is Nothing)
            If DropOb Then Set o = Nothing: Lg Nm & " dropped it"
        End Sub
        Private Sub A_Any(o As Object)
            Lg Nm & " " & (o Is Nothing)
            Set o = Nothing: Lg Nm & " dropped it"
        End Sub
        Private Sub SetIt(t As Source, ByVal s As Source)
            Set t = s
        End Sub
        Public Sub ByRefSet(ByVal s As Source)
            SetIt A, s
        End Sub
        Private Sub Class_Terminate()
            Lg Nm & " ends"
            If FireLast Then A.Fire: Lg Nm & " fired"
        End Sub

        """;

    private const string Helpers = """
        Public Sub Lg(ByVal s As String)
            Buf = Buf & IIf(Len(Buf), ", ", "") & s
        End Sub
        Public Sub Out()
            Debug.Print Buf: Buf = ""
        End Sub
        Public Function NewL(ByVal n As String) As Listener
            Set NewL = New Listener: NewL.Nm = n
        End Function

        """;

    private Task RunWith(string main) => RunClasses(
        "Public Buf As String, Keep As New Collection, Keeper As New Holder\nDim Several(1 To 2) As Listener\nDim s As Source, s2 As Source, L1 As Listener, L2 As Listener, L3 As Listener, v As Variant, o As Object, H As Holder\n"
        + "Set s = New Source: s.Tag = \"s\": Set s2 = New Source: s2.Tag = \"s2\": Set L1 = NewL(\"L1\"): Set L2 = NewL(\"L2\"): Set L3 = NewL(\"L3\"): Set H = New Holder\n"
        + main + "\n" + Helpers,
        ("Source", Source), ("Other", Events), ("Listener", Listener), ("Holder", "Public L As Listener\n"),
        ("Thing", "Private Sub Class_Terminate()\nLg \"Thing ends\"\nEnd Sub\n"));

    [Theory]
    [InlineData("Set L1.A = s")]
    [InlineData("L1.Inside s")]
    [InlineData("With L1: Set .A = s: End With")]
    [InlineData("Set H.L = L1: Set H.L.A = s")]
    [InlineData("Set Keeper.L = L1: Set Module1.Keeper.L.A = s")]
    [InlineData("Set Several(1) = L1: Set Several(1).A = s")]
    [InlineData("Set v = L1: Set v.A = s")]
    [InlineData("Set o = L1: Set o.A = s")]
    [InlineData("CallByName L1, \"A\", 8, s")]
    public async Task A_variable_set_from_outside_its_class_hears_the_object_until_it_is_set_to_another(string set)
    {
        await RunWith($"{set}\ns.Fire: Out\nSet L1.A = s2: s.Fire: Out\ns2.Fire: Out\nSet L1.A = Nothing: s2.Fire: Out");

        AssertDebugLog(["L1", "", "L1", ""]);
    }

    [Theory]
    [InlineData("L1.ByRefSet s2", "s", "L1", "")]
    [InlineData("L1.ByRefSet Nothing", "s", "L1", "")]
    [InlineData("L1.ByRefSet s2: Set L1.A = s", "s", "L1", "")]
    [InlineData("L1.ByRefSet s2: Set L1.A = s2", "s2", "", "L1")]
    public async Task A_procedure_given_it_ByRef_gets_a_copy(string what, string holds, string s, string s2)
    {
        await RunWith($"L1.OwnObject s: {what}: Debug.Print L1.A.Tag\ns.Fire: Out\ns2.Fire: Out");

        AssertDebugLog([holds, s, s2]);
    }

    [Theory]
    [InlineData("Set L1.A = Nothing")]
    [InlineData("CallByName L1, \"A\", 8, Nothing")]
    [InlineData("Set o = L1: Set o.A = Nothing")]
    public async Task One_the_class_set_itself_is_let_go_from_outside(string letGo)
    {
        await RunWith($"L1.OwnObject s: s.Fire: Out\n{letGo}: s.Fire: Out");

        AssertDebugLog(["L1", ""]);
    }

    [Fact]
    public async Task A_public_WithEvents_variable_is_read_through_a_Variant()
    {
        await RunWith("Set L1.A = s: Set v = L1\nDebug.Print v.A.Tag");

        AssertDebugLog(["s"]);
    }

    [Fact]
    public async Task An_object_of_another_class_is_refused_and_the_old_connection_stays()
    {
        await RunWith("""
            Dim x As Other
            Set x = New Other: Set o = x: Set L1.A = s
            On Error Resume Next
            L1.OwnObject x: Lg CStr(Err.Number): Err.Clear
            Lg L1.A.Tag: s.Fire: x.Fire: Out
            Set L1.A = o: Lg CStr(Err.Number): Err.Clear
            Lg L1.A.Tag: s.Fire: x.Fire: Out
            """);

        AssertDebugLog(["13, s, L1", "13, s, L1"]);
    }

    [Theory]
    [InlineData("Err")]
    [InlineData("App")]
    [InlineData("Screen")]
    [InlineData("New Collection")]
    [InlineData("New Thing")]
    public async Task None_of_VBs_own_objects_goes_in(string wrong)
    {
        await RunWith($"On Error Resume Next\nSet L1.A = s: Set o = {wrong}: Set L1.A = o: Lg CStr(Err.Number): Err.Clear\nL1.OwnObject o: Lg CStr(Err.Number)\n"
            + "Set o = Nothing: Buf = Replace(Buf, \", Thing ends\", \"\"): s.Fire: Out");

        AssertDebugLog(["13, 13, L1"]);
    }

    // HexIDE's own rule: VB6 wasn't asked what an error in a Class_Terminate does here.
    [Fact]
    public async Task An_error_as_one_object_ends_does_not_keep_the_others()
    {
        await RunClasses("""
            Public Buf As String
            Dim s As Two, L1 As Ear
            Set s = New Two: Set L1 = New Ear: Set L1.A = s
            On Error Resume Next
            s.Fire
            Debug.Print Buf
            Public Sub Lg(ByVal s As String)
                Buf = Buf & s & ";"
            End Sub
            """,
            ("Two", """
                Public Event Both(ByRef a As Object, ByRef b As Object)
                Public Sub Fire()
                    Dim c As Collection, d As Collection
                    Set c = New Collection: c.Add New Bad
                    Set d = New Collection: d.Add New Good
                    RaiseEvent Both(c, d)
                End Sub
                """),
            ("Ear", "Public WithEvents A As Two\nPrivate Sub A_Both(x As Object, y As Object)\nSet x = Nothing: Set y = Nothing\nEnd Sub\n"),
            ("Bad", "Private Sub Class_Terminate()\nLg \"bad ends\": Err.Raise 5\nEnd Sub\n"),
            ("Good", "Private Sub Class_Terminate()\nLg \"good ends\"\nEnd Sub\n"));

        AssertDebugLog(["bad ends;good ends;"]);
    }

    [Theory]
    [InlineData("Tick(False)", "L1 False, L2 True")]
    [InlineData("Tick(0)", "L1 False, L2 True")]
    [InlineData("Tick(b)", "L1 False, L2 True, after True")]
    [InlineData("Tick((b))", "L1 False, L2 True, after False")]
    [InlineData("Num(5)", "L1 5, L2 6")]
    [InlineData("Num(n + 1)", "L1 1, L2 2, after 0")]
    [InlineData("Num(Me.P)", "L1 40, L2 41")]
    [InlineData("Num(text)", "L1 7, L2 8")]
    [InlineData("Num(2.6)", "L1 3, L2 4")]
    [InlineData("Num(K)", "L1 3, L2 4")]
    [InlineData("NumV(5)", "L1 5, L2 5")]
    [InlineData("Txt(text)", "L1 x, L2 x!")]
    [InlineData("Txt(s & b)", "L1 ab, L2 ab!, after a")]
    [InlineData("Txt(12)", "L1 12, L2 12!")]
    [InlineData("Txt(fixed)", "L1 hi, L2 xy, after xy")]
    [InlineData("Txt(fa(1))", "L1 hi, L2 xy, after xy")]
    [InlineData("Txt(r.F)", "L1 hi, L2 xy, after xy")]
    [InlineData("NumV(Counter)", "L1 5, L2 5, after 42")]
    [InlineData("Vr(5)", "L1 Integer 5, L2 String [5]")]
    [InlineData("Vr(v)", "L1 Integer 5, L2 String [5], after [[5]]")]
    public async Task Listeners_share_what_a_ByRef_argument_holds_whatever_was_written(string argument, string expected)
    {
        await RunWith($"Set L1.A = s: Set L2.A = s\ns.FireWith \"{argument}\": Out\ns.FireWith \"{argument}\": Out");

        AssertDebugLog([expected, expected]);
    }

    [Theory]
    [InlineData("Ob(New Thing)", "", "L1 False, L2 False, Thing ends, after")]
    [InlineData("Ob(New Thing)", "L1", "L1 False, L1 dropped it, Thing ends, L2 True, after")]
    [InlineData("Ob(New Thing)", "L2", "L1 False, L2 False, L2 dropped it, Thing ends, after")]
    [InlineData("Ob(t)", "", "L1 False, L2 False, after False, Thing ends")]
    [InlineData("Ob(t)", "L1", "L1 False, L1 dropped it, Thing ends, L2 True, after True")]
    [InlineData("Ob(t)", "L2", "L1 False, L2 False, L2 dropped it, Thing ends, after True")]
    [InlineData("ObMe(Me)", "L1", "L1 False, L1 dropped it, L2 True")]
    [InlineData("Any(ca(1))", "", "L1 False, L1 dropped it, L2 True, L2 dropped it, Thing ends, after True")]
    [InlineData("Any(r.C)", "", "L1 False, L1 dropped it, L2 True, L2 dropped it, Thing ends, after True")]
    [InlineData("Any(c)", "", "L1 False, L1 dropped it, L2 True, L2 dropped it, Thing ends, after True")]
    public async Task An_object_a_handler_lets_go_of_ends_as_that_handler_returns(string argument, string drops, string expected)
    {
        await RunWith("Set L1.A = s: Set L2.A = s\n" + (drops == "" ? "" : drops + ".DropOb = True\n") + $"s.FireWith \"{argument}\": Out\nDebug.Print s Is Nothing");

        AssertDebugLog([expected, false]);
    }

    // The first line is the event in which it happens, the second the next one.
    [Theory]
    [InlineData("L1.Act = \"let go\": Set L1.Oth = L2", "L1", "L1")]
    [InlineData("L2.Act = \"let go\": Set L2.Oth = L1", "L1, L2", "L2")]
    [InlineData("L1.Act = \"let go\": Set L1.Oth = L1", "L1, L2", "L2")]
    [InlineData("L1.Act = \"connect\": Set L1.Oth = L3", "L1, L2, L3", "L1, L2, L3")]
    [InlineData("L2.Act = \"connect\": Set L2.Oth = L3", "L1, L2, L3", "L1, L2, L3")]
    [InlineData("L1.Act = \"reconnect\": Set L1.Oth = L2", "L1, L2", "L1, L2")]
    [InlineData("L1.Act = \"reconnect\": Set L1.Oth = L1", "L1, L2, L1", "L2, L1")]
    public async Task Connecting_and_letting_go_count_from_that_moment(string what, string then, string next)
    {
        await RunWith("Set L1.A = s: Set L2.A = s: Set L1.Src = s: Set L2.Src = s: L1.Times = 1: L2.Times = 1\n" + what
            + "\ns.Fire: Out\nL1.Times = 0: L2.Times = 0: s.Fire: Out\nSet L1.Oth = Nothing: Set L2.Oth = Nothing");

        AssertDebugLog([then, next]);
    }

    [Theory]
    [InlineData("L1", "again", "L1, L2, L1, L1, L1", "L2, L1")]
    [InlineData("L1", "reconnect", "L1, L2, L1, L1, L1", "L2, L1")]
    [InlineData("L2", "again", "L1, L2, L2, L2, L2", "L1, L2")]
    [InlineData("L2", "reconnect", "L1, L2, L2, L2, L2", "L1, L2")]
    public async Task A_handler_that_connects_again_is_heard_again(string who, string act, string then, string next)
    {
        await RunWith($"Set L1.A = s: Set L2.A = s\n{who}.Act = \"{act}\": Set {who}.Src = s: Set {who}.Oth = {who}: {who}.Times = 3\n"
            + $"s.Fire: Out\ns.Fire: Out\nSet {who}.Oth = Nothing");

        AssertDebugLog([then, next]);
    }

    [Fact]
    public async Task Listeners_made_during_the_event_hear_it_too()
    {
        await RunWith("Set L1.A = s: Set L1.Src = s: L1.Act = \"another\": L1.Times = 6\ns.Fire: Out\nL1.Times = 0: s.Fire: Out");

        AssertDebugLog(["L1, L1+, L1++, L1+++, L1++++, L1+++++, L1++++++",
            "L1, L1+, L1++, L1+++, L1++++, L1+++++, L1++++++, L1++, L1+++, L1++++, L1+++++, L1+++, L1++++, L1+++++, L1++++, L1+++++, L1+++++"]);
    }

    [Theory]
    [InlineData("Set L1.A = s", "L2, L1")]
    [InlineData("Set L2.A = L2.A", "L1, L2")]
    public async Task Setting_it_to_what_it_holds_moves_it_to_the_end(string again, string expected)
    {
        await RunWith($"Set L1.A = s: Set L2.A = s: {again}: s.Fire: Out");

        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task A_listener_hears_what_its_own_Class_Terminate_raises()
    {
        await RunWith("Set L1.A = s: Set L2.A = s: Set L3.A = s: L2.FireLast = True\nSet L2 = Nothing: Out\ns.Fire: Out");

        AssertDebugLog(["L2 ends, L1, L2, L3, L2 fired", "L1, L3"]);
    }

    [Fact]
    public async Task A_listener_that_ends_while_only_it_and_another_hold_the_source()
    {
        await RunWith("Set L1.A = s: Set L3.A = s: L1.FireLast = True: Set s = Nothing\nSet L1 = Nothing: Out");

        AssertDebugLog(["L1 ends, L1, L3, L1 fired"]);
    }

    [Fact]
    public async Task One_that_an_earlier_handler_ends_does_not_hear_the_event()
    {
        await RunWith("Set L1.A = s: Set L2.A = s: Set Keeper.L = L2: Set L2 = Nothing\nL1.Act = \"end\": L1.Times = 1\ns.Fire: Out\ns.Fire: Out");

        AssertDebugLog(["L1, L2 ends", "L1"]);
    }
}
