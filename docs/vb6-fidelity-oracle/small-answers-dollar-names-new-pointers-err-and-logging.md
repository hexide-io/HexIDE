## Small answers: `$` on a function's name, `New`, pointers, `Err`, logging, `CallByName` and AutoSize (2026-12-28, #742, #7120, #7121, #7708, #2527, #2552, #991, #922, #993, `/make`, native and p-code, SP6)

**The question.** A dozen places where a program does something odd and nobody had asked VB6 yet.

**The probe.** 640 rows, each a small Sub of its own. **The native build gave the same in every row** but for thread numbers and pointers.

### A `$` on a function's name

- **The usual ones have a text form:** `Chr$`, `Hex$`, `Oct$`, `Left$`, `Mid$`, `Space$`, `String$`, `Str$`, `Trim$`, `UCase$`, `Format$`, `Date$`, `Time$`, `Error$`, `Command$`, `CurDir$`, `Dir$`, `Environ$`, `Input$`, `LTrim$`, `RTrim$`, `LCase$`, `ChrW$`, `ChrB$`, `MidB$`, `LeftB$`, `RightB$`, `InputB$`.
- **VB6 also compiles the `$` on these, and it changes nothing:** `Abs$`, `Len$`, `InStr$`, `CInt$`, `CStr$`, `Sgn$`, `TypeName$`, `Join$`, `Replace$`, `StrReverse$`, `MonthName$`, `WeekdayName$`, `FormatNumber$`, `StrComp$`, `CDate$`, `CVar$`, `UBound$`, `GetSetting$`, `LenB$`. `Abs$(5)` is an Integer 5, `Len$("5")` a Long 1, `CDate$(5)` a Date.
- **On these it's a compile error,** "Type-declaration character does not match declared data type": `Asc$`, `Val$`, `Now$`, `Rnd$`, `Year$`, `Month$`, `IsNull$`, `VarType$`, `Split$`, `Round$`, `Choose$`, `IIf$`, `Switch$`, `FreeFile$`, `Loc$`, `Timer$`, `Partition$`, `InStrRev$`, `RGB$`, `QBColor$`, `EOF$`, `FileLen$`, `DateAdd$`, `DateDiff$`, `DatePart$`, `Weekday$`, `DateValue$`, `Array$`, `CreateObject$`, `AscW$`.
- `StrConv$` is "Sub or Function not defined".

### `New`

With `Dim q As Object: Set q = New …: r = TypeName(q)`, and the same with `As New` and `TypeName(New …)`.
| VB6 | |
|---|---|
| "Collection" | `Set q = New Collection`, `Set q = New VBA.Collection`, `As New Collection`, `r = TypeName(New Collection)` |
| "Num" | `Set q = New Num`, `Set q = New Prog.Num`, `As New Num`, `r = TypeName(New Num)` |
| "Plain" | `Set q = New Plain` |
| "Form1" | `Set q = New Form1`, `Set q = New Prog.Form1`, `As New Form1`, `r = TypeName(New Form1)` |
| *Syntax error* | `Set q = New Long`, `Set q = New String`, `Set q = New Object`, `Set q = New Variant`, `Set q = New Date`, `Set q = New Global`, `As New Long`, `As New String`, `As New Object`, `As New Variant`, `r = TypeName(New Long)`, `r = TypeName(New Object)` |
| "Font" | `Set q = New StdFont`, `Set q = New stdole.StdFont`, `As New StdFont`, `r = TypeName(New StdFont)` |
| "Picture" | `Set q = New StdPicture`, `As New StdPicture` |
| *Invalid use of New keyword* | `Set q = New Control`, `Set q = New TextBox`, `Set q = New VB.TextBox`, `Set q = New App`, `Set q = New Screen`, `Set q = New Form`, `Set q = New VB.Form`, `Set q = New MDIForm`, `Set q = New IUnknown`, `Set q = New Printer`, `Set q = New Clipboard`, `As New Control`, `As New TextBox`, `As New Form` |
| error -2147221164 | `Set q = New ErrObject`, `As New ErrObject` |
| *A module is not a valid type* | `Set q = New M`, `As New M` |
| *User-defined type not defined* | `Set q = New Nope`, `Set q = New Num.Value`, `Set q = New Dictionary`, `Set q = New Scripting.Dictionary`, `Set q = New Property`, `Set q = New Err`, `As New Nope`, `r = TypeName(New Nope)` |

