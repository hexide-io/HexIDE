## Which events an assignment raises, on every built-in control (2026-12-28, #9117, `/make`, native and p-code, SP6)

**The question.** A program sets `Check1.Value = 1` or `Combo1.ListIndex = 2` in `Form_Load`. Which events run, at which moment, and does it matter that the form isn't shown yet?

**The probe.** A form with every built-in control and a handler for each event that code can raise. 345 statements, each on a new form, once with the form only loaded and once with it shown, on a signed-in desktop. What came at once was logged apart from what came after a `DoEvents`. 43 more statements went into the odd answers. Native and p-code gave the same.

### What the tables show

- **It makes no difference that the form isn't shown.** 340 of the 345 raise the same. The others are the focus, which leaves a TextBox that is disabled or hidden, a maximised or minimised form, which has a `Resize` only when it's shown, and a Timer.
- **The events run inside the statement,** before the next one. Only the focus and the Timer wait for `DoEvents`, and the form's `Resize` after its menu was hidden.
- **`Enabled = False` and `Visible = False` don't stop them.**
- **The same value again raises nothing,** with these exceptions:
  - **`SelText` raises `Change` at every assignment,** also `""` with nothing selected, and the same letters again.
  - **A PictureBox's `Picture` raises `Change` at every assignment,** also the same picture, and Nothing where there was none.
  - **A scroll bar whose saved `Value` isn't 0 raises `Change` at its first assignment, also of that value.** The second time it doesn't. (discriminating: `VScroll1`, saved with 10, and `HScroll1`, saved without)
  - **`ListIndex = -1` in a list with `MultiSelect` or check boxes** raises `Click` also as the first thing after the items were added. What `ListIndex` was before wasn't read.
- **An OptionButton that goes off by another raises nothing.** Only the new one has a `Click`. Setting one to False raises nothing either.
- **A ComboBox:** `ListIndex` raises `Click`, `Text` raises `Change`, and with Style 2 `Text` raises `Click`. Where `Text` was already that item, Style 0 and 1 raise nothing, Style 2 raises `Click` all the same.
- **`RemoveItem`, `Clear` and `List(i) =` raise nothing,** though the chosen item goes or changes.
- **`Selected(i) =` in a list with check boxes** raises `ItemCheck` and then `Click`.
- **A scroll bar's `Min` and `Max`** raise `Change` when they push the value.
- **`Alignment =` raises a TextBox's `Change`.** `FontSize`, `MaxLength` and the others don't.
- **`FileName =` with a file that's there raises `PatternChange` and then `DblClick`:** the box then shows that one file, and `Pattern` is its name. With a pattern it's `PatternChange` alone, and with the name it has already nothing. **A file in another folder raises `PathChange` first,** then the other two. The name's case doesn't count.
- **A PictureBox's `Resize`** comes with a new size, and also with `BorderStyle` and `Appearance`, which leave the size as it is. With `AutoSize` it comes before `Change`.
- `Load` of a new element of a control array raises nothing for it.

### The tables

"After" names what was done before, without its events.

**TextBox**

| Raises | |
|---|---|
| `Change` | `Text1.Text = "x"`; `Text1.Text = "ABC"`; `Text1.Text = ""`; `Text1 = "x"`; `Text1.Text = 5`; `Text1.Text = "x": Text1.Text = "x"`; `Text1.SelText = "q"`; `Text1.SelText = ""`; `Text1.SelText = ""` after `Text1.SelStart = 0: Text1.SelLength = 3`; `Text1.Text = "abcdef"` after `Text1.MaxLength = 2`; `Text1.Alignment = 1`; `Text2.Text = "a" & vbCrLf & "b"`; `With Text1: .Text = "x": End With`; `CallByName Text1, "Text", 4, "x"`; `Controls("T1").Text = "x"` |
| **none** | `Text1.Text = "abc"`; `Text1.SelStart = 1`; `Text1.MaxLength = 1`; `Text1.PasswordChar = "*"`; `Text1.Locked = True`; `Text1.FontSize = 14`; `Text1.Enabled = False`; `Text1.Visible = False`; `Text1.Move 0, 0, 500, 500`; `Text1.BackColor = vbRed`; `Text2.Text = Text2.Text`; `Text1.Tag = "x"`; `Text1.TabIndex = 0`; `Text1.Refresh` |

**Label**

| Raises | |
|---|---|
| `Change` | `Label1.Caption = "x"`; `Label1 = "x"` |
| **none** | `Label1.Caption = "lab"`; `Label1.AutoSize = True`; `Label1.FontSize = 14`; `Label1.Tag = "x"`; `Label1.Visible = False` |

