## Git's conflict marks in a form file (2026-12-25, #8613, `/make`, native and p-code, and IDE, SP6)

**The question.** A merge that failed leaves `<<<<<<< HEAD`, `=======` and `>>>>>>> feature` in a file, and sometimes seven bars, `||||||| 1234abc`. What does VB6 do with a form that has them in its designer part? If it loads, which side does it have, and what does a save write?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row: a form with a CommandButton `Cb` and a Label `Lb`,
with one mark, or one whole conflict, put in. Native and p-code logged the same lines. Then the same forms were opened in VB6's IDE, a fresh vb6.exe for each, a comment was added to
the code, and the form was saved.

### One mark alone, by `/make`

| The mark is | `<<<<<<<`, `>>>>>>>` or seven bars | `=======` |
|---|---|---|
| inside a control's block | "Errors during load". `Form1.log`: "Line 12: Syntax error: property <<<<<<< in Cb was missing an '='." No EXE | **skipped, with no message; the program is as without it** |
| inside `BeginProperty Font` | the same, "in Font" | the same |
| among the form's own lines | the same, "in Form1" | the same |
| between two controls | "Line 18: The file Form1.frm could not be loaded." No EXE | the same |

- **`=======` is an empty line to VB6.** So are a single `=` and `=======` after spaces. (discriminating: the last column; rules out a refusal of every line that isn't a property)
- **A whole conflict is refused,** with one error for each mark but `=======`: two for one around a `Caption`, three with the `|||||||` part.
- **A conflict around a whole added control** is a mark between two controls, so the form can't be loaded.

### Which side it has

| Two lines for one thing | VB6 has |
|---|---|
| a control's `Caption`, and the form's | **the last,** "theirs" |
| in a Font block, `Name`, `Size` or `Weight` | **the first,** "mine" |

It's the same with `=======` between the two lines and with nothing between them, so the mark isn't what decides. (scope: the four properties here) (discriminating: `Size` 14 then 18 gives 14.25, and 18 then 14 gives 18; rules out the larger, and the last) A size of 14 reads 14.25, a whole number of pixels.

### In the IDE

**The project opens with no message.** The error comes only when VB6 reads the designer part: when the designer is opened, or at a save.

| Then | What VB6 shows | The file |
|---|---|---|
| the designer opened, and Ctrl+S | "Errors during load. Refer to '...\Form1.log' for details", then the designer with "theirs". Ctrl+S opens *Save File As* | the damaged one is kept, unless its own name is chosen |
| only the code window opened; the code changed; Ctrl+S, or *Save Project* | the same box, with OK and Help | **`Form1.frm` is overwritten in place** |
| a mark between two controls | the box as the project opens, then "'...\Project1.vbp' could not be loaded--Continue Loading Project?" After Yes the form isn't in the project | *Save Project* writes the `.vbp` **without its `Form=` line.** `Form1.frm` isn't touched |
| `=======` alone, anywhere | nothing | saved in place, without the line |

- **A save writes "theirs", with no mark left,** and "mine" is nowhere in the file. In a Font block it's the other way round.
- **With only the code window open, nothing asks before "mine" is lost.** This limits [what VB6 does when you save a form that loaded with errors](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#what-vb6-does-when-you-save-a-form-that-loaded-with-errors): it said Ctrl+S opens *Save File As* and never overwrites a damaged form unasked. That was measured with the designer open, and holds there.
- **Somebody who deletes only the two outer marks gets no message at all:** the form loads with "theirs", and a save drops "mine" and the `=======`.

**Not measured:** a mark in the code part, which is ordinary code to the compiler; a mark in a `.bas`, a `.cls`, a `.ctl` or a `.vbp`; a mark before the form's `Begin` or after its `End`; No at *Continue Loading Project?*.
