## A TextBox's and a ComboBox's selection inside `Change` (2026-12-25, #8847, `/make`, native and p-code, SP6)

**The question.** Code selects some of a box's text and then changes it. What are `SelStart`, `SelLength` and `SelText` inside the `Change` that follows, and after the line?

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). The form is loaded and not shown. The box holds "hello". Native code and p-code agree. **Inside `Change` and after the line, the three gave the same in every row.**

| Selected before | The line | `SelStart`, `SelLength`, `SelText` |
|---|---|---|
| 0, 1 | `Text = "2"` | 0, 0, "" |
| 1, 3 | `Text = "HELLO"` | 0, 0, "" |
| 5, 0 | `Text = "longer text"` | 0, 0, "" |
| 1, 3 | `Text = ""` | 0, 0, "" |
| 0, 5 | `Text1 = "z"` | 0, 0, "" |
| 2, 2 | `SelText = "XY"` | 4, 0, "" |
| 2, 2 | `SelText = ""` | 2, 0, "" |
| **1, 3** | **`Text = "hello"`, the text it has** | **no `Change`; the selection stays: 1, 3, "ell"** |
| ComboBox: 0, 1 | `Text = "2"` | 0, 0, "" |
| ComboBox: 1, 3 | `SelText = "XY"` | 3, 0, "" |

- **A new `Text` puts the caret at 0. The same text is no change at all.** (discriminating: the last TextBox row; rules out an assignment always clearing the selection)
- **After `SelText` the caret stands behind what was put in.**

**HexIDE** differs in two rows (#8847).

**Not measured:** a box with the focus on a shown form; `HideSelection`; a multi-line box.
