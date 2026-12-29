# Design

## Context

Read at `01e6fc9a1` (v0.10.0) unless a line says otherwise, and read again at `295762776` on 2026-12-26. A paragraph marked
**(12-26)** is what that second reading changed, and one marked **(12-28)** is what building the first part did; that code follows in a pull request of its own, so a name in
those may not be on main yet. **(12-29)** is what main has since. Line numbers are the first reading's, and names are given beside them.

**How a program runs today.**
- F5 reaches `ProjectRunnerService`, which claims the run and sets the debugger up. A run engine then builds the program
  (`IDE/HexIDE.Core/IDE/IRunEngine.cs`).
  - The engine's own description is "What runs a project inside the IDE when F5 starts it" (`:8`).
  - The IDE calls it "on the UI thread" (`:14`).
- The Basic provider's engine is the interpreter. The program's forms are Avalonia windows of the IDE's own application,
  and its debugger is the interpreter's `DebugController`, reached through Core's `IDebugController`.
  - The `run-engine` spec says that contract models the Debug Adapter Protocol's concepts, without its wire format.
- **(12-26) The engine is registered through the host.** The Basic provider hands it over with `RegisterRunEngine`
  (`IDE/HexIDE.Runtime/BasicProvider.cs`), and `RunEngineForwarder` passes each call on. Only an owner with a grant may
  register one, and one engine serves every project: while one registration holds, another is refused. The engine is
  given `RunEngineServices`: the IDE's side of a program's forms and dialogs, and two settings to read.