### `With New`
| VB6 | |
|---|---|
| 5 | `With New Num : r = .Value : End With` |
| "Form111" | `With New Form1 : r = .Name & Forms.Count : End With : r = r & Forms.Count` |
| "Form122" | `With New Form1 : r = .Caption & Forms.Count : End With : r = r & Forms.Count` |
| "MDI133" | `With New MDI1 : r = .Name & Forms.Count : End With : r = r & Forms.Count` |
| error 426 | `With New MDI1 : r = .Caption & Forms.Count : .Caption = "q" : End With : r = r & Forms.Count`, `Set o = New MDI1 : r = o.Caption & Forms.Count`, `Set o = New MDI1 : Set o = Nothing : r = Forms.Count`, `r = TypeName(New MDI1)` |
| "15" | `With New Collection : .Add 5 : r = .Count & .Item(1) : End With` |

`With New` a form counts in `Forms` once a property has loaded it, and the form stays loaded after `End With`. A second MDI form is error 426, `Only one MDI Form allowed`.

### A form's methods in a standard module
| VB6 | |
|---|---|
| *Method not valid without suitable object* | `Print 5 : r = 1`, `Print : r = 1`, `Print 5; : r = 1`, `Line (0, 0)-(1, 1) : r = 1`, `PSet (0, 0) : r = 1`, `Circle (0, 0), 1 : r = 1`, `Scale (0, 0)-(1, 1) : r = 1` |
| *Sub or Function not defined* | `Cls : r = 1`, `r = TextWidth("a") : r = 1`, `Refresh : r = 1`, `Move 1 : r = 1`, `Show : r = 1`, `Hide : r = 1`, `r = Point(0, 0) : r = 1`, `r = ScaleX(1, 1, 3) : r = 1`, `PaintPicture Nothing, 0, 0 : r = 1`, `PopupMenu mnu : r = 1`, `PrintForm : r = 1`, `SetFocus : r = 1`, `ZOrder : r = 1` |
| 1 | `Caption = "x" : r = 1`, `ScaleMode = 3 : r = 1`, `BackColor = 5 : r = 1` |
| *Invalid use of Me keyword* | `Unload Me : r = 1`, `r = Me.Name : r = 1` |

`Caption`, `ScaleMode` and `BackColor` make a new variable without `Option Explicit`.

### `VarPtr`, `StrPtr` and `ObjPtr`

`<> 0` where only that was asked. Differences are in bytes.

**VarPtr**

