using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// What an object parameter or result takes, by the type it's declared as, from a Variant or an <c>As Object</c> variable (#8229). Each
/// log is VB6's own, measured on SP6, native and p-code alike, on 2026-12-23. The forms' and controls' part is in the Integration
/// tests.
/// </summary>
public class ObjectArgumentTests : BaseVBTestFixture
{
    private const string K = "Public X As Long";
    private const string IShape = "Public Sub Draw()\nEnd Sub";
    private const string Disc = "Implements IShape\nPrivate Sub IShape_Draw()\nEnd Sub";

    // A Sub, a method and a Function's result of each type. For each value the log has what the Sub did, what the method called
    // through an object variable did, and what a Set of the result raised.
    private const string EveryType = """
        Main
        Public r As String
        Public h As Holder
        Function MakeShape() As IShape
            Set MakeShape = New Disc
        End Function
        Sub VK(ByVal p As K)
            r = "ran"
        End Sub
        Function RK(ByVal x As Variant) As K
            Set RK = x
        End Function
        Sub VOther(ByVal p As Other)
            r = "ran"
        End Sub
        Function ROther(ByVal x As Variant) As Other
            Set ROther = x
        End Function
        Sub VIShape(ByVal p As IShape)
            r = "ran"
        End Sub
        Function RIShape(ByVal x As Variant) As IShape
            Set RIShape = x
        End Function
        Sub VObject(ByVal p As Object)
            r = "ran"
        End Sub
        Function RObject(ByVal x As Variant) As Object
            Set RObject = x
        End Function
        Sub VCollection(ByVal p As Collection)
            r = "ran"
        End Sub
        Function RCollection(ByVal x As Variant) As Collection
            Set RCollection = x
        End Function
        Sub VVariant(ByVal p As Variant)
            r = "ran"
        End Sub
        Function RVariant(ByVal x As Variant) As Variant
            Set RVariant = x
        End Function
        Public Sub RunAll()
            Dim v As Variant, o As Object, w As Variant, s As String
            Set h = New Holder
            On Error Resume Next
            v = Empty: Set v = New K: s = "K |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = New Disc: s = "Disc |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = MakeShape(): s = "IShape view |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = New Collection: s = "Collection |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = Nothing: s = "Nothing |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: v = 5: s = "5 |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: v = "abc": s = "text |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: v = Empty: s = "Empty |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: v = Null: s = "Null |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            Debug.Print "end"
        End Sub
        Sub Main()
            RunAll
        End Sub
        """;

    private const string Holder = """
        Public Sub VK(ByVal p As K)
            r = "ran"
        End Sub
        Public Sub VOther(ByVal p As Other)
            r = "ran"
        End Sub
        Public Sub VIShape(ByVal p As IShape)
            r = "ran"
        End Sub
        Public Sub VObject(ByVal p As Object)
            r = "ran"
        End Sub
        Public Sub VCollection(ByVal p As Collection)
            r = "ran"
        End Sub
        Public Sub VVariant(ByVal p As Variant)
            r = "ran"
        End Sub
        """;

    [Fact]
    public async Task Each_type_given_each_kind_of_value()
    {
        await RunModulesAndClasses(EveryType, [], [("K", K), ("Other", K), ("IShape", IShape), ("Disc", Disc), ("Holder", Holder)]);
        Logged().Should().Equal("""
            K | K:ran0/ran0/0 Other:13/13/13 IShape:13/13/13 Object:ran0/ran0/0 Collection:13/13/13 Variant:ran0/ran0
            Disc | K:13/13/13 Other:13/13/13 IShape:ran0/ran0/0 Object:ran0/ran0/0 Collection:13/13/13 Variant:ran0/ran0
            IShape view | K:13/13/13 Other:13/13/13 IShape:ran0/ran0/0 Object:ran0/ran0/0 Collection:13/13/13 Variant:ran0/ran0
            Collection | K:13/13/13 Other:13/13/13 IShape:13/13/13 Object:ran0/ran0/0 Collection:ran0/ran0/0 Variant:ran0/ran0
            Nothing | K:ran0/ran0/0 Other:ran0/ran0/0 IShape:ran0/ran0/0 Object:ran0/ran0/0 Collection:ran0/ran0/0 Variant:ran0/ran0
            5 | K:424/13/424 Other:424/13/424 IShape:424/13/424 Object:424/13/424 Collection:424/13/424 Variant:ran0/ran0
            text | K:424/13/424 Other:424/13/424 IShape:424/13/424 Object:424/13/424 Collection:424/13/424 Variant:ran0/ran0
            Empty | K:424/13/424 Other:424/13/424 IShape:424/13/424 Object:424/13/424 Collection:424/13/424 Variant:ran0/ran0
            Null | K:424/13/424 Other:424/13/424 IShape:424/13/424 Object:424/13/424 Collection:424/13/424 Variant:ran0/ran0
            end
            """.ReplaceLineEndings("\n").Split('\n'));
    }

