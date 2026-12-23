# The foreign language servers the tests drive

HexIDE's test suite drives real, third-party language servers. This note explains why, which ones, how
they are obtained, and — because one of them is GPL-licensed — exactly why that is consistent with a
100%-MIT tree.

The DAP client has the same independent check: see [foreign debug adapters](foreign-debug-adapters.md)
for the adapter pins, licences, acquisition and complete-session assertions.

## Why third-party servers at all

A client and a server written by the same hand converge on their shared assumptions rather than on the
specification. They work together, and are wrong in matching ways.

HexIDE's own server once advertised no capabilities while HexIDE's own client called every method
unconditionally. Each was "correct" only because the other was wrong to match. Three defects hid in that
gap and surfaced within hours of pointing the client at a server nobody here had written.

So the value is precisely that the far end does not accommodate us. Writing a second server ourselves
would prove nothing.

## Which ones, and why each earns its place

| Server | Language | Licence | Framework | What it exercises that nothing else does |
|---|---|---|---|---|
| rumdl | Markdown | MIT | `tower-lsp` | The baseline foreign path; publishes on open, change **and save**, which is what proves save notifications reach a server that acts on them. |
| texlab | LaTeX | **GPL-3.0** | `lsp-server` | A different author, licence and release convention — and it claims `.cls`, which is a LaTeX class file *and* a VB6 class module. Declares **incremental** sync, where everything else declares full (#282). The only one that **discards a URI it cannot parse in total silence**, and then never answers a request about it. |
| vscode-json-language-server | JSON | MIT | **`vscode-languageserver-node`** | The **reference implementation**. See below. |
| clangd | C/C++ | Apache-2.0 WITH LLVM-exception | **LLVM's own** | The only server here that answers `textDocument/declaration` **differently** from `definition` — C++ separates a header's declaration from its definition, so the two return different lines and the difference is assertable rather than assumed. Also declares **incremental** sync and a nested `save` inside `textDocumentSync`, a shape the bundled server never sends, and it is the only one that **refuses a non-`file:` URI outright** — and says so, which is what makes a refusal assertable. |
| ruff | Python | MIT | `lsp-server` *(shared with texlab)* | The server that gives a client which never asks **nothing at all**. It is not the only one advertising `diagnosticProvider` — rumdl and the JSON server do too, and rumdl publishes as well — but it is the only one whose silence is total. It also switches model on what the client declares: told nothing it publishes, told the client can ask it publishes **nothing at all** — which makes a half-shipped negotiation fail loudly instead of quietly. |
| PowerShell Editor Services | PowerShell | MIT | **OmniSharp** (C#) | The first real server over a named pipe or Unix domain socket. It advertises `textDocumentSync.save.includeText: true`, so the client sends the saved document text on the wire. |
| gopls | Go | BSD-3-Clause | Go's own JSON-RPC stack | Registers both plain and workspace-relative file watches, requests configuration scoped to each module folder, and advertises folder-change support with a string registration ID. The tests also pin the UTF-16 default on a definition request after an emoji. |

**Framework diversity matters more than language diversity.** Interop bugs come from the server's LSP
library, not from the language being analysed — five servers on the same crate mostly re-test the same
wire behaviour. The framework column is the one to look at first.

**Each addition should earn its place by exercising a shape the suite lacks** — a different LSP framework,
or a protocol path nothing here reaches. Count is not the goal.

**ruff is the exception that shows what the rule is for.** It adds no framework — it is on texlab's crate —
and it was added anyway, because the axis that mattered was the delivery *model* rather than the library.
So read the framework column as the usual answer to "what would a new server prove", not the only one.

Its arrival is also the argument for the whole apparatus, in one change. Declaring a single client
capability to satisfy it caused rumdl to send
`{"jsonrpc":"2.0","method":"workspace/diagnostic/refresh","params":null,"id":1}` — invalid JSON-RPC, since
`params` may be an object or an array and nothing else — which HexIDE could not decode and which therefore
killed **the entire connection** rather than that one message. A malformed frame costing every language
feature is HexIDE's defect, not the server's; the server's mistake only revealed it. Rechecked on
2026-11-16 with pinned rumdl **0.2.79** over stdio: the raw refresh frame above still carries
`"params":null`, and HexIDE replies with a matching id and `"result":null`
([#4144](https://github.com/hexide-io/HexIDE/issues/4144)).
`RumdlDiagnosticRefreshPinsRawParamsAndReceivesReply` pins both wire shapes. The repair stays even if
a future server version omits the member: HexIDE tolerates this malformed frame from servers it did
not write. Nothing written by one hand would have found it.

And it kept giving. Reading the repaired frame turned up two more, each of which had been sitting behind
something that looked like success: the repair was installed **only on connections being recorded**, so a
malformed frame killed an unwatched connection and spared a watched one; and the handler for the refresh
had a required parameter that a conformant server never sends, so the client answered
`-32602` and refused the refresh on a perfectly healthy connection. Both are the same shape — a claim in
the coverage table that nothing had ever driven end to end.

## Shutdown parameters: absence and null differ (#368)

Measured over stdio after initialize → initialized, followed by exit: rumdl 0.2.64 (`tower-lsp`)
accepts shutdown only when the `params` member is absent (`result:null`). With `params` present as
`null`, `[]` or `{}`, it returns `-32602` and respectively `Unexpected params: null`,
`Unexpected params: []` or `Unexpected params: {}`. texlab 5.26.0, clangd 22.1.6 and
vscode-json-language-server 4.10.0 returned `result:null` for all four spellings and exited 0.

`ShutdownWireShapeTests` asserts member absence on the raw frames, covering all four spellings without
relying on a permissive server. StreamJsonRpc's null argument object in its parameter-object overload
omits the member; it does not serialize `"params":null`.

## Snippet completion negotiation (2026-11-13, #3483)

A paired stdio probe toggled only `completionItem.snippetSupport`, keeping insert/replace support,
both insertion modes, `asIs` as default, and the indentation list default enabled. These are sampled
sites, not a survey of every completion a server can produce:

| Server | Site | Without snippets | With snippets |
|---|---|---|---|
| clangd 22.1.6 | `tw` in `int main() { tw }`, after declaring `int twice(int n);` and waiting for parsing | 12 plain items | 12 snippet items; `twice(${1:int n})` replaces `tw` |
| vscode-json-language-server 4.10.0 | Property in a document using the package.json schema | No completion provider advertised | 65 snippet-formatted items; the sampled `name` edit contains literal quoted text |
| texlab 5.26.0 | `\sec` inside an article document | 50 plain items | 50 plain items |
| rumdl 0.2.79 | Link target in Markdown | Empty list | Empty list |
| ruff 0.16.7 | `os.pa` after `import os` | No completion provider | No completion provider |

No sampled reply supplied insert/replace edits, insertion modes or list defaults. clangd can answer
with lexical fallback items while parsing is pending; those were plain even with snippets enabled.
`CompletionForeignTests` therefore waits for the opened document's diagnostics, then requests clangd's
function completion through the shipping client, inserts it in the editor, edits its argument stop,
and checks Tab's final caret. This test uses headless Avalonia and runs on Linux too.

## Completion item resolution (2026-11-23, #5445)

Texlab 5.26.0 advertises `completionProvider.resolveProvider: true`. In a `.tex` document,
completing `\usepackage{amsm}` offers `amsmath` with `data: "package"`. Resolving that item returns
the same label and plaintext package documentation. `CompletionForeignTests` checks the reply
label on the wire and the documentation through the client.

## Normal teardown and document close (2026-11-04, #491)

`RealServerShutdownTests` drives the normal HexIDE client over stdio on Linux. Each test opens a real
temporary file containing a defect,
reads non-empty diagnostics from a recorded publication or pull response, sends `didClose`, and
observes incoming wire frames. The five original foreign servers and the bundled server are observed
for three seconds. The gopls test waits for the versionless publication. Each test then calls `StopAsync`, checks the recorded
`shutdown` reply (`result:null`) and subsequent `exit`, and reads the process lifecycle record.

| Server | Exit code after normal teardown | `publishDiagnostics` after `didClose` |
|---|---|---|
| rumdl 0.2.79 | 0 | Empty diagnostics for the closed URI |
| texlab 5.26.0 | 0 | Non-empty: code 3, “Mismatched environment”, source `texlab` |
| vscode-json-language-server 4.10.0 | 0 | No publication in the three-second window |
| clangd 22.1.6 | 0 | Empty diagnostics for the closed URI |
| ruff 0.16.7 | 0 | Empty diagnostics for the closed URI, version 1 |
| gopls v0.25.0 (2026-12-13, #6948) | 0 | Retains the on-disk `IncompatibleAssign` error for the closed URI, with no document version |
| Bundled VB6 server | 0 | Empty diagnostics for the closed URI |

None needed the transport's kill fallback. The older #491 measurement found rumdl **0.2.64**
failed to exit within ten seconds; that is not the result of the current **0.2.79** pin. The same
issue records ruff returning **2** after a refused shutdown or an exit without shutdown, so neither
an assumed two-value rule nor a boolean is used for exit-code coverage.

The inputs are a malformed Markdown heading with extra blank lines, mismatched LaTeX environments,
a JSON trailing comma, an undeclared C++ name, an unused Python import, and an incomplete VB6 `Dim`
declaration. Texlab's one diagnostic remains after close; one or more identical publications were
observed, so the tests pin their contents rather than their scheduling-dependent count. The JSON
server's silence is bounded evidence, not a claim that it can never publish after close. Ruff's
silence described above concerns diagnostics while a document is open under pull negotiation;
it does publish an empty set on close. No locally synthesised diagnostics event is counted as a
server publication.

## Go workspace and server requests (2026-12-13, #6948)

`GoplsWireTests` starts gopls v0.25.0 over stdio against a temporary Go module. It records
`client/registerCapability` with a string glob for module and workspace files and a relative glob
whose `baseUri` is the workspace folder's escaped file URI. HexIDE returns `result: null` with the
same ID. The same reply shape acknowledges `window/workDoneProgress/create`, and gopls then uses
the token in a `$/progress` begin notification.

gopls sends a `workspace/configuration` request with section `gopls` and a `scopeUri` for the
folder. HexIDE returns a one-element array with the configured settings object. gopls advertises
`changeNotifications: "workspace/didChangeWorkspaceFolders"` and requests configuration for the
replacement folder after HexIDE sends the added and removed folder URIs. It sends
`client/unregisterCapability` with the old watch registration ID under `unregisterations`, the
protocol's field spelling, and receives a null result.

HexIDE omits `general.positionEncodings` and gopls omits `positionEncoding`, leaving the protocol's
UTF-16 default. A definition request on a reference after an emoji sends character 22 (UTF-8 byte
24) and gopls locates its declaration. A separate stdio probe offering `["utf-8","utf-16"]` still
received no `positionEncoding` from this release.

## What they do with a document that has no file (2026-09-20)

hexide-io/HexIDE#273 names a never-saved document `untitled:<Project>/<Name>.<ext>`, which is a scheme
HexIDE had never sent. Whether a server answers about one is a question about other people's code, so all
five were asked. `UntitledDocumentNamesTests` keeps the answers.

| Server | `untitled:` | leading slash | raw non-ASCII | percent-encoded |
|---|---|---|---|---|
| rumdl | accepted, echoed byte for byte | accepted | accepted | accepted |
| texlab | accepted | accepted | **dropped in silence** | accepted |
| vscode-json-language-server | accepted | accepted | accepted | accepted |
| ruff | accepted | accepted | accepted | accepted |
| clangd | **refused** | refused | refused | refused |

Three findings the table does not carry:

- **clangd refuses the *name*, not the buffer** — a distinction worth keeping straight, because the short
  version of this table invites the wrong reading. Given a `file:` URI it analyses the text it was handed
  whether or not anything is there: measured 2026-09-20, it diagnoses a document whose file does not exist,
  and one whose **directory** does not exist either, identically to one really on disk (the second logs a
  non-fatal `VFS: failed to set CWD`). What it will not take is a URI whose scheme is not `file:` — including
  `untitled:Untitled-1.cpp`, the spelling editors actually use for a never-saved buffer. So it is fully
  content-driven, and its constraint is on the name alone.
- **clangd refuses the scheme, and says so.** `clangd only supports 'file' URI scheme for workspace files`,
  on standard error, naming the `textDocument/didOpen` it threw away. The connection stays up; it is the
  document it will not take. This is the server that makes "assert the refusal, not the silence" mean
  something — every other way of failing looks identical from the client.
- **texlab drops a URI that is not strictly valid without a word**, and then never answers a request naming
  that document. No response, no error, nothing on standard error, and a later valid document on the same
  connection is answered normally. Its percent-encoded form works in the same process. That is why #273
  mints these through the URI type instead of interpolating a string.
- **Only a server that publishes can echo a name at all**, and the one that does echoes it byte for byte,
  in both spellings. A `DocumentDiagnosticReport` carries no URI, so a server answering the pull model has
  nothing to echo *with* — the client raises the event under the URI it asked about. Anything comparing a
  published URI against what was sent is therefore measuring the server on texlab and measuring itself on
  the other three, which is how the first version of these tests was wrong.

Currently unexercised by anything real: the `websocket` transport, a server that genuinely defers
its analysis to save, and **workspace-wide pull
diagnostics** (`workspace/diagnostic`), which HexIDE does not implement (it pulls per document, #284) and
which neither ruff nor rumdl advertises.

## The reference implementation, and why it costs a runtime dependency

`vscode-languageserver-node` is the library the specification is written around. Where the prose is
ambiguous, what that library does is what server authors treat as correct — so disagreeing with it is a
defect here regardless of what a permissive reading allows. No number of servers built on other frameworks
substitutes for it.

The JSON server is distributed as a Node package. Its published package will not run from its own
tarball — verified: it fails on a missing dependency
— so the tree is reproduced with `npm ci` against `tools/node-lsp/package-lock.json`, which pins all
thirty-odd packages by a registry-attested integrity hash. The lockfile is a text manifest and lives in
the repository; the installed tree does not, and is put under `artifacts/` rather than beside the
lockfile so `node_modules` can never appear in the tree even briefly.

The `vscode-langservers-extracted` 4.10.0 wrapper loads `vscode-languageserver/node` from
`node_modules`. The harness overrides `vscode-languageserver` to 11.0.0, which selects
`vscode-languageserver-protocol` 3.18.5 through its own dependency (#4503).
To fix the advisories in the wrapper's Markdown dependencies (#6984, #7952), the harness also overrides
`css-select` to 7.0.0. That brings `css-what` 8 and `domutils` 4, and all of them declare Node `>=20.19.0`.
`node-html-parser` 6.1.13, which asks for `css-select` 5, was checked to load and match elements with it on Node 22 and 24.

**Node is a harness dependency, not a shipped one.** Nothing in HexIDE requires it. A machine without Node
skips the JSON-server tests, visibly — except where `HEXIDE_REQUIRE_FOREIGN_LSP=1` is set, which is CI, and
where the whole point is that coverage cannot quietly disappear. CI installs Node explicitly rather than
relying on the runner image happening to have it.

## PowerShell Editor Services over a named pipe (#6949)

The suite runs [PowerShell Editor Services 4.7.0](https://github.com/PowerShell/PowerShellEditorServices/releases/tag/v4.7.0)
with PowerShell 7 (`pwsh`). GitHub's hosted Linux, Windows and macOS runners already supply `pwsh`.
The workflow checks the runtime before running the suite. The Windows job already uses `shell: pwsh`
for its Visual Studio build, and local Windows test runs can use `scripts/test.ps1`. A machine without
`pwsh` skips the pipe tests and fails the acquisition guard when `HEXIDE_REQUIRE_FOREIGN_LSP=1`.

The fixture starts [`Start-EditorServices.ps1`](https://github.com/PowerShell/PowerShellEditorServices/blob/v4.7.0/module/PowerShellEditorServices/Start-EditorServices.ps1)
with `-LanguageServiceOnly -LanguageServicePipeName {pipe}` and a private `-SessionDetailsPath`. It uses
the same connect role and `{pipe}` substitution as a [`pipe` entry in `lsp-servers.json`](language-servers.md#letting-hexide-start-a-pipe-server).
Give PSES a bare name on either platform. The session file reports that name as a Windows
`\\.\pipe\` endpoint or a Unix socket under the runtime's temp directory named `CoreFxPipe_<name>`.
The fixture already knows what to connect to. The initialization test reads both the session file
and the matched request and reply captured on `NamedPipeLspTransport`.

Measured on WSL on 2026-12-13 with PowerShell 7.6.7, the raw `initialize` reply carried
`"textDocumentSync":{"openClose":true,"change":2,"save":{"includeText":true}}`. With the same
save capability declared, rumdl and texlab sent `includeText: false`, clangd sent `save: true`,
ruff omitted `save`, and the JSON server sent numeric sync kind `2`. `PowerShellPipeTests` pins the
PSES capability and checks that the client puts the edited text into `textDocument/didSave`. The
teardown test opens a script with a missing function body, sees its diagnostic clear after
`didClose`, checks the `shutdown` reply (`result:null`), sends `exit`, and checks process exit code 0.

Measured on Windows on 2026-12-14: PSES publishes its URIs with a lower-case drive letter,
`file:///c:/…` for a document HexIDE opened as `file:///C:/…`. It is the first server here that does,
and HexIDE matches the two through `LspDocumentUri.Comparer`, which is how the teardown test compares them.

## The GPL question

texlab is GPL-3.0. HexIDE is MIT and guards that with `scripts/check-licences.sh` on every push. These are
consistent, for reasons worth stating explicitly rather than leaving to be re-derived:

- **It is never distributed.** It is downloaded at test time into `artifacts/`, which is gitignored, and
  no release artefact contains it.
- **It is never linked.** It is a separate process reached over stdio. Nothing of it is compiled into,
  statically bound to, or derived from anything here.
- **Running a GPL program does not make your program GPL.** The obligations attach to conveying the work
  or a derivative of it. Driving an unmodified binary across a protocol boundary is neither.

**And the guarantee is enforced, not merely intended.** `check-licences.sh` fails if any downloaded server
becomes a tracked file. That check exists because the whole argument above rests on the binary staying out
of the tree, and a `git add -f` or a re-scoped ignore rule would otherwise defeat it silently.

One caveat worth keeping in view: this project has deliberately said elsewhere that the out-of-process
server design is for crash isolation and a replaceable backend, **not** for licensing reasons. That
remains true. Nothing here relies on the process boundary to launder a licence — the shipped product
contains no GPL code at all, and this is test tooling that is fetched, run, and never shipped.

## How they are obtained

Acquired on demand at pinned versions into `artifacts/foreign-lsp/`. Downloaded archives have their
SHA-256 verified before extraction. Not committed: several megabytes per platform against a repository whose whole
history is a fraction of that, and every version bump would add the same again permanently.

Release and specification-model downloads make up to three attempts for HTTP 5xx responses, timeouts
or dropped connections, with 250 ms and 500 ms backoffs (#3489). The same policy applies to HTTP 618
(`jwt:expired`) from GitHub release downloads (#6025). Other HTTP errors and checksum mismatches do not retry.
Exhausting the attempts leaves the server unavailable and still fails the required-server guards.
npm acquisition continues to use `npm ci`. A lockfile change invalidates the CI cache. The fixture
reuses the local install only when both cached manifests match the repository copies byte for byte.
A change to either manifest triggers a reinstall on the next run. With downloads disabled, a stale
install leaves the JSON server unavailable.

gopls v0.25.0 publishes a Go module tag. The harness checks `go mod download -json` against the
pinned module digest, then runs `go install golang.org/x/tools/gopls@v0.25.0`. The Go checksum database
is enabled, `GOFLAGS=-mod=mod` selects module mode, and `GOTOOLCHAIN=local` requires the installed
toolchain. `GOBIN` stages the executable under `artifacts/foreign-lsp/gopls/v0.25.0/` before the harness
publishes it to the cache for that platform and digest. Go is needed on PATH both to build gopls and
to load the test module. Without Go the gopls tests skip visibly and the required-server guard fails
when `HEXIDE_REQUIRE_FOREIGN_LSP=1`. CI installs Go 1.27.5 with `actions/setup-go` and includes the
toolchain version in the cache key. The BSD-3-Clause server stays in the test cache and out of the MIT
release.

Linux uses musl builds where offered, so one binary runs on any distribution.

The advisory `build-ide (windows-arm, advisory)` job runs on `windows-11-arm` (#3139).
For rumdl, texlab, clangd and ruff, `win-arm64` deliberately selects the existing Windows x64
archive under Windows' emulation, retaining its digest and provenance. The JSON server uses the
Node runtime installed by `actions/setup-node` and the same npm lockfile. gopls builds using the
Arm64 Go toolchain installed by `actions/setup-go`. The leg keeps
`HEXIDE_REQUIRE_FOREIGN_LSP=1`; an unavailable server fails visibly. The leg has run on main
(it passed on 2026-11-07); the Linux asset tests check the pin choices, not emulation.

An archive checksum mismatch deletes the download. A mismatch against the pinned gopls module
digest stops acquisition before the build. Both record the expected and actual digests. The
affected foreign-server tests skip with a checksum-specific reason and an ordinary test in
`RequiredServersTests` fails even when `HEXIDE_REQUIRE_FOREIGN_LSP` is unset. Discovery never
throws for a mismatch (#487).

### Digest provenance is recorded, because it differs

- **rumdl** publishes a checksum file beside each asset. Its digests are taken from those — they attest
  that the bytes are the ones the publisher intended.
- **texlab** publishes none, so its digests were computed here from a download. That pins *what was tested
  against*: it still catches a corrupted transfer, a replaced asset, or an unannounced rebuild under the
  same tag. It does **not** attest provenance. If the release had already been tampered with when it was
  first fetched, the digest records that faithfully.
- **clangd** publishes no checksum file either, so its digests were computed here, with texlab's limits.
- **ruff** releases a `.sha256` beside every asset, so its digests are publisher-attested, as rumdl's are.
- **vscode-json-language-server** has no digest of its own here: `npm ci` installs it from the committed
  lockfile, whose registry-attested integrity hashes npm checks.
- **PowerShell Editor Services** ships one module ZIP for all runner architectures, including Windows
  on Arm. The pin comes from the [release asset's GitHub API metadata](https://api.github.com/repos/PowerShell/PowerShellEditorServices/releases/assets/458036418).
  The fixture verifies that digest before extracting the module into `artifacts/foreign-lsp/`.
  GitHub records it for the bytes the publisher uploaded, so it catches a corrupted transfer or a
  replaced asset, as a checksum file does. It is GitHub's record rather than a checksum the publisher
  published, and the code names it `ReleaseAssetDigest` so the two aren't mistaken for each other.
- **gopls** pins `h1:BF5h3/yaq+++w+mMRlp1Iggdt7sgCRrCIXoWAcgises=` from
  [the Go checksum database record for v0.25.0](https://sum.golang.org/lookup/golang.org/x/tools/gopls@v0.25.0).
  Go verifies the module content against that database and checks dependencies using module checksums.
  The pin attests the module source. The executable is the local Go toolchain's build output.

That distinction is trust-on-first-use versus attestation, and the code names it per server rather than
letting a row of hex imply they are the same thing.

### Environment variables

By default, resolution checks the per-server variable, then PATH, then the pinned download. An explicit
variable remains authoritative even when its file is missing; it does not silently fall back. The JSON
server instead resolves its pinned script and Node after checking its variable.

| Variable | Effect |
|---|---|
| `HEXIDE_MARKDOWN_LSP`, `HEXIDE_LATEX_LSP`, `HEXIDE_JSON_LSP`, `HEXIDE_CPP_LSP`, `HEXIDE_PYTHON_LSP`, `HEXIDE_GO_LSP` | Point at your own build. Checked before automatic acquisition, so an explicit choice is never silently replaced. |
| `HEXIDE_POWERSHELL_LSP` | Point at your own module's `Start-EditorServices.ps1`. Checked before the pinned archive, and an explicit missing script fails resolution. Both sources require `pwsh` on PATH. |
| `HEXIDE_FOREIGN_LSP_NO_PATH=1` | Skip PATH copies of servers, while keeping the per-server variables above first. **CI sets this** so a runner image’s preinstalled server cannot replace a verified pin (#3211). Node, Go and PowerShell are harness runtimes found on PATH. |
| `HEXIDE_FOREIGN_LSP_REPORT` | Write the resolved servers to this file. CI prints it after the tests, even on failure: server name, source (variable, PATH, pinned download or pinned build), executable path and version. The JSON entry also names the script and reads its installed package version. The PowerShell entry reports the script, pinned release if used, and `pwsh` version. A failed version probe is reported as unavailable. |
| `HEXIDE_FOREIGN_LSP_DOWNLOAD=0` | Disable network acquisition. Cached servers remain eligible. An unavailable server skips its protocol tests and fails its required-server guard when enabled. |
| `HEXIDE_REQUIRE_FOREIGN_LSP=1` | Turn "unavailable" into a failure. **CI sets this**, because a silently skipped proof is the failure mode this whole fixture exists to prevent. |

## Bumping a version

Edit the version and digests in `ForeignServerAcquisition.cs`, including the Windows on Arm aliases.
Take each digest from the publisher's own checksum file where one exists, or else from the GitHub release
asset's `digest` field, read from GitHub's API and marked as such — never from a file you downloaded yourself,
which verifies nothing beyond that the download completed. Where neither exists, compute it and leave the
provenance marked as computed here.

For gopls, update the release tag and the module's `h1:` sum together using a checksum-database-verified
`go mod download -json golang.org/x/tools/gopls@<version>`. Check the release's Go version requirement
before updating the CI toolchain pin.
