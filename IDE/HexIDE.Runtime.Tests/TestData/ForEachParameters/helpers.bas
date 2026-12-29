DefObj O
Private Type T
    F As Class1
End Type
Dim tr As String
Sub P(ByVal s As String)
    tr = tr & " " & s
End Sub
Sub Pick2(o As Object)
    On Error Resume Next
    Set o = New Class2
    P "in" & Err.Number & TypeName(o): Err.Clear
End Sub
Sub Pick21(o As Object)
    On Error Resume Next
    Set o = New Class2
    P "in" & Err.Number & TypeName(o): Err.Clear
    Set o = New Class1
End Sub
Sub Pick0(o As Object)
    Set o = New Class2
    P "in" & TypeName(o)
End Sub
Sub PickN(o As Object)
    Set o = Nothing
End Sub
Sub Walk(o As Object, items As Collection)
    On Error Resume Next
    For Each o In items
        P "item" & TypeName(o)
    Next
    P "in" & Err.Number: Err.Clear
End Sub
Sub Row(ByVal n As String, ByVal after As String)
    P "e" & Err.Number: Err.Clear
    Debug.Print n & " |" & tr & " " & after
    tr = ""
End Sub
Sub ByV(ByVal q As Object, i As Collection)
    Dim x
    For Each q In i
        P "[" & TypeName(q) & "]"
    Next
    P TypeName(q)
End Sub
Sub ByVX(ByVal q As Object, i As Collection)
    For Each q In i
        If q.N > 0 Then Exit For
    Next
    P TypeName(q)
End Sub
Sub Opt(i As Collection, Optional q As Object)
    Dim x
    For Each q In i
        P "[" & TypeName(q) & "]"
    Next
    P TypeName(q)
End Sub
Sub OptX(i As Collection, Optional q As Object)
    For Each q In i
        If q.N > 0 Then Exit For
    Next
    P TypeName(q)
End Sub
Sub Ref(q As Object, i As Collection)
    Dim x
    For Each q In i
        P "[" & TypeName(q) & "]"
    Next
    P TypeName(q)
End Sub
Sub RefX(q As Object, i As Collection)
    For Each q In i
        If q.N > 0 Then Exit For
    Next
    P TypeName(q)
End Sub
Sub Un(q, i As Collection)
    Dim x
    For Each q In i
        P "[" & TypeName(q) & "]"
    Next
    P TypeName(q)
End Sub
Sub UnX(q, i As Collection)
    For Each q In i
        If q.N > 0 Then Exit For
    Next
    P TypeName(q)
End Sub
Sub UnV(ByVal q, i As Collection)
    Dim x
    For Each q In i
        P "[" & TypeName(q) & "]"
    Next
    P TypeName(q)
End Sub
Sub UnVX(ByVal q, i As Collection)
    For Each q In i
        If q.N > 0 Then Exit For
    Next
    P TypeName(q)
End Sub
Sub UnO(i As Collection, Optional q)
    Dim x
    For Each q In i
        P "[" & TypeName(q) & "]"
    Next
    P TypeName(q)
End Sub
Sub UnOX(i As Collection, Optional q)
    For Each q In i
        If q.N > 0 Then Exit For
    Next
    P TypeName(q)
End Sub
Sub Cl(q As Class1, i As Collection)
    Dim x
    For Each q In i
        P "[" & TypeName(q) & "]"
    Next
    P TypeName(q)
End Sub
Sub ClX(q As Class1, i As Collection)
    For Each q In i
        If q.N > 0 Then Exit For
    Next
    P TypeName(q)
End Sub
Function Fn(i As Collection) As Object
    For Each Fn In i: Next
    P TypeName(Fn)
End Function
Function FnV(i As Collection)
    For Each FnV In i: Next
    P TypeName(FnV)
End Function
Function FnC(i As Collection) As Class1
    For Each FnC In i: Next
    P TypeName(FnC)
End Function
Sub UnR(q, i As Collection)
    On Error Resume Next
    For Each q In i
        P "[" & Err.Number & TypeName(q) & "]"
    Next
    P "in" & Err.Number & TypeName(q)
End Sub
Sub UnA(q)
    Dim r(1) As Variant
    r(0) = 5: r(1) = "x"
    For Each q In r
        P "[" & TypeName(q) & "]"
    Next
    P TypeName(q)
End Sub
Sub UnAR(q)
    Dim r(1) As Variant
    On Error Resume Next
    Set r(0) = New Class1: Set r(1) = New Class2
    For Each q In r
        P "[" & Err.Number & TypeName(q) & "]"
    Next
    P "in" & Err.Number & TypeName(q)
End Sub
Sub ClR(q As Class1, i As Collection)
    On Error Resume Next
    For Each q In i
        P "[" & Err.Number & TypeName(q) & "]"
    Next
    P "in" & Err.Number & TypeName(q)
End Sub
Sub First()
    On Error Resume Next
    Dim c As Class1, x As T, a(1) As Class1, col As Collection, items As New Collection
    Pick2 c: Row "Nothing", TypeName(c)
    Set c = New Class1: c.N = 5: Pick2 c: Row "a Class1", TypeName(c) & c.N
    Set x.F = New Class1: Pick2 x.F: Row "field", TypeName(x.F)
    Set a(1) = New Class1: Pick2 a(1): Row "element", TypeName(a(1))
    Set col = New Collection: Pick2 col: Row "Collection", TypeName(col)
    Pick0 c: Row "no handler", TypeName(c) & c.N
    Pick0 col: Row "no handler, Collection", TypeName(col)
    Pick21 c: Row "Class2 then Class1", TypeName(c) & c.N
    PickN c: Row "Nothing given", TypeName(c)
    PickN col: Row "Nothing given, Collection", TypeName(col)
    items.Add New Class1: items.Add New Class2: items.Add New Class1
    Walk c, items: Row "For Each", TypeName(c)
End Sub
