Public gS As String, gE As Long, gK As Object
Private Function GV() As Variant
Set GV = gK
End Function
Private Function GO() As Object
Set GO = gK
End Function
Public Sub FV(ByVal x As Variant)
gS = gS & TypeName(x)
End Sub
Public Sub FR(x As Variant)
gS = gS & TypeName(x)
End Sub
Public Sub FO(x As Object)
gS = gS & TypeName(x)
End Sub
Public Sub FB(ByVal x As Object)
gS = gS & TypeName(x)
End Sub
Public Sub PA(ParamArray p())
Dim i As Long
For i = LBound(p) To UBound(p): gS = gS & TypeName(p(i)) & ",": Next
End Sub
Public Sub PN(ByVal n, ParamArray p())
Dim i As Long
gS = TypeName(n) & ";"
For i = LBound(p) To UBound(p): gS = gS & TypeName(p(i)) & ",": Next
End Sub
Public Function RV(ByVal x As Variant) As Long
gS = gS & TypeName(x)
End Function
Public Function RR(x As Variant) As Long
gS = gS & TypeName(x)
End Function
