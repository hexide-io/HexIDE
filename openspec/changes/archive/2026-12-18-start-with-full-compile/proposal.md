# Start With Full Compile compiles the whole project first (#7311)

## Why

Ctrl+F5, Start With Full Compile, ran the same command as F5. Since #7204, F5 runs a program whose procedure doesn't
parse, and raises the error only when that procedure is first called. So Ctrl+F5 deferred too, and the command did
nothing its name says.

- **VB6, measured 2026-12-18 on SP6 with Compile On Demand on:** Ctrl+F5 refused the start at once, in design mode,
  for an `End If` with no block `If` in the startup form's Timer handler, in a standard module beside a Sub that
  compiles, in a form nothing shows, and in a class nothing creates. It did the same for a call to a Sub that doesn't
  exist. F5 ran the code that compiles first, and never reached the unshown form's error at all. See "Start With Full
  Compile, Ctrl+F5" in `docs/vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md` (oracle PR #7425).
- **HexIDE's interpreter already parses every module of the project when it builds a program,** forms, classes and
  hosted controls included. With #7204's deferral off, a syntax error anywhere fails the start before anything runs,
  as a made program does.

## What changes

- **Core:** `IRunEngine` gains `Prepare(ProjectDefinition, RunPreparation)`, and `RunPreparation` says whether to
  compile everything first. It names no language. Its default builds as F5 does, so an engine with no separate compile
  step needn't implement it, and Start With Full Compile then starts as F5 would. The question about code from outside
  this computer is asked before either `Prepare`, so no gate moves.
- **The forwarder** that stands between the runner and a registered engine passes the request on. Left to the
  interface's default, it would have answered the request itself, as F5.
- **The runner** takes a `fullCompile` flag on its one start path, and only the Ctrl+F5 command sets it. F8, Run To
  Cursor and Restart keep F5's behaviour, because VB6's wasn't measured for them. `run_project` and an add-in's
  `RunProject` keep F5's too.
- **The interpreter's engine** turns #7204's deferral off when asked, at all three of its start shapes: a form, Sub
  Main, and an MDI child.

## What stays a divergence

- **A missing Sub** still surfaces only when it's called. Telling it before running needs binding, which HexIDE
  doesn't do (D40).
- **The IDE stays in design mode** after the refusal, as VB6 does, and opens the failing module at its line where it
  can. VB6 selects the offending code. That's IDE interaction, free under the UX fidelity line.

## Capabilities

- `run-engine`:
  - ADDED: "Start With Full Compile SHALL ask the engine to compile everything first".
- `interpreter-debugger`:
  - MODIFIED: "A procedure that doesn't parse SHALL wait for its first call in an IDE run", now F5's alone, with
    Start With Full Compile refusing instead.

## Impact

- **Security row:** a new member on Core's `IRunEngine` and a new Core type, reviewed by the supervisor before it was
  built (2026-12-18). No grant changes.
- **Code:** `IRunEngine.cs` and Core's public API file, `RunEngineForwarder`, `ProjectRunnerService` and its
  interface, `MainViewViewModel`'s Ctrl+F5 command, and `InterpreterRunEngine`.
- **Docs:** D40 narrows to a missing Sub, and MISSING_FEATURES' two Ctrl+F5 rows follow, once oracle PR #7425 is on
  main, since both touch the same lines.
