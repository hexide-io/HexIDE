## A form's Resize, Activate and Deactivate (2026-10-23, #994)

**The question.** When a running form raises Resize, Activate and Deactivate:
- on its first show, and when it's loaded without being shown;
- when it's shown again after Hide, and loaded again after Unload;
- when the program's active form changes, by Show, SetFocus, Hide, Unload or a click;
- when the program loses and regains activation to another application.

The lifecycle rows above give the order on show, `Form_Initialize`, `Form_Load`, `Form_Resize`, `Form_Activate`, for
one form. These rows give the rest.

**The probe.** Three projects, each built native and p-code with `/make` in session 0. Each EXE then ran in the
guest's interactive console through the console agent, since Activate and focus need a desktop. Every form logs every
event to a file with `Timer`'s time:
- Initialize, Load, Resize with its `ScaleWidth`, `ScaleHeight`, `WindowState` and `Visible`;
- Activate, Deactivate and Paint;
- GotFocus and LostFocus, for the form and its TextBox;
- QueryUnload, Unload and Terminate.

Form1, the startup form, steps through a script on a 600 ms Timer and logs each step before and after. The driver gives
the probe the foreground as it starts. When the probe logs "app switch window", the driver activates a Notepad it
started, then comes back:
- **Run 1:** by `AppActivate` of the probe's process;
- **Runs 3a and 3b:** by a real mouse click on Form1, then on Form2, with Notepad moved clear of both forms.

Native and p-code agreed line for line in every run.

**Run 1, the first show and the size.** Form3's Load sets its own Width and Height. Form4 is fixed-border with no
controls. Form5 is shown modal and unloads itself on its own Timer.

| Step | Log |
|---|---|
| start | `Form1 initialize`, `Form1 load 3600x2400 ws0 visFalse`, `Form1 resize 3600x2400 ws0 visTrue`, `Form1 activate`, `Form1 Text1 gotfocus`, `Form1 paint` |
| `Load Form2` | `Form2 initialize`, `Form2 load`, then the step's after: no Resize |
| `Form2.Show` | `Form2 resize ... visTrue`, the step's after, then `Form1 Text1 lostfocus`, `Form1 deactivate`, `Form2 activate`, `Form2 Text1 gotfocus`, `Form2 paint` |
| `Me.SetFocus`, from Form1's Timer | the step's after, then `Form2 Text1 lostfocus`, `Form2 deactivate`, `Form1 activate`, `Form1 Text1 gotfocus` |
| `Form2.Hide`, Form2 not active | nothing |
| `Form2.Show`, after the Hide | the step's after, then Form1's LostFocus and Deactivate, Form2's Activate, GotFocus and Paint: **no Resize** |
| `Unload Form2`, Form2 active | `Form2 queryunload 1`, `Form2 unload`, the step's after, then `Form1 activate`, `Form1 Text1 gotfocus`: **no Deactivate for Form2** |
| `Form2.Show`, after the Unload | `Form2 load` (no Initialize), `Form2 resize`, the step's after, then the activation |
| `Form3.Show`, whose Load sets `Width = 6000` and `Height = 4000` | `Form3 initialize`, `Form3 load 3600x2400`, **`Form3 resize 5760x2400 visFalse`**, the line after the Width, **`Form3 resize 5760x3420 visFalse`**, the line after the Height, `load end`, **`Form3 resize 5760x3420 visTrue`**, the step's after, then the activation |
| `Form4.Show`, fixed-border, no controls | `Form4 resize 3600x2400`, the step's after, then Form1's LostFocus and Deactivate, `Form4 activate`, **`Form4 form gotfocus`**, `Form4 paint` |
| `Me.WindowState = vbMinimized` | `Form1 resize 0x0 ws1 visTrue`, then the step's after |
| `Me.WindowState = vbNormal` | `Form1 resize 3600x2400 ws0`, the step's after, `Form1 paint` |
| `Me.Width = Me.Width + 300` | `Form1 resize 3900x2400 ws0`, the step's after, `Form1 paint` |
| `Me.Move Me.Left, Me.Top, Me.Width, Me.Height` | nothing |
| `Form5.Show vbModal` | `Form5 initialize`, `load`, `resize`, then Form1's LostFocus and Deactivate, `Form5 activate`, GotFocus, Paint; at Form5's Timer `queryunload 1`, `unload`, the step's after, then `Form1 activate`, `Form1 Text1 gotfocus` |
| Notepad activated, then the probe by `AppActivate` | nothing |
| `Unload Me`, at the end | Form1's QueryUnload, Unload and Terminate, then every other form's Terminate, in the order they were made |

