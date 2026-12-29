## What a Timer has at run time (2026-10-27, #801)

**The question.** A Timer is drawn on a form like any other control. Does it have the members a drawn control has, such
as Width, Visible and Font?

**The probe:**
- **The software:** VB6 SP6 (6.00.9782), on Windows 10, in the en-GB user locale.
- **The form:**
  - Timer1, with Enabled False, Interval 1000, Left 600, Top 1200 and Tag `t1`;
  - Timer2, element 0 of a control array, with Interval 250.
- **The reads.** Each member was read three ways, under `On Error Resume Next`, with `Err.Number` and
  `Err.Description` logged straight after:
  - early-bound, as `v = Timer1.Member`, one project per member, to see whether it compiles;
  - late-bound, as `v = o.Member`, with `Dim o As Object` set to Timer1;
  - with `CallByName(Timer1, "Member", VbGet)`, on Timer1 and on Timer2(0).

  Font, Parent and Container were read with `Set`.
- **The writes:** late-bound, and early-bound as one project each.
- **The builds:** native code and p-code.
  - Both builds logged the same lines.
  - Every early-bound project compiled, or failed, the same way both ways.

**The reads:**

| Member | `Timer1.Member`, early-bound | `o.Member`, late-bound | `CallByName` |
|---|---|---|---|
| Interval | compiles | 1000, Long | 1000, Long |
| Enabled | compiles | False, Boolean | False, Boolean |
| Tag | compiles | `t1`, String | `t1`, String |
| Name | compiles | `Timer1`, String | `Timer1`, String |
| Parent | compiles | Form1 | Form1 |
| Index | compiles, and raises 343 "Object not an array" at run time | 343 "Object not an array" | 343 "Application-defined or object-defined error"; 0, Integer, on Timer2(0) |
| Left, Top | compile error "Method or data member not found" | 393 "'Left' property cannot be read at run time" | 393 "Get not supported at runtime" |
| Width, Height, BackColor, Visible, Font, MousePointer, RightToLeft, Container, hWnd, ToolTipText, TabIndex | compile error "Method or data member not found" | 438 "Object doesn't support this property or method" | 438, the same text |

Timer2(0) answered every other row as Timer1 did. Its own values came back: Interval 250, Enabled True, Tag empty and
Name `Timer2`. `TypeName(Timer1)` is `Timer`, and `Me.Controls("Timer1")` answered Width with 438 and Left with 393, as
`o` did.

**The writes:**
- **Left and Top:**
  - `o.Left = 50` and `o.Top = 70` raise 382 "'Left' property cannot be set at run time", and "'Top' …" for Top.
  - `CallByName o, "Left", VbLet, 50` raises 382 "Set not supported at runtime".
- **No such member:** `o.Width = 100`, `o.Height = 100`, `o.Visible = False` and `o.Move 10, 20` raise 438.
- **Interval:**
  - `o.Interval = 500` sets it.
  - `-1` and `65536` raise 380 "Invalid property value" and leave it at 500.
- **Tag:** `o.Tag = 5` stores the String `5`.
- **Early-bound:** `Timer1.Left = 50`, `Timer1.Width = 100`, `Timer1.Visible = False` and `Timer1.Move 10, 20` are each
  the compile error "Method or data member not found".

