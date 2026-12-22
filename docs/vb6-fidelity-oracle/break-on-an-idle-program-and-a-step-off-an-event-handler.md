## Break on an idle program, and a step off the end of an event handler (2026-11-16, #4261, IDE)

**The question.** A program whose form is shown and has no code running sits idle, waiting for an event. What does
Ctrl+Break do there: does the IDE enter break mode at once, with what as the current statement? And what do F5, F8 and
Shift+F8 do next? #1297's run answered the first part only for a program with a Timer.

**The probe.**
- **The IDE:** VB6.EXE 6.00.8176 SP6, in the guest's console session through the agent ("Reaching the VB6 *IDE*, not
  just the compiler" in the README). The IDE was maximised.
- **The project:** a Standard EXE with one form, `IdleForm`, which has no Timer and no controls. Its code:
  ```vb
  Private Sub Note(ByVal s As String)
      Dim f As Integer
      f = FreeFile
      Open App.Path & "\IdleForm.log" For Append As #f
      Print #f, s
      Close #f
  End Sub

  Private Sub Form_Load()
      Note "load"
  End Sub

  Private Sub Form_Click()
      Note "click first"
      Note "click second"
  End Sub
  ```
- **The run:** started with F5. After Load the form is shown and in the foreground, and no code runs.
- **What was recorded after each step:** the IDE's title, the foreground window, the log, and a screenshot.
- **Keys and clicks:** keys went through `SendKeys` to the window named. A click was a real mouse press and release at
  the form's centre, after bringing the form forward.

This is IDE behaviour, so there is no native or p-code build to compare.

| Step, from the state the row above left | VB6 |
|---|---|
| Ctrl+Break, with the idle form active | **[break] at once.** The IDE comes forward and is the foreground, with no dialog. The form stays shown behind it. No code window opens, and none was open before. |
| The Debug menu in that state | Step Into and Step Over enabled. **Step Out, Run To Cursor, Set Next Statement and Show Next Statement greyed.** |
| The View menu | **Call Stack greyed.** Ctrl+L opens nothing. |
| View Code | The form's code window opens with **no current-statement arrow and no highlighted line.** |
| F8 | **[run] at once.** The IDE stays the foreground, and the form isn't brought forward. The log is unchanged: no statement ran. |
| A click on the form | **[break], with the arrow on `Private Sub Form_Click()`**, the declaration line. The log is unchanged: none of the handler's statements ran. |
| F5 | [run]. The form is the foreground, and the handler runs to its end: the log gains "click first" and "click second". |
| Ctrl+Break on the idle form again, then F5 | [break], then **[run] with the form the foreground**, as #1297 found. |
| A click on the form | The handler runs to its end with no break. |
| Run > Break, with the IDE active and the program idle | [break] at once, as Ctrl+Break gives. |
| Shift+F8 | [run], as F8 gives. |
| A click on the form | [break], with the arrow on `Private Sub Form_Click()`, as after F8. |

**A step off the end of the event handler.** The run was started again, and Ctrl+Break, F8 and a click brought it to
`Form_Click`'s declaration line. Then Shift+F8 four times, with the title and log read after each press:

| Shift+F8 | Title | Log |
|---|---|---|
| 1 | [break] | (empty): at `Note "click first"` |
| 2 | [break] | click first |
| 3 | [break] | click first, click second: at `End Sub` |
| 4 | **[run]** | click first, click second |
| then a click on the form | **[break]**, the arrow on `Private Sub Form_Click()` | (empty) |

This was done twice, with the same result. **The control:** F5 from that break ran the handler to its end and left
[run], and the next click ran it again with no break.

**Readings:**
- **An idle program enters break mode at once.** Nothing waits for the next statement. **There is no current
  statement**: no arrow, Show Next Statement and Set Next Statement greyed, and no call stack.
- **F8 and Shift+F8 from there resume, and arm a step.** The next event that runs Basic code breaks at its handler's
  **declaration line**, before any of its statements. F8 leaves the IDE in front; it doesn't bring the program
  forward.