**CheckBox**

| Raises | |
|---|---|
| `Click` | `Check1.Value = 1`; `Check1.Value = 2`; `Check1 = 1`; `Check1.Value = 0` after `Check1.Value = 1`; `Check1.Enabled = False: Check1.Value = 1`; `Check1.Visible = False: Check1.Value = 1`; `Check1.Value = vbUnchecked` after `Check1.Value = vbGrayed` |
| **none** | `Check1.Value = 0`; `Check1.Value = 1` after `Check1.Value = 1`; `Check1.Caption = "z"`; `Check1.Value = True` after `On Error Resume Next` |
| `Click`, `Click` | `Check1.Value = 1: Check1.Value = 0` |

**OptionButton**

| Raises | |
|---|---|
| `Click` | `Option1.Value = True`; `Option1 = True`; `Option2.Value = True` after `Option1.Value = True`; `Option2.Value = True` after `Option2.Value = False`; `Option1.Enabled = False: Option1.Value = True`; `Option1.Visible = False: Option1.Value = True` |
| **none** | `Option2.Value = True`; `Option2.Value = False`; `Option1.Value = False`; `Option1.Value = True` after `Option1.Value = True` |
| `Click(0)` | `Option(0).Value = True` |
| `Click(1)` | `Option(1).Value = True` after `Option(0).Value = True` |

**CommandButton**

| Raises | |
|---|---|
| `Click` | `Command1.Value = True`; `Command1 = True`; `Command1.Enabled = False: Command1.Value = True`; `Command1.Visible = False: Command1.Value = True`; `Command2.Value = True`; `CallByName Command1, "Value", 4, True` |
| **none** | `Command1.Value = False`; `Command1.Default = True`; `Command1.Cancel = True`; `Command1.Caption = "z"` |

**ComboBox, Style 0**

| Raises | |
|---|---|
| **none** | `Combo1.AddItem "a"`; `Combo1.ListIndex = -1`; `Combo1.ListIndex = 1` after `Combo1.ListIndex = 1`; `Combo1.Text = "b"` after `Combo1.ListIndex = 1`; `Combo1.RemoveItem 1` after `Combo1.ListIndex = 1`; `Combo1.RemoveItem 0` after `Combo1.ListIndex = 1`; `Combo1.Clear` after `Combo1.ListIndex = 1`; `Combo1.Clear`; `Combo1.List(1) = "n"` after `Combo1.ListIndex = 1`; `Combo1.AddItem "0", 0` after `Combo1.ListIndex = 1`; `Combo1.TopIndex = 1`; `Combo1.FontSize = 14` |
| `Click` | `Combo1.ListIndex = 1`; `Combo1.ListIndex = 2` after `Combo1.ListIndex = 1`; `Combo1.ListIndex = -1` after `Combo1.ListIndex = 1`; `Combo1.Enabled = False: Combo1.ListIndex = 1`; `Combo1.Visible = False: Combo1.ListIndex = 1` |
| `Change` | `Combo1.Text = "b"`; `Combo1.Text = "c"` after `Combo1.ListIndex = 1`; `Combo1.Text = "zz"`; `Combo1.Text = ""`; `Combo1.SelText = "q"`; `Combo1 = "b"` |

**ComboBox, Style 1**

| Raises | |
|---|---|
| **none** | `Combo1.AddItem "a"`; `Combo1.ListIndex = -1`; `Combo1.ListIndex = 1` after `Combo1.ListIndex = 1`; `Combo1.Text = "b"` after `Combo1.ListIndex = 1`; `Combo1.RemoveItem 1` after `Combo1.ListIndex = 1`; `Combo1.RemoveItem 0` after `Combo1.ListIndex = 1`; `Combo1.Clear` after `Combo1.ListIndex = 1`; `Combo1.Clear`; `Combo1.List(1) = "n"` after `Combo1.ListIndex = 1`; `Combo1.AddItem "0", 0` after `Combo1.ListIndex = 1`; `Combo1.FontSize = 14` |
| `Click` | `Combo1.ListIndex = 1`; `Combo1.ListIndex = 2` after `Combo1.ListIndex = 1`; `Combo1.ListIndex = -1` after `Combo1.ListIndex = 1`; `Combo1.Enabled = False: Combo1.ListIndex = 1`; `Combo1.Visible = False: Combo1.ListIndex = 1` |
| `Change` | `Combo1.Text = "b"`; `Combo1.Text = "c"` after `Combo1.ListIndex = 1`; `Combo1.Text = "zz"`; `Combo1.Text = ""`; `Combo1.SelText = "q"`; `Combo1 = "b"` |
| `Scroll` | `Combo1.TopIndex = 1` |

