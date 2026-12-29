Public Got As String
Public S As String
Public Property Let P(a)
Got = TypeName(a) & IsMissing(a)
End Property
Public Function F(Optional a)
F = TypeName(a) & IsMissing(a)
End Function
Public Function FS(Optional ByVal a As String = "d")
FS = "in " & a
End Function
Public Function FR(a)
FR = TypeName(a) & IsMissing(a)
End Function
