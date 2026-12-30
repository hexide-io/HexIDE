## A UserControl's own members, bare and behind `UserControl.` (2026-12-23, #7123, #8207, `/make`, native and p-code, SP6)

**The question.** In a UserControl's own code, what is `BackColor`, with nothing in front? And what do the control's own members read, take, refuse and raise?

**The first probe.** 113 statements, each in a Sub of its own in a placed control of 2400 by 1200 twips, with no `Option Explicit`. Native and p-code logged the same.

| Statement | Read after it | VB6 |
|---|---|---|
| `BackColor = 255` | `BackColor` | Long 255 |
| `UserControl.BackColor = 255` | `UserControl.BackColor` | Long 255 |
| `ForeColor = 255` | `ForeColor` | Long 255 |
| `UserControl.ForeColor = 255` | `UserControl.ForeColor` | Long 255 |
| `Enabled = False` | `Enabled` | Boolean False |
| `UserControl.Enabled = False` | `UserControl.Enabled` | Boolean False |
| `Width = 1500` | `Width` | Single 1500 |
| `UserControl.Width = 1500` | `UserControl.Width` | Single 1500 |
| `UserControl.Height = 900` | `UserControl.Height` | Single 900 |
| `Size 1500, 900` | `Width` | Single 1500 |
| `UserControl.Size 1500, 900` | `UserControl.ScaleWidth` | Single 1500 |
|  | `ScaleWidth` | Single 2400 |
|  | `UserControl.ScaleWidth` | Single 2400 |
| `UserControl.ScaleMode = 3` | `UserControl.ScaleMode` | Integer 3 |
|  | `(hWnd <> 0)` | Boolean True |
|  | `(UserControl.hWnd <> 0)` | Boolean True |
|  | `(UserControl.hDC <> 0)` | Boolean True |
|  | `(hDC <> 0)` | Boolean True |
| `Cls` |  | it runs |
| `UserControl.Cls` |  | it runs |
| `Refresh` |  | it runs |
| `UserControl.Refresh` |  | it runs |
| `Line (0, 0)-(300, 300), 255` |  | it runs |
| `UserControl.Line (0, 0)-(300, 300), 255, BF` |  | it runs |
| `Print "a"` | `CurrentY` | Single 495 |
| `UserControl.Print "a"` | `UserControl.CurrentY` | Single 690 |
| `PSet (10, 10), 255` | `Point(10, 10)` | Long 255 |
| `UserControl.Circle (300, 300), 100` |  | it runs |
| `UserControl.CurrentX = 60` | `UserControl.CurrentX` | Single 60 |
| `CurrentX = 60` | `CurrentX` | Single 60 |
|  | `(TextWidth("abc") > 0)` | Boolean True |
|  | `(UserControl.TextWidth("abc") > 0)` | Boolean True |
|  | `(UserControl.TextHeight("abc") > 0)` | Boolean True |
| `UserControl.AutoRedraw = True` | `UserControl.AutoRedraw` | Boolean True |
| `AutoRedraw = True` | `AutoRedraw` | Boolean True |
| `UserControl.DrawWidth = 2` | `UserControl.DrawWidth` | Integer 2 |
| `DrawWidth = 2` | `DrawWidth` | Integer 2 |
| `UserControl.FillStyle = 0` | `UserControl.FillStyle` | Integer 0 |
| `UserControl.FillColor = 255` | `UserControl.FillColor` | Long 255 |
| `UserControl.MousePointer = 2` | `UserControl.MousePointer` | Integer 2 |
| `MousePointer = 2` | `MousePointer` | Integer 2 |
|  | `UserControl.BorderStyle` | Integer 0 |
| `BorderStyle = 1` | `BorderStyle` | Integer 1 |
|  | `UserControl.Appearance` | Integer 1 |
|  | `(UserControl.Picture = 0)` | Boolean True |
| `Set Picture = Nothing` |  | it runs |
|  | `(UserControl.Image <> 0)` | Boolean True |
|  | `UserControl.BackStyle` | Integer 1 |
| `BackStyle = 0` | `BackStyle` | Integer 0 |
|  | `UserControl.Parent.Name` | String Form1 |
|  | `Parent.Name` | String Form1 |
|  | `UserControl.ParentControls.Count` | Long 2 |
|  | `UserControl.Controls.Count` | Integer 1 |
|  | `Controls.Count` | Integer 1 |
|  | `UserControl.Name` | String Uc |
|  | `Ambient.UserMode` | Boolean True |
|  | `Extender.Name` | String Uc1 |
|  | `UserControl.Ambient.UserMode` | Boolean True |
| `UserControl.SetFocus` |  | it runs |
| `SetFocus` |  | it runs |
|  | `(UserControl.ActiveControl Is Nothing)` | Boolean True |
| `UserControl.KeyPreview = True` | `UserControl.KeyPreview` | Boolean True |
| `KeyPreview = True` | `KeyPreview` | Boolean True |
| `UserControl.Font.Bold = True` | `UserControl.Font.Bold` | Boolean True |
| `Font.Bold = True` | `Font.Bold` | Boolean True |
| `UserControl.FontBold = True` | `UserControl.FontBold` | Boolean True |
| `FontSize = 12` | `FontSize` | Single 12 |
| `Set UserControl.Font = Label1.Font` | `UserControl.Font.Name` | String MS Sans Serif |
| `Set Font = Label1.Font` | `Font.Name` | String MS Sans Serif |
|  | `UserControl.ScaleX(100, 3, 1)` | Single 1500 |
|  | `ScaleX(100, 3, 1)` | Single 1500 |
| `UserControl.PaintPicture UserControl.Picture, 0, 0` |  | error 481 Invalid picture |
| `Tag = "a"` | `Tag` | String a |
|  | `UserControl.PaletteMode` | Integer 3 |
|  | `UserControl.PropertyPages(0)` | String |
| `PropertyChanged "X"` |  | it runs |
| `UserControl.PropertyChanged "X"` |  | it runs |
|  | `UserControl.EventsFrozen` | Boolean False |
|  | `UserControl.RightToLeft` | Boolean False |
|  | `UserControl.MaskColor` | Long -2147483633 |
|  | `UserControl.ClipControls` | Boolean True |
|  | `(UserControl.Hyperlink Is Nothing)` | Boolean False |
| `BackColor = 255` | `UserControl.BackColor` | Long 255 |
| `ForeColor = 255` | `UserControl.ForeColor` | Long 255 |
| `Enabled = False` | `UserControl.Enabled` | Boolean False |
| `UserControl.Enabled = False` | `Extender.Enabled` | error 438 Object doesn't support this property or method |
| `UserControl.Width = 1500` | `Extender.Width` | Single 1500 |
| `Width = 1500` | `UserControl.ScaleWidth` | Single 1500 |
| `UserControl.Width = 1507` | `UserControl.Width` | Single 1500 |
| `UserControl.BackColor = &H8000000F` | `UserControl.BackColor` | Long -2147483633 |
| `UserControl.BackColor = -5` | `UserControl.BackColor` | error 380 Invalid property value |
| `UserControl.BackColor = "255"` | `UserControl.BackColor` | Long 255 |
| `UserControl.BackColor = 254.5` | `UserControl.BackColor` | Long 254 |
| `UserControl.MousePointer = 16` | `UserControl.MousePointer` | error 380 Invalid property value |
| `UserControl.Enabled = "False"` | `UserControl.Enabled` | Boolean False |
| `UserControl.BorderStyle = 1` | `UserControl.BorderStyle` | Integer 1 |
| `UserControl.BackStyle = 0` | `UserControl.BackStyle` | Integer 0 |
| `UserControl.Appearance = 0` | `UserControl.Appearance` | Integer 0 |
|  | `TypeName(UserControl.hWnd)` | String Long |
|  | `TypeName(UserControl.BackColor)` | String Long |
|  | `TypeName(UserControl.Width)` | String Single |
|  | `TypeName(UserControl.Enabled)` | String Boolean |
|  | `TypeName(UserControl.MousePointer)` | String Integer |
|  | `UserControl.ScaleHeight` | Single 1200 |
| `Height = 900` | `Height` | Single 900 |
| `UserControl.FontName = "Arial"` | `UserControl.FontName` | String Arial |
| `UserControl.FontSize = 12` | `UserControl.FontSize` | Single 12 |
|  | `TypeName(UserControl.ForeColor)` | String Long |
|  | `UserControl.Extender.Name` | String Uc1 |
|  | `Colour1` | Empty |

