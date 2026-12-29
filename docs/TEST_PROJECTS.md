# HexIDE Test Project Corpus

This document catalogues the real-world VB6 projects used to verify round-trip serialisation fidelity. The goal is to ensure that loading and saving any project in HexIDE does not corrupt project state — even in the presence of unknown or unmodelled serialisation items.

---

## How to use this corpus

Round-trip fidelity is verified by the `HexIDE.Runtime.Tests` xUnit harness (see `SerializationCorpusTests.cs`; inline regression cases are in `SerializationRoundTripTests.cs`). For each project, the harness asserts:

1. **Deserialise succeeds** — no exception, no error-sink entries for known-format files
2. **Re-serialise is parseable** — output of `Serialize()` can be fed back into `Deserialize()` without error
3. **No key loss** — every key present in the original appears in the round-tripped output
4. **No value mutation** — values for preserved keys are identical (modulo deliberate canonicalisation, e.g. path separator normalisation)
5. **`.frx` byte identity** — when no blob-backed properties were modified, the `.frx` output must be byte-for-byte identical to the original

The `.vbp` corpus comparison resolves each parsed `Reference=` path from its own project folder
using Windows path semantics (#2274). Absolute and relative spellings of the same library compare
equally; every other byte, including the rest of the reference line, remains significant. VB6 saves
a same-drive library relative, so a project moved from another drive need not retain its path spelling.
Line order is compared strictly for every project, the VB98 Template tree included: a VB6 save
with no edit keeps every line where it was read, and VB6's own saves of its templates showed it
(#2274). Only confirming the References dialog regroups a save, and the corpus round trip never
does.

To run the corpus tests locally:

```
cd IDE && dotnet test --project HexIDE.Runtime.Tests/HexIDE.Runtime.Tests.csproj -- --filter-class "*SerializationCorpusTests"
```

Few tests carry a trait, so filter by type name. The exceptions are `Category=ToolDescription`, which
`[ToolDescription]` puts on the classes that pin a tool's description
(`IDE/HexIDE.Tests/Infrastructure/ToolDescriptionAttribute.cs`), and one `Timing` and one `Fast` test
(`X87MathFastTests`, `McpRestartTests`).

The corpus is discovered rather than configured. `corpus/designer` and `corpus/member-attributes` are
required even with `HEXIDE_ROUNDTRIP_CORPUS` (a `;`-separated list of directories). That variable replaces
the default additional roots: the optional VB98 template tree (`VB6_TEMPLATES`, or the standard VB98
`Template` folder) and the required repository `demo/`. Missing required roots fail the lane (#1016).
The two whole-file grammar lanes, the header check and the IDE/server region-parity check always require
both `demo/` and `corpus/designer`, even with an explicit corpus.
The interpreter's whole-file grammar lane parses what the interpreter parses: each file with its conditional
compilation applied, under VB6's constants and no project arguments, so only the file's own `#Const` lines count
(#5837). An inactive branch is never parsed there, as in the interpreter (#1112).

Both whole-file grammar lanes follow the project loader's decoding for a fresh read without a recorded
encoding, using host ANSI unless UTF-8 is declared or detected, with Latin-1 as the final fallback (#6611).

Tests that read named Template files instead go through `Vb6Template` (#1440): `VB6_TEMPLATES` may name
the `Template` folder or the one above it. A set variable under which a test's file is not found fails the
test, naming what it tried; only an unset one on a machine without VB6 skips. CI has no VB6 install, but
still reads the repository corpora, including VB6-authored designer and member-attribute files.

The run writes a per-file report to `hexide-roundtrip-report.txt` beside the test assembly
(`AppContext.BaseDirectory`, normally `IDE/HexIDE.Runtime.Tests/bin/Debug/net11.0/`), listing
every `DIFF`, `BLOB-LOSS` and `BLOB-DIFF` with the first few differing lines. That is the full report — the
JSON report and the `--roundtrip` / `--corpus` / `--report` flags described here previously do not exist;
`HexIDE.Standalone` implements two non-GUI modes: `--check <project.vbp>`, which loads a project and prints
per-module results, and `--headless`, which runs a `Sub Main` project ([docs/command-line.md](command-line.md)).
Only the runner under its own name reads them: a made program takes every argument as its own (#6391).

The `.vbp` lane writes `hexide-vbp-report.txt` in that same assembly directory. The whole-file grammar
lanes likewise write `hexide-whole-file-grammar-interpreter.txt` beside the runtime test assembly and
`hexide-whole-file-grammar-lsp.txt` beside the LSP test assembly (normally
`LspServer/HexIDE.VbLspServer.Tests/bin/Debug/net11.0/`). Each checkout and each separate
`--artifacts-path` output keeps its own reports; look beside the assembly in the selected output directory
when overriding the build output.

---

## Project smoke checks (#2505)

`ProjectCorpusSmokeTests` in `HexIDE.Tests` opens projects through the real `ProjectService` and saves
scratch copies. It always includes `demo/`, `corpus/designer`, the member-attribute round-trip and
`saved*` evidence directories, and `corpus/inbox-controls/saved`.
`VB6_TEMPLATES` adds its tree when set. `HEXIDE_ROUNDTRIP_CORPUS` accepts
semicolon-separated roots; a configured root that is missing fails the test. Project discovery is
case-insensitive for `.vbp` extensions, including on Linux.

Run from the repository root:

```sh
HEXIDE_FOREIGN_LSP_DOWNLOAD=0 pwsh scripts/test.ps1 IDE/HexIDE.Tests -- --filter-class 'HexIDE.Tests.Corpus.ProjectCorpusSmokeTests'
```

Each project gets its own scratch copy of its corpus root. The harness compares every copied file
byte for byte after normalising only the original project's reference paths, detecting added and deleted
files too. Same-drive reference paths become relative; other drives and unresolved paths stay as read
([measured in #2274](vb6-fidelity-oracle/a-references-path-and-the-line-order-a-save-writes.md)).
The harness uses the file's path, as HexIDE does today; it does not resolve registered libraries or
substitute library identities. An ActiveX EXE with no `Retained=` line is expected to gain `Retained=0` between
`Unattended=0` and `ThreadPerObject=0`, as VB6's save adds it (#2459). Every other byte must match.
File paths compare case-insensitively on Windows and macOS, ordinally on Linux. A reported save refusal is allowed, but never
excuses changed bytes. The original corpus is untouched. A member outside the scratch copy of the corpus root,
by an absolute path or one that climbs out of it, is refused before saving, since saving it would write a file that
isn't a copy; symbolic links are rejected. A member elsewhere in the copy, as a shared `..\Shared\Util.bas`
beside the project's folder, is saved there as the IDE would save it (#5845).

The JSON report is `TestResults/hexide-project-smoke-report.json` beside the IDE test assembly, with
one result per project: opened, identical/different/refused save, differing relative file paths, expected reference-path `Normalisations`, and
any exception including its stack. Each result's `Evidence` path names a directory beside that report;
for each differing file, `original/` and `saved/` hold its exact bytes before and after saving. A missing
side means the file was added or deleted. Evidence from the preceding sweep is cleared before each run.
Where an error stopped a run, `Run.At` says where: `module Module1, procedure Main, line 4`, with an accessor as `Total(Get)`
and the line counted from the top of the file. It says `procedure not known`, `outside any procedure` or `not known` where that's
all there is, and is null where no error was reported. `Run.Detail` never holds the place (#6609).
`Run.StartupFormShown` says whether the startup form's window had opened when a run ended by itself, at an error or at its end. It's
null for a program that starts at `Sub Main`, for a startup form that's an MDI child, and for a run stopped at a time limit.
`TestResults/hexide-project-smoke-summary.json` beside the report counts runs by `Run.Status`, with statuses in ordinal order.
The normal `HexIDE.Tests` suite runs this lane, including in CI, whose failure upload includes
`TestResults`. Test diagnostics are developer-facing; no IDE strings change.

The first Linux sweep opened 29 projects without a crash but changed five demo forms. The
[line-by-line audit](project-smoke-save-audit-2505.md) records all 66 differing lines, original and saved:
one trailing ASCII space was added to each block opener. The hand-authored demos now use the recorded
VB6 block-opening whitespace, so the sweep requires byte identity apart from the measured reference-path normalisation above. The same differences
were reproduced with CRLF inputs, which `.gitattributes` already enforces on these files on Linux too.
Three evidence-writing regression cases cover changed, added and deleted files on Linux.

After comparing the saved bytes, each scratch project starts in F5 mode in an isolated Avalonia headless
worker process. This uses the made program's startup with Compile On Demand enabled. A deferred error
ends the worker's run if the procedure is called. The `ProjectSmokeRunner.StartupSeconds` constant
bounds startup at **3 seconds**, including synchronous
loops. A project whose startup is a form is watched from when that form's window opens, which a slow build or
`Form_Load` can delay past the 3 seconds. After `ShowSeconds` (30 seconds by default), a startup form whose
declarations, Initialize or Load have yet to finish is reported as `still loading`. A completed start is
reported as `did not show` if the worker is still running and no form window has opened. A longer
`HEXIDE_SMOKE_SHOW_SECONDS` window may let a slow Load reach the program's outcome
([#6803](https://github.com/hexide-io/HexIDE/issues/6803)).
A Sub Main project is watched from entry to Main, after parsing, the pre-pass and module declarations;
if Main has not started within `ShowSeconds`, the run reports `Sub Main did not start`
([#4863](https://github.com/hexide-io/HexIDE/issues/4863)). For reruns with longer windows, set
`HEXIDE_SMOKE_STARTUP_SECONDS`, `HEXIDE_SMOKE_SHOW_SECONDS` or `HEXIDE_SMOKE_TIMER_SECONDS`.
An unset or blank value uses the default. Any other value must be a positive whole number written
with digits alone. A malformed value fails the sweep at startup. The worker can insert a test-only delay after
`.ready` to check that preparation does not spend this window. A Timer that startup sets going, as the demos' `Form_Load`s do, is then watched until one of its events has
finished, up to `TimerSeconds`, 30 seconds from the form showing, so an error in its handler fails the run
whenever its first tick comes (#4774). Worker preparation has a separate 60-second watchdog starting when the worker writes its entry
marker. The test host has up to 300 seconds to enter the worker, so its own startup does not spend the
project's preparation budget (#2934). Both waits are bounded. Regression fixtures allow 30 seconds for
cold JIT work when asserting completion/refusal/fault results; the infinite-loop fixture uses the corpus
limit. MsgBox chooses its first offered button;
InputBox accepts its default text. These are scripted smoke inputs, not VB6 fidelity expectations.
The worker uses the scratch project directory as its working directory and is killed after reporting or
timing out. This is process isolation, not a security sandbox: only run trusted corpus programs.
A marker the runner cannot delete within its shared two-second deletion budget is named in the run's
detail, and the run keeps its status ([#6610](https://github.com/hexide-io/HexIDE/issues/6610)).

Make then uses `ProjectService.MakeProject`, writing its runner and project archive under
`smoke-output/` in the scratch project directory. It finds a published runner under
`HEXIDE_MAKE_RUNTIME/standalone/`, defaulting to `artifacts/make-runtime/standalone/`, as the existing made
program tests do. Publish it using the command in `MadeProgramTests` to exercise successful Make locally.
A missing runtime or a save cancellation is reported as a refusal with its reason, never as a successful
Make. The packaging regression uses a fixture runner and checks the archive on Linux; it does not prove
the published executable starts.

Before deleting each scratch copy, the harness clears read-only marks in it. If cleanup fails,
the project's `CleanupError` names the copy and gives the reason. The sweep keeps the project's results
and continues with the next project ([#8461](https://github.com/hexide-io/HexIDE/issues/8461)).

The report includes `Run` and `Make` status/detail pairs for every project, even after a save refusal or
an execution fault. Startup reports `ran to completion`, `ran to the time limit`, `still loading`, `did not show`,
`Sub Main did not start`, `timer did not fire` when a Timer armed and none
of its events finished in time, `refused` for
`NotImplementedException` (also used when no startup path is configured), or `crashed` for every other
exception, preserving the stack. When procedures were deferred, `Deferred` lists their modules, member
names, declaration lines, error lines and messages. A crash retains its status. Other runs with entries
report `ran with deferrals` and give their original status and detail in the detail field.
`MadeProgram` reports the status and detail from a second worker using `VBLoader.RunMadeProgram`.
That worker runs only when the F5 run deferred something. The deferral rules come from
[#7204](https://github.com/hexide-io/HexIDE/issues/7204).

Make reports `made`, `refused` or `crashed`. Crashes, unexpected save differences and `ran with deferrals`
fail the sweep. No interpreter behaviour is changed or newly claimed as VB6-measured by this harness. Its fault
fixture uses `Err.Raise 5`, already [measured in #877](vb6-fidelity-oracle/when-err-is-cleared-and-what-a-running-handler-traps.md).

## Corpus coverage targets

The corpus should cover the following axes. Track gaps in the table below.

| Axis | Target | Current coverage |
|---|---|---|
| Project types | EXE, OleDll, OleExe, Control (.ocx) | EXE, and one Control (`corpus/designer/PagProbe.vbp`) |
| Module types | Form, Module, Class, UserControl, PropertyPage | All five (`.ctl` and `.pag` in `corpus/designer/`) |
| References | Projects with many `Reference=` / `Object=` lines | One `Object=` each (`corpus/inbox-controls/`) |
| Project groups | `.vbg` with 2–3 member projects | None |
| VB6 service pack versions | SP3, SP4, SP5, SP6 | Unknown |
| OCX-heavy projects | Multiple third-party OCX dependencies | None |
| Large projects | 20+ forms, 50+ modules | None |
| Small/trivial projects | Single form, no references | The probe projects under `corpus/` |
| Pure code projects | `.bas` / `.cls` only, no forms | `corpus/member-attributes/` |

---

## Projects

### PhotoDemon
- **URL:** https://github.com/tannerhelland/PhotoDemon
- **Type:** Standard EXE
- **Modules:** Large (50+ forms, many modules)
- **References:** Several — GDI+, various Windows APIs
- **OCX:** Minimal — most UI built at runtime
- **Notes:** Primary test project. Poor designer test case (runtime-built UI) but excellent serialisation stress test due to size and complexity. VB6 SP6.
- **Licence:** BSD
- **Round-trip status:** 🔲 Not yet tested

### Krool Common Controls
- **URL:** https://github.com/Kr00l/VBCCR
- **Type:** ActiveX Control (.ocx)
- **Modules:** Medium
- **References:** Standard — ComCtl32, shell
- **OCX:** Self-referential (tests its own controls)
- **Notes:** Good for OleExe/Control project type coverage. OCX-heavy demo projects exercise the `Object=` deserialisation path.
- **Licence:** LGPL
- **Round-trip status:** 🔲 Not yet tested

---

## Wanted — coverage gaps to fill

The following project types are needed but not yet sourced. If you add a project, verify its licence permits use as a test fixture before committing.

| Gap | Notes |
|---|---|
| Standard EXE, small/trivial | Single form, few controls — good baseline |
| Standard EXE with `.vbg` group | Two or more related projects in a group file |
| ActiveX DLL | COM server, no forms, pure code modules |
| ActiveX EXE | Out-of-process COM server |
| UserControl project | `.ctl` files, OCX output |
| OCX-heavy consumer | Project that references many third-party OCXs (Sheridan, VSFlexGrid, etc.) |
| PropertyPage examples | Any project using `PropertyPage` modules |
| `.res` resource file | Project with an explicit `Resource=` line in `.vbp` |
| SP3/SP4/SP5 headers | Older service pack format variants (header line differences) |

**Good sources to check:**
- GitHub: search `language:"Visual Basic" extension:vbp` 
- SourceForge VB6 archive
- Planet Source Code (partially preserved on archive.org)
- VBForums CodeBank
- CodeProject VB6 articles with attached source

---

## Corpus management rules

1. **Licence first.** Verify licence permits use as a test fixture before adding. When in doubt, a CI fetch script pointing at a public URL is safer than committing source.
2. **Self-contained only.** All referenced files must be present (or the missing reference must be documented and handled gracefully by the harness).
3. **No binaries.** Do not commit compiled `.exe`, `.dll`, or `.ocx` outputs — source only.
4. **Version the results.** Corpus run logs are committed so regressions between runs are visible in git history.
5. **Document failures.** A project that currently fails round-trip is still useful — document the known failure reason so it becomes a tracked regression target.

---

## Known failure modes (to investigate)

| Failure mode | Affected projects | Status |
|---|---|---|
| Unknown `.vbp` keys silently dropped | All | 🟢 Fixed: kept verbatim (`ProjectDeserializer`, `UnknownPreSectionLines`) |
| `.frx` offset corruption on rewrite | Any project with blob-backed properties | 🟢 Fixed: companion files are preserved, never regenerated ([README](../README.md#real-projects)) |
| Non-EXE project type serialisation | OleDll, OleExe, Control | 🟡 Partially fixed in Phase 22 |
| `Object=` (OCX) round-trip | Any project with third-party controls | 🟡 In-box OCX forms covered (`corpus/inbox-controls/`, `InBoxCorpusStateTests`); third-party OCXs not yet tested |
| `Reference=` MISSING state | Any project with unresolved references | 🔲 Not yet tested |
