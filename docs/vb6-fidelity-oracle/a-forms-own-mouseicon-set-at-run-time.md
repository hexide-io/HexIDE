## A form's own MouseIcon set at run time (2026-12-07, #6401, `/make`, native and p-code, SP6)

**The question.** A program sets its form's own MouseIcon in `Form_Load` with `Set MouseIcon = LoadPicture()`, and
HexIDE refuses the statement as not implemented (#6401). What does VB6 do when a program sets or reads a form's own
MouseIcon?

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code (`CompilationType=0`) and p-code
  (`CompilationType=-1`). Each EXE was run on the guest, and the two logged the same lines.
- **The project:** `Sub Main` loads Form1 without showing it and runs the rows below in it. Form1 and Form2 have no
  MouseIcon or MousePointer line.
- **Each row:** the statement runs under `On Error Resume Next`, and the row logs `Err.Number`. It then reads the
  MouseIcon back: its `TypeName`, `Type`, whether its `Handle` is 0, its `Width` in HiMetric, and whether it
  `Is Nothing`. It also reads the form's `MousePointer`.
- **The files:**
  - `ARW01UP.ICO`, VB6's sample from `Common\Graphics\Icons\Arrows`: 1078 bytes, the icon #4603 measured;
  - `BALLOON.BMP`, from `Common\Graphics\Bitmaps\Assorted`: 382 bytes;
  - `4WAY01.CUR`, from `Common\Graphics\Cursors`: 766 bytes;
  - Windows 10's own `C:\Windows\Cursors\arrow_m.cur`: 8774 bytes.

`p` is `LoadPicture(ARW01UP.ICO)`: Type 3, Width 847, a Handle that isn't 0. `q` is `LoadPicture(BALLOON.BMP)`:
Type 1, Width 635. The rows ran in this order on Form1, each from the state the row before it left, except where a
row names its own start.

| Row | Statement | Err | The MouseIcon after it | MousePointer after it |
|---|---|---|---|---|
| R1 | reading `MouseIcon` on the loaded form, untouched | 0 | TypeName Picture, Type 0, Handle 0, Width 0. `Is Nothing` is False | 0 |
| R2 | `Set MouseIcon = LoadPicture()` | 0 | Type 0, Handle 0 | 0 |
| R3 | `Set Me.MouseIcon = LoadPicture()` | 0 | Type 0, Handle 0 | 0 |
| R4 | `Set MouseIcon = p` | 0 | Type 3, Width 847. `MouseIcon Is p` is True, with p's Handle | 0 |
| R5 | `Set Me.MouseIcon = Nothing`, after R4 | 0 | Type 0, Handle 0. `Is Nothing` is False | 0 |
| R6 | `MouseIcon = Nothing`, without Set, starting from `Set MouseIcon = p` | 0 | Type 0, Handle 0 | 0 |
| R7 | `MouseIcon = LoadPicture(ARW01UP.ICO)`, without Set, starting from `Set MouseIcon = LoadPicture()` | 0 | Type 3, Width 847 | 0 |
| R8 | `Set MouseIcon = q`, the bitmap, starting from `Set MouseIcon = p` | 380, Invalid property value | unchanged: `MouseIcon Is p` is True | 0 |
| R9 | `Set MouseIcon = LoadPicture(4WAY01.CUR)` | 0 | Type 3, Width 847, Handle not 0 | 0 |
| R10 | `Set MouseIcon = LoadPicture(arrow_m.cur)` | 0 | Type 3, Width 847, Handle not 0 | 0 |
| R11 | `MousePointer = 99`, after R10 | 0 | as R10 left it | 99 |
| R12 | `Set MouseIcon = LoadPicture()`, at MousePointer 99 | 0 | Type 0, Handle 0 | 99 |
| R13 | `Set MouseIcon = Nothing`, at MousePointer 99 | 0 | Type 0, Handle 0 | 99 |
| R14 | `Set MouseIcon = c`, a `New Collection`, starting from `MousePointer = 0` and `Set MouseIcon = p` | 13, Type mismatch | unchanged: Type 3, Width 847 | 0 |
| R15 | `Set MouseIcon = Me`, after R14 | 13, Type mismatch | unchanged: Type 3, Width 847 | 0 |
| R16 | `Set o.MouseIcon = p`, where `o As Object` holds Me, starting from `Set MouseIcon = LoadPicture()` | 0 | Type 3. `MouseIcon Is p` is True | 0 |
| R17 | `Set f.MouseIcon = LoadPicture()`, where `f As Form1` holds Me | 0 | Type 0, Handle 0 | 0 |

Form2's `Form_Load` logs its MouseIcon, runs `Set MouseIcon = LoadPicture()`, which is #6401's statement, and logs
it again. These rows use new instances of it:

| Row | Statement | Result |
|---|---|---|
| R18 | `Set k = New Form2` | no `Form_Load` yet |
| R19 | `Set k.MouseIcon = p`, with k not yet loaded | `Form_Load` runs first. There the MouseIcon reads Type 0, and `Set MouseIcon = LoadPicture()` is Err 0, Type 0, MousePointer 0. Then the Set is Err 0, and `k.MouseIcon` reads Type 3, Width 847. `k.MouseIcon Is p` is True |
| R20 | reading `k.MouseIcon` on a second `New Form2`, not yet loaded | `Form_Load` runs first, logging as in R19. The read is Err 0: Type 0, Handle 0 |

**What the rows show:**
- **The MouseIcon read as a picture in each row, not as Nothing.** Untouched it is an empty picture: Type 0, Handle 0
  (R1). Setting it to Nothing, with Set or without, leaves the same empty picture (R5, R6, R13), as
  `LoadPicture()` does (R2, R3). (scope: the rows above)
- **Set keeps the object it was given.** `MouseIcon Is p` read True after a bare Set, a Set through an Object
  variable, and a Set on another form's instance (R4, R16, R19).
- **Without Set, the assignment did what Set does** in both rows that tried it (R6, R7), as #4603 measured for a
  form's Icon. (scope: the rows above)
- **A bitmap is refused with 380, and a Collection or a form with 13.** The MouseIcon keeps the picture it had
  (R8, R14, R15).
- **Setting MouseIcon left MousePointer as it was** (R4, R9, R12, R13). MousePointer 99 was accepted after R10's Set
  (R11), and an empty picture and Nothing were accepted at 99 (R12, R13). (scope: the rows above)
- **A set or a read of a form's MouseIcon loads a form not yet loaded** (R19, R20), as #4603 measured a Set of
  its Icon.
- **LoadPicture took both cursor files without an error** (R9, R10). What it returned wasn't read directly. The
  MouseIcon read back afterwards can't be told from the icon set before it, which is also Type 3 and 847 wide, so
  these rows don't show the cursor picture's Type or size. HexIDE's `LoadPicture` loads `arrow_m.cur`, whose image is
  1-bit, as an icon picture (#6478). It refuses `4WAY01.CUR`, whose image is 4-bit, as not implemented (#6525).
  - **Corrected 2026-12-08.** This bullet first said "LoadPicture loaded both cursor files as Type 3 pictures, 847
    wide". R9 and R10 can't support that, for the reason above. `LoadPicture`'s result was read directly for #6478,
    measured on 2026-12-08, on
    [LoadPicture of a cursor file, and the rest of a form's MouseIcon](loadpicture-of-a-cursor-file-and-the-rest-of-a-forms-mouseicon.md).

**Not measured:**
- what Windows draws over the form at MousePointer 99, with an icon, a cursor or an empty picture as the MouseIcon;
- a form saved with a MouseIcon, read before a program sets it;
- `Set MouseIcon` to a control, to an instance of a project's class, or to a picture loaded from a JPEG, GIF or
  metafile;
- a cursor picture's Height, its hotspot, and what `PaintPicture` draws from it;
- a control's MouseIcon.
