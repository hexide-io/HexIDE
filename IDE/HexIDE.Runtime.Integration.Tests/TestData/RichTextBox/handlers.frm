VERSION 5.00
Object = "{3B7C8863-D78F-101B-B9B5-04021C009402}#1.2#0"; "RICHTX32.OCX"
Begin VB.Form Form1
   Caption         =   "Form1"
   ClientHeight    =   6000
   ClientWidth     =   7000
   ScaleHeight     =   6000
   ScaleWidth      =   7000
   Begin RichTextLib.RichTextBox R2
      Height          =   1500
      Index           =   0
      Left            =   120
      TabIndex        =   0
      Top             =   4200
      Width           =   3000
      _ExtentX        =   5292
      _ExtentY        =   2646
      _Version        =   393217
      BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}
         Name            =   "Courier New"
         Size            =   9.75
         Charset         =   0
         Weight          =   400
         Underline       =   0   'False
         Italic          =   0   'False
         Strikethrough   =   0   'False
      EndProperty
   End
   Begin VB.CommandButton C1
      Caption         =   "C1"
      Height          =   400
      Left            =   4000
      TabIndex        =   1
      Top             =   4200
      Width           =   1000
   End
   Begin RichTextLib.RichTextBox L1
      Height          =   1500
      Index           =   0
      Left            =   120
      TabIndex        =   2
      Top             =   2000
      MultiLine       =   0   'False
      Visible         =   0   'False
      Width           =   3000
      _ExtentX        =   5292
      _ExtentY        =   2646
      _Version        =   393217
      BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}
         Name            =   "Courier New"
         Size            =   9.75
         Charset         =   0
         Weight          =   400
         Underline       =   0   'False
         Italic          =   0   'False
         Strikethrough   =   0   'False
      EndProperty
   End
   Begin RichTextLib.RichTextBox R1
      Height          =   1500
      Index           =   0
      Left            =   120
      TabIndex        =   3
      Top             =   120
      Visible         =   0   'False
      Width           =   3000
      _ExtentX        =   5292
      _ExtentY        =   2646
      _Version        =   393217
      BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}
         Name            =   "Courier New"
         Size            =   9.75
         Charset         =   0
         Weight          =   400
         Underline       =   0   'False
         Italic          =   0   'False
         Strikethrough   =   0   'False
      EndProperty
   End
End
Attribute VB_Name = "Form1"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = True
Attribute VB_Exposed = False
Option Explicit
' The program that asked VB6 the rows of handlers.txt (sitting 120), as one form. Each step is a letter and what belongs to it: Sub Take. The handlers do what "how" says.
Dim how As String, deep As Long, ev As String, said As String, b As Object, steps, place As Long

Private Sub R1_SelChange(Index As Integer)
    If InStr(how, "/G") Then If R1(Index).SelStart < 10 Then R1(Index).SelStart = 10
    ev = ev & "s" & R1(Index).SelStart & "," & R1(Index).SelLength & " "
End Sub
Private Sub R1_Change(Index As Integer)
    If InStr(how, "/C") Then If Len(R1(Index).Text) > 10 Then R1(Index).Text = ""
    If Left$(how, 2) = "/!" And Index = 1 Then ChangeAgain R1(1): Exit Sub
    ev = ev & "c "
End Sub
Private Sub R1_KeyDown(Index As Integer, KeyCode As Integer, Shift As Integer)
    ev = ev & "kd" & KeyCode & "," & Shift & " ": Alter "D", KeyCode
End Sub
Private Sub R1_KeyPress(Index As Integer, KeyAscii As Integer)
    ev = ev & "kp" & KeyAscii & " ": Alter "P", KeyAscii
End Sub
Private Sub R1_KeyUp(Index As Integer, KeyCode As Integer, Shift As Integer)
    ev = ev & "ku" & KeyCode & "," & Shift & " "
End Sub
Private Sub L1_SelChange(Index As Integer)
    If InStr(how, "/G") Then If L1(Index).SelStart < 10 Then L1(Index).SelStart = 10
    ev = ev & "s" & L1(Index).SelStart & "," & L1(Index).SelLength & " "
