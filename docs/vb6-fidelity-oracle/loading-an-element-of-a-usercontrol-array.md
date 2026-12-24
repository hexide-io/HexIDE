## Loading an element of a UserControl array (2026-11-16, #4337, SP6)

**The question.** When a program makes a new element of a UserControl array with `Load`, which of the UserControl's
own events run, in what order, and where do its properties come from? When does it get Show and Resize, given a
loaded element starts hidden?

**The probe.**
- **The compiler:** vb6.exe SP6, `/make`, run in the guest's console session. Native and p-code agree on every line.
- **The UserControl, `UcProbe`:** it has a Public `Value` property, persisted with `WriteProperties`. It logs its
  `Extender.Index` and `Extender.Width` from each of Initialize, InitProperties, ReadProperties, Show, Hide, Resize and
  Terminate.
  - **InitProperties** sets `Value` to 7.
  - **ReadProperties** reads it with a default of 0.
- **The form:** it holds the template element `Uc(0)`, saved with `Width = 1500`, `Top = 240` and `Value = 42`.
  - **Form_Load:** `Load Uc(1)`, then `Uc(1).Top = 1000` and `Uc(1).Visible = True`.
  - **The Timer's first tick,** with the form showing: `Load Uc(2)` and `Uc(2).Visible = True`.
  - **Its second tick:** `Unload Me`.

**What happened,** in order. A dash means the UserControl's code had no extender to read yet.

| When | Logged |
|---|---|
| The form loads, before Form_Load | `Uc(-)` Initialize; `Uc(0)` Resize, W 1500; `Uc(0)` ReadProperties, Value 42 |
| `Load Uc(1)` | `Uc(-)` Initialize; `Uc(1)` Resize, **W 0**; `Uc(1)` ReadProperties, **Value 42** |
| right after it, in Form_Load | `Uc(1).Value` 42, `Width` 1500, `Height` 600, **`Visible` False**, `Top` 240 |
| `Uc(1).Top = 1000`, then `Uc(1).Visible = True` | nothing logged |
| the form shows | `Uc(0)` Show, then `Uc(1)` Show, then Form_Activate |
| `Load Uc(2)` with the form showing | `Uc(-)` Initialize; `Uc(2)` Resize, W 0; `Uc(2)` ReadProperties, Value 42 |
| `Uc(2).Visible = True` | nothing during the statement; `Uc(2)` Show **after it returns** |
| `Unload Me` | Form_Unload, then for each of 0, 1 and 2 in turn: Hide, then Terminate |

**Readings:**
- **A loaded element is made as the template was loaded,** from the template's saved properties. It runs Initialize,
  Resize and ReadProperties, never InitProperties. So `Value` is 42, the template's saved value, not InitProperties' 7.
- **Its extender properties are the template's:** Width, Height and Top, except `Visible`, which is False.
- **Its Resize comes inside `Load`, with the extender's Width still 0,** before ReadProperties. The template's Resize
  saw its real Width.
- **Show waits until the element is visible on a showing form:**
  - with the form not shown yet, it comes when the form shows, in index order, before Form_Activate;
  - with the form already showing, it comes after the `Visible = True` statement has returned, not during it.
- **Unload hides and terminates each element in index order,** the loaded ones included.

**Not measured:**
- **`Unload Uc(1)` on its own.**
- **A loaded element whose template has no saved custom property,** to see whether ReadProperties still runs or
  InitProperties does. Measured on 2026-12-12 for a UserControl array element: ReadProperties still ran, in
  [A UserControl's Extender read from inside it](a-usercontrols-extender-read-from-inside-it.md#a-usercontrols-extender-read-from-inside-it-and-the-order-of-its-first-events-2026-12-12-6701-6685-make-native-and-p-code-sp6).
- **The VB6 IDE's run, rather than a built program.**

### A correction: this order comes from reading the extender in Initialize (2026-12-12, #6701)

This page's UserControl logged `Extender.Index` and `Extender.Width` from Initialize, where both raise 398 (the dashes
above). That attempt changes the order of the events after it. #6701 ran the same `Load` with a UserControl whose
Initialize logs only its own name. Then VB6 ran **Initialize, ReadProperties, Resize**, at form load and inside `Load`
alike:
- **Inside `Load`,** ReadProperties read 0 for the extender's Left, Top, Width and Height, and Visible False.
- **The Resize after it** read the template's Left, Top, Width and Height as they stood then.