**What this overturns.** The obvious guess is that a control drawn on the form has a drawn control's members. Of the 19
members tried, a Timer has six: Enabled, Index, Interval, Name, Parent and Tag. Left and Top exist only for the designer,
as [a Timer's designer position](a-controls-position-at-run-time.md#a-timers-designer-position-2069) found.

**One error, two descriptions.** The number is the same by every route, but the text depends on the route:
- 393 and 382 read "'Left' property cannot be read at run time" and "… set at run time" when late-bound. Through
  `CallByName` they read "Get not supported at runtime" and "Set not supported at runtime".
- 343 reads "Object not an array" early-bound and late-bound. Through `CallByName` it reads "Application-defined or
  object-defined error".

**Unmeasured:** members outside these 19, such as WhatsThisHelpID and the drag members.

### In the IDE's Locals window (#2289)

**The probe.** The same form ran in VB6's IDE, SP6 (6.00.9782). Its Form_Load was `Dim t As Object`, `Set t = Timer1`
and `Stop`. Paused there, the Locals window was widened and these nodes expanded: `t`, then `Me`, then `Me`'s Timer1
and Timer2, then Timer2's element.

**What the window showed**, Expression, Value and Type exactly as written:

| Expression | Value | Type |
|---|---|---|
| `t` | | `Object/Timer` |
| `[_Default]` | `False` | `Boolean` |
| `Enabled` | `False` | `Boolean` |
| `Index` | `<Object not an array>` | `Integer` |
| `Interval` | `1000` | `Long` |
| `Name` | `"Timer1"` | `String` |
| `Parent`, with an expander | | `Form/Form1` |
| `Tag` | `"t1"` | `String` |

- **Those seven rows are all a Timer lists.** There is no Left and no Top, and none of the 438 members.
- **Under `Me`, Timer1 is a node of type `Timer/Timer`, with the same seven rows.**
- **Timer2, the control array, is also a `Timer/Timer` node.** Its one child is `Item 1`, of type
  `Variant/Object/Timer`, numbered from 1 though the element's Index is 0. That child lists the same seven rows, with
  `[_Default]` `True`, `Enabled` `True`, `Index` `0`, `Interval` `250`, `Name` `"Timer2"` and `Tag` `""`.
- **`Me` ends with `Item 1` and `Item 2`**, of type `Variant/Object/Timer`, after its own members and controls.
- **A listed member whose read raises shows that error's text in angle brackets**, with the member's declared type:
  - a Timer's Index reads `<Object not an array>`, type `Integer`;
  - `Me`'s first row, `[_Default]`, reads `<Wrong number of arguments or invalid property assignment>`, type
    `Object`.

**What this settles for #2289.** VB6's convention for a listed member that raises is the error's text in angle
brackets. But Left and Top aren't listed members, so VB6 shows nothing for them: there are no rows.

**Unmeasured:** a Timer created with `Controls.Add`; the Watches window's view of the same nodes.

### A Timer's methods, its Parent written, its other members, and a scroll bar's colours (2026-12-22, #7568, SP6)

**The question.** The first section read 19 members. What does a Timer do with a method call, with `Parent` written, and
with the other members a drawn control has? And what does a scroll bar, which shows no colour, do with `BackColor` and
`ForeColor`?

**The probe.**
- **The form:** `Form1` holds `Timer1`, as in the first section, and `HScroll1`. `Form2` is empty.
- **Late-bound rows:** run under `On Error Resume Next`, through `Dim o As Object` set to the control.
- **Early-bound rows:** one project each, so a compile error is the row.
- **The run:** hexide-docs wrote the projects. hexide-frm built each with `/make` as native code and as p-code, and ran
  it unelevated on the Win10 guest's console. The two builds agreed on every row. Only error numbers were logged, not
  their text.
- **The member list** is VB6's Object Browser on the VB library's `Timer`, read by hexide-frm in the IDE, with hidden
  members not shown: `Enabled`, `Index`, `Interval`, `Name`, `Parent` and `Tag`, and the `Timer` event.

| Statement | Late-bound, through `o` | Early-bound |
|---|---|---|
| `Refresh`, `ZOrder`, `SetFocus`, `Drag`, `ShowWhatsThis`, `OLEDrag` | 438 | `Refresh`, `ZOrder`: compile error "Method or data member not found" |
| `CallByName(o, "Refresh", VbMethod)` | 438 | |
| a read of `Object`, `Count`, `Item`, `DataBindings`, `WhatsThisHelpID`, `HelpContextID` or `Appearance` | 438 | |
| `Set o.Parent = Form2`; `Set o.Parent = Nothing` | 383; `Parent` is still `Form1` | `Set Form1.Timer1.Parent = Form2`: compile error "Invalid use of property" |
| `o.Parent = Form2`, a Let | 13; still `Form1` | |
| `TypeName(Form1.Timer1.Parent)`, with `Form1` not yet loaded | `Form1`. `Forms.Count` is then 1: reaching the Timer loaded the form | |
| `HScroll1.BackColor` or `ForeColor`, read, written (`= vbRed`), or through `CallByName` | 438 | read or written: compile error "Method or data member not found" |

**What it shows.**
- **A Timer has no methods.** Every method call is 438 late-bound and a compile error early-bound, `Refresh` included.
- **`Parent` is read-only.** `Set` raises 383, and a Let raises 13.
- **A scroll bar has no colour properties.** `BackColor` and `ForeColor` are 438 by every late-bound route, and a
  compile error early-bound.

### The hidden methods early-bound, `Set` on its scalars, `Parent` assigned, and a Timer in a UserControl (2026-12-22, #7704, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. A statement that doesn't compile has a project of its own.

| Statement | Early-bound, `Form1.Timer1.` | Through an Object variable |
|---|---|---|
| `AddItem "x"` | compiles, and raises 438 | 438 |
| `RemoveItem 0`, `Clear` | compiles, and raises 438 | 438 |
| `AddItem`, `RemoveItem`, `Clear 1`: the wrong number of arguments | not run | 450 |
| `CallByName` of the three | | 438 |
| `Set .Enabled`, `.Interval`, `.Tag`, `.Name` or `.Index` | compile error, "Invalid use of property" | 438 |
| `.Parent = Form2` | compile error, "Invalid use of property" | 13 |
| `.Parent = 5` | not run | **9** |

An element of a Timer array gave the same two answers for `.Parent = Form2`, and `Nothing` gave 13 late-bound. The late-bound `Set` rows were run with both `Form2` and
`Nothing` on the right.

**Its Parent:**
- A Timer added with `Controls.Add` has the form as its Parent.
- **A Timer drawn on a UserControl has the UserControl as its Parent,** early-bound and late-bound. Its `Container` is
  438.

**A scroll bar's missing member, early-bound:** `v = HScroll1.BackColor()`, `v = HScroll1.BackColor`,
`v = HScroll1.BackColor(1)` and `HScroll1.BackColor() = 5` are each the compile error "Method or data member not found". `HScroll1.Value()` compiles and reads `Value`.
`HScroll1.Value(1)` is "Wrong number of arguments or invalid property assignment".

### A hidden method's arguments, a property with empty parentheses, and `Set` through a bang (2026-12-22, #7704, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-docs). The two builds logged the same lines. A statement that doesn't compile has a project of its own. `o` is an `Object`
holding `Form1.Timer1`, and `f` is `As Form`.

| Statement | Result |
|---|---|
| `Form1.Timer1.AddItem`; `Form1.Timer1.RemoveItem` | compile error, "Argument not optional" |
| `Form1.Timer1.Clear 1` | compile error, "Wrong number of arguments or invalid property assignment" |
| `v = Form1.Timer1.Interval()`; `v = o.Interval()` | the Interval, 300 |
| `v = o.Enabled()` | True |
| `v = o.Clear()`; `v = o.Clear` | 438 |
| `Set o.Left = Nothing` | 438 |
| `Set Form1!Timer1.Parent = Nothing`; `Set Form1!Timer1.Interval = Nothing` | compile error, "Invalid use of property" |
| `Set f!Timer1.Parent = Nothing` | 383 |
| `Form1!HScroll1.BackColor = vbRed`; `Set Form1!HScroll1.BackColor = Nothing` | compile error, "Method or data member not found" |
| `f!HScroll1.BackColor = vbRed` | 438 |

**What it shows.**
- **Empty parentheses after a property read it,** early-bound and late-bound.
- **A bang gives the same answers as a dot:** `Form1!Timer1` is early-bound, as `Form1.Timer1` is, and `f!Timer1` is
  late-bound.

### A tick that waits while the Timer is turned off (2026-12-24, #8328, `/make`, native and p-code, SP6)

**The probe.** A form with two Timers. The first one's handler enables the second at 60 ms, spends 240 ms in a loop without `DoEvents`, and
then runs one line. The second counts its ticks for the next half second or so, and notes when the first of them came. Both builds logged the same.

| The line | Ticks afterwards | The first |
|---|---|---|
| nothing | many | at once |
| `tmrT.Enabled = False` | 0 | |
| `Set o = tmrT: o.Enabled = False` | 0 | |
| `tmrT.Enabled = False: DoEvents` | 0, in the `DoEvents` either | |
| `DoEvents: tmrT.Enabled = False` | 0, and 1 in the `DoEvents` | |
| `tmrT.Enabled = False: tmrT.Enabled = True` | many | after 60 ms |
| `tmrT.Enabled = False`, 200 ms more in a loop, `tmrT.Enabled = True` | many | after 60 ms |
| `tmrT.Enabled = False: tmrT.Enabled = True`, 200 ms more in a loop | many | at once |
| `tmrT.Enabled = False: tmrT.Interval = 60: tmrT.Enabled = True` | many | after 60 ms |
| `tmrT.Enabled = True`, when it already was | many | at once |
| `tmrT.Interval = 0` | 1 | at once |
| `tmrT.Interval = 0: tmrT.Enabled = False` | 0 | |
| `tmrT.Interval = 0: tmrT.Interval = 60` | many | at once |
| `tmrT.Interval = 60`, `tmrT.Interval = 300` | many | at once |

A second probe unloaded the form a waiting Timer was on: no tick followed, and the form wasn't loaded again.

A third asked who may turn it off, and about an element of a Timer array. Both builds agreed here too:

| What turned it off while a tick waited | Ticks afterwards |
|---|---|
| a Function the handler called | 0 |
| a CommandButton's `Click`, raised by the handler with `Value = True` | 0 |
| the same `Click`, with a `DoEvents` before the line | 0, and 1 in the `DoEvents` |
| another Timer's handler, run after the waiting tick | 0 after the one that waited |
| `tmrA(1).Enabled = False` | 0 |
| `Unload tmrA(1)` | 0 |
| `Unload tmrA(1)`, then loaded again at 300 ms | the first after 300 ms |
| its own handler, off and on again after 200 ms in a loop | the next after 60 ms |

A fourth had two other forms listening, `Private WithEvents T As VB.Timer`, A connected first and then B. Each kind of handler added its name:

| Who turns the Timer off | What ran |
|---|---|
| nobody | the form, B, A, and then the form again |
| the form's own handler, on its first line, whether the tick had waited or not | the form, B, A |
| B's handler, or A's | the form, B, A |
| the handler the tick waited for | nothing |
| that one, and it turns it on again | the form, B, A, a whole Interval later |
| the form's own handler, with a `DoEvents` after it | the form, B, A |

With classes listening instead, VB6 gave the same rows.

**A tick that has started reaches every listener,** and one that's dropped reaches none. The variable set last hears it first, as with any
control's event. In HexIDE the row with `DoEvents` runs B and A inside it, before the form's handler ends, and a class can't listen to a control yet
([#1556](https://github.com/hexide-io/HexIDE/issues/1556)).

**So `Enabled = False` drops a tick that's waiting, and a new `Interval` doesn't,** even 0, which stops the Timer after that one.
However long the handler took, one tick waits and not several: `tmrT.Interval = 0` was followed by 1.

### `Parent` written by its bare name (2026-12-25, #7704, `/make`, native and p-code, SP6)

**The question.** `Form1.Timer1.Parent = Form2` is a compile error, as above. Is `Timer1.Parent = Form2` in the form's own code, which wasn't run?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row, the statement in a Sub of `Form1`. Native and p-code logged the same lines.

| Statement | VB6 |
|---|---|
| `Timer1.Parent = Form2`; `Me.Timer1.Parent = Form2` | compile error, "Invalid use of property" |
| `Set Timer1.Parent = Form2`; `Timer1.Parent = 5` | the same |

**So the spelling doesn't matter.** Early-bound, no assignment to a Timer's `Parent` compiles. (scope: the rows here and above)