**ComboBox, Style 2**

| Raises | |
|---|---|
| **none** | `Combo1.AddItem "a"`; `Combo1.ListIndex = -1`; `Combo1.ListIndex = 1` after `Combo1.ListIndex = 1`; `Combo1.Text = "zz"`; `Combo1.Text = ""`; `Combo1.RemoveItem 1` after `Combo1.ListIndex = 1`; `Combo1.RemoveItem 0` after `Combo1.ListIndex = 1`; `Combo1.Clear` after `Combo1.ListIndex = 1`; `Combo1.Clear`; `Combo1.List(1) = "n"` after `Combo1.ListIndex = 1`; `Combo1.AddItem "0", 0` after `Combo1.ListIndex = 1`; `Combo1.SelText = "q"`; `Combo1.TopIndex = 1`; `Combo1.FontSize = 14` |
| `Click` | `Combo1.ListIndex = 1`; `Combo1.ListIndex = 2` after `Combo1.ListIndex = 1`; `Combo1.ListIndex = -1` after `Combo1.ListIndex = 1`; `Combo1.Text = "b"`; `Combo1.Text = "b"` after `Combo1.ListIndex = 1`; `Combo1.Text = "c"` after `Combo1.ListIndex = 1`; `Combo1 = "b"`; `Combo1.Enabled = False: Combo1.ListIndex = 1`; `Combo1.Visible = False: Combo1.ListIndex = 1` |

**ListBox**

| Raises | |
|---|---|
| **none** | `List1.AddItem "a"`; `List1.ListIndex = -1`; `List1.ListIndex = 1` after `List1.ListIndex = 1`; `List1.Selected(1) = False`; `List1.Selected(1) = True` after `List1.Selected(1) = True`; `List1.RemoveItem 1` after `List1.ListIndex = 1`; `List1.RemoveItem 0` after `List1.ListIndex = 1`; `List1.Clear` after `List1.ListIndex = 1`; `List1.List(1) = "n"` after `List1.ListIndex = 1`; `List1.AddItem "0", 0` after `List1.ListIndex = 1` |
| `Click` | `List1.ListIndex = 1`; `List1.ListIndex = 2` after `List1.ListIndex = 1`; `List1.ListIndex = -1` after `List1.ListIndex = 1`; `List1.Selected(1) = True`; `List1.Selected(1) = False` after `List1.Selected(1) = True`; `List1.Selected(2) = True` after `List1.Selected(1) = True`; `List1.Text = "b"`; `List1 = "b"`; `List1.Enabled = False: List1.ListIndex = 1` |
| `Scroll` | `List1.TopIndex = 5` after `Dim i As Long: For i = 1 To 30: List1.AddItem i: Next` |

**ListBox, MultiSelect 2**

| Raises | |
|---|---|
| **none** | `List1.AddItem "a"`; `List1.ListIndex = 1` after `List1.ListIndex = 1`; `List1.Selected(1) = False`; `List1.Selected(1) = True` after `List1.Selected(1) = True`; `List1.RemoveItem 1` after `List1.ListIndex = 1`; `List1.RemoveItem 0` after `List1.ListIndex = 1`; `List1.Clear` after `List1.ListIndex = 1`; `List1.List(1) = "n"` after `List1.ListIndex = 1`; `List1.AddItem "0", 0` after `List1.ListIndex = 1` |
| `Click` | `List1.ListIndex = 1`; `List1.ListIndex = -1`; `List1.ListIndex = 2` after `List1.ListIndex = 1`; `List1.ListIndex = -1` after `List1.ListIndex = 1`; `List1.Selected(1) = True`; `List1.Selected(1) = False` after `List1.Selected(1) = True`; `List1.Selected(2) = True` after `List1.Selected(1) = True`; `List1.Text = "b"`; `List1 = "b"`; `List1.Enabled = False: List1.ListIndex = 1` |
| `Scroll` | `List1.TopIndex = 5` after `Dim i As Long: For i = 1 To 30: List1.AddItem i: Next` |

**ListBox, Style 1**

