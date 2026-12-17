# At F5, a procedure that doesn't parse waits for its first call (#7204)

## Why

A compile error inside one procedure stops the whole program at F5. VB6's IDE, with Compile On Demand on (its
default), runs the program and raises the error only when that procedure is first called.

- **The corpus:** on #7036's rerun, 3 of 196 projects stopped at load with "End If without block If". In each, a form's
  event Sub really has an `End If` with no block `If` open (#7204).
- **VB6, measured 2026-12-17:** a form whose Timer handler holds an orphan `End If` runs. `Form_Load` and a sibling
  Sub in the same form run, and the box comes when the Timer fires, before the handler's first statement. The same
  holds in a standard module. See "A syntax error beside procedures that compile" in
  `docs/vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md`.
- **HexIDE on main:** a module parses whole, and one failure ends the start before anything runs (D22's HexIDE bullet
  in `docs/debugger-vb6-divergences.md`). That is VB6 with Compile On Demand off, which isn't its default.

It also shrinks HexIDE's own grammar gaps, such as #7133's shapes, from a stop of the whole project to a stop at that
procedure's first call. The gap stays a gap. It stops later, which interpreter-core's "An error VB6 reports before
running" allows.

## What changes

- **In an IDE run,** when a module's parse fails inside one procedure's body, and that procedure's own text fails to
  parse alone, the interpreter parses the module again with that body left out. The procedure stays declared.
- **Its first call** raises the parse failure's compile error, after the caller's arguments are evaluated and before
  any of the procedure's own statements run. It halts through D22's halt, breaking on the procedure's declaration
  line with the error's own line given. Continue raises it again without evaluating the arguments again.
- **Still a failed start:** a failure outside any procedure, on a declaration, in a procedure with no `End`, or one the
  procedure's own text doesn't reproduce.
- **Made programs** keep parsing every module whole and refusing, as `/make` does.
- **The corpus smoke check** gains an F5 mode whose outcome counts deferred procedures, so a deferred error isn't
  counted as a pass.
- **Optional, its own slice:** the start names what it deferred, for `run_project`'s note. That needs a Core field, so
  it's a security row (design.md section 5).

## Capabilities

- `interpreter-debugger`:
  - ADDED: "A procedure that doesn't parse SHALL wait for its first call in an IDE run".
  - ADDED: "A deferred compile error SHALL halt at its procedure's declaration".
  - ADDED: "A deferred compile error on the start path SHALL halt a started run".
  - MODIFIED: "Compile errors outside the IDE run-time halt path".
- `interpreter-core`:
  - MODIFIED: "Parse-time compile errors carry their file location", whose failed-start scenario now covers only a
    failure that still fails the start.

## Impact

- **Code:**
  - `BasicInterpreter.BuildModule` and `ParseFailureMessage`, which share the statement split;
  - `PrePass` and `ProcedureInfo`;
  - `BasicInterpreter.RunProcedure` and `StatementExecutor`'s compile halt;
  - `InterpreterRunEngine` and `VBLoader`, which pass the option;
  - the corpus smoke runner.
- **Not a security change** in slices 1 to 3: no Core surface, no grant. Slice 4's Core field is.
- **Docs:** D22 is reworded, and new divergence rows cover Ctrl+F5 and a fix made during the halt.
- **The CST-not-AST rule:** finding a procedure's extent by its tokens is collection. Nothing relates one symbol to
  another.