**Run 2, hiding.**

| Step | Log |
|---|---|
| `Form2.Hide`, Form2 active | the step's after, then `Form2 Text1 lostfocus`, `Form2 deactivate`, `Form1 activate`, `Form1 Text1 gotfocus` |
| `Me.Hide`, Form1 not active | nothing |
| `Me.Show`, after that | the step's after, then Form2's LostFocus and Deactivate, Form1's Activate, GotFocus and Paint: no Resize |
| `Me.Hide`, Form1 active | the step's after, then Form1's LostFocus and Deactivate, Form2's Activate and GotFocus |
| `Form2.Visible = False`, then `Form2.Visible = True` | as `Hide` and `Show`: nothing for the inactive form hidden, and the activation when it shows |
| Notepad, then `AppActivate` of the probe, then `Unload Form2`, Form2 active | nothing at the switch; QueryUnload and Unload at the Unload, then nothing |

**Runs 3a and 3b, coming back by a click.** Form2 is shown, and so active, before the switch to Notepad.

| Back by | Log |
|---|---|
| a click on Form1 (p-code) | `Form2 Text1 lostfocus`, `Form2 deactivate`, `Form1 activate`, `Form1 Text1 gotfocus` |
| a click on Form1 (native) | nothing. The driver's own `AppActivate`, as the probe started, had already brought Form1 forward after Form2's Show: the log has Form2's Deactivate and Form1's Activate there. So Form1 was the active form when the program was left |
| a click on Form2, the active form | nothing |

What these show:
- **Resize comes once as a form is first shown after Load**, inside `Show`, before it returns, with `Visible` already
  True. `Load` alone raises none. A form shown again after `Hide` raises none, and one loaded again after `Unload`
  raises it again.
- **While the form is hidden, Resize is raised for each change of its size**, inside the statement: Form3's Load raised
  two, then the show raised a third at the same size.
- **After the show, Resize is raised for each change of size or state**, inside the statement that made it, and not for
  a `Move` to the size the form has. Minimized, the form reads 0 by 0 with WindowState 1.
- **Activate and Deactivate come after the statement that activated the form has returned**, as messages Windows
  posts. The order is the old form's control's LostFocus, the old form's Deactivate, the new form's Activate, then the
  new form's control's GotFocus. A form with no control to take the focus is given its own GotFocus after its Activate.
- **A form hidden while active is given Deactivate. One unloaded while active is not.** The form Windows activates next
  is given Activate.
- **Leaving for another application raises nothing, and nor does coming back to the form that was active.** Coming
  back to another of the program's forms raises the pair, as a switch inside the program does. So VB6 tracks which of
  its forms was last activated, and raises the pair only when that changes.
- **What looked like an exception, and was not.** In run 2, `Unload Form2` after the switch raised no Activate for
  Form1, where run 1's did. Windows activated Notepad, which lay under Form2, so no form of the program was activated.

### The active form hidden by `Visible`, and the last visible form hidden and shown (2026-11-14, #3936)

**The question.** Run 2 hid Form2 with `Visible = False` only while it was inactive. What does `Visible = False` do to the
*active* form? And what is raised when the program's only visible form is hidden and shown again?

**The probe.** VB6 SP6, built native and p-code with `/make` in session 0, and run in the guest's interactive console
through the console agent. Native code and p-code logged the same lines. There were two forms:
- Form1, with Text1, Text2 and the 600 ms Timer;
- Form2, with Text3 and Text4.

Each form logs Activate, Deactivate, its own GotFocus and LostFocus, Resize, and its TextBoxes' GotFocus and LostFocus.
The tick after each step reads `Screen.ActiveForm`, `Screen.ActiveControl`, and each form's `ActiveControl`. The driver
gave the probe the foreground as it started.

