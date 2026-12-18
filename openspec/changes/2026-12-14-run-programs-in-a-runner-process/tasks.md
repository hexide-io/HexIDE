## 1. Review and decide

- [x] 1.1 Jen answers `q-6805-all-os`, `q-6805-warm` and `q-6805-size`, or each card's default applies after 24 hours.
      Answered 2026-12-18: option 1, the proposed default, on all three.
- [ ] 1.2 The supervisor reviews this design for security (the channel, decision 4; forwarding, decision 7) before any slice
      is briefed. Security-labelled slices stay with Claude sessions.
- [ ] 1.3 hexide-mcp reviews decision 7 against its constraints.
- [ ] 1.4 hexide-gen cites decision 9's `RunRequest` from #6812 for "the program to start when debugging a library".

## 2. The runner's hosted mode (security review before merge)

- [ ] 2.1 `HexIDE.Standalone` gains a hosted mode: it reads and writes DAP on two pipes named by `--channel`, never its
      standard streams. Before any program code runs, it checks both are pipes, clears their inheritance, points its
      standard streams at `NUL` or `/dev/null`, and logs its own diagnostics to a file. It exits when its input pipe closes,
      and doesn't listen anywhere. Tests: a closed input ends it; a non-pipe handle is refused; a write to standard output
      reaches nothing; no named pipe, socket or port is opened.
- [ ] 2.2 `HexIDE.Dap` gains the adapter side of its framing and connection, tested against its client side.
- [ ] 2.3 The IDE starts a runner per bitness, keeps it warm, sends a `hexide/` run request carrying the in-memory project
      written to a run folder, the region and the start options, and ends a silent runner by the process ID it started.
      Behind a setting, off by default.
- [ ] 2.4 `IRunEngine.Prepare` becomes `PrepareAsync(RunRequest, CancellationToken)`; the `run-engine` delta's scenarios as
      tests.
- [ ] 2.5 A crash, a hang and a killed IDE, each as a test with the runner in a separate process.
- [ ] 2.6 The runner as untrusted (decision 4): a size limit on every frame, a schema check on every message, reverse
      requests refused, and a test for each runner-to-IDE message in decision 4's table.
- [ ] 2.7 Windows: the runner started through `CreateProcessW` with `PROC_THREAD_ATTRIBUTE_HANDLE_LIST`, and a test that
      lists its handles, and one that a `Shell`ed child holds no handle to the channel. Linux and macOS: check once that a
      runner holds no descriptor but its channel's two and its standard streams.

## 3. Debugging over DAP

- [ ] 3.1 The runner answers DAP from the interpreter's `DebugController`, for every row of decision 5's table.
- [ ] 3.2 The IDE's `IDebugController` over a DAP session; the debug views and the automation debug tools on it.
- [ ] 3.3 `hexide/runToLine`, `hexide/setWatchBreaks` and `hexide/errorAnswer`, each specified and tested.
- [ ] 3.4 Ctrl+Break handled in the runner.

## 4. Windows, dialogs and automation

- [ ] 4.1 CommonDialog's print, color and font dialogs in the runtime, for the runner and made programs alike (#4148).
- [ ] 4.2 Program windows reactivated by the runner on Continue; the reset prompt disables the runner's windows through a
      `hexide/` request.
- [ ] 4.3 `IProgramAutomation` in Core, with no HTTP or Avalonia types, handed over only in the automation grant's context;
      `SetLockKey` moved onto it (#7001); a test that no add-in can obtain it. `IRunningProgram` stays for observing, on
      runner identifiers (security review before merge).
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

- [ ] 5.1 #6383's design, as a linked OpenSpec change with hWnd in the same pass, reviewed for security.
- [ ] 5.2 `Declare` calls in the runner (#6383), `QueryPerformanceCounter` first: ByVal and ByRef, String's ANSI conversion,
      Currency, UDTs, `Alias`, `Lib` resolution, and errors 48, 49 and 453, each measured on VB6 first.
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