- **(12-26) A start does more than it did:**
  - `RunRequest.CompileEverythingFirst` asks for Start With Full Compile (#7311);
  - `RunStart.DeferredUntilFirstCall` names the procedures that don't compile and wait for their first call (#7297);
  - the engine may refuse a breakpoint on a line (`RefusesBreakpoint`).
- **(12-26) The IDE asks about code from outside the computer before it claims a run** (`ProjectRunnerService.RunProject`,
  its call to `AskFirst`), so before `RefusesToStart` or `PrepareAsync` reaches any engine.
- **An add-in's launch** is the other way a project runs: an External Debug Session over DAP.
  - It goes through `HexIDE.Dap`, whose `DapProcess` starts an adapter with its standard input and output redirected
    (`IDE/HexIDE.Dap/DapProcess.cs:27`, `:48-50`), and through `ExternalDebugService`
    (`IDE/HexIDE/Debugging/ExternalDebugService.cs`).
  - The IDE's run commands branch on it (`IDE/HexIDE/IDE/ProjectRunnerService.cs:70`, `:204`, `:225`), and it has no
    Restart (`:669`).
- **`HexIDE.Standalone` runs a program with no IDE.** Make EXE copies it in under the program's name.
  - Its CommonDialog refuses the print, color and font dialogs "outside the IDE"
    (`IDE/HexIDE.Runtime/StandaloneStandardLib.cs:122`, `:127`, `:133`, #4148).
- **The interpreter has no live Edit-and-Continue.** An edit while running asks VB6's reset question
  (`docs/debugger-vb6-divergences.md`, D1 and D2).
  - **(12-26)** An engine that can patch a running program may say so (#7478): `IDebugController` has `ResumeRefused` and
    `EditsApplied` for it, and a stop says whether it takes edits.

**Measured for this change** (2026-12-14, Windows, 150% scaling; `measurement/README.md` has the method and scripts):
- **The runner builds and draws at x86.** `HexIDE.Standalone` published for win-x86, as the release publishes win-x64, is
  a `PE32 ... Intel i386` single file of 115.8 MB. Its process reports WoW64.
  - `demo/battleship-forms` and `demo/notepad-forms`, captured by window handle, are **pixel-identical** to the x64
    runner's: 0 of 113,696 and 0 of 365,552 pixels differ, with a one-pixel positive control counting 1.
  - Option buttons, text boxes, labels with a mnemonic, a menu bar and an error box are among what they draw.
- **The runtime's suites pass as 32-bit processes on CI.** The `runtime (windows-x86, advisory)` job on `6b4673f72`
  (#6806) ran `HexIDE.Runtime.Tests` 16,193 passed, 65 skipped, 0 failed. It ran `HexIDE.Runtime.Integration.Tests`
  8,419 passed, 8 skipped, 0 failed.
  - That second suite draws with Skia for real (`UseHeadlessDrawing = false`,
    `IDE/HexIDE.Runtime.Integration.Tests/TestApp.cs:52`).
- **Start-up costs** (#6997).
  - **First window after a process start:** about 2 s for one empty form, and 7.7 to 10.1 s for
    `demo/notepad-forms`, the same at x86 and x64.
  - **`--check`, which opens no window:** 0.26 to 0.61 s.
  - **A cold parse of `frmNotepad`'s 344 lines:** 2.5 s, against 0.66 to 0.74 s warm.
- **Memory:** a running demo's working set was 175 to 197 MB at x86, and 219 to 249 MB at x64.

## Goals / Non-Goals

**Goals:**
- Run every desktop program out of the IDE's process, at the project's bitness on Windows.
- Keep breakpoints, stepping, the Immediate window, watches, the error halt, `Debug.Print`, and the automation tools
  working across the boundary.
- One runner for F5 and a made program.
- Build native calls (#6383) where they can't hurt the IDE.

**Non-Goals:**
- A win-x86 IDE, or 32-bit Windows as an operating system.
- Live Edit-and-Continue, which stays a recorded wall (D1).
- Out-of-process COM servers such as Excel, which already work across bitness.
- Running a program in the browser host.
- Which provider a project's Run and Make go to: that's #6812. Its pass stops at the call into the chosen run engine, and
  this one starts there (agreed with hexide-gen, 2026-12-14).

## Decisions

### 1. One runner, on every desktop OS (Decided 2026-12-18 by Jen; card `q-6805-all-os`)

- F5 on Windows, Linux and macOS runs the program in a runner process.
- The in-process engine stays for the designer's preview (`IDesignerRunEngine`), which F5 doesn't use. The single-view
  host is the browser's (`Static.ForceSingleView` is `false` on the desktop, `IDE/HexIDE/Static.cs:51`). That isn't a
  current target, and this design leaves it as it is. So F5 has one debug path on the desktop.
- **Rejected:** a runner on Windows only. Linux and macOS would keep today's in-process debugger, so every debugger and
  automation feature would be built and tested twice, and a native call or a runaway program could still take the IDE
  down there.

### 2. Bitness (Proposed)

| Host | Project | Runner |
|---|---|---|
| Windows x64 | VB6, every type | win-x86, under WoW64 |
| Windows x64 | VBA7 (#1548), when HexIDE runs one | the project's declared bitness |
| Windows on Arm64 | VB6 | win-x86, emulated; .NET supports x86 there |
| Windows | any other provider's | that provider's choice, defaulting to the IDE's |
| Linux, macOS | any | the host's architecture |

- **Large-address-aware: proposed on for the x86 runner,** for 4 GiB under WoW64 rather than 2.
  - A VB6 program had its 2 GiB to itself. The runner's own runtime, Avalonia and Skia take a share of it first. A 32-bit
    test host already ran out of address space once, through 64 MiB thread stacks (#6878).
  - No VB6 program depends on running out at 2 GiB, so the larger space changes no measured behaviour.
  - The x86 runner published today isn't large-address-aware: its PE characteristics are `0x0102`, without `0x0020`
    (measured). How to set the flag on a single-file executable, and whether the runtime then uses the space, are both
    unmeasured. Slice 6.2 measures them.

### 3. Lifetime (Decided 2026-12-18 by Jen; card `q-6805-warm`)

- **Start:** the IDE starts a runner at the first F5 that needs its bitness, and keeps it for the session.
- **Each run:**
  - starts with fresh program state, as each F5 does today;
  - inherits the runner's ANTLR prediction cache and compiled code, which is the point of keeping it warm.
- **A run ends** when the program ends, on End, or when the runner reports a failure. End and Stop end the run, not the
  runner, which stays warm for the next.
- **A runner is retired at the end of a run that loaded a program's native library** (#6383's design). A library stays
  loaded in its process, so a later run of another project could otherwise bind its own `Lib "foo.dll"` to the first
  project's copy.
- **A crash:** the runner exits, and the IDE reports the run's end as "the program's runner stopped (exit code N)", in
  Core's `RunFailure`. The IDE carries on, and the next F5 starts another runner.
- **A hang:**
  - End asks the runner to end the run. If it doesn't answer in a bounded time, the IDE ends the runner by the process's
    handle, which it keeps from the start. **(12-26, review)** Not by its number, which Windows gives away again, and never
    by name.
  - A program in an endless loop is broken into, as today, by the runner's own statement gate.
- **The IDE closing:** the runner exits when its end of the channel closes, so it can't outlive the IDE. That's also how
  a killed IDE is handled.
  - **(12-26, review) This has to hold while the program hangs,** in its own loop, in a box or in a DLL. The thread that
    reads the channel ends the process at once, and runs nothing of the program's: no `Terminate`, no `Unload`. Tests: an
    endless loop, and a call that never returns.
  - **(12-28) `ProcessStartInfo.KillOnParentExit` isn't set,** though .NET 11 has it. On Windows it ends the runner's own
    children too, so what a program started with `Shell` would go with the IDE, which nothing does today. On Linux it leaves
    them alone, and macOS doesn't have it (measured, .NET 11.0.100).
- **(12-26, agreed in the security review) A runner is retired as well at the end of a run whose code the IDE had to ask
  about,** when the next run is another project's, and after a run that didn't end by itself: one that was killed, or that
  failed while it was cleaned up.
  - Fresh program state isn't a fresh process: a class library's statics, a timer thread or a hook from one program would
    still be there for the next. Code from outside the computer mustn't be able to wait in a warm runner for the user's
    own project.
  - The usual loop, edit and F5 on one project, keeps its warm runner, which is what `q-6805-warm` was about. A change of
    project costs one start.
- **(12-28) How a program is ended:**
  - End, Stop, a new run and closing the IDE all ask the runner first, with `terminate`: the program's files are closed and its
    windows go, as at the end of a made program. After two seconds the IDE ends the process.
  - The IDE goes on reading until then, and throws away what comes. A program that waits for somebody to read what it prints
    couldn't take the End either.
  - The next run starts, and the IDE exits, once the runner before is gone, since that may still be writing a file.
  - A runner that the system tells to go, at a sign-out for instance, ends its program in the same order.
  - **(12-28)** Windows tells the IDE as well, and the IDE goes quickly. So it ends the program first, before its channel breaks off and cuts the program down with its files open.
  - A last text that couldn't be written, on a full disk for instance, is told as the program's error with the file's name.
- **(12-28) Until programs can be debugged there,** a start with a breakpoint, a break watch, a step, Run To Cursor or Break on All Errors stays in the IDE's process and says so. Break in Class Module, VB6's and HexIDE's
  default, doesn't keep a program in the IDE: a program outside stops there only at an error that nothing handles. While it runs, Break and the steps are off (`IEngineRun.IsDebuggable`).
- **(12-28) Every run has a runner of its own until 2.10 keeps one warm.** Then a run gets a number in `hexide/run`, and whatever
  acts on a program or tells of one repeats it. The runner refuses what's for a run that's over: a `click` that waited would land
  in the next program's form otherwise (hexide-mcp's review).
- **(12-28) What F5 costs until then,** measured from the key to the program's first `Debug.Print`, on a busy workstation (65% loaded), the runner as it's published and everything from the second F5
  on. One module had been typed in before each. The IDE is busy while its window doesn't answer.

  | Members | In the IDE's process | The IDE is busy | In its own | The IDE is busy |
  |---|---|---|---|---|
  | 5 | 0.15 to 0.24 s | 0.13 to 0.22 s | 2.7 to 3.3 s | 0.02 s |
  | 400, half of them forms, 85,000 lines | 6.6 to 12.5 s | all of it | 11 to 21 s | 1.0 to 1.1 s |

  - **The start is .NET's.** An empty program takes the runner 2.4 to 5 s from start to exit, and 0.3 s of that is the process. Its code is compiled anew each time, which is what a warm runner saves.
  - **The IDE's second with 400 members is the copy,** which is written on its own thread. The files could be written on another once what's in them is settled.
- **Rejected:**
  - a fresh runner per F5 for good, which costs the start-up above on every run;
  - a runner started when a project opens. That could be a setting later.

### 4. The channel (Proposed; a security boundary)

- **The transport:** two anonymous pipes the IDE creates, one each way, framed as DAP by `HexIDE.Dap`.
  - **They aren't the runner's standard streams.** The program runs in the runner's process. A `Declare`d `printf`, or
    `WriteFile` on `GetStdHandle`'s handle, would otherwise write into the DAP stream, and a read would steal frames from
    it (the advisor's review of this design).
  - **The handle values travel on the runner's command line,** as `--channel <in>,<out>`. On Linux and macOS they're the
    descriptor numbers.
  - **The runner checks each before use.** It must be a pipe: .NET 11's `SafeFileHandle.Type` says `Pipe`. With anything
    else the runner exits. **(12-28)** It leaves that open, since a number that isn't the channel's belongs to somebody else in
    the process.
    - **Measured** (2026-12-27, .NET 11.0.100, on Windows, Linux and macOS): from the number alone it says `Pipe` for the
      channel, `RegularFile` for a file and `CharacterDevice` for the null device.
    - **(12-28)** It says `Pipe` for a named pipe on Windows and for a FIFO elsewhere too. That's no way in: whoever chooses the
      command line of a runner starts it, and could as well start any other program.
  - **Before any program code runs,** the runner clears inheritance on both: `SetHandleInformation` without
    `HANDLE_FLAG_INHERIT`, or `ioctl` with `FIOCLEX`. So a program's `Shell` launch can't inherit the channel.
    - **Measured** (the same): a child that's started with every handle handed on, by `CreateProcessW` with inheritance on or
      by `system()`, has both ends before the call and neither after it.
    - `ioctl` and not `fcntl`: `fcntl` takes a variable number of arguments, and those are passed another way on Apple's
      processors (reasoned, not tried). `FIOCLEX` needs no third one.
  - **The end of the channel ends the runner,** from a thread of its own that does nothing but read, and by ending the
    process outright rather than by leaving it in order, which a hanging program could hold up.
    - **Measured** (the same): with the main thread in an endless loop, the process was gone 1 to 8 ms after the IDE's end
      was closed. A program that hangs inside a native call wasn't tried.
  - **The runner's standard input, output and error** point at `NUL`, or `/dev/null`, before any program code runs, so a
    program's write to them goes nowhere.
  - **The runner's own diagnostics,** an unhandled exception's stack for example, go to a log file of its own in
    HexIDE's log folder. They never travel on the channel. **(12-28)** The IDE names the folder in an environment variable, which
    the runner takes away before any program runs. It has to be there before the first request: the channel itself can fail.
    The runner belongs to the provider and knows nothing of the IDE's name or folders.
  - It has no name, port or socket, so no other process can connect to it, and the runner opens no listener of its own.
    - **(12-28) .NET opens one in every process:** `dotnet-diagnostic-<number>`, a named pipe on Windows and a socket elsewhere,
      for debuggers and profilers of the same user. The IDE starts the runner with `DOTNET_EnableDiagnostics=0`, which turns it
      off, and the runner takes the variable out of its environment first, so that a program's own children don't get it.
  - **(12-28) The IDE's two ends are asynchronous,** so that it can let go of a read or a write that never comes back. A program
    can keep the channel open by giving its ends to another process, or read nothing.
  - `DapProcess`'s framing and connection are reused. Its `Process.Start` with redirected standard streams isn't, for
    the reason below.
- **The messages:** DAP's requests and events for debugging, and HexIDE's own requests under a `hexide/` prefix. Those
  cover:
  - starting a run with its project;
  - forwarding the automation tools;
  - the program's Shell launches;
  - the error halt's answer.
  DAP allows custom requests.
- **(12-26, review) What the boundary is not.** It isn't a sandbox. A program the user has allowed runs with all of the
  user's rights and at the IDE's integrity level, and could open the IDE's process itself. These rules keep a *message*
  from giving it more than that, and keep an accident in the program out of the IDE.
- **A security boundary in both directions** (the supervisor's security review of this design, 2026-12-14).
  - **IDE to runner:** `evaluate` and a forwarded `interact` execute code in the user's session.
    - The IDE's own launch is the only client.
    - The runner never elevates, and inherits the IDE's integrity level.
    - The automation forwarding is reachable only through the automation grant (decision 7).
  - **Runner to IDE:** the runner runs the user's program, `Declare` included, so **the IDE treats the runner as
    untrusted** and every message from it as untrusted input. The rules:
    - every frame has a size limit, 1 MiB. **(12-28)** It's the same for all: a snapshot of a 4K window is larger, and goes in
      parts, as `output` does;
    - **(12-28)** the runner keeps to the limit itself. An error's text is cut at 10,000 characters, and so is the list of
      procedures that don't compile. `Err.Raise 5, , String$(2000000, "x")` ended the runner instead of telling its error;
    - **(12-26, review)** the amount has a limit too. `Do: Debug.Print x: Loop` mustn't fill the IDE's memory or freeze it:
      the IDE reads no faster than it shows, the pipe holds the program back, and the Immediate window keeps as much as
      it does today. A text for a box has a longest length;
      - **(12-28)** So the program waits, on its own UI thread, until the IDE has read what it printed. The IDE's UI thread mustn't
        wait for a runner in turn, or both wait for good: it awaits a forwarded call, and never blocks on one. Task 2.6
        has the test.
      - **(12-28, review)** Messages count too, 1,000 before the window has its turn, since one can have no text.
    - every message is checked against its schema before use;
    - an oversized or malformed message ends the run as a runner failure.
  - The change is reviewed for security before anything is briefed, and its security-labelled slices aren't for Codex.
- **Only the channel is inherited.** On Windows, `Process.Start` with redirected streams creates the process with
  inheritance on, so the runner would inherit every inheritable handle the IDE holds: language-server pipes, the
  automation pipe and others. That's reasoned from how it calls `CreateProcess`, not checked, and a program running
  `Declare` could use any of them.
  - **(12-26) .NET 11 does this itself,** so nothing is written by hand: `ProcessStartInfo.InheritedHandles` names the two
    ends and passes on nothing else. `SafeFileHandle.CreateAnonymousPipe` makes ends that no process inherits.
    `File.OpenNullHandle` with `StandardInputHandle` and its two companions gives the runner its empty standard streams.
    `SafeProcessHandle` ends it by its handle.
  - **(12-26, review) The channel mustn't leak the other way either.** While a runner is started, its two ends have to be
    inheritable for a moment. A language server, a debug adapter or a build that starts just then would get them too: it
    could send `evaluate`, and the channel would never close when the IDE dies.
    - **Measured on .NET 11.0.0** (2026-12-26), with four threads starting other processes through `Process.Start` while a
      runner's pipe was handed over, 60 rounds each. With `InheritedHandles`, nobody else held the pipe in any of 180 rounds,
      120 on Windows and 60 on Linux. With the handle simply marked inheritable, somebody did in 13 of 60 on Windows. macOS
      wasn't tried.
    - `Process.Start` is how HexIDE starts everything else today, but for `Shell` on Windows, which calls `CreateProcessW`
      and passes no handles on (`VB6BuiltIns.Shell.cs`). A new start that doesn't go through .NET has to do the same, and a
      test names the calls to `CreateProcess` in the tree.
    - The measurement becomes a test: a runner and a language server started together, many times.
  - A test lists the runner's handles and finds none of the IDE's others.
  - A second test has a program `Shell` a child, and finds that the child holds no handle to either pipe.
  - On Linux and macOS, .NET opens descriptors close-on-exec, and the two channel descriptors are the exception. That's
    stated here and checked once, by listing a runner's descriptors.
- **(12-26, review) Where the runner comes from, and what it's started with.**
  - One fixed place in HexIDE's own folder. Never `PATH`, a setting or the project.
  - Its own folder is the current one as it starts. It takes the project's `CurDir` only once its own libraries are loaded,
    or a DLL lying in the project's folder could be loaded in place of one of HexIDE's.
  - Its environment has none of the `HEXIDE_*` variables: nothing that names the automation port or a session.
    - **(12-28) Another too: `HEXIDE_PLATFORM`,** which chooses between X11 and Wayland on Linux, so that a program's windows come
      up where the IDE's do.
    - **(12-27) One is passed on: `HEXIDE_NO_CONNECTIONS`,** which keeps a program's Winsock control from connecting anywhere. Without it a program under F5 would connect where a test host's
      doesn't. It only takes something away.
  - **`--channel` is an option only of the runner under its own name,** with no program inside. A made program is the same
    file, and its command line is its program's `Command$` (`MadeProgramLaunch.IsRunner` tells them apart today).
- **Every message the runner can send, and what it can make the IDE do:**

| From the runner | What the IDE does with it |
|---|---|
| DAP responses: `stackTrace`, `scopes`, `variables`, `evaluate` and the rest | shows them in the debug views, as plain text |
| DAP events: `initialized`, `stopped`, `continued`, `output`, `exited`, `terminated` | updates the run's state and the debug views. A `stopped` for an error shows the IDE's own error dialog, with the runner's text as plain text |
| DAP reverse requests: `runInTerminal`, `startDebugging` | refused with an error; the IDE starts nothing for a runner |
| **(12-26)** the reply to a start: refused, failed or running, with the procedures left for their first call | shown as today's `RunFailure` and `DeferredProcedure`, as plain text. A module and line only select a line in the IDE's own editor, and only in the project that was sent |
| **(12-26)** `hexide/documentPrinted`: a document a program printed (#7107) | the IDE gave the folder in the run request. It takes a file name, never a path, by the check HexIDE has for one (`ConfinedPath.IsFileName`), looks for it in that folder only, refuses a link, and then checks it as it does today before it offers to show it |
| `hexide/shellLaunched`: a process id and its start time | recorded in Core's `ShellLaunches` once the process exists, started after the run began, and has the runner as its parent: the parent process id from the process's basic information or a Toolhelp snapshot on Windows, and its ppid on Linux and macOS. Otherwise a runner could claim any process the user started, and `get_process_windows`, and anything that captures by window handle, would treat its windows as the program's. So `get_process_windows` can list its windows. The IDE launches nothing |
| replies to forwarded automation calls | returned to the automation client as data |
| replies to the IDE's own `hexide/` requests | the run's start, the reset prompt's disabling, and a release on Stop: each changes only that run's state |

  No runner message reaches anything privileged on the IDE's side: code trust or any other consent, settings, project or
  recovery files, add-ins, the automation grant, or the IDE's own windows.
- **(12-26) Trust is asked by the IDE, before a runner sees anything.** This holds today and must stay so:
  - `RunProject` asks before the run is claimed, so a No starts no process and writes no run folder. A runner is never
    started ahead of the question either, warm or not.
  - The question names what runs. `AskFirst` is told that HexIDE runs what it loaded and never reads the project's file
    (`hexIdeRuns`, #7964). A runner does read a project file, but the one the IDE wrote from what it loaded. So the claim
    holds as long as the runner acts on nothing in it that the IDE's own load doesn't act on. A test runs a project whose
    file keeps lines HexIDE doesn't know, and finds that the runner does nothing with them.
  - **(Review) What was asked about is what runs.** The start takes time now, so a file watcher, a switch of git branch
    (#8586) or an edit can bring in other code between the Yes and the run folder. So once the copy is written, the
    question's basis is checked again, as a VB6 build does, and a difference asks again. A test changes a module in
    between.
    - **(12-28) Nothing can come in between as it's built:** the copy is written in the same turn of the UI thread as the question's
      answer is checked, before anything's waited for. The test stays.
  - Hosted mode asks nothing itself. A direct run of a project's sources keeps its own refusal of downloaded files
    (#7015), and `--channel` can't be combined with a project on the command line.
- **(12-26) The run folder** (decision 6 sends the project through it):
  - **Where it is and who can read it (review):** in HexIDE's own folder under the user's local application data, under a
    fresh random name, made with `FilePermissions.CreateOwnFolder`. Not in `%TEMP%`: that can point to a folder others can
    read, and on Windows both `CreateOwnFolder` and .NET's `CreateTempSubdirectory` take the parent's rights. The local
    application data is the user's alone. A test looks at the rights the folder ends up with.
    - **(12-28) On Windows it gets rights of its own,** the user's, the system's and the administrators', since `--user-data-dir`
      can put it anywhere. The folder `Runs` that holds them all is left as it is where it's there already: a run's folder doesn't
      take its rights, and its name can't be guessed.
  - **Where its name goes:** in the run request, on the channel. Not on the command line, and not in a log that's sent
    anywhere.
  - **When it goes:** the IDE made it and the IDE deletes it, at the run's end by whatever route, and when a start fails. A
    killed IDE leaves one behind, so each holds a file the IDE keeps open, and the next start deletes those whose file
    nobody holds. It deletes only folders of its own naming, directly in that place, and follows no link.
  - **What the runner may do with it:** read it once, as the run starts. Its answers never name it, and `App.Path` is the
    project's own folder.
  - **Never beside the project:** a synchronised or shared folder would carry an unsaved project away.
- **The program's Shell launches are the runner's own.** The program starts them from its runner process, as a made program
  does, so the IDE holds no launch path a runner message can drive: a program can already start anything through
  `Declare`. Stop ends the run and leaves the processes the program started running, as VB6's End leaves them (reasoned,
  not measured). That's why Stop needs no tracking of them.

### 5. Debugging over DAP (Proposed)

- **The runner is a debug adapter:** it wraps the interpreter's `DebugController` and answers DAP.
- **The IDE implements Core's `IDebugController` over a DAP session.** The debug views and the automation debug tools then
  keep the one contract the `run-engine` spec already requires.
- **The same implementation can carry an add-in's External Debug Session,** so the views lose their parallel external
  path (`ProjectRunnerService.cs:70`, `:204`, `:225`). The gaps that path has today are filled for every engine at once,
  Restart among them.

| Feature | Today, in process | Over DAP | Gap to fill |
|---|---|---|---|
| Breakpoints, at start and toggled live | `DebugController` | `setBreakpoints` per source | none |
| Error trapping (Tools → Options) | `ErrorTrapping` | `setExceptionBreakpoints`, one filter per option | none |
| Step into, over and out | direct calls | `stepIn`, `next`, `stepOut` | none |
| Break from the IDE | direct call | `pause` | none |
| Ctrl+Break in a program window | a key handler on every window, in the IDE | the runner pauses itself and sends `stopped`, reason `pause` | the handler moves to the runner |
| Set Next Statement | direct call | `gotoTargets` then `goto` | none |
| Run To Cursor | direct call | a `hexide/runToLine` request | DAP has no run-to-cursor |
| Locals, lazily expanded | `DebugNode` children close over live state | `scopes` and `variables`, whose references are lazy by design | none |
| Call stack | direct read | `stackTrace` | none |
| Immediate window | the interpreter evaluates | `evaluate`, context `repl` | none |
| Inline values in the code window | direct reads | `evaluate`, context `hover` | none |
| Watches | direct reads | `evaluate`, context `watch` | none |
| Break When Value Changes, and When Value Is True | `IDebugController.SetWatchBreaks` (`IDE/HexIDE.Core/Debugging/IDebugController.cs:58`) | a `hexide/setWatchBreaks` request with the same list | DAP's data breakpoints watch a variable's storage, not an expression, and DAP has no expression-true break (reasoned from the specification, not tried) |
| An unhandled error: Debug or End | the halt is awaited inside the faulting statement | `stopped`, reason `exception`; the IDE's dialog answers with `hexide/errorAnswer` | the runner's walk waits on the answer |
| `Debug.Print` | a static event | `output` events | none |
| **(12-26)** A breakpoint's condition | `SetBreakpointConditions` | `setBreakpoints` with `condition` | none |
| **(12-26)** Locals and the call stack, read as the program stops | `GetLocals()` and `GetCallStack()`, which answer at once | `scopes`, `variables` and `stackTrace`, which take a round trip | the contract's two reads are synchronous. The IDE's controller asks the runner as `stopped` arrives, and raises `Stopped` once the answers are there; deeper rows are fetched as they're opened |
| **(12-26)** An engine that patches a running program (#7478) | `ResumeRefused`, `EditsApplied` | not used: the runner's engine is the interpreter, which takes no edits | none |
| Reset prompt for an edit (D2) | the IDE asks, then ends and restarts | the same, then `terminate` and a new run | the external path's missing Restart (`:669`) |

### 6. Windows, dialogs and what else crosses (Proposed)

The rule: **whatever the program shows or reads lives in the runner,** made by the code a made program runs, so F5 and a
made EXE can't differ. The IDE keeps what the IDE shows.

| Item | Side | How |
|---|---|---|
| The program's forms | runner | The runner's own Avalonia application and its own theme, the made program's look. F5's forms stop taking the IDE's theme, which is a visible change worth a note in the release |
| MsgBox, InputBox | runner | as a made program, owned by the program's windows. Sub Main's boxes have no owner, as a made program's |
| CommonDialog: open and save | runner | as a made program. `answer_next_file_dialog` is forwarded (decision 7) |
| CommonDialog: print, color, font | runner | built once in the runtime for both: they're refused outside the IDE today (#4148) |
| The reset prompt for an edit (D2) | IDE | owned by the code window, as now. The runner is paused in break mode when it's asked. #1366 disables every window for the prompt; across processes, the runner's windows are disabled through a `hexide/` request |
| Pause, then Continue bringing the program's windows back | runner | on `continue`, the runner reactivates its own windows |
| The project | IDE → runner | The IDE writes its in-memory project, saved or not, to a run folder with its own serializers (decision 4 has the folder's rules). The runner loads it as a made program does. `App.Path` stays the project's folder, passed in the launch. **(12-28)** The copy's project file is cut down as a made program's is, so it names nothing outside the folder |
| **(12-28)** A form nobody has edited | IDE → runner | goes as its own file and companion, if they're still what the IDE read. The path is judged first: a folder that has become a link to another computer since is never asked. So the runner reads what the IDE read, down to what neither can. Only an edited form is written anew |
| **(12-28)** Texts in a companion | IDE → runner | the files are UTF-8 in the copy, and a companion's texts stay bytes of a code page. The project file names it for each form, as a made program's does (#9127). A text that this page can't hold makes the form's companion UTF-8 |
| **(12-28)** An error's line | runner → IDE | the runner counts lines in the copy, and the code window in what it shows, which can have more or fewer above the code. The request says how many each member has there |
| **(12-28)** Where the Immediate window stands | IDE → runner | the column its last line ends at, so that `Debug.Print x;` of one run and the next go on as they do in one process |
| **(12-26)** What a save would refuse | IDE → runner | A run copy isn't a save. Save As and Make EXE refuse a form HexIDE can't write back faithfully, and text the file's code page can't hold. Neither is asked at a start today, so F5 runs both (read in `RunProject` and `InterpreterRunEngine`, not run). So the run copy is written without those two refusals, and the runner is told each file's encoding |
| **(12-26)** Printed documents (#7107) | runner → IDE | The run request carries the folder the user's settings give. The runner writes the document there and reports its name; the IDE checks it as today |
| **(12-26)** The IDE's own Font, Color, Print and file dialogs, which a program shows under F5 (`IProgramHost`) | runner | They become the runtime's (#4148), so a program has the same ones when it's made |
| The user's regional settings (`UserRegion`) | IDE → runner | sent in the launch; the runner records it as the IDE does now |
| "Program to start when debugging a library" (#6812) | IDE → runner | a member of the run request (decision 9) |
| Shell launches (`ShellLaunches`) | runner → IDE | the runner launches them itself; a `hexide/shellLaunched` event reports each, and the IDE records it in Core after checking it (decision 4), so `get_process_windows` is unchanged |
| A run's errors (`RunFailure`) | runner → IDE | `stopped` and `exited`, translated into Core's types |
| Clipboard, `Screen`, `SaveSetting`, `CurDir` | runner | read in the runner, as a made program reads them; nothing crosses |

**Unmeasured, and recorded as such:** whether VB6's IDE disabled itself while a running program showed a modal form or
MsgBox. With the program in its own process, HexIDE's IDE stays usable. That's a divergence to record in
`docs/debugger-vb6-divergences.md` once measured, not a design input.

### 7. The automation tools (Proposed; hexide-mcp's constraints, 2026-12-12 and 2026-12-14)

| hexide-mcp's point | How it's met |
|---|---|
| 1. Nothing a caller does changes | The tools keep their names and `window` values. The IDE forwards a call that targets a program's window. A path into a program window carries the runner's window id in its window segment, so it stays valid across calls. `window: "auto"` picks from the IDE's windows merged with the runner's list, in the documented order: a dialog, then the window with focus, then the one opened last. The dialog note lists both processes' open dialogs |
| 2. No new listening point | Forwarding rides the runner's own channel (decision 4). Automation itself listens only on its per-user pipe, opted into (`2026-12-12-automation-as-an-addin`) |
| 3. Input through the runner's Avalonia input, never SendInput | `interact`'s pointer, key and drag verbs are executed in the runner |
| 4. Snapshots taken by the runner | the runner runs `SnapshotComposer` on its own visuals and returns PNG bytes, keeping #2293's fix: the compositor's snapshot and an explicit pixel source rect. Checked at 150%. `includeFrame: true` is captured by window handle on the IDE's side, one code path for the IDE's windows and the program's. **(12-28)** The runner names the handle, so the IDE checks that the window belongs to the runner's process, or a program could have any window on the desktop photographed |
| 5. A dead or hung runner answers as itself | "the program's runner exited (code N)", or "didn't answer within N s"; never the client's timeout |
| 6. Program-side tools reach the program | `set_lock_key`'s override and `answer_next_file_dialog` live in the runner. **(12-28)** A program's file dialog opens straight from Avalonia there (`StandaloneStandardLib`), so the runtime needs a place to ask first for an armed answer; `get_process_windows` lists its windows; the debugger tools go through decision 5. **Security prompts never live in the runner:** every consent and trust prompt is the IDE's, the runner never shows one, and #6996's marker is never taken from the runner. A runner window is never treated as an IDE security prompt, whatever its title or type |
| 7. Headless tests, x86 included | the runner has a headless mode the tests drive, on the #6806 leg too. **(12-28)** It takes a scaling, since 150% is where snapshots have gone wrong |
| 8. Bounded latency | every forwarded call has a timeout, and a reply over it names the runner |
| 9. The grant gates forwarding | only the grant's holder reaches the runner, through `IProgramAutomation` in what the grant hands over, never through `IHexIdeHost`, `IRunEngine` or `RunningProgram.Current`. Stop, withdrawal or the IDE closing refuses calls in flight and new ones, and releases runner-side state: a held drag, a lock-key override. The runner serves `hexide/` requests off its UI thread, so a release reaches it in break mode; Stop's reply doesn't wait for it. **(12-28)** As built, every request waits its turn on the runner's UI thread, `terminate` too. With the first of these requests, the loop that reads the channel handles what must always get through, and passes on the rest. A held drag's 120 s abandonment runs in the runner, so a hold still ends if the IDE dies mid-drag |
| 10. No HTTP types in the seam | `IProgramAutomation` sits in Core, with no HTTP or Avalonia types, so `HexIDE.Automation` reaches it through `IdeContext` |

**Two interfaces, because one would hand every add-in the program's input** (hexide-mcp's review of this design):
- **`IRunningProgram` stays for observing:** the forms, the activity and the output the IDE itself reads.
  - It's public Core API. `RunningProgram.Current` has a public getter, and `IRunEngine.Program` returns one, so any
    add-in can reach it today.
  - It's asked on the UI thread, with live windows and controls typed as `object`. For the runner, its questions take the
    runner's identifiers and answer asynchronously.
- **`IProgramAutomation` is new, and holds everything that acts:** input, snapshots, dialog answers and the lock-key
  override.
  - The type sits in Core, since a type isn't a capability.
  - Its only instance is handed over in the automation grant's context. It's never set on a public static, returned from
    `IRunEngine` or `IHexIdeHost`, or registered where an add-in resolves services.
  - A test asserts that no add-in can obtain it, the grant's holder before the grant included.
- **`SetLockKey` moves from `IRunningProgram` to `IProgramAutomation`** (#7001): today any add-in can set the lock keys a
  program reads.

**Where the driver code lives.** The tree walks, `interact`'s verbs, `OpenDialogs` and `SnapshotComposer` are in the
`HexIDE` assembly today (`IDE/HexIDE/Automation/`). They move to a library of their own with no IDE dependency, for
example `HexIDE.ProgramAutomation`, which the runner loads to run them on its own visuals. The runner answers only its
parent's `hexide/` requests: it can't serve automation itself, and never loads the `hexide.automation` add-in.

### 8. Native calls and handles (Proposed)

- **`Declare` calls are built in the runner,** and the IDE's process never loads a program's DLL (#6383). It's the first
  slice after the runner runs a program, because it's the largest cause of refused runs.
  - The marshalling #6383 lists: ByVal and ByRef, String's ANSI conversion, Currency, UDTs, `Alias`, `Lib` resolution,
    and errors 48, 49 and 453.
  - **The pilot is `QueryPerformanceCounter`**: one `Declare` with a ByRef `Currency`, the call a benchmark harness needs
    to time a run.
  - **A `Declare` in code from outside the computer is native code under `untrusted-code`'s question.** That question is
    asked before any of the project's code runs, so it already covers the call. The marshalling's design gets a security
    review before a lane builds it.
  - **(12-26)** #6383's marshalling has its own change, `2026-12-14-native-declare-calls`, with hWnd in the same pass. Its
    decision 1 lets a 32-bit `HexIDE.Standalone` make native calls too, so a program started outside the IDE can have them
    before F5's runner exists. It has its own security review.
- **A form's `hWnd`** can be its real window handle: each of the runner's top-level windows has one, and in a 32-bit
  runner it fits a `Long`, as VB6's did.
- **A control's `hWnd`** stays #1081's decision: Avalonia draws controls without native child windows, so there's no
  handle to return.
- **In-process COM servers** a program creates, such as DAO, load in the runner, at its bitness. Out-of-process servers,
  such as Excel, work across bitness already (#6805).

### 9. The engine seam (Proposed; the `run-engine` delta)

`IRunEngine` stays the call #6812 routes to, with one change.
- **(12-26) Where the runner's engine sits.** One engine is registered at a time, so the runner can't be a second one
  beside the interpreter's. The Basic provider goes on registering one, which starts each run in a runner or in the IDE's
  process, as the setting says, and always previews forms in the IDE's (`IDesignerRunEngine`).
  - **The provider doesn't start the process.** What starts a runner, holds its channel and checks its messages is the
    IDE's own code, handed to the engine in `RunEngineServices` as one more service. Only the owner of the grant is given
    those services, so no other add-in can start a runner or reach its channel.
  - `RunEngineForwarder` and `RegisterRunEngine` are unchanged.
  - **Rejected:** a registration per process kind, since a second one would have to be allowed first, and nothing else
    needs that.
- **The change:** `Prepare(ProjectDefinition)` becomes `Task<RunStart> PrepareAsync(RunRequest request, CancellationToken)`.
  - **(12-29) It's on main,** with the in-process engine behind it. `RunRequest` has the project, the full compile and the
    region. #6812's program to start isn't in it yet (task 1.4). What follows is why it was needed.
  - The start was synchronous on the UI thread and handed back a live program. A runner's start is a process launch
    and a message.
  - `RunRequest` carries the project, the start options, the user's region, and #6812's "program to start when debugging
    a library". **(12-26)** The start options include the full compile, which had an overload of its own.
  - **(12-26)** `RunStart` keeps `DeferredUntilFirstCall`.
  - **(12-26) A failed start is reported later than it was.** `ProjectRunnerService` raised `StartFailed` before the
    start call returned, and said so in its contract; `run_project` relied on that to answer. With a start that takes time,
    whoever starts a run awaits it. That's the change with the most callers, so it went in first and alone.
- **`IEngineRun` and `RunFailure` stay.** `IEngineRun`'s two members, `RunToEndAsync` and `End`, already suit a run in
  another process, and `RunFailure` is a record (`IRunEngine.cs:82`). `RunStart` (`:92`) keeps carrying one or the other.
- **`IRunEngine.Debugger` becomes the IDE's DAP-backed controller.** `IRunEngine.Program` stays the observing
  `IRunningProgram` of decision 7, and never returns `IProgramAutomation`.

### 10. Packaging and Make EXE (Decided 2026-12-18 by Jen; card `q-6805-size`)

- **Packaging:**
  - The win-x86 runner is published by `publish.yml` beside the win-x64 one, and copied into the Windows x64 and Arm64
    packages' `standalone/`.
  - Every trust-folder builder `publish.yml` runs takes the new file, and the signing step covers it.
  - The added size is the runner's, 115.8 MB single-file (measured). Whether a shared x86 runtime would be smaller isn't
    measured.
- **Make EXE:**
  - It copies the runner of the project's bitness: x86 for VB6, as VB6's EXEs were.
  - It still names the program as #6654 settles.
  - A made program's start cost is #6997's, and runner work that shortens it shortens both.

### 11. The Tier 3 risk (Proposed)

- **Measured:** the x86 runner drew two demos pixel-identical to x64. The runtime's suites pass as 32-bit processes with
  real Skia.
- **Unmeasured:**
  - the GPU compositor path, since PrintWindow and CI both draw in software or through the platform;
  - every control;
  - long sessions.
- **Plan:**
  - #6806's leg stays, and becomes required once the runner ships.
  - An x86-only defect gets its own issue, and is fixed in HexIDE or worked around, since Avalonia's Tier 3 won't take it.
  - If the forms can't be drawn at x86 after all, that goes to Jen, as the decision says, not to a quiet in-process
    fallback.

## Risks / Trade-offs

- **F5 latency:**
  - a cold runner costs the first F5 of a session about 2 s plus a cold parse;
  - a warm runner costs the memory of an idle process.
  #6997 is the work that shrinks the first, and it pays off in made programs too.
- **Two Avalonia applications on one desktop:** the program's windows are no longer the IDE's. Window ordering, focus on
  Continue, and the reset prompt's disabling need the forwarding above. Each is a test.
- **F5's forms change their look to the made program's.** That's the point, but users will notice. The release note says
  so.
- **The DAP move touches every debug view.** It's the largest slice. The in-process `IDebugController` keeps working
  until it lands, so the order below never leaves F5 without a debugger.
- **A security boundary that didn't exist.** It's narrow by construction, with no name and no listener, but it's reviewed
  as one.

## Migration

Slices, in order, each leaving `main` releasable; `tasks.md` lists them.
0. **(12-26)** The asynchronous start (decision 9), with the in-process engine behind it. Nothing changes for the user. **(12-29) Done.**
1. The runner's hosted mode and its start by the IDE: F5 runs a project in its own process, shows its `Debug.Print` and
   its errors, and End works. Behind a setting off by default. With no debugger yet, a run with a breakpoint set, a
   step-in start or a watch that breaks runs in the IDE's process as today, and the Immediate window says why.
2. DAP in the runner and `IDebugController` over DAP in the IDE, for the runner first.
3. Dialogs and windows moved to the runner, and the forwarding of the automation tools.
4. `Declare` calls in the runner (#6383).
5. The x86 runner in the packages, and Make EXE's bitness.
6. The setting's default turned on; the External Debug Session moved onto the same `IDebugController`.

## Open questions

- **(12-26)** Whether a run copy can be read back as the same program. Today F5 runs the model in memory, and a made
  program runs what was written and read again. Before the setting's default turns on, the programs of the test suites run
  both ways and their output is compared.
  - **(12-28)** The models are compared too: every project of the test data is written, read back as the runner does, and compared
    control by control (`RunCopyFidelityTests`), once as it was opened and once as if every form had been edited.
- **(12-26)** The start-up costs above were measured on v0.10.0. They're measured again before slice 1 is judged.
- Large-address-aware: does .NET's runtime use the space above 2 GiB under WoW64 with the flag set? To be measured in
  slice 5.
- How VB6's IDE behaved while a running program showed a modal form (decision 6). To be measured on the oracle, for the
  divergences catalogue.
