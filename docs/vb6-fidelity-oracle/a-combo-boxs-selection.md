## A combo box's selection (2026-12-26, #9028, `/make`, native and p-code, SP6)

**The question.** What do `SelStart`, `SelLength` and `SelText` of a ComboBox do, at each Style, with and without the focus? HexIDE had none of them.

**The probes.** 53 lines, each on a fresh text, in one program for a Dropdown Combo and one for a Simple Combo. They ran in a session where nothing can
have the focus. Then 29 lines with the focus in the combo box, on the Win10 guest's own desktop. The combo box holds the items "abcdef" and "second", its
Text is "abcdef", and each line starts at `SelStart` 0. **Both Styles gave the same answers,** but for the font at the end, and p-code gave
native code's in every line.

### Without the focus

| Line | VB6 |
|---|---|
| `TypeName` of the three | `Long`, `Long`, `String` |
| `SelStart = 99`, `SelStart = 40000`, `SelLength = 99` | as far as the text goes, no error |
| `SelStart = 70000`, `SelLength = 70000` | **380**; 65535 is still taken |
| `SelStart = -1`, `SelLength = -1` | 380 |
| `SelStart = "x"`; `SelStart = Null`; `SelText = Null` | 13; 94; 94 |
| `SelStart = 1.5`, `SelStart = 2.5` | 2, 2 |
| SelStart 3, SelLength 1, then `SelStart = 1` | 1, 0: setting SelStart drops the selection |
| SelStart 1, SelLength 2, `SelText = "XYZ"` | `aXYZdef`, 4, 0: the caret stands behind what was put in |
| `SelText = 5` | puts in "5" |
| the same while `Locked` is True, or `Enabled` False | works |
| `SelText = ""` with nothing selected, or `SelText = "ab"` over "ab" | **`Change` once, though the text stays** |
| `ListIndex = 0`, then `SelText = "z"`, or a `SelText` that makes the text an item's | `ListIndex` is **-1** |
| `Text = "other"` | 0, 0 |
| `Text = "abcdef"`, the text it has, with SelStart 4 | **stays 4**, no `Change` |
| `ListIndex = 1` | 0, 0, and inside `Click` too |
| `AddItem`, `RemoveItem` of another item | leave it |
| `Clear` | 0, 0 |

**A Dropdown List** has no text to select in: each of the three is **380**, read or set. `SelStart = "x"` is 13 there too.

### With the focus

| Line | VB6 |
|---|---|
| the form is shown, the combo box is the first control | all of its text is selected, whatever `Form_Load` had set |
| another control is the first | what `Form_Load` set stays |
| `ListIndex = 1` | **all of the new text is selected**, inside `Click` already |
| `ListIndex = -1`; `Text = "other"` | 0, 0 |
| SelStart 2, SelLength 2, then the focus goes to another control, or `Enabled = False` and `True` | **0, 0** |
| the same, and the focus comes back, or `SetFocus` while it has it | all of the text |
| `Font.Size = 12` | a Dropdown Combo: all of the text; a Simple Combo: nothing changes |

**In HexIDE (#9028):** every row runs as measured but the last: a new font size leaves a Dropdown Combo's selection as it is.
