# Contributing to HexIDE

Thanks for your interest! HexIDE is a cross-platform IDE in C# / Avalonia. The VB family (VB6, VBA and
twinBASIC) is its first and deepest language support, and its VB6 profile gives it the classic IDE's look
and muscle memory. Other languages attach through language servers and providers, and no language gets
special treatment in the IDE itself. Contributions — bug reports, fixes, features, translations — are
welcome.

By participating you agree to abide by our [Code of Conduct](CODE_OF_CONDUCT.md).

> **HexIDE is changing quickly, and something you want to work on may already be in progress.** Before
> you start anything non-trivial, find or open its issue and comment to ask for it. A maintainer will
> assign it to you. See [Making a change](#making-a-change).

## Licensing of contributions (read first)

HexIDE is **MIT-licensed throughout** — both halves of the monorepo. The VB6 language server runs as a
separate subprocess for crash isolation and a replaceable backend, not for any licensing reason:

| Path | License | Your contribution is licensed as |
|------|---------|----------------------------------|
| `IDE/**` | **MIT** | MIT |
| `LspServer/**` | **MIT** | MIT |

By submitting a change you certify that it's your own work (or compatibly licensed) and you license it
under **MIT**. A few hard rules:

- **Do not** copy Microsoft/VB6 **artwork, icons, fonts, or verbatim text** into the tree. HexIDE's
  guiding principle is *reproduce VB6's behaviour, not its assets* — icons are original vector geometries,
  error/UI strings are written clean-room. A PR that pastes Microsoft-derived content will be declined.
- **Do not** import GPL- or otherwise copyleft-licensed code anywhere into the tree — the whole
  repository is MIT and must stay that way. Some neighbouring projects in this space are copyleft-licensed;
  their code cannot come in, however convenient the fit. Keep it 100% permissive.

## Getting set up

Requires the **.NET 11 SDK** (no Java needed — the ANTLR tool is bundled). From the repo root:

```sh
cd IDE
dotnet build HexIDE.Desktop/HexIDE.Desktop.csproj   # build the IDE
dotnet run  --project HexIDE.Desktop/               # run it
```

On Windows, you can also open `HexIDE.slnx` in Visual Studio and build the solution.

Tests, also from the repo root:

```sh
cd IDE
dotnet test --project HexIDE.Runtime.Tests/HexIDE.Runtime.Tests.csproj  # VB6 interpreter
dotnet test --project HexIDE.Tests/HexIDE.Tests.csproj  # IDE view-models
dotnet test --project HexIDE.Integration.Tests/HexIDE.Integration.Tests.csproj  # headless Avalonia UI
dotnet test --project HexIDE.Runtime.Integration.Tests/HexIDE.Runtime.Integration.Tests.csproj  # headless Avalonia, the runtime as a made program runs it
dotnet test --project HexIDE.TwinBasic.Tests/HexIDE.TwinBasic.Tests.csproj  # twinBASIC container reader
cd ../LspServer && dotnet test --project HexIDE.VbLspServer.Tests/HexIDE.VbLspServer.Tests.csproj # LSP server
```

Test assemblies that reference the IDE or runtime redirect `UserDataPath` in a module initializer to a
fresh temporary profile for each test process, with best-effort deletion at process exit. Settings,
layout, recent projects and language-server configuration must never come from or overwrite the
contributor's own IDE profile (#3805). Seed any profile state a test needs explicitly; tests of redirect
rules use private `UserDataRoot` instances rather than moving the process-wide root.

> **First-party add-ins:** the Desktop build only signs/bundles the bundled add-ins when a first-party
> signing key is present; a normal clone has none, so the build simply skips that step and prints a note.
> Everything else builds and runs. To work on an add-in anyway, see
> [Add-ins without the signing key](#add-ins-without-the-signing-key).

That is all most changes need. Some areas need more, and
[Advanced setup](#advanced-setup) covers them: checking VB6's actual behaviour, the third-party language
servers the test suite drives, and reproducing CI's Linux failures on Windows.

## Scan staged changes for secrets

Install [gitleaks](https://github.com/gitleaks/gitleaks#installing) (MIT; CI pins v8.30.1), then enable
this clone's pre-commit hook from the repository root:

```sh
git config core.hooksPath scripts/hooks
```

If you already use a hooks directory, have its `pre-commit` invoke
`bash scripts/pre-commit-secrets.sh` instead. The hook scans the index, including partially staged files,
with default gitleaks rules and redacted output. A finding blocks the commit. Missing gitleaks also blocks
the commit and explicitly says the changes were **not scanned**. Run the same check manually with
`bash scripts/pre-commit-secrets.sh`.

CI scans every commit in the pull request's base-to-head range, so deleting a token in a later commit
does not clear the finding: remove it from the branch's history, and revoke any real exposed credential.
CI verifies the downloaded scanner against a pinned publisher checksum. New-branch pushes scan from
the merge base with `origin/main`; unavailable history fails with a `NOT scanned` message.

`.gitleaks.toml` extends the upstream rules. It currently needs no fixture exceptions; any future exception
must identify the specific fixture and explain why it is safe, without broad path exclusions. Inline
`gitleaks:allow` comments are ignored by both scans. To exercise the guard, run
`bash scripts/check-secrets.selftest.sh` with gitleaks installed.

## Conventions

- **Architecture boundary — CST, not AST.** HexIDE's own in-process language tooling is *syntactic*: it
  parses to a concrete syntax tree and offers syntax diagnostics, structural symbols, keyword completion,
  and a tree-walking interpreter that demonstrates VB6 by **executing** it (runtime scopes + runtime types
  are fine — that's execution, not analysis). It does **not** build a semantic/bound AST or perform static
  semantic analysis — cross-file binding, type inference, semantic diagnostics beyond syntax, semantic
  rename, find-all-references, workspace symbols, or a refactoring engine. That work belongs to a full
  language engine behind the replaceable LSP/backend seam; PRs that build it into HexIDE itself will be
  redirected there.
- **`Nullable` is enabled and warnings are errors** across every project — don't introduce nullable or
  build warnings.
- **AXAML uses compiled bindings.** Set `x:DataType` on every view root and use `{CompiledBinding}`.
- **No literal colours in IDE chrome** — reference theme resource keys. (`Transparent` is the only
  exception.)
- **Any new user-facing string is a localization key**, never a hardcoded literal — add it to its owner's
  English pack: `IDE/HexIDE/Localization/Packs/en.json` for the IDE, and
  `IDE/HexIDE.Runtime/Localization/Packs/en.json` for the Basic provider. **You do not need to translate it.** The maintainer adds
  the other languages when merging. On your PR, CI reports the missing translations as a warning that
  names the packs, and the warning does not fail the build. Ticking *Allow edits by maintainers* on
  the PR lets the translations go straight onto your branch. If you do speak one of the languages, a
  translation from you is welcome.
  When a merge, cherry-pick or rebase stops on conflicts in the language packs, run
  `python3 scripts/resolve-pack-conflicts.py` to resolve and stage clean unions of added keys; it says
  why it left any other pack conflicted.
- **Tests** assert with **AwesomeAssertions** (`value.Should().Be(...)`) and mock with **NSubstitute** —
  not xUnit `Assert.*` and not Moq.

## Specs — how design is recorded

HexIDE keeps its design in [OpenSpec](https://github.com/Fission-AI/OpenSpec) format under `openspec/`:

- **`openspec/specs/<capability>/spec.md`** — how the system behaves *today*, written as requirements and
  scenarios in the present tense. This is the source of truth; read it to understand what something does and
  why it does it that way.
- **`openspec/changes/<change-id>/`** — work in flight: a `proposal.md` (why and what), an optional
  `design.md` (the technical approach and the roads not taken), a `tasks.md` checklist, and spec deltas.
- **`openspec/changes/archive/`** — completed changes, kept as the historical record of *why*.

There is no status field anywhere. Status is structural: in `specs/` it is built, in `changes/` it is in
flight, in `archive/` it is done.

**A proposal is welcome but not required.** If you want to think a design through in the open before writing
code, `openspec` gives you the scaffolding and we will engage with it. If you would rather just send a PR with
a clear description, that is equally fine — we would rather have the contribution than the ceremony.

**Keeping `specs/` true is the maintainer's job, not yours.** When a PR changes observable behaviour, the
maintainer updates the relevant spec as part of merging it. You are welcome to include that update yourself,
but nobody will block your PR for omitting it.

If you do use the tooling: `npm install -g @fission-ai/openspec`, then `openspec validate --specs --strict`.
Note that it reports anonymous usage stats by default — `openspec config set telemetry.enabled false` turns
that off. That setting is per-machine, so it does not travel with this repo. HexIDE itself sends no telemetry and
fetches the signed add-in revocation list from `https://hexide.io/revocations.json` while an add-in is installed,
first-party ones included: at every startup, then hourly while it runs
([TRUST.md](TRUST.md#the-revocation-list-hexide-fetches) says what is requested). `RevocationListUrl` overrides that address; an empty value disables fetching. The AI Chat add-in and a remote language server connect only to the address you give them.

## Making a change

1. For anything non-trivial, find or open an issue first, so we can agree on the approach, and **ask to
   be assigned before you start**. A comment on the issue is enough. Contributors can't assign
   themselves on GitHub, but a maintainer can assign anyone who has commented. An issue that is already
   assigned is being worked on.
   **An assignment lapses after seven days with nothing pushed and no word on the issue.** After that,
   ask on the issue and it is yours — you don't need the previous assignee to answer first, and a
   maintainer will reassign it. Seven days is deliberately generous, because the rule is there to stop a
   claim blocking somebody silently, not to hurry you along. If you are still on it and simply quiet, say
   so on the issue and the clock starts again; nobody minds being told. If you set work aside, say that
   too, so someone else can pick it up.
2. Branch off the default branch; keep each PR focused and its commits tidy.
3. Make sure the build is green and the relevant tests pass locally. CI runs the IDE and LSP builds/tests.
4. Describe *what* and *why* in the PR. Screenshots help for any UI change.
5. Record a user-visible change in its own file under [`changelog.d/`](changelog.d/README.md), named for
   the issue, not in `CHANGELOG.md`: two pull requests then never edit the same lines.

**Before merging, including a session merging its own pull request, wait until every job on the head
commit has finished and none is red, apart from the advisory ones. Do not merge while main's latest run
is red, apart from those.** `build-ide (windows)` is required by branch protection. The jobs named
advisory don't hold a merge. They include Windows on Arm, macOS and `runtime (windows-x86, advisory)`.
The x86 job runs both runtime suites under WoW64 to check the stack for the 32-bit runner
([#6805](https://github.com/hexide-io/HexIDE/issues/6805)). It stays advisory until it
has a record, and is then reviewed against the rule below.
While HexIDE is in alpha, win-x64 is the one essential build, and macOS runs only on pushes to main and
to `release/` branches (#5674). Any other platform that keeps pace with Windows, in time and without
flaking, stays a gate on every build, as Linux does today. One that starts holding merges goes advisory
and is checked when it's released. Follow up a red advisory job on its own issue. Once post-v1 releases
ship, macOS red counts again. For a known flake, post the failing run on its issue and re-run it green
before merging (#1331).

## AI-assisted contributions

**HexIDE leans heavily on AI-assisted workflows, and you are welcome to use AI when contributing.** There
is nothing to disclose and no separate track for a PR written that way.

**Your pull request will be reviewed and commented on by an AI, under human direction.** A maintainer
directs that review, reads it, and owns the decision. Nothing merges on a machine's say-so, and a review
comment you disagree with is worth arguing with — say so on the PR and a human will look.

What is judged is the change, not how it was produced: does it do what it claims, is it the smallest
change that does, and do its tests fail without it. That last one is where an AI-assisted change most
often comes unstuck, because a confident patch with a test that would pass either way looks exactly like
a correct one. Revert your own fix, watch your test go red, and put it back. If it stayed green, the test
isn't testing the fix.

The licensing rules don't change: what you send has to be yours to license under MIT, whatever wrote the
first draft, and copyleft or licence-unclear code cannot come in. See
[Licensing of contributions](#licensing-of-contributions-read-first).

To point an agent at the running IDE, see
[Driving the IDE from an AI coding agent](#driving-the-ide-from-an-ai-coding-agent).

## Advanced setup

None of this is needed to build, run or send a PR. Each part applies only to a certain kind of change, and
each one says which.

### The VB6 fidelity oracle — for interpreter behaviour

**When you need it:** you are changing what the interpreter computes, meaning a result type, an error
number, a rounding rule, a coercion or a `Format` edge. HexIDE decides those by running the real VB6
compiler, not by reading documentation. The documentation has been wrong often enough that a test's
expected value has to come from `vb6.exe`. [`docs/vb6-fidelity-oracle/README.md`](docs/vb6-fidelity-oracle/README.md)
records every behaviour measured so far, so check it first. Your question may already be answered there.

**What it needs:** Windows and **your own licensed copy of Visual Basic 6**, installed on the machine you
work on. HexIDE neither ships VB6 nor depends on it at run time. The oracle is a development check only.

- HexIDE finds `C:\Program Files (x86)\Microsoft Visual Studio\VB98\VB6.EXE` without any setup. Set
  `VB6_EXE` if yours is somewhere else.
- `scripts/vb6-oracle.ps1 -Local` runs the whole loop for you. It compiles a small program with
  `VB6.EXE /make`, runs it, and prints `value | TypeName` (or `ERR<n>`) for each expression you give it:

  ```powershell
  .\scripts\vb6-oracle.ps1 -Local -Expression 'CByte(100) + CByte(100)', 'CByte(200) + CByte(100)'
  ```

  Those two expressions make a good first run, because both results are already recorded
  (`200 | Byte`, then `ERR6`). If they come back as recorded, you can trust the setup. Without `-Local`
  the script runs inside a Hyper-V guest instead, which is how the maintainer runs it; the oracle doc
  explains that setup.
- **Record what you measure** in the oracle doc as part of your PR: the expression, the value and the
  type. Nobody maintains this behaviour any more, so that file is one of the main things this project
  produces.

**The serialization round-trip corpus** follows the same idea for `.frm`/`.vbp` files. The round-trip tests
look in VB6's own `VB98\Template` folder by default. `VB6_TEMPLATES` overrides it, naming either the
`Template` folder or the folder it was extracted into. Once set, it is trusted: a test that cannot find its
file there fails, saying where it looked, rather than passing on nothing. Set
`HEXIDE_ROUNDTRIP_CORPUS` to a `;`-separated list of folders to test against other real VB6 projects you
have. Without either, the tests only see HexIDE's own `demo/` files and pass without proving anything.
**Do not commit any corpus.** Microsoft's templates cannot be redistributed, and your own projects are
yours. [`docs/TEST_PROJECTS.md`](docs/TEST_PROJECTS.md) explains the report the run writes.

### Third-party language servers — for LSP client changes

**When it matters:** you are changing `HexIDE.Lsp` or anything that talks to a language server. Part of
`HexIDE.Tests` drives language servers HexIDE did not write (rumdl, texlab, clangd, ruff and the VS Code
JSON server). A client tested only against its own server ends up agreeing with that server rather than
with the specification. [`docs/foreign-language-servers.md`](docs/foreign-language-servers.md) gives the
reasoning.

Usually there is **nothing to set up**. The first test run downloads each server at a pinned version,
checks its SHA-256 before running it, and caches it in the gitignored `artifacts/foreign-lsp/`.

- **Node on `PATH`** is needed for the three JSON-server tests. Without Node they skip and say so.
- To use your own build of a server, set `HEXIDE_MARKDOWN_LSP`, `HEXIDE_LATEX_LSP`, `HEXIDE_JSON_LSP`,
  `HEXIDE_CPP_LSP` or `HEXIDE_PYTHON_LSP` to its executable, or put it on `PATH`.
- `HEXIDE_FOREIGN_LSP_DOWNLOAD=0` works offline. The affected tests skip and report it.
- `HEXIDE_REQUIRE_FOREIGN_LSP=1` turns a skip into a failure, and CI sets it. Set it locally to be sure
  none of these tests was skipped.

The coverage table in `docs/lsp-client.md` is checked against the LSP specification's `metaModel.json`,
which is downloaded the same way into `artifacts/lsp-metamodel/`. `HEXIDE_LSP_METAMODEL` points the test
at a local copy.

### Reproducing CI's Linux failures on Windows

**When it matters:** you touch code that reads or writes `.vbp`/`.vbg`/`.frm` files, or a test that works
on your machine fails on CI. CI builds and tests on Ubuntu, and one kind of bug can only show up there.
VB6 files always use backslash paths, and on Linux `System.IO.Path` treats a backslash as an ordinary
character. Run the same suites under WSL, from the root of your working copy:

```sh
wsl -e bash -lc 'sudo apt-get update && sudo apt-get install -y dotnet-sdk-11.0 rsync'
wsl -e bash scripts/test-linux.sh IDE/HexIDE.Runtime.Tests/
```

The script copies your working copy, uncommitted changes included, to WSL's own filesystem and runs the
suite there, so the Linux build never touches your Windows `bin/`/`obj/`. Building on the `/mnt/c` drive
directly works too, but now and then fails with "Read-only file system" while writing a DLL, which looks
like a flaky test and isn't. Keep `apt-get update` in the first command. The SDK packages change most months,
and an out-of-date package list asks for files that have been removed, which fails with a wall of 404s.

WSL and CI both run Ubuntu 26.04 now, since GitHub moved `ubuntu-latest` on 2026-10-19. If CI fails and
WSL does not, try CI's own image in a container with [Podman](https://podman.io/). The tag below follows
CI's release, which a failing job's log names on its `Image:` line. Podman is free, whereas Docker Desktop needs a paid licence in
larger organisations. Run this from PowerShell; in Git Bash, MSYS rewrites `/repo/IDE` into a Windows path:

```powershell
podman run --rm -v "C:\path\to\HexIDE:/repo" -v hexide-nuget:/root/.nuget -w /repo/IDE `
  mcr.microsoft.com/dotnet/sdk:11.0-resolute `
  dotnet test --project HexIDE.Tests/HexIDE.Tests.csproj --artifacts-path /repo/artifacts/container
```

The container has no Node, so the three JSON-server tests skip there.

### Changing the add-in API

`HexIDE.Core` guards the public API declared under `Addins/` and every Core type its signatures reach,
with PublicApiAnalyzers. Today that includes the project model (`ProjectElements`), the component model
(`Components`), the region types (`Language`), the project and form file interfaces, the serializer
interfaces, the language-server entry and the LSP records the SDK reaches. A change to any of them is an
add-in API change. `HexIDE.Chrome`, whose controls an add-in's look draws with, is guarded whole in the same way.

The project, component and serializer types are add-in contract, marked provisional. They are covered
because the SDK reaches them today, not because they have been settled as contract. Whether they stay in
it or become provider-fed is decided under [#3411](https://github.com/hexide-io/HexIDE/issues/3411). If that narrows the SDK, the guard
makes it a visible, reviewed break.

Put additions in `PublicAPI.Unshipped.txt` in ordinal order after `#nullable enable`.
`PublicApiOrderTests` checks this order. `PublicAPI.Shipped.txt` records the API already shipped. A
change or removal breaks compiled add-ins, RDCore's included, and needs the maintainer's decision. On SDK
records, add init-only properties, never new positional parameters: those replace the constructor and
`Deconstruct` (#4566). The Debug-only host-code-page probe's entry is in
`PublicAPI.Debug/PublicAPI.Shipped.txt`.

`AddinPublicApiTests` walks the public signatures transitively. It fails when a signature reaches a new
Core type without both an API type entry and an RS0016 `error` section for its declaring source file in
`.editorconfig`, or reaches a type from another non-BCL assembly. Types unrelated to the SDK remain
outside the guard; the SDK-reachable LSP messages live in `Lsp/Messages/AddinMessages.cs` (#4609).

### Add-ins without the signing key

Only the maintainer can sign **first-party** add-ins. The signing key is a release secret, and a clone
cannot rebuild the signed packages. That does not stop you working on an add-in. A Debug build loads
**unsigned** add-ins when you give them a folder and enable two settings:

1. Put your add-in's files in a folder of their own under `addins`, beside the HexIDE executable, such as
   `IDE/HexIDE.Desktop/bin/Debug/net11.0/addins/acme.wordcount/`. The folder needs an `addin.json`, and this is enough
   while you're developing:

   ```json
   {
     "id": "acme.wordcount",
     "title": "Word Count",
     "version": "1.0.0",
     "entry": "WordCount.dll",
     "files": []
   }
   ```

   `entry` is the assembly that holds your `IAddin`. The packer writes the rest, the list of files included, when you sign.
2. Start the IDE with `--developer-mode`. This only works in a Debug build.
3. Tick **Options → Developer → Load unsigned add-in packages**, then restart. HexIDE asks before it loads the add-in.

AI Chat loads unsigned this way under its own id, `com.hexide.aichat`.

The add-in then loads and is marked as unsigned. This is the setting for testing your own changes. It is
not a way to ship an add-in. To ship a **third-party** add-in, send the maintainer your public key,
publisher id and display name. The maintainer issues `publisher.json` and `publisher.sig` offline,
along with the public intermediate chain files. You then use `pack --trust` with those records and
your own private key (currently named `firstparty.key` by the packer). Never send your private key.
[TRUST.md](TRUST.md#for-third-party-publishers) describes the request, accepted inputs and how users
check who published an add-in.

### Driving the IDE from an AI coding agent

A Debug build started with `--server-port 5123` runs an MCP server on localhost. It lets an agent open
forms, take screenshots, walk the control tree and click through dialogs. `.mcp.json` at the repository
root connects Claude Code to it automatically, and `pwsh scripts/dev-ide.ps1` starts the build and waits
until it answers. `pwsh` is PowerShell 7; with only Windows PowerShell, run
`powershell -ExecutionPolicy Bypass -File scripts\dev-ide.ps1`. A Release build does not include the server. To run several agent sessions at once, give
each its own port with `HEXIDE_MCP_PORT`, which both of those read; `CLAUDE.md` has the details under
*Parallel sessions*.
[`docs/command-line.md`](docs/command-line.md) lists every launch option, and
[`docs/mcp-server-gaps.md`](docs/mcp-server-gaps.md) lists what the server cannot do yet.

## Reporting bugs & security issues

- **Bugs / features:** open a GitHub issue with steps to reproduce and your OS + .NET SDK version.
- **Security vulnerabilities:** please **do not** open a public issue — follow [SECURITY.md](SECURITY.md).
- **Labels:** you don't need to pick any — a maintainer labels at triage. They're worth knowing for
  *finding* work, though: issues carry an area, a T-shirt size and sometimes a state such as `blocked`
  or `needs-oracle`. [`docs/issue-labels.md`](docs/issue-labels.md) says what each one means.
