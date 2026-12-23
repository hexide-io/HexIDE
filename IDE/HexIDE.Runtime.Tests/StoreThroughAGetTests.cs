using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// `x.M = 5` and `Set x.M = d` where the class has no accessor for it: VB6 runs the Get, and what it returns takes the value
/// through its default member (#7910). Every row is VB6's, SP6, native and p-code alike, 2026-12-23:
/// docs/vb6-fidelity-oracle/indexed-property-get-let-and-set-on-a-class.md, "Storing through a Get, by what it returns".
/// </summary>
public class StoreThroughAGetTests : BaseVBTestFixture
{
    // The receiver's declared type | what the Get returns | the statement | the error, or the compile error | what ran, in order |
    // what the returned object holds afterwards.
    private const string Measured = """
        C1 | DLet | r.PL = 5 | Can't assign to read-only property
        C1 | DLet | r.DoIt = 5 | Expected Function or variable
        C1 | DLet | r.PI = 5 | Argument not optional
        C1 | DLet | Set r.P = d | 450 | get P | Empty
        C1 | DLet | Set r.PL = d | Invalid use of property
        C1 | DLet | Set r.PI(1) = d | 450 | get PI 1 | Empty
        C1 | DLet | Set r.Fn = d | 450 | Fn | Empty
        C1 | DLet | Set r.DoIt = d | Expected Function or variable
        C1 | DLet | r.Foo(1) = 5 | Method or data member not found
        C1 | DLet | Set r.Foo(1) = d | Method or data member not found
        C1 | DLet | Set r.App = d | Method or data member not found
        C1 | DLet | r.App = 5 | Method or data member not found
        C1 | DLet | r.PL(1) = 5 | Can't assign to read-only property
        C1 | 7 | r.F1(1) = 5 | 424 | F1 1
        C1 | Nothing | r.F1(1) = 5 | 91 | F1 1
        C1 | DLet | r.F1(1) = 5 | 0 | F1 1; default Let 5 | Integer 5
        C1 | DPriv | r.F1(1) = 5 | 451 | F1 1; default Get | Empty
        C1 | DFriend | r.F1(1) = 5 | 451 | F1 1; default Get | Empty
        C1 | DGet | r.F1(1) = 5 | 451 | F1 1; default Get | Empty
        C1 | DSet | r.F1(1) = 5 | 451 | F1 1; default Get | Empty
        C1 | DIdx | r.F1(1) = 5 | 449 | F1 1 | Empty
        C1 | DFld | r.F1(1) = 5 | 0 | F1 1 | Integer 5
        C1 | DNone | r.F1(1) = 5 | 438 | F1 1 | -
        C1 | Impl | r.F1(1) = 5 | 0 | F1 1; own Let 5 | own Integer, foo Empty
        C1 | 7 | r.Fn = 5 | 424 | Fn
        C1 | Nothing | r.Fn = 5 | 91 | Fn
        C1 | DLet | r.Fn = 5 | 0 | Fn; default Let 5 | Integer 5
        C1 | DPriv | r.Fn = 5 | 451 | Fn; default Get | Empty
        C1 | DFriend | r.Fn = 5 | 451 | Fn; default Get | Empty
        C1 | DGet | r.Fn = 5 | 451 | Fn; default Get | Empty
        C1 | DSet | r.Fn = 5 | 451 | Fn; default Get | Empty
        C1 | DIdx | r.Fn = 5 | 449 | Fn | Empty
        C1 | DFld | r.Fn = 5 | 0 | Fn | Integer 5
        C1 | DNone | r.Fn = 5 | 438 | Fn | -
        C1 | Impl | r.Fn = 5 | 0 | Fn; own Let 5 | own Integer, foo Empty
        C1 | 7 | r.Fn(1) = 5 | 13 | Fn
        C1 | Nothing | r.Fn(1) = 5 | 91 | Fn
        C1 | DLet | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        C1 | DPriv | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        C1 | DFriend | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        C1 | DGet | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        C1 | DSet | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        C1 | DIdx | r.Fn(1) = 5 | 0 | Fn; default Let 5 | Integer 5
        C1 | DFld | r.Fn(1) = 5 | 451 | Fn | Empty
        C1 | DNone | r.Fn(1) = 5 | 438 | Fn | -
        C1 | Impl | r.Fn(1) = 5 | 451 | Fn | own Empty, foo Empty
        C1 | 7 | r.P = 5 | 424 | get P
        C1 | Nothing | r.P = 5 | 91 | get P
        C1 | DLet | r.P = 5 | 0 | get P; default Let 5 | Integer 5
        C1 | DPriv | r.P = 5 | 451 | get P; default Get | Empty
        C1 | DFriend | r.P = 5 | 451 | get P; default Get | Empty
        C1 | DGet | r.P = 5 | 451 | get P; default Get | Empty
        C1 | DSet | r.P = 5 | 451 | get P; default Get | Empty
        C1 | DIdx | r.P = 5 | 449 | get P | Empty
        C1 | DFld | r.P = 5 | 0 | get P | Integer 5
        C1 | DNone | r.P = 5 | 438 | get P | -
        C1 | Impl | r.P = 5 | 0 | get P; own Let 5 | own Integer, foo Empty
        C1 | 7 | r.P(1) = 5 | 13 | get P
        C1 | Nothing | r.P(1) = 5 | 91 | get P
        C1 | DLet | r.P(1) = 5 | 451 | get P; default Get | Empty
        C1 | DPriv | r.P(1) = 5 | 451 | get P; default Get | Empty
        C1 | DFriend | r.P(1) = 5 | 451 | get P; default Get | Empty
        C1 | DGet | r.P(1) = 5 | 451 | get P; default Get | Empty
        C1 | DSet | r.P(1) = 5 | 451 | get P; default Get | Empty
        C1 | DIdx | r.P(1) = 5 | 0 | get P; default Let 5 | Integer 5
        C1 | DFld | r.P(1) = 5 | 451 | get P | Empty
        C1 | DNone | r.P(1) = 5 | 438 | get P | -
        C1 | Impl | r.P(1) = 5 | 451 | get P | own Empty, foo Empty
        C1 | DLet | r.PD = 5 | 0 | get PD; default Let 5 | Integer 5
        C1 | Nothing | r.PD = 5 | 91 | get PD
        C1 | Impl | r.PF = 5 | 0 | get PF; IFoo Let 5 | own Empty, foo Integer
        C1 | Nothing | r.PF = 5 | 91 | get PF
        C1 | 7 | r.PI(1) = 5 | 424 | get PI 1
        C1 | Nothing | r.PI(1) = 5 | 91 | get PI 1
        C1 | DLet | r.PI(1) = 5 | 0 | get PI 1; default Let 5 | Integer 5
        C1 | DPriv | r.PI(1) = 5 | 451 | get PI 1; default Get | Empty
        C1 | DFriend | r.PI(1) = 5 | 451 | get PI 1; default Get | Empty
        C1 | DGet | r.PI(1) = 5 | 451 | get PI 1; default Get | Empty
        C1 | DSet | r.PI(1) = 5 | 451 | get PI 1; default Get | Empty
        C1 | DIdx | r.PI(1) = 5 | 449 | get PI 1 | Empty
        C1 | DFld | r.PI(1) = 5 | 0 | get PI 1 | Integer 5
        C1 | DNone | r.PI(1) = 5 | 438 | get PI 1 | -
        C1 | Impl | r.PI(1) = 5 | 0 | get PI 1; own Let 5 | own Integer, foo Empty
        C1 | Nothing | r.PO = 5 | 91 | get PO
        C1 | DLet | r.PO = 5 | 0 | get PO; default Let 5 | Integer 5
        C1 | DPriv | r.PO = 5 | 451 | get PO; default Get | Empty
        C1 | DFriend | r.PO = 5 | 451 | get PO; default Get | Empty
        C1 | DGet | r.PO = 5 | 451 | get PO; default Get | Empty
        C1 | DSet | r.PO = 5 | 451 | get PO; default Get | Empty
        C1 | DIdx | r.PO = 5 | 449 | get PO | Empty
        C1 | DFld | r.PO = 5 | 0 | get PO | Integer 5
        C1 | DNone | r.PO = 5 | 438 | get PO | -
        C1 | Impl | r.PO = 5 | 0 | get PO; own Let 5 | own Integer, foo Empty
        Object | 7 | r.P = 5 | 451 | get P
        Object | Nothing | r.P = 5 | 438 | get P
        Object | DLet | r.P = 5 | 0 | get P; default Let 5 | Integer 5
        Object | DPriv | r.P = 5 | 451 | get P; default Get | Empty
        Object | DFriend | r.P = 5 | 451 | get P; default Get | Empty
        Object | DGet | r.P = 5 | 451 | get P; default Get | Empty
        Object | DSet | r.P = 5 | 451 | get P; default Get | Empty
        Object | DIdx | r.P = 5 | 449 | get P | Empty
        Object | DFld | r.P = 5 | 0 | get P | Integer 5
        Object | DNone | r.P = 5 | 438 | get P | -
        Object | Impl | r.P = 5 | 0 | get P; own Let 5 | own Integer, foo Empty
        Variant | 7 | r.P = 5 | 451 | get P
        Variant | Nothing | r.P = 5 | 438 | get P
        Variant | DLet | r.P = 5 | 0 | get P; default Let 5 | Integer 5
        Variant | DPriv | r.P = 5 | 451 | get P; default Get | Empty
        Variant | DFriend | r.P = 5 | 451 | get P; default Get | Empty
        Variant | DGet | r.P = 5 | 451 | get P; default Get | Empty
        Variant | DSet | r.P = 5 | 451 | get P; default Get | Empty
        Variant | DIdx | r.P = 5 | 449 | get P | Empty
        Variant | DFld | r.P = 5 | 0 | get P | Integer 5
        Variant | DNone | r.P = 5 | 438 | get P | -
        Variant | Impl | r.P = 5 | 0 | get P; own Let 5 | own Integer, foo Empty
        Object | Nothing | r.PO = 5 | 438 | get PO
        Object | DLet | r.PO = 5 | 0 | get PO; default Let 5 | Integer 5
        Object | DPriv | r.PO = 5 | 451 | get PO; default Get | Empty
        Object | DFriend | r.PO = 5 | 451 | get PO; default Get | Empty
        Object | DGet | r.PO = 5 | 451 | get PO; default Get | Empty
        Object | DSet | r.PO = 5 | 451 | get PO; default Get | Empty
        Object | DIdx | r.PO = 5 | 449 | get PO | Empty
        Object | DFld | r.PO = 5 | 0 | get PO | Integer 5
        Object | DNone | r.PO = 5 | 438 | get PO | -
        Object | Impl | r.PO = 5 | 0 | get PO; own Let 5 | own Integer, foo Empty
        Object | Impl | r.PF = 5 | 0 | get PF; IFoo Let 5 | own Empty, foo Integer
        Object | Nothing | r.PF = 5 | 438 | get PF
        Object | DLet | r.PD = 5 | 0 | get PD; default Let 5 | Integer 5
        Object | 7 | r.P(1) = 5 | 451 | get P
        Object | Nothing | r.P(1) = 5 | 438 | get P; get P
        Object | DLet | r.P(1) = 5 | 451 | get P; default Get | Empty
        Object | DPriv | r.P(1) = 5 | 451 | get P; default Get | Empty
        Object | DFriend | r.P(1) = 5 | 451 | get P; default Get | Empty
        Object | DGet | r.P(1) = 5 | 451 | get P; default Get | Empty
        Object | DSet | r.P(1) = 5 | 451 | get P; default Get | Empty
        Object | DIdx | r.P(1) = 5 | 0 | get P; default Let 5 | Integer 5
        Object | DFld | r.P(1) = 5 | 451 | get P | Empty
        Object | DNone | r.P(1) = 5 | 438 | get P; get P | -
        Object | Impl | r.P(1) = 5 | 451 | get P | own Empty, foo Empty
        Object | 7 | r.PI(1) = 5 | 451 | get PI 1
        Object | Nothing | r.PI(1) = 5 | 438 | get PI 1; get PI 1
        Object | DLet | r.PI(1) = 5 | 0 | get PI 1; default Let 5 | Integer 5
        Object | DPriv | r.PI(1) = 5 | 451 | get PI 1; default Get | Empty
        Object | DFriend | r.PI(1) = 5 | 451 | get PI 1; default Get | Empty
        Object | DGet | r.PI(1) = 5 | 451 | get PI 1; default Get | Empty
        Object | DSet | r.PI(1) = 5 | 451 | get PI 1; default Get | Empty
        Object | DIdx | r.PI(1) = 5 | 449 | get PI 1 | Empty
        Object | DFld | r.PI(1) = 5 | 0 | get PI 1 | Integer 5
        Object | DNone | r.PI(1) = 5 | 438 | get PI 1; get PI 1 | -
        Object | Impl | r.PI(1) = 5 | 0 | get PI 1; own Let 5 | own Integer, foo Empty
        Object | 7 | r.F1(1) = 5 | 451 | F1 1
        Object | Nothing | r.F1(1) = 5 | 438 | F1 1
        Object | DLet | r.F1(1) = 5 | 0 | F1 1; default Let 5 | Integer 5
        Object | DPriv | r.F1(1) = 5 | 451 | F1 1; default Get | Empty
        Object | DFriend | r.F1(1) = 5 | 451 | F1 1; default Get | Empty
        Object | DGet | r.F1(1) = 5 | 451 | F1 1; default Get | Empty
        Object | DSet | r.F1(1) = 5 | 451 | F1 1; default Get | Empty
        Object | DIdx | r.F1(1) = 5 | 449 | F1 1 | Empty
        Object | DFld | r.F1(1) = 5 | 0 | F1 1 | Integer 5
        Object | DNone | r.F1(1) = 5 | 438 | F1 1 | -
        Object | Impl | r.F1(1) = 5 | 0 | F1 1; own Let 5 | own Integer, foo Empty
        Object | DPriv | r.P.V = 5 | 451 | get P; default Get | Empty
        Object | DFriend | r.P.V = 5 | 451 | get P; default Get | Empty
        Object | DGet | r.P.V = 5 | 451 | get P; default Get | Empty
        Object | DLet | r.P.V = 5 | 0 | get P; default Let 5 | Integer 5
        Object | DLet | r.FL = 5 | 450 |  | Empty
        Object | DLet | r.FL1(1) = 5 | 451 | FL1 | Empty
        Object | DLet | r.PLI(1) = 5 | 451 | get PLI | Empty
        Object | DGet | r.TDGet = 5 | 451 | get T; default Get | Empty
        Object | DIdx | r.TDIdx(1) = 5 | 0 | get T; default Let 5 | Integer 5
        Object | DNone | r.TDNone = 5 | 438 | get T | -
        Object | DFld | r.TDFld = 5 | 0 | get T | Integer 5
        Object | DGet | Set r.TDGet = d | 450 |  | Empty
        Object | DLet | Set r.FL = d | 450 |  | Empty
        C1 | DLet | r.FL = 5 | Function call on left-hand side of assignment must return Variant or Object
        C1 | DLet | r.FL1(1) = 5 | Function call on left-hand side of assignment must return Variant or Object
        C1 | DLet | r.PLI(1) = 5 | Can't assign to read-only property
        C1 | DLet | r.SO = 5 | Invalid use of property
        C1 | DLet | r.FD = 5 | 0 | FD; default Let 5 | Integer 5
        C1 | DGet | r.TDGet = 5 | Invalid use of property
        C1 | DIdx | r.TDIdx = 5 | Argument not optional
        C1 | DIdx | r.TDIdx(1) = 5 | 0 | get T; default Let 5 | Integer 5
        C1 | DNone | r.TDNone = 5 | 438 | get T | -
        C1 | DPriv | r.TDPriv = 5 | 451 | get T; default Get | Empty
        C1 | DFld | r.TDFld = 5 | 0 | get T | Integer 5
        C1 | DSet | r.TDSet = 5 | Invalid use of property
        C1 | DFriend | r.TDFriend = 5 | 0 | get T; default Let 5 | Integer 5
        C1 | DGet | Set r.TDGet = d | Invalid use of property
        C1 | DLet | Set r.FL = d | Invalid use of property
        C1 | DLet | Set r.LO = d | Invalid use of property
        C1 | DLet | Dim i As IGet: Set i = New HasGet: i.V = 5 | 0 | IGet_V; default Let 5 | Empty
        C1 | DLet | Dim i As IGet: Set i = New HasGet: i.Nope = 5 | Method or data member not found
        C1 | DLet | r.PD(1) = 5 | 13 | get PD; default Get | Empty
        Object | DLet | r.PD(1) = 5 | 451 | get PD; default Get | Empty
        Object | DFriend | r.TDFriend = 5 | 451 | get T; default Get | Empty
        Object | Impl | r.PF(1) = 5 | 451 | get PF | own Empty, foo Empty
        Object | DLet | r.FD(1) = 5 | 451 | FD; default Get | Empty
        Object | DLet | Set r.P(1) = d | 450 |  | Empty
        Object | DLet | Set r.GL = d | 450 |  | Empty
        Object | DLet | r.Mk(1) = 5 | 449 |  | Empty
        Object | DLet | r.Mk(1, d) = 5 | 451 |  | Empty
        C1 | DLet | Set r.PO = d | 450 | get PO | Empty
        C1 | DLet | Set r.GL = d | 424 | get GL | Empty
        C1 | DLet | Set r.FO = d | 450 | FO | Empty
        C1 | DLet | r.FO = 5 | 0 | FO; default Let 5 | Integer 5
        C1 | DLet | Set r.PF = d | Invalid use of property
        C1 | DLet | Set r.P(1) = d | 450 | get P | Empty
        C1 | DIdx | Set r.P(1) = d | 450 | get P | Empty
        C1 | DLet | r.Mk(1) = 5 | Argument not optional
        C1 | DLet | r.PO(1) = 5 | 451 | get PO; default Get | Empty
        C1 | DNone | r.TDNone(1) = 5 | 438 | get T | -
        C1 | DFld | r.TDFld(1) = 5 | 13 | get T | Empty
        C1 | DGet | r.TDGet(1) = 5 | 13 | get T; default Get | Empty
        C1 | Impl | r.PF(1) = 5 | 13 | get PF | own Empty, foo Empty
        Object | 7 | r.Fn(1) = 5 | 451 | Fn
        Object | Nothing | r.Fn(1) = 5 | 438 | Fn
        Object | DLet | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Object | DPriv | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Object | DFriend | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Object | DGet | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Object | DSet | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Object | DIdx | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Object | DFld | r.Fn(1) = 5 | 451 | Fn | Empty
        Object | DNone | r.Fn(1) = 5 | 438 | Fn | -
        Object | Impl | r.Fn(1) = 5 | 451 | Fn | own Empty, foo Empty
        Variant | 7 | r.Fn(1) = 5 | 451 | Fn
        Variant | Nothing | r.Fn(1) = 5 | 438 | Fn
        Variant | DLet | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Variant | DPriv | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Variant | DFriend | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Variant | DGet | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Variant | DSet | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Variant | DIdx | r.Fn(1) = 5 | 451 | Fn; default Get | Empty
        Variant | DFld | r.Fn(1) = 5 | 451 | Fn | Empty
        Variant | DNone | r.Fn(1) = 5 | 438 | Fn | -
        Variant | Impl | r.Fn(1) = 5 | 451 | Fn | own Empty, foo Empty
        Object | DLet | r.P2(1) = 5 | 449 |  | Empty
        Object | DLet | r.F1(1, 2) = 5 | 450 |  | Empty
        Object | DLet | r.PI(1, 2) = 5 | 450 |  | Empty
        Object | DLet | Set r.Fn(1) = d | 450 |  | Empty
        Object | DLet | Set r.F1 = d | 450 |  | Empty
        Object | DLet | Set r.PI = d | 450 |  | Empty
        """;

