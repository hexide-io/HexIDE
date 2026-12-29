Public Name As String
Public WithEvents H As Hc
Private Sub H_EV(ByVal x As Variant)
gS = gS & TypeName(x)
End Sub
Private Sub H_ER(x As Variant)
gS = gS & TypeName(x)
End Sub
Private Sub H_EO(x As Object)
gS = gS & TypeName(x)
End Sub
Private Sub H_EB(ByVal x As Object)
gS = gS & TypeName(x)
End Sub
' Not in VB6's program, which sets H from outside: that connects nothing here yet (#8018).
Public Sub Hear(x As Hc)
Set H = x
End Sub
