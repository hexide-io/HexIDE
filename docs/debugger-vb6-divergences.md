# Interpreter debugger — known divergences from VB6

A **living catalogue** of where HexIDE's native interpreter debugger (and its Edit-and-Continue affordance)
deliberately or knowingly diverges from real VB6's debugger/IDE behaviour. Add a row here the moment a divergence
is found — during implementation, review, or live verification — so it's tracked instead of forgotten.

**Scope / sibling docs.** This doc is about *debugger and IDE-during-debug* behaviour. Two neighbours own other
lanes: runtime *language* feature gaps (missing statements/intrinsics) live in [`interpreter-gaps.md`](interpreter-gaps.md);
verified runtime *semantics* (numeric types, errors, coercions — checked against `vb6.exe`) live in
[`vb6-fidelity-oracle/README.md`](vb6-fidelity-oracle/README.md); MCP dev-server tooling gaps live in
[`mcp-server-gaps.md`](mcp-server-gaps.md). The debugger's design + phase status is in
[`../openspec/specs/interpreter-debugger/spec.md`](../openspec/specs/interpreter-debugger/spec.md).

**Why these exist.** The interpreter is one engine among peers, behind the same seams as any other. It approximates
VB6 only in when and how an error surfaces, never in a value, so each entry here is a place where its debugger
knowingly differs from VB6's, by decision or for now. Some are refinements we may take. Format: **What → VB6 →
HexIDE → Why → Status**.

---

## Desktop foreground after Continue

