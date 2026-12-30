## Control arrays (2026-08-10)

Verified against `vb6.exe` with a real form-based probe (`/make` an EXE, run it, `Form_Load` writes results to a
log under `On Error Resume Next`). Form has a 2-element `CommandButton` array `Command1(0)`, `Command1(1)`.

| Probe | Result | Rule |
|---|---|---|
| `Command1.Count` | `2` | the array-name is a members-bearing object; `.Count` = element count |
| `Command1.LBound` | `0` | lowest index present |
| `Command1.UBound` | `1` | highest index present (`Count = UBound − LBound + 1`) |
| `Command1(0).Index` | `0` | each element knows its own `Index` (read-only at runtime) |
| `Command1(1).Caption` | `"B"` | indexed element property read |
| `Command1(9).Caption` (read) | **Err 340** | **Control array element doesn't exist** — a missing element |
| `Command1(9).Caption = "x"` (write) | **Err 340** | same on the write side |
| `TypeName(Command1(0))` | `"CommandButton"` | an element's type is the control type, not "Object" |

(2026-10-22, #1386: 340's message names the index, "Control array element '9' doesn't exist", read, written or unloaded.
See "A member indexed through its object".)

Compile facts (from `/make` succeeding): `.Count`/`.LBound`/`.UBound`/`(i).Index` all **compile** — the array
name is a first-class object with those members. Not probed (textbook VB6, will pin via the interpreter's own live
test): the shared event handler is `Private Sub Command1_Click(Index As Integer)` and the fired element's `Index`
is passed as that leading argument. Harness + files were under a scratch dir (never committed).

**Runtime `Load` / `Unload`** (second form probe, same method) — the array starts with design-time elements 0, 1:

| Probe | Result | Rule |
|---|---|---|
| `Load Command1(5)` (new index) | `Err 0`, `Count`→3 | creates a new element |
| loaded `Command1(5).Caption` | `"A"` | clones the **lowest-index** element's properties (index 0 = "A") |
| loaded `Command1(5).Visible` | **`False`** | a loaded element starts **hidden** — you must set `.Visible = True` to show it |
| loaded `Command1(5).Left` | `240` | inherits position from the template (overlaps index 0 until moved) |
| loaded `Command1(5).Index` | `5` | its own index |
| `Load Command1(0)` (existing) | **`Err 360`** | Object already loaded |
| `Unload Command1(5)` (loaded) | `Err 0`, `Count`→2 | removes the loaded element |
| `Unload Command1(0)` (design-time) | **`Err 362`** | Can't unload controls created at design time |
| `Unload Command1(9)` (missing) | **`Err 340`** | Control array element doesn't exist |