| VB6 | |
|---|---|
| True | `Dim i As Integer : r = VarPtr(i) <> 0`, `Dim i As Long : r = VarPtr(i) <> 0`, `Dim s As String : r = VarPtr(s) <> 0`, `Dim s As String : s = "a" : r = VarPtr(s) <> 0`, `r = VarPtr(v) <> 0`, `r = VarPtr(o) <> 0`, `Dim o As New Num : r = VarPtr(o) <> 0`, `Dim a(3) As Long : r = VarPtr(a(1)) <> 0`, `Dim a(3) As Byte : r = VarPtr(a(1)) <> 0`, `Dim a(3) As String : r = VarPtr(a(1)) <> 0`, `Dim a(3) As Variant : r = VarPtr(a(1)) <> 0`, `Dim a(3, 3) As Long : r = VarPtr(a(1, 1)) <> 0`, `r = VarPtr(5) <> 0`, `r = VarPtr("a") <> 0`, `r = VarPtr("") <> 0`, `r = VarPtr(vbNullString) <> 0`, `r = VarPtr(Null) <> 0`, `r = VarPtr(Empty) <> 0`, `r = VarPtr(Nothing) <> 0`, `r = VarPtr(CDate(5)) <> 0`, `r = VarPtr(CByte(5)) <> 0`, `r = VarPtr(1.5) <> 0`, `r = VarPtr(True) <> 0`, `r = VarPtr(New Num) <> 0`, `r = VarPtr(CVErr(5)) <> 0`, `r = VarPtr(CDec(5)) <> 0`, `r = VarPtr(1 + 2) <> 0`, `Dim s As String : r = VarPtr(s & "x") <> 0`, `Dim t As TT : r = VarPtr(t) <> 0` |
| 16 | `Dim a(3, 3) As Long : r = VarPtr(a(1, 2)) - VarPtr(a(1, 1))`, `Dim a(3) As Variant : r = VarPtr(a(2)) - VarPtr(a(1))`, `Dim t As TT : r = VarPtr(t.d) - VarPtr(t)` |
| 4 | `Dim a(3, 3) As Long : r = VarPtr(a(2, 1)) - VarPtr(a(1, 1))`, `Dim a(3) As String : r = VarPtr(a(2)) - VarPtr(a(1))`, `Dim a(3) As Object : r = VarPtr(a(2)) - VarPtr(a(1))`, `Dim t As TT : r = VarPtr(t.l) - VarPtr(t)` |
| 2 | `Dim a(3) As Integer : r = VarPtr(a(2)) - VarPtr(a(1))`, `Dim a(3) As Boolean : r = VarPtr(a(2)) - VarPtr(a(1))` |
| 8 | `Dim a(3) As Double : r = VarPtr(a(2)) - VarPtr(a(1))`, `Dim a(3) As Currency : r = VarPtr(a(2)) - VarPtr(a(1))`, `Dim a(3) As String * 5 : r = VarPtr(a(2)) - VarPtr(a(1))`, `Dim t As TT : r = VarPtr(t.b) - VarPtr(t)` |
| 112 | `Dim a(3) As TT : r = VarPtr(a(2)) - VarPtr(a(1))` |
| -4 | `Dim t As TT : r = VarPtr(t.f) - VarPtr(t)` |
| 40 | `Dim t As TT : r = VarPtr(t.s) - VarPtr(t)` |
| 84 | `Dim t As TT : r = VarPtr(t.ar(1)) - VarPtr(t)` |
| 56 | `Dim t As TT : r = VarPtr(t.v) - VarPtr(t)` |
| 10 | `Dim t As TT : r = VarPtr(t.bo) - VarPtr(t)` |

**StrPtr**

| VB6 | |
|---|---|
| True | `Dim i As Integer : r = StrPtr(i) <> 0`, `Dim i As Long : r = StrPtr(i) <> 0`, `Dim s As String : s = "a" : r = StrPtr(s) <> 0`, `r = StrPtr(v) <> 0`, `Dim o As New Num : r = StrPtr(o) <> 0`, `Dim a(3) As Long : r = StrPtr(a(1)) <> 0`, `Dim a(3) As Byte : r = StrPtr(a(1)) <> 0`, `Dim a(3) As Variant : r = StrPtr(a(1)) <> 0`, `Dim a(3, 3) As Long : r = StrPtr(a(1, 1)) <> 0`, `r = StrPtr(5) <> 0`, `r = StrPtr("a") <> 0`, `r = StrPtr("") <> 0`, `r = StrPtr(Empty) <> 0`, `r = StrPtr(CDate(5)) <> 0`, `r = StrPtr(CByte(5)) <> 0`, `r = StrPtr(1.5) <> 0`, `r = StrPtr(True) <> 0`, `r = StrPtr(New Num) <> 0`, `r = StrPtr(CDec(5)) <> 0`, `r = StrPtr(1 + 2) <> 0`, `Dim s As String : r = StrPtr(s & "x") <> 0` |
| False | `Dim s As String : r = StrPtr(s) <> 0`, `Dim a(3) As String : r = StrPtr(a(1)) <> 0`, `r = StrPtr(vbNullString) <> 0` |
| error 91 | `r = StrPtr(o) <> 0`, `Dim a(3) As Object : r = StrPtr(a(2)) - StrPtr(a(1))` |
| 0 | `Dim a(3) As String : r = StrPtr(a(2)) - StrPtr(a(1))` |
| error 94 | `r = StrPtr(Null) <> 0` |
| *Invalid use of object* | `r = StrPtr(Nothing) <> 0` |
| error 13 | `r = StrPtr(CVErr(5)) <> 0` |

**ObjPtr**

