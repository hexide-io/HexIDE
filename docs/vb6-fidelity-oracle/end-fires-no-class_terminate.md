## `End` fires no `Class_Terminate` (interpreter-debugger reset)

Verified: a module-level object held live, then `End` — the class's `Class_Terminate` does **not** run (output is
`BEFORE-END` only; no `TERMINATE-FIRED`). VB6 `End` terminates abruptly and invokes **no** `Terminate` (nor
`Unload`/`QueryUnload`). So the debugger's reset ("Stop") must unwind the walk **without** firing `Class_Terminate`
— the interpreter suppresses it via an aborting-guard on `FireTerminate` while `IDebugGate.IsAborting` is set.

### `End` itself, from three places (2026-10-12, #775)

The section above measured one object at module level, and stated the form events without measuring them. Three
probes now cover both. Each is a Standard EXE with a `Class1` whose `Class_Terminate` logs, and forms whose
`QueryUnload`, `Unload` and `Terminate` log. Every log line is written by opening, appending and closing the file,
so nothing waits in a buffer that `End` could discard. Real `vb6.exe` 6.00.8176 (the original release), run in session 0.

| Probe | Log |
|---|---|
| `Form1_Load` creates objects at module and form level and shows `Form2`; a 300 ms Timer creates a local object, logs `tick`, then `End`, then logs `after End` | `Form1_Load`, `Form2_Load`, `tick` |
| `End` inside `Form1_Load`, with a module-level and a local object live, then logs `after End` | `Form1_Load` |
| `Sub Main` creates a module-level and a local object, shows `Form1`, then `End`, then logs `after End` | `Main`, `Form1_Load` |

In every case the exe exited with code 0, and **nothing else was logged**:
- no line after `End`;
- no `QueryUnload`, `Unload` or `Terminate` from either form;
- no `Class_Terminate` for the module-level, the form-level or the local object.

So `End` is the same wherever it is reached, and it is not an unload. HexIDE's `End` (#775) stops the program at
the statement, suppresses `Class_Terminate` through its own `Ending` flag (which also works with no debugger
attached), and in the IDE ends the run as the End command does, reporting nothing.

### When a Sub Main program returns: the order objects terminate in (2026-11-16, #1490)

