## A RichTextBox's SelChange from code, and the format of a text that follows an empty one (2026-12-26, #1100, `/make`, native and p-code, SP6)

**The question.** The page on the control has [SelChange, then Change](in-box-controls-the-richtextbox.md#change-and-selchange-from-code) for `Text = "abc"`. Does SelChange come every time?

**The probe.** 18 statements, each in a form that's shown and in one that's only loaded, with the events and `SelStart`, `SelLength` logged. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6). The two builds gave the same. Shown and loaded gave the same.

| Statement | Before it | Events |
|---|---|---|
| `Text = "abc"` | the box empty, or `abc` in it, the caret at 0 | **Change alone** |
| `Text = "xyz"` | the caret at 2, or two characters selected | SelChange (0,0), then Change |
| `Text = Text & "x"` | the caret at 0 | Change alone |
| `Text = ""` | `abc`, the caret at 0 | Change alone |
| `Text = ""` | the box empty | **nothing** |
| `SelStart = 0` | the caret at 0 | nothing |
| `SelStart = 2`, `SelLength = 2`, `Find "b"` | the caret at 0 | SelChange |
| `SelText = "Q"`, `SelRTF =` | anywhere | SelChange, then Change |
| `SelBold = True` | two characters selected | Change |
| `SelBold = True` | nothing selected | **nothing** |
| `TextRTF =` | the caret at 0 | Change |

- **SelChange comes when the selection is another one afterwards.** (discriminating: `Text =` with the caret at 0 and with the caret at 2)
- `Text = "abc"` over the same text raises Change again.

**The format after `Text =`,** with bold, red and 14 points on all of the old text:

| | `SelBold`, `SelColor`, `SelFontSize` |
|---|---|
| right after `Text = ""` | True, 255, 14 |
| **after `Text = ""` and then `Text = "new"`** | **False, 0, 8.25** |
| `Text = "bb"` straight over the bold `aa` | bold: True |
| `Text = ""`, `SelBold = True`, `SelText = "typed"` | bold: True |

**Not measured:** the same by the keyboard; `Text =` over a text of two formats.
