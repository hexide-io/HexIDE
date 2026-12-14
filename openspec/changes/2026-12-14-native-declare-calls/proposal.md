# Call Declare'd native functions, in the runner only

Design-record issue: [#6383](https://github.com/hexide-io/HexIDE/issues/6383). This change is the first consumer of
`2026-12-14-run-programs-in-a-runner-process` (#6805, PR #7000). Its decision 8 puts native calls in the runner and
names this change as the place their marshalling is designed.

## Why

On Windows, a call to a function declared with `Declare ... Lib` is refused as "Sub or Function not defined"
(`IDE/HexIDE.Runtime/Interpreter/BasicInterpreter.cs:2275-2278` at `01e6fc9a1`). It was the largest single cause of a
refused run when a sample of real programs was ranked on 2026-12-14. The benchmark that compares engines times each one
with `QueryPerformanceCounter` through a `Declare`, so HexIDE.Basic's row can't use the same driver as the others.

Jen decided on 2026-12-07 (`q-native-declare-1207`) that native calls come after programs run out of the IDE's process.
PR #7000 designs that process. This change designs what runs in it.

## What Changes

Everything below is **Proposed** for review. This change records a design and implements nothing.

- **Native calls run only in a process that isn't the IDE's,** and only in a 32-bit one for VB6 code:
  - the x86 runner F5 uses once #7000 lands;
  - an x86 build of `HexIDE.Standalone`, which a made program and the benchmark's headless run use.
  The IDE's process never loads a program's library, and keeps today's refusal.
- **A call is made through a function pointer,** with a calling stub generated once per signature. No native
  dependency is added.
- **Marshalling follows VB6's rules, row by row as measured.** Scalars, `ByRef` scalars, `ByVal` and `ByRef` `String`
  with VB6's ANSI conversion and copy-back, user-defined types with VB6's layout, `As Any`, and `Err.LastDllError`. Each
  row ships only once the oracle has measured it.
- **VB6's errors:** 53 for a missing library and 453 for a missing entry point (both already measured), 49 for a bad
  calling convention (to measure). A crash inside a library ends the runner, which #7000 reports as the run's end.
- **The pilot is `QueryPerformanceCounter`** and `QueryPerformanceFrequency`, then `GetTickCount`.
- **A form's `hWnd`** becomes its real window handle in the runner. A control's `hWnd` stays #1081's decision.
- **Not in this change:** `AddressOf` callbacks, and `VarPtr`, `StrPtr` and `ObjPtr` as real addresses. Each has a
  follow-up, and until then a fake pointer can't reach a library (decision 7).

## Capabilities

### New Capabilities

- `native-calls`: where a program's `Declare`d functions may run, how arguments and results cross, and the errors VB6
  gives.

### Modified Capabilities

None. `program-runner`'s "Native calls SHALL run only in a runner" requirement, in #7000, is the boundary this works
inside.

## Impact

`HexIDE.Runtime` gains a native-call engine behind a host capability that only an x86 runner or standalone process
enables. Its test projects gain x86-only tests, on #6806's leg. `docs/MISSING_LANGUAGE.md`'s `Declare` and
`Err.LastDllError` rows change, and so does the oracle, row by row. Nothing changes in the IDE's process or any file
format.

## Policy questions for Jen

None beyond #7000's. The ordering follows her 12-07 decision, since native calls run only outside the IDE's process.
Running them in an x86 `HexIDE.Standalone` before F5 moves to the runner is within that decision.

## Considered and rejected

- **libffi or another native call library:** a native dependency per platform, with its licence to record, for a
  problem .NET's own function-pointer calls already solve.
- **Native calls in a 64-bit process for VB6 code:** VB6 code passes addresses and handles as 32-bit `Long`s, so a
  pointer passed `ByVal ... As Long` would be truncated. That's a wrong value, not an error.
- **In the IDE's process behind a setting:** the 12-07 decision rules it out, and a crash would take the IDE down.