**These don't compile,** "Method or data member not found": `UserControl.CanGetFocus`, `UserControl.Windowless`.

**Overturned on 2026-12-27: `UserControl.Tag` compiles, and a bare `Tag` is the control's own, not a new variable.** This page said the opposite of both. [The section on `Tag`](#tag-print-containedcontrols-and-a-control-placed-on-it-2026-12-27-7123-make-native-and-p-code-sp6) has the measurement, and how the first one went wrong.

- **A bare name that is one of the control's own members is that member.** It compiles under `Option Explicit` with no declaration: the third probe's control had it.
- **`UserControl.PaintPicture` with an empty picture** raises 481.

### Tag, Print, ContainedControls, and a control placed on it (2026-12-27, #7123, `/make`, native and p-code, SP6)

**What was wrong here before.** The first probe asked each statement in a Sub of its own, in one file. Where VB6 refused one, a script replaced it by the line number in VB6's message, and built again. **VB6 doesn't count the head of a `.ctl`** (`VERSION` to the last `Attribute`, 22 lines there). The script's first version didn't know that. VB6 refused `UserControl.CanGetFocus` in line 530 of the code, line 552 of the file. Line 530 of the file was the Sub with `UserControl.Tag`, so that one was marked as refused, and it stayed so when the script was mended. With `Tag` put back, the same program builds, and in its whole log only that row is another: `String a`.

**So this time each statement was a project of its own.** 508 builds: 42 statements and three checks (a wrong name in the control and from the form, and a right one), as p-code and native, in an EXE and an ActiveX control project, with `ControlContainer` True and False, with and without `Option Explicit`. The answer never depended on any of these. A second probe, written by somebody else, found the same for `Tag`.

| | It compiles | "Method or data member not found" |
|---|---|---|
| `Tag` | `UserControl.Tag`, read and set, `.Tag` in a `With UserControl`, bare `Tag`, `Extender.Tag`, `u1.Tag` on the form | `Me.Tag` |
| `Print` | `UserControl.Print "X"`, `Print "X"`, `Me.Print "X"`, `u1.Print "X"` | `.Print "X"` in a `With UserControl` |
| `ContainedControls` | `UserControl.ContainedControls(0)`, `.Item(0)`, `.Count`, `For Each`, bare | `Me.ContainedControls(0)`, `u1.ContainedControls(0)` |
| a Label1 placed on it | `UserControl.Label1.Caption`, `.Label1` in a `With UserControl`, `UserControl!Label1`, `UserControl.Controls("Label1")`, bare | `Me.Label1`, `u1.Label1` |

**All names at once.** 159 names, read and assigned, behind `UserControl.`, bare, behind `Me.` and from the form, 1,590 builds. **All 85 the type library lists for a UserControl are known behind `UserControl.` and bare,** and behind `UserControl.` only `Print` besides. The other 73 were members of a Form that a UserControl lacks, members of the Extender, settings of the designer such as `ControlContainer` and `Public`, its events, and misspellings. Behind `Me.` only `Print` is known: `Me.Cls`, `Me.Line`, `Me.Circle`, `Me.PSet`, `Me.Scale` and `Me.Refresh` don't compile either.

