## A form saved with `ClientHeight = 0`, opened and saved again in the IDE (2026-12-26, #8533, SP6)

**The question.** A form whose saved `ClientHeight` is 0 runs at VB6's default size. What does VB6's IDE write when such a project is saved, with nothing changed and after a change to something else?

**The probe.** VB6.EXE 6.00.9782 on the Win10 guest on 2026-12-26 (hexide-vb6). A form with one CommandButton, saved with `ClientLeft` 60, `ClientTop` 345, `ClientWidth` 3600 and the height below. *Save Project* from the menu, then the file compared with the one before.

| Saved `ClientHeight` | Nothing changed, the designer opened or not | A new `Caption`, or a line typed in the code |
|---|---|---|
| **0, 1** | **the file isn't written** | `ClientHeight = 3015`, `ClientWidth = 4560`, `ClientLeft = 120`, `ClientTop = 465`, `ScaleHeight = 3015`, `ScaleWidth = 4560` |
| 15, one pixel | the file isn't written | 15 stays, and so do the others |
| 2400 | the file isn't written | |

- **VB6 keeps the 0 only as long as it has no reason to write the file.** Then its own default size and place go in, the width and the position too, though those were fine.

**Not measured:** a `ClientWidth` of 0; a form dragged to another size first.