| VB6 | |
|---|---|
| *Type mismatch* | `Dim i As Integer : r = ObjPtr(i) <> 0`, `Dim i As Long : r = ObjPtr(i) <> 0`, `Dim s As String : r = ObjPtr(s) <> 0`, `Dim s As String : s = "a" : r = ObjPtr(s) <> 0`, `Dim a(3) As Long : r = ObjPtr(a(1)) <> 0`, `Dim a(3) As Byte : r = ObjPtr(a(1)) <> 0`, `Dim a(3) As String : r = ObjPtr(a(1)) <> 0`, `Dim a(3, 3) As Long : r = ObjPtr(a(1, 1)) <> 0`, `Dim a(3, 3) As Long : r = ObjPtr(a(1, 2)) - ObjPtr(a(1, 1))`, `Dim a(3, 3) As Long : r = ObjPtr(a(2, 1)) - ObjPtr(a(1, 1))`, `Dim a(3) As Integer : r = ObjPtr(a(2)) - ObjPtr(a(1))`, `Dim a(3) As Double : r = ObjPtr(a(2)) - ObjPtr(a(1))`, `Dim a(3) As String : r = ObjPtr(a(2)) - ObjPtr(a(1))`, `Dim a(3) As Boolean : r = ObjPtr(a(2)) - ObjPtr(a(1))`, `Dim a(3) As Currency : r = ObjPtr(a(2)) - ObjPtr(a(1))`, `Dim a(3) As String * 5 : r = ObjPtr(a(2)) - ObjPtr(a(1))`, `r = ObjPtr(5) <> 0`, `r = ObjPtr("a") <> 0`, `r = ObjPtr("") <> 0`, `r = ObjPtr(vbNullString) <> 0`, `r = ObjPtr(CDate(5)) <> 0`, `r = ObjPtr(CByte(5)) <> 0`, `r = ObjPtr(1.5) <> 0`, `r = ObjPtr(True) <> 0`, `r = ObjPtr(1 + 2) <> 0`, `Dim s As String : r = ObjPtr(s & "x") <> 0` |
| error 424 | `r = ObjPtr(v) <> 0`, `Dim a(3) As Variant : r = ObjPtr(a(1)) <> 0`, `Dim a(3) As Variant : r = ObjPtr(a(2)) - ObjPtr(a(1))`, `r = ObjPtr(Null) <> 0`, `r = ObjPtr(Empty) <> 0`, `r = ObjPtr(CVErr(5)) <> 0`, `r = ObjPtr(CDec(5)) <> 0` |
| False | `r = ObjPtr(o) <> 0`, `r = ObjPtr(Nothing) <> 0` |
| True | `Dim o As New Num : r = ObjPtr(o) <> 0`, `r = ObjPtr(New Num) <> 0` |
| 0 | `Dim a(3) As Object : r = ObjPtr(a(2)) - ObjPtr(a(1))` |

- **`StrPtr` turns its argument into a text first,** so a number has a pointer, Null is 94, a `CVErr` 13 and Nothing 91 or a compile error. An object's default member is called.
- `StrPtr` of an unset String and of `vbNullString` is 0, of `""` it isn't.
- **`ObjPtr` takes only objects:** a number is "Type mismatch" when compiling, and in a Variant error 424. `ObjPtr(Nothing)` is 0.
- A Type can't be given to `StrPtr` and `ObjPtr`, neither can an expression with one.