| Raises | |
|---|---|
| **none** | `List1.AddItem "a"`; `List1.ListIndex = 1` after `List1.ListIndex = 1`; `List1.Selected(1) = False`; `List1.Selected(1) = True` after `List1.Selected(1) = True`; `List1.RemoveItem 1` after `List1.ListIndex = 1`; `List1.RemoveItem 0` after `List1.ListIndex = 1`; `List1.Clear` after `List1.ListIndex = 1`; `List1.List(1) = "n"` after `List1.ListIndex = 1`; `List1.AddItem "0", 0` after `List1.ListIndex = 1` |
| `Click` | `List1.ListIndex = 1`; `List1.ListIndex = -1`; `List1.ListIndex = 2` after `List1.ListIndex = 1`; `List1.ListIndex = -1` after `List1.ListIndex = 1`; `List1.Text = "b"`; `List1 = "b"`; `List1.Enabled = False: List1.ListIndex = 1` |
| `ItemCheck`, `Click` | `List1.Selected(1) = True`; `List1.Selected(1) = False` after `List1.Selected(1) = True`; `List1.Selected(2) = True` after `List1.Selected(1) = True` |
| `Scroll` | `List1.TopIndex = 5` after `Dim i As Long: For i = 1 To 30: List1.AddItem i: Next` |

**ListBox, Sorted**

| Raises | |
|---|---|
| **none** | `List1.AddItem "a"`; `List1.ListIndex = -1`; `List1.ListIndex = 1` after `List1.ListIndex = 1`; `List1.Selected(1) = False`; `List1.Selected(1) = True` after `List1.Selected(1) = True`; `List1.RemoveItem 1` after `List1.ListIndex = 1`; `List1.RemoveItem 0` after `List1.ListIndex = 1`; `List1.Clear` after `List1.ListIndex = 1`; `List1.List(1) = "n"` after `List1.ListIndex = 1`; `List1.AddItem "0", 0` after `List1.ListIndex = 1` |
| `Click` | `List1.ListIndex = 1`; `List1.ListIndex = 2` after `List1.ListIndex = 1`; `List1.ListIndex = -1` after `List1.ListIndex = 1`; `List1.Selected(1) = True`; `List1.Selected(1) = False` after `List1.Selected(1) = True`; `List1.Selected(2) = True` after `List1.Selected(1) = True`; `List1.Text = "b"`; `List1 = "b"`; `List1.Enabled = False: List1.ListIndex = 1` |
| `Scroll` | `List1.TopIndex = 5` after `Dim i As Long: For i = 1 To 30: List1.AddItem i: Next` |

**scroll bars**

| Raises | |
|---|---|
| `Change` | `HScroll1.Value = 5`; `HScroll1.Value = 10`; `HScroll1 = 5`; `HScroll1.Max = 20` after `HScroll1.Value = 50`; `HScroll1.Min = 20`; `HScroll1.Min = 60` after `HScroll1.Value = 50`; `HScroll1.Enabled = False: HScroll1.Value = 5`; `HScroll1.Visible = False: HScroll1.Value = 5`; `HScroll1.Min = 100: HScroll1.Max = 0`; `VScroll1.Value = 5`; `VScroll1.Value = 10`; `VScroll1.Value = 0`; `VScroll1 = 5`; `VScroll1.Max = 20` after `VScroll1.Value = 50`; `VScroll1.Min = 20`; `VScroll1.Min = 60` after `VScroll1.Value = 50`; `VScroll1.Enabled = False: VScroll1.Value = 5`; `VScroll1.Visible = False: VScroll1.Value = 5`; `VScroll1.Max = -100`; `VScroll1.Min = 100: VScroll1.Max = 0` |
| **none** | `HScroll1.Value = 0`; `HScroll1.Value = 5` after `HScroll1.Value = 5`; `HScroll1.Max = 200`; `HScroll1.LargeChange = 10`; `HScroll1.Value = 500` after `On Error Resume Next`; `HScroll1.Max = -100`; `VScroll1.Value = 5` after `VScroll1.Value = 5`; `VScroll1.Max = 200`; `VScroll1.LargeChange = 10`; `VScroll1.Value = 500` after `On Error Resume Next` |

**PictureBox**