**In a `With UserControl`,** `.Cls`, `.Refresh`, `.Point(1, 1)` and `.PaintPicture` compile. `.Line`, `.Circle`, `.PSet` and `.Scale` with their coordinates are a syntax error.

**What they do.** A control `u1` with a Label1, two Labels as an array, and a CheckBox and a CommandButton put into it on the form. Native and p-code logged the same.

- **`UserControl.Tag` and `Extender.Tag` are two Tags.** `Tag = "set"` in the `.ctl` is the first, from Initialize on, and a `Tag` for `u1` in the form's file is the second, which is `u1.Tag` too. Neither changes the other. A bare `Tag` is `UserControl.Tag`: set in one Sub, it reads the same in another.
- `UserControl.Tag` is a String: 5 reads `5`, True `True`, Empty an empty text, and Null is error 94. Handed to a ByRef parameter it stays as it was.
- **`UserControl.Print`, `Print` and `Me.Print` print on the control.** A line moves CurrentY from 0 to 195 and CurrentX to 0, and one that ends with `;` leaves CurrentY. **`u1.Print "X"` compiles, and is error 438 when it runs.**
- **`ContainedControls` holds what the form put into the control,** and not what's placed on it in the `.ctl`. Each one is the form's control itself: `Is Form1.Check1` is True, and its `Container` is `u1`. `Count` is a Long.
- **An index outside is error 381,** Invalid property array index: 5 with two in it, -1, and 0 with nothing in it, or with `ControlContainer = False`. **A name is error 13.** `"0"` is 0, and 0.6 is 1.
- **The order is what lies in front, not the file's.** A Label `L1` and two CommandButtons `B1` and `B2`, in this order in the file, are `B1 B2 L1`, by number and in `For Each`: a Label always lies behind. After `B1.ZOrder 1` it's `B2 B1 L1`. A control put in while it runs is the first.
- **When it's filled** (a control with two in it, one with one, one with none, and one added at run time):

  | Event | `Count` | `ContainedControls(0)` |
  |---|---|---|
  | Initialize, Terminate | error 398, Client Site not available | error 398 |
  | InitProperties, ReadProperties, the first Resize | 0 | error 381 |
  | from Form_Load on: a later Resize, Show, Paint, EnterFocus | right | right |
  | Hide, as the form unloads | 0 | error 381 |

  It made no difference whether Resize came before ReadProperties or after it. `For Each` in Initialize is error 92. A control added at run time counts what's put into it at once.
- **`UserControl.Label1` is `Label1` itself:** its properties, its methods, its default property, and a control array with its number, `UserControl.Lab(1).Caption`.

**Members the control declares itself, and controls named like VB6's members.** 118 more builds, each a project of its own, and one program for what runs, native and p-code alike.

- **What the control declares isn't known behind `UserControl.`,** nor with a dot in a `With UserControl`: a Property, a Sub, a Function, a Public variable are "Method or data member not found". Behind `Me.` they compile, unless they're Private.
- **With a `Property Tag` of its own,** bare `Tag` and `Me.Tag` are the control's, `UserControl.Tag` is VB6's, and `u1.Tag` on the form is the Extender's. The control's own is `u1.Object.Tag` there.
- **A control placed on it may have the name of a member.** VB6's IDE took `Tag`, `Image`, `Picture`, `Width`, `Refresh`, `Print`, `Name`, `Extender`, `Controls`, `Line` and `Sub` for a Label. `UserControl` and `Form` were error 380.
- **VB6's own member wins, bare and behind `UserControl.`,** for all 14 names tried: `Image` is the picture and `Tag` the text. The Label is `UserControl!Image` or `UserControl.Controls("Image")`. So `Tag.Caption = "a"` doesn't compile, "Invalid qualifier", and `Image.Caption = "a"` compiles and is error 438 when it runs.

**The 262 of the first statements that compile** were run in one program, too. `u1.DragMode`, `u1.DragIcon`, `u1.WhatsThisHelpID` and `u1.HelpContextID` read 0, and `u1.CausesValidation` True. `v = UserControl.ContainedControls`, `.ParentControls` and `u1.Container` without more are error 450, `v = UserControl.ActiveControl` with none is error 91, and `v = UserControl.Ambient` gives Empty.

**Not measured:** the IDE's own run instead of `/make`, and what a `Tag` in the `.ctl` does in the designer.

### When things run, and what each member takes

**The second probe.** 94 steps on a control of the same size, called from the form. Resize and Paint log as they run, and "next" is the statement after the one named. Native and p-code logged the same.

**Loading.** This control's Initialize reads the Extender, which puts Resize before ReadProperties: Initialize ⏎ Width 2400, ScaleWidth 2400 ⏎ BackColor -2147483633, Enabled True, MousePointer 0 ⏎ hWnd True ⏎ error 398 Client Site not available ⏎ error 398 Client Site not available ⏎ Resize 2400 x 1200, scale 2400 x 1200 ⏎ ReadProperties ⏎ Width 2400, BackColor 16776960, Parent Form1. **`UserControl.Parent` and `Extender` in Initialize raise 398.** Width there is the size it was drawn at, and in ReadProperties its size on the form. A control that doesn't read the Extender has ReadProperties first, then Resize, and an element made by `Load` the same, its size included.

