## The names an add-on control has, and every other is 438 (2026-12-29, `/make`, native and p-code, SP6)

**The question.** `x = o.Nonsense` with a Slider in `o` is 438. Is that so for every name that the control hasn't got, also one that another control has? And which names does the form add to those in the control's own type library?

**The probe.** Nineteen controls of the seven libraries, each on a form and held in an `Object` variable. Each was asked for every name that one of 45 controls has in its type library and it hasn't in its own, 544 names in all, less the five that are statements after a dot (`Line`, `Circle`, `PSet`, `Print`, `Scale`). That's 9,750 pairs, each once as `v = o.Name` and once as `o.Name 1, 2, 3, 4, 5, 6, 7, 8, 9`. A name that's there answers a call with nine arguments with 450, which tells it from one that isn't. And `Nonsense` on 17 of them, `As Object`, `As Control` and in a Variant, in five statements, 255 rows. Native and p-code gave the same in all of them.

**The answer: 438 for every name, but for those the form adds.** Read, set, called and indexed alike. What the form adds is the same for all, with these exceptions:

| Name | Which controls have it |
|---|---|
| `Name`, `Index`, `Tag`, `Parent`, `Object` | all nineteen |
| `Left`, `Top` | all. An ImageList and a CommonDialog have them only at design time: 393 |
| `Width`, `Height`, `Visible`, `Container`, `TabIndex`, `ToolTipText`, `WhatsThisHelpID`, `DragMode`, `DragIcon`, `Move`, `ZOrder`, `Drag`, `ShowWhatsThis` | all but ImageList and CommonDialog |
| `TabStop`, `CausesValidation`, `HelpContextID`, `SetFocus` | the same, less ProgressBar, StatusBar, Toolbar and FlatScrollBar. (A Toolbar's `HelpContextID` is its own.) |
| `Align` | ProgressBar, StatusBar, Toolbar |
| `Negotiate` | the same three, and 393 to read |
| `DataBindings` | SSTab, MSFlexGrid, RichTextBox, MaskEdBox, DTPicker, MonthView, Slider, Toolbar, TabStrip, ImageCombo |
| `DataField`, `DataMember`, `DataSource`, `DataChanged` | RichTextBox, MaskEdBox, DTPicker, MonthView, ImageCombo |

`Enabled`, `hWnd`, `Refresh` and the rest are each library's own, where a control has them. No name begins or ends otherwise: `Default`, `Cancel`, `LinkMode`, `DataFormat`, `Caption` and the like are 438 wherever the control's own library doesn't have them.

**Where the lists are.** `corpus/inbox-controls/typelib/`, one `*-members.jsonl` for each library. Those of MSCOMCT2, RICHTX32, TABCTL32, COMDLG32 and MSFLXGRD are new with this page, dumped by `scripts/dump-typelib-members.ps1` on the oracle VM. The same run gave MSCOMCTL's list back exactly as it was.

**A trap in the first run:** the names stood in square brackets, `v = o.[Name]`, and every one of them was 438, `Name` too. Late-bound, VB6 looks for a name with the brackets in it. On a class of ours, `q.[V]` runs with `q As K` and is 438 with `q As Object` or in a Variant, in all of nine statements; `CallByName(q, "[V]", VbGet)` is 438 always.
