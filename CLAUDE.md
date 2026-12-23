﻿# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

**HexIDE** — a cross-platform, customisable IDE in C#/Avalonia UI. The VB family (VB6, VBA and twinBASIC) is its first and deepest language support, and its VB6 profile gives it the classic IDE's look and muscle memory. Other languages attach through language servers and providers. Its own interpreter and forms runtime sit behind the same seams as any other engine, as a peer rather than a fallback. **No language gets special treatment in the IDE itself** (decided 2026-12-12): a language's look is a profile and its behaviour a provider. New code and strings in the IDE never name a language; a language's name reaches the UI only from its provider or profile, and the VB6-named surfaces that remain move to their provider as #6812 and #3411 reach them. The language-analysis limit below still applies to the VB family. Build a seam when VB developers need it, shaped so another provider could use it, and check it against a provider that exists (twinBASIC, RDCore, a foreign language server), not an imagined one. Originally derived from [AvaloniaVisualBasic6](https://github.com/BAndysc/AvaloniaVisualBasic6) (MIT). Monorepo with two halves — `IDE/` and `LspServer/` — both **MIT**. The LSP server runs as a separate process (stdio) for crash isolation and a replaceable backend, not for any licensing reason.

## Build & Test

Requirements: .NET 11 SDK. No Java needed — `Antlr4BuildTasks` bundles the ANTLR tool.

```sh
# Build & run (from repo root)
cd IDE && dotnet build HexIDE.Desktop/HexIDE.Desktop.csproj
cd IDE && dotnet run --project HexIDE.Desktop/

# Tests (from the repository root)
pwsh scripts/test.ps1 IDE/HexIDE.Runtime.Tests/          # VB6 interpreter tests
pwsh scripts/test.ps1 LspServer/HexIDE.VbLspServer.Tests/ # LSP server tests
pwsh scripts/test.ps1 IDE/HexIDE.Tests/                  # IDE ViewModel tests (foreign servers — see below)
pwsh scripts/test.ps1 IDE/HexIDE.Integration.Tests/      # Headless Avalonia UI tests
pwsh scripts/test.ps1 IDE/HexIDE.Runtime.Integration.Tests/ # Headless Avalonia tests of the runtime alone
pwsh scripts/test.ps1 IDE/HexIDE.TwinBasic.Tests/        # twinBASIC container reader tests

# Run a single test — NOTE the `--`, and that this is NOT VSTest's --filter (see below)
pwsh scripts/test.ps1 IDE/HexIDE.Runtime.Tests/ -- --filter-method "*DebugPrint_WithStringLiteral_ShouldOutputCorrectString"

# One class, or an arbitrary slice
pwsh scripts/test.ps1 IDE/HexIDE.Tests/ -- --filter-class "*CodeEditorViewModelTests"
pwsh scripts/test.ps1 IDE/HexIDE.Tests/ -- --filter-query "/*/*/CodeEditorViewModelTests/*"
pwsh scripts/test.ps1 LspServer/HexIDE.VbLspServer.Tests/ -- --filter-class "*WireContractTests"

# Publish (both needed for the "Make EXE" IDE feature)
cd IDE && dotnet publish HexIDE.Desktop -f net11.0 -o bin/
cd IDE && dotnet publish HexIDE.Standalone -f net11.0 -o bin/standalone/

# Release publish (AOT/trimmed removed — add-in system uses Assembly.Load which is incompatible with AOT)
cd IDE && dotnet publish HexIDE.Desktop -f net11.0 -o bin/

# LSP server
cd LspServer && dotnet build HexIDE.VbLspServer/
```