### `Err`'s members
| VB6 | |
|---|---|
| "5" | `Err.HelpFile = 5 : r = Err.HelpFile`, `Err.Source = 5 : r = Err.Source`, `Err.Description = 5 : r = Err.Description` |
| 5 | `Err.HelpContext = 5 : r = Err.HelpContext` |
| "0" | `Err.HelpFile = 0 : r = Err.HelpFile`, `Err.Source = 0 : r = Err.Source`, `Err.Description = 0 : r = Err.Description` |
| 0 | `Err.HelpContext = 0 : r = Err.HelpContext`, `Err.HelpContext = Empty : r = Err.HelpContext` |
| "-1" | `Err.HelpFile = -1 : r = Err.HelpFile`, `Err.Source = -1 : r = Err.Source`, `Err.Description = -1 : r = Err.Description` |
| -1 | `Err.HelpContext = -1 : r = Err.HelpContext`, `Err.HelpContext = True : r = Err.HelpContext` |
| "2.5" | `Err.HelpFile = 2.5 : r = Err.HelpFile`, `Err.Source = 2.5 : r = Err.Source`, `Err.Description = 2.5 : r = Err.Description` |
| 2 | `Err.HelpContext = 2.5 : r = Err.HelpContext` |
| "1" | `Err.HelpFile = "1" : r = Err.HelpFile`, `Err.Source = "1" : r = Err.Source`, `Err.Description = "1" : r = Err.Description` |
| 1 | `Err.HelpContext = "1" : r = Err.HelpContext` |
| "x" | `Err.HelpFile = "x" : r = Err.HelpFile`, `Err.Source = "x" : r = Err.Source`, `Err.Description = "x" : r = Err.Description` |
| error 13 | `Err.HelpContext = "x" : r = Err.HelpContext`, `Err.HelpContext = "" : r = Err.HelpContext`, `Err.HelpFile = CVErr(5) : r = Err.HelpFile`, `Err.HelpContext = CVErr(5) : r = Err.HelpContext`, `Err.Source = CVErr(5) : r = Err.Source`, `Err.Description = CVErr(5) : r = Err.Description`, `Err.HelpFile = Array(1) : r = Err.HelpFile`, `Err.HelpContext = Array(1) : r = Err.HelpContext`, `Err.Source = Array(1) : r = Err.Source`, `Err.Description = Array(1) : r = Err.Description` |
| "" | `Err.HelpFile = "" : r = Err.HelpFile`, `Err.Source = "" : r = Err.Source`, `Err.Description = "" : r = Err.Description`, `Err.HelpFile = Empty : r = Err.HelpFile`, `Err.Source = Empty : r = Err.Source`, `Err.Description = Empty : r = Err.Description` |
| error 94 | `Err.HelpFile = Null : r = Err.HelpFile`, `Err.HelpContext = Null : r = Err.HelpContext`, `Err.Source = Null : r = Err.Source`, `Err.Description = Null : r = Err.Description` |
| "True" | `Err.HelpFile = True : r = Err.HelpFile`, `Err.Source = True : r = Err.Source`, `Err.Description = True : r = Err.Description` |
| "10000000000" | `Err.HelpFile = 1E+10 : r = Err.HelpFile`, `Err.Source = 1E+10 : r = Err.Source`, `Err.Description = 1E+10 : r = Err.Description` |
| error 6 | `Err.HelpContext = 1E+10 : r = Err.HelpContext` |

- `Err.Number = "1"`, 2.5 and True are 1, 2 and -1; `"x"` is 13, Null 94, 1E+10 6.

### `CallByName` with `Refresh`
| VB6 | |
|---|---|
| Empty | `r = CallByName(Pic1, "Refresh", 1)`, `r = CallByName(Pic1, "Refresh", 3)`, `r = CallByName(Text1, "Refresh", 1)`, `r = CallByName(Text1, "Refresh", 3)`, `r = CallByName(Cmd1, "Refresh", 1)`, `r = CallByName(Cmd1, "Refresh", 3)`, `r = CallByName(LV, "Refresh", 1)`, `r = CallByName(LV, "Refresh", 3)`, `r = CallByName(SB, "Refresh", 1)`, `r = CallByName(SB, "Refresh", 3)`, `r = CallByName(MX, "Refresh", 1)`, `r = CallByName(MX, "Refresh", 3)`, `r = CallByName(Img1, "Refresh", 1)`, `r = CallByName(Img1, "Refresh", 3)`, `r = CallByName(List1, "Refresh", 1)`, `r = CallByName(List1, "Refresh", 3)` |
| error 438 | `r = CallByName(Pic1, "Refresh", 2)`, `r = CallByName(Text1, "Refresh", 2)`, `r = CallByName(Cmd1, "Refresh", 2)`, `r = CallByName(LV, "Refresh", 2)`, `r = CallByName(SB, "Refresh", 2)`, `r = CallByName(MX, "Refresh", 2)`, `r = CallByName(Img1, "Refresh", 2)`, `r = CallByName(List1, "Refresh", 2)` |
| error 446 | `r = CallByName(Pic1, "Refresh", 4)`, `r = CallByName(Text1, "Refresh", 4)`, `r = CallByName(Cmd1, "Refresh", 4)`, `r = CallByName(LV, "Refresh", 4)`, `r = CallByName(SB, "Refresh", 4)`, `r = CallByName(MX, "Refresh", 4)`, `r = CallByName(Img1, "Refresh", 4)`, `r = CallByName(List1, "Refresh", 4)` |

### `App.StartLogging` and `App.LogEvent`