End Sub
Private Sub L1_Change(Index As Integer)
    If InStr(how, "/C") Then If Len(L1(Index).Text) > 10 Then L1(Index).Text = ""
    If Left$(how, 2) = "/!" And Index = 1 Then ChangeAgain L1(1): Exit Sub
    ev = ev & "c "
End Sub
Private Sub L1_KeyDown(Index As Integer, KeyCode As Integer, Shift As Integer)
    ev = ev & "kd" & KeyCode & "," & Shift & " ": Alter "D", KeyCode
End Sub
Private Sub L1_KeyPress(Index As Integer, KeyAscii As Integer)
    ev = ev & "kp" & KeyAscii & " ": Alter "P", KeyAscii
End Sub
Private Sub L1_KeyUp(Index As Integer, KeyCode As Integer, Shift As Integer)
    ev = ev & "ku" & KeyCode & "," & Shift & " "
End Sub
Private Sub R2_SelChange(Index As Integer)
    If InStr(how, "/G") Then If R2(Index).SelStart < 10 Then R2(Index).SelStart = 10
    ev = ev & "s" & R2(Index).SelStart & "," & R2(Index).SelLength & " "
End Sub
Private Sub R2_Change(Index As Integer)
    If InStr(how, "/C") Then If Len(R2(Index).Text) > 10 Then R2(Index).Text = ""
    If Left$(how, 2) = "/!" And Index = 1 Then ChangeAgain R2(1): Exit Sub
    ev = ev & "c "
End Sub
Private Sub R2_KeyDown(Index As Integer, KeyCode As Integer, Shift As Integer)
    ev = ev & "kd" & KeyCode & "," & Shift & " ": Alter "D", KeyCode
End Sub
Private Sub R2_KeyPress(Index As Integer, KeyAscii As Integer)
    ev = ev & "kp" & KeyAscii & " ": Alter "P", KeyAscii
End Sub
Private Sub R2_KeyUp(Index As Integer, KeyCode As Integer, Shift As Integer)
    ev = ev & "ku" & KeyCode & "," & Shift & " "
End Sub
Private Sub Form_KeyDown(KeyCode As Integer, Shift As Integer)
    ev = ev & "Fkd" & KeyCode & "," & Shift & " ": Alter "FD", KeyCode
End Sub
Private Sub Form_KeyPress(KeyAscii As Integer)
    ev = ev & "Fkp" & KeyAscii & " ": Alter "FP", KeyAscii
End Sub
Private Sub Form_KeyUp(KeyCode As Integer, Shift As Integer)
    ev = ev & "Fku" & KeyCode & "," & Shift & " "
End Sub
Private Sub ChangeAgain(r As RichTextBox)
    Dim s0 As Long
    deep = deep + 1: ev = ev & "<": If deep > 12 Then ev = ev & "TOO DEEP>": Exit Sub
    Select Case Mid$(how, 3, 1)
        Case "h": s0 = r.SelStart: r.SelStart = 0: r.SelLength = 1: r.SelColor = 255: r.SelStart = s0: r.SelLength = 0
        Case "b": r.SelStart = 0: r.SelLength = 1: r.SelBold = Not r.SelBold
        Case "t": r.Text = r.Text & "x"
        Case "r": r.TextRTF = "{\\rtf1 new" & deep & "}"
        Case "s": r.SelText = "y"
        Case "z": r.SelRTF = "{\\rtf1 z}"
        Case "a": r.SelAlignment = 2
        Case "o": R1(0).Text = "other": R2(0).Text = "o" & deep
    End Select
    ev = ev & "> c "
End Sub
Private Sub Alter(ByVal key As String, code As Integer)
    Dim i As Long
    If code = 16 Or code = 17 Then Exit Sub
    i = InStr(how, "/" & key & "=")
    If i > 0 Then code = Val(Mid$(how, i + Len(key) + 2))
End Sub
Private Function Shown(ByVal s As String) As String
    s = Replace(s, vbCrLf, Chr$(182))
    s = Replace(Replace(Replace(s, Chr$(0), "<00>"), Chr$(9), "<09>"), Chr$(13), "<0D>")
    Shown = s
