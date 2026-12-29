## The members every control has, on thirty-seven of them (2026-12-26, #9011, `/make`, native and p-code, SP6)

**The question.** VB6 gives a control on a form members that the control itself knows nothing of: where it is, whether it shows, its `Tag` and its tip. Which control has which, and are they the same on one from a library?

**The probe.** Eleven projects, native and p-code, which gave the same lines:
- **Three more controls,** a Winsock, an Internet Transfer control and an MSComm, were asked 60 of these later: [they answer as the CommonDialog does](in-box-controls-the-winsock.md).
- **Every member on every control:** 73 questions, late-bound through `As Control`, to the nineteen controls of MSCOMCTL, MSFLXGRD, RICHTX32, COMDLG32, TABCTL32, MSCOMCT2 and MSMASK32, and to eighteen of VB6's own (no OLE, Data or Menu). Then again in pixels, and `SetFocus` on a form that shows.
- **Odd values:** 127 more questions to each, with `Null`, texts, fractions and numbers too big. And 38 with an MSFlexGrid, early-bound, in its form's own code.
- **The same members saved in a form's file,** read back after `Load`, for all thirty-seven.
- **All thirty-seven inside a Frame, a PictureBox and a Frame in a Frame,** and twelve in an SSTab, on either tab, and in a Toolbar.
- **Seventeen forms** where a library's control has `TabIndex` 0 and a TextBox 1, and one form for control arrays, named arguments and a Frame that is disabled or hidden.

**The answer: a library's control behaves as VB6's own do, in every value, error and rounding asked.** What differs is only which of them have a member.

### Which control has which

| Member | Of the libraries' nineteen | Of VB6's own eighteen |
|---|---|---|
| `Name`, `Index`, `Tag`, `Parent` | all | all |
| `Left`, `Top`, `Width`, `Height`, `Move` | all but ImageList and CommonDialog | all but Line and Timer |
| `Visible`, `Container`, `ZOrder`, `Drag` | the same | all but Timer |
| `Enabled` | the same | all but Line and Shape |
| `TabIndex` | the same | all but Image, Line, Shape and Timer |
| `ToolTipText` | the same | all but the scroll bars, Line, Shape and Timer |
| `WhatsThisHelpID`, `DragMode`, `DragIcon` | the same | all but Line, Shape and Timer |
| `TabStop`, `CausesValidation`, `SetFocus` | the same, less ProgressBar, StatusBar, Toolbar and FlatScrollBar | all but Frame, Image, Label, Line, Shape and Timer |
| `HelpContextID` | the same, but a Toolbar has one, its own | all but Image, Label, Line, Shape and Timer |
| `hWnd` | all but ImageList and CommonDialog | all but Image, Label, Line, Shape and Timer |
| `Refresh` | the same, less SSTab, UpDown and Animation | all but Timer |
| `Object` | all | none |

- **A member that a control lacks is 438,** late-bound. One exception: `Left` and `Top` of an ImageList, a CommonDialog and a Timer are 393 to read and 382 to set.
- **`Object` is the control without VB6's members:** `Object.Name`, `.Left`, `.Tag`, `.Move` and `.SetFocus` are 438, while `Object.Enabled` and `Object.hWnd` answer. `Object Is` the control is False.

### Values and errors