| Step | Log | The read on the next tick |
|---|---|---|
| `Text2.SetFocus`, `Form2.Show`, `Form2.Text4.SetFocus`, a step a tick | as run 1's, with Form2's Text3 gotfocus at the Show | Screen Form2, Text4; Form1's ActiveControl Text2, Form2's Text4 |
| `Form2.Visible = False`, Form2 active, Form1 shown | the step's after, then `Form2 Text4 lostfocus`, `Form2 deactivate`, `Form1 activate`, `Form1 Text2 gotfocus` | Screen Form1, Text2 |
| `Form2.Visible = True` | the step's after, then `Form1 Text2 lostfocus`, `Form1 deactivate`, `Form2 activate`, **`Form2 Text4 gotfocus`** | Screen Form2, Text4 |
| `Form2.Hide`, Form2 active | the step's after, then the same four lines as `Visible = False` | Screen Form1, Text2 |
| `Me.Hide`, Form1 the only visible form and active | the step's after, then **nothing** | **Screen Form1, Text2**; Form1 not visible |
| `Me.Show` | the step's after, then **nothing**: no Activate, no GotFocus, no Resize | Screen Form1, Text2 |
| `Me.Visible = False`, then on a later tick `Me.Visible = True` | as `Me.Hide` and `Me.Show`: nothing | Screen Form1, Text2, after each |

**Readings:**
- **`Visible = False` on the active form is `Hide`.** Its control loses the focus, the form is deactivated, and the form
  activated next gets its own control back. `Visible = True` is `Show`, and a form shown again gets its own control back:
  Text4, not Text3, its first.
- **Hiding the program's last visible form raises nothing, and nor does showing it again.** There's no LostFocus or
  Deactivate at the hide, and no Activate or GotFocus at the show. `Screen.ActiveForm` and `Screen.ActiveControl` read the
  form and its control throughout, hidden or shown.
- **This fits the rule above:** VB6 raises the pair only when the form it last activated changes, and here it never did.

**Not measured:** `Unload` of the last visible form, and a third form waiting behind the one hidden.

### `Visible` while another form is modal, against `Show` and `Hide` (2026-11-16, #3936)

**The question.** #822 measured `Show` and `Hide` raising 401 and 402 while a form is modal. Does setting a form's
`Visible` raise them too? And does a modal form's own `Visible = False` end its modal loop, as `Hide` does?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, which logged the same lines.
- **The setup:** a Sub Main project ran `Form1.Show`, `Load Form2`, then `Form3.Show vbModal`.
- **The test:** Form3's first `Activate` ran each statement under `On Error Resume Next`, logging `Err.Number` and the
  forms' `Visible`. One build set `Visible` and the other called the methods.
- **The modal loop:** a 2-second Timer on Form3, enabled just before its own statement, would have shown a modal loop
  still running. It never fired.

| Statement, run from modal Form3 | vb6.exe | on the console (2026-11-18) |
|---|---|---|
| `Form2.Visible = True`, Form2 loaded and hidden | **401**, and Form2 stays hidden | the same |
| `Form2.Show` | 401, and Form2 stays hidden | the same |
| `Form1.Visible = False`, Form1 shown | **no error, and Form1 is hidden** | the same |
| `Form1.Hide` | **402, and Form1 is hidden anyway** | 402, and **Form1 stays shown** |
| `Me.Visible = False` | no error. **The modal loop ends**: `Show vbModal` returns, and Form3 stays loaded, hidden | the same |
| `Me.Hide` | the same: no error, and the loop ends | the same |

**Readings:**
- **`Visible = True` on another form raises `Show`'s 401** while a form is modal.
- **`Visible = False` doesn't raise `Hide`'s 402.** Both hide the form, so only `Hide` reports the error.
- **`Hide`'s 402 comes after the form is hidden.** The obvious reading, that the error leaves the form as it was, is
  wrong.
- **A modal form's own `Visible = False` ends its modal loop,** as `Hide` does, and leaves the form loaded.