| Step | What it logged |
|---|---|
| Width = 3000 | Resize 3000 x 1200, scale 3000 x 1200 ⏎ next ⏎ size 3000 x 1200, scale 3000 x 1200, extender 3000 x 1200 ⏎ Paint |
| Width = 3000 again | next |
| Width = 3007 | next ⏎ size 3000 x 1200, scale 3000 x 1200, extender 3000 x 1200 |
| Height = 1500 | Resize 3000 x 1500, scale 3000 x 1500 ⏎ next ⏎ size 3000 x 1500, scale 3000 x 1500, extender 3000 x 1500 ⏎ Paint |
| Size 2400, 1800 | Resize 2400 x 1800, scale 2400 x 1800 ⏎ next ⏎ size 2400 x 1800, scale 2400 x 1800, extender 2400 x 1800 ⏎ Paint |
| Size 2400, 1800 again | next |
| Size 2400, 1200 | Resize 2400 x 1200, scale 2400 x 1200 ⏎ next ⏎ size 2400 x 1200, scale 2400 x 1200, extender 2400 x 1200 |
| Size 2408, 1192 | Resize 2415 x 1185, scale 2415 x 1185 ⏎ next ⏎ size 2415 x 1185, scale 2415 x 1185, extender 2415 x 1185 ⏎ Paint |
| bare Size 2400, 1200 | Resize 2400 x 1200, scale 2400 x 1200 ⏎ next ⏎ size 2400 x 1200, scale 2400 x 1200, extender 2400 x 1200 ⏎ Paint |
| Width = 0 | Resize 0 x 1200, scale 0 x 1200 ⏎ size 0 x 1200, scale 0 x 1200, extender 0 x 1200 |
| Width = -5 | error 380 Invalid property value ⏎ size 0 x 1200, scale 0 x 1200, extender 0 x 1200 |
| Size -5, 1200 | error 5 Invalid procedure call or argument ⏎ size 0 x 1200, scale 0 x 1200, extender 0 x 1200 |
| Size 0, 0 | Resize 0 x 0, scale 0 x 0 ⏎ size 0 x 0, scale 0 x 0, extender 0 x 0 |
| Width = abc | error 13 Type mismatch |
| Width = text 1500 | Resize 1500 x 0, scale 1500 x 0 ⏎ size 1500 x 0, scale 1500 x 0, extender 1500 x 0 |
| Width = 300000 | Resize 300000 x 0, scale 300000 x 0 ⏎ size 300000 x 0, scale 300000 x 0, extender 300000 x 0 |
| Size 2400, 1200 back | Resize 2400 x 1200, scale 2400 x 1200 ⏎ size 2400 x 1200, scale 2400 x 1200, extender 2400 x 1200 ⏎ Paint |
| With UserControl | Resize 2700 x 1200, scale 2700 x 1200 ⏎ Long 65280, Single 2700 ⏎ Resize 2400 x 1200, scale 2400 x 1200 |
| ForeColor = -5 | error 380 Invalid property value ⏎ Long 7 |
| Enabled False | the TextBox in it: own False, Text1 False ⏎ own True, Text1 True |
| Appearance = 0 | Integer 0 ⏎ Paint |
| Appearance = 1 | Integer 1 ⏎ Paint |
| Appearance = 2 | error 380 Invalid property value ⏎ Integer 1 ⏎ Paint |
| the colours after Appearance | -2147483633 -2147483630 |
| BorderStyle = 1 | Resize 2400 x 1200, scale 2340 x 1140 ⏎ next ⏎ size 2400 x 1200, scale 2340 x 1140, extender 2400 x 1200 ⏎ Paint |
| BorderStyle = 1, then Width = 2700 | Resize 2700 x 1200, scale 2640 x 1140 ⏎ next ⏎ size 2700 x 1200, scale 2640 x 1140, extender 2700 x 1200 |
| Appearance = 0 with a border | Resize 2700 x 1200, scale 2670 x 1170 ⏎ next ⏎ size 2700 x 1200, scale 2670 x 1170, extender 2700 x 1200 ⏎ Resize 2700 x 1200, scale 2640 x 1140 ⏎ size 2700 x 1200, scale 2640 x 1140, extender 2700 x 1200 ⏎ Paint |
| BorderStyle = 2 | error 380 Invalid property value ⏎ Integer 1 |
| BorderStyle = 0 | Resize 2700 x 1200, scale 2700 x 1200 ⏎ next ⏎ size 2700 x 1200, scale 2700 x 1200, extender 2700 x 1200 ⏎ Resize 2400 x 1200, scale 2400 x 1200 ⏎ Paint |
| Refresh, AutoRedraw False | before ⏎ Paint ⏎ after |
| bare Refresh | Paint ⏎ after |
| Refresh, AutoRedraw True | before ⏎ after |
| Cls | 0 0 |
| BackColor clears a drawing | 255 ⏎ 65280 ⏎ Paint |
| `UserControl.hWnd = hWnd`, the same for hDC, `ContainerHwnd = Form1.hWnd`, and its hWnd and hDC differ from the form's | True for all five |
| `UserControl.HasDC` | True |
| Parent | Form1 True Form1 Form1 True |
| Parent.Caption =  | set by it |
| ParentControls | 5 ParentControls Form1 Form1 u1 |
| Controls | 2 2 Object Text1 Label1 2 Integer 2 |
| For Each in Controls | Text1 ⏎ Label1 |
| ActiveControl with none | True Nothing |
| Name | String Uc Uc |
| Font members | True True False Single 8.25 String MS Sans Serif ⏎ Single 13.5 ⏎ Arial True Boolean False Boolean False Boolean True |
| Set Font from the Label | True False 8.25 ⏎ True |
| TextWidth | True 360 195 |
| its own Property named like one | bare 99, BackColor 65280 |
| a local named Width | Integer 5, 2400 |
| KeyPreview and the rest | Boolean False Boolean True Boolean True Integer 0 Integer 3 Integer 13 Integer 0 Integer 1 Long 0 |
| MouseIcon | False Picture 0 ⏎ False Picture ⏎ False 0 |
| Picture and Image | False Picture 0 Picture True 4233 x 2117 ⏎ Paint ⏎ Paint ⏎ 4233 x 2117 ⏎ Paint |
| SetFocus | EnterFocus ⏎ u1 Text1 |
| Enabled False with the focus in it | False True ⏎ False o1 |
| o1.Go | own Let BackColor ⏎ own Get BackColor ⏎ bare 16711680 ⏎ own Let Enabled ⏎ own Get Enabled ⏎ bare False ⏎ own Refresh ⏎ Own Paint ⏎ True ⏎ own Let Enabled |
| o1.Height = 2000 from the form | Own Resize 1 in, 2400 x 1995 ⏎ Own Resize 2 in, 2400 x 600 ⏎ Own Resize 2 out, 2400 x 600 ⏎ Own Resize 1 out, 2400 x 600 ⏎ next 600 ⏎ Own Paint |
| o1.Width = 3000 from the form | Own Resize 1 in, 3000 x 600 ⏎ Own Resize 1 out, 3000 x 600 ⏎ next 3000 x 600 |
| o1.Move from the form, straight after it, so this Paint is for both | Own Resize 1 in, 2700 x 900 ⏎ Own Resize 2 in, 2700 x 600 ⏎ Own Resize 2 out, 2700 x 600 ⏎ Own Resize 1 out, 2700 x 600 ⏎ next 2700 x 600 ⏎ Own Paint |
| Load o2(1) | Own ReadProperties 2400 x 600 ⏎ Own Resize 1 in, 2400 x 600 ⏎ Own Resize 1 out, 2400 x 600 ⏎ next 2400 x 600 |
| x1.Go | outer's parent Form1, controls 1 ⏎ nested, parent Outer, 2, Outer |

