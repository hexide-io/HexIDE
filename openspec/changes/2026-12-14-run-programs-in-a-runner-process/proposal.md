# Run programs in a runner process, at the project's bitness

Design-record issue: [#6805](https://github.com/hexide-io/HexIDE/issues/6805). The decision it records is the Team
Desk's `q-692-32bit-build-1210` (2026-12-12): programs run in a separate runner process, which is 32-bit under WoW64 when
the project needs it; the IDE stays 64-bit; no win-x86 IDE and no 32-bit Windows; the runner draws the forms if that can
be made to work, and the decision is revisited if it can't.

## Why

Everything a program does today happens inside the IDE's process, on the IDE's UI thread (`IRunEngine`: "What runs a
project inside the IDE when F5 starts it", `IDE/HexIDE.Core/IDE/IRunEngine.cs:8` at `01e6fc9a1`). That blocks three
things the project needs:
- **Native calls.** A `Declare` call is refused as "Sub or Function not defined" (#6383). It was the largest single cause
  of a refused run when a sample of real programs was ranked on 2026-12-14. VB6 code passes pointers and handles as 32-bit `Long`s, so it needs a 32-bit process, and a native call
  that corrupts memory must not take the IDE down with it.
- **Bitness per project.** VBA7 projects choose 32- or 64-bit (#1548). One process has one bitness.
- **One code path for F5 and a made program.** Make EXE already ships `HexIDE.Standalone`, which runs a program on its
  own. F5 runs it another way, inside the IDE, so dialogs, theme and start-up differ between the two today.

## What Changes

Everything below is **Proposed** for review. This change records a design and implements nothing.

- **On the desktop, F5 runs every program in a runner process,** a build of `HexIDE.Standalone`, on Windows, Linux and
  macOS alike. On Windows a VB6 project's runner is x86, under WoW64, and the IDE is unchanged at x64 or Arm64. The
  in-process engine remains for the designer's preview, and the browser host is left as it is.
- **The runner stays warm** once started, for the rest of the session, one per bitness, and starts each run afresh inside
  it. A crash or a hang ends the runner, not the IDE, and the IDE reports it as the run's end.
- **The channel is two inherited anonymous pipes** carrying the Debug Adapter Protocol through `HexIDE.Dap`. They're
  named on the runner's command line and are never its standard streams, so a program's own writes can't reach them.
  Nothing listens anywhere.
- **Debugging goes over DAP.** The IDE implements Core's `IDebugController` over a DAP session, so the debug views and the
  automation tools keep one contract, and add-ins' external engines can use the same path. No Basic-only protocol is
  added.
- **The program's windows and dialogs live in the runner,** made by the same code a made program uses. The IDE sends the
  project as its in-memory model stands, and the program's region, and receives its output, its Shell launches and its
  errors.
- **The automation tools forward** to the runner over the same channel, only through the automation grant.
- **`Declare` calls are built in the runner,** never in the IDE's process (#6383), as the first payoff.
- **The run-engine seam changes once:** `IRunEngine.Prepare` becomes an asynchronous start that takes a run request. That
  includes #6812's "program to start when debugging a library". The Basic provider still registers one engine, and the
  part that starts a runner and guards its channel is the IDE's own.
- **It begins with F5 in a process of its own and no debugger,** switched off by default. Debugging, the automation tools
  and native calls follow in that order of sections.

## Capabilities

### New Capabilities

- `program-runner`: the process a program runs in, its bitness, lifetime and failure, what crosses to and from the IDE,
  and how debugging and automation reach it.

### Modified Capabilities

- `run-engine`: F5's engine starts a run asynchronously from a request, and a program's Shell launches and the user's
  region cross the process boundary rather than sharing Core's statics.

## Impact

`HexIDE.Standalone` gains a hosted mode, behind a DAP adapter. `HexIDE.Dap` gains a server side. The IDE's run service,
debug views and automation tools move from the in-process `IDebugController` to one over DAP, and its debug views lose
their parallel external path. The runtime's dialogs gain the print, color and font dialogs that `HexIDE.Standalone`
refuses today. `publish.yml` publishes a win-x86 runner into the Windows x64 and Arm64 packages. Make EXE copies the
runner of the project's bitness. No VB6 file format changes. The language server is untouched.

## Policy questions for Jen

These are hers, on the Team Desk. Each is cheap to reverse until it's built, so each card carries a default that applies
after 24 hours.
1. **`q-6805-all-os`: one runner on every desktop OS.** The runner is needed for bitness on Windows only. Running every
   program in it everywhere gives one debug path and crash isolation, at the cost of the start latency below.
   Decided 2026-12-18: Jen chose every desktop OS.
2. **`q-6805-warm`: keep the runner warm.** A fresh runner per F5 costs about 2 s for an empty form, and about 8 s for
   `demo/notepad-forms`, where a cold parse is 2.5 s of it (measured, #6997). A warm one costs one idle process, about
   180 MB, for the session. Decided 2026-12-18: Jen chose warm.
3. **`q-6805-size`: the download.** The x86 runner, single-file and self-contained as the x64 one is, measured
   115.8 MB. Shipping it inside each Windows package roughly adds that to the download. A smaller layout isn't measured.
   Decided 2026-12-18: Jen chose to accept it for the alpha, and to measure a shared x86 runtime as a later slice.

## Considered and rejected

- **A win-x86 build of the IDE.** Ruled out by the decision: one process has one bitness, and Avalonia lists x86 only
  under Tier 3, which is the runner's exposure but needn't be the IDE's.
- **A COM-only broker.** Dropped in the decision: `Declare` code that points into the program's own memory can't work
  across processes.
- **A narrower protocol than DAP, remoting `IDebugController` itself.** It would be a third debug path, used only by the
  Basic provider. Jen's 2026-12-12 direction (`a-polyglot-direction-1212`) is that no language gets special treatment
  in the IDE. DAP is the protocol the IDE already speaks to every other engine.
- **Keeping the in-process engine for F5 on Linux and macOS.** That's two debug paths on the desktop. See question 1.
