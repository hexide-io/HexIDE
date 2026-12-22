# Edit and Continue through an engine: design (#7478)

Read on main at `edccd6ba9` (2026-12-20). Where a line says "reasoned", it was not measured.

## What main has

### The in-box route already advertises and asks, for one case

- **The stop says what may be edited.** `StoppedInfo.EditableLines` (`IDE/HexIDE.Core/Debugging/IDebugController.cs:139-140`)
  carries the lines an edit may change without ending the run. Only a deferred compile halt sets it
  (`IDE/HexIDE.Runtime/Interpreter/BasicInterpreter.CompileOnDemand.cs:188`).
- **The engine takes the text itself on Continue.** The interpreter reads the module's current text through its
  `ModuleText` host and rebuilds the procedure (`BasicInterpreter.CompileOnDemand.cs:179-180`). That is D41 in
  `docs/debugger-vb6-divergences.md`.
- **A refused fix shows up as a repeated halt.** "Continue repeats the previous error at the declaration" (D41). There
  is no channel in Core for "your edit was refused", so a refusal looks like the same stop again.
- **The contract names no engine** (`run-engine`'s "The debugger's front end SHALL use a contract in Core"), and
  this design keeps it that way.

### The reset prompt fires for every other edit, external sessions included

- **The prompt:** `CodeEditorView` arms it on the first keystroke while `IsProjectRunning`
  (`IDE/HexIDE/Forms/Views/CodeEditorView.axaml.cs:1951-1960`). OK publishes `EndProjectRequestedEvent`; Cancel puts the
  code back (`:2084-2112`).
- **External sessions count as running:** `IsProjectRunning` is true while one is active
  (`IDE/HexIDE/Forms/ViewModels/CodeEditorViewModel.cs:130`). `EndProject` stops the external session
  (`IDE/HexIDE/IDE/ProjectRunnerService.cs:634`).
- **So typing can't reach an adapter's Edit and Continue.** OK ends the session, and Cancel takes the edit back. This
  is reasoned from the code, not yet checked live, and filed as #7502. `docs/debug-launch.md`'s "Edits reach the program only through the adapter"
  tells the reader to edit while stopped, save and step. #2914's measured edit probably reached RDCore by a route that doesn't prompt,
  such as an automation edit (#3191); #2914 doesn't say which.

### The external route: RDCore's adapter already does it, on its own terms

Measured against RDCore `84278aea` on 2026-11-02 and 11-03 (#2910, #2914; `docs/debug-launch.md`'s "Edits reach the
program only through the adapter"):
- **When:** it reads the saved sources as the program resumes, before `continue`, `next`, `stepIn`, `stepOut` and
  `goto`. An unsaved edit doesn't reach it.
- **Refusal:** an edit it can't apply refuses the resume with error -32000, and the program stays stopped. HexIDE
  already keeps the stack, locals and current line on a refused resume, and prints the message in Immediate
  (`IDE/HexIDE/Debugging/ExternalDebugService.cs:287-320`).
- **Applied:** it sends `invalidated` after applying a saved edit, just before that resume's `stopped`.
- **It advertises nothing for this.** That's no omission on its part: the protocol has no field for it.

### The Debug Adapter Protocol has no Edit and Continue

The official schema at the commit HexIDE pins (`d2387e875a1ec4c2ed9964edea22617c81651cc0`, SHA-256 matching
`DapSpecificationModel.cs:10`, read 2026-12-21) has:
- no request and no capability for editing a running program;
- only `restartFrame` with `supportsRestartFrame`, which restarts a frame and has nothing to do with edits;
- no `additionalProperties: false` on `Capabilities`, so an adapter may send a field of its own.

## The rules every answer keeps

1. **The IDE never judges an edit.** Whether an edit can be applied to a running program is binding: which procedures
   it touches, whether a declaration changed shape, and what is on the stack. That's the engine's (CLAUDE.md's
   language-analysis boundary). The IDE only carries the edit and shows the answer.
2. **No silent stale code.** An edit the IDE lets land without the prompt must either reach the program or be refused
   where the developer sees it. A program that quietly runs the old code while the editor shows the new is the
   "wrong value that runs" the interpreter's guardrail forbids, moved to the debugger.
3. **Nothing changes until something says it takes edits.** With no engine or launch declaring it, every route behaves
   as today, D2 included.

## 1. Advertising: per stop for in-box engines, per session for external ones

- **In-box: per stop.** `StoppedInfo` gains `TakesEditsOnResume`.
  - **True:** any edit made while stopped there lands without the prompt, and the engine judges the lot at the next
    resume.
  - **`EditableLines`** stays as it is: a narrower promise, lines only, for engines that can take only a confined fix.
  - **Precedence:** when both are set, `TakesEditsOnResume` wins.
  - **Why per stop:** an engine may take edits at a breakpoint and not at a halt inside a `With` block or an event
    handler, and only the engine knows. D41 is already per stop.
- **External: per session.** DAP gives an adapter nowhere to say it (see above), so the launch says it:
  - **The field:** `AddinLaunchConfiguration` and the launch file gain `appliesSavedEditsOnResume` (bool, default
    false).
  - **Who writes it:** whoever writes the launch states it, as they already state the adapter and its arguments. That
    is the add-in that contributes the launch, or the user's own launch file.
  - **Only the launch says it.** Jen chose this on open question 1 (A, 2026-12-21). A field an adapter sends in
    `initialize`'s reply doesn't count; taking one would be a later change, and a request to a neighbour.
- **Per edit:** nothing is asked per keystroke. That's the same eagerness gap D3 records, and asking an engine at every
  keystroke would ask for a bound model mid-edit.
- **While running, not stopped:** the prompt stays for every engine. VB6's code window takes no typing in run mode,
  and an engine judges edits only at a resume.

## 2. Asking: the next resume carries the edits, and three answers come back

- **When it's asked:** an edit lands while stopped. The next Continue, step, Run To Cursor or Set Next Statement is the
  ask, and the engine takes the edited text then. In-box engines read it through the `ModuleText` host, as D41 does
  today. An external adapter reads the saved files (section 4). There is no separate "apply" request, because neither
  route has one.
- **Applied:** the program resumes on the new code.
  - **Breakpoints:** before the resume, the IDE sends the edited modules' breakpoints again, at the lines the editor now
    shows. Their markers already follow statements through edits, and an engine's breakpoints are keyed by line
    (reasoned).
  - **The run's note:** the "documents changed since the run started" note (`IDE/HexIDE/Debugging/RunScope.cs:150`)
    drops the documents the engine took, since the run now has them.
- **Applied by restarting a procedure:** the engine reports which procedures it restarted from their first statement,
  through a new `IDebugController` event, `EditsApplied`. That's what VB6 did with a deferred fix (D41's SP6 case C).
  The IDE prints one line in Immediate naming them, because their statements before the edit run a second time, side
  effects included. The developer has to know that.
- **Refused:** the engine refuses the resume and the program stays where it stopped. A new event, `ResumeRefused`,
  carries the engine's reason and, where it has one, the module and line. External sessions map a refused resume to it
  (DAP's error reply). D41's in-box refusal maps to it too, replacing the repeated halt.

## 3. Refusal falls back to the reset prompt

- **The prompt:** on `ResumeRefused`, the IDE prints the engine's reason in Immediate, then asks VB6's own question,
  "This action will reset your project, proceed anyway?" with OK and Cancel (D2's wording, `en.json:1196`).
- **OK** ends the run and keeps the edits, as D2's OK does.
- **Cancel keeps the edits and leaves the program stopped.** D2's Cancel puts the line back, but that judgement comes at
  the keystroke, for one edit. A refusal here comes at the resume, for every edit since the stop, some of them maybe
  saved already. So nothing is reverted: the developer can undo what the engine refused, or fix it, and resume again.
  That's a new divergence row (section 6).
- **Repeats:** each refused resume asks again. The developer can End at any time.

## 4. External sessions

- **#7502 is fixed by section 1.** While stopped in a session whose launch says `appliesSavedEditsOnResume`, an edit
  lands without the prompt. Every other session keeps the prompt.
- **Getting the edit to the adapter.** The adapter reads saved files, so an unsaved edit would run as the old code and
  break rule 2. Open question 2 decided how (Jen, 2026-12-21):
  - **(a), chosen:** the IDE saves the modules edited since the stop, as Ctrl+S would, just before the resume, and says
    so in Immediate.
  - **(b), not chosen:** saving stays the developer's step. A resume with unsaved edits in the session's sources is held
    back with a message saying what to save.
  - **Either way:** a resume never goes ahead while an edit the developer believes is live is unsaved.
- **Under (a): what triggers the save, and where it writes.** The supervisor raised this ahead of review, 2026-12-21.
  - **The trigger** is all three together:
    - a resume (Continue, a step, Run To Cursor, Set Next Statement);
    - in a session whose launch says `appliesSavedEditsOnResume`;
    - with a module edited since the program stopped.
    Nothing else saves: not the edit itself, and not a session whose launch says nothing.
  - **What it writes:** only those modules, each to the file it was loaded from, through Ctrl+S's own save path.
    - No other file and no other folder is written.
    - Every check Ctrl+S makes applies unchanged, including a module that can't be saved faithfully and a save outside
      the project's folder.
    - There's no second write path to keep in step.
  - **A save that would ask or refuse holds the resume.** That covers a module Ctrl+S would ask about, refuse, or fail to
    write, and a module with no file yet, whose save would need the picker. The resume is held, as under (b), and
    Immediate names the module. The save never asks a question of its own.
  - **Code from outside this computer runs through a resume only once allowed** (the supervisor's review, 2026-12-22).
    The start's question covered the files the project had then, and a module added or pasted during the break was never
    asked about. So before anything is saved or sent, every file of the loaded projects' code that hasn't been allowed is
    put to the question F5 asks, read as the start reads them (`CodeTrust.Unapproved`). That covers every file, not only
    the ones about to be saved: the adapter runs what is on disk, so a module added and saved into the project during the
    break, which no code window edited, is asked about too (the supervisor's review of #7616). A No holds the resume,
    saves nothing, and says so in Immediate. A question already open holds the resume too. A file allowed at the start
    isn't asked about again.
  - **A save keeps the download mark** (#7511, settled on the Team Desk, built by #7623): a downloaded file keeps its mark
    through a save until a Yes removes it, and the resume's save is Ctrl+S's own path, so it keeps it too. This replaces
    the hold this section first proposed for a module whose mark was seen, which predated #7511's answer.
- **Refusal:** RDCore's -32000 refusal becomes `ResumeRefused` with its message (section 3). An adapter that refuses
  with any other error is treated the same, because the program is stopped either way.
- **Applied:** `invalidated`, where the adapter sends it, confirms the edit was applied; nothing else does. An adapter
  that declared `appliesSavedEditsOnResume` and resumes without refusing is taken at its word.

## 5. The in-box interpreter, and when no engine offers it

- **The interpreter keeps D41 and nothing more.** Its stops never set `TakesEditsOnResume`, so the reset prompt stays
  for every other edit. Its D41 refusal moves onto `ResumeRefused`, so a refused fix is reported as one instead of a
  repeated halt.
- **When no engine offers it:** the IDE shows what it shows today, VB6's reset prompt (D2). No banner or menu item
  promises Edit and Continue. The fast-restart story (#7204, #7311, #7312) needs nothing new.
- **A later HexIDE.Basic machine with an explicit stack** would set `TakesEditsOnResume` on its stops and answer
  through the same events. That it could also lift the GoSub and Return limit is reasoned, not checked.

## 6. Docs that change once this is built

#7479 has D1 and `MISSING_FEATURES.md`'s Edit-and-Continue row in flight, so this change edits neither. The rows to
revisit when the slices land:

| Where | Today | After |
|---|---|---|
| `debugger-vb6-divergences.md` D1 | Permanent wall | The in-box interpreter's wall. An engine that takes edits on resume offers it. |
| D2 | The prompt for every edit | The prompt unless the stop's engine takes edits on resume. A refusal at resume brings it back. |
| D3 | Per keystroke, not line leave | Unchanged for D2. An engine that takes edits judges them at resume, later than VB6's line leave. |
| New row | (none) | Cancel after a refusal keeps the edits, where D2's Cancel puts the line back (section 3). |
| D41 | Refused fix repeats the halt | Refused fix is reported as a refusal (section 5). |
| `debug-launch.md`, "Edits reach the program only through the adapter" | "Save before you step" | What `appliesSavedEditsOnResume` does, and that the IDE saves the edited modules before a resume (open question 2). |
| `MISSING_FEATURES.md`'s Edit-and-Continue row | Per #7479 | Names the seam and the engines that use it. |

## 7. Not in scope

- Making the tree-walking interpreter resume after an edit (option C, not chosen).
- Edits while the program runs rather than stops (section 1).
- Design-surface edits, such as a form's layout during a run (D26 stays).
- Asking RDCore, or the DAP maintainers, for a capability field. Jen chose the launch field instead (open question 1).

## Questions Jen decided (2026-12-21)

1. **How an external adapter says it applies edits** (`q-enc-advertise-1221`). **Decided: A**, the launch says so,
   `appliesSavedEditsOnResume`. It needs nothing from RDCore, and RDCore's launch entries could set it today.
   - **Not chosen:** B, HexIDE also accepts a field an adapter sends in `initialize`'s reply and asks RDCore to send one;
     and C, only the adapter's own field.
2. **Who saves before the resume** (`q-enc-save-1221`). **Decided: (a)**, the IDE saves the edited modules, then
   resumes. Not chosen: (b), the developer saves, with the resume held until they have.

## Sizes (T-shirt), once agreed

- **Core:** `TakesEditsOnResume`, `ResumeRefused` and `EditsApplied`: S.
- **The code window:** no prompt at such a stop, and the prompt on refusal: M. That includes Cancel keeping the edits
  and resending breakpoints.
- **External:** the launch field, the save before a resume (question 2, (a)), and mapping the refusal: M. That fixes #7502. It's
  security work, since a launch-supplied field triggers saves, so it opens as a draft for the supervisor's review.
- **D41's refusal onto `ResumeRefused`:** S.
- **The docs rows:** S, after #7479.