| Assigned to `UserControl.BackColor`, which was 7 | Reads after it |
|---|---|
| `-1` | error 380 Invalid property value, Long 7 |
| `&H81000000` | error 380 Invalid property value, Long 7 |
| `&H02000000` | Long 33554432 |
| `16777216` | Long 16777216 |
| `16777215` | Long 16777215 |
| `-2147483648#` | Long -2147483648 |
| `&H80000012` | Long -2147483630 |
| `&H80000018` | Long -2147483624 |
| `&H80000019` | error 380 Invalid property value, Long 7 |
| `&H8000001E` | error 380 Invalid property value, Long 7 |
| `&H800000FF` | error 380 Invalid property value, Long 7 |
| `&H80000100` | error 380 Invalid property value, Long 7 |
| `&H80010005` | Long -2147418107 |
| `&H1000005` | Long 16777221 |
| `True` | error 380 Invalid property value, Long 7 |
| `'abc'` | error 13 Type mismatch, Long 7 |
| `1E10` | error 6 Overflow, Long 7 |
| `Empty` | Long 0 |
| `Null` | error 94 Invalid use of Null, Long 7 |
| `#1/1/2000#` | Long 36526 |

| Statement, from True or from 1 | Reads after it |
|---|---|
| `Enabled = 'abc'` | error 13 Type mismatch, Boolean True |
| `Enabled = 2` | Boolean True |
| `Enabled = 0` | Boolean False |
| `Enabled = Null` | error 94 Invalid use of Null, Boolean True |
| `Enabled = 'True'` | Boolean True |
| `Enabled = 0.4` | Boolean True |
| `MousePointer = 15` | Integer 15 |
| `MousePointer = 16` | error 380 Invalid property value, Integer 1 |
| `MousePointer = -1` | error 380 Invalid property value, Integer 1 |
| `MousePointer = 99` | Integer 99 |
| `MousePointer = '2'` | Integer 2 |
| `MousePointer = 1.5` | Integer 2 |
| `BackStyle = 2` | error 380 Invalid property value, Integer 1 |
| `BackStyle = -1` | error 380 Invalid property value, Integer 1 |
| `BackStyle = 0.5` | Integer 0 |

- **Width and Height round to whole pixels,** and nothing happens when that's the size it has. A new size raises **one Resize inside the statement**, `Size` too, and one Paint later if either side grew. A Resize that sets the Height again runs inside itself, and it settles.
- **Below 0** `Width` is error 380, and `Size` is error 5.
- **A new `BorderStyle`,** or an `Appearance` with a border, raises Resize though the size is the same: the border takes 2 pixels on each side, or 1 when it's flat.
- **`Appearance` changes BackColor and ForeColor too.** The third probe has which.
- **BackColor takes away what was drawn,** and raises no Paint.
- **Refresh raises Paint before it returns,** unless AutoRedraw is True.
- **`Enabled = False` disables what's in it:** its TextBox reads False too, and True again afterwards.
- **`&H80010005` is taken as a colour** and reads back as it is, though `&H80000100` is refused. Nothing here explains that one.
- **A name the project declares itself comes first.** A control with a `BackColor` property of its own reads and sets that with the bare name, and VB6's behind `UserControl.`. So does a local variable named Width.

### On a form in pixels, and what Appearance does to the colours

**The third probe.** The same control, with `Option Explicit`, on a form with ScaleMode 3. Native and p-code logged the same.

| Step | What it logged |
|---|---|
| Width = 3000 | Resize 3000 x 1200, scale 3000 x 1200 ⏎ size 3000 x 1200, scale 3000 x 1200, extender 200 x 80 ⏎ Paint |
| Size 1500, 900 | Resize 1500 x 900, scale 1500 x 900 ⏎ size 1500 x 900, scale 1500 x 900, extender 100 x 60 |
| Extender.Width = 160 | Resize 2400 x 900, scale 2400 x 900 ⏎ next ⏎ size 2400 x 900, scale 2400 x 900, extender 160 x 60 ⏎ Paint |
| Extender.Height = 80 | Resize 2400 x 1200, scale 2400 x 1200 ⏎ next ⏎ size 2400 x 1200, scale 2400 x 1200, extender 160 x 80 ⏎ Paint |
| bare names | 255 16711680 False 11 ⏎ Paint ⏎ Form1 2 True 0 1 1 |
| Appearance = 0 | -2147483633 -2147483630 ⏎ -2147483643 -2147483640 ⏎ Paint |
| Appearance = 0 again | -2147483643 -2147483640 ⏎ Paint |
| Appearance = 1 | -2147483633 -2147483630 ⏎ Paint |
| Font.Bold bare | True 12 MS Sans Serif |
| With | 5 True 2400 Form1 |
| the drawing after a resize | Resize 2700 x 1200, scale 2700 x 1200 ⏎ 255 ⏎ 16777215 |
| ForeColor leaves the drawing | 255 ⏎ Resize 2700 x 1200, scale 2640 x 1140 ⏎ 255 ⏎ 255 |
| Paint while AutoRedraw is True | Resize 3000 x 1200, scale 2940 x 1140 ⏎ next |
| SetFocus bare | EnterFocus ⏎ u1 Text1 |

