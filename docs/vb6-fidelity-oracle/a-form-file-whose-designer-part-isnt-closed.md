# A form file whose designer part isn't closed (2026-12-25, #8558, `/make`, SP6)

A `.frm` that lacks an `End`, or was cut off, as another program or a broken copy can leave it. Each project was a `Sub Main` that loads
`Form1`, counts its controls and unloads it, plus the form: two CommandButtons, the five `Attribute` lines, and a `Form_Load` and one more
Sub. It was built both ways, and native and p-code gave the same answers.

| The form file | VB6 | `Form1.log` |
|---|---|---|
| whole | builds; two controls, `Form_Load` runs | none |
| the last button's `End` is missing | "Errors during load", and the project can't be loaded | `Line 27: The file … could not be loaded.` |
| the first button's `End` is missing | the same | the same, line 27 |
| the form's own `End` is missing | the same | the same, line 27 |
| cut off inside the last button | "Errors during load", "Input past end of file" | `Line 0: The file … could not be loaded.` |
| cut off just before the form's `End` | the same | the same, line 0 |
| **one `End` too many**, after the first button | the form loads, then a compile error in its file: "Expected: end of statement" | none |
| cut off in the code, after the first Sub | builds; two controls, `Form_Load` runs | none |

**Line 27 is `Attribute VB_Name` in all three files,** the first line that isn't the designer's. So VB6 finds the fault where the code begins,
not at the block that was left open.

HexIDE refuses the same five ([#8558](https://github.com/hexide-io/HexIDE/issues/8558)). It read on until a line of the code began with `End`,
and the form came up without its first procedures, or with no code at all.

**Not asked:** a `BeginProperty` left open, a UserControl or a PropertyPage. HexIDE applies the same rule to them.