**The question.** `End` fires no Terminate, as above. A program that ends by returning from Sub Main terminates what it still
holds (#1490). In what order?

**The probe.** A Sub Main program ends by returning. Each object of class `C1` appends `term <name>` from its `Class_Terminate`, and Form1's `Form_Terminate` does the same. Setup makes them in this order, then returns:

| Made | Object | Held by |
|---|---|---|
| 1 | `Module1.x` | a local, then stored in Module1's `x` only after #8 |
| 2 | `Module1.b` | Module1's `b`, declared second |
| 3 | `Module1.a` | Module1's `a`, declared first |
| 4 | `ModB.qb` | ModB's private variable |
| 5 | `ModA.pa` | ModA's **Public** variable, set from Module1 |
| 6 | `ModA.qa` | ModA's private variable |
| 7 | `ModB.pb` | ModB's Public variable, set from Module1 |
| 8 | `Static s` | a Static in a Module1 Sub |
| then | Form1 | `Load Form1`, then `Unload Form1`, so the default instance stays |

**The order it ended in:** Static s (8), ModB.pb (7), ModA.qa (6), ModA.pa (5), ModB.qb (4), Module1.a (3), Module1.b (2), Module1.x (1), and then Form1.

**The rule: objects terminate in reverse order of creation, and the form's default instance after all of them.**
- **Neither module nor the project's listing matters.** The run was repeated with ModA and ModB swapped in the `.vbp`, with the same order.
- **Neither declaration order nor kind of variable matters:** module-level, Public, private or Static.
- **What isn't a candidate rule:** reverse order of assignment into the variables. `Module1.x` was made first but stored last, and it terminated last.

Built native and p-code, each with the modules in both listing orders. All four runs ended identically.

### Closing the IDE with a program running ends the program as `End` does (2026-12-12, #5665)

**The question.** In VB6's IDE, with a program running, what happens to the program when the IDE closes, through File >
Exit or through the main window's close box? #5665 needs this: HexIDE hides its window there and leaves the program
running.
- Does VB6 ask before ending the program?
- Does a Cancel keep the program running?
- Do the program's forms get `QueryUnload` and `Unload`, as when a form is closed, or nothing, as with `End`?

**The probe.**
- **The program:** a Standard EXE whose only form, captioned `Probe5665`, logs `Load`, `QueryUnload` with its
  `UnloadMode`, `Unload` and `Terminate`. Each line is written by opening, appending and closing `events.txt` beside
  the project.
- **The run:** F5 in the IDE, so p-code, then an action.
- **Readback:** the IDE's windows, any dialog's text and buttons, whether `vb6.exe` was still running afterwards, and
  its exit code.
- **The version:** real `vb6.exe` 6.00.9782 (SP6) on Windows 10.

| Row | Action, with the program running | The IDE | `events.txt` |
|---|---|---|---|
| Control | The program's form closed by its own close box | Back to `[design]` | `Load`, `QueryUnload 0`, `Unload`, `Terminate` |
| 1 | File > Exit, no unsaved changes | Exited at once, code 0, no dialog | `Load` |
| 2 | The main window's close box, no unsaved changes | Exited at once, code 0, no dialog | `Load` |
| 3 | File > Exit, with `Cancel = True` in `QueryUnload` | Exited at once, code 0, no dialog | `Load` |
| 4 | File > Exit with an unsaved edit, then Cancel | Program ended, then `Save changes to the following files?` (Yes, No, Cancel); Cancel left the IDE in `[design]` | `Load` |
| 5 | File > Exit with an unsaved edit, then No | As row 4, then exited, code 0 | `Load` |

**What it shows:**
- **Closing the IDE ends the program as `End` does,** with no `QueryUnload`, `Unload` or `Terminate`. The control row
  shows the log does record an unload when one happens.
- **VB6 doesn't ask before ending the program.** Row 3 rules out a quieter reading, that the program was unloaded and
  could refuse: `QueryUnload` never ran, so its `Cancel` never mattered.
- **The only prompt is the save prompt, and the program has already ended when it shows.** In rows 4 and 5 the IDE's
  title already read `[design]`, and the program's form was gone, while the dialog was up.
- **So Cancel there keeps the IDE, not the program.**

**What was overturned.** The obvious guess, and ours, was that closing the IDE unloads the program's forms, with
`QueryUnload` able to cancel it, as Windows ending a session does. It doesn't.

**Not measured:**
- a class instance's `Class_Terminate` (the probe has no class);
- the IDE closed while the program is in break mode;
- more than one form;
- Yes at the save prompt.

### A program that starts with a form, and an undeclared local (2026-12-23, #8017, #8014, `/make`, native and p-code, SP6)

**The questions.** #1490 above measured a program that ends as `Sub Main` returns. What of one that starts with a form? And does a
local that was never declared release its object?

**The first probe.** The startup form's `Form_Load` calls a module's Sub, which makes a `Static` object, then one in the module's
Private variable, then one in its Public variable. `Form_Load` then makes one in the form's Private variable. A Timer runs
`Unload Me`. Both builds logged the same.

| | The log |
|---|---|
| 1 | `Form_Unload` |
| 2 | the form's Private object, made last |
| 3 | the module's Public object |
| 4 | the module's Private object |
| 5 | the `Static` object, made first |
| 6 | `Form_Terminate` |

**So the rule is #1490's:** reverse order of creation, and the form after all of them. The form's own variables aren't special.

**The second probe.** `Sub Use()` runs `Set o = New K`, and its caller logs `after`:

| `o` in `Use` | The log |
|---|---|
| undeclared | gone, after |
| `Dim o` | gone, after |

**Seven more programs, for the same rules.** In each, `K`'s `Class_Terminate` logs its tag. Both builds logged the same.

| When | VB6's order |
|---|---|
| a Sub ends, its undeclared `a` and `b` each holding an object | `a`, `b` |
| undeclared `u1`, `u2`, and `Dim d1, d2 As K`, set in the order u1, d1, u2, d2 | `u2`, `d1`, `d2`, `u1` |
| a Sub with an undeclared object left by `Exit Sub`, or by an error its caller handles | gone before the caller's next statement |
| `Takes u`, `u` undeclared, set in the callee | at the end of the Sub that calls `Takes` |
| `w = v`, `v` an array of two objects and `w` undeclared; or an undeclared Collection of two | the first item, then the second, at the Sub's end |
| `Set u = Nothing`, `u = 5`, or another object set over it | at once |
| an undeclared object in `Sub Main` | after `Main`'s last statement |
| an object that refers to itself | as the program ends |
| `Unload held`, then `Set held = Nothing`, `held` a `New Form2`, the program still running | `Form_Unload`, `Form_Terminate`, then the form's Private object |
| a form-started program ends: a Public variable, a `Static`, a Private, `arr(1)`, `arr(0)`, a Collection's two items and an `As New`, made in that order | `Form_Unload`, then those in reverse, the second Collection item before the first, then `Form_Terminate` |
| the same with two forms, both unloaded | every class object, whichever form holds it, then `Form1_Terminate`, `Form2_Terminate` |
| `Sub Main` shows a form and returns; the form unloads later | `Main`'s own local as it returns, the rest as above |
| that ending, where `Class_Terminate` reads the module's Public variable | it still holds its object, even after that object's own `Class_Terminate` has run |
| `End` in a Timer | nothing |

- **The forms come last only at the program's end.** A form released while the program runs terminates before what it holds.
- **The second row resisted explanation.** Two undeclared variables alone go in order. With declared ones between them, the later went
  first. No rule here would predict that.

HexIDE released nothing held by an undeclared variable, in any of these rows but the reassigned ones ([#8014](https://github.com/hexide-io/HexIDE/issues/8014)). When a program
that starts with a form ended, it left the modules' objects without a `Class_Terminate`, and it terminated a form's own objects after
`Form_Terminate` ([#8017](https://github.com/hexide-io/HexIDE/issues/8017)).
