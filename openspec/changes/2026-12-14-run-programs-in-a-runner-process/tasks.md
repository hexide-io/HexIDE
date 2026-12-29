## 1. Review and decide

- [x] 1.1 Jen answers `q-6805-all-os`, `q-6805-warm` and `q-6805-size`, or each card's default applies after 24 hours.
      Answered 2026-12-18: option 1, the proposed default, on all three.
- [ ] 1.2 The supervisor reviews this design for security (the channel, decision 4; forwarding, decision 7) before any slice
      is briefed. Security-labelled slices stay with Claude sessions. **Decision 4 is reviewed (2026-12-26): passed for
      the first part, with twelve conditions, which are in the design and the tasks below. Each piece of code goes to the
      supervisor before it merges.** Decision 7 is still to be read, after 1.3.
- [ ] 1.3 hexide-mcp reviews decision 7 against its constraints.
- [ ] 1.4 hexide-gen cites decision 9's `RunRequest` from #6812 for "the program to start when debugging a library".
- [x] 1.5 The design read again against main (2026-12-26), before 1.2: the engine's registration, what a start answers now,
      the run folder, and trust.

## 2. The runner's hosted mode (security review before merge)

**The first part, in this order: 2.4, then 2.1 and 2.2, then 2.3 and 2.8, then 2.6, 2.7 and 2.5.** It can go in switched
off, and with it F5 runs a program in its own process, without debugging. Every one of these is a Claude session's, since
they make the security boundary.

- [ ] 2.1 `HexIDE.Standalone` gains a hosted mode: it reads and writes DAP on two pipes named by `--channel`, never its
      standard streams. Before any program code runs, it checks both are pipes, clears their inheritance, points its
      standard streams at `NUL` or `/dev/null`, and logs its own diagnostics to a file. It exits when its input pipe closes, from
      the reading thread and even while the program hangs, and doesn't listen anywhere. The option exists only in the
      runner under its own name; in a made program it's part of `Command$`. Tests: a closed input ends it; a non-pipe handle is refused; a write to standard output
      reaches nothing; no named pipe, socket or port is opened, the one .NET opens in every process included.
- [ ] 2.2 `HexIDE.Dap` gains the adapter side of its framing and connection, tested against its client side.
      (2.1 and 2.2 are built. The pull request that brings them ticks them, and what else it finishes.)
- [ ] 2.3 The IDE starts a runner per bitness, keeps it warm, sends a `hexide/` run request carrying the in-memory project
      written to a run folder, the region and the start options, and ends a silent runner by the process handle it keeps.
      The runner comes from one place in HexIDE's folder, starts with that folder as the current one, and gets no
      `HEXIDE_*` variable but `HEXIDE_NO_CONNECTIONS`, which a test sets and reads back in a program, and `HEXIDE_PLATFORM`.
      Behind a setting, off by default. The starter is a service in `RunEngineServices`, and the Basic provider's one engine
      uses it (decision 9). A run that needs the debugger stays in the IDE's process until section 3, and says so.
- [x] 2.4 `IRunEngine.Prepare` becomes `PrepareAsync(RunRequest, CancellationToken)`, and takes `RunPreparation`'s overload
      with it; the `run-engine` delta's scenarios as tests. `StartFailed` and `run_project` await the start. In a pull
      request of its own, before 2.1, with the in-process engine behind it.
- [ ] 2.5 A crash, a hang and a killed IDE, each as a test with the runner in a separate process.
      With a program that ends its whole process, as #9077's keys did until they were mended (a RichTextBox: Right at the end
      of the text, then Backspace), only the program ends: HexIDE stays open and says what happened, and unsaved code is as it was.
- [ ] 2.6 The runner as untrusted (decision 4): a size limit on every frame, a limit on the amount (a test prints without
      end, and the IDE stays usable and keeps its memory, also while its own UI thread is busy), a schema check on every message, reverse
      requests refused, and a test for each runner-to-IDE message in decision 4's table.
- [ ] 2.7 The runner started with .NET 11's `InheritedHandles`, and a test that lists its handles on Windows; one that a
      `Shell`ed child holds no handle to the channel; one that starts a runner and other processes together, many times, and
      finds that nobody else holds a pipe; and one that names every `CreateProcess` in the tree. Linux and macOS: check once that a
      runner holds no descriptor but its channel's two and its standard streams.

- [ ] 2.8 The run folder's rules (decision 4): in HexIDE's own local folder and its owner's alone, deleted at the run's end by every route and after a
      failed start, one left by a killed IDE deleted at the next start, and its path never on a command line. A run copy is
      written without a save's refusals (decision 6), with a test for a form HexIDE can't write back faithfully and one for
      text outside the code page.
- [ ] 2.9 Trust before the runner (decision 4): a No starts no process and writes no folder; a module that changes between
      the Yes and the copy asks again; a project file with lines HexIDE
      doesn't know makes the runner do nothing with them; `--channel` with a project on the command line is refused.
- [ ] 2.10 A runner is kept warm between runs, and a run has a number that every message about it repeats (decision 3). It's retired after a run the IDE had to ask about, when another project runs next, and after a run that
      didn't end by itself (decision 3).