- **The control's own Width and Height are twips on any form.** `Extender.Width` is in the form's units: 3000 there, and 200 here.
- **`Appearance = 0` sets BackColor and ForeColor to `&H80000005` and `&H80000008`,** the window's colour and its text, and `Appearance = 1` to `&H8000000F` and
  `&H80000012`. It does so each time, though the control had that Appearance already.
- **What was drawn with AutoRedraw True stays** through a new Width, ForeColor, BorderStyle or Enabled. A new BackColor and Cls take it away.

### Which lines have it painted again (2026-12-30, #9267)

**The question.** A UserControl whose `UserControl_Paint` says `AutoRedraw = False` painted without end in HexIDE. Which lines ask VB6 for another Paint, from inside the handler and from outside?

**The probe.** A UserControl on a shown form, with a counter in its Paint. Inside: the line stands in the handler, `Refresh` starts it, and the count is read right after `Refresh`, after one `DoEvents`, and 2
seconds later. The handler stops itself at 2000. Outside: another procedure runs the line. Native and p-code gave the same counts.

| In the handler | Paints: after `Refresh`, after one `DoEvents`, 2 seconds later |
|---|---|
| nothing | 1, 1, 1 |
| `AutoRedraw = False`, off already; `AutoRedraw = True: AutoRedraw = False` | 1, 1, 1 |
| `BorderStyle =` the value it has, `BackColor =` the same or another, `ForeColor =` the same or another, `BackStyle = 1`, `Enabled =` the same or another, `Width = Width`, `Cls`, `ScaleMode = 3` or `1`, `MousePointer = 11`, `Font.Size =` the same or another, `DrawWidth` | 1, 1, 1 |
| `BorderStyle = 1`, where it was 0; `Width` from 1800 to 2400 and back | 1, 2, 2 |
| `Appearance = 0` or `1`, the value it has or the other; `BorderStyle` to and fro | 1, 2001, 2001 |
| `AutoRedraw = True: Line (0, 0)-(500, 500): AutoRedraw = False`; `Set Picture = LoadPicture("")` | 31, 2001, 2001 |

- **VB6 paints without end too,** with the last two rows. One `DoEvents` doesn't come back for as long as that goes on: 3.0 seconds with a handler that stops by the clock, and about 4,000 to 16,000 Paints. A Timer of 50 ms ticked once in that time.
- **The last row paints at once,** inside the handler: 31 times before `Refresh` came back. Nothing here explains the 31.

`AutoRedraw = False` from outside, each on a control of its own. On is `AutoRedraw = True`, off is `AutoRedraw = False`, and what stands before the arrow ran earlier, with events in between:

| Lines | Paints right after them, and later |
|---|---|
| off, where it's off already; on → off; on, off | 0, 0 |
| on → `Line`, off | 1, 1 |
| on, `Line` → off | 0, 0 |
| on, `Line`, off → on, off | 0, 0 |
| on, `Line`, off → on, `Line`, off | 1, 1 |
| on → `Cls`, off; the same with `Line` and `Cls`, `BackColor =`, `Print`, `PSet`, `PaintPicture`, a `Line` outside the control, `Line` and a new `Width` | 1, 1 |
| on → reading `Point`, `Image` or `TextWidth`, off | 1, 1 |
| on → reading `hDC`, or `CurrentX = 100`, off | 0, 0 |
| off → `Line`, on, off; off → `Line`; on → `Line` | 0, 0 |
| `Appearance = 1` that it has, or `= 0` | 0, 1 |

**So turning AutoRedraw off paints only where something was drawn since it went on, and hasn't been shown yet.** Once events have run, there's nothing left to paint. It's at once then, inside the statement.

**In HexIDE** that Paint comes with the next events, and there's none after reading `Point`, `Image` or `TextWidth`.

### Drawing, beside a PictureBox (#5515)

**The fourth probe.** The same eleven statements on a UserControl, through its own bare methods, and on a borderless PictureBox of the same 2400 by 1800 twips, with AutoRedraw True, 27 times
with something set first. Every pixel was read back through `Point`, and the two came out the same each time, pixel by pixel. Native and p-code gave the same counts.

`Line (10, 10)-(50, 30) ⏎ Line (60, 10)-(90, 40), , B ⏎ Line (95, 5)-(99, 45), &HFF&, BF ⏎ Circle (30, 30), 12 ⏎ Circle (70, 30), 12, vbBlue, , , 0.5 ⏎ Circle (120, 40), 20, vbRed, -1, -3 ⏎ PSet (5, 5) ⏎ DrawWidth = 3 ⏎ Line (5, 85)-(80, 88) ⏎ Line -(120, 100) ⏎ Line Step(-10, -30)-Step(30, 20), vbGreen, B`