With Initialize reading the extender, it gave this page's order: Resize first, inside `Load` with the Width at 0. So the
rows above stand as measured, for a UserControl that reads its extender in Initialize. The rows of both runs are in
[A UserControl's Extender read from inside it](a-usercontrols-extender-read-from-inside-it.md#a-usercontrols-extender-read-from-inside-it-and-the-order-of-its-first-events-2026-12-12-6701-6685-make-native-and-p-code-sp6).

### Unloading an element on its own (2026-12-22, #7560, SP6)

**The question.** A form's own unload raises Hide, then Terminate, for each loaded UserControl element (#4337). What
does `Unload UC1(1)` on its own raise, for an element shown, one left hidden, and one with a UserControl inside it?

**The probe.**
- **The UserControls:** `UC1`; `UC2`, with a `UC3` drawn on it; and `UC3` itself. Each logs Initialize, InitProperties,
  ReadProperties, WriteProperties, Resize, Show, Hide, Paint and Terminate. Each line carries an id that Initialize
  takes from a module counter.
- **The form:** `Form1` holds `UC1(0)` and `UC2(0)`.
- **`Sub Main`:** writes a marker before each step, below.
- **The run:** hexide-docs specified it, and hexide-frm built it with `/make` as native code and as p-code and ran it
  unelevated on the Win10 guest's console. The two builds logged the same lines.

| Step | Logged, in order |
|---|---|
| `Load Form1.UC1(1)` | `UC1#1` (element 0) WriteProperties; `UC1#4` Initialize, ReadProperties, Resize |
| `Form1.UC1(1).Visible = True` | `UC1#4` Show, Paint |
| **`Unload Form1.UC1(1)`**, shown | `UC1#4` **Hide, Terminate** |
| `Load Form1.UC1(2)`, left hidden | `UC1#1` WriteProperties; `UC1#5` Initialize, ReadProperties, Resize |
| **`Unload Form1.UC1(2)`**, hidden | `UC1#5` **Terminate** only |
| `Load Form1.UC2(1)` | `UC2#2` WriteProperties; `UC2#6` Initialize; `UC3#7` Initialize, ReadProperties, Resize; `UC2#6` ReadProperties, Resize; then `UC3#7` Show, with `UC2(1)` still hidden |
| `Form1.UC2(1).Visible = True` | `UC2#6` Show, Paint; `UC3#7` Paint |
| **`Unload Form1.UC2(1)`**, with an inner UserControl | `UC2#6` **Hide, Terminate**; `UC3#7` **Hide, Terminate** |
| `Unload Form1`, the control row | `Form1` QueryUnload, Unload; then Hide, Terminate for `UC1#1`, `UC2#2` and `UC3#3` in turn |

**What it shows.**
- **Unloading an element raises Hide, then Terminate,** and no WriteProperties. An element never shown gets Terminate
  alone.
- **An element with a UserControl inside goes first, then its inner control,** each with its own Hide and Terminate.
- **`Load` asks element 0 for WriteProperties first:** the new element's ReadProperties reads the bag element 0 wrote,
  which is what #4337 saw as Value 42.
- **An inner UserControl gets Show when its loaded parent is still hidden.**

### An element shown and unloaded before its form shows (2026-12-22, #7710, SP6)

**The question.** Between the rows above: an element made visible in `Form_Load`, so with its Show still to come, and
then unloaded.

**The probe.** v7710, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. `uc1(0)` is on the form, and every step below is in `Form_Load`.

| In `Form_Load` | Element 1 raised | When the form then showed, and unloaded |
|---|---|---|
| Load, Visible = True, Unload | Initialize, Resize, ReadProperties, then **Terminate alone** | nothing for element 1 |
| Load, `Visible = True`, `Visible = False`, Unload | the same | nothing |
| Load, Unload | the same | nothing |
| Load, `Visible = True`, and no Unload | Initialize, Resize, ReadProperties | Show; then Hide and Terminate, after element 0's |

**So an element whose Show never ran gets no Hide** (discriminating: `Load, Visible = True, Unload`; rules out Hide
following the `Visible` property). Neither assignment of `Visible` raised anything while the form was still loading.

### An element unloaded from another's Show, Hide or Terminate (2026-12-22, #7760, SP6)

**The question.** When a handler in one element unloads another element, or itself, in what order do the events come, and
does any element's Hide or Terminate come twice?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-docs). The two builds logged the same lines. `uc1(0)` is on the form, and `Form_Load` loads `uc1(1)` and `uc1(2)` and sets each
Visible. The program then shows the form and unloads it. Each element logs Show, Hide and Terminate with its index, which it
read in InitProperties or ReadProperties. One handler per project runs `Unload Form1.uc1(n)` under
`On Error Resume Next`, once, and logs `Err.Number` and `uc1.Count` after it. Every project is a run of its own.

Without any such handler, the form's showing logs `show0, show1, show2`, and its unload `hide0, terminate0, hide1,
terminate1, hide2, terminate2`.

| The handler | Runs | Logged | The Unload's error, and `uc1.Count` after it |
|---|---|---|---|
| element 0's Show | `Unload uc1(1)` | `show0, terminate1, show2`; at form unload, 0 and 2 only | 0, 2 |
| element 1's Show | `Unload uc1(2)` | `show0, show1, terminate2`; at form unload, 0 and 1 only | 0, 2 |
| element 0's Hide | `Unload uc1(1)` | `hide0, hide1, terminate1, terminate0, hide2, terminate2` | 0, 2 |
| element 1's Hide | `Unload uc1(1)`, itself | `hide0, terminate0, hide1`, and the program ended there | 0, 1 |
| element 2's Hide | `Unload uc1(1)` | the usual six | **340**, 1 |
| element 0's Terminate | `Unload uc1(1)` | the usual six, with `hide1, terminate1` inside the Unload | 0, 2 |
| element 1's Terminate | `Unload uc1(1)`, itself | the usual six | 0, 1 |
| element 2's Terminate | `Unload uc1(1)` | the usual six | **340**, 1 |

**What it shows.**
- **No element's Hide or Terminate comes twice,** whichever handler unloads it.
- **The Unload raises the element's events before the next line runs,** inside a handler too.
- **An element unloaded before its own Show gets no Show,** and gets Terminate alone.
- **An element the form has already torn down has left the array:** unloading it again is 340, "Control array element
  doesn't exist". Unloading itself from its own Terminate is no error.
- **An element that unloads itself in Hide ends the program.** In both builds the Unload returned with no error, nothing more was
  logged, and the process was gone. Why wasn't looked into. It reads as a VB6 crash, not as a rule to follow.

### A UserControl inside a loaded element: its Show and Hide (2026-12-22, #7761, SP6)

**The question.** "Unloading an element on its own" has the inner `UC3` getting Show while its loaded parent is still
hidden. Does that come inside `Load`, or after it? And what does the inner control get when its parent goes without ever
being shown?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on
2026-12-22 (hexide-docs). The two builds logged the same lines. `UC2` has a `UC3` drawn on it, and `Form1` holds
`ucx(0)`, a `UC2`. Each control logs Initialize, ReadProperties, Resize, Show, Hide and Terminate, with a number it
takes at Initialize. `Sub Main` logs a marker before each statement below, so each row's events came during that
statement.

| Statement | Logged, in order |
|---|---|
| `Form1.Show`, then `DoEvents` | `UC2#1` Initialize, `UC3#2` Initialize, ReadProperties, Resize, `UC2#1` ReadProperties, Resize, `UC3#2` Show, `UC2#1` Show |
| `Load ucx(1)` | `UC2#3` Initialize, `UC3#4` Initialize, ReadProperties, Resize, `UC2#3` ReadProperties, Resize |
| `DoEvents` | `UC3#4` Show |
| `Unload ucx(1)` | `UC2#3` Terminate, `UC3#4` Hide, Resize, Terminate |
| `DoEvents` | nothing |
| `Load ucx(2)` | `UC2#5` Initialize, `UC3#6` Initialize, ReadProperties, Resize, `UC2#5` ReadProperties, Resize |
| `Unload ucx(2)` | `UC2#5` Terminate, `UC3#6` Resize, Terminate |
| `DoEvents` | nothing |
| `Load ucx(3)` | `UC2#7` Initialize, `UC3#8` Initialize, ReadProperties, Resize, `UC2#7` ReadProperties, Resize |
| `ucx(3).Visible = True` | nothing |
| `DoEvents` | `UC3#8` Show, `UC2#7` Show |
| `ucx(3).Visible = False` | `UC2#7` Hide |
| `DoEvents` | nothing |
| `ucx(3).Visible = True` | nothing |
| `DoEvents` | `UC2#7` Show |
| `ucx(3).Visible = False` | `UC2#7` Hide |
| `Unload ucx(3)` | `UC2#7` Terminate, `UC3#8` Hide, Resize, Terminate |
| `DoEvents` | nothing |
| `Load ucx(4)` | `UC2#9` Initialize, `UC3#10` Initialize, ReadProperties, Resize, `UC2#9` ReadProperties, Resize |
| `ucx(4).Visible = True` | nothing |
| `Unload ucx(4)` | `UC2#9` Terminate, `UC3#10` Resize, Terminate |
| `DoEvents` | nothing |
| `Load ucx(5)` | `UC2#11` Initialize, `UC3#12` Initialize, ReadProperties, Resize, `UC2#11` ReadProperties, Resize |
| `DoEvents` | `UC3#12` Show |
| `Unload Form1` | `UC2#1` Hide, Terminate, `UC3#2` Hide, Resize, Terminate, `UC2#11` Terminate, `UC3#12` Hide, Resize, Terminate |
| `DoEvents` | nothing |

**What it shows.**
- **The inner Show waits for the next `DoEvents` after `Load`.** It isn't raised inside `Load`, and an element unloaded
  before then has none.
- **It comes once.** Making the element visible later raises the outer Show alone. When `Load` and `Visible = True` come
  with no `DoEvents` between them, both Shows wait, and the inner one is first.
- **At unload, a control gets Hide only if the last of its Shows and Hides was a Show.** An element never made visible
  gets Terminate alone, and its inner control, which had its Show, gets Hide and Terminate.
- **`Visible = False` raises the outer Hide at once,** inside the assignment. The inner control gets nothing, then or
  when the element is shown again.
- **So an element hidden again before its unload** has no second Hide: `ucx(3)` got Terminate alone, and its inner
  control Hide and Terminate.

**An extra Resize comes just before Terminate where a control's saved extents don't match its size.** The first build of
this probe saved no `_ExtentX` or `_ExtentY` for either control, and both logged it at every unload. With matching
extents on the 1200 by 900 one it was gone. The inner control, 500 by 400, isn't a whole number of pixels, and logs it
in every build. The rows above are the build with the extents.