    private IEnumerable<string?> Logged() => debug.Select(line => line.Value?.ToString()?.TrimEnd());

    // Early and late-bound, ByVal, ByRef, Optional and Property Set: a refused call never runs, and lets go of what it was given.
    private const string Calls = """
        Main
        Public Function MadeV(ByVal t As String) As Variant
            Dim k As New K
            k.Tag = t: Set MadeV = k
        End Function
        Public Function MadeO(ByVal t As String) As Object
            Dim k As New K
            k.Tag = t: Set MadeO = k
        End Function
        Public Function MadeOther() As Object
            Set MadeOther = New Other
        End Function
        Public Sub ByR(p As Other)
            Debug.Print "    in ByR " & TypeName(p)
        End Sub
        Public Sub ByRSet(p As Other)
            Set p = New Other
        End Sub
        Public Sub Opt(Optional ByVal p As Other)
            Debug.Print "    in Opt " & TypeName(p)
        End Sub
        Public Sub Two(ByVal a As K, ByVal b As Other)
            Debug.Print "    in Two " & TypeName(a) & " " & TypeName(b)
        End Sub
        Public Function ResultHeld(ByVal v As Variant) As Other
            On Error Resume Next
            Set ResultHeld = New Other
            Set ResultHeld = v
            Debug.Print "    inside " & Err.Number & " " & TypeName(ResultHeld)
        End Function
        Sub Main()
            Dim h As Object, e As New Holder, v As Variant, o As Object
            Set h = e
            On Error Resume Next
            Debug.Print "ByR MadeO(""a"")": Err.Clear: ByR MadeO("a"): Debug.Print "  err " & Err.Number
            Debug.Print "ByR MadeV(""b"")": Err.Clear: ByR MadeV("b"): Debug.Print "  err " & Err.Number
            Debug.Print "ByR MadeOther()": Err.Clear: ByR MadeOther(): Debug.Print "  err " & Err.Number
            Debug.Print "ByR Nothing": Err.Clear: ByR Nothing: Debug.Print "  err " & Err.Number
            Debug.Print "Opt MadeO(""c"")": Err.Clear: Opt MadeO("c"): Debug.Print "  err " & Err.Number
            Debug.Print "Opt": Err.Clear: Opt: Debug.Print "  err " & Err.Number
            Debug.Print "Opt MadeV(""d"")": Err.Clear: Opt MadeV("d"): Debug.Print "  err " & Err.Number
            Debug.Print "Two MadeOther(), MadeO(""g"")": Err.Clear: Two MadeOther(), MadeO("g"): Debug.Print "  err " & Err.Number
            Debug.Print "e.ByR MadeO(""h"")": Err.Clear: e.ByR MadeO("h"): Debug.Print "  err " & Err.Number
            Debug.Print "Set e.Prop = MadeO(""i"")": Err.Clear: Set e.Prop = MadeO("i"): Debug.Print "  err " & Err.Number
            Debug.Print "h.ByR MadeO(""j"")": Err.Clear: h.ByR MadeO("j"): Debug.Print "  err " & Err.Number
            Debug.Print "h.Opt MadeO(""k"")": Err.Clear: h.Opt MadeO("k"): Debug.Print "  err " & Err.Number
            Debug.Print "Set h.Prop = MadeO(""l"")": Err.Clear: Set h.Prop = MadeO("l"): Debug.Print "  err " & Err.Number
            Debug.Print "h.Two MadeO(""m""), MadeO(""n"")": Err.Clear: h.Two MadeO("m"), MadeO("n"): Debug.Print "  err " & Err.Number
            Debug.Print "Set o = MadeO(""p""): h.ByR o": Err.Clear: Set o = MadeO("p"): h.ByR o: Debug.Print "  err " & Err.Number
            Debug.Print "Set o = Nothing": Err.Clear: Set o = Nothing: Debug.Print "  err " & Err.Number
            Debug.Print "Set v = MadeV(""q""): h.ByR v": Err.Clear: Set v = MadeV("q"): h.ByR v: Debug.Print "  err " & Err.Number
            Debug.Print "v = Empty": Err.Clear: v = Empty: Debug.Print "  err " & Err.Number
            Debug.Print "v = 5: h.ByR v": Err.Clear: v = 5: h.ByR v: Debug.Print "  err " & Err.Number
            Debug.Print "Set o = ResultHeld(MadeO(""r""))": Err.Clear: Set o = ResultHeld(MadeO("r")): Debug.Print "  err " & Err.Number
            Debug.Print "Set o = Nothing": Err.Clear: Set o = Nothing: Debug.Print "  err " & Err.Number
            Debug.Print "ByR (MadeO(""s""))": Err.Clear: ByR (MadeO("s")): Debug.Print "  err " & Err.Number
            Debug.Print "end"
        End Sub
        """;

