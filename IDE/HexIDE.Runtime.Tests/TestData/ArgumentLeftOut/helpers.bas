Attribute VB_Name = "Module1"
Public Type T1
N As Integer
S As String
V As Variant
End Type
Public Sub Out(ByVal s As String)
Debug.Print s
End Sub
Public Sub Say(ByVal n As String, ByVal e As Long, r As Variant)
Dim t As String
If e <> 0 Then
t = "err " & e
ElseIf IsError(r) Then
t = "Error"
ElseIf IsObject(r) Then
t = TypeName(r)
ElseIf IsArray(r) Then
t = TypeName(r) & " " & UBound(r)
ElseIf IsNull(r) Then
t = "Null"
Else
t = TypeName(r) & " [" & CStr(r) & "]"
End If
Out n & " " & t
End Sub
Public Function RetI(v) As Integer
RetI = v
End Function
Public Function RetS(v) As String
RetS = v
End Function
Public Function RetV(v)
RetV = v
End Function
Public Function ByR(a)
ByR = TypeName(a) & IsMissing(a)
a = 3
End Function
Public Function ByS(ByVal a As String)
ByS = "in " & a
End Function
Public Function ByI(ByVal a As Integer)
ByI = "in " & a
End Function
Public Function Both(a, Optional b)
Both = IsMissing(a) & IsMissing(b)
End Function
Public Function Rec(Optional a, Optional ByVal n = 0)
If n = 3 Then Rec = TypeName(a) & IsMissing(a) Else Rec = Rec(a, n + 1)
End Function
Public Function Rec2(a)
Rec2 = Rec(a)
End Function
Public Function Opt2(Optional ByVal a = 5)
Opt2 = TypeName(a) & IsMissing(a)
End Function
Public Function Opt3(Optional ByVal a As String)
Opt3 = "in " & a
End Function
Public Function Opt4(Optional ByVal a As Long)
Opt4 = "in " & a
End Function
Public Function Opt5(Optional ByVal a As Boolean = True)
Opt5 = "in " & a
End Function
Public Function Opt6(Optional ByVal a As Object)
Opt6 = "in " & (a Is Nothing)
End Function
Public Function Opt7(Optional ByVal a As Date)
Opt7 = "in " & CDbl(a)
End Function
Public Function Opt8(Optional a As Variant = "d")
Opt8 = TypeName(a) & IsMissing(a)
End Function
Public Function InS(ByVal s As String)
InS = "in [" & s & "]"
End Function
Public Function InI(ByVal s As Integer)
InI = "in [" & s & "]"
End Function
Public Function InB(ByVal s As Boolean)
InB = "in [" & s & "]"
End Function
Public Function InD(ByVal s As Double)
InD = "in [" & s & "]"
End Function
Public Function InDt(ByVal s As Date)
InDt = "in [" & s & "]"
End Function
Public Function InC(ByVal s As Collection)
InC = "in"
End Function
Public Function InO(ByVal s As Object)
InO = "in"
End Function
Public Function InV(s)
InV = "in " & IsMissing(s) & " " & TypeName(s)
End Function
Public Function InOpt(Optional s)
InOpt = "in " & IsMissing(s) & " " & TypeName(s)
End Function
Public Function InOptS(Optional ByVal s As String = "def")
InOptS = "in [" & s & "]"
End Function
Public Function InOptI(Optional ByVal s As Integer = 7)
InOptI = "in [" & s & "]"
End Function
Public Function InOptD(Optional s = "def")
InOptD = "in " & IsMissing(s) & " " & TypeName(s)
End Function
Public Function Pa(ParamArray p())
Pa = "in " & UBound(p) & " " & IsMissing(p(UBound(p))) & " " & TypeName(p(UBound(p)))
End Function
Public Function Tab2(s)
Tab2 = "x"
End Function
Public Function Spc2(s)
Spc2 = "x"
End Function
Public Function Shell2(Optional s)
Shell2 = "x"
End Function
