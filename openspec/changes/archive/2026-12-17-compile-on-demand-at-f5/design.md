# At F5, a procedure that doesn't parse waits for its first call: design (#7204)

hexide-int owns the interpreter and agreed the seams below on 2026-12-17. Their five changes are folded in.

## What main has (read at 977b9b708)

- **Parsing a module:** `BasicInterpreter.BuildModule` applies conditional compilation, then calls `Parse` on the
  preprocessed text, and `PrePass` walks the tree. `Parse` runs SLL first, then LL. Its error listener,
  `SyntaxError`, throws a `VBCompileErrorException` whose message comes from `ParseFailureMessage.Classify` and whose
  `Line` is the classified line. So the first failure ends the module, and the module ends the start.
- **The failed start:** `InterpreterRunEngine.PrepareForm` catches that exception and returns `RunStart.Failed`.
  `PrepareProjectEntry` does the same for Sub Main.
- **Calling a procedure:** `BasicInterpreter.RunProcedure` is the single sink for every user procedure, Property
  accessor and lifecycle hook, events included. It probes the stack, arranges named arguments, binds parameters,
  then walks the body. It already copes with a procedure whose `Body` is null.
- **The compile halt (D22):** `StatementExecutor` catches a `VBCompileErrorException`, and `HaltOnCompileError` awaits
  the IDE's host, provided `CompileHaltsHere()` finds that executor on the activation stack. Continue retries the
  statement.
- **Made programs:** `VBLoader.RunMadeProgram`, which `HexIDE.Standalone` and the corpus smoke runner
  (`ProjectSmokeRunner`) both call.
- **Ctrl+F5:** Start With Full Compile runs the same command as F5 (`MainViewViewModel`).

## What VB6 does (measured 2026-12-17, SP6, Compile On Demand on)

From "A syntax error beside procedures that compile" in
`docs/vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md`:
- **The program runs.** A sibling of the broken procedure runs, in the same form and in the same standard module.
- **The box comes at the procedure's first call,** before any of its own statements.
- **The caller's arguments are evaluated before the box,** and only once, even across a fix and F5.
- **After OK,** the IDE is in break mode, with the execution point on the procedure's declaration line and the
  offending line selected.
- **A broken `Form_Load` is still a run:** *[run]*, the box before the form shows, then *[break]*.
- **A fix made during the break, then F5,** runs the procedure from its first statement.

## 1. Isolating the procedure (collection, not binding)

When `Parse` throws a `VBCompileErrorException` with a `Line`, and the interpreter was built for an IDE run (section
4):

1. **Find procedure extents by statement.** Lex the preprocessed text with no throwing listener, and split it into
   statements as `ParseFailureMessage.Classify` already does, with that split pulled out so both share it. A
   procedure's extent runs from its declaration statement, which may continue over several lines with ` _`, to its
   `End Sub`, `End Function` or `End Property` statement.
2. **Defer only when all of these hold:**
   - the failure's line falls after the declaration statement's last token and at or before the `End` statement;
   - both the classified line and the parser's own offending token fall in that extent, so a misclassification can't
     blame a valid procedure;
   - no second declaration opens before the `End` (as with "Expected End Sub").
3. **Confirm the blame.** Parse the extent alone, with every other line blanked. If it parses, the fault lies
   elsewhere, such as an unclosed block in the procedure before, and the start fails as today. So a valid procedure
   never raises a compile error VB6 wouldn't.
4. **Blank the body** in the preprocessed text, the same text `Parse` sees: every character of the body's statements
   becomes a space and line breaks stay, so every line and column keeps its number. **Keep `Attribute` statements**,
   such as `Attribute Foo.VB_UserMemId = 0`. `PrePass` finds a default member by walking the body, and without it a
   call through the object would raise 438 rather than the compile error.
5. **Record** the error's message, line and `ParserDetail` against the procedure's name and accessor, and parse again.

**The start still fails** when the failure is outside any procedure, on a declaration line, after a declaration with
no `End`, in a procedure whose own text parses, or again in a procedure already blanked. `OtherDialectRefusal` stays a
whole-module refusal: a wrong dialect isn't one procedure's fault.

**The cost** comes only on failure: a module with k broken procedures takes k + 1 module parses and k extent parses.
A clean module parses once, as today.

**Why it's in bounds:** this finds where a procedure starts and ends from its tokens, which is collection. Nothing
relates one symbol to another, and the CST-not-AST rule allows it.

## 2. Raising the error at the first call

- **`ProcedureInfo`** gains an init-only `DeferredCompileError`, which `PrePass` sets from the record in section 1.
- **In `RunProcedure`,** a procedure with one raises it as a `VBCompileErrorException` after the stack probes and
  before any parameter is bound. So no coercion error (13) can come first, though VB6 would never raise one, since the
  procedure never compiled. The caller's arguments are evaluated at the call site, so they have been evaluated once by
  then, as measured. Named arguments' order against the error isn't measured. They're evaluated before it, like the
  others.
- **The halt** pushes the callee's frame, with an empty environment, and halts through `HaltOnCompileError` with the
  break on the declaration line. The exception's `Line` gives the error's own line for the selection, so the halt
  needs no new field in Core.
  - **Continue and F8** halt again from the same place. The caller's statement isn't run again, so its arguments
    aren't evaluated again.
  - **End** throws, and the frame pops in the usual `finally`.
  - **Set Next Statement** refuses there, because the body has no statements.
  - **The Locals window** is empty for that frame.
  - **The call stack** names the broken procedure, as VB6's execution point does.
