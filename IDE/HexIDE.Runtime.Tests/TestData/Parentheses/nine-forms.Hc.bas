Public Name As String
Public Event EV(ByVal x As Variant)
Public Event ER(x As Variant)
Public Event EO(x As Object)
Public Event EB(ByVal x As Object)
Public Sub TakeS(ByVal x As Variant)
gS = gS & TypeName(x)
End Sub
Public Sub TakeR(x As Variant)
gS = gS & TypeName(x)
End Sub
Public Sub TakeO(x As Object)
gS = gS & TypeName(x)
End Sub
Public Sub TakeB(ByVal x As Object)
gS = gS & TypeName(x)
End Sub
Public Property Get P(ByVal x As Variant) As Variant
gS = gS & TypeName(x)
P = 1
End Property
Public Property Let P(ByVal x As Variant, ByVal y As Variant)
gS = gS & TypeName(x) & "/" & TypeName(y)
End Property
Public Property Get R(x As Variant) As Variant
gS = gS & TypeName(x)
R = 1
End Property
Public Property Let R(x As Variant, ByVal y As Variant)
gS = gS & TypeName(x) & "/" & TypeName(y)
End Property
Public Property Get Df(ByVal x As Variant) As Variant
Attribute Df.VB_UserMemId = 0
gS = gS & TypeName(x)
Df = 1
End Property
Public Property Let Df(ByVal x As Variant, ByVal y As Variant)
gS = gS & TypeName(x) & "/" & TypeName(y)
End Property
Public Sub Go(ByVal n As Long, w As Variant)
Dim v As Variant, o As Object
If IsObject(w) Then
Set v = w: Set o = w
End If
Select Case n
Case 1: RaiseEvent EV((v))
Case 2: RaiseEvent ER((v))
Case 3: RaiseEvent EO((v))
Case 4: RaiseEvent EB((v))
Case 5: RaiseEvent EV((o))
Case 6: RaiseEvent ER((o))
Case 7: RaiseEvent EV((GVw(v)))
Case 8: RaiseEvent ER((GVw(v)))
Case 9: RaiseEvent EO((GVw(v)))
Case 11: Me.TakeS (v)
Case 12: Me.TakeR (v)
Case 13: TakeS (v)
Case 14: TakeR (v)
Case 15: Me.TakeS (o)
Case 16: Me.TakeR (o)
Case 17: Me.TakeS (GVw(v))
Case 18: Me.TakeR (GVw(v))
Case 19: Me.TakeO (v)
Case 20: Me.TakeB (v)
End Select
End Sub
Private Function GVw(x As Variant) As Variant
Set GVw = x
End Function
