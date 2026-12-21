# Edit and Continue comes through an engine that can patch a running program (#7478)

## Why

Jen decided on 2026-12-20 (`q-edit-continue-stance-1219`, A) that Edit and Continue comes to HexIDE through an engine
that can patch a running program, and the IDE shows what that engine offers. HexIDE's own interpreter doesn't build it.
Until an engine does, HexIDE leads with fast restarts: compile on demand (#7204), Start With Full Compile (#7311) and
keeping a deferred fix (#7312).

[#7478](https://github.com/hexide-io/HexIDE/issues/7478) asks for the design only. Nothing is built before it's agreed.

## What this covers

The issue's five questions, each answered in design.md against main at `edccd6ba9`:
1. **Advertising:** how an engine says it takes edits made while the program is stopped. In-box engines say it through
   `IDebugController`, and an external one through its launch or its adapter. Per stop or per session.
2. **Asking:** how the IDE hands the engine those edits, and the three answers it gets back: applied, applied by
   restarting a procedure, or refused.
3. **Refusal:** a refused edit falls back to VB6's reset prompt, as today.
4. **The in-box interpreter:** what it keeps (D41), and what the IDE shows when no engine offers Edit and Continue.
5. **The docs:** which rows of `debugger-vb6-divergences.md` and `MISSING_FEATURES.md` change.

## Decisions this rests on

- **Jen, 2026-12-20** (`q-edit-continue-stance-1219`, A): through an engine, with fast restarts meanwhile. Option C,
  making the tree-walking interpreter resume after an edit, wasn't chosen.
- **Jen, 2026-12-21** (`q-enc-advertise-1221`, A): an external session's launch says whether its adapter applies saved
  edits, as `appliesSavedEditsOnResume`.
- **Jen, 2026-12-21** (`q-enc-save-1221`, A): before such a resume, the IDE saves the modules edited since the stop.
- **The language-analysis boundary** (CLAUDE.md): HexIDE doesn't judge whether an edit can be applied. That needs a
  bound model of the program, which is the engine's.
- **The run-engine spec:** the debugger's contract in Core names nothing of any one engine's.

## What changes

- **Core:** a stop says whether its engine takes edits made at it, and when a resume is refused, the engine says why.
  It also says when an edit was applied by restarting a procedure.
- **The code window:** while the program is stopped at a stop that takes edits, an edit lands without the reset prompt.
  A refusal at the next resume brings the prompt back, with the engine's reason.
- **External sessions:** a launch says its adapter applies saved edits when the program resumes. The IDE then doesn't
  prompt while stopped, and gets the edited files to the adapter before each resume. Today a keystroke during an
  external session prompts, so an adapter's Edit and Continue can't be reached from the keyboard (#7502).
- **The in-box interpreter:** unchanged. It takes no edits beyond D41's, so the reset prompt stays for everything else.

## Impact

- **Specs:**
  - `interpreter-debugger`: the reset prompt's requirement gains the new exception.
  - `run-engine`: two requirements are added, for the stop's answer and for a refused resume.
  - `dap-client`: one requirement is added, for a launch whose adapter applies saved edits.
- **Code, once built:**
  - Core's `StoppedInfo` and `IDebugController`;
  - the code window's reset prompt;
  - `ExternalDebugService`;
  - the launch-file reader.
- **Docs, once built:** the rows design.md section 6 lists. #7479 has the wording of D1 and
  `MISSING_FEATURES.md`'s Edit-and-Continue row in flight, so this change leaves those files alone.
- **Risk:** low. Nothing changes until an engine or a launch says it takes edits, and none does today. RDCore's
  adapter applies saved edits, but its launch entries don't say so yet.