| Set first | Statements | Where it ended, and pixels not white, on both |
|---|---|---|
| plain |  | at 140 90, 1219 drawn |
| FillStyle 0 | `FillStyle = 0 ⏎ FillColor = vbYellow` | at 140 90, 3224 drawn |
| FillStyle 1 | `FillStyle = 1 ⏎ FillColor = vbYellow` | at 140 90, 1219 drawn |
| FillStyle 2 | `FillStyle = 2 ⏎ FillColor = vbYellow` | at 140 90, 1470 drawn |
| FillStyle 3 | `FillStyle = 3 ⏎ FillColor = vbYellow` | at 140 90, 1445 drawn |
| FillStyle 4 | `FillStyle = 4 ⏎ FillColor = vbYellow` | at 140 90, 1470 drawn |
| FillStyle 5 | `FillStyle = 5 ⏎ FillColor = vbYellow` | at 140 90, 1471 drawn |
| FillStyle 6 | `FillStyle = 6 ⏎ FillColor = vbYellow` | at 140 90, 1668 drawn |
| FillStyle 7 | `FillStyle = 7 ⏎ FillColor = vbYellow` | at 140 90, 1722 drawn |
| DrawStyle 1 | `DrawStyle = 1` | at 140 90, 1123 drawn |
| DrawStyle 2 | `DrawStyle = 2` | at 140 90, 1007 drawn |
| DrawStyle 3 | `DrawStyle = 3` | at 140 90, 1009 drawn |
| DrawStyle 4 | `DrawStyle = 4` | at 140 90, 1063 drawn |
| DrawStyle 5 | `DrawStyle = 5` | at 140 90, 117 drawn |
| DrawStyle 6 | `DrawStyle = 6` | at 140 90, 1195 drawn |
| DrawMode 1 | `Line (0, 0)-(80, 60), &H804020, BF ⏎ DrawMode = 1` | at 140 90, 5936 drawn |
| DrawMode 6 | `Line (0, 0)-(80, 60), &H804020, BF ⏎ DrawMode = 6` | at 140 90, 5931 drawn |
| DrawMode 7 | `Line (0, 0)-(80, 60), &H804020, BF ⏎ DrawMode = 7` | at 140 90, 5522 drawn |
| DrawMode 9 | `Line (0, 0)-(80, 60), &H804020, BF ⏎ DrawMode = 9` | at 140 90, 5936 drawn |
| DrawMode 15 | `Line (0, 0)-(80, 60), &H804020, BF ⏎ DrawMode = 15` | at 140 90, 4941 drawn |
| DrawMode 16 | `Line (0, 0)-(80, 60), &H804020, BF ⏎ DrawMode = 16` | at 140 90, 4717 drawn |
| User scale | `Scale (0, 0)-(100, 50)` | at 140 90, 1173 drawn |
| User scale, up | `Scale (-20, 100)-(120, -10)` | at 140.0083 89.97778, 1176 drawn |
| BorderStyle 1 | `BorderStyle = 1` | at 140 90, 2323 drawn |
| BorderStyle 1, Appearance 0 | `Appearance = 0 ⏎ BorderStyle = 1 ⏎ BackColor = vbWhite ⏎ ForeColor = vbBlack` | at 140 90, 1775 drawn |
| CurrentX and Cls | `CurrentX = 40 ⏎ CurrentY = 50 ⏎ Line -(70, 70) ⏎ Cls ⏎ Line -(70, 70)` | at 140 90, 1287 drawn |
| ForeColor | `ForeColor = vbMagenta` | at 140 90, 1219 drawn |

So a UserControl draws as a borderless PictureBox does, whatever is set.

### Places and sizes that aren't whole pixels

**The fifth and sixth probes** gave a UserControl such places and sizes from the form, through its Extender and by its own members, one after the other on one control. `UserControl.ScaleWidth`
and `ScaleHeight` read as its own `Width` and `Height` did each time, and `Extender.Width` and `Height` as the form's. Native and p-code logged the same.

Placed at 120, 120, 2400 by 1200:

| Statement | The form reads (Left, Top, Width x Height) | The control's own Width x Height | Resize |
|---|---|---|---|
| `u1.Width = 1111` | 120, 120, 1111 x 1200 | 1110 x 1200 | yes |
| `u1.Width = 1112, the same pixels` | 120, 120, 1112 x 1200 | 1110 x 1200 | no |
| `u1.Width = 1117` | 120, 120, 1117 x 1200 | 1110 x 1200 | no |
| `u1.Width = 1118` | 120, 120, 1118 x 1200 | 1125 x 1200 | yes |
| `u1.Height = 333` | 120, 120, 1118 x 333 | 1125 x 330 | yes |
| `u1.Height = 337` | 120, 120, 1118 x 337 | 1125 x 330 | no |
| `u1.Height = 338` | 120, 120, 1118 x 338 | 1125 x 345 | yes |
| `u1.Move 500, 600, 1500, 700` | 500, 600, 1500 x 700 | 1500 x 705 | yes |
| `u1.Move 507, 608, 1500, 700` | 507, 608, 1500 x 700 | 1500 x 690 | yes |
| `u1.Width = 1500, the same` | 507, 608, 1500 x 700 | 1500 x 690 | no |
| `u1.Width = 1500.4` | 507, 608, 1500 x 700 | 1500 x 690 | no |
| `Extender.Width = 1111` | 507, 608, 1111 x 700 | 1110 x 705 | yes |
| `Extender.Height = 333` | 507, 608, 1111 x 333 | 1110 x 330 | yes |
| `Extender.Width = 1118` | 507, 608, 1118 x 333 | 1125 x 330 | yes |
| `Extender.Move 500, 600, 1500, 700` | 500, 600, 1500 x 700 | 1500 x 705 | yes |
| `UserControl.Width = UserControl.Width` | 500, 600, 1500 x 700 | 1500 x 705 | no |
| `UserControl.Height = 700` | 500, 600, 1500 x 700 | 1500 x 705 | no |
| `UserControl.Width = 1507` | 500, 600, 1500 x 700 | 1500 x 705 | no |
| `UserControl.Width = 1508` | 495, 600, 1515 x 705 | 1515 x 705 | yes |
| `UserControl.Size 1507, 1111` | 495, 600, 1500 x 1110 | 1500 x 1110 | yes |

