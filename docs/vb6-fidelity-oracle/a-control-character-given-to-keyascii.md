## A control character given to `KeyAscii` (2026-12-26, `/make`, native and p-code, SP6)

**The question.** `KeyAscii = 8` in a `KeyPress` turns the key into Backspace. What do the other control characters do, 1 to 31 and 127?

**The probe.** The `A` key, a real one, in a TextBox that holds `abcd`, with `KeyAscii` set to each number. Once with the caret behind `b` and once with `bc` selected, in a single-line box and a multiline one. The clipboard holds `CLIP`. The program logs the text, the caret, `Change` and the clipboard afterwards. Both builds gave the same.

**These do something.** `¶` is a carriage return with a line feed, `→` a tab, and `<30>` the character with that code:

| `KeyAscii` | The key's own | Caret behind `b`: single line | multiline | `bc` selected: single line | multiline |
|---|---|---|---|---|---|
| 3 | Ctrl+C | unchanged | unchanged | unchanged | unchanged |
| 8 | Backspace | `acd` | `acd` | `ad` | `ad` |
| 9 | Tab | unchanged | `ab→cd` | unchanged | `a→d` |
| 10 | Ctrl+Enter | unchanged | `ab¶cd` | unchanged | `a¶d` |
| 13 | Enter | unchanged | `ab¶cd` | unchanged | `a¶d` |
| 22 | Ctrl+V | `abCLIPcd` | `abCLIPcd` | `aCLIPd` | `aCLIPd` |
| 24 | Ctrl+X | unchanged | unchanged | `ad` | `ad` |
| 30 | none | `ab<30>cd` | `ab<30>cd` | `abc<30>d` | `abc<30>d` |
| 31 | none | `ab<31>cd` | `ab<31>cd` | `abc<31>d` | `abc<31>d` |
| 127 | Ctrl+Backspace | `ab<127>cd` | `ab<127>cd` | `a<127>d` | `a<127>d` |

**All the others do nothing:** 1, 2, 4, 5, 6, 7, 11, 12, 14, 15, 16, 17, 18, 19, 20, 21, 23, 25, 26, 27, 28, 29. The text, the selection and the clipboard stay, and no `Change` comes.

**So the box takes the character as if its own key had been pressed:**
- **3, 22 and 24 are copy, paste and cut.** 3 leaves the text alone, so only the clipboard shows it: with `bc` selected it holds `bc` afterwards. 24 without a selection does nothing.
- **8 is Backspace,** 13 and 10 are both a new line in a multiline box and nothing in a single-line one.
- **9 types a tab in a multiline box** and nothing in a single-line one. The focus doesn't move, since that's decided before `KeyPress`.
- **30, 31 and 127 are typed as characters,** in both kinds of box. **30 and 31 don't replace the selection:** they land behind it, `abc<30>d`, and `bc` stays. 127 replaces it, as a letter does.
- **26, undo, did nothing here,** where the text had just been set by code and there was nothing to undo. (scope: not tried after typing.)
- **27 and 1 do nothing.** 1 isn't "select all", though Ctrl+A sends it.

**`Change` comes twice in a multiline box** when something replaces a selection: 9, 10, 13, 22, 127 and the plain letter. Reasoned: once for the deletion and once for what comes in. In a single-line box it comes once.