End Function
Private Function Dec(ByVal s As String) As String
    Dim i As Long
    s = Replace(s, "|", vbCrLf)
    i = InStr(s, "~")
    Do While i > 0
        s = Left$(s, i - 1) & Chr$(CLng("&H" & Mid$(s, i + 1, 2))) & Mid$(s, i + 3)
        i = InStr(i + 1, s, "~")
    Loop
    Dec = s
End Function
Private Function Val2(ByVal k As String, ByVal s As String) As Variant
    Select Case k
        Case "i": Val2 = CInt(s)
        Case "l": Val2 = CLng(s)
        Case "b": Val2 = CBool(s)
    End Select
End Function
Private Sub Say(ByVal s As String)
    said = said & vbTab & s
End Sub
Private Sub SayValue(ByVal n As String, ByVal v As Variant)
    If IsNull(v) Then Say n & "=Null" Else Say n & "=" & TypeName(v) & " " & Shown(CStr(v))
End Sub
Private Sub Take(ByVal op As String, ByVal a As String)
    Dim c, v
    Select Case op
        Case "5": b.Visible = False: Set b = L1(0): b.Visible = True: b.Text = "": ev = ""
        Case "*": how = a: KeyPreview = InStr(a, "/V") > 0
        Case "T": b.Text = Dec(a)
        Case "R": b.TextRTF = Dec(a)
        Case "X": b.SelText = Dec(a)
        Case "Z": b.SelRTF = Dec(a)
        Case "S": c = Split(a, ","): b.SelStart = CLng(c(0)): b.SelLength = CLng(c(1))
        Case "C": Clipboard.Clear: Clipboard.SetText Dec(a)
        Case "P"
            c = Split(a, ",", 3): v = Val2(c(1), c(2))
            Select Case c(0)
                Case "SelAlignment": b.SelAlignment = v
                Case "SelBold": b.SelBold = v
                Case "SelColor": b.SelColor = v
                Case "SelProtected": b.SelProtected = v
            End Select
        Case "G"
            Select Case a
                Case "SelBold": SayValue a, b.SelBold
                Case "SelColor": SayValue a, b.SelColor
                Case "SelProtected": SayValue a, b.SelProtected
                Case "SelRTF": SayValue a, b.SelRTF
            End Select
        Case "E": Say "ev " & ev: ev = ""
        Case "Q": Say Shown(b.Text) & " [" & b.SelStart & "," & b.SelLength & "] " & Shown(b.TextRTF)
        Case "q": Say Shown(b.Text) & " [" & b.SelStart & "," & b.SelLength & "]"
        Case "N": Say "len " & Len(b.Text) & " rtf " & Len(b.TextRTF)
    End Select
End Sub
Private Sub Fresh()
    On Error Resume Next
    Unload R1(1)
    On Error GoTo 0
    how = "": deep = 0: KeyPreview = False: L1(0).Visible = False
    Load R1(1): R1(1).Visible = True: Set b = R1(1)
    ev = ""
End Sub
Public Sub Begin()
    Open "<CASES>" For Input As #5
End Sub
' Goes on until a key has to be pressed, or the limit set that a form's file would have, which it prints. Each row is printed when it's done.
Public Sub Go()
    Dim l As String, op As String
NextRow:
    If place = 0 Then
        If EOF(5) Then Close #5: Debug.Print "DONE": Exit Sub
        Line Input #5, l
        steps = Split(l, vbTab): said = steps(0): place = 1
        Fresh
    End If
    Do While place <= UBound(steps)
        l = steps(place): place = place + 1: op = Left$(l, 1)
        If op = "#" Then Debug.Print "LIMIT " & Mid$(l, 2): Exit Sub
        If op = "k" Then Debug.Print "KEY " & Mid$(l, 2): b.SetFocus: Exit Sub
        On Error Resume Next
        Take op, Mid$(l, 2)
        If Err.Number Then Say op & " err " & Err.Number & " " & Shown(Err.Description): Err.Clear
        On Error GoTo 0
    Loop
    Debug.Print said
    place = 0
    GoTo NextRow
End Sub
