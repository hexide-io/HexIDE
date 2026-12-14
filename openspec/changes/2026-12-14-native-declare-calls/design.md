# Design

## Context

Read at `01e6fc9a1` (v0.10.0).

**How a `Declare` is handled today:**
- The pre-pass collects each `Declare` as a procedure with its library and its parameters' names and passing, without
  their types (`IDE/HexIDE.Runtime/Interpreter/PrePass.cs:585-605`). The declaration's own tree is kept as
  `Declaration`. That's symbol collection, which the language-analysis boundary sanctions.
- `RunProcedure` refuses a call to it (`BasicInterpreter.cs:2275-2289`):
  - on Windows, with the compile error "Sub or Function not defined";
  - elsewhere, for a library that isn't a `.so` or `.dylib`, with trappable error 53, "File not found: " and the
    library's name, after evaluating the arguments (#4820). `HasMissingDeclareLibrary` decides which
    (`ProcedureModel.cs:40-43`).

**What the oracle has already measured** (`docs/vb6-fidelity-oracle/a-declare-whose-library-or-entry-point-is-missing.md`):
- A library that isn't found raises **53**, "File not found: " and the library as written, with or without an `Alias`.
- A library that loads without the entry point raises **453**, "Can't find DLL entry point X in Y", naming the `Alias`
  when there is one.