**Re-run on the console (2026-11-18, #4744): `Hide`'s 402 leaves the form shown.** This probe doesn't say where it
ran. Rebuilt from its description, it ran on the guest's console in the IDE (`/runexit`), p-code and native, which
agree, and again in session 0. Every row matched on the console except `Form1.Hide`, which raised 402 and left Form1
shown, `Visible` True and `IsWindowVisible` 1. In session 0 every form read `Visible` False before each statement as
well as after it, so the row above is what session 0 gives, and the second and third readings describe session 0. On
the console `Visible = False` hides a modeless form with no error, and `Hide` raises 402 and changes nothing. The
several-forms page's *A form displayed, and a form behind a modal one, re-measured on the console* has the same
result from two more probes.

### In HexIDE (#994)

**Resize.** A form's context raises it when its window first becomes visible since the form loaded, and after that
only when a size setter or the window reports a size or state that differs from the one Resize was last raised for.
Since #1570, Width and Height setters report the requested extent immediately, even during Load while hidden;
the subsequent layout report finds the same extent and raises nothing. WindowState changes on a shown form
use the same comparison. Before #1570, hidden assignments raised nothing, and the headless probe
`Debug.Print "wider": Me.Width = Me.Width + 450: Debug.Print "after"` printed `wider`, `after`, then Resize.
The window system reports a size more often than it changes one: at 150% scaling a desktop startup form raised three Resizes, and
headless two. The size is compared in whole device pixels: a form 4000 twips wide is 266.67 units, which the window
laid out again at 267 on a later show. Until the window system has sized a window, its size is the `Width` and `Height`
it is being shown at. Before that, `ClientSize` is still the platform's default, 1024 by 768 headless.

**Activate and Deactivate.** The program records the form Activate was last raised for. When one of its windows is
activated, it raises Deactivate on that form, if it's still loaded, and Activate on the new one, both posted. A
window's deactivation is never reported, so a switch to another application and back raises nothing. A form that
unloads stops being the active one, so it's given no Deactivate. A window a modal form holds isn't reported, as Windows
doesn't activate a disabled one. Posting matters on the desktop only: Win32 activates the window inside the Show, and
with the posting removed the pair ran there, before the statement after the Show. Headless, the activation comes after
the handler either way, so no headless test can tell.

**GotFocus and LostFocus around them (#3932).** A switch raises the old form's control's LostFocus before its
Deactivate, and the new form's control's GotFocus after its Activate, all four posted with the pair, as measured above.
A control's GotFocus that the window system reports before the activation waits for it. Focus moving between the
controls of one form raises the two events where it moves, and so does hiding or disabling the focused control. Hiding
the active form activates the form active before it, without waiting for the window system (#3920). Live on Windows,
a three-form program logged the measured order after the statement for `Show`, a form shown again, and `Hide` with
one form left and with two; a `SetFocus` to another form is pinned headless (`FormSwitchOrderTests`). Hiding the last
visible form and showing it again raised nothing, as measured.

**Live, on the desktop at 150% scaling.** A two-form program logged, in order:
- `f1 initialize`, `f1 load`, `f1 resize 5400x4200 ws0`, `f1 activate`;
- Show2: `f2 initialize`, `f2 load`, `f2 resize 3000x1500 ws0`, the line after the Show, `f1 deactivate`, `f2 activate`;
- Hide2, with Form2 active: `f2 deactivate`, `f1 activate`, Windows having activated Form1;
- Form2's own Unload button: `f2 unload`, `f1 activate`;
- Wider: one `f1 resize 5700x4200 ws0`;
- the same width set again: nothing.

**A form's `Move`** stopped the program, refused as not implemented. It runs since #1569, which measured it: [A form's
Move](a-forms-move.md#a-forms-move-2026-10-26-1569).

**Since #3936,** `Visible = False` and `Unload` of the active form hand activation on as `Hide` does, with no
Deactivate for a form that unloads, and the last visible form hidden and shown again keeps its control, as measured
above. **Left to its own issue:** Paint (#991).

**Not measured:** a form whose `.frm` starts it maximized or minimized. HexIDE raises the show's Resize at the size
the form was designed at, and another when the window takes its maximized size.

### Minimised, maximised and restored, on five border styles (2026-12-22, #8008, `/make`, native and p-code, SP6)

**The question.** What do `Width`, `Height`, `ScaleWidth` and `ScaleHeight` read inside the Resize of each change of state?
(hexide-docs, sitting 9, the Win10 console, a 1024 x 768 screen. Fixed Single, Sizable, None and Sizable ToolWindow, and Sizable
with a menu. Every form had been made 6000 wide first.)

| | Resizes | WindowState | Size | Scale |
|---|---|---|---|---|
| Sizable, first Show | one | 0 | 5235 x 3585 | 4995 x 3000 |
| `Width = 6000` | one | 0 | 6000 x 3585 | 5760 x 3000 |
| **`WindowState = 1`** | one | 1 | **2400 x 420** | **0 x 0** |
| `WindowState = 0` | one | 0 | 6000 x 3585 | 5760 x 3000 |
| `WindowState = 2`, a Fixed Single form | one | 2 | 15450 x 11010 | 15360 x 10575 |
| `Hide`, then `Show` | none | 0 | 6000 x 3585 | 5760 x 3000 |

- **Every style read 2400 x 420 and 0 x 0 while minimised,** and got its own size back.

### A form shown or hidden inside its own Load (2026-12-23, #8066, `/make`, native and p-code, SP6)

**The question.** `Me.Hide` in the startup form's `Form_Load`: does the form come up when Load ends? And what do `Me.Show` in Load, a second form
and a Timer do there?

Each program is a project of two forms that log their events. "S" is what Form1's Timer read once the start was over, `Visible` and
`IsWindowVisible` alike, and `Form1.Show` came next. Native and p-code logged the same lines. The guest's console, each program once.

**The startup form:**

| `Form_Load` runs | Logged from Load on | S |
|---|---|---|
| nothing | Load ends, Resize, Activate | shown |
| `Me.Hide`, or `Me.Visible = False` | Load ends | **hidden** |
| `Me.Hide` ⏎ `DoEvents` | Load ends | hidden |
| nothing, with `Me.Hide` in `Form_Initialize` | Load ends | hidden |
| `Me.WindowState = vbMinimized` ⏎ `Me.Hide` | Load ends | hidden |
| `Me.Show` ⏎ `Me.Hide`, or `Me.Visible = True` ⏎ `Me.Visible = False` | Resize, Load ends, **Activate** | hidden |
| `Me.Hide` ⏎ `Me.Show` | Resize, Load ends, Activate | shown |
| `Form2.Show` ⏎ `Me.Hide`, or the other way round | Form2's Load and Resize, Form1's Load ends, Form2's Activate | hidden, with Form2 on the screen |
| `Me.Hide` ⏎ `Form2.Show vbModal`, and Form2 hides itself later | Form2's Load, Resize and Activate, the line after the modal Show, Load ends | hidden |
| `Me.Show vbModal`, and its Timer hides it | Resize, Activate, the line after the modal Show, Load ends | hidden |
| `Me.Hide`, in an MDI form | Load ends | hidden |

- **What code did last is what counts.** `Form1.Show` from the Timer then raised Resize inside the Show and Activate after it, for a form not
  shown before.
- **Only the startup form.** `Form2.Show`, `Form2.Show vbModal` and `Form2.Visible = True` load Form2 and then show it, though its Load ran
  `Me.Hide` or `Me.Visible = False`. After `Load Form2`, it's hidden until its Show.

**`Me.Show` inside Load raises Resize there, and nothing else.** Form1 holds Text1 and Text2:

| After `Me.Show` in `Form_Load` | Logged |
|---|---|
| `Text2.SetFocus` | "set", active control Text2, Load ends, Activate, Text1 GotFocus, Text1 LostFocus, Text2 GotFocus |
| `Text1.SetFocus`, `Me.SetFocus`, `Me.Refresh`, or nothing | Load ends, Activate, Text1 GotFocus. `Me.ActiveControl` is Text1 and `Screen.ActiveForm` is Form1 before that |
| `DoEvents` | Activate, Text1 GotFocus, then the line after the `DoEvents`, Load ends |
| `Form2.Show` | Form2's Load and Resize, "back", Load ends, Form1's Activate, Text1 GotFocus and LostFocus, Deactivate, Form2's Activate and GotFocus |

Form2 doing the same in its own Load, shown from Form1's Timer, raises them when the Timer's handler returns, after Form1's LostFocus and
Deactivate.

**This corrects #2436's row,** which had the three events inside `Form_Load`. That probe didn't log where Load ended.

**A Timer needs its form loaded, not shown.** Interval 100:

| | Ticks |
|---|---|
| `Do Until n >= 3: DoEvents: Loop` in the startup form's own Load | three, inside Load, `Visible` False |
| the same after `Me.Hide` | the same |
| `Load Form2`, never shown | more than three by the `Unload Form2` 1.2 s later. Whether one can come after it wasn't logged |
| `Form2.Show` ⏎ `Form2.Hide` | the same |

**In HexIDE, before #8066:** a startup form came up whatever Load had done, `Me.Show` in Load ran Activate and GotFocus inside the Show, and a
Timer waited for its form's first Show.
