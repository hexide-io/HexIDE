## `Object` and the Extender's other names on an add-on control (2026-12-27, `/make`, native and p-code, SP6)

**The question.** A form adds names of its own to every control: `Tag`, `Left`, `ToolTipText`, `Object`. Which of them does each of the add-on controls have, and what is `Object`?

**The probe.** 19 controls from seven libraries (TABCTL32, MSFLXGRD, RICHTX32, COMDLG32, MSMASK32, MSCOMCT2, MSCOMCTL), one to a program, and each statement in a Sub of its own: `v = TypeName(X.Name)` for 20 names, and `X.Name = X.Name` for 15. Where VB6 refused to compile one, that one was replaced, and the rest built. Native and p-code logged the same.

| Name | On |
|---|---|
| `Name` (String), `Tag` (String), `Parent` (the form), `Object` | all 19 |
| `Index` | all, and error 343, Object not an array, on a control that isn't in one |
| `Left`, `Top`, `Width`, `Height` (Single), `Visible` (Boolean), `TabIndex`, `DragMode` (Integer), `WhatsThisHelpID` (Long), `ToolTipText` (String), `DragIcon` (Picture), `Container` | all but **CommonDialog and ImageList** |
| `HelpContextID` (Long) | the same 17 without FlatScrollBar, ProgressBar, StatusBar |
| `TabStop`, `CausesValidation` (Boolean) | the same 17 without FlatScrollBar, ProgressBar, StatusBar, Toolbar |
| `DataBindings` | SSTab, MSFlexGrid, RichTextBox, MaskEdBox, DTPicker, MonthView, Slider, Toolbar, TabStrip and ImageCombo |

- **Where a control lacks one, the program doesn't compile:** "Method or data member not found". So `CommonDialog1.Left` can't be written, though the form's file has a `Left` line for it.
- **Set to itself,** `X.Tag = X.Tag`, each of them runs, but `Name` and `Index`: "Wrong number of arguments or invalid property assignment", when compiling. `Object`, `Parent`, `Container`, `DragIcon` and `DataBindings` weren't tried that way.

### `Object` is the control without what the form adds

| Statement | Answer |
|---|---|
| `TypeName(X.Object)`, on the control, through an `As Object` or `As Control` variable, in a `With` | the class's name, `ListView`, on all 19 |
| `X.Object Is X.Object` | True |
| **`X.Object Is X`, either way round** | **False** (ListView, Slider, ImageList, SSTab) |
| `Set o = X.Object`, `o As Object`, or a parameter `As Object` | runs. `o.Value = 4` sets the control on the form |
| **`Set l = ListView1.Object`, `l As ListView` or `As Control`,** or a parameter `As ListView` | **error 13, Type mismatch.** `Set l = ListView1` runs, and `l.Name` is its name |
| `ListView1.Object.ListItems.Add , , "one"`, then `ListView1.ListItems.Count` | 1 |
| `X.Object.Value = 1`, then `X.Value`, and the other way round (Slider, ProgressBar, UpDown, FlatScrollBar) | 1 |
| `X.Object.Name`, `X.Object.Tag`, `X.Object.Object` | error 438: those are the form's, not the control's |
| `v = X.Object` | its default: 0 for a Slider, the RTF for a RichTextBox, the date for a DTPicker and a MonthView. Error 438 for one without a default, and 394 for a CommonDialog |
| `ImageList1.Object.ListImages.Count` | 0, an Integer |
| `Set ImageList1.Object = Nothing` | error 438. Through an `As Object` variable that holds a Slider, error 383, "'Object' property is read-only" |

**So a class's name means the control as the form has it,** with the form's names on it, and `Object` isn't that. The obvious guess, that a `ListView` variable takes a ListView's `Object`, is wrong.

**A collection read without an item,** `v = ListView1.ListItems`, and `ColumnHeaders`, `Nodes`, `Buttons`, `Panels`, `Tabs`, `ListImages` the same way: error 450.

**Not measured:** controls from other libraries.

### Which names `Object` lacks, and where it goes (2026-12-29, native and p-code, SP6)

**The probe.** 1,041 statements on the same 19 controls, through `X.Object` late-bound, on a form that also has two Sliders in an array, an ImageList with a picture in it, and handlers for the controls' events. Both builds gave the same in all.

**Error 438 on all 19,** to read, to set or to call: `Name`, `Tag`, `Parent`, `Object`, `Index`, `Left`, `Top`, `Width`, `Height`, `Visible`, `TabIndex`, `TabStop`, `DragMode`, `DragIcon`, `WhatsThisHelpID`, `ToolTipText`, `Container`, `CausesValidation`, `DataBindings`, `Align`, `Negotiate`, `DataField`, `DataMember`, `DataFormat`, `Move`, `ZOrder`, `SetFocus`, `Drag`, `ShowWhatsThis`. Two more are missing with one exception each: `HelpContextID`, which a Toolbar has of its own (a Long), and `DataSource`, which an MSFlexGrid has.

`Enabled`, `hWnd`, `Font`, `BackColor`, `MousePointer` and `Refresh` are the control's own where it has them. CommonDialog and ImageList have none of these.

| Statement | Answer |
|---|---|
| **`TypeOf X.Object Is ListView`,** the control's own class, and `Is Control` | **False.** `Is Object` is True |
| `IsObject(X.Object)`; `VarType(X.Object)` | True; that of the default member, or 9 where there's none |
| `Slider1.Object = 4`, `o = 4` and `Slider1.Object.Value = 4`, `With Slider1.Object`: `.Value = 3` | sets the Slider, and `Slider1_Change` runs |
| `sl(1).Object.Value = 2`, of an array | the second one's, and `sl_Change` with 1 |
| `Form1.Controls("Slider1").Object`; the same in a Collection and back | the same object: `Is` gives True |
| `CallByName(Slider1, "Object", VbGet)`; `CallByName(Slider1.Object, "Tag", VbGet)` | the object; 438 |
| `Set ListView1.SmallIcons = ImageList1.Object`, a Toolbar's and a TreeView's `ImageList` the same way | runs, as with `ImageList1` |
| `Set z = Slider1.Object`, `z As Slider` with another Slider in it | 13, and `z` keeps what it held |
| after `Unload Form1`, `o.Value` with `o` set before | still reads |
| `Text1.Object`, an intrinsic control's | doesn't compile. Late-bound, and a Form's: 438 |

(discriminating: `TypeName` says `ListView` and `TypeOf … Is ListView` says False for the same object, so the name alone doesn't tell the two apart.)