Placed at 128, 127, 1507 by 708:

| Statement | The form reads | The control's own | Resize |
|---|---|---|---|
| `as placed` | 128, 127, 1507 x 708 | 1500 x 720 | no |
| `u1.Left = 500` | 500, 127, 1507 x 708 | 1515 x 720 | yes |
| `u1.Left = 507` | 507, 127, 1507 x 708 | 1500 x 720 | yes |
| `u1.Top = 600` | 507, 600, 1507 x 708 | 1500 x 705 | yes |
| `u1.Top = 608` | 507, 608, 1507 x 708 | 1500 x 705 | no |
| `u1.Width = 1500` | 507, 608, 1500 x 708 | 1500 x 705 | no |
| `u1.Height = 700` | 507, 608, 1500 x 700 | 1500 x 705 | no |
| `u1.Left = 500, again` | 500, 608, 1500 x 700 | 1500 x 690 | yes |
| `u1.Top = 600, again` | 500, 600, 1500 x 700 | 1500 x 705 | yes |
| `u1.Move 507` | 507, 600, 1500 x 700 | 1500 x 705 | no |
| `u1.Move 500, 600` | 500, 600, 1500 x 700 | 1500 x 705 | no |
| `u1.Move 507, 608` | 507, 608, 1500 x 700 | 1500 x 690 | yes |
| `u1.Move 500, 600, 1500` | 500, 600, 1500 x 700 | 1500 x 705 | yes |
| `u1.Move 508, 607, 1507` | 508, 607, 1507 x 700 | 1500 x 705 | no |
| `u1.Move 508, 607, 1507, 703` | 508, 607, 1507 x 703 | 1500 x 705 | no |
| `u1.Top = 600, last` | 508, 600, 1507 x 703 | 1500 x 705 | no |
| `UserControl.Width = 1200, off whole pixels` | 510, 600, 1200 x 705 | 1200 x 705 | yes |
| `Extender.Left = 508` | 508, 600, 1200 x 705 | 1200 x 705 | no |
| `UserControl.Height = 900` | 510, 600, 1200 x 900 | 1200 x 900 | yes |

- **The form keeps the twips it gave, and the control reads whole pixels.** So `UserControl.Width` and `Extender.Width` can part by up to a pixel.
- **Placed or moved, each edge goes to a whole pixel,** and the size is what's between them. So `u1.Left = 500` made the control a pixel wider and raised its Resize. `Move` does the same,
  with one Resize.
- **Given a `Width` or a `Height`, both sizes are rounded by themselves,** wherever the control is: at Top 608 the height was 705 after `u1.Height = 700`, and 690 after the next move.
- **Resize runs only when the size in pixels changes.** 1111, 1112 and 1117 were the same size to it.
- **Its own `Width`, `Height` or `Size` puts its corner on a whole pixel too,** when it changes the size: Left went from 500 to 495, and from 508 to 510.
- A windowless one read the same sizes and had the same Resizes. It was painted after nearly every statement.

**A trap in a form written by hand.** VB6 saves `_ExtentX` and `_ExtentY` for each UserControl on a form. Without them the control's own Width and Height start at 0, so `UserControl.Width = 3000` gave a control 3000 by 0. The first run of this probe did that.

**In HexIDE before #7123** most of the bare names became new variables, and nearly all of those behind `UserControl.` were refused.

## `UserControl` as a value, and `Me` beside it (2026-12-25, #7589, `/make`, native and p-code, SP6)

**The question.** Inside a UserControl's own code, `UserControl.ScaleWidth` reads a member. Can `UserControl` itself be stored, passed or tested, and what does `Me` give instead?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row. The statement is in a Public Sub of the
UserControl `U1`, 1500 by 1000 twips, which holds a TextBox `Tx`. Native and p-code logged the same lines.

| Statement | VB6 |
|---|---|
| `Set o = UserControl`, `o As Object`; `Set v = UserControl`, `v` a Variant | compile error, "Invalid use of base class name" |
| `TypeName(UserControl)`; `Array(UserControl)`; `Tk UserControl`, a Sub taking an Object | the same |
| `CallByName(UserControl, "ScaleWidth", VbGet)` | the same |
| `UserControl Is Nothing` | False |
| `With UserControl`, `.ScaleWidth` | 1500 |
| `UserControl.Name`; `UserControl.Controls.Count` | U1; 1 |
| `UserControl.UserControl` | compile error, "Method or data member not found" |
| `Set o = Me` | the control: `TypeName(o)` is U1 |
| `Me.ScaleWidth`, early-bound | compile error, "Method or data member not found" |
| `o.ScaleWidth`, with `o` set to `Me` | 438 |
| `Me.Pub`, a Public variable of the control's | works |
| `Tx.Container`; `Tx.Parent` | the control itself: `Is Me` is True for both |

- **`UserControl` isn't a value.** It goes before a dot, after `With`, and beside `Is`, and nothing keeps a reference to it. (scope: the rows above)
- **`Me` is the control's own class,** with the members its code declares and none of the base class's, early-bound or late.

**`RightToLeft` on this guest,** which has no right-to-left language installed: a form saved with `RightToLeft = -1` read False, and `Ambient.RightToLeft` False with it. Setting it True at run time raised nothing and left both
False. So these rows can't say what `Ambient.RightToLeft` gives on a right-to-left form.

**Not measured:** `Ambient.RightToLeft` on a system with a right-to-left language; the same statements in a PropertyPage.

**In HexIDE,** by #7589, read on main `66f87bf26`: these uses of `UserControl` are refused at run time, naming #4693.