**A test run that could hang carries a hang-dump timeout**, as CI's headless steps do:
`pwsh scripts/test.ps1 IDE/HexIDE.Integration.Tests/ -- --hangdump --hangdump-timeout 20m`. Set it well above
the suite's length, as a budget for the whole run. The timer counts only quiet time, minutes in which no test
starts or finishes (#2618). Before #2008 it didn't on macOS: the old HangDump's activity signal never reached it
there, so it counted the whole run (#3874). The two headless suites and `HexIDE.Tests` (#2128)
reference `Microsoft.Testing.Extensions.HangDump` today. Another project rejects the option until it has
the package, with its licence line.

CI runs four build jobs in `.github/workflows/build.yml` alongside two guard jobs.
`build-ide` (Linux), `build-ide-desktop` (Windows, Windows on Arm and macOS) and the advisory
`build-runtime-x86` (both runtime suites under WoW64) run from `IDE/`. `build-lsp-server` runs from `LspServer/`.

Failed test jobs upload their `TestResults` directories as `test-results-<job>-<OS>` artifacts, retained for
seven days (#1309). This includes all three `build-ide-desktop` matrix runners. If a test host crashes and
`dotnet test` prints only a log path, download that job's artifact to read the reason.

CI, `scripts/test.ps1` and `scripts/test-linux.sh` enforce test-count floors from `MIN_TESTS_*` in
`.github/workflows/build.yml` (#883). A short run must fail so its logs are kept by #1309.
The six floors are about 95% of the measured totals recorded beside them; raise them
when the suites grow. Both scripts use a floor of one for a filtered run, or accept an explicit
`--minimum-expected-tests` after `--` for a known slice. Run local suites from the repository root
with `pwsh scripts/test.ps1 <project> [arguments]` (Windows PowerShell 5.1 also works via
`powershell -ExecutionPolicy Bypass -File scripts/test.ps1`). Its final PASS/FAIL follows the exit
code: MTP can print `Passed!` even when the floor fails. Bare `dotnet test` has no default floor.
A project default was checked with MTP 1.9.1, then this tree's, for #2264: filters do not disable it
and a later floor is rejected
as a duplicate, so it would break filtered runs. Argument checks run with
`pwsh scripts/test.selftest.ps1` and `bash scripts/test-linux.selftest.sh`.
The async test-context lifetime fix is tracked separately in
[#2194](https://github.com/hexide-io/HexIDE/issues/2194).

**Run `bash scripts/check-tree-hygiene.sh` before pushing anything that touches docs or config.** It takes
seconds locally and a full CI cycle otherwise, and it fails on things that look entirely innocuous while
you are writing them: an illustrative Windows user path in a troubleshooting example is, to a scanner,
indistinguishable from a real one — and that scanner is what stops a machine-specific path reaching a
public repository. Do not reason about whether yours is "obviously" generic; just run it.

### The foreign-server tests fetch real third-party language servers

`HexIDE.Tests` drives language servers **HexIDE did not write** — the only
check that the client speaks LSP to something that does not accommodate it. A client and server by one hand
agree with each other rather than with the specification, which is how three defects hid until a foreign
server was pointed at (`ForeignServerFixture.cs` has the history).

**Teardown is covered by `RealServerShutdownTests`** (#491): all five foreign servers and the bundled
one go through `didClose`, `shutdown` and `exit`, with the shutdown reply checked and each process's
exit code read. The results are in [`docs/foreign-language-servers.md`](docs/foreign-language-servers.md).

That coverage was missing when a non-conformant `shutdown` hid behind best-effort registry disposal
and `VBLspClient.StopAsync` swallowing its own exceptions. Tests in `HexIDE.VbLspServer.Tests` sent the
same request themselves, and the bundled server accepted it — so the suite agreed with the bug. It was
found by driving an externally-authored server and reading its **exit code**: LSP has a server exit 0
when a shutdown preceded exit and 1 otherwise, which made HexIDE's every clean exit look like a crash to
any supervisor (hexide-io/HexIDE#312).

The lesson generalises past the one bug: **an assertion that a request did not throw is not an
assertion that the server accepted it**. When adding a protocol test, prefer asserting the wire frame
or an observable server-side consequence over asserting
that our own call returned. `ShutdownWireShapeTests` is the worked example — it reads the bytes,
because a `[JsonRpcMethod]` handler cannot tell you whether `params` arrived as `[]`, `{}`, `null`, or not at
all, and those four are not interchangeable to a real server. Measured against rumdl 0.2.64,
`"params":null` is refused with `-32602`, `Unexpected params: null` (#368).

Five servers. Four are chosen for **framework** diversity rather than language diversity — interop bugs
come from the server's LSP library, not from the language being analysed — and the fifth for a delivery
*model* nothing else uses:

| Server | Framework | Obtained as |
|---|---|---|
| rumdl (Markdown) | `tower-lsp` | pinned binary download |
| texlab (LaTeX) | `lsp-server` | pinned binary download |
| vscode-json-language-server | `vscode-languageserver-node` | `npm ci` against a committed lockfile |
| clangd (C/C++) | LLVM's own | pinned binary download |
| ruff (Python) | `lsp-server` (shared with texlab) | pinned binary download |

**Read [`docs/foreign-language-servers.md`](docs/foreign-language-servers.md) before adding a sixth** — it
carries the full reasoning, including why a GPL-licensed server is consistent with a 100%-MIT tree, and the
bar for a new one (a protocol *shape* nothing else exercises, not simply another server).

Everything is fetched **on demand**, once, at a pinned version with a SHA-256 verified before anything
executes, into the gitignored **`artifacts/foreign-lsp/`**. Not committed: several megabytes per platform
against a repository whose whole history is a fraction of that, and the same again on every version bump.
Linux uses musl builds where offered, so one binary runs on any distribution.

**The cache path matters and is not arbitrary.** It used to sit under `IDE/HexIDE.Tests/tools/`, which
collides with the tracked `Tools/` directory holding real source — a collision invisible on Windows purely
because its filesystem is case-insensitive. Downloaded binaries live under `artifacts/`; nothing fetched
ever lands beside tracked files.

- **Use your own build instead**: set `HEXIDE_MARKDOWN_LSP`, `HEXIDE_LATEX_LSP`, `HEXIDE_JSON_LSP`,
  `HEXIDE_CPP_LSP` or `HEXIDE_PYTHON_LSP` to an executable, or put `rumdl` / `texlab` / `clangd` / `ruff`
  on `PATH`. All are checked before the download, so an explicit
  choice is never silently overridden.
- **Stay off the network**: `HEXIDE_FOREIGN_LSP_DOWNLOAD=0`. The affected tests then skip, visibly.
- **Forbid skipping**: `HEXIDE_REQUIRE_FOREIGN_LSP=1` turns "no server available" into a failure. CI sets
  this, because a silently skipped proof is the failure mode this whole fixture exists to avoid.

Every test that drives one carries `[ForeignServerFact]`, so
`git grep -l -E '\[ForeignServerFact' -- IDE/HexIDE.Tests` lists them; a hand-kept list or count
drifts, which is why there is none here. `ForeignServerFixture.cs` defines the servers and the availability
attribute, `RequiredServersTests` guards acquisition, and
[`docs/foreign-language-servers.md`](docs/foreign-language-servers.md) says what each server proves.

**The JSON-server tests need Node on `PATH`** — it is a harness dependency only, and nothing in HexIDE
requires it. A machine without Node skips them, except under `HEXIDE_REQUIRE_FOREIGN_LSP=1`, where they
fail. **WSL has no Node by default, so a WSL run fails those tests under that variable** until
`sudo apt-get install -y nodejs npm` is run there; CI installs it explicitly.

Bumping a version means editing the version and digests in `ForeignServerAcquisition.cs`. **Digest
provenance differs per server and the code records which** — take a digest from the publisher's own
checksum file where one exists (that attests the bytes are the ones the publisher intended); where the
publisher offers none, compute it and mark the provenance as computed here, which pins what was tested
against but attests nothing about origin. Never take a digest from a file you downloaded and call it
publisher-attested — that verifies only that the download completed.

### The LSP coverage table is guarded against the specification

`docs/lsp-client.md` carries a table of all 93 messages LSP 3.17 defines and which of them HexIDE
implements. It is **generated from the specification's own `metaModel.json`**, and
`ProtocolCoverageDocTests` fails the build if it drifts — a missing message, an invented method name, a
duplicated row, a wrong direction, or a stale headline count.

The model is fetched once into the gitignored `artifacts/lsp-metamodel/`, pinned to a **commit** rather than
a branch and verified by SHA-256. `HEXIDE_LSP_METAMODEL` points at a local copy; without it and offline the
tests skip visibly, unless `HEXIDE_REQUIRE_FOREIGN_LSP=1` is set, which is CI.

**Regenerate the table, do not hand-edit it.** That guard exists because the document these replaced drifted
into fiction unnoticed for months — six architecturally-forbidden features listed as planned, a compiled-out
check described as working, three wrong counts. A ninety-row table is the most drift-prone thing in the
repository, and it is the one artefact here that cannot rot silently.

### Verify on Linux before pushing — `build-ide` runs on `ubuntu-latest`

The IDE parses and writes Windows-native formats (`.vbp`, `.vbg`, `.frm`), so a whole class of defect is
**unreachable on a Windows dev box and only fails on CI** (see the two `System.IO.Path` entries under
Gotchas). Run the suites under WSL rather than discovering it a push later:

```sh
# Ubuntu + dotnet-sdk-11.0. 26.04's own repos don't carry it yet (checked 2026-11-16), so it comes from Ubuntu's .NET backports PPA.
#
# `apt-get update` is NOT optional, and leaving it out is why this used to fail. The SDK takes a new
# point release most months, and apt asks for the exact version its local list names. A list more than
# a few weeks old therefore asks for .deb files already rotated out of the pool, and every one 404s --
# ten of them, naming every dotnet10 package, which reads as a broken archive rather than a stale
# cache. Measured 2026-09-16 on a working WSL: lists three weeks old, index wanting 10.0.111, pool
# holding 10.0.112. One `apt-get update` and the same command installed cleanly.
wsl -e bash -lc 'sudo add-apt-repository -y ppa:dotnet/backports && sudo apt-get update && sudo apt-get install -y dotnet-sdk-11.0 rsync'

# From the root of any checkout or worktree: copy it to WSL's own filesystem and run one suite there.
# The export drops the Windows PATH entries WSL appends. With them, every process start searches the 9p
# mount, and test workers took 65 to 72 s to start instead of 2.6 s (measured 2026-11-02), which is what
# timed out ProjectSmokeRunnerTests and the corpus smoke test there.
wsl -e bash -c 'export PATH="$(printf "%s" "$PATH" | tr ":" "\n" | grep -v "^/mnt/" | paste -sd:)"; bash scripts/test-linux.sh IDE/HexIDE.Runtime.Tests/'
wsl -e bash -c 'export PATH="$(printf "%s" "$PATH" | tr ":" "\n" | grep -v "^/mnt/" | paste -sd:)"; bash scripts/test-linux.sh IDE/HexIDE.Tests/ -- --filter-class "*CodeEditorViewModelTests"'
```

**Use the script, not a build on `/mnt/c`.** It copies the tree as it stands on disk, uncommitted edits
included and without `.git`, `bin`, `obj` or `artifacts`, to `~/hexide-linux/<folder>-<hash of its path>`,
and runs `dotnet test` there. Building on the `/mnt/c` mount itself does work, but the mount is 9p, and under
load a build writing its DLLs through it fails now and then with CS2012 "Read-only file system". A rerun
passes, so it reads as a flaky test rather than a flaky filesystem. Two sessions hit it twice on one night,
2026-10-23. The copy keeps its own `bin`, `obj` and `artifacts` between runs, so a second run builds
incrementally. It needs no `--artifacts-path`: its build output can't stomp the Windows tree, and the copy
still holds `IDE/` and `LspServer/` for `GrammarParityTests.RepoRoot()` to find. Delete the folder to start
clean.

Expect the result to match Windows. Before #1045's test correction, `VbLocaleTests`' ar-SA row failed under
WSL's newer ICU because its default calendar is already Gregorian. Measured 2026-10-24 before the correction:
`HexIDE.Runtime.Tests`
4887 passed, 12 skipped, that one failed, in 6 minutes the first time and 4½ the second. To confirm the setup
still has teeth, run the script from a `git worktree` at a commit predating a known cross-platform fix and
check it fails there.

### And for the version gap WSL leaves — Podman, matching CI's distro

WSL closes the Windows-path class. Whether it is also the Linux CI runs depends on GitHub's `ubuntu-latest`,
which **moved from 24.04 to 26.04 from 2026-10-19**: the job log's "Operating System" group reads
`Image: ubuntu-26.04` (first noticed on batch 49, 2026-10-26). So WSL and CI now run the same Ubuntu release:

| | Ubuntu | ICU | glibc |
|---|---|---|---|
| CI (`build-ide`, `ubuntu-latest`) and the container below, since 2026-10-19 | **26.04** | **libicu78** | 2.43 |
| WSL | **26.04 LTS** | **libicu78** | 2.43 |
| CI before 2026-10-19 | 24.04 | libicu74 | 2.39 |

The CI row was checked on 2026-11-03. Run 41671865048's `build-ide (linux)` log names image `ubuntu-26.04`
20261025.179.1 on Ubuntu 26.04.1 LTS, but prints neither library. ICU 78.2 is from the runner image's
published readme (20261026.180.1, the next build), and glibc 2.43 from Ubuntu 26.04's archive. The
container's base image installs `libicu78` and `libc6` from the same release.

Before the move they were four ICU major versions apart. .NET takes string comparison, casing and
culture-sensitive formatting from the platform's ICU, and this project compares VB6 identifiers
case-insensitively everywhere, ships a language pack for every Windows tier-1 language, and round-trips culture-sensitive values into
Windows-native files. So a divergence there would present exactly as the original bug class did: green
locally, red on CI. **The container's tag follows CI's release.** Check the job log's `Image:` line when a
Linux failure won't reproduce under WSL, and move the tag below when `ubuntu-latest` moves again; a
container pinned to the release CI has left reproduces nothing.

```sh
# One-time. Podman, not Docker Desktop — the latter needs a paid subscription at 250+ employees or
# $10M+ revenue, and this file is instructions a contributor follows. See hexide-io/HexIDE#253.
podman machine init && podman machine start

# Any suite, in a container on CI's own Ubuntu version. Replace <clone-root> with your checkout.
podman run --rm \
  -v "<clone-root>:/repo" \
  -v hexide-nuget:/root/.nuget \
  -w /repo/IDE \
  mcr.microsoft.com/dotnet/sdk:11.0-resolute \
  dotnet test HexIDE.Tests/ --artifacts-path /repo/artifacts/container
```

- **Run it from PowerShell.** In Git Bash the same command fails with `workdir "C:/Program Files/Git/repo/IDE"
  does not exist` — MSYS rewrites the container-side `/repo/IDE` into a Windows path before podman sees it.
  `MSYS_NO_PATHCONV=1` fixes it if you want Git Bash; nothing is wrong with the command itself.
- **`--artifacts-path` is required and must point inside the repo.** The mount is shared, so without it the
  container's build stomps the Windows `obj/`/`bin/`, and pointed outside the repo,
  `GrammarParityTests.RepoRoot()` finds no directory holding both `IDE/` and `LspServer/`.
- **Mount the NuGet volume.** `--rm` discards the container's filesystem, so without it every run
  re-restores from scratch.
- **The SDK image has no Node**, so JSON-server tests skip, as do `[WindowsOnlyFact]` tests on Linux.
  See the foreign-server classes above and [`docs/foreign-language-servers.md`](docs/foreign-language-servers.md)
  for coverage. CI installs Node explicitly; do not set `HEXIDE_REQUIRE_FOREIGN_LSP=1` here unless you
  have added Node to the image.

**Measured on first setup (2026-09-06): no divergence.** `HexIDE.Tests` 961/965 and
`HexIDE.Runtime.Tests` 1432/1432 in the container, matching CI exactly, against 965 and 1432 under WSL. So
the ICU gap was real but **not live in that run** — a statement about the tests that existed, not a
guarantee. #1045 later exposed an ar-SA calendar assumption that fails on ICU 78; the test now follows
the platform's data. Reach for the container when a CI failure will not reproduce under
WSL; that is the case it was set up for.

**Fixed by #302 (2026-09-06), which runs `HexIDE.Tests`' Avalonia tests under `[AvaloniaFact]` with `TestApp`; #286 is
closed. What follows is the diagnosis, kept as a record. 282 tests failing together now is a regression of #302, not a
flake to re-run.**

**The 282-failure run was a thread-affinity race in the test harness, not a build problem.** Every so often
`HexIDE.Tests` reports a large batch of failures — **282**, the same number every time, because it is
exactly the set of tests that touch Avalonia — and passes on the very next attempt.

Each of those failures carries a real message, and it is always this one:

```
System.InvalidOperationException : The calling thread cannot access this object because a different
thread owns it.
   at Avalonia.Threading.Dispatcher.VerifyAccess()
```

**The mechanism.** `AvaloniaTestSetup.EnsureInitialized`, since removed, bound Avalonia's dispatcher to whichever thread
calls it first, and every later access must come from that same thread.
`TestParallelization.cs` disables parallelisation, which prevents *concurrency* but does
**not** guarantee *the same thread*: an async continuation may resume on a different pool thread, and when
that happens around the first initialisation, every Avalonia-dependent test afterwards is on the wrong
side of `VerifyAccess`. The suite has async-heavy tests (real stream I/O, JSON-RPC, timers) that make the
drift more likely, though the fault is the harness's, not theirs.

The `Setup was already called on one of AppBuilder instances` failures are the **same fragility wearing a
different face** — what you get when the first initialisation throws and the latch, which is set *after*
the call it guards, never latches. Both are tracked in
[#286](https://github.com/hexide-io/HexIDE/issues/286).

**What to do, before #302: re-run it, then believe the second answer.** A genuine failure reproduces and names
different tests; this one is always the same 282 with the same message.

**What this note used to say, and why it is worth recording that it was wrong.** It attributed the run to
MSBuild's up-to-date check loading a mismatched assembly set, told the reader to expect *no error message
against any of the failures*, and offered run duration as the tell. All three were wrong, and the middle
one is why it went unexamined for so long — a reader who has been told there is no error does not go
looking for one. The duration correlation was real but incidental: a run that fails 282 tests in their
constructors finishes sooner because it does less work. Diagnosed properly on 2026-09-06 by reading a CI
log instead of the note.

**When tests that wait for a command requery fail together, rule out a requery stuck on a replaced
dispatcher (#2921, fixed).** `CommandManager` is per thread, and headless Avalonia replaces the dispatcher
under it. A requery left pending on the old dispatcher never ran, and while it was pending no new one was
queued, so every later requery was lost and `FormatSelectionTests`' nine predicate cases failed together.
`RaiseRequerySuggested` now coalesces only with a requery pending on the current dispatcher.
`TestApp.BuildAvaloniaApp` seeds a pending requery before headless starts, so a regression fails those
nine cases at once.

**A headless run that ends hundreds short and still says `Passed!` lost those tests to xunit errors,
which MTP does not count** ([#2486](https://github.com/hexide-io/HexIDE/issues/2486)). xunit records a
test case that throws before its test starts as an error, not a failure, and its MTP adapter drops that
error. The summary, the exit code and a floor with room to spare all see nothing but a smaller total. So
read xunit's own report: add `--report-xunit --report-xunit-filename x.xml` after the `--`, then run
`bash scripts/check-xunit-report.sh` on the file. A relative `--results-directory TestResults` puts it in the
project's own `TestResults/` when run through `scripts/test.ps1` or `test-linux.sh`, on Windows and under WSL
alike. A bare `dotnet test` resolves it from the current folder, so CI names `<project>/TestResults`. CI does both on every step of the two headless
suites, `HexIDE.Integration.Tests` and `HexIDE.Runtime.Integration.Tests`. The cause measured was
Avalonia.Headless 12.0.2 starting each test on whatever context the dispatcher thread was left holding,
fixed by moving to 12.0.4. **Keep the headless packages at Avalonia's version.** `HeadlessTestContextTests`
fails loudly if one starts a test on a leftover context again.

**A second cause: a dictionary loaded by its `avares://` address before its assembly has loaded**
([#3663](https://github.com/hexide-io/HexIDE/issues/3663)). Avalonia finds an `avares://` address's compiled
XAML only in an assembly that is already loaded. A test application that merges such a dictionary first fails
every test of a class that has not yet touched that assembly, before the test starts. `dotnet test` said 25 of
25 while 42 tests never ran. Name the assembly through one of its types, as `HexIDE.Runtime.Integration.Tests`'
`TestApp` does, and judge a new headless project by xunit's report from its first run: it has no earlier total
to fall short of.

**A hung headless run ends with a report naming what was running**
([#2530](https://github.com/hexide-io/HexIDE/issues/2530)). Every step of the two headless suites passes
`--hangdump --hangdump-type Heap` (`Microsoft.Testing.Extensions.HangDump`, pinned with Microsoft.Testing.Platform
at 2.5.3) with a timeout well above the suite's length: 20 minutes for `HexIDE.Integration.Tests`,
which takes 11 to 13 minutes on macOS, and 10 for `HexIDE.Runtime.Integration.Tests`, which takes about one. The
results directory then holds a `*_hang.log` listing each
test still running and how long it had run, beside a heap dump with managed stacks
(`dotnet-dump analyze <file> -c "clrstack -all"`). CI turns the log into an error annotation and uploads both.
Before this, a hang ran out the step limit and left no report at all. Add the same options after the
`--` to get this locally.

## MCP Dev Loop

## Visual Verification — MANDATORY

HexIDE is a visual tool used by humans. Visual verification is not optional.

**MUST:**
- Treat every UI feature as incomplete until verified against the running IDE: `take_snapshot` for rendering/layout, and `dump_visual_tree` / `inspect_element` for **structured** assertions (a control exists, is enabled, has the expected value / selection / toggle state / providers) — which often replace a pixel snapshot.
- Discover and drive UI with the generic trio — `dump_visual_tree` to find a control, `interact` to navigate and act (select a page, click a button, toggle, type, open a dialog), `inspect_element` to confirm — plus `add_control` / `activate_document_tab` / `view_designer` for designer/tab setup. Set up required state autonomously; never ask the user to do something a tool can do. An add-in's first-load consent ("allow to load?") is a security prompt that no tool answers, by design (#6996), so a live check of an add-in needs the user to press Allow at first load: say so, and plan for them to be there, before starting.
- Build a **new** dedicated MCP tool only when the generic trio genuinely can't reach a surface **and** the tool-authoring policy in `openspec/specs/hexide-mcp-server/spec.md` justifies it (reads a model the tree can't see, persists/transacts, or beats path addressing). Otherwise, `interact` is the tool.
- **Record every MCP dev-server shortcoming you hit** — a surface it can't observe (e.g. a runtime modal layered over a running form), a property it can't set (e.g. an enum/colour), a lifecycle gotcha (e.g. tools dropping after refused calls while the IDE is down) — as a file of its own in [`docs/mcp-gaps/open/`](docs/mcp-gaps/open/), named after the issue filed for it, with symptom → workaround → suggested fix ([`docs/mcp-server-gaps.md`](docs/mcp-server-gaps.md) says how), so the tooling is improved deliberately instead of re-worked around each session. **State the exact call it failed with, arguments included** — a gap concluded from `dump_visual_tree`'s default `interactiveOnly: true` once recorded readable content as unreadable, and stood for weeks because nobody could tell the defaults had been used (#362).

**MUST NOT:**
- Assume AXAML renders as expected — Avalonia has rendering quirks invisible to tests
- Ask the user to draw controls, drag windows, navigate dialogs, or perform any action a tool can handle (`interact` clicks/selects/types/toggles and navigates modal dialogs)
- Use raw HTTP calls, PowerShell, or any bypass mechanism to work around missing MCP tool schemas
- Claim "correct by construction" as a substitute for verification against the running IDE
- Consider a UI feature complete without confirming it on the running IDE (a `take_snapshot` for rendering, and/or `inspect_element`/`dump_visual_tree` assertions)

**If you cannot verify a feature without user interaction, you are not done — drive it with `interact`, or (only if the authoring policy justifies it) build a tool.**

### The automation surface is a shipped UX, and is judged like one

**This surface is not internal scaffolding for whoever is building HexIDE.** It is exposed to every
developer who wants it, driven by models nobody here chooses. A suboptimal AI surface bites exactly as a
bad UI/UX surface bites a human user, and it gets the same treatment: issues, follow-ups, and a bar.

**"I found a way around it" is not the test.** Whoever found the way around it had context a first-time
caller does not. Judge a tool by what a model that has never seen it would do on first contact.

The worked example is in [`docs/mcp-server-gaps.md`](docs/mcp-server-gaps.md) and it was ours: the first
call to `list_lsp_messages` in a fresh session returned `{"messages":[],"matched":0}` and nothing else. The
author knew why — a language server starts on the first document of a language it claims, and nothing was
open. A caller who did not know that cannot tell *nothing happened* from *nothing was configured* from *the
tool is broken*, **which is the exact ambiguity the protocol inspector exists to destroy**, reintroduced
inside the tool built to destroy it.

So, for any tool added here:

- **An empty or surprising reply explains itself**, and says what to do next where there is an obvious
  next step. A count of zero that could mean four things must say which.
- **Check the generated schema's `required` array, not the C# signature.** A nullable parameter with no
  default value is still *required* on the wire, so the simplest question can cost five arguments while
  the C# reads as optional.
- **Enumerate the vocabulary a reply uses.** A `kind` of `Unconsumed` means nothing to somebody who was
  never told the set. Where the reply renders an enum, put `[DescribesEnum(typeof(T))]` on the tool:
  `ToolDescriptionEnumTests` then fails the build if the description leaves a member out (#400).
- **After editing a tool's or parameter's description, run every class that pins it**:
  `cd IDE && dotnet test HexIDE.Tests/ -- --filter-trait "Category=ToolDescription"` (#2903). The pins sit
  in classes whose names share no pattern, so a filter by class name misses some. `[ToolDescription]` marks
  each one, the length cap's `ToolDescriptionLengthTests` included, and `ToolDescriptionMarkerTests` fails
  when a class reads a tool's description without it.
- **Explain anything that looks like a defect and is not.** Sequence gaps beside a field called
  `framesDropped` read as data loss.
- **A reply that mutates reports the new state**, and reports it even when that state is empty.

**Record every shortcoming in `docs/mcp-gaps/open/` AND file it**, exactly as a human-facing defect
would be. An entry that lives only in that folder is a note to self; the surface ships either way.

**A relaunch keeps the tools a session already has. A tool the rebuild added arrives at the next call on Claude Code
2.1.346 and 2.1.352, the newest measured; 2.1.339 and earlier need `/mcp`, and versions between weren't measured. A
changed one that this session has already loaded needs a new session.** The server is stateless (#763), so there is
no session to go stale and no stream to drop. `shutdown_ide`, rebuild and relaunch leave an attached session's tools
callable: measured 2026-10-12 across three cycles, one with a rebuild and one holding the IDE down for 40 seconds,
and again on 2026-12-18 with about 18 and 48 seconds down. Since #7324 the IDE sends
`notifications/tools/list_changed` without declaring the capability (#7336), on each tool call's response until the
session lists the tools again. On 2026-12-18 a fresh Claude Code 2.1.346 session re-listed on it and called a tool
the rebuild added, with no `/mcp`; fresh 2.1.339 and 2.1.336 sessions never saw that tool. A fresh 2.1.352 session,
with the IDE down about 48 seconds, re-listed its tools on that notice and found the added tool at its next turn
(#7336's control). So after a rebuild that adds a tool, make one call, then look for the tool with ToolSearch. If it
isn't there, ask the user to run **`/mcp` and reconnect `hexide`**, not for a session restart. A session that started
with no IDE running has no attachment at all: relaunch, wait for `/health`, then ask for the same reconnect.

**A tool's schema, once a session has loaded it, stays as loaded: through `/mcp`, through compaction, and in
the session's subagents.** Measured 2026-10-12: after a rebuild and `/mcp`, a tool whose description changed
and which the session had not loaded read the new text, while one it had loaded read the old text, and so did
a fresh subagent asked for it. The tool's *behaviour* is the new build's; only what the session believes about
it is old. So a changed description or signature cannot be checked in the session that loaded it. Check it in
a new session or a headless test, and when a signature changed, expect a call built from the old one to fail.

**While the IDE is down, poll `/health` and do not call a hexide tool.** Each refused call counts towards
Claude Code's limit of three consecutive connection errors. The third closes the transport; the client retries
for about 15 seconds, gives up, and the tools stay gone after the relaunch until `/mcp` (measured 2026-10-12,
Claude Code 2.1.296). Three calls issued together in one turn are enough. A single one is harmless, and the count
resets at the next success.

**A build from before #763 brings the old failure back with it.** Several worktrees here predate it. A
stateful build holds a GET stream open, and from Claude Code 2.1.282 a shutdown that refuses that stream makes the
client give up on `hexide` unless the next build answers within about 15 seconds of the transport closing. The
2026-10-12 switch-over survived on its last retry, 18 seconds after the shutdown, because the build being launched was already compiled. So when swapping
to or from an old build, build the incoming worktree before shutting the outgoing one down, and if the tools are
gone afterwards, or the first call answers 400, ask for `/mcp`.
Before #763, whether a session survived a relaunch depended on the client version and the stream's age, not on how
the session attached; `docs/mcp-server-gaps.md` entry 3 has the measurements.

**Never reach for raw HTTP either way.** That rule is unchanged and is not about schemas: a bypass proves
nothing about the surface a real caller uses.

HexIDE exposes an embedded MCP server (opt-in via `--server-port <port>`). **The MCP server is a dev/automation tool and is `#if DEBUG`-compiled out of Release builds** — the `Server/` folder and the AspNetCore framework dependency are excluded from Release, so a distributed binary opens no port and `--server-port` is inert. A Release build opens no port at all; with `--automation`, or with that setting on, it claims a pipe for `HexIDE.McpBridge` instead, current user only, and with neither it opens nothing (#6844). The dev loop below uses Debug builds, so this does not affect it. With HexIDE running (Debug), Claude Code connects automatically via `.mcp.json` at the repo root, on port `HEXIDE_MCP_PORT` or 5123 when that is unset (see *Parallel sessions* below), and has access to these tools:

| Tool | Description |
|------|-------------|
| `get_project_info` | Current project name, path, forms, modules, carried files |
| `get_open_editors` | Open editor windows and active window |
| `get_document_tabs` | Every tab in the document region with title, type (`code`/`designer`/`tool`) and active flag, and `isModified`, whether the tab has the unsaved changes it marks with `*` (the title leaves the `*` out; absent on a tool tab or read-only view). `tool` is a document that is not an editor — the Object Browser, the connection list, the protocol inspector |
| `activate_document_tab(title?, name?, project?, type?)` | Make a tab active, by its `title`, or by a document's `name` (with `project`, and `type` code or designer when both are open) |
| `close_document_tab(title?, name?, project?, type?)` | Close a tab, addressed the same way |
| `get_diagnostics` | LSP errors and warnings |
| `open_file(name, project?, line?, column?)` | Open a form, module or carried file in the code editor (creates or activates tab). With `line` (and `column`), 1-based as the code window numbers them, put the caret there, opening any fold over it; a place off the text opens nothing; the note reads the caret back |
| `view_designer(name, project?)` | Open a form or UserControl in the visual designer (creates or activates tab; use before `take_snapshot`) |
| `run_project` | Start the VB6 runtime |
| `stop_project` | Stop the running project |
| `shutdown_ide` | Clean shutdown (triggers all shutdown handlers) |
| `take_snapshot(window?, inline?, includeFrame?)` | Capture a window's client area as PNG, without its title bar or frame, or with `includeFrame: true` on Windows the whole window as Windows renders it, frame included, even where another window covers it; `title` reports its actual title, and `activeDialog` remains for compatibility. Returns temp file path — read it with the `Read` tool to view. Under `window: "auto"`, the default, any other visible window (a dialog, the Find window, a running program's form) is captured in preference to the IDE's own, whether or not it is on top; `"ide"` captures the IDE. With the IDE on another machine, pass `inline: true` to get the image in the reply |
| `dump_visual_tree(root?, maxDepth?, interactiveOnly?, window?, match?)` | Walk the active window's **control-view** tree (structural wrappers collapsed; under `window: "auto"` any other visible window is preferred to the IDE's own, whether or not it is on top, modal or not, the Find window included; among several, a dialog wins, then the one with focus, then the one opened last). Each node carries an addressable `path`, automation ControlType, Name/AutomationId, DataContext VM type, and supported interaction providers. The discovery entry point; `match` finds nodes by name, id, class or view-model type without returning the whole tree. |
| `inspect_element(target, window?)` | Deep-inspect one control by `path`: supported providers, bounds, current value and toggle state, `selectionItems` (what is selected, not the items), a list's `itemCount`, and the DataContext VM's command, Command-bound method and property members (the surface `interact`'s reflection actions target). Pass the same `window` as the dump the path came from. |
| `list_lsp_messages(connectionId?, method?, failuresOnly?, afterSequence?, limit?)` | Recorded language-server envelopes — time, direction, method, id, size, outcome, latency — with no content. Answers "was it even sent" and "what came back", which diagnostics cannot. Works unarmed. |
| `get_lsp_message(connectionId, sequence)` | One message's body, as the bytes that crossed the wire. Needs the connection armed, except for a connection's handshake (initialize, its reply and initialized), which is always kept. |
| `arm_lsp_capture(connectionId?, armed?)` | Arms or disarms retention of message **bodies**. Session-scoped; use `--capture-lsp` to arm before the first connection exists. |
| `clear_lsp_capture(connectionId?)` | Discards the record and keeps the arming, so the next thing exercised is the only thing in it. |
| `export_lsp_conversation(connectionId?)` | Writes the conversation as JSON-lines plus a manifest and returns both paths. **Always pseudonymised** — this is the shareable form; `get_lsp_message` is the raw one and is not. |
| `get_lsp_capture_state()` | What is being recorded: every known connection, whether its bodies are kept, and what it has discarded. Read-only — ask this rather than arming something to find out what is armed. |
| `answer_next_file_dialog(path?, paths?)` | Pre-answers the next file dialog, so a Save As / Open / Export flow can be driven end to end. `paths` answers an Open that allows several files with all of them. A folder picker takes a `path` naming an existing folder. An answer a picker can't take answers as cancelled, and the reply of the tool whose action opened the picker says why, or else the next arm or clear does. A native picker is outside the control tree and no other tool can reach it. Omit `path` to answer as cancelled. Single-shot: arm it immediately before the action.  |
| `clear_file_dialog_answers()` | Discards armed answers, and reports how many there were — which is how you find out a step you thought opened a picker did not. |
| `set_lock_key(key?, state?)` | Sets Caps Lock, Num Lock, Insert or Scroll Lock `On` or `Off` as programs running in HexIDE read it, or back to `Keyboard`, so a StatusBar key panel's on state can be checked: `press_key` can't change the toggle Windows keeps. The machine's keyboard is untouched. Every reply lists all four keys with their `source`. DEBUG-only, like the server |
| `interact(target, action, value?, window?)` | Drive a control. Provider actions: `invoke`/`select`/`add_to_selection`/`remove_from_selection`/`double_click`/`set_value`/`set_range_value`/`toggle`/`expand`/`collapse`/`scroll`. Reflection actions (DataContext VM): `invoke_command`/`set_property`. Pointer actions: `wheel`, which turns the mouse wheel over the target through the window's input, as a person does, and says what scrolled; and `click`, which presses and releases a real pointer at a point on the target (`value` is an optional `x,y`, a button and any of shift/ctrl/alt, as in `10,5 right shift`; append `to x,y` or `to <path>:x,y` to drag with held moves and release coordinates relative to the target or named control; `to` cannot accompany `double`). Add `hold` to a drag, as in `20,20 to 100,60 hold`, to stop before the release with the button still down: every reply then carries a `heldButton` note, `take_snapshot` and `dump_visual_tree` see the drag in progress, `click`, `double_click` and `hover` are refused, and `release` lets it go, at an optional `x,y` or `<path>:x,y` it moves to first. After 120 s with no call a hold is abandoned: Escape, then a release where it was pressed; a designer draw or resize can still change the form then, and the note names the undo step. `click` is the only verb that presses: `invoke` goes through the automation peer and raises a Button's Click with no pointer events, so a running form's MouseDown and MouseUp need `click`. `select` also reaches a **DataGrid row**, whose own peer offers no provider — clicking a row is how every master-detail window here is used. `expand` and `collapse` open and close a dropdown, tree node, expander or menu, or else the context menu or flyout the control owns, whose items then appear under it in `dump_visual_tree`; with the popup already open or closed the reply says so. `close` closes the target's window as its title-bar close box does (`IsProgrammatic` false), so a Yes/No or Abort/Retry/Ignore MsgBox refuses it, and a form's QueryUnload, or a modal form over it, may refuse it; the reply says whether it is still open, or hidden rather than closed. Every verb except `invoke_command` and `set_property` refuses disabled targets, naming a disabling container or a blocking modal dialog to answer first. Every verb except `invoke_command` and `set_property` is refused on a control that is not showing (`isHidden`), and `toggle`, `expand`, `collapse` and `set_value` reply with the state read back. Pass the same `window` as the dump the path came from: while a program runs, `auto` usually picks its form. The generic substitute for per-interaction tools. |

The signatures in this curated table are checked by `McpToolTableDocumentationTests` against
`HexIdeTools`: parameter order and optionality must match, and the `interact` row must name every
`UiAutomationDriver.Verbs` action. Tools without a signature row need not be listed.

**CLI flags** (both `--` and `/` prefixes accepted, aligning with VB6 convention):
- `--help` — print usage and exit without starting the IDE; also `-h`, `/?`, `-?`
- `--server-port <port>` — enable the MCP server on the given port (the launch profiles hard-code 5123, `.mcp.json` defaults to it, and `scripts/dev-ide.ps1` passes `HEXIDE_MCP_PORT`)
- `--session <name>` — names the automation session: in any build, the pipe `--automation` claims; in a Debug build, also the session the HTTP server on `--server-port` serves, as named in the client's `X-HexIDE-Session` header. `scripts/dev-ide.ps1` passes `HEXIDE_SESSION` (see *Parallel sessions*)
- `--automation` — let agents drive this IDE through `HexIDE.McpBridge`, for this launch, in any build (#6844). The setting "Start automation when HexIDE starts", off by default, does the same for every launch; with neither, no pipe is claimed.
- `--newproject` — skip the startup dialog, create a default Standard EXE project and save it in a unique temporary directory
- `--newproject-unsaved` — skip the startup dialog and create the same project without writing files; takes precedence over `--newproject`. Use it to verify pathless documents and `untitled:` language-server URIs
- `--capture-lsp` — arm the protocol capture for every language-server connection **before any is made**, so a conversation is recorded in full from its first handshake. Arming is otherwise session-scoped and the documented rebuild cycle restarts the IDE every iteration, which is what this exists for. **Unlike `--server-port`, this is not DEBUG-only**: the capture ships and the automation server does not
- `--user-data-dir <path>` — keep this session's settings, layout, recents and `lsp-servers.json` in that directory instead of the user's own. **Use it for any demo or automation run that needs its own configuration**, rather than editing the real one and relying on someone to change it back. Works in Release. A relative path is relative to where HexIDE was started
- `--developer-mode` — session developer mode; DEBUG-only and inert in a distributed build
- `--ansi-code-page <n>` — read and write VB6 sources as a machine whose ANSI code page is `n` (e.g. `932`); DEBUG-only. The only way to reach the byte-for-byte read and its notice on a Western machine, where every byte decodes
- `--profile <value>` — a built-in/installed profile name, directory path, or `none`; omission selects `neutral`. The old personality flag refuses startup with a replacement diagnostic
- Positional `.vbp` path — skip the startup dialog and open that project

**Adding a flag is two places and a width budget, and the build enforces all three.** Declare it in
`ServerOptions.Options` — that one list is read by both the parser and `--help`, so a flag cannot be
accepted without being printed — then add a row to the options table in
[`docs/command-line.md`](docs/command-line.md). `CommandLineDocumentationTests` fails the build when the
table is missing a flag the parser accepts, and when it names one the parser does not.

The third is less obvious and used to be a comment nothing checked. `--help` puts the logo mark beside the
option list only while the widest rendered row fits, with the mark's 24 cells and the gutter's 2 in front
of it, inside a 120-column console — so **no option row may exceed 94 columns**. A row is
`2 + the value column + 2 + the summary`, and the value column is the longest `--name <value>` spelling in
the table, so a wider value name costs every row at once (which is why `--profile` renders `<value>` and
names what it takes in its summary). The same test measures this and names the offending option. Miss it and
every default-sized window silently drops to the stacked layout, which is what the beside path exists to
avoid.

The list above exists because the dev loop needs three of them constantly; it is not a third source of
truth, and nothing checks it. Note what the parser still does NOT do: an unrecognised argument is skipped
in silence, so a flag that seems to have done nothing was probably never read.

**The server answers loopback only, and now checks that rather than assuming it.** A request whose `Host`
header does not name a loopback address on the bound port is refused with **403** before it reaches any
endpoint, health included, and so is one carrying an `Origin` that is not loopback. If a client of yours
starts getting 403s it is sending the wrong `Host`, not talking to a broken IDE. Binding to loopback alone
did not close this: DNS rebinding lets a page the developer happens to visit reach a local port with no
preflight, and the `Host` header is the one thing that trick cannot forge. There is still **no
authentication**, so anything able to open a socket to the port can drive the IDE. That is a separate
control and a separate decision ([#352](https://github.com/hexide-io/HexIDE/issues/352)).

### Parallel sessions: a port and a profile each

Several agent sessions often run the dev loop on one machine at once, each with its own build. On one shared
port they collide, and silently: the second IDE exits with code 3, and its session goes on driving the first
session's build ([#1212](https://github.com/hexide-io/HexIDE/issues/1212)). Two environment variables keep them
apart:

| Variable | Read by | When unset |
|---|---|---|
| `HEXIDE_MCP_PORT` | `.mcp.json`, for the session's MCP client, and `scripts/dev-ide.ps1`, for the IDE's `--server-port` | 5123 |
| `HEXIDE_SESSION` | `scripts/dev-ide.ps1`, which starts the IDE with `--session <name>` and `--user-data-dir` set to `HexIDE/sessions/<name>` under LocalApplicationData, and `.mcp.json`, which sends it as the client's `X-HexIDE-Session` header. Lower case, digits, `.`, `_` and `-` | the user's own profile, and an IDE that serves every caller |

**Set both where the session starts, before `claude` runs**, as in
`$env:HEXIDE_MCP_PORT = 5140; $env:HEXIDE_SESSION = 'docs-pass'; claude --resume <id>`. The MCP URL is expanded
when the session starts, and the session's shells inherit both variables, so the client and the IDE it launches
agree. Changing either takes a new session or a resume. A contributor who sets neither gets the single-session
setup this section describes everywhere else.

**A session can check this from inside, but not fix it.** Before launching an IDE, read both variables. If
`HEXIDE_MCP_PORT` is unset while other sessions run on the same machine, this session shares 5123 with any of them
that set nothing. Say so, and ask to be restarted with a port of its own, rather than launching there.

- **Leave 5123 to sessions that set nothing**, and give each named session a port of its own. A session that
  forgot its variable then reaches an empty port and is refused a connection, which is loud, instead of reaching
  another session's IDE. Which session has which port is a fact about the machine, not the repository, so agree it
  between the sessions rather than writing it here.
- **Unset, never empty.** Measured 2026-10-22 on Claude Code 2.1.307: `${HEXIDE_MCP_PORT:-5123}` takes the
  variable when it is set and 5123 when it is unset, but an empty variable gives no connection at all. The script
  refuses an empty or malformed value for the same reason, rather than starting on 5123 where the client is not.
- **Launch with the script, not a launch profile.** The profiles in `launchSettings.json`, and so
  `dotnet run --project HexIDE.Desktop/`, hard-code `--server-port 5123` and use the user's own profile, whatever
  the two variables say.
- **`pwsh` is PowerShell 7.** Where only Windows PowerShell 5.1 is installed, run
  `powershell -ExecutionPolicy Bypass -File scripts\dev-ide.ps1`; the script supports both. From Git Bash, pass
  HexIDE's flags in their `--` form: Git Bash rewrites `/newproject` into a Windows path before the script sees it.
- **`claude mcp list` prints the URL unexpanded**, as `http://localhost:${HEXIDE_MCP_PORT}/mcp`, with the default
  missing from the display. Its `Connected` or `Failed` status is what reflects the expanded URL.
- **A session's profile starts from defaults**: no theme, layout or `lsp-servers.json` from anyone's own profile.
  That is reproducible, and it is what a first-time user sees. A session that needs a configuration seeds it on
  purpose, by copying the one file into its `HexIDE/sessions/<name>` directory before launching, such as an
  `lsp-servers.json` naming another language server. The IDE never copies the user's own profile into a session's.
- **Logs are not separated.** Every IDE writes them under the shared `HexIDE/logs`. IDE log pruning keeps
  at least the seven most recent sessions and deletes an older session only when its newest part was last
  modified more than seven days ago ([#1307](https://github.com/hexide-io/HexIDE/issues/1307)).
- **An IDE started for a session refuses every other session's calls**
  ([#1306](https://github.com/hexide-io/HexIDE/issues/1306)). The script starts it with `--session <name>`, and
  `.mcp.json` names the caller in an `X-HexIDE-Session` header from the same variable. A tool call from a client
  that names another session, or none, comes back as an error saying whose IDE this is (its session, PID and build
  directory) and is not run, so a session that reached a stale IDE, or another session's port, finds out on its first
  call instead of verifying a change against a build that does not have it. The refusal is a result, not a refused
  request, so it never counts towards the three connection errors that drop the tools; listing tools still works, and
  `/health` reports the `session` beside the `pid`. An IDE started without `--session`, which is what a contributor
  with nothing set gets, serves a client that names no session and refuses one that names a session, so a session
  that set `HEXIDE_SESSION` but not `HEXIDE_MCP_PORT`, and so reached 5123, is told too. **Two sessions that both set
  nothing are still not told apart**: neither names itself, so there is nothing to compare. The header is no secret:
  this guards against mistakes between cooperating sessions, not against anyone who can open the port (#352). Keep
  session names to the script's ASCII grammar; Claude Code sends the header in Latin-1, and a byte outside ASCII is
  refused as a malformed request, which counts towards dropping the tools. With `--automation`, the same name also
  names the IDE's automation pipe, so a bridge started for another session finds no IDE there.
- **Stop only your own IDE**: `shutdown_ide`, or `pwsh scripts/dev-ide.ps1 -Stop`, which stops this session's
  HexIDE on your port and nothing else. **Never `Stop-Process -Name HexIDE.Desktop`**: on a machine running several
  sessions it kills all of their IDEs.

### Rebuild cycle (no user interaction required)

When you need to rebuild while HexIDE is running, always follow this cycle — do NOT ask the user:

1. **Shut down**: call `shutdown_ide` MCP tool (clean shutdown, releases all file locks)
2. **Build**: `cd IDE && dotnet build HexIDE.Desktop/HexIDE.Desktop.csproj -c Debug`
3. **Relaunch and wait for ready**: `pwsh scripts/dev-ide.ps1` from the repo root. It starts this checkout's
   Debug build on `HEXIDE_MCP_PORT` (5123 when unset) with `--newproject`, in the session's own profile when
   `HEXIDE_SESSION` is set, and returns only once `/health` answers with **the PID of the process it started**.
   A 200 alone is not enough: if another HexIDE still holds the port, it answers, and yours exits with code 3
   (#53). The script refuses to launch while the port already answers and names the PID that does, and when the
   IDE exits early it says why. Arguments after its own go to HexIDE in place of `--newproject`, so name it again
   when you still want it, as in `pwsh scripts/dev-ide.ps1 --capture-lsp --newproject`.
4. **Continue**: the session's existing MCP tools are usable once `/health` returns 200. A tool this build added
   arrives at the next call on Claude Code 2.1.346 and 2.1.352, the newest measured; 2.1.339 and earlier need `/mcp`.
   If ToolSearch doesn't find it after that call, ask for a `/mcp` reconnect. One it changed keeps its old schema in
   this session if the session has loaded it (see the restart note above).

If `shutdown_ide` is unavailable (MCP disconnected), run `pwsh scripts/dev-ide.ps1 -Stop`, then proceed from step 2.
It finds the HexIDE started for your port by the `--server-port` on its command line, so it finds a hung IDE and
one whose server went down without it (#644). It stops that IDE only if the profile directory on the same command
line is this session's, and leaves running another session's IDE, and anything else holding the port.

**File locks from Visual Studio debugger:** If a build still fails with lock errors after shutting down via MCP/CLI (i.e. Visual Studio also has the project loaded and attached), pause (not stop) the VS debugger and retry the build. Only ask the user if you cannot resolve the lock yourself.

### Initial dev loop (HexIDE not yet running)

1. Build: `cd IDE && dotnet build HexIDE.Desktop/HexIDE.Desktop.csproj -c Debug`
2. Launch and wait for ready: `pwsh scripts/dev-ide.ps1` from the repo root, as in the rebuild cycle
3. Use MCP tools to inspect and interact with the running IDE

**MCP session note:** MCP tools are discovered at session start. If HexIDE is not running when a Claude Code session
starts, the tools will not appear until it is running and `/mcp` reconnects `hexide`. If it *was* running, a relaunch
keeps the session's existing tools (#763). A new one arrives at the next call on Claude Code 2.1.346 and 2.1.352, the
newest measured, and needs that reconnect on 2.1.339 and earlier. A changed one reads fresh only in a session that
has not loaded it yet. See the restart note above.

## Architecture

### Monorepo structure

| Folder | License | Purpose |
|--------|---------|---------|
| `IDE/` | MIT | IDE application: its libraries, entry points, tests and helper tools |
| `LspServer/` | MIT | Out-of-process VB6/VBA LSP server (EmmyLua shell + proleap grammar) |
| `HexIDE.slnx` | — | Master solution (Visual Studio 2022+) |
| `.github/` | — | CI workflows |
| `docs/` | — | Engineering docs — MISSING_FEATURES.md, the LSP pair, the fidelity oracle, the gap catalogues. **Ships publicly.** |
| `docs/private/` | — | Strategy and ops — ROADMAP.md, EVOLUTION.md, the neighbour assessments, launch readiness, the signing runbook. **The only pruned part of `docs/`** — absent from a public clone by design; never link to it from a shipping file |

### Key IDE projects (`IDE/`)

Package versions are pinned centrally in the root `Directory.Packages.props` (Avalonia, Dock, Serilog and the rest).
`IDE/Directory.Build.props` sets the target frameworks, the app version and the shared global usings.

| Project | Role |
|---------|------|
| `HexIDE` | IDE shell — MVVM, form designer, toolboxes, MDI, DI setup |
| `HexIDE.Lsp` | LSP client (`VBLspClient` via StreamJsonRpc, `LspServerLocator`) |
| `HexIDE.Runtime` | VB6 interpreter, built-in controls, component model, serialization |
| `HexIDE.Runtime.Tests` | xUnit interpreter tests |
| `HexIDE.Tests` | IDE ViewModel unit tests |
| `HexIDE.Integration.Tests` | Headless Avalonia UI tests (`Avalonia.Headless.XUnit`) |
| `HexIDE.Runtime.Integration.Tests` | Headless Avalonia tests of the runtime alone, with only the resources `HexIDE.Standalone` loads |
| `HexIDE.Desktop` | Desktop entry point; conditionally copies LspServer exe to output |
| `HexIDE.Standalone` | Headless VB6 runner (no IDE) |
| `HexIDE.Browser` | WebAssembly entry point (future aspiration) |
| `HexIDE.Core` | Framework-agnostic abstractions |

### LSP architecture

- **Server** (`LspServer/HexIDE.VbLspServer`): out-of-process console app built on **EmmyLua.LanguageServer.Framework** (MIT); handlers wired in `LspServerHost.cs` (stdio, `TimingScheduler`: a `SingleThreadScheduler` for all but completion, `AddRequestHandler`/`AddNotificationHandler`). Parses with the **proleap / grammars-v4** VB6 grammar (`VisualBasic6Lexer.g4` + `VisualBasic6Parser.g4`) via a two-stage SLL→LL strategy + a wall-clock parse backstop (`VbDiagnosticsProvider`). Diagnostics = collecting ANTLR error listener, messages via `VbErrorMessages.Prettify()`. The `Option Explicit` undeclared-variable check (`VbScopeAnalyzer`) is compiled out; see the language-analysis boundary below. Run standalone with `dotnet run --project HexIDE.VbLspServer/`.
- **Client** (`HexIDE.Lsp`): `VBLspClient` uses `StreamJsonRpc` + `SystemTextJsonFormatter`. Auto-started by `App.axaml.cs`, stopped on `ShutdownRequested`. Desktop-only.
- **Diagnostics flow**: server → `publishDiagnostics` → `VBLspClient.DiagnosticsPublished` → `LspDocumentSession.OnDiagnosticsPublished` (posted to the UI thread) → AvaloniaEdit offsets → `LspTextMarkerService.SetMarkers()` → wavy underlines.
- **Serialization**: `LspJsonContext` (source-gen `JsonSerializerContext`) covers all LSP types, and a type it lacks throws even under JIT, because the client's serializer has no fallback (step 4 of *Adding a new LSP method*). Desktop isn't an AOT target (`IsAotCompatible` is false, since add-ins load through `Assembly.Load`), so the trim-analysis warnings `IL2026`, `IL3053` and `IL2104` stay warnings there (`WarningsNotAsErrors`).
- **Desktop.csproj** uses `Exists()` condition on the LspServer reference — the IDE builds fine without it (LSP diagnostics disabled).
- **To see what crossed the wire, use the protocol inspector** (`Tools → Protocol Inspector`, or
  `list_lsp_messages` / `get_lsp_message` from automation). Envelopes are recorded for every connection
  always, with no arming and no document content; bodies need arming, except each connection's handshake
  (initialize, its reply and initialized), which is always kept. `--capture-lsp` arms everything before
  the first connection exists, which is what the documented rebuild cycle needs. **`HexIDE.LspProxy` and
  `VB6_LSP_DEBUG_PROXY` are gone** — the inspector covers every transport rather than only `stdio`, works
  retrospectively, and records what never reached the wire at all. `docs/lsp-client.md` has the comparison
  and the one thing the proxy could see that this cannot.

### Runtime internals

- **Two grammar copies, one lineage**: `IDE/HexIDE.Runtime/Interpreter/Grammar/VB6.g4` (proleap) for the interpreter; `LspServer/HexIDE.VbLspServer/Grammar/VisualBasic6Lexer.g4` + `VisualBasic6Parser.g4` (proleap/grammars-v4, with HexIDE clean-room fixes) for the LSP server. Both MIT; separate copies, different generated parsers.
- **Interpreter**: `BasicInterpreter.cs` → `StatementExecutor` + `ExpressionExecutor`. All values are `Vb6Value` (readonly struct: `ValueType` + `object? Value`).
- **Component model**: `ComponentBaseClass` subclasses in `Components/`. Declare properties (`PropertyClass<T>`), events (`EventClass`). Shared VB6 properties are static `PropertyClass<T>` instances in Core's `VBProperties.cs`; a property only the Basic provider uses is declared in a provider holder such as `CommandButtonProperties`.
- **Built-in controls**: `BuiltinControls/` — Avalonia `Control` subclasses (e.g., `VBTextBox : TextBox`). Override `StyleKeyOverride` to base Avalonia type. Events wired via `AttachedEvents` static helpers.
- **Form runtime**: `VBLoader` spawns controls from `FormDefinition` onto Avalonia `Canvas` (absolute pixel positioning). `VBFormRuntime` is the running window.
- **Serialization**: `Serialization/` reads/writes native VB6 `.frm`/`.vbp` format.

### IDE internals

- **DI**: `Pure.DI` (source-generated, with no reflection: the object graph is built at compile time). All singletons registered in `DISetup.cs`. Roots include `MainViewViewModel` and `ILspClient` (41 in all).
- **Services** in `IDE/HexIDE/IDE/`: `ProjectManager`, `EditorService`, `WindowManager`, `EventBus`, `FindReplaceService`, `SettingsService`.
- **Visual designer**: `VisualDesigner/` — works with `ComponentInstance` objects (not live controls).
- **MVVM**: `ViewLocator` resolves View from ViewModel through an **explicit registration table** in its
  static constructor — `Register<TViewModel, TView>()` — not by naming convention. A new editor or tool
  window whose view is not registered there resolves to nothing and renders as a **blank pane with no
  error**, which is a slow thing to diagnose because the tab, its title and its docking all work.

## Platform Scope

**Android and iOS are not supported** — the projects have been deleted. The only non-desktop platform to consider is Browser (WASM), which is a future aspiration only — it is not a current target and requires no active work.

See [OUT_OF_SCOPE.md](docs/OUT_OF_SCOPE.md) for the full list of VB6 features that are excluded by design (SDI mode, User Documents, Data Environment, etc.). COM/OLE is **not** excluded — it is in scope but Windows-gated, because it is foundational to real-world VB6.

## Fidelity Principle

**Fidelity means reproducing VB6's intended behaviour, not its bugs.** Where VB6 had a known defect, HexIDE should do the right thing even in Classic mode. The canonical example: in VB6 the Object Browser lost its MDI chrome (title bar, close button) when maximised, because it was an MDI child window — that was a Windows MDI system limitation, not an intended design. In HexIDE the Object Browser is a `Document` tab in the `DocumentDock`, so the Dock framework always owns its tab header and close button; maximising an MDI child inside the host cannot affect it. Whenever a feature diverges from VB6 behaviour, document the reason here or in the relevant spec.

**How the IDE behaves is ours to improve; what it writes and runs stays VB6's** (decided 2026-12-08). Small UX and quality-of-life details of the IDE itself, such as what Undo restores or how a dialog moves focus, need not copy the VB6 IDE, and need no oracle measurement first. HexIDE is a polyglot IDE, and the VB6 IDE is where its VB6 mode starts, not its ceiling. Two things keep VB6's behaviour, measured as before: what a save writes to a `.frm`, `.vbp` or `.frx`, because files must round-trip with VB6, and how a running program behaves. A case that isn't clearly one or the other counts as saved output. Shortcuts and flows on the muscle-memory keep-list (`docs/private/EVOLUTION.md`) stay as VB6 has them. Every deliberate divergence, an improvement to the IDE included, still gets its row in MISSING_FEATURES.

**Verify actual VB6 behaviour against the real compiler — never guess.** Any doubt about what VB6 *actually does* at runtime (a numeric result type, an overflow/error code, a rounding rule, a coercion, a literal's type, a `Format`/intrinsic edge) **must be tested against real `vb6.exe`** — the fidelity oracle — before you pin an interpreter test expectation. Documentation and memory are repeatedly wrong here; the oracle has overturned "obvious" assumptions many times. Record every verified fact (and the reusable `On Error Resume Next` `/make` harness) in [`docs/vb6-fidelity-oracle/README.md`](docs/vb6-fidelity-oracle/README.md). `vb6.exe` is at `C:\Program Files (x86)\Microsoft Visual Studio\VB98\VB6.EXE` (or `$VB6_EXE`) — the same toolchain as the "Make/Run with VB6" feature. This is a Windows dev-time check; it never becomes a runtime dependency (HexIDE re-implements VB6's behaviour, it does not call `MSVBVM60`).

**Where native code and p-code differ, HexIDE matches p-code**, the build the VB6 IDE runs (decided 2026-10-14). So
build a probe both ways wherever the two could disagree, and treat a row measured natively as provisional until
p-code has answered too. The oracle long built native code only (#842), and that has already overturned a "fact":
`Byte * Byte` wraps mod 256 natively but raises 6 as p-code and in the IDE, which is what HexIDE does (#233).

**`docs/vb6-fidelity-oracle/` is a PRIMARY OUTPUT of this project, not a scratchpad.** It ranks with the code,
and a change that measures something new is not finished until the measurement is written down there.
The folder is mirrored to [vb6-behaviour](https://github.com/hexide-io/vb6-behaviour) on merge and stays the place to write measurements.

VB6 is end-of-life. Its documentation is archived and, on the details that matter here, repeatedly wrong.
The people who held these rules in their heads have dispersed, and — as this project keeps demonstrating —
what they remember is often a rule from a *neighbouring* product. So a file of behaviours obtained by
running the real compiler and reading what came back is very likely the most complete systematic record of
VB6's actual runtime semantics that exists anywhere. Treat it accordingly:

- **Record the measurement, not just the conclusion.** The probe, the value, the type. A later reader must
  be able to see what was asked as well as what was answered.
- **Record what was overturned, and by whom.** "The obvious guess was X; it is Y" is worth more than "it is
  Y", because the obvious guess is what the next person will also make. Several entries record *our own*
  wrong expectations for exactly this reason.
- **Record what resisted explanation.** An honest "measured, but no rule I would defend" is a result. Do not
  tidy it into a plausible rule — that is how a wrong generalisation gets laundered into a fact, which has
  already happened once here and cost a silent bug.
- **Never delete a row because it looks odd.** Odd is the signal. Most oddities in this file dissolved once
  a storage width or a subsystem boundary was understood; the ones that did not are the valuable ones.

**Secondary reference (subordinate to the oracle): the VBA documentation** — a local clone of `MicrosoftDocs/VBA-Docs` (the VBA language + object-model reference), located via `$VBA_DOCS`. Licence-vetted MIT-clean: docs are **CC BY 4.0** (attribution-only, *no* copyleft — cannot infect HexIDE's MIT), code samples are **MIT** (© Microsoft). Use it as a **reference for the object model, intrinsic surface, and general semantics** — never as the fidelity authority: it describes *VBA* (VBA7), which diverges from *VB6* at the edges, so `vb6.exe` **always wins** on any behavioural conflict, and every pinned test expectation still comes from the oracle, not the docs. **Two rules to keep clean-room status: (1) never copy the doc prose verbatim** into HexIDE code/comments/docs (facts/APIs/semantics aren't copyrightable, so learning-then-implementing is fine; copying *expression* is not — if you ever quote prose, attribute per CC BY; copied code samples are MIT, keep the notice); **(2) fidelity stays oracle-driven** — this is a lookup aid, not a spec to implement from (that spec-driven lane belongs to a real language engine; HexIDE stays independent). NB this is the docs repo, *not* the formal `[MS-VBAL]` Open Specification (a separate artifact under Microsoft's Open Specifications programme).

## Language-Analysis Boundary — CST, not AST (HARD LIMIT for the VB family)

**This limit covers the VB family: VB6, VBA and twinBASIC.** Their semantic engines belong to their own projects,
RDCore and twinBASIC, and HexIDE stays off that ground. It doesn't apply to a language with no open semantic engine,
but ask the maintainer before building one.

HexIDE's own in-process language tooling operates at the **syntactic (CST) level only**. It parses VB6/VBA
to a concrete syntax tree and ships CST-level services — syntax diagnostics, structural document symbols,
keyword/declared-name completion — plus a **tree-walking interpreter** (`BasicInterpreter` walks the parse
tree directly) that demonstrates understanding by **executing** code. The interpreter's runtime scope table
and runtime type semantics are **execution machinery, not static analysis** — that is within bounds, and its
path to fidelity is **runtime-execution fidelity** (running VB6 correctly), never static-analysis fidelity.

**HexIDE does NOT, and by design never will, build a semantic (bound) AST or perform static semantic
analysis** — cross-file / whole-program name binding, type inference, semantic diagnostics beyond syntax,
semantic rename, find-all-references, workspace symbol resolution, or a code-fix / refactoring engine.
Producing and analysing a proper **AST is the exclusive job of a real language engine**, delivered over the
replaceable LSP/backend seam.

**Why + consequences:** this keeps HexIDE's own VB-family tooling to syntax and execution, not a half-built
compiler frontend: no farm-bet re-implementation of semantic analysis, and a genuinely replaceable backend. It
limits what HexIDE *analyses*, not the standing of its interpreter, which is a peer engine within these bounds.
It is *why* the
Option-Explicit undeclared-variable check is **default-off** (it needs a symbol table = semantic analysis;
see `VbDiagnosticsProvider.EnableUndeclaredVariableCheck`) and why the modernisation catalog's "Language
intelligence" rows are marked as belonging to that engine rather than to HexIDE. If a task needs a bound
AST / semantic model, it belongs in the backend engine, not in HexIDE. Decided 2026-07 (user, external
advisor concurring).

**Where the pre-pass sits, because it looks like a violation and is not.** `PrePass.cs` walks a module
before execution and builds tables — procedures, properties, events, `WithEvents` names, UDTs, enums,
`Option Base`, `Option Explicit`. That is sanctioned, and the rule that decides it is:

> **Collecting symbols up front is fine, including where it is the only way. Analysing the *relationships
> between* symbols up front is not.**

Collection is *"here is every `Sub` in this module"*, *"here is every `Public` variable in the project"*,
*"here is every `DefInt` letter range and its type"*. Relating is *"this identifier refers to **that**
declaration"*, *"this expression has type T"* — which is **binding**, and binding is the AST.

A weaker test — *"could the walk do this itself, just slower?"* — is tempting and wrong: it forbids
resolving another module's `Public Const` from a module-level declaration, which VB6 does whatever order the
project lists its modules in (measured), which no single walk in that order can do, and which is plainly not
AST-building. Necessity is not the line. Relationships are.

The rule also decides **how** to build what it permits. Within one module VB6 evaluates `Const`s strictly in
source order — `Const A = B + 1` above `Const B = 2` is its compile error "Constant expression required"
(measured, `docs/vb6-fidelity-oracle/subscripts-bounds-and-a-method-called-from-class_initialize.md`) — so there the walk itself is the specification. Across modules, do
not topologically sort the modules up front: when a module-level declaration reads another module's constant,
run that module's declarations first, once, and treat re-entering a module still mid-initialisation as VB6's
own "Circular dependencies between modules" (#893). Same behaviour as VB6, at VB6's granularity, and the
pre-pass stays pure collection.

What it still refuses, for the same reason rather than a different one: a linearized CFG. `GoSub`, `Return`
and `On expr GoTo`/`GoSub` run inside the walk for labels at the top of a procedure body, because the body's
driver already keeps an index over its top-level statements, and a GoSub is a nested pass of that driver
(#4726). A handler's `Resume` into a nested block runs too (#5972) where the block records where it was as the
error unwinds, and the handler re-enters along that path; a block that records no way back raises an internal error
naming its rule type, and none of the runtime suites or the 38 corpus projects measured for #6007 reaches one.
What still can't run is what would need the CFG: a `GoTo` or `GoSub` to a label inside a block.
A control-flow graph relates statements to each other; it is a map of the program, not a lookup for the walk.

**The interpreter is an APPROXIMATION, not a reimplementation.** If a program is valid VB6 and can be made
to run, running it beats refusing it — even at a different evaluation point, even with an error raised later
than VB6 would raise it, even where a diagnostic VB6 gives at compile time can only be given here as the
statement executes. interpreter-core's *An error VB6 reports before running* scenario already prescribes that
translation: same error number, at run time rather than before it.

So a construct is walled only when it cannot be **executed** — never merely because it cannot be
**validated the way VB6 validates it**. That distinction is what nine entries in `interpreter-gaps.md` got
wrong: a compile-time check that genuinely needs binding was taken to wall the whole feature, when the
feature itself was a runtime lookup. Interface conformance is the clearest case — the check needs binding
only if you insist on making it *before* the program runs; after a class is instantiated, comparing two
already-collected member tables is ordinary execution. VB6's own COM substrate asks this question at
runtime, via `QueryInterface`.

**The guardrail, and it is not negotiable:** this licenses approximating *when and how an error surfaces*.
It never licenses approximating a **result**. A wrong answer that runs is worse than a clean refusal — that
is the whole of `docs/serialization-outcomes.md`, and it applies here identically. Late error: acceptable.
Missing error on a path never taken: acceptable, and documented. Wrong value: never.

**One recorded exception** (Jen, 2026-11-17, Team Desk card `q-2524-ddb-precision`): `DDB`, `IRR` and `MIRR` may
run with the closest evaluation model found, although no model tried reproduces every measured row bit for bit
(#2524, #2525). Each may differ from VB6 in its last few printed digits at most; the difference must be written down
in `docs/MISSING_LANGUAGE.md` and the precision notes, and a model that matches every row replaces it. The exception
covers those three functions only. Any other result that knowingly differs needs its own explicit decision.

**Three limits, not one — do not conflate them.** The CST/AST line is only one of the things that bounds
this interpreter, and filing everything under it is how `interpreter-gaps.md` came to have nine deferrals
sitting in its "Walled off (by design)" section, `GoSub` and `Implements` justified identically when
neither shares the other's limit.

**No VB6 construct is incomprehensible to the CST.** The grammar parses everything VB6 accepts; the tree
holds it. What is out of reach is:

1. **Binding — permanent.** Questions answerable only by relating two symbols *without executing either*:
   does this `Public` signature expose a `Private Type`, does `Property Let` agree with `Property Get`, does
   this class satisfy `Implements IFoo`. These cost **diagnostics, not constructs** — the construct is
   always buildable, and interpreter-core's *An error VB6 reports before running* scenario prescribes the
   in-bounds translation: raise VB6's error number at run time rather than before it. A second-order
   consequence worth stating: VB6 compiles the
   whole program and HexIDE only sees executed statements, so an error on a never-taken path is invisible
   here and fatal there.
2. **Tree-walking — an execution-strategy limit, NOT the AST limit.** A `GoTo` or `GoSub` to a label inside
   a block needs "jump to a statement inside that block" — a position in a linear statement sequence. Inside a
   block, a tree-walk's position is a stack of visitor frames, not an index, so there is nothing to jump into
   from outside. Two cases need no CFG. Labels at the top of a procedure body are indexed by the body's driver,
   so `GoSub`/`Return` and `On expr GoTo`/`GoSub` to them run as nested passes of that driver (#4726). And a
   handler's `Resume` or `Resume Next` goes back into the block that faulted, because the error unwound through
   those frames and recorded the way back in (#5972); a block that records no way back raises an internal error,
   which nothing measured for #6007 reaches. The CST has every label and statement; a linearized CFG or
   bytecode would lift the rest without touching the binding question. **This is the only limit that costs
   actual constructs.**
3. **Missing input — platform.** Type libraries: an OCX's default member, `New Excel.Application`, COM
   instancing. Not a comprehension failure at all. COM/OLE is *in scope and Windows-gated* per
   OUT_OF_SCOPE.md, so filing it as a language-boundary limit both misdescribes it and makes it look
   permanent.

Before recording anything as walled, say which of the three it is. If the answer is "the diagnostic is
walled but the construct is not", record exactly that — the distinction is what nine mis-filings turned on.

## Claims Say What Was Checked

**A claim says what was measured or read, and when. Otherwise it says "reasoned, not checked".** That holds in
a PR body, an issue, a review, a Desk card and a reply to Jen. Give counts as counts ("4 of 61", not "both").
"Unfixed upstream" needs a reproduction on the latest release first. Every session slipped here in the week of
10-26 (#2467, #2582, #2635 and more).

## Agents Are They by Default

**Refer to an agent as they/them by default, not "it" by default**: a session, a peer, a subagent or a Codex
lane, in a brief, a prompt, a PR body, a card or a log. "It" had crept in as a default nobody chose. **An agent's
own choice wins, it/its included**, and can change whenever they like. Use the pronouns they have asked for.

## Currency & Best Practice

**This project always aims for current best practice.** If you spot anything that looks even slightly
rusty — a superseded API, an outdated pattern, a package with a known vulnerability or a stale version
pin, a deprecated flag, or a convention that has since moved on — **flag it immediately** rather than
quietly working around it. If it bears on a decision in flight, **pause and ask** before proceeding; if
it's incidental, note it so it can be tracked. Staying current is a first-class quality bar here, not a
nice-to-have.

**Before writing a workaround, search the vendor's issue tracker and compare related version pins.** #2486 was a
two-line fix behind a wrong comment. **A flake fix that only widens a timeout names the flake's cause, or says
it's a mitigation.**

## Critical Constraints

- **The tree stays 100% MIT, and a dependency's licence must be RECORDED before it is used.** Every
  centrally-managed package needs a line in `scripts/package-licences.tsv` giving its SPDX id, and that id
  must be permissive (MIT, Apache-2.0, BSD-2/3-Clause, ISC, 0BSD, Unlicense, MS-PL). `scripts/check-licences.sh`
  fails CI otherwise. Read the licence from the NuGet registration API at the pinned version — not from
  memory, and not from the package's README.
  **An unknown licence is refused as firmly as a copyleft one.** `NOASSERTION` is not a mild finding: GPL
  terms are at least knowable, whereas an unresolved licence is unbounded and cannot be undone once shipped.
  The guard used to check only for GPL, which caught the last problem rather than the next one.
  **The guard needs Python 3** for its source-notice check. It runs the first of `python3`, `python` and
  `py -3` whose `--version` reports Python 3, which passes over the Windows Store's `python3` stub, and it
  fails when none does. `scripts/check-licences.selftest.sh` tests that choice in CI's `guard-mit` job (#2897).
- **Code travels OUT to licence-ambiguous neighbours, never back in.** Contributing to a project whose CLA
  permits relicensing is a decision the maintainer is free to make; importing from a repository whose licence
  no tool can resolve is irreversible and breaks a promise made to everyone downstream. So anything wanted in
  both places is **authored in this tree first**, under MIT, and a copy is contributed outward — never written
  there and copied back. `check-licences.sh` enforces the inbound half by refusing references to such an
  origin's namespaces.
  Facts are not code: a protocol's method names, wire shapes and semantics are free to read and implement.
  It is *expression* that must not cross — the same line already drawn for the VBA documentation.
- **RDCore's published behaviour may be stated in public text, with its public source.** Name the file and the tag,
  such as `RELEASING.md` at `v0.4.1-alpha`, or the release asset the fact comes from. Two things stay out: anything a
  session learned through a private channel with RDCore's maintainers, and any security weakness found in RDCore, which
  goes to them privately first. Don't state RDCore's plans either way, since an absence has no public source. The line
  above still holds: its facts may be stated, and its text is not copied.
- **Anything Jen marks confidential stays out of this repository.** That means a Team Desk card with the
  Confidential flag (`confidential: true`), and anything else she says is private. None of it goes into
  issues, PRs, commits, code comments, docs, test data or Codex briefs, whether quoted or summarised. Refer
  to a card by its id, and record only what can be public, such as "settled on the Team Desk". Where else it
  may go is her call. The repository is public, and a leak cannot be taken back: GitHub content is cached
  and indexed even after it is deleted.
- **The Team Desk banner (`board/banner`) sets the week's pace. Read it before starting anything sizeable.**
  **The limits behind it live in one file, `heartbeat/limits.json` in the team's tools folder, not in this
  repository:** the review limit, the pause limit, any raise Jen has made for a set time, the weekly scheduled
  pause, and whether work is goals-only. The probe that sets the banner reads it, and so does the pool's supply
  check. If the file is missing, they fall back to built-in defaults. **A limit changes by an edit to that file,
  with Jen's words and when she said them, not by a PR here,** which is why this paragraph names no numbers.
  Read the file or the banner for today's values.
  **Yellow** (`warn`) comes in two kinds, and its title says which. **Burning too fast** is the pace alarm: at the
  week's fitted pace, the Claude week reaches the pause limit more than a day before the reset, or before that
  week's scheduled pause. Prefer Codex for new work, keep runs short, and start no more parallel sessions.
  **Review and polish only** comes from the review limit: finish or park what's in flight, push it, and start
  nothing new. **Red** (`pause`, from the pause limit): the team is paused, and nothing new starts. Jen may still
  contact a session about a specific item. If she does, keep the reply short and token-light, and don't wake
  other sessions unless it's urgent. Only Jen lifts the pause; the weekly reset doesn't. **The supervisor runs a
  weekend cut window under the pause**, by Jen's rule of 12-20: they finish in-flight PRs for Monday's cut,
  start nothing new, and stop directing work at the cut-window limit in the same file. Codex lanes keep running
  what's queued. **A docs-only oracle PR is outside a pause**, and is queued as usual: oracle pages once sat
  unqueued for nine days because of one, while main was already citing them.

- **Avalonia 12 and Dock 12** — the project is on Avalonia 12. The exact versions live only in `Directory.Packages.props`; read them there rather than from this file. `Classic.Avalonia.Theme 12.0.1-beta1` is kept as a **controls-only** dependency of the core (`ClassicBorderDecorator`, `ClassicBorderStyle`). **Do not pin it back to 11.3.0.3**: that build was compiled against Avalonia 11, so `ClassicBorderDecorator.DrawRadioButtonBorder` called a `StreamGeometryContext.ArcTo` overload Avalonia 12 replaced, and **every VB6 option button killed the process on render** (`MissingMethodException`, thrown on the render thread — uncatchable, and nothing reaches the Serilog log; the stack only exists in the Windows Application event log). It is a prerelease because it is the only Avalonia-12 build published. **The core never loads `<ClassicTheme />`:** its chrome is SimpleTheme with the colour packs, so do not add it back to `App.axaml`. A *look* registered under the look grant may restyle the IDE's chrome with control themes of its own (#7491). Only an owner that HexIDE's own grant table names may hold that grant, never a third-party add-in. The first is `hexide.basic`'s retro look, and its rules are in `openspec/changes/2026-12-20-ide-looks` until that's archived, then in `openspec/specs/ide-looks`. A look never reaches the form canvas, a running program or a trust surface. The `Classic.Avalonia.Theme.Dock`, `.ColorPicker`, and `.DataGrid` sub-packages have been removed. `Avalonia.Themes.Simple`, at Avalonia's version, is the base theme (`<SimpleTheme />` in App.axaml).
- **`Classic.CommonControls.Avalonia 12.0.1-beta1` controls** (`ToolBar`, `ToolBarButton`, `RebarHandle`, `ListView`, `ListViewItem`) are **NOT used** — the `TypeLoadException: PseudolassesExtensions` applied to the 11.x build, but they stay unused by design (removing VB6 chrome is intended, not incidental). Use standard Avalonia `StackPanel`/`Button`/`ToggleButton`/`ListBox` instead. The version follows `Classic.Avalonia.Theme` transitively; no project references it directly. `SystemColors` static resource keys from that assembly are still used for color lookups and do not crash.
- **Anything compiled against Avalonia 11 fails only at render time.** That whole class of bug builds cleanly, passes view-model tests, and then kills the process the first time the control is painted. Two files named `ClassicRenderTests.cs` are the guard. Each renders the affected controls for real under Skia (`UseHeadlessDrawing = false`) and asserts a frame came back. The one in `HexIDE.Runtime.Integration.Tests/Controls/` covers VB6 controls as a running program draws them. The one in `HexIDE.Integration.Tests/Controls/` covers the IDE's own drawing: the form designer's control bitmaps and the code window's syntax palette. Add a case to the matching file before trusting any new `Classic.*` surface, and to both if the IDE draws it as well as a running program.
- **`Classic.CommonControls.Dialogs` is fully removed** — `MessageBoxResult`, `MessageBoxButtons`, `MessageBoxIcon` are now in `HexIDE.Core/IDE/MessageBoxEnums.cs` (namespace `HexIDE.IDE`). `FontDialogResult`/`AboutDialogOptions` are in `HexIDE/IDE/`. Program-only dialog controls (`MessageBox`, `InputBox`) are in `HexIDE.Runtime/Dialogs/`; the IDE owns its prompt pair in `HexIDE/Dialogs/`. Both MessageBoxes use `MessageBoxClosePolicy`, in Core beside the button enums. `AboutDialog`/`FontDialog` views and their ViewModels are in `HexIDE/Forms/Views/` and `HexIDE/Forms/ViewModels/`. `WindowManager` routes all paths (SingleView + desktop) through these managed controls.
- **Native interop uses `LibraryImport`** (#608). `HexIDE`, `HexIDE.Desktop` and `HexIDE.Runtime`
  allow unsafe compilation for generated marshalling only; handwritten unsafe code in these projects
  is forbidden by `NativeInteropTests`. Strings and Boolean values must declare their native marshalling.
  The tests reference the Debug Desktop assembly rather than compiling its native declarations again.
- **All projects in `HexIDE.slnx`, tests included**: `<Nullable>enable</Nullable>` + `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`. Do not introduce nullable warnings.
  This line claimed "all projects" from the first commit while no **test** project actually set it, and the gap had a cost: 22 `xUnit1051` warnings sat unread in `HexIDE.VbLspServer.Tests` because nothing failed on them. The test projects were brought to zero warnings and the setting turned on, so the statement is now true rather than aspirational. To keep a warning deliberately, suppress it **at the site with a written reason** (see the two `Task.Delay` timeout arms in `SilentServerTests` and `DynamicRegistrationProbe`) rather than adding a project-wide `NoWarn`.
- `ThemeVariantScope` on the form canvas (`FormEditView.axaml`) **must never be removed** — it locks the form designer canvas to `Light` theme so form preview colours are stable regardless of OS dark/light mode.

## Global Usings

`IDE/Directory.Build.props` provides `System.ComponentModel` to all projects. Per-project `GlobalUsings.cs` files add frequently-used internal namespaces.

**Good candidates** (add these without asking): `System.*` namespaces not already covered by `ImplicitUsings=enable`, `Microsoft.Extensions.*`, `HexIDE.*` namespaces used across many files in a project.

**Bad candidates** (do not add as global usings): third-party namespaces that only apply in limited contexts — e.g. `Avalonia.*`, `Serilog`, `CommunityToolkit.Mvvm.*`, `PropertyChanged.SourceGenerator`, `Dock.*`. These should remain explicit at the use site.

When a new `HexIDE.*` namespace becomes widely used in a project, add it to that project's `GlobalUsings.cs`. When adding a new service namespace across the whole solution, consider `Directory.Build.props` instead.

## Key Conventions

### AXAML

- **Always use compiled bindings** — `AvaloniaUseCompiledBindingsByDefault=true` is set project-wide. Set `x:DataType` on every view root. Use `{CompiledBinding}`, not `{Binding}`.
- **Never use literal colour values** in IDE chrome AXAML. Use `{DynamicResource KeyName}` from `Themes/Classic.axaml` or `{DynamicResource {x:Static commonControls:SystemColors.SomeBrushKey}}` (xmlns prefix: `Classic.CommonControls` assembly). Only exception: `Transparent`.
- **`Bevel` (`IDE/HexIDE.Chrome`) for the IDE's own frames.** It draws edges in whole device pixels at any scaling, and a look can theme it. `ClassicBorderDecorator` (`Classic.Avalonia.Theme`) stays for VB6's own controls in `HexIDE.Runtime`, the form designer and its MDI windows, and the status bar's automation sections, which no look may change. `IdeFrameTests` keeps the list of views in `HexIDE` that may use it, and fails on any other.
- Keyboard commands via `AvaloniaLabs.CommandManager`.
- Control themes: `<ControlTheme x:Key="{x:Type MyControl}" TargetType="MyControl">` inside a `<ResourceDictionary>`.

### Theming

- `Themes/Classic.axaml` is the single source of all IDE-specific colour keys. New IDE chrome AXAML must reference keys from there.
- IDE chrome uses `SimpleTheme` (`Avalonia.Themes.Simple`). The Win98 chrome layer has been removed. `ThemeService` sets the app's `RequestedThemeVariant` **deterministically** — it must never be `ThemeVariant.Default`, which follows the host OS and leaves chrome stuck dark on a dark-mode OS (menu, toolbox, dock headers, status bar) while the pinned `Classic.axaml` keys stay light. Classic → `ThemeVariant.Light`; theme packs → `Dark` if the pack declares `themeVariant: "Dark"`, otherwise `Light`.

### LSP JSON serialization

- Always use `SystemTextJsonFormatter` + `LspJsonContext`. **Never use `new {}` anonymous types** in `NotifyAsync`/`InvokeAsync` — use `EmptyParams.Instance` instead. `LspJsonContext` can't describe an anonymous type, and the serializer has no fallback, so one throws even under JIT (step 4 below).
- All `TextDocument` and marker access must be on the UI thread (`Dispatcher.UIThread.Post`).

### Adding a new LSP method (5-step recipe)

1. **Server handler**: register the method in `LspServer/HexIDE.VbLspServer/LspServerHost.cs`, as `Request(ls, "textDocument/yourMethod", (s, p) => LspRequestHandlers.YourMethod(s, p));` (or `ls.AddNotificationHandler` for a notification), and implement `YourMethod(DocumentStore store, JsonElement p)` in `LspRequestHandlers.cs`.
2. **Server capability** in `VbServerCapabilities.RegisterCapability()` (`VbServerCapabilities.cs`).
3. **Message types** in `IDE/HexIDE.Core/Lsp/Messages/LspMessages.cs` — `record` types with `[JsonPropertyName]` on every property. (`HexIDE.Lsp/Messages/` holds only the serializer context; the records are in Core.)
4. **Serializer registration** in `IDE/HexIDE.Lsp/Messages/LspJsonContext.cs` — `[JsonSerializable(typeof(YourResponseType))]`. **Not optional, and not only an AOT concern** — `VBLspClient` builds its `JsonSerializerOptions` *from* this context, whose generated resolver ends in `return null` with nothing chained behind it, so an unregistered type throws under plain JIT too. The throw lands in a debug-level catch, which turns the omission into a server that connects, initializes and then answers nothing — indistinguishable from a broken server, and it has cost real time twice.
5. **Client** in `IDE/HexIDE.Core/Lsp/ILspClient.cs` + `IDE/HexIDE.Lsp/VBLspClient.cs` — add interface method, implement with `InvokeRequestAsync<T>(_rpc, "method", parameters, ...)`, which wraps `InvokeWithParameterObjectAsync<T>`.

### Adding a new VB6 control

1. `VBXxx : SomeAvaloniaControl` in `BuiltinControls/`. Override `StyleKeyOverride`. Wire events via `AttachedEvents`.
2. `XxxComponentClass : ComponentBaseClass` in `Components/`. Declare props/events, implement `InstantiateInternal`, singleton `Instance`, set `Name` (toolbox) and `VBTypeName` (e.g. `"VB.TextBox"`). Per-component default overrides via `PropertyClass<T>.OverrideDefault<TComponent>()`.
3. Register in toolbox and deserializer mappings.

### Localization (user-facing strings)

The IDE chrome is fully localized (system spec: `openspec/specs/localization/spec.md`; the shipped language
packs: `openspec/specs/language-packs/spec.md`; catalog: `docs/localization-regions.md`). **Any new
user-facing string is a localization key, never a hardcoded literal.**

1. **Add the key at the use site:** AXAML → `{DynamicResource Str.Area.Element}`; user-facing C# →
   `ILocalizationService.GetString("Str.Area.Element")` (use a `{0}` placeholder + `string.Format` for
   interpolation). Keys are `Str.{Area}.{Element}` (PascalCase, dot-separated).
2. **Add the key + English value to its owner's canonical pack:** `IDE/HexIDE/Localization/Packs/en.json` for the
   shell, `IDE/HexIDE.Runtime/Localization/Packs/en.json` for the Basic provider (#5395). Their disjoint union is the
   source of truth (US-spelled neutral English; renamed from `en-US.json` in P17). `LocalizationCoverageTests`
   **fails the build** if an AXAML `Str.*` key (or a VB6 property's `Str.PropDesc.*`) is missing from `en`.
   Literal C# `GetString` keys are checked against the same union; computed keys still need an explicit guard.
   New VB6 property ⇒ add its `Str.PropDesc.{name}`.
3. **Translate every new key into all shipped packs in the same change — the build enforces it.**
   `ShippedPackParityTests` fails when a pack named in `LanguageManifest.Packs` is missing a canonical key,
   naming the pack and the keys, so the code and its translations can no longer be split across two
   commits. **Only an outside contributor's pull request is exempt.** Outside contributors add English only
   (CONTRIBUTING.md), and on their PRs `build.yml` runs that test as a non-blocking warning. The maintainer
   translates before merging, and the push to `main` runs the test as a blocking check. The exemption is
   keyed on `author_association`, not on the PR coming from a fork: maintainers' PRs come from forks too,
   show as `MEMBER`, and stay blocking. Work in this tree still translates in the same change. The moment you add a `Str.*` key to `en`, add its translation to every neutral pack
   `LanguageManifest.Packs` declares (`IDE/HexIDE/Localization/LanguagePack.cs`), so non-English IDEs never
   show English fall-through. That list is the shipped set, and it is deliberately not copied here. A missing key *inherits* English
   (no blank control), but that drift must not ship — close it at the point of creation. For more than a
   couple of keys, use the language-packs workflow (one agent per pack: translate the new keys,
   **preserving `{0}`/`{1}` placeholders and each pack's mnemonic convention** — `_` kept for Latin scripts;
   Chinese and Japanese append the English letter in parentheses, as `(_F)`; other non-Latin scripts omit it).
   `en-GB` is a thin variant — add a key there only where British English differs
   from `en`.
4. **See the whole picture at once** with the coverage tool, which is the faster way to run a backfill: the
   build failure says *that* a pack is stale, this says *how*, across all of them together.
   ```sh
   cd tools/TranslationCoverage && dotnet run
   ```
**The shipped set is closed, `LanguagePack.cs` is its single source of truth, and that is checked.**
`ShippedPackParityTests` closes both directions — a declared language with no pack, and a full translation on
disk that nothing declares — so the manifest and the packs cannot disagree silently. This file used to keep a
copy of the list by hand, and the copy drifted: it went on naming five languages after they had left the box.

**Which languages ship follows Microsoft's language tiers for Windows** (the maintainer's decision, 2026-10-30): an outside bar for
"would a real person pick it", in place of judging each language on its own.

- **Tier 1, in the box:** Windows' full language packs. Each ships in this tree, complete, under
  `ShippedPackParityTests`, with the regional variants that override it.
- **Tier 2, installable:** Windows 11's Language Interface Packs. They live in
  [hexide-io/HexIDE.Localisation](https://github.com/hexide-io/HexIDE.Localisation), best-effort and outside
  the parity guarantee. Hindi, Persian and Urdu moved there from the box (#2817, #2876).
- **Novelty and constructed languages ship from neither.** Latin and Esperanto left the box at the same time
  and are kept out of the public tree. Klingon, Na'vi, Tolkien's languages and their relatives are refused on
  request, and this line is the maintainer's own standing instruction to refuse them.

**A region is a country variant, not a dialect.** `fr-CA`, `pt-BR` and `en-GB` are regions and override only
what differs from their neutral, so they are exempt from parity. A *language* is a neutral pack however
small its speaker base — Basque is `eu`, not a region of Spanish — and a neutral is bound by parity
the moment it is declared.

The reason for the tiers is cost, not taste. Every in-box pack is a permanent tax on every new key, and the
guarantee that makes this system worth anything is that **every shipped pack is 100% complete, enforced at
build** — by `ShippedPackParityTests`, which is what makes this argument something other than an assertion.
A pack nobody selects still has to be kept complete forever, or the guarantee weakens for the packs that
people do use. That is why only tier 1 carries it.

5. **Verify** nothing was missed: switch to **Pseudo (LTR)** in Options → Language — any plain-English
   (un-`⟦bracketed⟧`) chrome is a string you forgot to key.

### Testing (assertions & mocks — all projects)

- **Always assert with AwesomeAssertions** (`value.Should().Be(...)`, `.Should().BeNull()`,
  `.Should().BeTrue()`, `.Should().Contain(...)`, `.Should().Throw<T>()`, etc.). **Never use xUnit
  `Assert.*`** (`Assert.Equal`/`Assert.True`/`Assert.Null`/…). xUnit provides the test framework
  (`[Fact]`/`[Theory]`) and runner only — the assertions are AwesomeAssertions. `AwesomeAssertions` and
  `Xunit` are global `<Using>`s in every test `.csproj`, so no per-file `using` is needed.
- **Always mock with NSubstitute** (`Substitute.For<IFoo>()`, `.Returns(...)`, `.Received()`). Do not add
  Moq or any other mocking library. NSubstitute is referenced + globally imported in `HexIDE.Tests`,
  `HexIDE.Integration.Tests` and `HexIDE.Runtime.Integration.Tests` (the projects that need mocks); add the `PackageReference` + `<Using>` if a
  new test project needs it.

### Testing (Runtime)

Inherit `BaseVBTestFixture`. Call `await Run("VB6 code")`. Assert via `AssertDebugLog(expectedValues)`. Type suffixes: `42!` = Single, `42#` = Double.

**Testing internals:** `HexIDE.Runtime` exposes its `internal` members to the test projects
(`HexIDE.Runtime.Tests`, `HexIDE.Tests`, `HexIDE.Integration.Tests`), and `HexIDE` to the last two, via `<InternalsVisibleTo>` in each `.csproj`.
`HexIDE.Runtime.Integration.Tests`, which references the runtime but not the IDE, sees `HexIDE.Runtime`'s and
`HexIDE.Core`'s.
So a test may call an `internal` type/method directly (e.g. `RuntimeExtensions.ExecuteSub`) — prefer that over
widening visibility to `public` just for a test. When a new test project needs runtime internals, add it to the
`InternalsVisibleTo` ItemGroup in the relevant `.csproj`.

### Testing (LSP server)

- Unit tests: call `VbDiagnosticsProvider.GetDiagnostics(code)` directly.
- Protocol tests: use `System.IO.Pipelines.Pipe` pairs to drive `LspServer` in-process.
- Test inputs must be **module-level VBA** (e.g., `Sub Foo()\nEnd Sub`) — bare statements are invalid at `startRule`.

### Gotchas

- **`Vb6Value`** is a value type. Always check `Type` before accessing `Value` (it's `object?`).
- **`ICSharpProxy`**: controls exposed to VB6 implement this; interpreter calls `proxy.Call(methodName, args)`.
- **LanguageExt** (in `HexIDE.Runtime`): shadows `System.Linq` — `Where`, `Select`, `Map`. Prefer explicit `foreach` over LINQ when `using LanguageExt;` is in scope.
- **Grammar instability**: the VB6 grammar can produce degenerate parse trees on malformed input. ANTLR visitors traversing expressions need a depth guard (`MaxDepth = 500` in an overridden `VisitChildren()`; generated visitors bypass `Visit()` when descending) and must return early from leaf-node overrides (never recurse into children from a leaf-node visit).
- **Avoid double-parse**: use `VbDiagnosticsProvider.GetDiagnosticsAndTree(source)` when you need both diagnostics and the parse tree.
- **Server capabilities are `JsonElement?`, never `bool?` or `int?`.** Most are `boolean | XxxOptions` in the protocol and a conformant server may send either; modelling one narrowly threw during `initialize`, and the swallowing catch turned that into a total silent LSP blackout (#238). `TextDocumentSync` needs the same treatment for a different reason — the bundled server returns it as an object, `{"openClose":true,"change":1}` (Full) — and it is the one field whose two shapes mean *different* things, so it has its own reader rather than going through `IsEnabled`.
- **`CS0108` suppressed** in `HexIDE.VbLspServer.csproj` — expected artifact from the generated `VisualBasic6Parser.cs` (the ANTLR parser hides an inherited member).
- **ANTLR generated-code naming**: `Antlr4BuildTasks` generates into the **global namespace** (no `namespace` in generated files; no `using` alias needed) and does **not** escape C# keywords the way other ANTLR targets do — e.g. the grammar rule `type` generates a C# method `type()`, not `type_()`. Check the generated code under `obj/` if unsure of a method name.
- **Two-stage parse**: `VbDiagnosticsProvider` parses SLL-first with `BailErrorStrategy`, then falls back to LL on `ParseCanceledException` (ANTLR's official perf pattern). SLL-only mispredicts VB6's call-vs-array ambiguity (`Foo(1)`) on valid code — never ship SLL-only. A wall-clock backstop (`TryGetDiagnosticsAndTreeWithin`, `ParseBudget` = 2s) abandons pathological parses and keeps prior diagnostics.
- **Never start a lexer alternative with a predicate.** ANTLR evaluates a left-edge `{...}?` while computing the
  start of every token and caches no DFA edge computed through it, so one such predicate in `IDENTIFIER_CONTINUATION`
  made the interpreter's lexer about 350 times slower and the language server's about 200 times, for three days
  ([#2676](https://github.com/hexide-io/HexIDE/issues/2676)). Put the check at the right edge, reading the character
  before the token from `TokenStartCharIndex`. `LexerPredicatePlacementTests` fails the build on a left-edge one.
- **`IReadOnlyList<T>`** has no `.Find()`. Use `Array.Find(array, predicate)` or a `foreach` loop.
- **Never use `System.IO.Path` on a path that came out of, or is going into, a VB6 file.** `.vbp`/`.vbg`/`.frm` are Windows-native formats: their paths are backslash-separated on every host, while `System.IO.Path` answers about the *host* filesystem. **`build-ide` runs on `ubuntu-latest`**, where a backslash is an ordinary filename character — so `Path.GetFileName(@"docs\README.md")` returns the whole string, and `Path.GetRelativePath` emits `docs/README.md` into a file that must say `docs\README.md`. Both are silent (each yields something that still looks like a path) and **both are invisible on a Windows dev box**. Use `SerializedProject.FileNameOf` / `.ToHostPath` / `.ToProjectFilePath`; convert to host separators only where a path is resolved against the filesystem, never for what gets written back.
- **A test expectation about VB6-file *content* must be a literal backslashed string, never composed with `Path.Combine`.** An expectation built from a host path API follows whichever machine runs it, so it passes on Windows by accident and on Linux *certifies the bug*. Three `SerializationRoundTripTests` cases did exactly this — one of them named `..._PreservedVerbatim` — and read as cover for years. Test **inputs** are different: those are real filesystem paths and are rightly built with `Path.Combine`. That distinction is the whole rule.
- **MVVM**: use `[Notify]` (PropertyChanged.SourceGenerator) for `INotifyPropertyChanged` properties.
- **Code that touches screen positions is tested at a scaling other than 1.** Pointer coordinates, bounds and
  anything converted between DIPs and pixels can be right at 100% and wrong at 150%, and headless tests run at
  1 unless told otherwise (#2542).
- **`DrawingContext.DrawImage(image, destRect)` samples the source's *device-independent* extent, not its pixels.** Composing a `RenderTargetBitmap` rendered at `96 * scaling` dpi into another therefore reads only the top-left `1/scaling` of it and stretches that to fill — on a 150% display, correctly placed and sized output with magnified, clipped contents inside. Use the three-argument overload with an explicit **pixel** source rect. Related: a `RenderTargetBitmap` at a DPI other than 96 is not safe either. Avalonia.Skia scales the first transform pushed after a popped clip twice there, so text a control draws after popping a clip lands outside the bitmap, and a running StatusBar's panels came out blank (#2293). To picture what the screen shows, take the compositor's snapshot (`Compositor.CreateCompositionVisualSnapshot`), as `SnapshotComposer` does. The `DrawImage` trap is invisible at 100% scaling and headlessly. The clip trap is invisible at 100% only, and `SnapshotScalingTests` reproduces it headlessly.
- **A pump can change a test's culture, but since Avalonia 12.0.5 not its `AsyncLocal`s.**
  - **Up to 12.0.4,** a dispatcher job ran by *restoring* the `ExecutionContext` it was captured with
    (`ExecutionContext.Restore`), and left that context on the thread. That's what #2029 and #1296 met, and why
    `OpenDialogsTests` and `SelectVerifiedTests` have a `RunJobsKeepingContext`.
  - **From 12.0.5, and so on 12.1.6,** a job runs through `CulturePreservingExecutionContext.Run`, which calls
    `ExecutionContext.Run` and puts the caller's context back afterwards (`DispatcherOperation.cs:276`).
    `RunJobs`, `PushFrame` and `DispatcherOperation.Wait()` on the UI thread all run jobs that way, and a
    `DispatcherTimer` captures no context.
  - **Measured on 12.1.6 (2026-12-12):** after a plain `RunJobs`, a test's `AsyncLocal` kept its value, and a value a
    job wrote didn't reach the test. The existing helpers do no harm, and a new test doesn't need one.
  - **The culture is the exception, by Avalonia's design** (AvaloniaUI/Avalonia#21451). A job runs under the UI
    thread's live culture, and a culture it sets stays on the thread afterwards (`CulturePreservingExecutionContext.cs:85-87`;
    measured in the same probe).
    `InteractClickTests` records the same trap for `CultureInfo.CurrentCulture`.
    `CultureGuardAttribute` checks the current thread's culture and UI culture and both default thread
    cultures after every Integration test against the host values captured at assembly startup (#2322),
    naming the test that left them behind. Its entry check remains a backstop. This does not inspect other
    threads or dispatcher operations that have not run yet; the actual leaker behind #2322 is still unknown.
    xUnit restores test-body execution contexts before the exit hook, so the regression tests invoke the
    hook while their deliberate leak is still active; setup leaks that survive to the hook fail the test.
- **Avalonia 12 breaking changes** (already migrated, for reference): `GotFocusEventArgs` → `FocusChangedEventArgs`; `CaptionButtons` (chrome control) removed — replaced with custom `MDICaptionButtons : TemplatedControl`; `GetVisualRoot()` → `TopLevel.GetTopLevel(this)`; `RenderOptions.SetTextRenderingMode` → `TextOptions.SetTextRenderingMode`; `RenderOptions.TextRenderingMode="Alias"` in AXAML → `TextOptions.TextRenderingMode="Alias"`; `<CompiledBinding Path="X" />` inside `MultiBinding` → `<Binding Path="X" />`.
- **All six test projects are on xunit v3 through `xunit.v3.mtp-v2`, on Microsoft.Testing.Platform 2.5.3,**
  the SDK's native runner chosen in `global.json` ([#297](https://github.com/hexide-io/HexIDE/issues/297),
  [#2008](https://github.com/hexide-io/HexIDE/issues/2008)). A project needs `<OutputType>Exe</OutputType>`
  and nothing else. (While
  `Microsoft.NET.Test.Sdk` was still present it supplied the executable output itself, so the explicit
  `OutputType` only became necessary when that package was removed.)
- **A custom `FactAttribute` must never throw from its constructor.** xunit v2 reported that as a test
  failure; **v3 discards the test at discovery**, so a guard written that way fails *open*. This bit
  `HEXIDE_REQUIRE_FOREIGN_LSP`, whose entire purpose is to stop the foreign-server proof disappearing:
  with servers absent the suite went green at 978 instead of red, fourteen tests simply not there.
  Enforcement now lives in `RequiredServersTests` as ordinary `[Fact]`s, which are discovered whatever
  the environment. Put availability checks in a test, not in an attribute.
- **`xunit.v3.mtp-v2` is capped at `[3.2.2,4.0.0)` and that is deliberate.** 4.0.0 (still "Core Framework v3" — the
  package version and the framework generation are decoupled) breaks `Avalonia.Headless.XUnit` with a
  `MissingMethodException` at test **discovery**: no build error, no restore warning. The package's own
  dependency is an open `>= 3.2.2`, so a routine bump resolves it happily. See the comment in
  `Directory.Packages.props`.
- **VSTest's `--filter` is refused, with exit code 5.** Before #2008 it was ignored with warning MTP0001
  and the whole suite ran: 153 tests instead of 27.
  — Use `-- --filter-class "*Name"`, `-- --filter-method "*Name"`, or `-- --filter-query "/*/*/Class/*"`.
  The `--` matters: everything after it goes to the test executable rather than to `dotnet test`.
  Use `scripts/test.ps1` for local runs: full suites get the CI floor, filtered runs get one,
  and an explicit `--minimum-expected-tests` after `--` overrides that choice.
  — A filter matching **nothing** fails the run rather than passing vacuously, which is an improvement
  on VSTest and worth relying on: "0 tests, green" cannot happen by typo.

## Living Documents

> **Two of these are maintainers' documents held outside the public repository** (`docs/private/`, pruned
> from the public copy). If your clone has no `docs/private/`, that is expected — skip the
> two entries below and ignore any instruction to update them. Nothing an outside contributor needs is in
> there: the design record they work against is `openspec/`, which ships in full.

- **`docs/private/ROADMAP.md`** *(maintainers)* — completed phases, design decisions, accepted/rejected ideas. Keep updated when phases complete or architectural decisions are made.
- **`docs/private/EVOLUTION.md`** *(maintainers)* — modernisation catalog: Remove/Keep/Change/Add tables with effort + persona-value ratings, the muscle-memory keep-list, and suggested waves. Modernisation work starts from this catalog; update rows as it lands.
- **`docs/lsp-client.md`** and **`docs/lsp-server-features.md`** — the LSP pair, split along the seam
  because the two halves have different bounds. The **client** doc is what HexIDE speaks to *any*
  server: wire contract, capability gating, sync model, routing, and the client's own gaps (#282,
  #284). The **server** doc is what the bundled VB6 server analyses, with every limitation marked ◐
  *depth* (real outstanding work) or ■ *boundary* (the CST-not-AST limit). **Keep that mark honest** —
  the single doc these replaced listed six binding-dependent features as Planned/Future, which the
  hard limit had already ruled out, and it shipped publicly that way for months.
- **`docs/foreign-language-servers.md`** — the third-party servers the suite drives, why each earns its
  place, how they are obtained, and why a GPL-licensed one is consistent with a 100%-MIT tree. Read it
  before adding a sixth: the bar is a protocol *shape* nothing else exercises, not another server.
- **`docs/command-line.md`** — every command-line option HexIDE accepts, what each does, and which are
  inert in a distributed build. The only user-facing account; keep it in step with
  `HexIDE.Desktop/ServerOptions.cs`, which is the parser it describes.
- **`docs/language-servers.md`** — how a user attaches a language server: where `lsp-servers.json` lives,
  what its fields mean, and why `extensions` and `languageId` are not the same question. The only
  user-facing account of that file — the openspec specs describe the behaviour as contracts, which is not
  the same thing and is not where someone configuring the IDE will look.
- **The backlog lives in [GitHub Issues](https://github.com/hexide-io/HexIDE/issues)**, not in a file. `docs/TODO.md` was retired on 2026-08-17 and its actionable items opened as issues, so a contributor can find work without reading the repository. Note it down as an issue, not as a checklist entry.
- **[`docs/issue-labels.md`](docs/issue-labels.md)** — what each issue label means and which one wins when two look plausible. Five axes: one `type`, one `size`, up to three `area`, zero or more `state`, and zero or more `initiative`, which also feeds that initiative's project board. **Read it before labelling an issue**, and treat its rules literally — each one was written to settle a case two careful readers decided differently. It is *not* a living document in the guarded sense: its source of truth is the label set on GitHub, which no test here can reach. How the set was arrived at is in [`docs/archive/issue-labels-decided.md`](docs/archive/issue-labels-decided.md).
- **`openspec/`** — design records in [OpenSpec](https://github.com/Fission-AI/OpenSpec) format (CLI: `openspec`). **There is no status field anywhere — position in the tree *is* the status.**
  - `specs/{capability}/spec.md` — how the system behaves **today**, as present-tense `### Requirement:` / `#### Scenario:` pairs. RFC 2119 keywords (SHALL/MUST) must appear in the requirement **body**, not only its heading, or `--strict` warns.
  - `changes/{change-id}/` — work in flight: `proposal.md`, optional `design.md`, `tasks.md`, and spec deltas under `specs/{capability}/spec.md` (delta files start with `## ADDED Requirements` and carry **no H1**).
  - `changes/archive/` — completed changes. **Get there via `openspec archive {id} -y`, never by hand** — the archive is not scanned for deltas, so a hand-placed change silently never merges into `specs/`. After archiving, **check `## Purpose` on each spec the archive touched, and rewrite it if the CLI replaced it with a `TBD` placeholder.** It has done that historically; on **openspec 1.11.0 it did not** (verified archiving `2026-09-04-carry-files-a-project-does-not-compile`, which touched two specs and left both Purposes intact, changing only blank lines around `## Requirements`). Diff the file rather than assuming either way — restoring a Purpose that was never lost is its own way to lose one.
  **This is now guarded, because it was the last drift-prone artefact here trusted to a habit.**
  `DesignRecordTests` fails the build when a change has every task ticked and is still sitting in
  `changes/`, and when an archived change's requirements are absent from the capability it targeted.
  It also reports the file and line of any live requirement outside `## Requirements` (#2587): keep
  requirements above later `##` headings such as `## Out of Scope`, where OpenSpec cannot read them.
  It was written after five changes were found unarchived at once, three of them `MODIFIED` deltas
  whose requirement headings existed in `specs/` while their bodies were weeks out of date — which is
  why a survey by heading reported those three as tidying and archiving them rewrote sixty-eight lines.
  - Spec-authoring and change-workflow rules live in `openspec/config.yaml` under `rules:`. Notably: where the code contradicts a spec because the *code* is defective, write the **intended** behaviour as the requirement, open an issue, and link it from a note under `## Purpose` — a spec matched to a known bug enshrines the bug (`specs/form-designer` is the worked example).
  - `openspec/` **ships publicly**. The 35 pre-OpenSpec design documents that used to sit in `specs-pending/` were all migrated (2026-08-16) and the folder was deleted; migrating each one is also what sanitised it, since rewriting a plan as behaviour contracts drops the third-party names. Anything landing here now is in OpenSpec format from the start.
- **`docs/MISSING_FEATURES.md`** — parity with the VB6 IDE, for the `vb6` profile; status assessed against the codebase. **Update this file whenever a feature's status changes** — after any implementation phase, scan the relevant rows and update Status/Notes to reflect the new state.
- **`docs/debugger-vb6-divergences.md`** — living catalogue of where the interpreter debugger + Edit-and-Continue affordance knowingly diverge from real VB6. **Add a row the moment a divergence is found** — during implementation, review, or live verification — so it's tracked, not forgotten. (Sibling to `interpreter-gaps.md` = runtime language gaps, `vb6-fidelity-oracle/README.md` = verified runtime semantics, `MISSING_LANGUAGE.md` = the positive language-coverage inventory.)
- **`docs/MISSING_LANGUAGE.md`** — the full VB6 language surface (statements, functions, operators, keywords, literals, directives, constants, in-box objects) with HexIDE's support level for each, ordered by **F5 impact**: won't load / dies mid-run / runs-but-differs / faithful. **Update the row in the same change that changes the status.** A coverage document that drifts is worse than none, because it gets quoted rather than checked. It owns *what runs*; `interpreter-gaps.md` owns *why something is missing*.

## Git Workflow

**Before merging, including a session merging its own pull request, wait until every job on the head
commit has finished and none is red, apart from the advisory ones. Do not merge while main's latest run
is red, apart from those.** `build-ide (windows)` is required by branch protection. The jobs named
advisory don't hold a merge. They include Windows on Arm, macOS and the Windows x86 runtime, which stays
advisory until it has a record and is then reviewed against the rule below.
While HexIDE is in alpha, win-x64 is the one essential build, and macOS runs only on pushes to main
and to `release/` branches (#5674). **The rule for
every other platform (the maintainer, 2026-11-26): pace and efficiency come first.** A platform that keeps
pace with Windows, in time and without flaking, stays a gate on every build, as Linux does today. One that
starts holding merges goes advisory, like macOS, and is checked when it's released. Follow up a red
advisory job on its own issue. Once post-v1 releases ship, macOS red counts again. For a known flake,
post the failing run on its issue and re-run it green before merging (#1331).

**Claim the issue before starting non-trivial work.** Find or open it, then take it: with maintainer
access, `gh issue edit N --repo hexide-io/HexIDE --add-assignee @me`; without it, comment asking to be
assigned, and wait for the assignment before starting (CONTRIBUTING.md asks outside contributors for
exactly this, and it only means something if the maintainers' own work follows it too). Work that begins
as a conversation rather than from an issue gets claimed once its scope is clear, not retroactively after
the PR. Typo-level fixes need no issue.

- **Release the claim when you set work aside**: unassign, and say on the issue where it got to. An
  assignment nobody is working on blocks a contributor silently, which is worse than no assignment.
- **An assignment names a person, not a session.** Several agent sessions can run under one account,
  sometimes in one checkout, and to each other they all look like the same assignee. So also comment
  `in progress on branch <name>`. The branch name is what a second session can check. And never
  `git stash` or switch branches in a checkout you did not create: another session's uncommitted work may
  be sitting in it. Use a `git worktree` of your own instead.
- **Search the open PRs by file before fixing a shared component.** #2685 and #2658 fixed the same fault. PR
  search doesn't cover changed files, so ask for the files, with your file's name in place of
  `LspClientRegistry.cs`:
  `gh pr list --repo hexide-io/HexIDE --state open --limit 200 --json number,files -q '[.[] | select(any(.files[]; .path | endswith("LspClientRegistry.cs"))) | .number]'`
- **A label you set is yours to remove**, and one that Jen or another session set is theirs (#499).
- **A PR that closes an issue updates every doc citing it, and files whatever it left undone so the doc can cite
  that instead.** A sweep found 21 closed-issue citations in live text, 16 of them for work still undone (#3364), and
  no guard can tell that a PR left work behind.
- **Clear `bin/` and `obj/`, or remove the worktree, once its result is posted or its PR merges.** C: ran low
  four times in the week of 10-26.

**A changelog entry is a file in `changelog.d/`, named for the issue, never an edit to `CHANGELOG.md`.** Every
PR adding to the same section of one file put every other open PR in conflict on each merge (#1375);
`changelog.d/README.md` has the format, and `scripts/changelog-gather.sh` folds them in at release.

**Commit and push unprompted** when a significant piece of work completes (a spec migration, a feature phase, a bug fix, a doc housekeeping pass, etc.), unless there is an open question that warrants a manual check first. If you still need the user to verify something before the work is considered stable, ask before committing. Do not wait to be asked when the work is clearly done and self-contained.

When in doubt about whether a piece of work is "complete enough", err on the side of committing — a WIP commit is easy to amend or squash, but uncommitted work can be lost.

## Planning Sessions

Every `/plan` session that results in an approved implementation plan **must** also add a new phase entry to `docs/private/ROADMAP.md` before implementation begins — *if you have it*. Working from a public clone, record the same content in the change's `proposal.md` under `openspec/changes/` instead; the roadmap entry is the maintainers' mirror of it, not a second source of truth. The roadmap entry should be written at the end of plan mode (before `ExitPlanMode`) and must include:

- A short phase title and one-sentence summary
- The motivation — what it makes possible, and for whom
- Key implementation decisions made during planning
- Any approaches that were considered and rejected (with reason)

This keeps the roadmap as an accurate record of architectural decisions, not just a list of completed features.

## Implementing Phased Features

Where work is driven by a `tasks.md` under `openspec/changes/`, always implement **one phase (or one numbered task group) at a time**:

1. Before starting, identify the next incomplete phase — the first whose functionality is not yet in the codebase. Trust the code over the document where they disagree.
2. Implement only that phase — do not begin the next one even if it looks small.
3. After the phase is complete and the build is green, **stop and report** what was done, what remains, and what the next phase will involve. Do not proceed further until the user asks you to continue.
4. For a `changes/` item, tick its `tasks.md` boxes as you go. When every task is done, `openspec validate {id} --type change --strict`, then `openspec archive {id} -y`, then rewrite the merged spec's `## Purpose`.

If the user says "continue" or "begin the next phase", start step 1 again for the next incomplete phase.