**What surrounds it:**
- `VarPtr` and `StrPtr` return stable, distinct `Long` identities that aren't addresses (#2622).
- `Err.LastDllError` is always 0 (#2527).
- `AddressOf` throws "not implemented".
- Each is a row in `docs/MISSING_LANGUAGE.md`.

**What PR #7000 settles, and this change relies on:**
- VB6 code runs in a runner process, 32-bit for VB6 projects on Windows.
- The IDE never loads a program's library.
- The IDE treats the runner as untrusted.
- A crash in the runner ends the run, not the IDE.
- Code from outside the computer runs only after `untrusted-code`'s question, which is asked before any of the
  project's code runs.

## Goals / Non-Goals

**Goals:**
- Call a `Declare`d function with VB6's results for every argument kind measured, at x86.
- The pilot: `QueryPerformanceCounter` and `QueryPerformanceFrequency`, which the benchmark's driver uses.
- VB6's errors 53, 453 and 49, and `Err.LastDllError`.
- A form's `hWnd` as its real handle.

**Non-Goals:**
- `AddressOf` callbacks (later, decision 8).
- `VarPtr`, `StrPtr` and `ObjPtr` as real addresses (later, decision 7).
- 64-bit VBA7 calls with `PtrSafe` and `LongPtr` (#1548 and a later change).
- Native calls on Linux and macOS (#4820 keeps its error 53 there).
- `CDecl`, which is Mac VBA's.

## Decisions

### 1. Where a native call may run (Proposed)

- **The host enables native calls; the interpreter never enables itself.** A host capability, set by the process that
  runs the program, says native calls may be made.
  - Only a runner or a `HexIDE.Standalone` process sets it, and only when the process is 32-bit.
  - The IDE's process never sets it, and keeps today's "Sub or Function not defined" on Windows.
- **Why 32-bit only:** VB6 code passes addresses and handles as 32-bit `Long`s, in `ByVal ... As Long` parameters,
  `lParam`s and UDT fields. In a 64-bit process an address passed that way is truncated, which is a wrong value rather
  than an error.
  - So a 64-bit process refuses a native call with a `NotImplementedException` that names #6383 and the process's
    bitness.
- **A runner that loaded a program's library is retired at the run's end** (#7000, decision 3). A library stays loaded
  in its process, so a later run of another project could otherwise bind its own `Lib "foo.dll"` to the first project's
  copy, which would be a wrong value.
- **Order:**
  - The benchmark's headless run gets native calls first, through an x86 build of `HexIDE.Standalone`, published as
    #7000's measurement published one.
  - F5 gets them when #7000's runner lands.
  - A made program gets them when #7000's packaging slice ships the x86 runner.

### 2. The call (Proposed)

- **Loading:** `NativeLibrary.TryLoad`, then `NativeLibrary.TryGetExport` for the `Alias` or the name.
  - A library that isn't found raises 53, and a missing export raises 453, in the measured words.
  - **A library that's found but won't load** is a different case: the wrong bitness, a missing dependency, or a failed
    `DllMain`. VB6 is expected to give 48, "Error in loading DLL", but that's unmeasured, and decision 10's row 11
    measures it. The loader tells the cases apart by the Windows error the load left: "module not found" is 53, and
    anything else waits on that row. Until the row is measured, anything else is refused with an error naming #6383.
- **Library search:** the project's folder (`App.Path`) first, then Windows' system directories, through
  `LoadLibraryEx`'s default safe directories with the project folder added.
  - **It never searches HexIDE's own install folder, the current directory or `PATH`.**
  - **That's a deliberate divergence.** VB6's `LoadLibrary` also searched the current directory and `PATH`, as Windows'
    standard search order does. That's reasoned, not measured, and decision 10's row 9 measures it.
  - Where VB6 found a library only there, HexIDE raises 53. It's a refusal, never a wrong library, and
    `docs/debugger-vb6-divergences.md` gets the row.
  - A made program searched its own folder first, and its folder is `App.Path`. That's reasoned from Windows' search
    order, not measured, and row 9 measures it too.
- **A `Lib` value with a path in it** (the supervisor's security review):
  - **An absolute path** is loaded as given, as VB6 does.
  - **A relative path with a directory part,** such as `..\x.dll` or `sub\x.dll`, is resolved against `App.Path` only, and
    never against the current directory. `LoadLibraryEx` with the safe-search flags rejects a relative path that has a
    directory part (reasoned from its documentation, not tried), so the loader resolves it itself and loads the absolute
    result.
  - **A UNC path or a `\\?\` path** is allowed. The run's consent, `untrusted-code`'s question or #7015's flag, already
    covers what the program may reach, as a VB6 program could load from a share. That's a decision, not a #6908 miss.
  - **A test plants a DLL in the current directory** under a name the project's `Lib` uses, and checks that it is never
    the one loaded.
- **The stub:** a `DynamicMethod` that emits `calli` with the unmanaged `stdcall` convention. Its parameter and return
  types are the native ones the signature maps to (decision 3).
  - One stub is made per distinct signature and cached.
  - Neither `HexIDE.Standalone` nor the IDE publishes with AOT, so runtime code generation is available.
  - It should work at x86 and x64 alike, so the later 64-bit change can reuse it. That's reasoned from .NET's
    documentation, not tried. Slice 2 starts with a spike: a `calli` to `QueryPerformanceCounter` in the x86 runner
    #7000's measurement published.
- **`Err.LastDllError`:** the stub calls `Marshal.SetLastSystemError(0)` before the call and `GetLastSystemError()`
  right after it. The interpreter stores the value for `Err.LastDllError`.
- **Rejected:**
  - libffi, which is a native dependency and a licence row;
  - a fixed set of precompiled function-pointer shapes, which grows with every argument-type combination at x64.

### 3. Marshalling: VB6's types to native ones (Proposed; each row ships once measured)

| VB6 parameter | Passed | Rule | Measured? |
|---|---|---|---|
| `ByVal` `Long`, `Integer`, `Byte` | the value, widened to 32 bits | `Integer` sign-extends | to measure |
| `ByVal` `Boolean` | 16-bit `True` = -1, widened | as a `VARIANT_BOOL` | to measure |
| `ByVal` `Single`, `Double`, `Date` | the value; `Date` as its `Double` | | to measure |
| `ByVal` `Currency` | its 64-bit scaled integer | | to measure |
| `ByRef` any scalar | the address of a pinned copy, copied back after the call | copy-in and copy-out, so the caller's variable sees the callee's write | **the pilot:** `QueryPerformanceCounter(c As Currency)` |
| `ByVal` `String` | a pointer to an ANSI copy, null-terminated | converted through the program's ANSI code page, and **copied back** after the call, so a buffer such as `Space$(260)` sees what the callee wrote | to measure |
| `ByRef` `String` | a pointer to a pointer to an ANSI string | VB6's ANSI string in, converted back after | to measure |
| `vbNullString`, `ByVal` | a null pointer | | to measure |
| `ByVal 0&` to `As Any` | a null pointer | | to measure |
| `ByRef` user-defined type | the address of a native copy in VB6's layout, copied back | members aligned to their natural size, up to 4 bytes. A `String` member is an ANSI pointer, and a fixed-length one is inline | to measure |
| `ByRef` an array element `a(0)` | the address of a native copy of the array from that element on, copied back | the usual way to pass a buffer | to measure |
| `As Any` | `ByRef` or `ByVal` as the call site says | | to measure |
| a function's result: `Long`, `Integer`, `Byte`, `Boolean`, `Single`, `Double`, `Currency` | from the native return | | to measure |

- **Copy-in and copy-out stands in for real addresses.** Within one call, it's what VB6 does for `String` and
  observably equivalent for a scalar or a UDT. That's reasoned, not measured. It can't reproduce a callee that keeps
  the address after returning, which is decision 7's problem.
- **A row nobody has measured is refused,** with a `NotImplementedException` naming #6383 and the type. It's never
  guessed.

### 4. Errors (Proposed)

- **53 and 453:** as measured, raised before the call.
- **49, "Bad DLL calling convention":** VB6 compares the stack pointer before and after. That's reasoned, and it's to
  measure, for both native code and p-code, since the two may differ and p-code wins.
  - The stub can do the same at x86, by reading the stack pointer around the call in a small generated helper. Whether
    that's practical is the first spike of the marshalling slice.
  - Until then, a call with a wrong argument count can corrupt the runner's stack and end it.
- **An access violation inside a library** ends the runner, as it ends a VB6 program. #7000 reports that as the run's
  end, with the exit code.

### 5. A form's `hWnd` (Proposed)

- **A form's `hWnd`** is its top-level window's handle (`TryGetPlatformHandle`), which in an x86 runner fits a `Long`.
- **What a Windows message does to an Avalonia window** isn't measured, and differs from VB6 where Avalonia handles the
  message itself, as with `WM_SETTEXT` or a size message. The rows to measure are in decision 10.
- **A control's `hWnd`** stays #1081's decision: Avalonia draws controls without native child windows, so there's no
  handle to return.

### 6. Security (Proposed; reviewed before any lane builds it)

- **A `Declare` in code from outside the computer is native code** under `untrusted-code`'s question, wherever the
  IDE runs it.
  - "Every route that runs the code SHALL ask" names F5, F8, Run To Cursor, Start With Full Compile, Restart, an
    add-in's launch and Run with VB6. Each asks before the run is claimed, so before any `Declare` can be called.
  - **A made program isn't one of those routes, and needs none.** It's the user's own executable. Windows' download
    marking covers it as it covers any EXE, and a VB6 EXE made from the same code would run its native calls the same way.
  - **A direct run of a project's sources through `HexIDE.Standalone`,** which the benchmark's headless run is, honours
    the same marks under #7015. Standalone can't ask, so a run of sources carrying marks refuses before any code runs,
    unless it's given `--allow-downloaded`. That covers the whole run, not only native calls, and the gap exists on main
    today. **The native-call slices depend on #7015.** The benchmark's harness passes the flag knowingly.
- **Native code runs only in a runner or a standalone process,** which the IDE treats as untrusted (#7000, decision 4).
- **The library search** never includes HexIDE's install folder or the current directory (decision 2), so planting a
  DLL there can't reach a program's call.
- **No native call is made in the IDE's process, even to resolve a name.** A test asserts that a `Declare` in the IDE's
  process loads no library.

### 7. Fake pointers never reach a library (Proposed)

- **The risk:** `VarPtr` and `StrPtr` return identities that aren't addresses (#2622). Passed to a library as a
  `ByVal Long`, as `CopyMemory ByVal VarPtr(x)` does, an identity would be read as an address. That could write
  anywhere in the runner, and wrong values could follow silently.
- **The direct case is refused by name.** An argument whose expression is itself a call to `VarPtr`, `StrPtr` or
  `ObjPtr`, as in `CopyMemory ByVal VarPtr(x), ...`, is refused before the call, with an error naming the follow-up
  issue. No library is called.
- **The indirect case faults.** For an identity that reaches a library some other way, such as a variable that held one
  or a sum, identities are allocated inside an address range the runner reserves with no access (`VirtualAlloc`,
  `MEM_RESERVE`, `PAGE_NOACCESS`) in a process where native calls are enabled. A library that reads or writes through
  one faults at once, and the runner ends as for any access violation.
  - That's a clean end, never a silent wrong value.
  - Identities keep their #2622 relations: stable, distinct, and stepping by element size.
- **The later change** makes them real addresses of pinned storage, and with that, `CopyMemory` between two variables
  through `VarPtr`.

### 8. Callbacks: `AddressOf` (Proposed, later)

A callback needs a native entry point that calls back into the interpreter: `UnmanagedCallersOnly`, with a fixed set of
shapes, or a generated thunk. That belongs to a later change, once the forward call is in. `AddressOf` keeps throwing
"not implemented" until then.

### 9. Where the code lives (Proposed)

- **The native-call engine** lives in `HexIDE.Runtime`, under `Interpreter/Native/`. Only the host capability turns it
  on, and it's Windows-only code behind `OperatingSystem.IsWindows()`.
- **Its declarations are read from the `Declare`'s own tree** (`ProcedureInfo.Declaration`): each parameter's `As`
  type and its passing, and the result's type. That's still collection, not binding.
- **Native interop uses `LibraryImport`** where it declares anything itself (#608), and has no handwritten unsafe code
  beyond what the generated marshalling needs. The stub's `calli` is generated IL, not unsafe C#.

### 10. Oracle rows to measure first (Proposed)

Each is measured in VB6 SP6, native code and p-code, before the slice that depends on it ships:
1. **The pilot:**
   - `QueryPerformanceFrequency(f As Currency)` and `QueryPerformanceCounter(c As Currency)`: both return non-zero, and
     `f` is the frequency divided by 10,000;
   - `GetTickCount()`.
2. **`ByVal` scalars** through `MulDiv(a, b, c)` and `abs`-like round trips. Read `Boolean`'s value through a function
   that echoes its argument.
3. **`ByVal String`:**
   - `GetWindowsDirectoryA` into `Space$(260)`: what the variable holds after, and its length;
   - `lstrlenA(vbNullString)`;
   - `lstrlenA("")`.
4. **`ByRef String`,** through a function that writes into it.
5. **UDT layout:** `GetSystemTime(st As SYSTEMTIME)`, and a UDT of a `Byte` then a `Long` read back through
   `RtlMoveMemory` into a `Byte` array.
6. **`Err.LastDllError`** after `GetFileAttributesA("<missing path>")`: 2.
7. **Error 49:** calling a `cdecl` export with one argument, for example `msvcrt`'s `abs` declared as `stdcall`.
8. **An entry point named without its `A`:** `Declare Function GetWindowsDirectory Lib "kernel32" (...)` with no
   `Alias`. Is it 453, or bound to the `A` export?
9. **Library search:** a DLL beside the made EXE, against one in the current directory.
10. **A form's `hWnd`:** `IsWindow(Me.hWnd)`, `GetWindowTextA(Me.hWnd, ...)` against the caption, and
    `SetWindowTextA(Me.hWnd, "x")` then `Me.Caption`.
11. **A library found but not loadable:**
    - a 64-bit DLL from a 32-bit program;
    - a DLL whose own dependency is missing;
    - a DLL whose `DllMain` returns FALSE.
    For each, the error's number and words. 48 is the guess.
12. **Library search, extended:** a DLL found only in the current directory, and one only on `PATH` (row 9's
    divergence).

## Risks / Trade-offs

- **x86 only means the benchmark needs an x86 build** until #7000's packaging slice. It's one publish command, already
  measured in #7000's `measurement/`.
- **Copy-in and copy-out isn't an address.** A callee that keeps a pointer past the call, such as an asynchronous I/O
  buffer or a subclassing window procedure, sees a dead copy. That's recorded as a divergence, and those programs need
  the later change.
- **Generated stubs run unverified code paths in the runner.** A wrong signature mapping is a crash in the runner, not
  in the IDE, and every mapping row has a test at x86.

## Migration

Slices, each leaving `main` releasable; `tasks.md` lists them.
1. The host capability, the 64-bit refusal, the reserved identity range, and the loader: errors 53 and 453 on Windows,
   in an x86 process.
2. The pilot: `ByRef` scalars, `Long` and `Currency` results, and `Err.LastDllError`.
3. `ByVal` scalars and the remaining results.
4. Strings.
5. UDTs, array elements and `As Any`.
6. Error 49.
7. A form's `hWnd`.

## Open questions

- Can the stub check the stack pointer at x86 without native code of its own? That's slice 6's spike.
- Do any corpus programs depend on a `Declare` resolving through the `A` suffix with no `Alias`? Oracle row 8 decides
  the behaviour, and the sample's counts decide its priority.