| Statement, late-bound | VB6 |
|---|---|
| `Left` to `Height` | a Single, in the container's `ScaleMode`. `Left = 10.5` reads 10 and `11.5` reads 12. In a pixel PictureBox, 100 twips read 6.666667. Inside a Frame they're twips, whatever the form has |
| ... `= "300"`, `= Empty` | 300, and 0 |
| ... `= "abc"`, `= Null`, `= 1E+20` | 13, 13, 6 |
| `Width = -5`, `Height = -5` | 380, and nothing changes. `-0.4` is taken as 0 |
| `Move`, with one to four arguments | sets them all. With none, or five: 450 |
| `Move 100, 120, -5`, and `-0.4` too | 5, and nothing moves |
| `Move 100, , 900` | 448 |
| `Move "abc"`, `Move 1, Null`, `Move 1E+20` | 13, 13, 6 |
| `Visible` before the form shows | False, whatever it's set to. Image, Label, Line and Shape read their own |
| `Visible` or `Enabled = 0.4`, `= "True"`, `= "x"`, `= Null` | True, True, 13, 13 |
| `Tag = 5`, `= True`, `= Empty`, `= Null` | "5", "-1", "", 13. `ToolTipText` the same |
| `TabIndex = -1` | 380 |
| `HelpContextID`, `WhatsThisHelpID` | a Long. `"7"` is 7, 2.5 is 2, `True` is -1; `1E+10` is 6, `"x"` and Null are 13 |
| `DragMode` | an Integer. 2 and -1 are 380, 40000 is 6 |
| `ZOrder 2`, `ZOrder Null`, `ZOrder 0, 1` | 5, 13, 450 |
| `Drag 0`, `Drag 2` with nothing dragged; `Drag 3` | nothing happens; 5 |
| `Refresh 1` | 450 |
| `Name = "x"`, `Index = 1` | 382 |
| `Parent = Form1`, `Set Parent = Form1` | 13, 383. By a TextBox's own name the first is a compile error, "Invalid use of property" |
| `Container = Pic` without `Set`; `Set Container =` Nothing, a CommandButton or itself | 5, or 438 by the control's own name; 425 |
| `DragIcon` | a Picture, whose `Handle` is 0 where there's none. It takes an icon with `Set` and without, from a variable or a Variant, and Nothing |
| `DragIcon = Pic`, a PictureBox | its picture. `Set DragIcon = Text1` is 13, `= Empty` 424 |
| `Left(1)` | 385 |
| `SetFocus` on a form that doesn't show, or on a hidden or disabled control | 5 |

**The texts** of the errors above, with the member's own name in them:

| Error | Text |
|---|---|
| 382, 383 | `'Left' property cannot be set at run time`, `'Parent' property is read-only` |
| 385, 393 | `Must specify index when using property array`, `'Left' property cannot be read at run time` |
| 343, 438, 450 | `Object not an array`, `Object doesn't support this property or method`, `Wrong number of arguments or invalid property assignment` |

A value that is no number comes first: `Left = "abc"` on an ImageList is 13, not 382.

**Early-bound, on an MSFlexGrid, two things differ:** Null is 94, and `Tag = True` is "True". Named arguments, as in `Grid1.Move Left:=150`, compile and are 446 (438 through `As Control`).

### The least size

| `Width = 0` and `Height = 0` | Read back |
|---|---|
| fifteen of the libraries', and the scroll bars | 30 and 30 |
| Frame, Image, Label, PictureBox, Shape | 15 and 15 |
| Toolbar, two empty rows of buttons high | 30 and 390, whatever `Height` is set to |
| SSTab with three tabs | 1845 and 300 |

**The limit is counted in whole pixels:** 7 gives 30, but 29 stays 29, since that rounds to two pixels. A Toolbar's `Width` is in whole pixels, too: 1507 reads 1500. So are its `Left` and `Top` after a `Move` that gives a width: 100 reads 105. Set by themselves they stay: `Left = 10.5` reads 10.

### In a form's file, and on a new element

- **What's saved is what's read,** for `Tag`, `ToolTipText`, `Visible`, `WhatsThisHelpID`, `DragMode`, `CausesValidation`, `HelpContextID` and `TabStop`, on each control that has the member.
- **`Load Grid(1)` copies what `Grid(0)` has now,** not what its form saved: `HelpContextID`, `WhatsThisHelpID`, `ToolTipText`, `Tag`, `TabStop`, `DragMode`, `DragIcon`, `CausesValidation`, `Enabled`, `MousePointer`, `MouseIcon` and the font. VB6's own controls the same.
- **A library's control copies its own properties and its items as well,** all that code has set. Asked for 345 settings on 18 controls, each on a form of its own, and for what the items hold:

| Copied | Not copied |
|---|---|
| ListView: the settings, the columns with key, width, alignment and Tag; items with key, text and check; sub-items with key, text, colour, bold and tip | an item's `Selected`, `Bold`, `ForeColor`, `Tag`, `ToolTipText` and `Ghosted`, a sub-item's `Tag`, a column's `Position`, `SelectedItem` and `DropHighlight` |
| TreeView: the settings; nodes with key, text, parent, check, bold and colours; the selected one | a node's `Tag`. **Every node with children is `Expanded` True,** and a node put before another stands behind it |
| StatusBar: the settings, and every property of its panels | |
| TabStrip: the settings; tabs with key, caption, `Tag` and tip | `HighLighted`, and which tab is selected: it's the first |
| Toolbar, ImageList: the settings and the buttons or pictures | |
| ImageCombo: the settings | its items and its `Text` |
| MSFlexGrid: `Rows`, `Cols`, `FixedRows`, `FixedCols`, `FormatString`, `RowHeightMin`, colours and lines | what's in the cells, `RowHeight`, `ColWidth`, `ColAlignment`, the current cell, `TopRow` |
| MaskEdBox: `Mask`, `MaxLength`, `PromptChar`, `Format` and the rest | `Text` |
| RichTextBox: the text with its looks, and the settings | the selection |
| SSTab: `Tabs`, `Tab`, captions, pictures and the settings | `TabEnabled` and `TabVisible` |
| Slider: the settings, `Value`, and the selection while `SelectRange` is True | `Text` |
| CommonDialog, MonthView, DTPicker, UpDown, FlatScrollBar, Animation: every property asked | |
| ProgressBar: the settings | `Value`: it's 0 |

- **An item's `Tag` is copied as a text:** a number too, and an object or an array becomes an empty text.
- **`Load` of a ListView is error 372,** "Failed to load control 'ListView' from MSCOMCTL.OCX", when its items use the pictures of an ImageList and a column's `Tag` is an object. Which of the two it is, wasn't asked. With `SmallIcons` set and no item that uses it, it loads.

### In a container that is hidden or disabled

Asked in a Frame, a PictureBox, a Frame in a Frame, an SSTab and a Toolbar. **The container makes no difference.**

| | `Visible`, the container hidden | `Enabled`, the container disabled |
|---|---|---|
| each control with a window: the libraries' seventeen that show, and thirteen of VB6's own | **False** | **False** |
| Image, Label | its own | **False** |
| Line, Shape | its own | 438 |
| Timer | 438 | its own |

- **The container's own value comes first.** `Visible = True` in a hidden Frame still reads False, and is True once the Frame shows.
- **A disabled form is the same** as a disabled container.
- **On an SSTab's other tab** a control reads `Visible` True and `Enabled` True, though it can't be seen.

**In a PictureBox with `ScaleMode` 3** each control's place is in pixels: `Move 20, 30, 60, 40` reads back so. An SSTab with three tabs stays 123 wide, a Toolbar 26 high.

### After Controls.Remove, and after Unload of an array's element

A variable still holds the control, an MSFlexGrid or a TextBox, and `TypeName` names it. Everything else is an error:

| Asked | After `Controls.Remove` | After `Unload Grid(1)` |
|---|---|---|
| `Left`, `Name`, `Tag`, `Visible`, `Enabled`, `ToolTipText`, `TabStop`, `HelpContextID`, `Container`, `Parent`, `Move`, `ZOrder`, `SetFocus`, `Drag` | 735 | 340 |
| the grid's own `Rows` and `Refresh` | 438 | 438 |

### The first focus

**A library's control with the lowest `TabIndex` gets it, as a TextBox would:** `ActiveControl` is the control in `Form_Activate`, and its `GotFocus` follows. ListView, TreeView, Slider, TabStrip, ImageCombo, MSFlexGrid, RichTextBox, SSTab, DTPicker, MonthView, UpDown, Animation and MaskEdBox do. ProgressBar, StatusBar, Toolbar and FlatScrollBar don't, and the TextBox behind them has it.

**Tab and Shift+Tab** go through an SSTab to what's on the tab that shows, and never to what's on another. The SSTab itself is passed by when its `TabStop` is False, and what's on it isn't.

**HexIDE** gives the same but for this: `Load` of a ListView whose items use an ImageList is refused by name, `hWnd` and `Object` aren't there, a `DragIcon` that the form saved can't be read ([#6531](https://github.com/hexide-io/HexIDE/issues/6531)), a `Container` can't be set ([#7857](https://github.com/hexide-io/HexIDE/issues/7857)), nothing is dragged ([#9015](https://github.com/hexide-io/HexIDE/issues/9015)), and the Toolbar's and the SSTab's own sizes aren't followed. A DTPicker never has the focus ([#1094](https://github.com/hexide-io/HexIDE/issues/1094)). A Toolbar and a MonthView can't be inside a container yet.