### D33. Continue restores the window active at Ctrl+Break — fixed
- **VB6:** F5 restores the form active at the break, including a modal form with its owner behind it.
  F8 and Shift+F8 leave the IDE in front; F5 after those steps still restores the same form
  ([SP6 measurements, 2026-11-17](vb6-fidelity-oracle/break-on-an-idle-program-and-a-step-off-an-event-handler.md#which-window-comes-to-the-front-continue-a-step-and-a-modal-form-2026-11-17-4262-ide)).
- **HexIDE:** remembers the active program window before the Pause notification raises the IDE, and
  `ContinueProject` requests its activation once if still visible. Steps retain that window without activating it;
  ending or starting a run forgets it. Breakpoint and `Stop` continuations and external debugging are unchanged.
- **Status:** **fixed** (#4262), with headless platform activation-request tests, and checked live on Windows (hexide-mcp,
  2026-11-18, the oracle's project and steps, reading `GetForegroundWindow`). The foreground matched VB6 at every step:
  Run, a real Ctrl+Break, F8 (read after the first and the sixth), F5, Ctrl+Break then Shift+F8, and F5 with modal
  Form2 open. With Form2 open, though, F5 left Form1 behind the IDE: D36. Hidden/unloaded windows, Ctrl+F8, Step Out,
  and steps completing without re-entering code remain unmeasured.

### D36. Bringing program forms back on F5 depends on the window system (#4667)
- **VB6:** F5 brings every program form back above the IDE, with the modal form's owner directly beneath it,
  without new Activate or Deactivate events ([SP6 rows a, c and d](https://github.com/hexide-io/HexIDE/issues/4667),
  oracle PR [#4665](https://github.com/hexide-io/HexIDE/pull/4665)).
- **HexIDE:** Continue raises the shown, non-minimised forms in activation order without activating them, then
  activates the paused form as before. Windows uses `SetWindowPos` with `SWP_NOACTIVATE`, macOS `orderFront:`,
  and X11 `XRaiseWindow` on a separate display connection. Modal ownership (#4618) keeps the owner beneath it.
  Headless tests check the raise order, the exclusions and the unchanged event log. Checked live on Windows
  (hexide-mcp, 2026-11-18, Win10 VM, row c's three forms): after a real Ctrl+Break and F5 the windows were Form2 (owned
  by Form3), Form3, Form1, the IDE, as VB6's are. macOS and X11 are unchecked.
- **Platform limits:** Wayland offers no client-requested raise, so other forms may remain behind the IDE.
  An X11 window manager may decline the restack request; whether it honours it needs checking on that manager.
  Unknown backends do nothing. Minimised forms were not measured and are excluded from restacking.

## Break during a modal wait

### D42. Step Into and Step Out from a break in a modal wait (#7552)
- **VB6:** Ctrl+Break while a handler waits in `Show vbModal`, with no other code running, breaks
  immediately on that Show line in the calling procedure. F5 resumes the wait with the form still modal
  and in front. Measured for a one-shot Timer and a click with an explicit owner in
  [#4708, rows c/d](https://github.com/hexide-io/HexIDE/issues/4708) (oracle PR #4724).
  Stepping from there was [measured on 2026-12-22](vb6-fidelity-oracle/break-on-an-idle-program-and-a-step-off-an-event-handler.md#stepping-from-a-ctrlbreak-in-a-modal-wait-nested-modal-waits-and-an-ordinary-step-out-2026-12-22-7552-ide-sp6):
  - **Step Into** stops at whichever comes first: the declaration of the next event handler to run, or the statement
    after the `Show`. Stepping into the `Show` from an ordinary stop on it does the same.
  - **Step Over** runs handlers without stopping, and stops on the statement after the `Show`.
  - **Step Out** is greyed, and its key does nothing.
  - **Nested waits** break on the innermost `Show`, then on the outer one once the inner form has closed.
- **HexIDE:** wakes the innermost modal wait and runs the waiting statement's debugger gate with its
  caller frame. Continue keeps waiting; another Pause can stop there again. Step Over and nested waits stop where VB6's
  do. **What differs** ([#7552](https://github.com/hexide-io/HexIDE/issues/7552), run on 2026-12-22 except where noted):
  - **Step Into** stops on the handler's first statement, not its declaration.
  - **Step Out** is taken, and the program resumes. That it then stops in the caller, after the `Show` returns, was read from
    the code and not run.
- **Why:** the measured pause must not depend on another Timer or input event executing code.
- **Status:** single-wait Pause/Continue covered headlessly, and live-checked on Windows (hexide-mcp, 2026-11-18,
  Win10 VM, row d's shape): a real Ctrl+Break gave `[break]` with `Form2.Show vbModal` current, F5 resumed the wait, and a
  second Ctrl+Break in the same wait stopped there again. The steps are **open** (#7552). Set Next Statement is refused
  while Show's call is already executing. This entry was D37 until 2026-12-22, a number it shared with the GoSub entry
  below.

### D44. New, Open and Remove Project stay available while a program is stopped, and end it
- **VB6:** greys them, and everything else on File but Exit, while a program is stopped
  (measured, oracle PR [#8500](https://github.com/hexide-io/HexIDE/pull/8500)).
- **HexIDE:** leaves them available, and asks first: *This action will reset your project, proceed anyway?*, the question that
  typing asks. OK goes on to the question about saving. Once that's answered and the project goes, its run ends, whether HexIDE or an
  add-in's debugger runs it. Cancel at either question leaves the program as it was. A recent project, a reload from the project's
  own file, and removing a form or module of the running project ask the same.
- **Why:** the developer's next step is one command instead of two. The question is there because with everything saved no other box
  would come, and a wrong click on a recent project would throw away a stop that took a quarter of an hour to reach.
- **Not asked:** removing another project of the group, or a form or module of one, which leaves the program alone. Nor on closing HexIDE,
  which ends the program at once, as VB6 does
  ([measured](vb6-fidelity-oracle/end-fires-no-class_terminate.md#closing-the-ide-with-a-program-running-ends-the-program-as-end-does-2026-12-12-5665)).
- **Status:** by decision ([#8483](https://github.com/hexide-io/HexIDE/issues/8483)).

## Edit-and-Continue

### D1. True E&C waits for an engine that can patch a running program (#7478)
- **VB6:** edit the paused line, press F5, keep running with all state intact (many edits apply live).
- **HexIDE:** cannot hot-patch a procedure that is already executing.
  D41 records the one edit applied to a run in progress, a fix to a deferred procedure before its body runs.
- **Why:** the tree-walker's execution position IS the live C# async call stack (parked mid-`VisitBlock`), not a
  re-pointable program counter; continuing after a re-parse would need an explicit-stack / continuation VM.
- **Status:** **walled for the in-box interpreter, and answered through an engine** (decided 2026-12-20).
  - **The engine:** one that can patch a running program offers true E&C through the debugger seam, and the IDE shows
    it. The candidates are RDCore's compiler or a later HexIDE.Basic machine with an explicit stack. The seam's design
    is #7478.
  - **Until then, fast restarts:** F5 compiles on demand (#7204), Ctrl+F5 compiles everything first (#7311), and a
    fix during a deferred halt carries on without a reset (D41).
  - Softened by D2.

### D2. Reset-project prompt stands in for E&C — for EVERY edit
- **VB6:** applies most edits live. A comment, a body line, even a new module-level `Dim` apply with no prompt. For an
  edit it can't apply live, it asks as the caret leaves the line, and it has two prompts (measured, #1329; the oracle's
  "The reset prompt" section):
  - **"This action will reset your project, proceed anyway?"** (OK, Cancel, Help), for retyping a module variable or
    changing a procedure's parameters. Cancel puts the line back and stays in break mode; OK keeps the edit and ends
    the run.
  - **"This edit requires a Reset"** (OK, Help), which can't be declined, for a duplicate declaration.
  - In run mode the code window takes no typing at all, so neither prompt arises there.
  - This bullet used to quote the prompt as "…Do you want to continue?" with Yes and No. That was never measured, and
    it was HexIDE's wording, not VB6's. Since #1360 HexIDE uses the measured wording and OK/Cancel, without Help
    because it has no help topic.
- **Which windows the prompt holds (measured, #1329):**
  - **VB6:** the running form owns it, and every top-level window of the process is disabled while it waits: the IDE
    and the program together. The program is paused in break mode anyway, and run mode offers no prompt.
  - **HexIDE (#1366):** the code window's own window owns it when visible and not minimized (#1298), with the
    running form as the fallback. `WindowManager` now disables all desktop windows for the prompt's lifetime and
    restores their enabled states afterwards. Headless tests cover both owners and Yes/No; native enabled-state
    verification on the running IDE remains required.
  - **Remaining differences:** ownership still differs from VB6, and the program isn't paused for the prompt in
    run mode, so Timers keep firing. Code windows no longer float at all, so they stay in the IDE as VB6's did (#1361).
- **HexIDE:** keyboard edits while running or paused pop that same prompt (OK = reset + keep the edit;
  Cancel = revert). D41 records the one exception, a confined edit during a deferred compile halt.
  Outside that halt HexIDE over-prompts relative to VB6, even for a comment.
- **Why:** honest + muscle-memory-recognisable — VB6's own dialog, surfaced for the whole edit set the interpreter
  can't hot-patch. Reframes the wall as a familiar behaviour.
- **Status:** **shipped** (commit 1e52d8f, 2026-08-09), live-verified. A genuine live-apply subset (edits to
  procedures NOT on the current call stack) is a possible later refinement. A form's run loads the project's
  standard and class modules too (#258); stored breakpoints in both stop through `ProjectRunnerService`
  (`DebuggerLinesAreFileLinesTests`, #10). `.ctl` and `.pag` are not loaded as free-standing modules by that path.
- **Since #273 task 3.13 (2026-10-02):** the prompt asks only about an edit that lands. A keystroke in the
  file's header or a member's `Attribute` lines writes nothing, and no longer asks to reset the run for it; nor
  does a designer change or a save, each of which rewrites the header as the IDE's own edit (a designer change
  has a cost of its own during a run: D26), nor a reload, which the file watcher holds back until the run ends
  (`FileWatcherService`). Paste, cut and Delete with a selection now ask: their keys are
  bound to code-window commands that took them before the old handler saw them, so until then a paste while
  paused landed with no prompt at all, by the key, the menus and the toolbar alike. Answering Cancel restores the
  code only, under whatever header the window shows by then.
- **Since #1025:** keystroke arming follows AvaloniaEdit's editing bindings and its Delete Line and Indent
  Selection gestures. Delete Line and word deletion previously landed without asking; headless regression
  tests now cover all three, No restoring the deletion, and Delete Line refusing the header without asking.
  This fixes HexIDE's reset affordance; it does not establish new VB6 behaviour. Undo and Redo remain
  unmeasured and unchanged (#710, #513).
- **"Every edit" is unmeasured for the routes that are not keystrokes.** Replace All, formatting, Insert File,
  rename and an add-in's `ApplyEdits`/`SetContent` while paused have not been
  checked against the prompt. Paste, cut and Delete were assumed covered until they were tested, and were not.
  Tracked as [#710](https://github.com/hexide-io/HexIDE/issues/710).

- **Automation edits (#3191, 2026-11-06):** measured in
  [the issue](https://github.com/hexide-io/HexIDE/issues/3191), `set_file_content` and document-mode
  `type_text` do not prompt and leave the run using its starting code, including modules and forms not
  loaded yet, with the deferred-halt exception in D41. This is intentional for preparing the next run.
  Their replies explain when the edits take effect, and that breakpoints, and while paused the break
  location, keep the running code's line numbers. Debug-state and breakpoint replies name documents
  changed since start until the run ends. Keyboard-mode typing keeps the reset prompt.

### D3. E&C prompt fires per-keystroke, not on line-leave
- **VB6:** evaluates an edit when you **leave the line** (or on Run/Continue), so you can finish typing a line /
  comment before it reacts.
- **HexIDE:** prompts on the **first keystroke** of an edit while running/paused.
- **Why:** simpler first cut; the per-keystroke trigger is more eager (nags mid-line).
- **Status:** **PARKED refinement** (user, 2026-08-09). To do: record a *pending edit* (line + snapshot, both
  already captured) on edit and fire the prompt when the caret **leaves that line** (and on Run/Continue). Confirm
  the exact VB6 rule for line-count-changing edits (Enter) and F5-with-a-pending-edit against real `vb6.exe` first.

---

## Stepping

### D4. A step carries from an outermost event into the next event
- **VB6:** Step Into, Step Over and Step Out remain armed when the outermost event handler returns: the IDE shows [run], and
  the next event breaks at its handler's declaration line before any statement runs. Break while idle enters break
  mode at once, with no current statement. Continue clears the step; Into/Over resume and arm it for the next event.
  Measured in the VB6 IDE on 2026-11-16, in [#4261's comments](https://github.com/hexide-io/HexIDE/issues/4261) and the
  oracle's [Break on an idle program, and a step off the end of an event handler](vb6-fidelity-oracle/break-on-an-idle-program-and-a-step-off-an-event-handler.md)
  (oracle PR #4270), also #4269. VB6's toolbar at that point remains unmeasured.
- **HexIDE:** matches these measured positions, including the declaration's current-statement bar and live handler
  frame. Idle Break has no bar or frame: Show/Set Next Statement, Step Out, Run To Cursor and Call Stack are disabled.
- **History:** from Phase 2 through the first P5 cut the one-shot step **carried** into the next event's first
  statement (a documented divergence: the faithful proc-end-clear had introduced 7 defects in the Phase-2 review, so
  it was removed). The v2·P5 dispatch-idle disarm then cleared it at idle, on what was taken to be VB6's behaviour,
  after both P5 adversarial reviewers flagged the leak (a Step Over leaving `target=1` fired on *every* subsequent
  event). That rule was never measured, and #4270 overturned it. The disarm had protected against stale depth targets
  and nested events stealing a step. Into/Over now carry only after the outermost chain returns; events raised within
  that chain retain the existing depth rule. #2320's clearing of break-mode chrome and release of frozen events at
  idle remains in place.
- **Status:** **resolved (#4261, #4269, #4449)**. [#4449's measurements](https://github.com/hexide-io/HexIDE/issues/4449)
  (2026-11-18, oracle PR #4651) extend carry to Step Out, including a handler entered at `Stop` and Out again from
  the next declaration. Continue clears it. Into and Out also carry past startup `Sub Main`; Over past Main's
  `End Sub` runs freely, unlike Over past an event handler's end.

### D5. Step Over / Step Out (v2·P5)
- **VB6:** Shift+F8 (Step Over — run a called proc to completion, break at the next statement in the current frame),
  Ctrl+Shift+F8 (Step Out — run the rest of the current proc, break in the caller). Step Out from a called Sub stopped on
  the caller's next statement ([measured](vb6-fidelity-oracle/break-on-an-idle-program-and-a-step-off-an-event-handler.md#stepping-from-a-ctrlbreak-in-a-modal-wait-nested-modal-waits-and-an-ordinary-step-out-2026-12-22-7552-ide-sp6)).
- **HexIDE:** implemented as depth-based one-shots using each activation's **captured** call depth (recorded when the
  activation is pushed, NOT the live stack size — so an overlapping re-entrant event frame can't inflate it): Step
  Over breaks when the executing frame's depth ≤ the armed depth (a called Sub runs to completion; a non-call
  statement is same-depth so it behaves like Step Into — matches VB6); Step Out breaks when depth < the armed depth
  (the proc returned). Into/Over/Out carry across the outermost event-dispatch boundary (D4); only Into/Out carry past startup Main (#4449). Module top-level
  code has depth 0 (below any proc), so Step Over from top-level does not descend into a callee and Step Out from a
  top-level-called proc reaches the top-level caller.
- **Why per-frame (not live count):** the first P5 cut read the live `ActivationStack.Count` with a `Max(1, …)`
  clamp, which (a) conflated top-level depth 0 with a first-level proc's depth 1 — so Step Over descended and Step
  Out never fired — and (b) let an overlapping Timer frame started mid-step inflate the count and miss the caller
  break. Capturing depth per-frame fixes both (P5 reviewers, HIGH + MED; regression-guarded in `StepStackTests`).
- **Status:** **implemented + hardened (v2·P5)**.

### D6. Events frozen during a break resume on Continue (not VB6's exact scheduling)
- **VB6:** its own break-mode event scheduling.
- **HexIDE:** a Timer tick / control event that fires while paused is **frozen** (held on the resume gate) and
  resumes when you Continue — HexIDE's cooperative single-thread freeze model, not a byte-for-byte match of VB6's.
- **Why:** the interpreter is UI-thread fire-and-forget async; the freeze is what stops events running while paused.
- **Status:** **by design** (approximation); no known user-visible problem after the Phase-2 fixes.

---

## Locals / inspection

### D7. Locals property surface — live-control + form `Me` properties + child-control tree all shown (P8+) — RESOLVED
- **VB6:** expanding `Me` (or any control) in the Locals window shows its full **property set** (`Caption`, `Width`,
  `BackColor`, `Font`, …) *and* its **child controls**, alongside module-level variables.
- **HexIDE:** (P8) a **live control variable** (`Vb6Value.ValueType.Control`) EXPANDS to its readable VB6
  properties — name-sorted, each read via the same `AvaloniaInteroperability.TryGet` the interpreter uses for
  `Control.Prop` (a new `ReadProperties` enumerator). (residual-1) a **loaded form's `Me` root** does the same:
  because `VBLoader` binds `Me` → `new Vb6Value(window)` (the live `VBFormRuntime` Control), the inspector detects
  the Control-backed `Me` and lists the form window's own properties (`Caption`, `Width`, `Height`, `BackColor`, …)
  *ahead of* the module-level variables. (residual-3, verified) **child controls DO nest under the form `Me`**: they
  live in the form module's `RootEnv` (`VBLoader` `AllocVariable(env, name, control)`), which is the inspector's
  `baseEnv`, so `EnvChildren` enumerates each one under `Me` and the control `ValueNode` expands it to *its* property
  set. Live-verified: a form with `Command0` paused in `Form_Load` → `Me` → `{form properties…, Command0 →
  {Caption="Hi", Left=100, Width=120, …}, mCount=5}`; the control is a child of `Me`, never a top-level sibling.
  Class-instance / object nodes still expand to their declared fields.
- **Since #2329:** a control array opens to `Item 1`, `Item 2` and on, as VB6's does. A Timer lists VB6's seven
  rows, each with its declared type. A running form's `Me` reads `[_Default]` first, then its properties, controls and
  own variables as one sorted list, then an `Item` row per control. All of that was measured by hexide-int, on #2289, #2329 and the
  oracle's #2698. What is left is D30.
- **Genuine residuals (separate, documented elsewhere — NOT this row):** **container-child nesting** (a control inside a Frame/PictureBox) shows
  flat under `Me` rather than under its container — the stated cause, that the runtime spawns all controls flat on
  one form canvas, stopped being true with #84 (a Frame and a PictureBox now host their contents on their own
  canvas), so what remains is that `DebugInspector`'s child provider enumerates the form's controls flat rather
  than walking the containment tree the model records. Same symptom, smaller and purely-Locals-side cause; an
  *unloaded* form's **synthetic `Me` root** (D8 — no backing
  control) has no property surface; and `ICSharpProxy` wrappers do not expand. A Font is one of those: it shows as a row
  with no expander, and a variable `As StdFont` or `As Font` without its declared type, where VB6 opens it to eight rows ([measured](vb6-fidelity-oracle/object-rows-in-the-locals-window.md#a-font-in-the-locals-and-watches-windows-2026-12-22-7571-ide-sp6), [#7571](https://github.com/hexide-io/HexIDE/issues/7571)).
  Value formatting is the inspector's approximate `FormatValue` — the D9 approximation.
- **Status:** **RESOLVED for the ordinary case** — form/control property surface + the child-control tree all render
  (P8 + residual-1/3, 2026-08-10). The lazy child-provider model made each surface purely additive. The
  `Me.Tag`-leaked-`TaskCompletionSource` defect this surfaced is FIXED (see interpreter-gaps). The remaining items
  above are separate runtime-model gaps, not a Locals-tree deficiency.

### D8. A form's `Me` root is synthetic (forms are singleton Standard modules) — RESOLVED (#822, first slice)
- **VB6:** a form is a class with a default instance; `Me` in a form event handler is a real object with the form's
  properties + module-level variables under it.
- **HexIDE:** the interpreter models a form as the **primary Standard module** (a singleton), so a form event
  handler runs with **no backing `Me` object**. The Locals inspector still shows a root labelled `Me` over the form
  module's module-level variables (a class instance method, by contrast, has a real `Me` = its `VbObject`). A plain
  `.bas` module frame labels the root with the module name instead. The form's own name — its self-reference
  binding in module scope (HexIDE seeds `Form1` → the runtime instance) — is hidden under `Me`, since VB6 never
  lists `Me` as a field of itself.
- **Why:** consequence of the form-as-singleton runtime model; keeps a recognisable `Me` root without inventing a
  fake object. Ties to D7 (no property/control surface under it).
- **Status:** **by design** (approximation). Exact VB6 Locals labelling (`Me` vs module name, root ordering) is
  worth confirming against the real VB6 IDE at some point; recorded so it isn't mistaken for a bug.
- **Resolved by #822's first slice (#1010):** a running form is an instance of its module, so `Me` in its event
  handlers is a real `VbObject`, as a class method's is. Locals shows it as `Me` with the form's name as its type: the
  window's VB6 properties first, then the instance's variables and controls (D7's surface, unchanged). The form's name
  is now seeded into every module, as `Debug` and `Err` are, so it is hidden from a module frame's Locals as well as
  under `Me`. The labelling question above is still unmeasured.

Font reads on the supported intrinsic controls now return the shared Font object (#934), rather than a String or Null. In Locals
it is still a leaf labelled Font (#7571; VB6's rows are in D7).

### D9. Locals value formatting is approximate
- **VB6:** the Locals window lists **every** declared local from procedure entry (unset ones show as `Empty`/0/""),
  and formats values per the VBA locale conventions.
- **HexIDE:** every declared local is allocated at procedure entry, before the body runs, including one in a branch
  that is never taken (#172), so Locals lists it from the start as VB6 does. This entry used to record the opposite:
  the interpreter once allocated a local only when its `Dim` ran. Value formatting is a close-but-not-identical
  approximation (strings quoted; `True`/`False`; `#yyyy-MM-dd HH:mm:ss#` dates in the invariant culture;
  `Nothing`/`Empty`/`Null`; objects/arrays/UDTs show their type and expand). An array of objects or of a class
  gives its element type and bounds in its header, `Class1(1 to 2)`, since #2700 (see D30), where it used to read
  `Variant()`. Whether a UDT-typed array's header still reads `Variant()` has not been re-checked.
- **Dates differ, measured on 2026-12-22** ([the rows](vb6-fidelity-oracle/a-date-outside-the-date-range.md#what-the-locals-and-watches-windows-show-for-one-2026-12-22-7555-ide-sp6),
  [#7555](https://github.com/hexide-io/HexIDE/issues/7555)):
  - **In the range,** VB6's Locals puts `#` round `CStr`'s text, `#02/01/2000#` under en-GB. HexIDE writes
    `#2000-01-02 00:00:00#`. A watch shows `CStr`'s text alone in both.
  - **Outside it,** where `CStr` raises 5, VB6's Locals shows `##` and its Watches show nothing. HexIDE shows the serial
    between `#` signs in both, as `#2958466#`.
  - **For a NaN serial,** VB6 shows the garbage its `CStr` makes, a defect HexIDE doesn't copy.
- **Why:** matching VB6's display format exactly is costly, and a display difference changes no value the program computes.
- **Status:** **by design** (approximation). Arrays are capped at 500 shown elements with a "… N more" marker (a
  visible, non-silent cap).

### D10. Locals tree expansion is preserved across a step and F5 (P8) — RESOLVED
- **VB6:** expanded nodes stay expanded as you step, and over F5 to the next stop, so you can watch one field evolve. End
  forgets them (measured 2026-12-24).
- **HexIDE:** (P8) the tree is still rebuilt on every `Stopped`, but `LocalsToolViewModel.Refresh` now SNAPSHOTS the
  expanded node paths (the chain of `Expression` names, walking only already-realized subtrees) before the rebuild
  and re-expands matching paths after — so expansion survives a step. `TreeViewItem.IsExpanded` binds TwoWay to a new
  `LocalsVariableNode.IsExpanded`. F5 used to close every row, since going on cleared the tree before the snapshot
  ([#8475](https://github.com/hexide-io/HexIDE/issues/8475)); it is now taken first.
- **Residual:** a node whose path changes (renamed/re-shaped) between breaks isn't matched (collapses) — acceptable,
  since its identity genuinely changed.
- **Status:** **resolved** (P8). Regression-guarded in `LocalsToolViewModelTests`.

### D43. Quick Watch takes a member with what it belongs to
- **VB6:** with nothing selected, Quick Watch takes the word at the caret alone. With the caret in `Amount` of `c.Amount` its box says
  `Amount` and `<Expression not defined in context>` ([measured](vb6-fidelity-oracle/a-watch-and-its-context.md#what-quick-watch-looks-at-2026-12-24-8481-ide-sp6)).
- **HexIDE:** takes `c.Amount`, and `mItems(i).Price` whole for the caret in `Price`. The caret in `c` still gives `c`.
- **Also:** VB6's box runs a function in the expression, and `Fn(2)` was called once each time. HexIDE's says it doesn't call one, as
  its watches do. For the caret on a keyword, such as `For`, VB6 says "Selected watch expression invalid". HexIDE's box opens with
  `<Expression not defined in context>`, since its parser takes the word as a name. With the caret beside an operator, as in `v ¦= 4`,
  VB6 says that too, and HexIDE "No watch expression selected".
- **The Context leaves out the project:** `Module1.Main`, where VB6's box says `PrjQuick.Module1.Main`. HexIDE's Watches window does the same.
- **Status:** **by design** ([#8481](https://github.com/hexide-io/HexIDE/issues/8481)).

### D11. Module-level `Const`s appear under the root as variables
- **VB6:** the Locals window does not list module-level `Const`s (or `Enum` members).
- **HexIDE:** a `Const` "is just a slot" in the module env (`StatementExecutor.VisitConstStmt`), and each `Enum`
  member is likewise seeded as a module-env slot so a bare-name reference resolves (`PrePass` — `rootEnv.DefineVariable`),
  so **both** module `Const`s and `Enum` members show under the Me/module root as ordinary variables.
- **Why:** the slot-based partition can't tell a `Const` slot from a `Dim` slot without the pre-pass's declaration
  metadata, which the debug frame doesn't carry.
- **Status:** **by design** (approximation) — arguably even useful (you see the constant's value). Found by the
  cross-model (Fable) red-team pass.

### D12. A ByRef parameter that aliases a same-named module var / field is shown only under the root
- **VB6:** a ByRef parameter shows at procedure level even when its name matches a module variable / instance field.
- **HexIDE:** the partition classifies a `currentEnv` entry as base-scope (root-only) when its slot equals the base
  scope's slot for that name. A ByRef param that BOTH shares a name with a module var/field AND is passed that
  exact variable aliases the same slot, so it appears only under the root, not at proc level. (The common cases —
  a differently-named param, or a different variable passed — are correct and tested.)
- **Why:** when the slots genuinely coincide the heuristic can't separate "the param aliasing X" from "X" without
  the procedure's parameter list (semantic metadata the frame doesn't carry).
- **Status:** **by design** (very narrow edge). Found by the Fable red-team.

### D13. A break during class field-initialization has a degenerate partition
- **VB6:** n/a in the same shape.
- **HexIDE:** if a breakpoint lands during a class instance's field initialization (`New` → field-init blocks,
  before `Me` is bound), the frame's base scope is the class TEMPLATE env while `currentEnv` is the fresh instance
  env, so fields can split oddly between top-level and the root, and the root may show stale template slots.
- **Why:** the field-init frame runs over the template/instance env pair with no `Me`; the partition heuristic
  degenerates there.
- **Status:** **by design** (narrow — needs a breakpoint on a class field-declaration line during construction).
  Found by the Fable red-team; recorded for a future refinement.

---

## Immediate window

### D14. The Immediate window executes assignment / Set, but not other statements (v2·P7c)
- **VB6:** the Immediate window runs *any* statement — assignment (`x = 5`), `Set`, `Debug.Print`, calling `Sub`s
  (`Foo`), etc.
- **HexIDE:** (P7c) a **bare assignment or `Set`** (`count = 5`, `Set obj = Nothing`) is now EXECUTED against the
  paused frame and mutates its state — `count = 5` **assigns**, whereas `?count = 5` still **compares** (prints
  `True`/`False`). `?expr` / `Print expr` / `Debug.Print expr` evaluate + print; a bare expression (`count`,
  `count + 8`) still evaluates. Every OTHER bare statement (a bare intrinsic statement like `Erase`/`Beep`,
  control-flow, …) falls back to expression evaluation — so a non-let/set statement that isn't also a valid
  expression is a "Syntax error", not executed. User calls stay rejected (D15).
- **Why the narrowing:** `letStmt`/`setStmt` are unambiguously statements; a bare identifier parses as an implicit
  call, so restricting execution to let/set keeps a bare `count` **evaluating** to its value (backward-compatible)
  instead of being run as a call. Broader bare-statement execution needs disambiguation not worth its edge value.
- **Status:** **by design** (P7c scope — decided "assignment now, user calls later"). Whole-input strictness still
  means an incomplete expression (`count +`) is a syntax error, not a truncated evaluation.

### D15. All user-code invocation is rejected in the Immediate window (v1)
- **VB6:** you can call user procedures (and `New` objects) from the Immediate window, with their side effects.
- **HexIDE:** any user-code invocation in an Immediate expression is rejected — a bare call, an instance method
  (`?obj.Method()`), a **Property Get** (`?obj.Prop`), an object's **default member** (`?obj`, #840), a
  Module-qualified call (`?Module1.Foo()`), and `New` (`?New Thing`). An object with no default member is 438, which
  VB6's is inferred to be from `Debug.Print k` (measured, 438 in the IDE), and `?Err` is Err.Number. Intrinsics (`Len`, `Mid`, `UCase`, …) and direct field reads (`?obj.Field`) still work.
- **Why:** the interpreter runs on the UI thread and is parked at the paused statement gate; running any user
  statements would hit that same gate on the same thread — a **deadlock** — and mutate program state mid-debug.
- **Status:** **by design** (v1). The `SuppressUserProcedureCalls` guard sits at the two sinks EVERY user body flows
  through — `RunProcedure` (calls/methods/Property Get) and `NewObject` (`New`) — and is scoped to `State==Paused`
  so it can never affect the resumed program walk if it leaks across an async intrinsic's UI-thread yield. (The
  original guard sat only in `CallProcedure` and missed the method/Property-Get/qualified/`New` paths + could leak —
  both found by the cross-model adversarial review.)

### D28. A `?` line ending in `;` or `,` leaves no line open (deliberate, #1386)
- **VB6:** `? 6;` prints ` 6 ` and leaves the caret after it, on the same line. What is typed next joins that line, so
  `? 7` there becomes ` 6 ? 7`, and Enter answers "Compile error: Invalid in Immediate pane" (measured).
- **HexIDE:** the items print as VB6 prints them, ` 6 `, and the next line typed starts a line of its own.
- **Why:** the joined line is a trap rather than a use. Nothing typed after an open line can be evaluated, since VB6 reads
  the whole line, output included. The Fidelity Principle reproduces what VB6 means to do, not where it trips.
- **Status:** **by design.** A `?` line otherwise prints exactly as `Debug.Print` does (the oracle's "A `?` line in the
  Immediate window").

---

## Call Stack

### D16. The Call Stack window shows a Line column (VB6's dialog had neither columns nor line numbers)
- **VB6:** the Call Stack was a **modal dialog** — a plain single-column list of `Project.Module.Procedure` frames
  (current at top) with **Show** and **Close** buttons, and **no line numbers** (VB6 code had no line numbers by
  default).
- **HexIDE:** the Call Stack is a **dockable tool window** (a `Document`/tool pane, not a modal dialog), and each
  frame carries a right-aligned **Line** column (the 1-based statement line of that activation, counted from the
  top of the file: D25). Current frame is marked with an arrow; there are no Show/Close buttons (the dock owns
  close; selection or double-click navigates to the calling statement).
- **Why:** a non-modal, always-available pane fits the dock-based IDE better than a modal dialog, and the interpreter
  *does* track a per-frame current line, so surfacing it is a cheap, useful modern-additive (muscle-memory:
  recognisable list, plus more info). Project name is omitted (single-project interpreter).
- **Status:** **by design** (additive evolution). User-recognisable; strictly more information than VB6's list.

Caller navigation (#1866): selecting or double-clicking a built-in caller now opens its calling statement and
marks it with a green gutter triangle, leaving the current statement unchanged. This matches the behaviour
recorded in #1866; the dockable pane uses selection/double-click rather than VB6's modal **Show** button.

### D17. The Call Stack is anchored at the paused frame; a frozen re-entrant event's frames are excluded
- **VB6:** its own break-mode call-stack presentation for re-entrant (event-during-event) situations.
- **HexIDE:** the chain is built from the **paused activation** down through its callers — `GetCallStack` finds the
  paused frame's own position in the activation stack and walks from there toward the root. A newcomer event (Timer
  tick / control event) that fires and freezes on the pause-gate while you are stopped is pushed **above** the paused
  frame; because the walk is anchored at the paused frame, those frozen newcomer frames are **excluded** — the paused
  frame stays the "current" (arrowed, top) row and the real caller chain is shown, not the unrelated frozen handler.
- **History:** the first P5 cut walked the whole activation stack top-down, so a frozen newcomer appeared as the
  "current" frame with the actually-paused frame pushed down the list (and, for a top-level break, the paused frame
  could vanish). Both P5 reviewers flagged this; anchoring at the paused frame fixed it.
- **Limitation:** a break in **module top-level** code isn't on the activation stack, so its Call Stack is just that
  single frame — the entry frame of an `A→B→C` chain called from top-level code is the deepest shown row (its
  top-level caller isn't a procedure and isn't listed). Real VB6 has no top-level code, so this only surfaces via the
  test harness / VBScript-style top-level.
- **Status:** **by design** (approximation); consistent with the cooperative single-thread freeze model.

---

## Execution control

### D39. A syntax error outside a procedure's body at F5 leaves HexIDE in design mode (#830, #7370)
- **VB6:** for a syntax error inside `Form_Load`, the IDE enters break mode after the syntax-error dialog is
  dismissed ([SP6 F5 measurement](vb6-fidelity-oracle/what-make-says-for-a-syntax-error-or-an-unbalanced-block.md#the-same-mistakes-at-f5-and-typed-into-the-code-window-2026-11-21-830-sp6)).
  Outside any procedure, it depends on where the line is ([measured on 2026-12-22](vb6-fidelity-oracle/what-make-says-for-a-syntax-error-or-an-unbalanced-block.md#a-syntax-error-outside-any-procedure-at-f5-and-ctrlf5-2026-12-22-7370-ide-sp6)):
  - **in a declarations section,** the error is reported before any code runs, and the IDE stays in design mode, whether
    or not the program uses the module;
  - **after a procedure's end,** the line counts as part of that procedure. The error waits for its first call and leaves
    the IDE in break mode. If nothing calls the procedure, the program runs and nothing is reported.
- **HexIDE:** a parse error isolated to a procedure's body halts the run at its first call, and Debug enters
  break mode ([#7204](https://github.com/hexide-io/HexIDE/issues/7204)). An error outside a procedure's body
  fails the start and leaves the IDE in design mode. That matches VB6 for a declarations section. For a line after a
  procedure's end, HexIDE refuses a program that VB6 starts
  ([#7370](https://github.com/hexide-io/HexIDE/issues/7370)).

### D37. Stepping over GoSub is unmeasured (#4880)
- **VB6:** stepping over a GoSub has not been measured; the [runtime rows](https://github.com/hexide-io/HexIDE/issues/4726) do not establish debugger behaviour.
- **HexIDE:** step logic is unchanged. Nested passes use the existing statement gates; each pass applies Set Next Statement at its own gate.
- **Status:** unmeasured; runtime support does not claim stepping fidelity.

### D18. Set Next Statement is TOP-LEVEL-BODY granularity only (v2·P7b)
- **VB6:** you can drag the yellow arrow to — or `Ctrl+F9` on — **any** executable line in the current procedure,
  including a line nested inside an `If`/`For`/`Do`/`Select` block. VB6 is compiled to a flat instruction stream with
  a real instruction pointer, so every line is an addressable jump target.
- **HexIDE:** Set Next Statement works only to a **top-level statement of the currently paused procedure**, and only
  while paused **at** a top-level statement. A target nested inside a block — or a move requested while paused inside
  one — is **refused** with a message. Reason: the top-level body runs through a `pc`-addressable loop
  (`ExecuteProcedureBody`, the same mechanism `GoTo`/`Resume` use), but statements nested in a block run via
  recursive C# descent (`VisitBlock`'s `foreach`) that can't be jumped into from outside.
- **Not a VB6 limitation — an INTERPRETER one.** Making any line a jump target needs a linearized control-flow graph /
  bytecode instead of tree-walking — a large rewrite that edges into compiler territory (the CST-not-AST /
  approximation-only boundary). Parked as the "CFG-rewrite wall."
- **From a `Stop` or a failed `Debug.Assert`** the move takes effect at once, on the procedure's last line too, as VB6's does
  (`Stop` measured, [#8468](https://github.com/hexide-io/HexIDE/issues/8468)).
- **Status:** **by design** (a real tree-walker limit, not an artificial cap). Run To Cursor (P7a) has no such limit —
  it's a one-shot breakpoint, matched by line at any depth.

External sessions delegate Set Next Statement to adapters advertising `supportsGotoTargetsRequest`
via `gotoTargets` and `goto`; the interpreter granularity limit above does not constrain the adapter
([#2914](https://github.com/hexide-io/HexIDE/issues/2914)). A refused move keeps the caret and scroll
position, and so does a refused step. What VB6 does with the caret there hasn't been measured.

### D19. Step positions through program startup — measured cases FIXED
- **VB6:** F8 and Shift+F8 from design mode stop at startup `Sub Main()`'s declaration. F8 from design mode with
  `Form_Initialize` stops at its declaration; Shift+F8 then stops at its statement, its `End Sub`, `Form_Load`'s
  declaration and Load's first statement. Into on `Form1.Show` inside Main stops at `Form_Load`'s declaration;
  Over runs Load without stopping. Over from Main's last statement stops at its `End Sub`.
  Measured in VB6 SP6 on 2026-11-18: [#4449](https://github.com/hexide-io/HexIDE/issues/4449), oracle PR #4651.
- **HexIDE:** matches those measured positions, pinned through running forms in `FormInstanceTests` and
  `IdleBreakTests`. Module-level variable declarations still run without a step stop. Direct calls to standard-module Subs now stop
  at their declarations before their first statements on Step Into ([#5295](https://github.com/hexide-io/HexIDE/issues/5295),
  [measured stops](vb6-fidelity-oracle/where-step-into-stops-around-dim-static-const-and-redim.md)).
  Functions, Properties and class/form Subs (including Class_Initialize and Class_Terminate) retain their existing
  direct-entry handling, unmeasured. Step Over and Step Out retain their existing depth rules. Step Out from such a
  declaration stops on the caller's next statement in VB6 ([measured on 2026-12-22](vb6-fidelity-oracle/break-on-an-idle-program-and-a-step-off-an-event-handler.md#stepping-from-a-ctrlbreak-in-a-modal-wait-nested-modal-waits-and-an-ordinary-step-out-2026-12-22-7552-ide-sp6));
  Step Over from one is unmeasured here.
- **History:** #1010 fixed a startup split across dispatches that disarmed the starting step before Load. Its
  first-statement expectation, and #2172's startup End exception, were not measurements; #4449 overturns them.
- **Startup form with no Initialize, and after Load:** measured in VB6 SP6 on 2026-11-18
  ([#4449](https://github.com/hexide-io/HexIDE/issues/4449), oracle PR #4683): F8 stops at `Form_Load`'s
  declaration, then Over stops at its statement and `End Sub`. With or without Initialize, Over off Load's
  `End Sub` runs Resize without stopping and breaks at `Form_Activate`'s declaration, then its statement,
  its `End Sub`, then runs. HexIDE matches these positions and the Load → Resize → Activate output order.
- **Unmeasured:** Step Into off the startup form's Load `End Sub`, including whether it stops in Resize;
  its existing stepping path is unchanged. UserControl and other module startup positions remain unchanged.
- **Reasoned, not measured:**
  - **A form loaded from an event handler:** Into on `Load Form2` or `Form2.Show` there stops at `Form_Load`'s or
    `Form_Initialize`'s declaration. That's what the measured `Form1.Show` inside `Sub Main` does, and no other
    load from code was measured.
  - **An MDI form:** its `MDIForm_Load` and `MDIForm_Initialize` keep the old first-statement stop. Where VB6
    stops in them isn't measured.

### D20. A step from a function's last statement skips `End Function` — FIXED
- **VB6:** stops there (measured 2026-10-26, #2172; the oracle's [A breakpoint on a procedure's End line or its
  header](vb6-fidelity-oracle/a-breakpoint-on-a-procedures-end-line-or-its-header.md)). From `F = 1`, a Function's
  last statement, Step Over stopped on `End Function`, and the next step stopped on the caller's next line, not on
  the calling line `x = F()` again. A Sub's `End Sub` behaved the same. Measured with Step Over (Shift+F8); `F = 1`
  calls nothing, so Step Into has nothing different to do there.
- **HexIDE:** a called procedure's natural end now passes through the debugger gate before returning (#2172).
  Event handlers also stop on `End Sub` ([#4619](https://github.com/hexide-io/HexIDE/issues/4619)), as measured
  in [the idle-break oracle](vb6-fidelity-oracle/break-on-an-idle-program-and-a-step-off-an-event-handler.md).
  Startup procedures now stop on their End lines too (#4449, measured in the issue, oracle PR #4651). Before that, paused on
  `Twice = n * 2`, the only statement of a `Private Function`, a Step Into went straight to the caller's next line
  without stopping on `End Function` (2026-09-22).
- **Why it happened:** the walk's gate ran before each statement of a body, and the `End` line isn't one, so there
  was nothing to stop on.
- **Status:** **fixed** by [#2172](https://github.com/hexide-io/HexIDE/issues/2172) and
  [#4619](https://github.com/hexide-io/HexIDE/issues/4619); headless breakpoint and step regression tests cover
  called procedures and pointer/Timer event handlers. It is the stepping side of D29. First recorded on
  [#656](https://github.com/hexide-io/HexIDE/issues/656).

### D29. A breakpoint on a procedure's `End` line or its declaration line never pauses — FIXED
- **VB6:** a breakpoint on `End Sub`, `End Function` or `End Property` pauses after the procedure's last statement,
  before it returns, with the `End` line highlighted. One on the declaration line, `Private Sub Helper2()`, pauses on
  entry, before the first statement of the body. F9 on a `Dim` line is refused with "Breakpoint not allowed on this
  line" (measured 2026-10-26, the same oracle section as D20).
- **HexIDE:** Sub declarations and Sub/Function/Property Get natural ends now use the debugger gate,
  retaining the callee's frame until continued (#2172). Before that, HexIDE accepted a breakpoint on either line
  and the run never paused there: `set_breakpoints` on Helper's `End Sub`, then `run_project`, ran Helper to its
  end (found on a live run).
- **Why it happened:** as D20. Neither line is a statement of the body.
- **Status:** **fixed** for these measured boundaries by [#2172](https://github.com/hexide-io/HexIDE/issues/2172).
  Since #8254 the declaration and `End` lines of Functions and Properties, and of a class's procedures, are stops too, for a
  step and for a breakpoint. The interpreter's run engine now refuses a new
  breakpoint on a standalone local `Dim`. F9 shows “Breakpoint not allowed on this line”
  ([#5296](https://github.com/hexide-io/HexIDE/issues/5296),
  [measured in VB6 SP6](vb6-fidelity-oracle/a-breakpoint-on-a-procedures-end-line-or-its-header.md)).
  VB6's F8 never stops on a `Dim`, `Static` or `Const` line, and does stop on `ReDim`
  (measured 2026-11-21, `docs/vb6-fidelity-oracle/where-step-into-stops-around-dim-static-const-and-redim.md`).
  HexIDE now skips `Dim`, `Static` and `Const` when stepping and still stops on `ReDim` (#4326).
  Existing declaration breakpoints and Run To Cursor targets remain supported pending measurement.

### D21. The time slice was an implicit `DoEvents` every 15 ms — FIXED
- **VB6:** a running program gives up the thread only at `DoEvents`, a modal dialog or the end of an event
  procedure. An event that a statement raises (`Text1.Text = "x"` raising `Text1_Change`) runs to completion
  before that statement finishes, and no other event procedure runs inside one that has not finished. Measured
  since, native and p-code (vb6-fidelity-oracle/one-handler-at-a-time.md, *One handler at a time*).
- **HexIDE:** `DebugController` yields the UI thread whenever 15 ms have passed since the last yield, so that
  Ctrl+Break can land. That yield is effectively a `DoEvents`. If it lands at the first statement of a raised
  event's handler, the setter returns and the raiser runs on before the handler has finished. While any walk is
  yielded, a Timer tick or a click can start another event procedure inside it.
- **Why:** the program and the IDE share one UI thread, and Break has to be able to reach a tight loop.
- **Status:** **fixed** by [#766](https://github.com/hexide-io/HexIDE/issues/766). Found in the #762 review, where a
  test of a fault in a raised event passed on an idle machine and failed on a loaded one. An `EventPump` now runs one
  handler at a time: an event that comes while a handler runs waits for it, the raiser of a nested event waits for it,
  and `DoEvents` runs what is waiting. The time slice still yields, but lets nothing in.
  **That included Ctrl+Break, until [#8263](https://github.com/hexide-io/HexIDE/issues/8263).** The dispatcher runs the program's
  continuation ahead of input, so a loop with no `DoEvents` freezes the whole IDE, and no key or click gets in. On Windows the
  slice now asks the keyboard whether Ctrl+Break is down while a HexIDE window is in front, and pauses there. A loop with
  nothing in it pauses on its `Loop`, as in VB6 (#8254). On a Mac and on Linux such a loop still can't be stopped. Letting the IDE's own input in is
  #8272.
  `EventOrderTests` and `RunFaultTests` run with `TimeSliceMs` = -1, which yields at every statement. What remains is
  the granularity: a nested handler finishes before the raiser's next statement, the end of its block, or the return
  of a call, rather than inside the very expression that raised it.

### D31. An error unwinding a deep recursion gives up the thread every 32 procedures
- **VB6:** an error, Stop or End unwinds the stack without giving up the thread. It isn't a place where VB6 runs
  `DoEvents`.
- **HexIDE:** under the debugger, in the IDE or a made EXE, a run-time error, a compile error met while running, or
  Stop's and End's signal yields the UI thread once at every 32nd procedure it passes on the way down (#3250). It's the
  same yield the time slice makes, and the event pump still lets nothing in (D21). So no event procedure runs inside the
  unwind. What can happen in it is repainting, input reaching the IDE, and Ctrl+Break. An unwind shallower than 32
  procedures, the usual one, never yields.
- **Why:** the time slice leaves the frames it yielded across waiting on their callees. On #3228's 64 MiB UI thread,
  .NET then ran their continuations inline inside one another as the error unwound, and each throw cost more than the
  last. Error 28 from the 5,000-call cap took 138 s to reach its handler, against 0.8 s on a 1.5 MiB thread. A yield
  starts the nesting again from the dispatcher: it takes about 2.5 s now.
- **Status:** **deliberate**. Avoiding it would need an unwind that doesn't pass through each frame's await.

### D22. A compile error met while a program runs halts at the statement
- **VB6:** measured 2026-11-21 in the IDE, SP6 (`docs/vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md`).
  A compile error found while the program runs, such as a call to a Sub that does not exist, comes in the
  compile-error box, "Compile error:" with OK and Help only.
  - **With Compile On Demand on,** the default, the box comes when the procedure holding the error is first called,
    before any of its statements run. After OK the IDE is in break mode. The execution point is on that procedure's
    declaration line, and the offending code is selected. F5 or F8 from there raise the same box again.
  - **With Compile On Demand off,** F5 compiles everything first. The box comes before any code runs, and the IDE
    stays in design mode.
  - **Either way,** a syntax error behaves the same, and code after the failing call never runs.
  - It used to be described as "the IDE stops at that line". It stops at the procedure's declaration, with the
    offending line selected.
- **HexIDE:** with the IDE's halt host, a compile error met while running halts the program through the same
  run-time error dialog (#759, #833). Debug breaks at the statement that raised it; Continue retries that statement
  and meets the error again. End ends the run. Compile errors bypass every On Error handler. Statements before the
  failing statement have already run. Without a compile halt host, including standalone runs, the existing
  event-boundary reporting route remains. Parse errors with a line retain their module and whole-file line (#3960).
  At desktop F5, a parse error isolated to a procedure's body halts at its first call, before any of its statements run.
  Debug breaks on the declaration line. Continue and Step Into halt there again with the original arguments.
  The dialog and `get_last_runtime_error` report the error's own line. The code window does not select that line.
  Compile errors raised by the pre-pass, such as a bare `Exit` (#5064), still fail the start.
  [SP6 measurements, #7204](vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md#a-syntax-error-beside-procedures-that-compile-2026-12-17-7204)
- **Why:** one dialog for every error a run meets remains the #759 decision. Finding a missing Sub at procedure
  entry would require binding, so the tree-walker raises that error when it executes the statement. A parse failure
  is known at load and can be held until procedure entry.
- **Status:** errors found by the walk break at the statement. Deferred parse errors break on the procedure's
  declaration. VB6's separate compile-error box and its Compile On Demand off pre-compilation remain different.

### D23. An unhandled run-time error in an event procedure left the run going — FIXED
- **VB6:** in the IDE, an unhandled run-time error stops the program at the statement and enters break mode, offering
  End, Debug and Help, and nothing else runs until the developer chooses. A compiled exe shows the message and ends.
  Measured on the oracle (2026-10-14): `docs/vb6-fidelity-oracle/an-unhandled-run-time-error.md`, "An unhandled run-time error".
- **HexIDE, until #1011:** the error was recorded, so `get_last_runtime_error` returned it, and shown in the run-time
  error dialog, where End ended the run. The event procedure that met it was abandoned, and the run carried on: a Timer
  tick or a click still raised its handler, on whatever state the abandoned procedure left. That included a form's start (#1010): a
  run-time error in `Form_Initialize` is reported, and `Form_Load` is still raised and the form shown. Another form's
  Load is the same (#822): an error there is reported, never trapped by the `On Error` of the statement that loaded the
  form (measured, compiled), and that statement goes on, where a compiled exe would end. A fault, a
  construct HexIDE does not implement or an engine fault, is different: it ends the run, and during the start it stops
  before the window is shown.
- **Why:** the error reaches the dialog only after the event-dispatch boundary in `VBWindowContext` has caught it, once
  the procedure has unwound, so there is no live frame to break into. Breaking at the statement needs the walk to
  pause where the error is raised.
- **Status:** **fixed** by [#1011](https://github.com/hexide-io/HexIDE/issues/1011). An unhandled run-time error now halts
  the program at the statement that raised it, before anything unwinds. The dialog offers End and Debug, and nothing runs
  behind it. Debug breaks there, reason `RuntimeError`, with the procedure live, and Continue runs the statement again,
  all of it. End ends the run as End does. An error is unhandled when no activation would trap it, from the one that
  raised it down to where the program was entered: an event's procedure, a `RaiseEvent` sink or `Sub Main`. So a handler
  in the code that raised an event never sees its error, `RaiseEvent` included. `HaltOnErrorTests` pins each case.
  The standalone host now applies the same entry boundary (#757), shows the compiled program's warning with OK
  only, holds events and Timers, and exits on dismissal without unload or terminate events. `StandaloneErrorTests`
  drives the host for event errors, Sub Main, b2 and b3, compile errors and faults.
  What remains in the IDE:
  - **A statement runs again whole.** That is measured, for `x = F() + 1 \ 0`, where F is called again.
  - **A condition runs again on its own,** an `ElseIf`'s, or a `Loop Until`'s without another pass through the body,
    and so does a statement of a single-line `If`'s tail. These were chosen as the closest reading of "the faulting
    statement". **VB6 does the same** (measured 2026-11-21, `docs/vb6-fidelity-oracle/what-f5-runs-again-after-debug.md`).
  - **A faulting single-test `Case` expression runs again alone, fixed by #1079.** The selector and earlier `Case`s are
    not evaluated again, matching the same page. An error in the selector, and one in a comma-separated `Case` list,
    still run the whole `Select Case` again. VB6 wasn't measured on either.
  - **A person cannot close the dialog without an answer — fixed by [#607](https://github.com/hexide-io/HexIDE/issues/607).**
    Escape and a person's close leave it up, as measured in
    [Closing the run-time error dialog](vb6-fidelity-oracle/closing-the-run-time-error-dialog.md).
    HexIDE still shows a close box, refused, where VB6 has none. A close from code still takes Debug.
  - **Whether `Err` holds the error** at the break is unmeasured, and HexIDE leaves it as it was.
  - **A form's `Terminate`, and a class's `Initialize` and `Terminate`,** are not entries. An error a form's Terminate
    leaves unhandled is reported as before, and the run carries on.

  D22 records the later compile-error halt at the executing statement; D27 records the former class-error default
  divergence and the unmeasured shapes that still differ.

### D27. Error Trapping defaults to Break in Class Module (resolved for measured shapes)
- **VB6:** under the IDE's default Error Trapping, *Break in Class Module*, a class method with no handler of its own
  that raises an error stops in the class, even when its caller has an active `On Error`. The caller's handler never
  runs. Under *Break on Unhandled Errors*, and in every compiled program, native and p-code, the caller's handler
  catches it (measured, `docs/vb6-fidelity-oracle/an-unhandled-run-time-error.md`, c1). A form counts as a class module here.
- **HexIDE:** the default now follows VB6 for a class called directly from a standard module or form (#5303).
  Break on Unhandled Errors restores caller handling; a made program retains that behaviour.
  The original decision and its correction are recorded below.
- **Why:** a deliberate exception to the rule that HexIDE matches the IDE where the two differ (decided 2026-10-15,
  recorded on #1011). The default stops code that handles its own errors, and following it would mean building
  "Continue from a break hands the error to the caller's handler".
  - **That second half was an assumption, and VB6 doesn't do it.** Measured 2026-11-21
    (`docs/vb6-fidelity-oracle/the-error-trapping-option.md`): Continue from the in-class break retries the class's
    statement, and the caller's handler never runs.
  - **So following the default needs no hand-off,** only the break in the class.
  - **The default decision was superseded by #5303** after #1070 added the choice.
- **Status:** the default is Break in Class Module, matching VB6 for the measured direct class-to-standard-module/form
  caller shapes. Unmeasured shapes still keep the caller's handler under the default, pending measurement.
  Break on All Errors overrides standard-module handlers; Break on Unhandled Errors and made programs keep caller handling.
- **Numbered D24 when the decision was recorded** on #1011's branch, and renumbered when merging main brought in main's
  D24, the header-line breakpoint, which came first.

---

## Line numbering

### D24. No breakpoint or bookmark on a header line or a member's `Attribute` line
- **VB6:** the case could not arise for a line VB6 loaded: it hid the header and every `Attribute` line at load,
  an orphan's included, where HexIDE shows an orphan as editable text that takes a mark, which is never hit.
  One exception is measured: an `Attribute` line pasted into the code window stays code, shown in red, until
  the module is reloaded (V4 in [the measurement](vb6-fidelity-oracle/member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md)), where HexIDE reads one pasted
  directly under a declaration as a run at once and refuses a mark on it. Whether VB6 lets a breakpoint be set
  on such a red line is **unmeasured**.
- **HexIDE:** F9, Debug ▸ Toggle Breakpoint, Ctrl+F2 and a click in either gutter set no mark on such a line,
  and the status bar says why. A click on a folded header lands on the fold's first line, which is the
  header's, and is refused the same way. `set_breakpoints`, `set_bookmarks`, `run_to_cursor` and
  `set_next_statement` refuse those lines and reply with where the code starts. A form held read-only as a
  whole is not a read-only region, and takes breakpoints in its code as before. Run To Cursor from the Debug
  menu is **not** refused there: it behaves as from any other line that never executes, running until
  something else stops it. Set Next Statement from the menu already refuses any line that is not a statement.
- **A mark can still be on such a line, and can still be removed.** This row used to say that only an older
  sidecar could have left one there. Task 3.17 made that untrue: the sidecar's load drops a mark on a
  read-only line, and logs it (`UserSidecarService.OffReadOnlyLines`). Since #884, file-relative header
  marks from versions 2 and 3 are retained at their file lines; member Attribute marks are still dropped. What can still put
  one there is an edit making its line read-only, a whole-text replacement or a reload. In an open code
  window, breakpoints and bookmarks follow their statements through edits, undo and redo (#1053, #5334).
  Three routes remain:
  - a whole-text replacement (`ReplaceBody`, including `set_file_content`), or an add-in's edit with no
    code window open, leaves stored mark numbers unchanged;
  - an edit that makes the marked line itself read-only. An orphaned `Attribute` line is not a region, so it
    takes a mark, and it locks the moment it comes to describe a member (`ReadOnlyRegions.Verdict`). A
    procedure attribute describes any procedure declared on the line above, whatever its qualifier names. A
    `VB_Var` attribute describes the variable it names, declared on the line above in the declarations section,
    or the one variable that line declares once the name it carries is declared nowhere in the module, so
    deleting a declaration elsewhere can lock it. An `Attribute` line typed over a marked line directly under
    `Public Sub Halt()` is read-only from its first `.`, and one pasted there is read-only at once. An
    `Attribute` line typed or pasted directly below the header, dotted or not, joins the header, with any blank
    lines between them (`ReadOnlyRegions.HeaderLineCount`), and so does a mark on it; typed, it joins at the
    first character after `Attribute `;
  - a reload after an external change, which moves marks by the change in the header's length alone (for a
    form, its designer block's), so lines the change added or removed below it move under them. VB6 adding
    an `Attribute` line directly under a procedure's declaration puts it on the number of a breakpoint on
    the procedure's first statement.

  The original edit routes were probed headlessly through `CodeEditorViewModel` on 2026-10-14; #1053
  now tests breakpoint following and the whole-text/bookmark exceptions through the document. The reload
  route and the remaining read-only transitions are read from `FileReloader` and `ReadOnlyRegions`. Such a mark is never hit: the debugger passes over an `Attribute` statement, and an
  `Attribute` line in a procedure without its `= value` is a syntax error, so the run never starts (both
  probed through the interpreter's `DebugController` that day). The gutter does not draw it while its run is
  folded, nor while the header is folded unless it is on the header's first line: both margins draw a mark
  only on the first line of each row the window shows, a folded run is hidden in its declaration's row, and a
  folded header is one row that starts at the top of the file. Unfolded, F9, Ctrl+F2 or a click in the gutter
  beside the line removes it, as do Clear All Breakpoints, Clear All Bookmarks, and `set_breakpoints` or
  `set_bookmarks` with it left out; a set that keeps it is accepted, so a read-then-write round trip is never
  refused. Left alone, a member Attribute mark lasts until the project is next opened, when the sidecar's load
  drops it; a header mark saved in version 3 remains counted from the file's top (#884).
- **Why:** those lines never execute, so a breakpoint there is never hit and Run To Cursor would run to the end;
  and folded, the header is one visible line standing for many, so a mark set there would land on a line the
  developer cannot see.
- **Status:** **by design** (#273 tasks 3.12 and 3.17). That an edit or a reload can still leave a mark on a
  read-only line follows from marks not following their lines: nothing in the IDE anchors a mark to its text.

### D25. Line numbers count from the top of the file, header included
- **VB6:** the code window never showed a file's header — a form's designer block, a class's `VERSION`/`BEGIN`
  block, and every `Attribute` line it loaded — so nothing the developer saw was numbered from it. VB6's code
  window had no line-number margin, and its status bar counts the code view as `/make`'s `Line N` does, 1-based
  where that is 0-based, so neither the header nor any `Attribute` line VB6 hid is counted: C1's caret on
  `Total = mSum`, below a hidden run, read `Ln 7`, and V1's read `Ln 4` on the blank line under a described
  variable. A pasted `Attribute` line, which VB6 holds as code until a reload, is counted (V4). All three are
  in [the measurement](vb6-fidelity-oracle/member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md), *What `Line N` counts, refined*. When task 3.16 recorded this
  row it called the status bar **unmeasured**, because `/make` cannot answer it; phase 4's IDE sessions on the
  oracle have measured it since.
- **HexIDE:** the code window holds the whole file: the header read-only, greyed and, when longer than one
  line, folded, and each member's `Attribute` lines read-only, greyed and folded under the line they describe.
  Every line number it shows or reports counts from the file's first line, every one of those lines included:
  the line-number margin, the status bar, breakpoints, bookmarks, the current-statement bar, the Call Stack,
  Run To Cursor, Set Next Statement, and the automation and add-in surfaces. In a class with the standard
  header the first line of code is line 14.
- **Why:** one numbering is the point of holding the whole file. A second, code-relative numbering anywhere
  would put back exactly the translation the change removed, and two places disagreeing by the header's length
  is the bug class that motivated it (hexide-io/HexIDE#273). VB6's compiler is the one exception: `/make`
  reports a line in its own code view, every `Attribute` line excluded, and that number is converted where the
  log is parsed and nowhere else ([the measurement](vb6-fidelity-oracle/what-make-writes-to-out-and-what-line-n-counts.md)). That conversion is one line off
  below a continued `Attribute` line ([#968](https://github.com/hexide-io/HexIDE/issues/968)).
- **Status:** **by design** (#273 tasks 3.6 and 3.16). A sidecar written before the change counts from the
  first line of code, and is migrated as its project opens, each mark moved down onto the statement it was set
  on (task 3.17). Sidecar version 3 anchors code marks after the full header, so a conflicted external header
  change that never reaches the stores no longer moves those marks on reopen (#884). Its stored offsets are
  converted at the persistence boundary; the stores and every public surface still use file lines. New forms,
  including a project template's `Form1`, hold their header from creation
  ([#885](https://github.com/hexide-io/HexIDE/issues/885)). Breakpoints and bookmarks set before the first save
  reopen on the same statements; version 3 needs no additional numbering record.
- **Numbered D23 when task 3.16 recorded it**, and renumbered in #273's documentation pass: merging main brought
  in main's own D23 (#1011, cited from `VBWindowContext`), which came first.

### D26. Designer changes during an in-box run are shut out (#870)
- **VB6:** running and paused projects hide the form designer, Toolbox, Properties and Form Layout; View Object
  and their View commands are greyed. At End the designer returns behind the code window. Measured in SP6:
  [the oracle rows](vb6-fidelity-oracle/the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#a-forms-designer-while-a-run-is-paused-2026-11-21-870-ide-sp6).
- **HexIDE:** in-box runs suspend designer tabs without losing their undo history or selection, hide the design
  tools without saving the temporary layout, disable the opening commands and refuse designer automation.
  Suspending the focused designer keeps the other View commands and their keys reachable, by focusing the
  remaining active document or the main view. At every run end the tabs and previously visible tools return.
  This prevents designer header changes moving
  breakpoints while the interpreter still uses the text it parsed at start.
- **Status:** **fixed**, #870. External debug sessions keep their existing behaviour; their line identities
  belong to the adapter. UserControl design-time execution, Add's break-mode submenu and Project Explorer's
  Save, Save As, Remove and Print remain outside this change.

---

### D32. Watch context outside break mode (#2290)
- **VB6:** module-wide watches cannot see procedure locals. An undefined name shows
  `<Expression not defined in context>` with type `Empty`, including at design time and after End.
  A valid but inactive context shows `<Out of context>` with type `Empty`.
  [Measured table](vb6-fidelity-oracle/a-watch-and-its-context.md).
- **HexIDE:** paused watches now respect the stored module/procedure scope and read a caller's frame.
  Outside break mode all rows still show the localized out-of-context value. At design time and after
  End their type is `Empty`; while running it remains blank (running-state refresh was not measured).
- **Why, design time and after End: out of bounds, by design.** With nothing running there is no frame to
  look a name up in, so telling `<Expression not defined in context>` from `<Out of context>` means asking whether
  the name is declared anywhere. That is the undeclared-name question the CST-not-AST boundary in CLAUDE.md walls, the
  same one that keeps `VbScopeAnalyzer`'s Option Explicit check compiled out. Restricting it to a bare name doesn't
  change what it asks. The pre-pass's tables can't answer it either: a procedure's locals aren't collected until it
  runs, so a lookup there would confidently call a local undefined, which is worse than today's text. A language
  engine over the LSP seam, such as RDCore, is where that answer would come from. Ruled on #2290, 2026-11-16.
- **Where a new watch starts:** in the procedure with the caret, for Add Watch and Quick Watch alike, as measured in
  [#8397](vb6-fidelity-oracle/a-watch-and-its-context.md#where-add-watch-and-quick-watch-start-by-the-caret-2026-12-24-8397-ide-sp6). It took the paused procedure before, or (All Procedures).
- **Stored context:** Add Watch and Edit Watch let the user choose a Module and a Procedure and store the
  resulting context ([#4354](https://github.com/hexide-io/HexIDE/issues/4354)). The Module list also offers
  (All Modules), as measured in #4452.
- **Status:** **partial by design** for design-time and after-End name resolution (above). Cross-module
  contexts are measured and followed since #4481: a procedure's or class's watch
  reads its frame below the paused one in any module, and a standard module's watch is live wherever the program is
  paused. Recursion, frames more than one level down across modules and running-state refresh were not measured and
  keep their previous behavior. *Break When Value Is True* has since been measured for each kind of value (2026-11-21,
  `docs/vb6-fidelity-oracle/break-when-value-is-true.md`), and HexIDE follows those break counts now, apart from the
  String `"0"`, which keeps not breaking
  because no defensible rule explains VB6's repeated breaks ([#869](https://github.com/hexide-io/HexIDE/issues/869)).
  The Watches window's `<Type mismatch>` display for unconvertible Strings remains outside that fix.

### D34. A watch on (All Modules), or on a standard module, doesn't evaluate in design mode (#4452, #4481)
- **VB6:** a watch added with Module (All Modules) evaluates in design mode as well as at a break. Before the program
  runs, a standard module's `Public g As Long` reads 0 / Long and `1 + 1` reads 2 / Integer (measured on #4452). So does
  a watch scoped to a standard module: `g` at `Module1` reads 0 / Long (measured on #4481). A watch scoped to a class
  or to a procedure reads `<Out of context>` (hexide-int, vb6.exe SP6;
  [the oracle page](vb6-fidelity-oracle/a-watch-and-its-context.md)).
- **HexIDE:** while paused it evaluates as VB6's does, against the project's Public module-level names only. Outside
  break mode it reads `<Out of context>`, like every other watch.
- **Why:** HexIDE evaluates only in break mode, and its Immediate window doesn't evaluate in design mode either
  (`DebugController.EvaluateAsync` returns nothing unless paused). Building design-mode evaluation for watches alone
  was ruled out (supervisor, #4452, 2026-11-17).
- **Status:** divergence by decision.

### D35. The Watches window lists watches in the order they were added (#4543) — fixed
- **VB6:** the rows sort by Context, then Expression, a blank Context first and Expression case-sensitive: added as `v` at
  `Class1.X(Let)`, `m` at `Class1` and `g` at `Module1`, they read `m`, `v`, `g` (measured, hexide-int, vb6.exe SP6;
  [the oracle page](vb6-fidelity-oracle/a-watch-and-its-context.md)).
- **HexIDE:** read `v`, `m`, `g`, the order they were added in (live, 2026-11-18, found checking #4481). Since #4543 the
  interpreter's rows sort by the displayed Context, then Expression, ordinal and stable, and `get_watches` follows them:
  the same three read `m`, `v`, `g` (live, 2026-11-18). External debugger watches keep the order added; nothing is
  measured for them.
- **Status:** **fixed** (#4543). Contexts that differ only in case, ties, and when VB6 re-sorts are unmeasured.

### D30. Locals rows beyond what is measured (#2329, #2700)
- **VB6, measured** (hexide-int, #2289, #2329, #2700; oracle #2698 and #2702):
  - **The Type column** gives a live object's declared type, then its class: `Object/Class1`, `Timer/Timer` for a control
    under `Me`, `Variant/Object/Class1` in a Variant. `Nothing` reads as the declared type alone, and an array as its
    element type and bounds, `Class1(1 to 2)`.
  - **A class instance** lists its variables and its properties, sorted by name.
  - **A control** lists the members its type has, and no others. A Timer's seven are on #2329.
- **HexIDE:** all of the above for variables, members, array elements, `Item` rows and a Timer's `Parent`, since #2700.
  What differs:
  - **A class instance's properties aren't listed,** only its variables: reading a `Property Get` runs the program's code,
    which can't run while it is paused (D15).
  - **Every control but a Timer** lists every property HexIDE can read, and a raising read shows no type.
  - **A watch's value keeps its own type,** as `Class1`, since an expression has no declaration. VB6's watch rows carry the
    declared type where they've been measured, which is a Font's, `StdFont/Font` for a variable `As StdFont`, and a
    Date's, `Variant/Date` ([2026-12-22](vb6-fidelity-oracle/object-rows-in-the-locals-window.md#a-font-in-the-locals-and-watches-windows-2026-12-22-7571-ide-sp6)). A watch on any other object isn't measured.
  - **A module's variables keep their declaration order,** where an object's members are sorted. VB6's module row isn't
    measured with variables in it.
  - **An array of more than one dimension** writes its bounds as `Long(1 to 2, 0 to 3)`, which is inferred, not measured.
    So are an undimensioned array's `String()` and an empty one's `String(0 to -1)`.
  - **A Variant holding an array** keeps HexIDE's earlier row, `v()` of type `Integer()`, since VB6's isn't measured.
  - **A UDT** reads as its type name, `TPoint`, as before. VB6's isn't measured.
  - **`Me`'s own row** reads as its class alone, `Class1` in a class's method and `Form1` on a form, as before. VB6's isn't
    measured for either.
- **Why:** each control's member list, and the declared types its rows show, have to be measured on `vb6.exe` one class at
  a time.
- **Status:** **open**.
  - Other controls' member lists follow as each is measured.
  - `get_locals` marks a row that reopens an object open above it, such as a Timer's `Parent` under `Me`, with `repeats`,
    and leaves its children out. The Locals window opens it, as VB6's does.

### D36. Cancelling a host while Main is loading a form can re-show its closed window
- **Observed in HexIDE's headless host during #4449:** run Main containing `Form1.Show`, pause inside Form_Load,
  then call the debugger's Stop and cancel the host before pumping the dispatcher. Awaiting the run raises
  `InvalidOperationException: Cannot re-show a closed window`. The resumed Show reaches a view the host already closed.
- **VB6:** this exact cancellation sequence is not measured; no VB6 stop position or error value is inferred here.
- **Status:** **open**, discovered in test teardown. The stepping tests finish Show with Continue before cancelling
  their host. A live check must determine whether the IDE's End path can reach the same host-lifetime race.

---

## Deferred debugger surfaces (not divergences yet — just not built)

Immediate USER-CALL execution (calling a user Sub/Function from the Immediate window — the deadlock-prone part, D15;
assignment/Set landed in P7c, D14); hit counts (additive Evolution
item — VB6's watch-based Break-When-True/Changed shipped in P6b). Condition… edits per-line expressions
with gutter glyphs/tooltips and sidecar persistence (#2914). Interpreter runs evaluate these expressions
in the executing frame using the read-only watch evaluator, skip false results and stop with the expression
and error in Immediate on evaluation failure (#3005); capable DAP adapters evaluate them. Tracked in
[`MISSING_FEATURES.md`](MISSING_FEATURES.md) and the spec's v2 list (P8). Serious/compiled debugging belongs to a
compiled backend over DAP. *(Landed since this list was written: Watches + Break-When-True/Changed + Data Tips (P6), Run To Cursor
+ Set Next Statement + Immediate assignment/Set (P7), the Locals property/control surface incl. the form-`Me` +
child-control tree (P8 + D7 residual-1/3, D7 now RESOLVED).)*

### D38. Edits outside an open code window retain stored mark numbers
- **VB6:** breakpoints and bookmarks followed statements through the measured inserts, deletes above,
  paste, Enter, and undo. Deleting the marked line removed both. The measured join removed the breakpoint
  and kept the bookmark on the joined line. See the [breakpoint measurement](vb6-fidelity-oracle/a-breakpoint-through-edits-above-it.md)
  and [bookmark measurement PR](https://github.com/hexide-io/HexIDE/pull/5387). Closed-window edits, break
  mode, edits in another procedure, and save/reload were unmeasured.
- **HexIDE:** #1053 and #5334 follow breakpoints and bookmarks through an open window's document changes.
  An add-in's edit to a closed document and whole-text replacements retain the stored numbers. An active
  external debugger owns its breakpoints, so those edits are ignored by the interpreter breakpoint store.
  Explicit header refreshes still shift marks in closed documents.
- **Scope:** other edit shapes use the #1053 rule and have no additional VB6 measurements.

### D40. Start With Full Compile finds a missing Sub only when it runs (#7311)
- **VB6:** Start With Full Compile compiles the whole project before any code runs, with Compile On Demand on,
  including a form nothing shows and a class nothing creates. A procedure that doesn't compile, or calls a Sub that
  doesn't exist, is reported at once, and after OK the IDE is in design mode.
  [SP6, measured 2026-12-18](vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md#start-with-full-compile-ctrlf5-2026-12-18-7311)
- **HexIDE:** Ctrl+F5 parses every module of the project before any code runs, so a syntax or block error anywhere
  refuses the start, names its module, and opens it at the line. A call to a Sub that doesn't exist is still found
  only when it runs, because telling it before running needs binding.

### D41. A fix during a deferred compile halt is taken only inside the procedure's body (#7312)
- **VB6:** removing the bad line during the break and pressing F5 ran the fixed procedure from its first
  statement with the arguments already evaluated. [SP6 case C](vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md#a-syntax-error-beside-procedures-that-compile-2026-12-17-7204)
- **HexIDE:** a code-window edit within the deferred procedure's body lands without the reset prompt, and
  Continue runs a confined fix. The declaration, its `End` line, another procedure or module, and a
  line-count change above another procedure, accessor or `Declare` still prompt. Paste also prompts
  when the body has a fixed line count. VB6 applies many edits outside this range live in break mode (D2).
- **Refused fixes:** if a body edit changes which code a `#Const` makes active outside the procedure, or
  changes a member's `Attribute` lines, Continue repeats the previous error at the declaration.

### D42. A click that breaks in Validate goes through on Continue (#7947)
- **VB6:** not measured in its IDE. A compiled program that waits at a MsgBox inside Validate gives the target its MouseDown and the focus, and
  no Click ([measured](vb6-fidelity-oracle/validate-and-leaving-a-control.md)).
- **HexIDE:** keeps the press while the program is stopped inside the control's Validate. Continue, or stepping to the handler's end, then gives
  the target the whole click, its Click included, if the button was let go on the form. A second click made meanwhile does nothing.
- **Why:** a person who breaks there and goes on expects the button they pressed to work.
- **Status:** by decision, until VB6's IDE is measured.
