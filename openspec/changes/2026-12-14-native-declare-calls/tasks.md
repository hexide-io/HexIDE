## 1. Review and measure

- [ ] 1.1 The supervisor reviews this design for security (decisions 1, 2, 6 and 7) before any slice is briefed. Its
      slices stay with Claude sessions.
- [ ] 1.2 Measure decision 10's rows on the oracle, native code and p-code, and record them in
      `docs/vb6-fidelity-oracle/` before the slice each one gates.

## 2. The engine's frame (security review before merge)

- [ ] 2.0 Make #6806's x86 leg a required check before this slice merges, since every native-call test runs only there.
- [ ] 2.1 The host capability: enabled only by a 32-bit runner or `HexIDE.Standalone` process; the IDE's process never
      enables it, with a test that a `Declare` there loads no library. A runner that loaded a program's library is retired
      at the run's end.
- [ ] 2.2 A 64-bit process refuses a native call, naming #6383 and its bitness.
- [ ] 2.3 The reserved no-access range for `VarPtr` and `StrPtr` identities, keeping #2622's relations; a `VarPtr`,
      `StrPtr` or `ObjPtr` call as an argument's whole expression refused by name.
- [ ] 2.4 The loader: the program's folder then system directories, never HexIDE's folder, the current directory or
      `PATH`; errors 53 and 453 as measured, and anything else that fails to load refused until row 11 is measured; on
      Windows, at x86, with a test for a planted DLL. A divergence row for the current directory and `PATH`. A `Lib` with
      an absolute path loads as given; a relative one with a directory part is resolved against `App.Path` by the loader;
      UNC and `\\?\` paths are allowed. A test plants a DLL in the current directory under a name the project uses and
      checks it's never loaded.

## 3. The pilot

- [ ] 3.0 #7015 has merged: a direct `HexIDE.Standalone` run of sources honours download marks, with
      `--allow-downloaded`. Tell the benchmark's owner the harness needs the flag.

- [ ] 3.1 A spike first: a `calli` to `QueryPerformanceCounter` in an x86 `HexIDE.Standalone`. Then the stub per
      signature, cached; `ByRef` scalars by copy-in and copy-out; `Long` and `Currency`
      results; `Err.LastDllError`.
- [ ] 3.2 `QueryPerformanceFrequency`, `QueryPerformanceCounter` and `GetTickCount` as x86 tests, and the benchmark's
      driver run through an x86 `HexIDE.Standalone`.

## 4. The rest of the marshalling, each row once measured

- [ ] 4.1 `ByVal` scalars and the remaining results.
- [ ] 4.2 `ByVal` and `ByRef` `String`, with the ANSI code page and copy-back.
- [ ] 4.3 User-defined types, array elements and `As Any`.
- [ ] 4.4 Error 49, after a spike on reading the stack pointer around the call.

## 5. Handles

- [ ] 5.1 A form's `hWnd` from its window handle, in a runner; a control's stays #1081's decision.

## 6. Docs

- [ ] 6.1 `docs/MISSING_LANGUAGE.md`'s `Declare`, `Err.LastDllError`, `VarPtr` and `StrPtr` rows; `docs/interpreter-gaps.md`
      if it lists native calls; a divergence row for copy-in and copy-out against a callee that keeps an address.
- [ ] 6.2 `openspec archive`, then write `native-calls`' `## Purpose`: where a program's `Declare`d functions may run, how
      arguments and results cross, and the errors VB6 gives.