| Raises | |
|---|---|
| `Resize` | `Picture1.Width = 3000`; `Picture1.Height = 300`; `Picture1.Move 0, 0, 2000, 300`; `Picture1.BorderStyle = 0`; `Picture1.Appearance = 0`; `Picture1.Align = 1` |
| **none** | `Picture1.Width = Picture1.Width`; `Picture1.Move 5, 5`; `Picture1.ScaleMode = 3`; `Picture1.AutoSize = True`; `Picture1.AutoRedraw = True`; `Picture1.Cls`; `Picture1.Refresh`; `Picture1.Visible = False`; `Picture1.Print "x"`; `Picture1.BackColor = vbRed`; `Picture1.CurrentX = 50`; `Picture1.FontSize = 14`; `Picture1.Scale (0, 0)-(10, 10)` |
| `Change` | `Set Picture1.Picture = Nothing`; `Set Picture1.Picture = LoadPicture()` |

**Frame, Image**

| Raises | |
|---|---|
| **none** | `Frame1.Caption = "z"`; `Frame1.Width = 3000`; `Frame1.Enabled = False`; `Image1.Width = 3000`; `Image1.Stretch = True`; `Image1.BorderStyle = 1` |

**DriveListBox**

| Raises | |
|---|---|
| **none** | `Drive1.Drive = "c:"`; `Drive1.Refresh`; `Drive1.ListIndex = Drive1.ListIndex`; `Drive1.Drive = "q:"` after `On Error Resume Next` |

**DirListBox**

| Raises | |
|---|---|
| **none** | `Dir1.Path = App.Path`; `Dir1.Path = Dir1.Path`; `Dir1.Path = App.Path` after `Dir1.Path = App.Path`; `Dir1.Refresh`; `Dir1.ListIndex = -1`; `Dir1.Path = App.Path & "/none"` after `On Error Resume Next` |
| `Change` | `Dir1.Path = App.Path & "\.."` |
| `Click` | `Dir1.ListIndex = -2` |

**FileListBox**

| Raises | |
|---|---|
| **none** | `File1.Path = App.Path`; `File1.Path = App.Path` after `File1.Path = App.Path`; `File1.Pattern = "*.*"`; `File1.Pattern = "*.frm"` after `File1.Pattern = "*.frm"`; `File1.Refresh`; `File1.ListIndex = 0` after `File1.Path = App.Path: File1.ListIndex = 0`; `File1.Hidden = True`; `File1.Archive = False`; `File1.FileName = "none.txt"` after `On Error Resume Next` |
| `PathChange` | `File1.Path = App.Path & "\.."` |
| `PatternChange` | `File1.Pattern = "*.frm"`; `File1.FileName = App.Path & "\*.vbp"`; `File1.FileName = "*.vbp"` after `File1.Path = App.Path` |
| `Click` | `File1.ListIndex = 0` after `File1.Path = App.Path`; `File1.ListIndex = -1` after `File1.Path = App.Path: File1.ListIndex = 0`; `File1.Selected(0) = True` after `File1.Path = App.Path` |
| `PatternChange`, `DblClick` | `File1.FileName = "Form1.frm"` after `File1.Path = App.Path`; `File1.FileName = App.Path & "\Form1.frm"` |

**control arrays**

| Raises | |
|---|---|
| `Change(0)` | `Text(0).Text = "x"`; `Label(0).Caption = "x"` |
| `Change(1)` | `Text(1).Text = "x"` |
| **none** | `Load Text(2)`; `Load Text(2)` after `Text(0).Text = "q"`; `Unload Text(2)` after `Load Text(2)`; `Load Label(1)`; `Load Check(1)` after `Check(0).Value = 1`; `Load Option(2)`; `Load Option(2)` after `Option(1).Value = True`; `Set x = Controls.Add("VB.TextBox", "n1")` after `Dim x As Object`; `Controls.Remove "n1"` after `Dim x As Object: Set x = Controls.Add("VB.TextBox", "n1")` |
| `Change(2)` | `Text(2).Text = "x"` after `Load Text(2)` |
| `Click(0)` | `Check(0).Value = 1` |

**Form, menu, Timer**

| Raises | |
|---|---|
| `Form_Resize` | `Width = 5000`; `Height = 5000`; `Move 10, 10, 5000, 5000` |
| **none** | `Width = Width`; `Move 10, 10`; `Caption = "z"`; `ScaleMode = 3`; `BackColor = vbRed`; `Enabled = False`; `Refresh`; `Cls`; `AutoRedraw = True`; `FontSize = 14`; `mnuOne.Checked = True`; `mnuOne.Enabled = False`; `mnuFile.Visible = False`; `mnuOne.Caption = "z"`; `Timer1.Enabled = True`; `Timer1.Interval = 0`; `MousePointer = 11`; `WindowState = 2`; `WindowState = 1`; `Scale (0, 0)-(10, 10)`; `KeyPreview = True` |