- **F5 resumes with nothing armed,** and brings the program's form forward.
- **A step off the end of the outermost event handler stays armed.** The IDE shows [run], and the next event breaks at
  its handler's declaration line.
  - **This overturns `docs/debugger-vb6-divergences.md`'s D4,** which says VB6 "clears the step and the next event
    runs free". That sentence wasn't a measurement. It was the expectation the P5 reviews held when they called
    HexIDE's carried step a leak, and HexIDE now disarms the step at the dispatch boundary on its strength.
  - Only the continue command clears the step, as the control shows.

**Not measured:**
- a step off the end of a handler entered at a breakpoint rather than by a step. A handler entered at a `Stop` was
  measured on 2026-11-18, in [the section on Step Out across idle](#step-out-across-idle-and-stepping-through-a-startup-sub-main-or-form-2026-11-18-4449-ide): the step
  carries;
- Step Out (Ctrl+Shift+F8) off the end of a handler. Measured on 2026-11-18, in the same section: it carries;
- an event with no handler between the two clicks;
- a program whose next event is a Timer's. Measured on 2026-11-18, in the same section.

## Which window comes to the front: Continue, a step, and a modal form (2026-11-17, #4262, IDE)

**The question.** The section above found that F8 from an idle break leaves the IDE in front and F5 brings the form
forward. Does Shift+F8 do the same as F8? Do several steps through an event, and out of it, change that? And with a
modal form open at the break, which window does F5 bring forward?

**The probe:**
- **The software:** VB6's IDE, SP6, on the oracle VM (Windows 10). Measured by the hexide-int session, at hexide-mcp's
  request.
- **The project:** a Standard EXE. Form1 has Timer1, Interval 500, whose Timer event runs `n = n + 1`, `x = n * 2` and
  `Caption = "Form1 " & n`. Form1's Click runs `Form2.Show vbModal`.
- **How it was read:** the foreground window by `GetForegroundWindow`'s title, the z-order by `EnumWindows`' order, and a
  screenshot after each step.

**What it showed:**

| Step | Foreground after it |
|---|---|
| Run, Form1 active | `Form1 15` |
| Ctrl+Break | the IDE, [break], with no execution arrow: an idle break |
| F8 | **the IDE**. The step waited for the next tick and stopped on `Private Sub Timer1_Timer()`; Form1 stayed behind |
| F8 five more times | the IDE after each one. After the sixth, the arrow was on the `Sub` line again, at the next tick |
| F5 | **`Form1 40`**: Continue brought Form1 back, after the steps too |
| Ctrl+Break again, Form1 active | the IDE, with no arrow |
| Shift+F8 | **the IDE**, as F8: it stopped on the `Sub` line at the next tick, and Form1 stayed behind |
| F5, a click on Form1, so modal Form2 is in front; then Ctrl+Break | the IDE. Z-order: the IDE, Form2, Form1 |
| F5 | **`Form2`**. Z-order: Form2, Form1, the IDE |

**What it shows:**
- **A step from break mode doesn't bring the program forward; Continue does.** That held for F8 and Shift+F8, from an
  idle Ctrl+Break, and for the step that left the event. Continue after several steps still brought the form back.
- **With a modal form open, Continue brings the modal form forward,** with its owner directly behind it, not the
  startup form.
- The intermediate lines of the five F8s weren't read, only the foreground after each and the arrow after the last.

**Not measured:**
- a step that runs to completion without re-entering code, such as a program with no Timer;
- Ctrl+F8 and Step Out. Step Out was measured on 2026-11-18, in [the section on Step Out across idle](#step-out-across-idle-and-stepping-through-a-startup-sub-main-or-form-2026-11-18-4449-ide);
  Ctrl+F8 is still unmeasured;
- Continue when the form that was active at the break has been hidden or unloaded.

## Step Out across idle, and stepping through a startup Sub Main or form (2026-11-18, #4449, IDE)

**The questions:**
- **Step Out across idle:** what does Step Out do when the handler it leaves returns the program to idle?
- **Startup positions:** where do Step Into and Step Over stop through a startup `Sub Main` that shows a form, and through a startup form?
- **Past `Sub Main`'s end:** does a step carry into the next event, as #4270 found it does past an event handler's end?

**The rig:**
- **The IDE:** VB6.EXE (file version 6.00.9782) in the guest's console session, driven through the agent as in the first section, with keys sent by `SendKeys`.
- **Recorded after each key:** the IDE's title, the code window's current-statement bar (read from a screenshot), and each program's log.
- **Builds:** this is IDE behaviour, so there is no native or p-code build to compare.

**The four programs:**
- **A:** a form with a Timer at 700 ms. Its handler logs `tick n first`, runs `If n = 2 Then Stop`, then logs `tick n second`.
- **B:** startup `Sub Main` in Module1, which logs `main 1`, runs `Form1.Show` and logs `main 2`. Form1 logs from `Form_Load` and `Form_Activate`.
- **C:** B with a Timer at 1500 ms on the form in place of `Form_Activate`, so that an event follows `Sub Main`.
- **D:** a startup form whose `Form_Initialize` and `Form_Load` each log one line.

### Step Out across idle (program A)

| From | Key | VB6 |
|---|---|---|
| `Stop`, on tick 2 | Ctrl+Shift+F8 | The rest of the handler ran (`tick 2 second`), then **[break] at `Private Sub Timer1_Timer()` for tick 3,** before any of its statements |
| that declaration | Ctrl+Shift+F8 | Tick 3 ran whole, then [break] at the declaration again, for tick 4 |
| that declaration | F5 | [run]. The ticks went on unbroken |
| `Stop`, on tick 2 (a fresh run) | Shift+F8, twice | `Note "tick " & n & " second"`, then `End Sub` |
| the handler's `End Sub` | Shift+F8 | [break] at `Private Sub Timer1_Timer()` for tick 3 |

- **Step Out off the outermost handler carries,** like Step Into and Step Over (#4270). It arms for the next event, which breaks at its declaration.
- **A handler entered at a `Stop`,** not by a step, carries the same way.

### Through a startup `Sub Main` (programs B and C)

| From | Key | VB6 stops at |
|---|---|---|
| design mode | F8 | **`Sub Main()`, the declaration line** |
| design mode | Shift+F8 | `Sub Main()` |
| `Sub Main()` | F8 or Shift+F8 | `Note "main 1"` |
| `Note "main 1"` | Shift+F8 | `Form1.Show` |
| `Form1.Show` | F8 | **`Private Sub Form_Load()`**, in Form1's code window |
| `Private Sub Form_Load()` | F8 | `Note "load"` |
| `Note "load"` | Shift+F8 | `End Sub` of `Form_Load` |
| that `End Sub` | F8 | `Note "main 2"`, back in `Sub Main`. `Form_Activate` did not run |
| `Form1.Show` | Shift+F8 | `Note "main 2"`. Load ran without a stop |
| `Note "main 2"` | Shift+F8 | `End Sub` |
| `Sub Main`'s `End Sub` | F8 | [run], then **[break] at `Private Sub Timer1_Timer()`** before the first tick ran (C) |
| `Note "main 1"` | Ctrl+Shift+F8 | The rest of `Sub Main` ran (`main 1`, `load`, `main 2`), then **[break] at `Private Sub Timer1_Timer()`** (C) |
| `Sub Main`'s `End Sub` | Shift+F8 | **[run], and the Timer ran freely: the step did not carry** (C) |

- **Step Over past `Sub Main`'s end doesn't carry, but Step Into and Step Out do.**
  - **Step Over:** measured twice, once from a run started with Shift+F8 and once from a run started with F8 with only the last key Shift+F8. Both times the IDE went to [run] and the ticks were logged.
  - **The contrast:** Step Over past an event handler's `End Sub` carried in the same rig (program A), as #4270 found for a Click handler.
  - **No rule I would defend.** `Sub Main` has no caller in the program, while an event handler is called by the runtime's dispatch, but that is a guess, not a measurement.
- **The form never raised `Form_Activate` in program B's stepped run.**
  - It showed while the IDE held the focus.
  - With the IDE in [run] after `Sub Main` returned, bringing the form forward with `SetForegroundWindow` raised nothing either.
  - So program B, which had no other event, gave no answer on carrying. Program C's Timer answered it.
- **Unexplained:** in both Shift+F8 runs of C, three ticks were logged within about three seconds of [run], at a 1500 ms interval. The cause wasn't measured.

### Through a startup form (program D)

| From | Key | VB6 stops at |
|---|---|---|
| design mode | F8 | **`Private Sub Form_Initialize()`** |
| that declaration | Shift+F8 | `Note "init"` |
| `Note "init"` | Shift+F8 | `End Sub` of `Form_Initialize` |
| that `End Sub` | Shift+F8 | **`Private Sub Form_Load()`** |
| that declaration | Shift+F8 | `Note "load"` |

### A startup form with no `Form_Initialize`, and the events after `Load` (programs E and F, 2026-11-18)

Asked in #4449's review: the lane left a startup form without `Form_Initialize` at its old first-statement start
because no row above measured it.

**The programs:** two startup forms, each logging one line from `Form_Load`, `Form_Resize` and `Form_Activate`.
**E** has no `Form_Initialize`, and **F** has one that logs `init`.

**The keys:**
- **Step Over came from the Debug menu**, as Alt+D then O, in place of Shift+F8.
- **Why:** in a first pass, after the console agent had been restarted, one Shift+F8 sent through `SendKeys`
  stepped into `Note`, as F8 does. That pass is not counted.
- **Another key was lost** to the toolbar's tooltip, which took the focus while the mouse rested on Find. So the
  counted passes first click an empty part of the IDE's window.

| Program | From | Key | VB6 stops at | Log so far |
|---|---|---|---|---|
| E | design mode | F8 | **`Private Sub Form_Load()`** | |
| E | that declaration | Step Over | `Note "load"` | |
| E | `Note "load"` | Step Over | `End Sub` of `Form_Load` | `load` |
| E | that `End Sub` | Step Over | **`Private Sub Form_Activate()`**, with no stop in `Form_Resize` | `load`, `resize` |
| E | that declaration | Step Over, twice | `Note "activate"`, then its `End Sub` | `load`, `resize`, `activate` |
| E | that `End Sub` | Step Over | [run] | |
| F | design mode | F8 | `Private Sub Form_Initialize()` | |
| F | then | Step Over, five times | `Note "init"`, `End Sub`, `Private Sub Form_Load()`, `Note "load"`, `End Sub` | `init`, `load` |
| F | Load's `End Sub` | Step Over | **`Private Sub Form_Activate()`**, with no stop in `Form_Resize` | `init`, `load`, `resize` |
| F | that declaration | Step Over, three times | `Note "activate"`, `End Sub`, then [run] | `init`, `load`, `resize`, `activate` |

- **With no `Form_Initialize`, F8 from design mode stops at `Form_Load`'s declaration.** So a startup form's first
  stop is the declaration of its first event procedure, whichever that is.
- **Step Over off `Load`'s end runs `Form_Resize` without a stop and stops at `Form_Activate`'s declaration.**
  - **Both programs** behave the same here.
  - **The order of events is unchanged:** `Form_Resize` ran after Load and before Activate, as it does unstepped.
  - **No rule I would defend** for why Resize gets no stop while Activate does. One guess is that VB6 raises
    Resize inside the start's own Show, so a step over the start steps over it, and posts Activate as an event of
    its own. That is a guess, not a measurement.
- **Not measured here:** F8 (Step Into) off `Load`'s end, which might stop in `Form_Resize`.

### What this overturns

`docs/debugger-vb6-divergences.md` D19 records that HexIDE's start skips declarations, "as VB6 never stops on one".
VB6 stopped on a declaration at every entry measured here:
- **The start:** `Sub Main()`, or `Form_Initialize`.
- **A Step Into on a call:** `Form1.Show` into `Form_Load`.
- **From one start event to the next:** `Form_Initialize`'s end into `Form_Load`.
- **A startup form with no `Form_Initialize`:** `Form_Load`'s declaration (programs E and F).
- **The next event after a carried step:** `Timer1_Timer`.

**Not measured:**
- a breakpoint (F9), as opposed to `Stop`, at the start of the carried handler;
- a Click or other user event after `Sub Main`, rather than a Timer;
- `Sub Main` with no form;
- Step Out from a procedure called by a handler (an ordinary return, not across idle). Measured on 2026-12-22, in
  [the next section](#stepping-from-a-ctrlbreak-in-a-modal-wait-nested-modal-waits-and-an-ordinary-step-out-2026-12-22-7552-ide-sp6):
  it stops on the caller's next statement;
- Ctrl+F8.

## Stepping from a Ctrl+Break in a modal wait, nested modal waits, and an ordinary Step Out (2026-12-22, #7552, IDE, SP6)

**The questions:**
- **Stepping from a modal pause:** Ctrl+Break while a handler waits in `Show vbModal`, with no code running, breaks on
  the `Show` line, and F5 resumes the wait
  ([measured, #4708](several-forms-load-show-hide-modal-and-when-the-run-ends.md)). What do Step Into, Step Over and
  Step Out do from there?
- **Nested waits:** with one modal form over another, where does Ctrl+Break stop?
- **An ordinary Step Out,** from a procedure that a handler called: the section above listed it as not measured.

**The probe:**
- **The IDE:** VB6.EXE 6.00.9782 (SP6), in a logged-on console session, driven from inside it by a script. This is IDE
  behaviour, so there is no native or p-code build to compare.
- **The program:** a Standard EXE of three forms and a module. `Note`, in the module, appends its argument to a log. No
  form handles Activate, Unload or any other event than those shown.
  ```vb
  ' Form1, the startup form. Timer1's Interval is 5000.
  Private Sub OpenTwo()
      Note "open begin"
      Form2.Show vbModal
      Note "after show two"
      Note "open end"
  End Sub

  Private Sub Timer1_Timer()
      Timer1.Enabled = False
      Note "tick"
      OpenTwo
      Note "after OpenTwo"
      Note "tick end"
  End Sub

  Private Sub cmdLater_Click()
      Note "later first"
      Note "later second"
  End Sub

  ' Form2
  Private Sub cmdWork_Click()
      Note "work first"
      Note "work second"
  End Sub

  Private Sub cmdNest_Click()
      Note "nest begin"
      Form3.Show vbModal
      Note "after show three"
      Note "nest end"
  End Sub

  ' Form3
  Private Sub cmdDeep_Click()
      Note "deep first"
      Note "deep second"
  End Sub
  ```
- **Each case was a fresh IDE:** F5, a wait for Form2, Ctrl+Break, the step, then the same events in the same order:
  the **Work** button (in the "Work" cases), Form2 closed by its close box, and Form1's **Later** button. F5 was pressed
  at each stop.
- **The keys:** the steps came from the Debug menu's letters, because a Shift+F8 has arrived as F8 in this rig before.
  Step Out was tried from the menu and then as Ctrl+Shift+F8.
- **What was recorded** after each step and event: the IDE's title, the caret's line, a count of the current
  statement's yellow pixels to check that the caret was on it, the log, and a screenshot.

### From a break on `Form2.Show vbModal`

| Step | Then | VB6 |
|---|---|---|
| F5, the control | Work, Form2 closed, Later | never stops |
| **Step Into** | [run]; **Work** clicked | **[break] on `Private Sub cmdWork_Click()`,** the declaration line. Nothing of Work had run |
| | F5; Form2 closed, Later | no further stop |
| Step Into | [run]; **Form2 closed,** with no handler to run | **[break] on `Note "after show two"`** |
| **Step Over** | [run]; Work clicked | no stop: both of Work's statements ran |
| | Form2 closed | **[break] on `Note "after show two"`** |
| Step Over | [run]; Form2 closed | [break] on `Note "after show two"` |
| **Step Out,** by the menu, then by its key | | **nothing: still [break] on `Form2.Show vbModal`.** The program didn't resume |
| | F5; Work, Form2 closed, Later | never stops, so no step was left armed |

**The Debug menu at that break,** read once: Step Into, Step Over, Run To Cursor, Add Watch, Quick Watch and the two
breakpoint commands were enabled. **Step Out was greyed,** with Edit Watch, Set Next Statement and Show Next Statement.

**Reaching the same line by stepping,** with no Ctrl+Break in the wait, gives the same answers:

| Step, from an ordinary step's stop on `Form2.Show vbModal` | Then | VB6 |
|---|---|---|
| Step Into | Work clicked | [break] on `Private Sub cmdWork_Click()` |
| Step Over | Work clicked, then Form2 closed | no stop in Work, then [break] on `Note "after show two"` |

### With Form3 modal over Form2

| Step | VB6 |
|---|---|
| Ctrl+Break | **[break] on `Form3.Show vbModal`,** in Form2's code: the innermost `Show` |
| View > Call Stack | `Modal7552.Form2.cmdNest_Click`, `[<Non-Basic Code>]`, `Modal7552.Form1.OpenTwo`, `Modal7552.Form1.Timer1_Timer` |
| F5, then Ctrl+Break again | the same line again |
| F5, Form3 closed, then Ctrl+Break | **[break] on `Form2.Show vbModal`,** in Form1's code. The Call Stack is `OpenTwo` and `Timer1_Timer` |
| Step Over from the first of those breaks, **Deep** clicked, Form3 closed | no stop in Deep, then [break] on `Note "after show three"` |

### An ordinary Step Out

Stepping into `Note "tick"` stopped on `Public Sub Note(ByVal s As String)`. Step Out from there ran the rest of `Note`
and **stopped on `OpenTwo`, the caller's next statement.** The menu and Ctrl+Shift+F8 gave the same stop, in a run each.

**Readings:**
- **Step Into in a modal wait stops at whichever comes first:** the next event handler's declaration, as from an idle
  break, or the statement after the `Show`.
- **Step Over treats the whole wait as one statement.** Handlers that run during it don't stop it.
- **Step Out isn't offered.** The stopped procedure is inside a call that hasn't returned.
- **Into's and Over's answers don't come from the Ctrl+Break:** a step that starts on the `Show` line in the ordinary
  way does the same.
- **In nested waits, the innermost `Show` is the current statement,** and the outer one is after the inner form has gone.

**What was overturned:** the expectation that Step Out would wait for `Show` to return and stop in the caller, as it
does from any other line; and that Step Into would stop on a handler's first statement, as a plain "next statement
executed" rule gives.

**In HexIDE,** run with the same program on 2026-12-22, Step Into stops on the handler's first statement, and Step Out is taken:
the program resumes. Read from the code and not run: Step Out then stops in the caller, and Step Over and the nested stops match
VB6 (#7552, D42 in `docs/debugger-vb6-divergences.md`).

**Not measured:**
- Step Into from a nested break, and Run To Cursor from any modal break;
- Step Out from an ordinary stop on the `Show` line, before the `Show` has run;
- a Timer's tick, rather than a click, as the first event after Step Into;
- a step off the end of a handler that ran during the wait;
- whether Set Next Statement and Show Next Statement are greyed only at a modal break. The menu was read with the caret
  already on the current line, and wasn't read at an ordinary stop.
