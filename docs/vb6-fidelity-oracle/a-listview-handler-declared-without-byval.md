## A ListView's ItemClick handler declared without ByVal (2026-12-07, #6457, IDE and `/make`, SP6)

**Asked because** VB6's own stub for a ListView's ItemClick passes its ListItem `ByVal`
([A ListView's Procedure box](a-listviews-procedure-box-and-the-procedures-it-writes.md)), and HexIDE's stub has no
`ByVal` (#6457). VB6 refuses `ByVal` on a parameter the event passes by reference
([control arrays](control-arrays.md#event-procedures-for-an-array-element-in-vb6s-ide-2026-11-16-4205)). Does it refuse
the reverse, a parameter left by reference where the event passes it `ByVal`? And does `/make` refuse it, as well as F5?

**The probe.** VB6 SP6 (VB6.EXE 6.00.9782) in a clone of the oracle guest.
- **The project:** a Standard EXE whose `Form1` held `ListView1`, a `MSComctlLib.ListView` from MSCOMCTL.OCX 2.0. Its
  code was `Option Explicit` and one procedure, `ListView1_ItemClick`.
- **F5:** each case was loaded from disk in a fresh vb6.exe in the guest's console session. F5 was pressed, and the
  IDE's windows were read 5 seconds later.
- **`/make`:** `VB6.EXE /make p.vbp /out err.log`, once with `CompilationType=0` (native code) and once with `-1`
  (p-code). Then the exit code, whether `p.exe` was written, and the log were read.

| The declaration | Its body | F5 | `/make`, native code | `/make`, p-code |
|---|---|---|---|---|
| `Private Sub ListView1_ItemClick(Item As MSComctlLib.ListItem)` | `Me.Caption = "ran ItemClick"` | **"Compile error: Procedure declaration does not match description of event or procedure having the same name".** Nothing ran | **Refused:** exit code 1, no `p.exe` | **Refused,** the same |
| `Private Sub ListView1_ItemClick(ByVal Item As MSComctlLib.ListItem)` | the same | Ran: `Form1` showed, holding `ListView1` | Built: exit code 0 | Built |
| `Private Sub ListView1_ItemClick(Item As MSComctlLib.ListItem)` | empty | Ran | Built | Built |

The refused `/make` wrote the same log in both modes, but for the folder:

```text
Compile Error in File '<folder>\Form1.frm', Line 2 : Procedure declaration does not match description of event or procedure having the same name
Build of 'p.exe' failed.
```

**What the rows settle:**
- **A missing `ByVal` is refused, as an extra one is.** Here `Item` was left by reference where the event passes it
  `ByVal`, and #4205 refused an array element's `Index` declared `ByVal`, which the event passes by reference.
- **`/make` refuses it too, in native code and p-code alike,** with F5's message. A project holding such a handler
  doesn't build. #4205 and #6284 measured F5 only.
- **An empty handler passes both,** as #6284 found for F5
  ([When F5 checks an event procedure's declaration](control-arrays.md#when-f5-checks-an-event-procedures-declaration-an-empty-one-isnt-and-a-menus-click-is-2026-12-03-6284-ide-sp6)).
  So a stub written without `ByVal` builds and runs until a statement is typed into it.
- **The log's `Line 2` isn't explained here.** After the attributes, the file's code is `Option Explicit`, an empty
  line, then the declaration: lines 1, 2 and 3. Counting from 0 would make the declaration line 2, but no row here tests
  that.
- **Not measured:**
  - ItemCheck and ColumnClick, which VB6 also writes with `ByVal`;
  - `ByVal` on an argument the event itself passes by reference, such as a KeyDown's `KeyCode`. #4205 varied only an
    array element's `Index`;
  - a handler holding only a comment;
  - another ActiveX control's events;
  - whether the empty mismatched handler is called when an item is clicked, in the IDE or the built program.

**In HexIDE.** #6457.