Beside [the page on logging](app-s-logging-startlogging-logevent-logmode-and-logpath.md). A line in the file is `Information Application <the file's path>: Thread ID: 5180 ,Logged: a`.

| `App.StartLogging`, each in a program of its own | `LogMode` after it, and what two `LogEvent`s leave |
|---|---|
| the file, mode 2 | 2. Both lines, at the end of what the file had |
| the file, mode 0, 1, 3, 16, 18, 19, 32, 33, 34 or 35 | **3. Nothing in the file, and no error** |
| the file, mode 4, 50, 51, 99 or -1 | 3, error 380 |
| `""`, mode 2 | 2. No file, no error |
| a folder that isn't there, mode 2 | 3, error 76 |
| mode 2, one line, then mode 2 again | 2. All three lines |
| mode 2, one line, then mode 18 | 2. **Written from the start of the file, which isn't cut:** a longer line from before keeps its end |
| mode 2, one line, then mode 0 | 3. Only the first line |
| no `StartLogging` | 3. Nothing |
| mode `"2"` or 2.5 | as 2. `"x"` is 13, Null 94 |
| Null as the file | 94 |
| a name that Windows doesn't allow | -2147024882, `System Error &H8007007B (-2147024773).   The filename, directory name, or volume label syntax is incorrect.` |

| `App.LogEvent` | |
|---|---|
| type 1, 2, 4, or none | `Error`, `Warning`, `Information`. None is `Information` |
| `"1"`, 2.5 | 1 and 2 |
| 0, 3, 99, -1 | 380 |
| Null as the type | 13 |
| 5, True, Empty as the text | `5`, `True`, nothing |
| Null, `CVErr(5)` as the text | 94, 13 |
| `"é€"`, a text with a line break, one of 300 characters | written as it is, in the ANSI code page |
| none or three arguments, late-bound | 450 |

`App.LogMode =` and `App.LogPath =` don't compile.

### `AutoSize` of a Label with line breaks

Width and height in twips at 96 dpi, MS Sans Serif 8. The Label was 1500 wide.
| VB6 | |
|---|---|
| "15,390" | `AutoSize = True : Caption = vbCr`, `AutoSize = True : Caption = vbLf`, `AutoSize = True : Caption = vbCrLf` |
| "1500,390" | `WordWrap = True : AutoSize = True : Caption = vbCr`, `WordWrap = True : AutoSize = True : Caption = vbLf`, `WordWrap = True : AutoSize = True : Caption = vbCrLf`, `WordWrap = True : AutoSize = True : Caption = "a" & vbCrLf`, `WordWrap = True : AutoSize = True : Caption = "a" & vbCr & "b"`, `WordWrap = True : AutoSize = True : Caption = "a" & vbLf & "b"`, `WordWrap = True : AutoSize = True : Caption = "a" & vbCrLf & "b"` |
| "15,585" | `AutoSize = True : Caption = vbCrLf & vbCrLf`, `AutoSize = True : Caption = vbCr & vbCr`, `AutoSize = True : Caption = vbLf & vbLf`, `AutoSize = True : Caption = vbCr & vbLf & vbCr` |
| "1500,585" | `WordWrap = True : AutoSize = True : Caption = vbCrLf & vbCrLf`, `WordWrap = True : AutoSize = True : Caption = vbCr & vbCr`, `WordWrap = True : AutoSize = True : Caption = vbLf & vbLf`, `WordWrap = True : AutoSize = True : Caption = vbCr & vbLf & vbCr` |
| "90,390" | `AutoSize = True : Caption = "a" & vbCrLf`, `AutoSize = True : Caption = "a" & vbCr & "b"`, `AutoSize = True : Caption = "a" & vbLf & "b"`, `AutoSize = True : Caption = "a" & vbCrLf & "b"` |
| "90,195" | `AutoSize = True : Caption = "a"` |
| "1500,195" | `WordWrap = True : AutoSize = True : Caption = "a"`, `WordWrap = True : AutoSize = True : Caption = ""`, `WordWrap = True : AutoSize = True : Caption = " "`, `WordWrap = True : AutoSize = True : Caption = vbTab`, `WordWrap = True : AutoSize = True : Caption = Chr$(11)`, `WordWrap = True : AutoSize = True : Caption = Chr$(12)` |
| "45,195" | `AutoSize = True : Caption = ""`, `AutoSize = True : Caption = " "`, `AutoSize = True : Caption = vbTab`, `AutoSize = True : Caption = Chr$(11)`, `AutoSize = True : Caption = Chr$(12)` |

