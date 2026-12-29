## String, Val, Format and hexadecimal texts at the edges (2026-12-28, `/make`, p-code, SP6, en-GB)

**The question.** A fresh reading of HexIDE's text functions found five places where they do what .NET does. What does VB6 do?

**The probe.** `String$(1, c)` beside `Chr$(c)` for each `c` from 126 to 255, and `Val`, `CLng`, `Format$` with the texts below, each under `On Error Resume Next`.

| Asked | VB6 |
|---|---|
| `String$(1, c)`, `c` from 126 to 255 | the character that `Chr$(c)` gives: 149 is `•`, U+2022, and not the control character U+0095 |
| `String$(2, -1)`, `(2, 257)`, `(2, 405)` | the low byte: `ÿÿ`, two of `Chr$(1)`, `••` |
| `String$(2, 65535)` | 6 |
| `Val("12" & ChrW$(&HFF13))`, a full-width 3; an Arabic one, U+0663; an Indian one, U+0969 | 12 |
| `Val` of the full-width 3 alone; after `1.`, after `1E`, after `1E1`, after `&H1` | 0; 1; 1; 10; 1 |
| `CDbl("12" & ChrW$(&HFF13))`; `IsNumeric` of it | 13; False |
| `CLng("&H0x10")`, `CLng("&H 10")`, `CLng("&H+1")` | 13, each |
| `Val("&H0x10")`; `IsNumeric("&H0x10")` | 0; False |
| `Format$("µ", ">")`, `Format$("ß", ">")`, `Format$("ÿ", ">")` | `µ`, `ß`, `Ÿ`, as `UCase$` |

- **`Val` stops at a digit of another script,** as it does at any other sign. HexIDE gave 0 for the whole text, which is neither what's before it nor the number a person reads.
- **`Format`'s first day and first week are read whatever is formatted:** `Format$(5, "0", x)`, `Format$(5, "0", 1, x)` and `Format$("ab", "@", x)` give 13 for `"x"`, 94 for `Null`, 5 for 9 and
  for -1, and format as usual for `Empty` and `"2"`. They only matter to a date's `w` and `ww`, so the obvious guess is that a number's mask never looks at them.

In HexIDE: every row, in `TextFunctionEdgeTests`.