    private const string Taker = """
        Public Sub ByR(p As Other)
            Debug.Print "    in ByR " & TypeName(p)
        End Sub
        Public Sub Opt(Optional ByVal p As Other)
            Debug.Print "    in Opt " & TypeName(p)
        End Sub
        Public Property Set Prop(ByVal p As Other)
            Debug.Print "    in Prop " & TypeName(p)
        End Property
        Public Sub Two(ByVal a As K, ByVal b As Other)
            Debug.Print "    in Two " & TypeName(a) & " " & TypeName(b)
        End Sub
        """;

    private const string Tagged = """
        Public Tag As String
        Private Sub Class_Terminate()
            Debug.Print "gone " & Tag
        End Sub
        """;

    [Fact]
    public async Task A_refused_call_leaves_nothing_behind()
    {
        await RunModulesAndClasses(Calls, [], [("K", Tagged), ("Other", K), ("Holder", Taker)]);
        Logged().Should().Equal("""
            ByR MadeO("a")
            gone a
              err 13
            ByR MadeV("b")
            gone b
              err 13
            ByR MadeOther()
                in ByR Other
              err 0
            ByR Nothing
                in ByR Nothing
              err 0
            Opt MadeO("c")
            gone c
              err 13
            Opt
                in Opt Nothing
              err 0
            Opt MadeV("d")
            gone d
              err 13
            Two MadeOther(), MadeO("g")
            gone g
              err 13
            e.ByR MadeO("h")
            gone h
              err 13
            Set e.Prop = MadeO("i")
            gone i
              err 13
            h.ByR MadeO("j")
            gone j
              err 13
            h.Opt MadeO("k")
            gone k
              err 13
            Set h.Prop = MadeO("l")
            gone l
              err 13
            h.Two MadeO("m"), MadeO("n")
            gone m
            gone n
              err 13
            Set o = MadeO("p"): h.ByR o
              err 13
            Set o = Nothing
            gone p
              err 0
            Set v = MadeV("q"): h.ByR v
              err 13
            v = Empty
            gone q
              err 0
            v = 5: h.ByR v
              err 13
            Set o = ResultHeld(MadeO("r"))
                inside 13 Other
            gone r
              err 13
            Set o = Nothing
              err 0
            ByR (MadeO("s"))
            gone s
              err 438
            end
            """.ReplaceLineEndings("\n").Split('\n'));
    }