### `AutoSize` of a PictureBox

Width, height, then `ScaleWidth`, `ScaleHeight`. `Pc(1)` is an icon of 32 by 32, `Pc(2)` a bitmap of 16 by 16, `Pc(3)` Nothing: with that the box, 1500 by 600, stays.
| VB6 | |
|---|---|
| "480,480 480,480" | `BorderStyle 0: Appearance 0 : Pc(1)`, `BorderStyle 0: Appearance 1 : Pc(1)` |
| "510,510 480,480" | `BorderStyle 1: Appearance 0 : Pc(1)` |
| "540,540 480,480" | `BorderStyle 1: Appearance 1 : Pc(1)` |
| "240,240 240,240" | `BorderStyle 0: Appearance 0 : Pc(2)`, `BorderStyle 0: Appearance 1 : Pc(2)` |
| "270,270 240,240" | `BorderStyle 1: Appearance 0 : Pc(2)` |
| "300,300 240,240" | `BorderStyle 1: Appearance 1 : Pc(2)` |
| "1500,600 1500,600" | `BorderStyle 0: Appearance 0 : Pc(3)`, `BorderStyle 0: Appearance 1 : Pc(3)`, `BorderStyle 0: Appearance 0 : Nothing`, `BorderStyle 0: Appearance 1 : Nothing` |
| "1500,600 1470,570" | `BorderStyle 1: Appearance 0 : Pc(3)`, `BorderStyle 1: Appearance 0 : Nothing` |
| "1500,600 1440,540" | `BorderStyle 1: Appearance 1 : Pc(3)`, `BorderStyle 1: Appearance 1 : Nothing` |

**An icon is treated exactly as a bitmap of its size.** 18 ways, each with the icon of 32 by 32, an icon of 16 by 16 and the bitmap of 16 by 16. Appearance is 1, and the box has a border unless it says otherwise. The numbers are the icon's of 32.

| | Width, Height, then `ScaleWidth`, `ScaleHeight` | `Resize` |
|---|---|---|
| `AutoSize` True, then the picture, with `Set` or without | 540,540 480,480 | one |
| the picture, then `AutoSize` True | the same | one |
| then `Picture = Nothing`, or `LoadPicture()` | **stays 540,540** | none |
| then `Width = 3000` | 3000,540: taken | one |
| and the same picture again | 540,540 | one |
| then `BorderStyle = 0` | 480,480 480,480 | **two, with 540,540 and then 480,480** |
| then `Appearance = 0` | **540,540 510,510: it doesn't fit itself again** | one |
| then `AutoSize` False | stays 540,540 | none |
| the box's `ScaleMode` 3 | 540,540 32,32 | one |
| the form's `ScaleMode` 3 | 36,36 480,480 | one |
| `Align` 1, on a form 9000 wide | 9000,540 8940,480 | two alike |
| `Align` 3, on a form 5400 high above its StatusBar | 540,5400 480,5340 | two alike |
| `AutoSize` True without a picture, or with a `New StdPicture` | stays 1500,600 1440,540 | none |

**An icon file with several images** gives the first one of 32 by 32, and if there's none the first one. The box has the 3-D border:

| Images, in this order | Width, Height |
|---|---|
| 16; 24; 32; 48; 64 | 300; 420; 540; 780; 1020 |
| 16, 32; 32, 16; 16, 32, 48; 48, 32, 16 | 540 |
| 48, 16; 16, 48; 24, 48 | 780; 300; 420 |

A cursor is fitted by the same rule, from `LoadPicture` and from the form's `.frx`.

An Image with `Stretch` False is 480,480 with that icon, 540,540 with `BorderStyle` 1.

**A PictureBox raises `Resize` as soon as its size changes, also on a form that isn't shown yet.** `Width = 3000` in `Form_Load` raises it before the next statement. The same on a form that was only loaded: `Width`, `Move` with another size, a picture with `AutoSize`, `Visible` False. A size set to what it was, a `Move` that changes only the place, and `ScaleMode` raise none. When the form is shown, a box without `Align` raises none by itself, one with `Align` raises one, after `Form_Resize`. `Align = 1` in `Form_Load` raises one for this box and one for the other aligned one.
