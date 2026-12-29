Sub Make(c As Round1)
Dim s As IShape
Set s = New Round1
Set c = s
End Sub
Sub MakeV(ByVal c As Round1)
Dim s As IShape
Set s = New Round1
Set c = s
P c.Radius
End Sub
Sub GetShape(s As IShape)
Set s = New Both
End Sub
Sub GetShape2(s As IShape)
Dim c As Both
Set c = New Both
Set s = c
s.Draw
End Sub
Sub Look(s As IShape)
End Sub
Sub LookC(c As Round1)
End Sub
Sub LookB(c As Both)
End Sub
Sub LookO(o As Object)
End Sub
Sub LookV(o As Variant)
End Sub
Sub LookSV(ByVal s As IShape)
End Sub
Sub Through(o As Object)
Look o
End Sub
Sub Through2(o As Variant)
Dim q As Object
Set q = o
Look q
End Sub
Sub Give(q As IShape, ByVal s As IShape)
Set q = s
End Sub
Sub PutC(q As Round1, ByVal s As IShape)
Set q = s
End Sub
Sub PutN(q As IShape)
Set q = Nothing
End Sub
Sub Via(q As Round1, ByVal s As IShape)
On Error Resume Next
Give q, s
P "inner e" & Err.Number & " " & TypeName(q): Err.Clear
End Sub
Sub ViaO(q As Object, ByVal s As IShape)
On Error Resume Next
Give q, s
P "inner e" & Err.Number & " " & TypeName(q): Err.Clear
End Sub
Sub Via2(q As IShape)
Dim z As Both
Set z = New Both
Set q = z
Look q
P q.V
End Sub
Sub Swap(q As IShape, o As Object, ByVal s As IShape)
Set q = s
P "seen " & TypeName(o)
End Sub
Function MkC() As Round1
Dim s As IShape
Set s = New Round1
Set MkC = s
End Function
Function MkS() As IShape
Dim c As New Both
Set MkS = c
End Function
Sub OptC(Optional c As Round1)
Dim s As IShape
Set s = New Round1
Set c = s
ShowIt c
End Sub
Sub OptS(Optional s As IShape)
Dim c As New Both
Set s = c
ShowIt s
End Sub
Sub ShowIt(o As Object)
On Error Resume Next
P o.Radius: P "e" & Err.Number: Err.Clear: o.Draw: P "e" & Err.Number: Err.Clear: P o.V: P "e" & Err.Number: Err.Clear
End Sub
Public Function Mk(ByVal id As String) As Term
Set Mk = New Term: Mk.Id = id
End Function
Sub SeeO(pp As Object)
End Sub
Sub Look2(q As IShape, ByVal n As Long)
P TypeName(q)
End Sub
Sub SeeF(pp As Form)
End Sub
Sub ViewK(pp As Control)
End Sub
Sub SetRO(pp As Object)
On Error Resume Next
Set pp = New Round1
P "in " & pp.Radius: P "e" & Err.Number: Err.Clear
End Sub
Sub SetBO(pp As Object)
On Error Resume Next
Set pp = New Both
P "in " & pp.V: P "e" & Err.Number: Err.Clear
End Sub
Sub SetHO(pp As Object)
On Error Resume Next
Set pp = New Held
P "in " & TypeName(pp): P "e" & Err.Number: Err.Clear
End Sub
Sub SetNO(pp As Object)
Set pp = Nothing
End Sub
Sub SetL(q As IShape)
Dim l As Term
Set l = Mk("local")
Set q = Mk("new")
P "last line"
End Sub
Sub Two(q As IShape, r As IShape)
Set q = Mk("first")
Set r = Mk("second")
End Sub
Sub SetRV(pp)
On Error Resume Next
Set pp = New Round1
P "in " & pp.Radius: P "e" & Err.Number: Err.Clear
End Sub
Sub SeeV(pp)
P "in " & pp.V
End Sub
Sub Own(pp As IShape)
Set mo = pp
Set pp = New Round1
P mo.V
End Sub
Function Other(o As Object) As Long
Set o = New Round1
End Function
Sub Hand(q As IShape)
SetRO q
P TypeName(q): P q.V
End Sub
Sub SetI(pp As IShape)
Set pp = New Both
End Sub
Sub OutV(ByVal o As Object)
On Error Resume Next
Look o: P o.V: P "e" & Err.Number: Err.Clear: P o.Radius: P "e" & Err.Number: Err.Clear
End Sub
Sub OutV2(ByVal o As Object)
On Error Resume Next
GetShape o: P o.V: P "e" & Err.Number: Err.Clear: P o.Radius: P "e" & Err.Number: Err.Clear
End Sub
Sub OutO(Optional o As Object)
On Error Resume Next
Set o = New Both: Look o: P o.V: P "e" & Err.Number: Err.Clear: P o.Radius: P "e" & Err.Number: Err.Clear
GetShape o: P o.V: P "e" & Err.Number: Err.Clear: P o.Radius: P "e" & Err.Number: Err.Clear
End Sub
Function OutF() As Object
On Error Resume Next
Set OutF = New Both: Look OutF
P OutF.V: P "e" & Err.Number: Err.Clear: P OutF.Radius: P "e" & Err.Number: Err.Clear
End Function
Sub OutS()
On Error Resume Next
Static o As Object
If o Is Nothing Then Set o = New Both: P "new" Else P "kept"
Look o: P o.V: P "e" & Err.Number: Err.Clear: P o.Radius: P "e" & Err.Number: Err.Clear
End Sub
Sub OutM()
On Error Resume Next
Set mo = New Both: Look mo: P mo.V: P "e" & Err.Number: Err.Clear: P mo.Radius: P "e" & Err.Number: Err.Clear
End Sub
Sub OutA()
On Error Resume Next
Dim o() As Object
ReDim o(2): Set o(1) = New Both: Look o(1): P o(1).V: P "e" & Err.Number: Err.Clear: P o(1).Radius: P "e" & Err.Number: Err.Clear
End Sub
Sub OutR()
On Error Resume Next
Dim o(2) As IShape, u(2) As Both
Set o(1) = New Both: SetRO2 o(1): P TypeName(o(1)): P o(1).V
Set u(1) = New Both: SetRO2 u(1): P "e" & Err.Number: P TypeName(u(1))
End Sub
Sub SetRO2(pp As Object)
Set pp = New Round1
End Sub
Sub OutP(ParamArray o() As Variant)
On Error Resume Next
P o(0).V: P "e" & Err.Number
End Sub
Sub OutVar()
On Error Resume Next
Dim o As Object, v As Variant
Set o = New Both: Set v = o: Set o = v: Look o: P o.V: P "e" & Err.Number: Err.Clear: P o.Radius: P "e" & Err.Number: Err.Clear
End Sub
Sub OutColl()
On Error Resume Next
Dim o As Object, co As New Collection
co.Add New Both
For Each o In co: Look o: P o.V: P "e" & Err.Number: Err.Clear: P o.Radius: P "e" & Err.Number: Err.Clear: Next
P co(1).V
End Sub
Sub OutFld()
On Error Resume Next
Dim t As Rec
Set t.O = New Both: Look t.O: P t.O.V: P "e" & Err.Number: Err.Clear: P t.O.Radius: P "e" & Err.Number: Err.Clear
End Sub
Sub OutWith()
On Error Resume Next
Dim o As Object
Set o = New Both
With o: Look o: P .V: P o.V: P "e" & Err.Number: Err.Clear: P o.Radius: P "e" & Err.Number: Err.Clear: End With
End Sub