    private static readonly (string Name, string Code)[] Classes =
    [
        ("DLet", """
            Private mV As Variant
            Public Property Get V() As Variant
            Attribute V.VB_UserMemId = 0
                Debug.Print "default Get"
                V = mV
            End Property
            Public Property Let V(ByVal n As Variant)
                Debug.Print "default Let " & n
                mV = n
            End Property
            Public Function Peek() As String
                Peek = TypeName(mV) & " " & mV
            End Function

            """),
        ("DPriv", """
            Private mV As Variant
            Public Property Get V() As Variant
            Attribute V.VB_UserMemId = 0
                Debug.Print "default Get"
                V = mV
            End Property
            Private Property Let V(ByVal n As Variant)
                Debug.Print "default Let " & n
                mV = n
            End Property
            Public Function Peek() As String
                Peek = TypeName(mV) & " " & mV
            End Function

            """),
        ("DFriend", """
            Private mV As Variant
            Public Property Get V() As Variant
            Attribute V.VB_UserMemId = 0
                Debug.Print "default Get"
                V = mV
            End Property
            Friend Property Let V(ByVal n As Variant)
                Debug.Print "default Let " & n
                mV = n
            End Property
            Public Function Peek() As String
                Peek = TypeName(mV) & " " & mV
            End Function

            """),
        ("DGet", """
            Private mV As Variant
            Public Property Get V() As Variant
            Attribute V.VB_UserMemId = 0
                Debug.Print "default Get"
                V = mV
            End Property
            Public Function Peek() As String
                Peek = TypeName(mV) & " " & mV
            End Function

            """),
        ("DSet", """
            Private mV As Variant
            Public Property Get V() As Variant
            Attribute V.VB_UserMemId = 0
                Debug.Print "default Get"
                V = mV
            End Property
            Public Property Set V(ByVal n As Object)
                Debug.Print "default Set"
            End Property
            Public Function Peek() As String
                Peek = TypeName(mV) & " " & mV
            End Function

            """),
        ("DIdx", """
            Private mV As Variant
            Public Property Get V(ByVal i As Long) As Variant
            Attribute V.VB_UserMemId = 0
                Debug.Print "default Get"
                V = mV
            End Property
            Public Property Let V(ByVal i As Long, ByVal n As Variant)
                Debug.Print "default Let " & n
                mV = n
            End Property
            Public Function Peek() As String
                Peek = TypeName(mV) & " " & mV
            End Function

            """),
        ("DFld", """
            Public V As Variant
            Attribute V.VB_VarUserMemId = 0
            Public Function Peek() As String
                Peek = TypeName(V) & " " & V
            End Function

            """),
        ("DNone", """
            Public X As Long
            Public Function Peek() As String
                Peek = "-"
            End Function

            """),
        ("IFoo", """
            Public Property Get V() As Variant
            Attribute V.VB_UserMemId = 0
            End Property
            Public Property Let V(ByVal n As Variant)
            End Property

            """),
        ("Impl", """
            Implements IFoo
            Private mOwn As Variant, mFoo As Variant
            Public Property Get Own() As Variant
            Attribute Own.VB_UserMemId = 0
                Own = mOwn
            End Property
            Public Property Let Own(ByVal n As Variant)
                Debug.Print "own Let " & n
                mOwn = n
            End Property
            Private Property Get IFoo_V() As Variant
                IFoo_V = mFoo
            End Property
            Private Property Let IFoo_V(ByVal n As Variant)
                Debug.Print "IFoo Let " & n
                mFoo = n
            End Property
            Public Function Peek() As String
                Peek = "own " & TypeName(mOwn) & ", foo " & TypeName(mFoo)
            End Function

            """),
        ("C1", """
            Private mode As Long
            Private held As Object
            Public Sub Mk(ByVal m As Long, ByVal h As Object)
                mode = m
                Set held = h
            End Sub
            Public Property Get P() As Variant
                Debug.Print "get P"
                If mode = 0 Then P = 7 Else Set P = held
            End Property
            Public Property Get PO() As Object
                Debug.Print "get PO"
                Set PO = held
            End Property
            Public Property Get PD() As DLet
                Debug.Print "get PD"
                Set PD = held
            End Property
            Public Property Get PF() As IFoo
                Debug.Print "get PF"
                Set PF = held
            End Property
            Public Property Get PI(ByVal i As Long) As Variant
                Debug.Print "get PI " & i
                If mode = 0 Then PI = 7 Else Set PI = held
            End Property
            Public Property Get PL() As Long
                Debug.Print "get PL"
                PL = 7
            End Property
            Public Property Let LO(ByVal n As Long)
            End Property
            Public Function Fn() As Variant
                Debug.Print "Fn"
                If mode = 0 Then Fn = 7 Else Set Fn = held
            End Function
            Public Function F1(ByVal i As Long) As Variant
                Debug.Print "F1 " & i
                If mode = 0 Then F1 = 7 Else Set F1 = held
            End Function
            Public Sub DoIt()
                Debug.Print "DoIt"
            End Sub

            Public Function FL() As Long
                Debug.Print "FL"
                FL = 7
            End Function
            Public Function FL1(ByVal i As Long) As Long
                Debug.Print "FL1"
            End Function
            Public Property Get PLI(ByVal i As Long) As Long
                Debug.Print "get PLI"
            End Property
            Public Property Set SO(ByVal n As Object)
            End Property
            Public Function FD() As DLet
                Debug.Print "FD"
                Set FD = held
            End Function
            Public Property Get TDGet() As DGet
                Debug.Print "get T"
                Set TDGet = held
            End Property
            Public Property Get TDIdx() As DIdx
                Debug.Print "get T"
                Set TDIdx = held
            End Property
            Public Property Get TDNone() As DNone
                Debug.Print "get T"
                Set TDNone = held
            End Property
            Public Property Get TDPriv() As DPriv
                Debug.Print "get T"
                Set TDPriv = held
            End Property
            Public Property Get TDFld() As DFld
                Debug.Print "get T"
                Set TDFld = held
            End Property
            Public Property Get TDSet() As DSet
                Debug.Print "get T"
                Set TDSet = held
            End Property
            Public Property Get TDFriend() As DFriend
                Debug.Print "get T"
                Set TDFriend = held
            End Property

            Public Property Get GL() As Variant
                Debug.Print "get GL"
            End Property
            Public Property Let GL(ByVal n As Variant)
                Debug.Print "let GL"
            End Property
            Public Function FO() As Object
                Debug.Print "FO"
                Set FO = held
            End Function

            Public Property Get P2(ByVal i As Long, ByVal j As Long) As Variant
                Debug.Print "get P2"
                Set P2 = held
            End Property

            """),
        ("IGet", """
            Public Property Get V() As Variant
            End Property

            """),
        ("HasGet", """
            Implements IGet
            Private Property Get IGet_V() As Variant
                Debug.Print "IGet_V"
                Set IGet_V = New DLet
            End Property

            """),
    ];