## 3. Debugging over DAP

- [ ] 3.0 The setting's note about breakpoints (2.3) goes once this section is done.
- [ ] 3.1 The runner answers DAP from the interpreter's `DebugController`, for every row of decision 5's table.
- [ ] 3.2 The IDE's `IDebugController` over a DAP session; the debug views and the automation debug tools on it.
- [ ] 3.3 `hexide/runToLine`, `hexide/setWatchBreaks` and `hexide/errorAnswer`, each specified and tested.
- [ ] 3.4 Ctrl+Break handled in the runner.

## 4. Windows, dialogs and automation

- [ ] 4.1 CommonDialog's print, color and font dialogs in the runtime, for the runner and made programs alike (#4148). The
      document a program prints is reported by name and checked by the IDE (decision 6).
- [ ] 4.2 Program windows reactivated by the runner on Continue; the reset prompt disables the runner's windows through a
      `hexide/` request.
- [ ] 4.3 `IProgramAutomation` in Core, with no HTTP or Avalonia types, handed over only in the automation grant's context;
      `SetLockKey` moved onto it (done with #7001, 2026-12-21); a test that no add-in can obtain it. `IRunningProgram`
      stays for observing, on runner identifiers (security review before merge).
- [ ] 4.8 The runner's reading loop handles by itself what must always get through (decision 7, point 9). `includeFrame` captures
      only a window that belongs to the runner's process.
- [ ] 4.6 The driver code (`IDE/HexIDE/Automation/`) moves to a library with no IDE dependency, which the runner loads.
- [ ] 4.4 Snapshots in the runner, checked at 150% scaling; input through the runner's Avalonia input; held drags and
      lock-key overrides released on Stop and withdrawal.
- [ ] 4.5 The runner launches the program's processes itself; `hexide/shellLaunched` is recorded in Core's `ShellLaunches`
      only for a process whose parent is the runner (the parent process id on Windows, the ppid on Linux and macOS) and
      which started after the run began, with a test that a process the runner didn't start is refused; the region
      recorded in the runner.
- [ ] 4.7 A test that a program form copying an IDE trust prompt is treated as a program window, and that no security
      prompt is shown by the runner.

## 5. Native calls (security review before merge)

The first two come before a program's DLL calls run in the runner, and before the setting is on by default (7.1). A program that
can call a DLL can write to the channel itself, or give its end of it away. Both were found by the security reading of
2026-12-29.

- [ ] 5.4 A runner's errors are shown one at a time: the next box waits until the last one is answered, and the rest are
      counted. Today each `hexide/errorMet` opens a modal box of its own, up to 1,000 before the window has its turn, and End
      is behind them.
- [ ] 5.5 The IDE lets go of a runner whose process has ended, also where another process still holds the channel, so that the
      next F5 starts. Today the run never ends then, each later F5 waits for it without End reaching the wait, and closing
      the IDE takes its whole seven seconds. What's still in the pipe has a moment to be read first. With a test where a child
      process keeps the pipe and goes on printing.
- [ ] 5.1 #6383's design, as a linked OpenSpec change with hWnd in the same pass, reviewed for security. It's written:
      `2026-12-14-native-declare-calls`, whose own tasks have the marshalling. Its pilot needs a 32-bit `HexIDE.Standalone`
      only, not section 2.
- [ ] 5.2 That change's native calls switched on in the runner, once section 2 is in.
- [ ] 5.3 A form's `hWnd` from its window handle; a control's stays #1081's decision.

## 6. Packaging and Make EXE

- [ ] 6.1 `publish.yml` publishes the win-x86 runner into the Windows x64 and Arm64 packages, through every trust-folder
      builder and the signing step.
- [ ] 6.2 The x86 runner is large-address-aware; measure that .NET uses the space above 2 GiB under WoW64.
- [ ] 6.3 Make EXE copies the runner of the project's bitness.
- [ ] 6.4 #6806's leg becomes required.

## 7. Turn it on

- [ ] 7.0 Live-check F5 in the runner on Linux and macOS, at 100% and 150% scaling, before the default turns on there:
      nothing in this design was measured off Windows.
- [ ] 7.1 The setting's default turns on; the in-process engine stays for the designer's preview.
- [ ] 7.2 The External Debug Session moves onto the same `IDebugController`, and the debug views lose their external path.
- [ ] 7.3 Update `docs/MISSING_FEATURES.md`, `docs/debugger-vb6-divergences.md` (F5's forms take the made program's look;
      the IDE stays usable during a program's modal dialog, once VB6's behaviour is measured) and `docs/OUT_OF_SCOPE.md`'s
      32-bit rows, which point at #6805.
- [ ] 7.4 `openspec archive`, then write `program-runner`'s `## Purpose`: the process a desktop program runs in, at the
      project's bitness, apart from the IDE's; what crosses between them; and how debugging and the automation tools reach
      it. Which engine a project's Run reaches is `run-engine`'s, and the automation server is `automation-addin`'s.
