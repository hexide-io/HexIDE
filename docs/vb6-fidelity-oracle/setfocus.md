## SetFocus (2026-10-15, #1061)

**The probe.** A compiled form, native and p-code, run on the oracle guest's **console** session through the agent.
In session 0 every SetFocus was 5, because no window there is ever foreground, so session 0 can't answer this. Form1
holds:
- `Text1` to `Text5`: `Text3` disabled, `Text4` invisible, `Text5` with `CausesValidation = False`;
- a `Timer` that takes one step each 300 ms.

Form2, loaded on its own, holds a `Text1`. Every handler logs its name, and each step logs `Err.Number` and
`Screen.ActiveControl.Name` straight after the call. Native and p-code logged the same, line for line:

```
load
load: Text2.SetFocus err 5 active (none)
load: Me.SetFocus err 5
Form_Activate active Text1
Text1_GotFocus
step1 foreground True active Text1
step1 Text2.SetFocus begins
step1 after, err 0 active Text2
Text1_LostFocus
Text2_GotFocus
step2 Text1.SetFocus begins
step2 after, err 0 active Text1
Text2_LostFocus
Text1_GotFocus
step3 disabled Text3.SetFocus err 5 active Text1
step4 hidden Text4.SetFocus err 5 active Text1
step5 hidden form's Text1.SetFocus err 5 active Text1
step6 Me.SetFocus err 0 active Text1
step7 Text2.SetFocus with Text1_Validate cancelling begins
step7 after, err 0 active Text2
Text1_LostFocus
Text2_GotFocus
step8 Text5.SetFocus (CausesValidation False) begins
step8 after, err 0 active Text5
Text2_LostFocus
Text5_GotFocus
step9 Text5.SetFocus again, already focused
step9 after, err 0 active Text5
step10 Text1 disabled at run time, SetFocus err 5 active Text5
```

A second run added steps 11 to 16:
- **Steps 11 to 13** focus `Text1` and send it a Tab key with `SendKeys`. Natively, the Tab raised `Text1_Validate`,
  then `Text1_LostFocus`, then `Text2_GotFocus`. That shows the probe's Validate handler works. As p-code, the Tab
  hadn't landed by step 13, so that run says nothing about Validate.
- **Steps 14 to 16** show Form2, then call `Form2.Text1.SetFocus` from Form1. Err is 0, and the active form becomes
  Form2. Form1's control raised LostFocus, then `Form2.Text1_GotFocus` came, both after the handler.

**What VB6 does:**
- **On a form that isn't shown, it is 5,** Invalid procedure call. That holds in `Form_Load` on a control, on the form
  itself (`Me.SetFocus`), and on a control of a form that is loaded but hidden.
- **On a disabled or invisible control it is 5,** and nothing changes. That holds whether it was disabled at design
  time or at run time.
- **Otherwise the control has the focus at once:** `Screen.ActiveControl` names it on the next line. If another of the
  program's forms had the focus, this form is activated.
- **LostFocus and GotFocus come after the Timer handler that called SetFocus has returned,** never inside that handler. The old
  control's LostFocus comes first, then the new one's GotFocus. They are posted, as Windows posts the focus messages.
- **SetFocus raises no Validate,** even when the control losing the focus has a `Validate` handler and the one taking
  it has `CausesValidation` True (step 7). A key that moves the focus does raise Validate (step 12).
- **On the control that already has the focus, it raises nothing,** and Err stays 0.
- **The form's own SetFocus, on a shown form,** is 0 and changes nothing.

The obvious guess that GotFocus runs inside the SetFocus statement, as `Text1.Text = "x"` runs Change inside the
assignment, is wrong. So is the common description that SetFocus triggers Validation.