    public static TheoryData<string, string, string, string, string, string> Rows()
    {
        var data = new TheoryData<string, string, string, string, string, string>();
        foreach (var line in Measured.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var row = line.Split('|', StringSplitOptions.TrimEntries);
            data.Add(row[0], row[1], row[2], row[3], row.ElementAtOrDefault(4) ?? "", row.ElementAtOrDefault(5) ?? "");
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public async Task A_store_with_no_accessor_goes_to_what_the_Get_returns(string declared, string returned, string statement,
        string error, string ran, string holds)
    {
        var make = returned switch
        {
            "7" => "c.Mk 0, Nothing",
            "Nothing" => "c.Mk 1, Nothing",
            _ => $"Set h = New {returned}: c.Mk 1, h",
        };
        Func<Task> run = () => RunModulesAndClasses($"""
            Sub Main()
                Dim c As C1, r As {declared}, h As Object, d As Object, x As Variant
                Set c = New C1: Set d = New DNone
                {make}
                Set r = c
                On Error Resume Next
                {statement}
                Debug.Print "Err " & Err.Number
                If Not h Is Nothing Then Debug.Print "then " & h.Peek()
            End Sub
            Main

            """, [("Module2", "Public Elsewhere As Long\n")], Classes);

        if (!int.TryParse(error, out _))
        {
            (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain(error);
            AssertDebugLog([]);
            return;
        }

        await run();
        AssertDebugLog([.. ran.Split("; ", StringSplitOptions.RemoveEmptyEntries).Select(line => new Vb6Value(line)),
            "Err " + error, .. holds.Length > 0 ? new[] { new Vb6Value("then " + (holds == "Empty" ? "Empty " : holds)) } : []]);
    }
}
