## A form whose `.frx` no longer fits its `.frm` (2026-12-26, the VB6 IDE and `/make`, SP6)

**The question.** A form's pictures, and a multiline TextBox's text, lie in the `.frx`, and the `.frm` names each by its offset: `Picture = "Form1.frx":1C6B`. What does VB6 do when the two files are from different saves?

**The probe.** A form with a TextBox whose text is at offset 0, `Picture2` with a blue picture at `0009`, and `Picture1` with a red one at `1C6B`. The `.frm` stays as it is, and the `.frx` is one that a later save would have written. The IDE runs at 96 DPI. The pair that fits is the control: it opens without a message, builds and runs.

| The `.frx` | What the form shows | `Form1.log` |
|---|---|---|
| with a bigger picture at `0009`, so the red one lies further on | the bigger picture; `Picture1` empty | `Line 31: Property Picture in Picture1 could not be set.` |
| **without the blue picture**, so the red one is at `0009` | **the red picture in `Picture2`;** `Picture1` empty | `Line 40: Property Picture in Picture1 had an invalid file reference.` |
| without the red picture | the blue one; `Picture1` empty | `Line 31: Property Picture in Picture1 could not be set.` |
| without either, 9 bytes left | the text; both boxes empty | `Line 21: Property Picture in Picture2 could not be set.` `Line 40: Property Picture in Picture1 had an invalid file reference.` |
| with a longer text at 0, so both pictures lie further on | the longer text; both boxes empty | Lines 21 and 31, `could not be set` for both |

**What it shows:**
- **VB6 opens the form in every case.** The project opens without a word. When the form's designer is first shown, a box says "Errors during load. Refer to '…\Form1.log' for details", with OK and Help.
- **VB6 takes whatever record lies at the offset.** It doesn't notice a wrong one, and the log only names what's missing. So a picture in the wrong box comes with a message about another control.
- **`/make` builds none of them:** "Errors during load", then "'…\Form1.frm' could not be loaded." Native and p-code alike.

**The two messages** go by where the offset points:

| The offset | Message | The line it names |
|---|---|---|
| inside the file, but at no record's start, or exactly at its end | could not be set | the control's `Begin` |
| past the file's end | had an invalid file reference | the control's `End` |
| there's no `.frx` | had an invalid file reference | the property's own line |

(discriminating: 1C6B is 7,275. A file of 7,275 bytes gives the first message, and one of 3,675 the second.)

**Saving afterwards.** After such a load VB6 treats the form as a new one. Ctrl+S asks with "Save File As", proposing `Form1` in the dialog's current folder, not in the project's. Whoever picks the old file is asked "Form1.frm already exists. Do you want to replace it?", with No as the default. After Yes both files hold what was showing: the lines of the missing pictures are gone from the `.frm`, and their bytes from the `.frx`. With the longer text, 10,948 bytes became 16.