**Later measurement (#2436, issue comments, native and p-code agreeing):** `Me.Show` followed by
`Text2.SetFocus` inside `Form_Load` logs `Form_Activate`, `Text1_GotFocus`, then `Text2_GotFocus`,
in that order. This page had them inside Load until 2026-12-23, as an exception to the Timer-handler timing above. They
[come once Load has ended](a-forms-resize-activate-and-deactivate.md#a-form-shown-or-hidden-inside-its-own-load-2026-12-23-8066-make-native-and-p-code-sp6) (#8066), so there's no exception. `Text2.SetFocus` before
showing the form is still 5; showing it afterwards raises Activate then Text1_GotFocus as usual.
The same initial focus follows Activate on a startup form and on `Show vbModal` from Sub Main.
Disabled, invisible and TabStop False controls, and Labels, are passed over in tab order.

**Not measured:**
- **a container disabled around the control,** such as a Frame;
- **SetFocus while another form is modal;**
- **DoEvents straight after SetFocus**, which would deliver the posted events inside the handler;
- **a control that can't take the focus,** such as a Label, which has no SetFocus member in VB6 and is expected to be
  438.

**In HexIDE (#1061):**
- **SetFocus does all of the above.** Its LostFocus and GotFocus are posted to the program's event pump, which runs
  them after the handler, Load included since #8066.
- **A TextBox raises GotFocus and LostFocus,** which it didn't before. Only the CommandButton did. The other focusable
  controls are #1101: "GotFocus and LostFocus on each control, and Enabled saved False".
- **A TextBox saved with `Enabled = 0` is disabled when it runs.** Its component didn't declare Enabled, so the saved
  value was dropped and the control ran enabled. The Frame and the scroll bars had the same gap, and it is fixed for
  them too.
- **A control that can't take the focus** is refused as not implemented, pending a measurement of 438. **Since then a Label reports the missing member,** as an assignment to any member it lacks does.

## Where the focus goes when its control is disabled, hidden or unloaded (2026-12-23, #7978, `/make`, native and p-code, SP6)

**The question.** A program disables, hides or unloads the control that has the focus. Who gets it, when, and with which events?

Form1 holds, in tab order: Cmd1, Text1, Text2, Frame1 with In1 and In2, Pic1 (a PictureBox) with PIn1 and PIn2, Opt1, Opt2, a TextBox array Arr(0) and
Arr(1), and Last1. Its Timer sets the focus on one tick and runs the statement on the next. "Active" is `Me.ActiveControl` on the line after the
statement. Native and p-code logged the same lines, on the guest's console, each program once.

| Focus in | Statement | In the statement | Active | After the handler |
|---|---|---|---|---|
| Cmd1 | `Cmd1.Enabled = False` | nothing: a CommandButton has no `Validate` | Text1 | Cmd1 LostFocus, Text1 GotFocus |
| Last1, the last | `Last1.Enabled = False` | Last1 Validate | **Cmd1, the first** | Last1 LostFocus, Cmd1 GotFocus |
| Last1, with Cmd1's TabStop False | `Last1.Visible = False` | Last1 Validate | Text1 | Last1 LostFocus, Text1 GotFocus |
| Text1, with Text2 disabled and In1's TabStop False | `Text1.Enabled = False` | Text1 Validate | In2 | Text1 LostFocus, In2 GotFocus |
| Text1, with Text2 hidden and Frame1 disabled | `Text1.Visible = False` | Text1 Validate | Pic1 | Text1 LostFocus, Pic1 GotFocus |
| In1 | `Frame1.Enabled = False` or `Frame1.Visible = False` | In1 Validate | Pic1, the next outside | In1 LostFocus, Pic1 GotFocus |
| PIn1 | `Pic1.Enabled = False` or `Pic1.Visible = False` | PIn1 Validate | Opt1 | PIn1 LostFocus, Opt1 GotFocus |
| Pic1 itself | `Pic1.Enabled = False` | Pic1 Validate | Opt1, not PIn1 | Pic1 LostFocus, Opt1 GotFocus |
| Opt1, which is on | `Opt1.Enabled = False` | Opt1 Validate | Opt2 | Opt1 LostFocus, Opt2 GotFocus |
| Text1 | `Text1.Enabled = False` ⏎ `Text1.Enabled = True` | Text1 Validate | Text2: it doesn't come back | Text1 LostFocus, Text2 GotFocus |
| Text1 | `Text1.Enabled = False` ⏎ `Last1.SetFocus` | Text1 Validate | Text2, then Last1 | Text1 LostFocus, Text2 GotFocus and LostFocus, Last1 GotFocus |
| Text1 | `Text1.Enabled = False` ⏎ `Text2.Enabled = False` | Text1 Validate, Text2 Validate | In1 | Text1 LostFocus, Text2 GotFocus and LostFocus, In1 GotFocus |
| Arr(2), made by `Load` | `Unload Arr(2)` | Arr(2) Validate | Cmd1 | Cmd1 GotFocus, with no LostFocus |
| Text1, with everything else disabled | `Text1.Enabled = False` | **nothing, no Validate** | none | Text1 LostFocus |
| Text2 | `Text1.Enabled = False` | nothing | Text2 | nothing |

- **The focus goes on inside the statement,** to the next control in the tab order that can take it, from the last round to the first, as Tab goes.
- **`Validate` runs inside the statement too,** when there's somewhere to go. LostFocus and GotFocus come after the handler.
- **An OptionButton hands it to the next one of its group,** which Tab wouldn't do.
- **Inside that `Validate` the change is already made:** Text1's `Enabled`, or its `Visible`, reads False, and `Me.ActiveControl` is still Text1.
  For `Unload Arr(2)` the element is still there, and `Arr.Count` is 3.
- **Who is asked is as for a click:** nobody, if the control has CausesValidation False, or the one the focus goes to has.

**When that `Validate` sets Cancel:**

| Focus in | Statement | Active after it | After the handler |
|---|---|---|---|
| Text2 | `Text2.Enabled = False` | **Cmd1, the first in the tab order,** where without Cancel it's In1 | Text2 LostFocus, Cmd1 GotFocus |
| In1 | `In1.Enabled = False` | Cmd1 | In1 LostFocus, Cmd1 GotFocus |
| In1, with Cmd1 disabled | the same | Text1, the first that can have it | In1 LostFocus, Text1 GotFocus |
| In1, with Text2's TabIndex 0 | the same | Text2 | In1 LostFocus, Text2 GotFocus |
| Text1 | `Text1.Visible = False` | Text1, which is hidden | nothing |
| In1 | `Frame1.Enabled = False` or `Frame1.Visible = False` | In1, though the Frame is disabled or hidden | nothing |
| In1 | `Frame1.Enabled = False` ⏎ `In1.Enabled = False` | In1, then Cmd1. Validate runs in each | In1 LostFocus, Cmd1 GotFocus |
| Text2 | `Text2.Visible = False` ⏎ `Text2.Enabled = False` | Text2, then **In1, the next,** with no second Validate | Text2 LostFocus, In1 GotFocus |
| Text2 | `Text2.Visible = False` ⏎ `Text1.SetFocus` | Text2, then Text1 | Text2 LostFocus, Text1 GotFocus |
| Text1 | `Text1.Enabled = False` ⏎ `Text1.Enabled = True` ⏎ `Text1.SetFocus` | Text1 | Text1 LostFocus, Cmd1 GotFocus and LostFocus, Text1 GotFocus |
| Arr(2) | `Unload Arr(2)` | Cmd1: Cancel does nothing | Cmd1 GotFocus |

So a Cancel can't stop `Enabled = False` on the control itself, but it changes where the focus goes. #7947's row for this had the first and the next as the same
control, and read it as the next.

**On a form that's hidden,** `Me.Hide` ⏎ `Cmd1.Enabled = False` ⏎ `Me.Show` with the focus in Cmd1 raised Text1 GotFocus and nothing for Cmd1.

### With a modal form in the Validate, with another form active, and with nowhere to go

Twenty more programs on the same form, the same day, with `Screen.ActiveControl` and the window that has the keyboard read too. Form2 has one TextBox, Other1. Native and p-code
logged the same lines.

| Focus in | Statement, and what Validate does | What happened |
|---|---|---|
| Text1 | `Text1.Enabled = False`. Validate shows Form2 modally | Text1 LostFocus and Other1 GotFocus **while Validate runs**. Active is Text1 when it's back. Then Text2, with its GotFocus alone |
| Text1 | `Text1.Visible = False`. Validate shows Form2 modally, and cancels | the same start. Then Text1 stays active, hidden, and **has a GotFocus** |
| Text1 | `Text1.Enabled = False`. Validate shows a MsgBox | as without the box: Text2, and both events after the handler |
| Text1 | `Text1.Enabled = False`. Validate does `Last1.SetFocus` | **Text2 all the same.** Text1 LostFocus, Last1 GotFocus and LostFocus, Text2 GotFocus |
| Text2, In1 | `Text2.Visible = False`, `Frame1.Enabled = False` or `Frame1.Visible = False`. Validate cancels | `Screen.ActiveControl` and the keyboard stay with it too. **A K typed next goes into the hidden or disabled box** |
| Arr(2), the only control enabled | `Unload Arr(2)` | no control is active, for the form or `Screen`. The form's window has the keyboard. No event |
| Text1, with only Text2 enabled beside it | `Text1.Enabled = False`. Validate disables Text2 | no control is active. Text1 LostFocus |
| the same | `Text1.Enabled = False`. Validate **hides** Text2 | **Text2 is active, hidden,** and has the keyboard |
| In1, with only Frame1's controls enabled | `Frame1.Visible = False` or `Frame1.Enabled = False` | no control is active. In1 LostFocus, and no Validate |
| Pic1 | `Pic1.Visible = False` | Opt1, after Pic1's Validate |
| In2, with Pic1 hidden | `In2.Enabled = False` | Opt1, past Pic1 and its controls |
| Text2, with Frame1 hidden | Tab, then Shift+Tab | Pic1, then back to Text2 |
| Text1, then Form2 shown and active | `Text1.Enabled = False` or `Text1.Visible = False` | `Form1.ActiveControl` is Text2 **at once, with no Validate and no event.** Text2 has its GotFocus when Form2 hides |
| Arr(2), then Form2 shown and active | `Unload Arr(2)` | Arr(2)'s Validate, and **the focus goes to Form1's Cmd1 at once,** from Form2 |
| Text1 or In1, then Form2 shown modally | Form2 does `Form1.Text1.Enabled = False` or `Form1.Frame1.Visible = False` | when Form2 closes, **Cmd1, the first in the tab order,** not the next. No Validate, and Cmd1 GotFocus alone |

### With no `Validate` handler on the form

The first table's 18 programs again, the same day, on a form with no `Validate` handler at all: each logged the same lines, without the Validate ones. Six more:

| Focus in | Statement | Active | After the handler |
|---|---|---|---|
| Text1 | `Text1.Visible = False` | Text2 | Text1 LostFocus, Text2 GotFocus |
| Cmd1 | `Cmd1.Visible = False` ⏎ `Cmd1.Visible = True` | Text1 after each: it doesn't come back | Cmd1 LostFocus, Text1 GotFocus |
| Text1 | `Text1.Enabled = False` ⏎ `Text1.Enabled = True` ⏎ `Text1.SetFocus` | Text1 | Text1 LostFocus, Text2 GotFocus and LostFocus, Text1 GotFocus |
| Arr(2), made by `Load` | `Arr(2).Enabled = False` ⏎ `Unload Arr(2)` | Cmd1 after each | Cmd1 GotFocus. **No LostFocus:** Arr(2) has gone by the time it would come |
| Text1 | `Text1.Enabled = True` ⏎ `Text1.Visible = True` ⏎ `Cmd1.Enabled = False` ⏎ `Text2.Visible = False` | Text1 | nothing |
| Text1, with everything else disabled | `Text1.Visible = False` ⏎ `Text1.Visible = True` ⏎ `Text1.SetFocus` | **Text1 again once it's visible,** before the SetFocus | Text1 LostFocus, Text1 GotFocus |

### When no control can have the focus, and then one can again

Twenty more programs on that form, on 23 and 24 December, native and p-code alike. "All off" is a loop that disables every control but the Timer, and "all on" one that enables them, each in
the order of `Controls`.

| Focus in | Statements | Active | Events |
|---|---|---|---|
| Text1, the only one enabled | `Text1.Enabled = False`, then `True`. The same with `Visible` | none, then Text1 | Text1 LostFocus, Text1 GotFocus |
| Text1, the only one enabled | `Text1.Enabled = False` ⏎ `Text2.Enabled = True` ⏎ `Text1.Enabled = True` | none, Text2, Text2 | Text1 LostFocus, Text2 GotFocus |
| the same, with Text2's TabStop False | `Text1.Enabled = False` ⏎ `Text2.Enabled = True` | none, then **Text2 all the same** | Text1 LostFocus, Text2 GotFocus |
| the same, with Text2 hidden | `Text1.Enabled = False` ⏎ `Text2.Enabled = True` ⏎ `Text2.Visible = True` | none, none, Text2 | Text1 LostFocus, Text2 GotFocus |
| Text1, Last1 or Cmd1 | all off, then all on | none, then **Cmd1, the first one enabled** | each control in turn gets the focus and loses it as they go off, then Cmd1 GotFocus |
| Text1, then all off | `In1.Enabled = True` and `In2.Enabled = True` ⏎ `Frame1.Enabled = True`, with In2 before In1 in the tab order | none, then In2 | Form LostFocus, In2 GotFocus |
| Text1, then all off | `PIn1.Enabled = True` ⏎ `Pic1.Enabled = True` | none, then **Pic1**, not PIn1 | Form LostFocus, Pic1 GotFocus |
| Text1, then all off | `Text1.Enabled = True`, `False` ⏎ `Last1.Enabled = True` | Text1, none, Last1 | Form LostFocus, Text1 GotFocus and LostFocus, Form GotFocus and LostFocus, Last1 GotFocus |
| nothing: Form_Load does all off | `Text2.Enabled = True`, or all on | none, then Text2, or Cmd1 | Form GotFocus at the start. Then Form LostFocus, and the control's GotFocus |

- **With no control left, the form has the focus,** and its GotFocus after the last control's LostFocus.
- **The first statement that lets a control have the focus gives it to that control,** inside the statement. Its TabStop doesn't matter. Where a container brings several, it's the first in the
  tab order, the container itself included.
- **Changing something else on a disabled control,** its Text or Left, gives nothing.

**In HexIDE** the focus moves on for these, on the active form (#7978). With a `Validate` that would be asked, on a form that isn't active, on an MDI form or its child and for a UserControl,
the control loses the focus and nothing takes it, so the keyboard is dead until a click. That was so everywhere before.