So `Load` = clone the lowest-index element's props but force `Visible=False`; the three failure modes are distinct
codes (360 already-loaded, 362 can't-unload-design-time, 340 missing).

**Later measurement, 2026-10-12:** the rows above used an element nobody had changed, so they cannot tell the
`.frm` values from the element's current ones. With element 0's `Caption` and `BackColor` changed at run time,
the loaded element took the *changed* values: `Load` clones the lowest-index element's **runtime** state. See
"A form-based game's runtime surface".

### What a `.frm` may hold for Index, and Load's bounds (2026-11-16, #2701)

**Asked because** HexIDE's tools can't make a control array (#2701), and the rules a design-time `Index` must keep
had to come from VB6 before a tool enforces them. Each case was a `.frm` written by hand and built with `VB6.EXE /make`,
native and p-code, on SP6 (6.00.9782, MSVBVM60 6.00.9848); `Sub Main` ran `Load Form1` and logged each read under
`On Error Resume Next`. **Native and p-code agreed in every case.** What the IDE's Properties window says when Index is
typed wasn't measured: that needs the IDE driven, not `/make`.

| The `.frm` held | `/make` | At run time |
|---|---|---|
| one `Command1` with `Index = 0` | built | `Command1.Count` 1, `LBound..UBound` 0..0, `Command1(0).Index` 0 |
| one `Command1` with `Index = 3` | built | `Count` 1, `LBound..UBound` **3..3**; `Command1(0)` is Err 340 |
| one `Command1` with `Index = 32767` | built | `Command1(32767).Index` 32767 |
| one `Command1` with `Index = -1`, or `32768` | **failed**: `Line 15: Property Index in Command1 had an invalid value.`, form not loaded | |
| two `Command1`, both `Index = 0` | **failed**: `Line 21: Property Index in Command1 could not be set.`, form not loaded | |
| `Command1` with `Index = 0`, then a `Command1` with no Index | **built**, with `Line 21: Did not find an index property and control Command1 already exists.` in `Form1.log` | see below |
| two `Command1`, neither with an Index | **didn't finish**: `Form1.log` held the same "Did not find an index property" line, and VB6.EXE was still running at 120 s and was killed | |

**Load's bounds,** on the one-element array from `Index = 0`:

| Probe | Result |
|---|---|
| `Load Command1(5)` | no error; `Count` 2, `UBound` 5 |
| `Load Command1(-1)` | **Err 341** |
| `Load Command1(32767)` | no error |
| `Load Command1(32768)` | **Err 6** |

So a design-time Index runs 0 to 32767. One element alone is an array, at any index. A duplicate index stops the
form loading.

**Resisted explanation:** the indexed-then-unindexed form loads both buttons. `Controls.Count` is 2 and both are
named `Command1`, but `Command1.Count` is 1. The second button, at its own `Top`, raises **Err 343** for `Index`, and
only `Controls(1)` reaches it. VB6 kept the control and logged it as an error, but put it outside the array. Why the
same mistake without the first `Index` leaves `/make` hanging, presumably on a prompt nobody can see in session 0, is
not known.

**Re-run on the console (2026-11-18, #4768).** Session 0 reads every control's Visible as False, so the loaded
element's False above needed a displayed form to mean anything. On the guest's console, the IDE, p-code and native
agreeing, the design-time `Command1(0)` read Visible True on the shown form, and `Load Command1(5)` read False with its
window's `WS_VISIBLE` off, until `Visible = True`. **So a loaded element does start hidden.**

The two unindexed buttons hang `/make` on the console too, so it is **not a prompt that session 0 hides**. VB6.EXE was
still running 15 s into `/make`, with no window title, and a screenshot of the console showed the desktop and nothing
else, though that capture was stale (below). Its `/out` file said "Errors during load. Refer to 'Form1.log' for
details", and `Form1.log` held the one
"Did not find an index property and control Command1 already exists" line. What it waits on is still not known.

The console's capture can be stale: its taskbar clock read 21:13 in a capture taken near 23:00. So a second run
(2026-11-18) listed VB6.EXE's own top-level windows instead, 15 s and 30 s into `/make`: three, all hidden. **Nothing
was on screen to answer.**

### Event procedures for an array element, in VB6's IDE (2026-11-16, #4205)

**Asked because** HexIDE can now make a control an array element (#2701). Its code window still writes handlers
without `Index`, and leaves a control's existing handlers alone when it joins or leaves an array. Before HexIDE copies
either half, what does VB6's IDE do?

**How.** VB6 SP6's IDE (VB6.EXE 6.00.9782) on the `Win10` guest's desktop, driven by mouse and keys and read by
screenshot. Each probe was a form holding one CommandButton `Command1`, in a project of its own. Each code change was
saved with Ctrl+S and read back from the `.frm`.

| Probe | What VB6's IDE did |
|---|---|
| `Command1` with `Index = 0` and no handlers; double-click it in the designer | Wrote `Private Sub Command1_Click(Index As Integer)`, an empty line, `End Sub` |
| The same, then MouseDown from the code window's procedure list | Wrote `Private Sub Command1_MouseDown(Index As Integer, Button As Integer, Shift As Integer, X As Single, Y As Single)` and `End Sub`: **`Index As Integer` first, before the event's own arguments** |
| `Command1` with no Index and a handler `Private Sub Command1_Click()`; type `0` into Index in the Properties window | **No message.** The Properties window then named it `Command1(0)`. The saved `.frm` held `Index = 0` and **the handler unchanged**, still `Command1_Click()` |
| Then F5 | **"Compile error: Procedure declaration does not match description of event or procedure having the same name"**, with OK and Help, and the handler's declaration line highlighted in the code window. Nothing ran |
| `Command1` with `Index = 0` and a handler `Private Sub Command1_Click(Index As Integer)`; clear Index in the Properties window | **No message.** The Properties window then named it `Command1`. The saved `.frm` held no Index line and **the handler unchanged**, still `(Index As Integer)` |
| Then F5 | **The same compile error,** with the declaration highlighted |
| `Command1` with `Index = 0` and `Private Sub Command1_Click(i As Integer)`, the parameter renamed; F5, then Space on the button | **Ran.** The handler wrote `i=0` |
| The same with `(Index As Long)`; F5 | **The compile error** |
| The same with `(ByVal Index As Integer)`; F5 | **The compile error** |
| The same with `(Index)`, no type and no DefType; F5 | **The compile error** |
| The same with `(Index)` and `DefInt I` in the module; F5, then Space | **Ran.** `TypeName(Index)` was Integer, the value 0 |
| The same with `(Index%)`; F5, then Space | **Ran.** Integer, 0 |

**What this settles:**
- **A new handler for an array element takes `Index As Integer` as its first parameter,** ahead of whatever the event
  itself passes.
- **Setting or clearing Index never rewrites a handler, and doesn't warn.** The mismatch surfaces at F5, as a compile
  error naming no procedure in its text, though the code window highlights the declaration.
- **What VB6 compares is the parameters' types and passing, not their names.** A renamed `Index` runs and receives
  the index. `As Long` for `As Integer` is the compile error, and so is `ByVal` on a parameter the event passes by
  reference. Only the extra parameter `Index` was varied; the event's own arguments, such as MouseDown's, weren't.
- **The type compared is the effective one,** as DefType decides it ([DefType](deftype--default-typing-by-first-letter.md)):
  an untyped `Index` is Variant and refused, but the same declaration under `DefInt I` is Integer and runs, as `Index%`
  does. The obvious reading, that a declaration must say `As Integer`, would have refused two programs VB6 runs.
- **Not measured:**
  - the same error from `/make`;
  - an element whose Index is set to something other than 0;
  - a control array made by naming or pasting a second control (that's #1397);
  - a handler whose other parameters are wrong, such as a MouseDown with a mistyped `Button`.

### When F5 checks an event procedure's declaration: an empty one isn't, and a menu's Click is (2026-12-03, #6284, IDE, SP6)

**Asked because** HexIDE's menus are to declare their Click event (#6284). HexIDE checks each control's event
procedures against the event on entry to the form, and refuses one that doesn't match with VB6's compile error (from
#4205 above). Would a menu's Click be checked too? And the first probes, with empty procedures, all ran: is the check
the one #4205 measured?

**How.** VB6 SP6's IDE (VB6.EXE 6.00.9782) in a clone of the oracle guest's console session, driven through the agent.
Each case was a Standard EXE loaded from disk in a fresh vb6.exe, its `Form1` holding one control or menu and one
procedure. F5 started it, or Ctrl+F5 where the table says. The IDE's windows were then read, and the running form's
caption read after a key where the table says.

| `Form1` holds | The procedure | Its body | What happened |
|---|---|---|---|
| `Text1` | `Text1_Change(X As Integer)` | empty | **Ran.** Typing `x` into `Text1` changed its text, and no error came |
| `Text1` | the same | empty, Ctrl+F5 | **Ran** |
| `Text1` | the same | `Me.Caption = "ran Change " & X` | **"Compile error: Procedure declaration does not match description of event or procedure having the same name"** at F5. Nothing ran |
| `Text1` | `Text1_Change()` | `Me.Caption = "ran Change"` | Ran. Typing `x` set the caption to `ran Change` |
| `Command1`, `Index = 0` | `Command1_Click()` | empty | **Ran,** with F5 and with Ctrl+F5 |
| `Command1`, `Index = 0` | the same | `Me.Caption = "ran Click"` | **The compile error** at F5 |
| a menu, `mnuFile` | `mnuFile_Click()` | empty | Ran |
| a menu, `mnuFile` | `mnuFile_Click(X As Integer)` | empty | **Ran** |
| a menu, `mnuFile` | the same | `Me.Caption = "ran Click"` | **The compile error** at F5 |
| a menu array element, `mnuItem` with `Index = 0` | `mnuItem_Click()` | empty | **Ran** |
| the same | the same | `Me.Caption = "ran Click"` | **The compile error** at F5 |
| the same | `mnuItem_Click(Index As Integer)` | empty | Ran |
| the same | the same | `Me.Caption = "ran Click " & Index` | Ran |

**What this settles:**
- **A menu's Click is checked as a control's events are.** An extra parameter, or a missing `Index` on an element of a
  menu array, is the compile error at F5, and `Index As Integer` first runs.
- **An empty procedure isn't checked.** Every mismatch above ran when the procedure held nothing, a control's as well as
  a menu's, and the same mismatch with one statement in it was refused. So #4205's rows, which were refused, say
  nothing about an empty procedure.
- **Not measured:**
  - a procedure holding only a comment or a blank line;
  - whether an empty mismatched procedure is called when its event fires; `Text1`'s raised no error, but nothing in it
    could show it ran;
  - clicking a menu at run time. Alt+F, then Enter, were sent with the form running, and neither a menu nor a dialog
    appeared, so that case says nothing.

**In HexIDE.** A menu declares its Click in #6284, and the check then covers it. An empty procedure passes the check
and isn't run for its event, since #6318.

### What counts as an empty procedure for F5's declaration check (2026-12-04, #6318, IDE, SP6)

**Asked because** the section above found an empty mismatched procedure unchecked, and one holding a statement
refused. Where is the line between them?

**How.** As above: a Standard EXE loaded from disk in a fresh vb6.exe, started with F5. `Form1` held `Text1` and
`Private Sub Text1_Change(X As Integer)`, which has one parameter more than Change passes, with the body below.

| Its body | What happened |
|---|---|
| one empty line | **Ran** |
| `    ' only a comment` | **"Compile error: Procedure declaration does not match description of event or procedure having the same name".** Nothing ran |
| `    Rem only a remark` | **The compile error** |

**What this settles:**
- **An empty line keeps a procedure empty:** it ran, as one with no lines did above.
- **A comment or a `Rem` is content:** each was checked and refused, as a statement was.

**Not measured:** a label or a lone `:` in the body; a line continuation inside the declaration; a procedure whose
parameter count is right and whose types aren't.

**In HexIDE.** Followed since #6318.

### For Each over a control array (2026-11-18, #4716)

**The question.** One earlier row, in [a form-based game's runtime surface](a-form-based-games-runtime-surface.md),
found that `For Each c In lblCell` visits elements 0, 1 and 5. What order does the walk take when the file, the
indices and the loads disagree? What may the loop variable be, what does it hold afterwards, and what happens when
the program loads or unloads elements during the walk?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, which logged every row identically.
- **The form:** a Label array `L`, whose blocks are written in the file as `L(5)`, `L(0)`, `L(2)`; a TextBox array
  `T(0)`, `T(1)`; and a menu array `mnuA(0)`, `mnuA(1)`.
- **The run:** a Sub Main program loads Form1 and runs each loop from a module, through `Form1.L`.
- **The String-typed loop variable** was built as a project of its own.

| Row | VB6 |
|---|---|
| `For Each c In L` (Variant `c`), printing `Index` and `TypeName` | `0:Label 2:Label 5:Label` |
| `c` after the loop runs out | `Empty` |
| `Load L(9)`, then `Load L(3)`, then walk | `0 2 3 5 9` |
| `Load L(9)`, `Load L(3)`, `Unload L(9)`, `Load L(9)`, then walk | `0 2 3 5 9` |
| `ct As Control`, `o As Object`, or `lb As Label` | `0 2 5`, and the variable is `Nothing` afterwards |
| `tb As TextBox`, over the Labels | **13** at the first element |
| `sv As String` | compile error "For Each control variable must be Variant or Object" |
| `Exit For` at index 2 | `0 2`; `c.Index` is 2 afterwards |
| `Load L(9)`; at index 2, `Unload L(9)` | `0 2 5`, then **340** "Control array element '9' doesn't exist" |
| `L(7)` and `L(9)` loaded; at index 2, `Unload L(7)`, under `On Error Resume Next` | `0 2 5 9`. The body for 9 starts with `Err.Number` 340; `c` is `Empty` after |
| at index 2, `Load L(4)` | `0 2 5` |
| `Load L(3)`; at index 3, `Unload L(3)` | `0 2 3 5` |
| `Load L(7)`; at index 2, `Unload L(7)`, `Load L(7)`, and its Caption set to `new` | `0=L0 2=L2 5=L5 7=new` |
| `Set c = Nothing` inside the body | `0 2 5` |
| a `For Each` over `L` nested in another | 9 passes |
| the TextBox array; the menu array | `0=t0 1=t1`; `0=A0 1=A1` |
| `Set a = L` (`a As Object`), then `For Each c In a`; the same through a Variant | `0 2 5`; `TypeName(a)` is `Object` |

**Readings:**
- **The walk takes the indices, sorted, when the loop starts:** not the order the file lists the blocks in, nor the
  order the program loaded them in. An element loaded during the walk isn't visited.
- **It looks each element up when the walk reaches it.** One unloaded since the start raises 340 there. One
  unloaded and loaded again is visited as the new control. Under Resume Next the 340 is recorded and the walk goes on
  to the next index: the 340 belongs to the step, not to the body.
- **The loop variable** is a Variant or an object reference, as for a Collection. A loop that runs out leaves a
  Variant `Empty` and an object variable `Nothing`, and `Exit For` leaves it holding the element it reached.
  Reassigning it inside the body doesn't disturb the walk.

**Not measured:** a CommonDialog array of more than one element (#4148).

### Which run-time values `Load` copies (2026-11-21, #807, SP6)

**The question.** "Later measurement, 2026-10-12" above found a loaded element taking the template's changed `Caption` and `BackColor`. #807 asked whether that holds for the rest of the element's properties, or only for those two.

**The probe.** A form with a Label array `Arr`, whose `Arr(0)` was saved with `BackColor = &H00C0C0C0&`, `Caption = "t0"`, `Tag = "g0"`, `Left = 120` and `Width = 900`. Beside it was a TextBox array `Tx`, with `Tx(0)` saved with `Text = "x0"`. The form was loaded and not shown, and each change was made at run time before the `Load`. Built with `/make` on vb6.exe SP6 as native code and as p-code, the two logged the same lines.

| Changed on element 0 before `Load` | Element 1 after `Load Arr(1)` |
|---|---|
| `BackColor = vbRed` | `&HFF`, red |
| `Caption = "changed"` | `changed` |
| `Left = 999`, `Top = 4800` | 999, 4800 |
| `Width = 1111` | 1111 |
| `Tag = "g1"` | `g1` |
| `ForeColor = vbBlue` | `&HFF0000`, blue |
| `Enabled = False` | False |
| `FontBold = True`, `FontSize = 14` | True, 13.5 |
| `Alignment = 2` | 2 |
| nothing (TabIndex) | 17 |

| Changed on `Tx(0)` before `Load Tx(1)` | `Tx(1)` |
|---|---|
| `Text = "typed"` | `typed` |
| `MaxLength = 7` | 7 |
| `Locked = True` | True |

**What it shows.** **Every changed property measured was copied from the template's run-time state**, not from the `.frm`: colours, text, position, size, `Tag`, `Enabled`, font and alignment on a Label, and `Text`, `MaxLength` and `Locked` on a TextBox. A later `Load Arr(2)` still copied `Caption = "changed"`.

**Not evidence here:**
- **`Visible`.** Every loaded element read False, including after the template itself was hidden. The form wasn't shown, and #4768's console re-run above is the measurement for `Visible`.
- **`FontSize`.** 13.5 is the nearest size the font has to 14. That's reasoned, not checked: the template's own size wasn't read back.
- **`TabIndex`.** `Arr(0)`'s own `TabIndex` wasn't read, so 17 isn't explained. **Explained on 2026-12-23:** a loaded element goes to
  the end of the tab order. With `Tx(0)` at 0 and a button at 1, `Load Tx(1)` read 2, and `Load Tx(5)` after it 3. The others
  kept theirs (`/make`, native and p-code).

**Not measured:** a control whose run-time change has no `.frm` property, such as a TextBox's `SelStart`. A loaded element of an array whose lowest index isn't 0.

### `.Item` on a control array (2026-12-12, #6815, `/make`, native and p-code, SP6)

**The question.** A control array has `Count`, `LBound` and `UBound` as members, as the first table on this page
found. Does it have `Item` too? A real program writes `Combo1.Item(i).AddItem`, and HexIDE stops it with the compile
error "Method or data member not found".

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, run on the guest's console. Both builds logged every row
  identically.
- **The form:** two ComboBoxes named `Combo1`, Index 0 and Index 1. The form is the startup object, and its
  `Form_Load` ran each row under `On Error Resume Next`, in the order below.

| Row | VB6 |
|---|---|
| `For i = 0 To 1: Combo1.Item(i).AddItem "row " & i: Next` | builds and runs, no error |
| `Combo1.Item(1).ListCount` | 1 |
| `Combo1.Item(0).Index` | 0 |
| `Combo1.Item(1) Is Combo1(1)` | True |
| `Combo1.Count`, `Combo1.LBound`, `Combo1.UBound` | 2, 0, 1 |
| `Combo1.Item(5).ListCount`, with no element 5 | **340** |
| `Combo1.Item("1").ListCount` | 1 |
| `Combo1.Item(0.6).Index` | 1 |
| `TypeName(Combo1.Item(0))` | "ComboBox" |
| `TypeName(Combo1)` | **"Object"** |
| `For Each c In Combo1`, counting | 2 |
| `Combo1.Item(0).Text = "x"`, then `Combo1(0).Text` | "x" |

So in these rows `Combo1.Item(i)` names the element `Combo1(i)` names: the same object, with a String index taken as a
number, a fractional index rounded, and 340 for an index with no element (scope: the rows above).

**Not measured:** `Item` on a control that isn't in an array; `Item` with no argument or with two; `Item(1.5)` and
`Item(2.5)`, which would show whether it rounds to even as `Screen.Fonts` does.

### `Load` and `Unload` of an element named through a form or a variable (2026-12-22, #7852, `/make`, native and p-code, SP6)

**The question.** Two forms each have a control array of one name. Which form does `Load Form2.Cmd(1)` add to, when the
code runs in Form1, or in a standard module that has no array at all?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines.
- **The forms:** Form1 and Form2 each hold `Cmd(0)`, a CommandButton saved with `Index = 0`, and `Only`, a TextBox that
  isn't in an array.
- **The rows:** each ran under `On Error Resume Next` with both forms freshly loaded and never shown. It then read
  `Err.Number`, `Form1.Cmd.Count` and `Form2.Cmd.Count`. A count starts at 1.

| Statement | `Err` | Form1's count | Form2's count | In a standard module |
|---|---|---|---|---|
| `Load Cmd(1)` | 0 | 2 | 1 | not run |
| `Load Me.Cmd(1)` | 0 | 2 | 1 | not run |
| `Load Form2.Cmd(1)` | 0 | 1 | 2 | the same |
| `With Form2`, `Load .Cmd(1)` | 0 | 1 | 2 | the same |
| `Dim Cmd As Long`, then `Load Form2.Cmd(1)` | 0 | 1 | 2 | the same |
| `Load Cmd(1)`, `Load Form2.Cmd(1)`, `Unload Form2.Cmd(1)` | 0 | 2 | 1 | not run |
| `Load Cmd(1)`, `Unload Form2.Cmd(1)` | **340** | 2 | 1 | not run |
| `Load Form2.Cmd(1)`, twice | **360** | 1 | 2 | the same |
| `Unload Form2.Cmd(0)` | **362** | 1 | 1 | the same |
| `f As Form2`, `Load f.Cmd(1)` | 0 | 1 | 2 | the same |
| `o As Object`, `Load o.Cmd(1)` | 0 | 1 | 2 | the same |
| `o As Object`, `Unload o.Cmd(1)`, with no element 1 | **340** | 1 | 1 | the same |
| `f As Form`, `Load f.Cmd(1)` | 0 | 1 | 2 | the same |
| `Load Forms(1).Cmd(1)` | 0 | 1 | 2 | the same |
| `o As Object`, `Load o.Only(1)` | **344** | 1 | 1 | the same |
| `o As Object`, `Load o.Missing(1)` | **438** | 1 | 1 | the same |
| `Unload Form2`, then `Load Form2.Cmd(1)` | 0 | 1 | 2 | the same |

`Forms.Count` was 2 after every row. The messages were "Control array element '1' doesn't exist" for 340, "Must specify
index for object array" for 344, "Object already loaded" for 360, "Can't unload controls created at design time" for 362,
and "Object doesn't support this property or method" for 438.

**So `Load` and `Unload` use the array of the object that's named** (discriminating: `Load Cmd(1)`, `Unload Form2.Cmd(1)`;
rules out the running form's own array being looked in first). The bare name is the running form's, and `Me.` the same.
- **What names the form doesn't matter:** the form's own name, `With`, a variable of its class, `Form` or `Object`, and
  `Forms(1)` all reached Form2.
- **A local variable named `Cmd` doesn't get in the way** of `Form2.Cmd(1)`.
- **Naming an unloaded form loads it.** `Forms.Count` was back to 2, and the element was there.
- **344 is one row, through `Object` only.** What `Load Form2.Only(1)` does with the form's own type wasn't run.

**Not measured:** two instances of one form class; an array inside a UserControl or an MDI child; a menu array.

### `Load` of an element as a form's first use of a control (2026-12-30, #9276, `/make`, native and p-code, SP6)

**The question.** The first use of a control loads its form. When the first use is `Load Lb(F())` in the form's own Sub, is `F` called before the form's Load event or after it?

**The probe:** Form2 has a Label `Lb` with `Index` 0, and 14 Subs. Each was called on a new, unloaded Form2, and the form wrote down `Initialize`, `Load`, each call of its functions and what it had at the end. Native code and p-code wrote the same lines.

| The Sub's first statement | In order | Elements afterwards |
|---|---|---|
| `Load Lb(1)` | Load event | 0, 1 |
| `For i = 1 To 3: Load Lb(i): …` | Load event, once | 0 to 3 |
| `Load Lb(F())`, `Load Me.Lb(F())` | **`F`, then the Load event** | 0, 1 |
| `Load Lb(FU())`, where `FU` reads `Lb.Count` | `FU` begins, the Load event, `FU` goes on | 0, 1 |
| `Load Lb(FB())`, where `FB` raises 1000 | `FB`, error 1000, and no Load event before it | 0 |
| `Load Lb("x")` | **error 13, and no Load event before it** | 0 |
| `Load Lb(0)` | Load event, then error 360 | 0 |
| `Unload Lb(F())`, with no element 1 | `F`, Load event, error 340 | 0 |
| `Lb(F() - 1).Caption = 5` | **`F`, then the Load event** | 0 |
| `Lb(0).Caption = F()` | `F`, then the Load event | 0 |
| `n = Lb.Count`, then `Load Lb(F())` | the Load event at the count, then `F` | 0, 1 |
| `Load Me`, then `Load Lb(F())` | the Load event, then `F` | 0, 1 |

So the index is worked out and made a number first, and the array is looked at afterwards. That look loads the form. (discriminating: `"x"` as the index, whose error 13 comes with the form still unloaded; rules out that VB6 loads the form at the statement's beginning)
In the two rows with an error before the Load event, the event came later, when the probe counted the elements.

**HexIDE** on main at `b85f8368a` ends the program at `Load Lb(1)` as the first use (#9276).

### A loaded element's TabIndex, and the order For Each gives (2026-12-22, #7954 and #8004, `/make`, native and p-code, SP6)

**The question.** `Arr(1)` read TabIndex 17 above, unexplained. What does a loaded element take, and what does `Unload` do to the rest?
(hexide-docs, sitting 9. The form's file holds, in this order and with these TabIndexes: buttons and boxes `A` 0, `T(0)` 1, `B` 2,
Label `L(0)` 3, Frame `F` 4 holding `O(0)` 5, Image `I(0)`, ListBox `K(0)` 6, button `C` 7. Loaded and shown agreed.)

Each line is every control in the order `For Each c In Form1.Controls` gave, with its TabIndex:

| After | The controls |
|---|---|
| loading | A 0, T(0) 1, B 2, F 4, O(0) 5, K(0) 6, C 7, **L(0) 3, I(0)** |
| `Load T(1)`, `Load T(2)` | … T(1) **8**, T(2) **9** |
| `Load L(1)`, `Load O(1)`, `Load I(1)`, `Load K(5)` | … T(1) 8, T(2) 9, L(1) 10, O(1) 11, I(1), K(5) 12 |
| `Unload T(1)` | … T(2) **8**, L(1) 9, O(1) 10, I(1), K(5) 11 |
| `Load T(1)`, `T(1).TabIndex = 1` | A 0, T(0) 2, B 3, F 5, O(0) 6, K(0) 7, C 8, L(0) 4, I(0), T(2) 9, L(1) 10, O(1) 11, I(1), K(5) 12, **T(1) 1** |
| `Unload O(1)`, `Load O(3)` | … K(5) 11, T(1) 1, O(3) 12 |

- **A loaded element goes last in the tab order,** one past the highest, whatever its template has. An Image takes no number.
- **`Unload` closes the gap.**
- **`For Each` gives the controls with a window first, in file order, and then the ones without, `L(0)` and `I(0)`.** Ones loaded at run time
  follow in the order they were loaded, windowed or not. The obvious guess, file order throughout, is wrong.

**Not measured:** `Controls(i)` by number, and where a Shape, a Line, a Timer or a menu comes.