- **A fix made during the halt** still meets the reset prompt ("Editing code during a run SHALL offer VB6's reset
  prompt"). VB6 would run the fixed procedure. That's a new divergence row, not built here: since the procedure has
  never run, rebuilding it on Continue looks possible, but it's a follow-up (#7312).

## 3. The start path

When the first call is on the start path (`Form_Load`, `Sub Main`, a class's `Initialize`), VB6 has started the run
and breaks.
- **What's specified:** HexIDE does the same: the run has started, and the deferred error halts it, rather than
  `PrepareForm`'s catch turning it into a failed start.
- **The first slice checks** whether the halt host is live during the start's synchronous part. If it isn't, the slice
  keeps a failed start that names the procedure and its error. A divergence row records that until a follow-up makes
  it halt.
- **A lifecycle hook met while the run ends** (`Form_Unload`, `Terminate`) is unmeasured. It takes the existing route,
  which reports the error and finishes ending.

## 4. Who turns it on

- **The option:** a Runtime-internal `compileOnDemand` flag. `InterpreterRunEngine.Prepare` and the corpus
  worker's `VBLoader.RunAtF5ForCorpus` entry enable it, passing it through to `VBProgram` and `BasicInterpreter`.
  It defaults to off, so every other path fails closed:
  - `RunMadeProgram`, and so `HexIDE.Standalone` and the smoke runner's made-program mode;
  - the browser runner;
  - the tests' own entry points.
- **No Core surface:** `IRunEngine.Prepare` is unchanged.
- **Ctrl+F5 defers too,** because it runs the same command as F5. VB6's Start With Full Compile compiles everything
  first (reasoned, not measured). A new divergence row records it. A language-neutral "compile everything first"
  option on `IRunEngine.Prepare` is a later change (#7311), with its own security row. The shell doesn't learn about the
  Basic provider to tell the two apart.
- **Compile On Demand as a setting** (VB6's Options, General) is out of scope. F5 behaves as its default, on.

## 5. Saying what was deferred (optional slice, security row; not now)

**The supervisor's review (2026-12-17): not now.** It stays out of slices 1 to 3. If it comes, it arrives as its own
security draft, with hexide-mcp's wording.

VB6 says nothing at the start: the error waits for the call. The code window's language-server diagnostics already
mark the line, so the IDE's own UI stays as VB6's.
- **For automation,** `run_project`'s note should name each deferred procedure, its module and its error. Otherwise an
  agent reads "running" and meets a halt later with no warning.
- **The cost:** the note is built from `RunStart`, so this needs a language-neutral, optional list on `RunStart`, such
  as "left for its first call". That's Core surface, so it's a security row for the supervisor's review.
- **hexide-mcp to agree** the note's wording and the tool description's change. The description currently says a
  syntax error in any module fails the start.
- **If it's declined,** slices 1 to 3 stand without it.
- **hexide-mcp's answer (2026-12-17):** it takes the MCP half once the field exists, and sees no route without a Core
  field: diagnostics come from a language server and don't say what the engine left for later. Its proposals:
  - **The field:** an optional list on `RunStart`, `DeferredUntilFirstCall`, each entry with a document, a member, a
    line and a message. Null or empty means nothing was deferred.
  - **The description:** "A start fails on an error the engine reports before running. An engine that compiles on
    demand may start anyway, leaving a procedure that doesn't compile to raise its error when it's first called; the
    reply lists each one."
  - **The note:** "Running, but N procedures don't compile and will stop the run when first called: " then each
    member as `get_call_stack` names it, with its line and message. At most 10, then "and N more". Nothing is added
    when the list is empty.

## 6. The corpus smoke check

`ProjectSmokeRunner` runs made programs, which keep refusing. So #7036's three projects stay stops there, which is
right for a made program.
- **An F5 mode** builds with `compileOnDemand` on and records each deferred procedure beside the run's outcome. A run
  with any deferral is never reported as "ran to completion" alone.
- **The reruns' headline is the F5 mode** (the supervisor, 2026-12-17), since that's what someone pressing F5 gets,
  and it's what the cliff is about. Each project adds two columns: the procedures deferred, and what made-program mode
  would have stopped on.

## 7. Divergence rows and docs (with slice 1)

- **D22:** its "Why" says that finding the error at procedure entry would need binding. That holds for a missing Sub,
  not for a parse failure, which is known at load. Its HexIDE bullet gains the deferred case.
- **New rows:**
  - Ctrl+F5 defers, as F5 does (section 4).
  - A fix made during the halt meets the reset prompt (section 2).
  - If slice 1 can't halt on the start path, a broken `Form_Load` is a failed start (section 3).
- **`docs/MISSING_LANGUAGE.md` and `interpreter-gaps.md`:** check whether any row describes a parse failure as
  stopping the whole program. Rows for HexIDE's own grammar gaps then stop at the procedure.

## Out of scope

- Binding errors, such as a call to a missing Sub, keep halting at the statement (D22). Finding them at procedure entry
  would need binding.
- Background Compile, and Compile On Demand as a setting.

## Sizes (T-shirt)

| Slice | What | Size | Owner |
|---|---|---|---|
| 1 | Isolation, deferral, the halt at the declaration, made programs refusing, D22 and the new rows | L | int |
| 2 | The start path halting (section 3), if slice 1 leaves it a failed start | S to M | int |
| 3 | The smoke runner's F5 mode, its headline, with the two columns | S | int |
| 4 | Naming what was deferred at the start (section 5), Core surface, security; not now | S to M | mcp, if it comes |