    // A Set of another class into a parameter, in the middle of the call: refused, and the caller's variable keeps what it held.
    private const string Sets = """
        Main
        Function MadeK(ByVal t As String) As Object
            Dim k As New K
            k.Tag = t: Set MadeK = k
        End Function
        Sub ByR(p As Other)
            On Error Resume Next
            Set p = MadeK("inside"): Debug.Print "    " & Err.Number & " " & TypeName(p)
        End Sub
        Sub ByV(ByVal p As Other)
            On Error Resume Next
            Set p = MadeK("inside"): Debug.Print "    " & Err.Number & " " & TypeName(p)
        End Sub
        Sub Opt(Optional p As Other)
            On Error Resume Next
            Set p = MadeK("inside"): Debug.Print "    " & Err.Number & " " & TypeName(p)
        End Sub
        Sub Coll(ByVal p As Collection)
            On Error Resume Next
            Set p = MadeK("inside"): Debug.Print "    " & Err.Number & " " & TypeName(p)
        End Sub
        Sub CtlP(ByVal p As Control)
            On Error Resume Next
            Set p = MadeK("inside"): Debug.Print "    " & Err.Number & " " & TypeName(p)
        End Sub
        Sub Main()
            Dim o As Object, k As Other, n As Object
            Set o = New Other: Set k = New Other
            Debug.Print "ByRef, an As Object variable": ByR o: Debug.Print "  " & TypeName(o)
            Debug.Print "ByRef, a variable As Other": ByR k: Debug.Print "  " & TypeName(k)
            Debug.Print "ByRef, New Other": ByR New Other
            Debug.Print "ByRef, an As Object variable holding Nothing": ByR n: Debug.Print "  " & TypeName(n)
            Debug.Print "ByVal": ByV o: Debug.Print "  " & TypeName(o)
            Debug.Print "Optional, left out": Opt
            Debug.Print "ByVal As Collection": Coll New Collection
            Debug.Print "ByVal As Control": CtlP Nothing
            Debug.Print "end"
        End Sub
        """;

    [Fact]
    public async Task A_Set_inside_the_call()
    {
        await RunModulesAndClasses(Sets, [], [("K", Tagged), ("Other", K)]);
        Logged().Should().Equal("""
            ByRef, an As Object variable
            gone inside
                13 Other
              Other
            ByRef, a variable As Other
            gone inside
                13 Other
              Other
            ByRef, New Other
            gone inside
                13 Other
            ByRef, an As Object variable holding Nothing
            gone inside
                13 Nothing
              Nothing
            ByVal
            gone inside
                13 Other
              Other
            Optional, left out
            gone inside
                13 Nothing
            ByVal As Collection
            gone inside
                13 Collection
            ByVal As Control
            gone inside
                13 Nothing
            end
            """.ReplaceLineEndings("\n").Split('\n'));
    }

    // A variable declared As another class is refused as the call runs, too. VB6 compiles it.
    [Theory]
    [InlineData("Dim k As New K: TakesOther k")]
    [InlineData("TakesOther New K")]
    [InlineData("Dim o As Object: Set o = New K: TakesOther o")]
    public async Task A_ByRef_parameter_of_another_class(string call)
    {
        await RunModulesAndClasses($"""
            On Error Resume Next
            {call}
            Debug.Print "err " & Err.Number
            Sub TakesOther(p As Other)
                Debug.Print "ran"
            End Sub
            """, [], [("K", K), ("Other", K)]);
        Logged().Should().Equal("err 13");
    }

    // Not an object's type, or one HexIDE knows nothing of, so nothing is refused.
    [Theory]
    [InlineData("Colour", "2", "Long 2")]
    [InlineData("VbDayOfWeek", "2", "Long 2")]
    [InlineData("StdFont", "Nothing", "Nothing")]
    public async Task A_parameter_that_takes_what_it_took(string type, string given, string expected)
    {
        await RunModulesAndClasses($"""
            Enum Colour
                Red = 1
            End Enum
            Dim v As Variant
            {(given == "Nothing" ? "Set v = Nothing" : "v = " + given)}
            Takes v
            Sub Takes(ByVal p As {type})
                If TypeName(p) = "Nothing" Then Debug.Print "Nothing" Else Debug.Print TypeName(p) & " " & p
            End Sub
            """, [], []);
        Logged().Should().Equal(expected);
    }
}
