# The foreign debug adapters the tests drive

HexIDE's real `DapSession`, `DapProcess` and `DapConnection` drive debug adapters written by other
projects. A client agreeing with its usual adapter is insufficient evidence of protocol interoperability;
these tests apply the same principle as the [foreign language servers](foreign-language-servers.md).
These sessions are the first part of [#3302](https://github.com/hexide-io/HexIDE/issues/3302); the generated
[DAP coverage table](dap-client.md#protocol-coverage) is also available.

## Adapters and licences

| Adapter | Pin | Protocol implementation | Licence at the pin |
|---|---|---|---|
| debugpy | 1.8.22 | Python, debugpy's own `debugpy.common.messaging` layer, with PyDev.Debugger for execution | [MIT](https://github.com/microsoft/debugpy/blob/v1.8.22/LICENSE); its [third-party notices](https://github.com/microsoft/debugpy/blob/v1.8.22/src/debugpy/ThirdPartyNotices.txt) include EPL-1.0 PyDev.Debugger, Python licences, Apache-2.0, MIT and BSD notices. |
| netcoredbg | 3.2.0-1092 | C++, Samsung's own VS Code protocol implementation | [MIT](https://github.com/Samsung/netcoredbg/blob/3.2.0-1092/LICENSE). Its release also carries the managed debugging support libraries. |
| Microsoft mock-debug | 0.52.0 at 02e388de | Node, Microsoft's `@vscode/debugadapter` 1.56.0 | [MIT](https://github.com/microsoft/vscode-mock-debug/blob/02e388deba274c8a80598940587d7af07e1a607e/LICENSE.txt), with an “All rights reserved” header. The [third-party notice](https://github.com/microsoft/vscode-mock-debug/blob/02e388deba274c8a80598940587d7af07e1a607e/ThirdPartyNotices.txt) lists DefinitelyTyped under MIT. Lockfile dependency licences are 227 MIT, 39 ISC, 20 BSD-2-Clause, 8 Apache-2.0, 6 BSD-3-Clause, 5 BlueOak-1.0.0, 2 0BSD and 1 Python-2.0, plus one each of `(MIT OR WTFPL)`, `(MIT OR CC0-1.0)` and `(BSD-2-Clause OR MIT OR Apache-2.0)`. The remaining dependency is [querystring 0.2.0](https://registry.npmjs.org/querystring/0.2.0), which records MIT in its registry `licenses` array. |

The linked licence files were read at the exact pins above, including debugpy's bundled notices
and mock-debug's notice (2026-12-03). netcoredbg's pinned third-party licence files were also read:
[libelfin (MIT)](https://github.com/Samsung/netcoredbg/blob/3.2.0-1092/third_party/libelfin/LICENSE),
[nlohmann/json (MIT)](https://github.com/Samsung/netcoredbg/blob/3.2.0-1092/third_party/json/LICENSE.MIT),
[linenoise-ng (BSD and permissive Unicode/wcwidth notices)](https://github.com/Samsung/netcoredbg/blob/3.2.0-1092/third_party/linenoise-ng/LICENSE),
and [Catch2 (Boost Software License)](https://github.com/Samsung/netcoredbg/blob/3.2.0-1092/third_party/catch2/LICENSE.txt).
The three adapters cover independent protocol implementations and run on Linux. All are test-only.
They run unmodified as separate processes across stdio and are downloaded only into the gitignored
`artifacts/foreign-dap/` cache. The same non-distribution and separate-process reasoning recorded for
texlab applies to debugpy's EPL component. `scripts/check-licences.sh` refuses tracked files anywhere
under this cache, including wheels and extracted Python source.

## Acquisition and runtime dependencies

`ForeignAdapterAcquisition.cs` pins the URLs, entry points and SHA-256 digests. debugpy and netcoredbg
use digests **registry-attested at upload**.

- debugpy's portable `py2.py3-none-any.whl`: PyPI computes the SHA-256 when the publisher uploads the wheel and records it in [PyPI's version metadata](https://pypi.org/pypi/debugpy/1.8.22/json).
- netcoredbg's release archives: GitHub computes the SHA-256 when the publisher uploads each asset and records it in the `digest` fields in the [official release API](https://api.github.com/repos/Samsung/netcoredbg/releases/tags/3.2.0-1092).
- mock-debug's source archive uses a **computed-here** SHA-256 because GitHub publishes none.
  The verified archive contains the **lockfile** pin for the 312 dependencies, all with registry
  integrity hashes. The commit carries an npm lockfile while the earlier tag carries a Yarn lockfile.
  [Pinned source archive](https://codeload.github.com/microsoft/vscode-mock-debug/tar.gz/02e388deba274c8a80598940587d7af07e1a607e)

Adapter and DAP schema downloads make up to three attempts for HTTP 5xx responses, timeouts or dropped
connections, with 250 ms and 500 ms backoffs (#3489). The same policy applies to HTTP 618
(`jwt:expired`) from GitHub release downloads (#6025). Other HTTP errors and checksum mismatches do not
retry. Exhausting the attempts still leaves the adapter unavailable.

Downloads use a partial file and are verified before promotion to the cache. Cached archives are
verified again before each test process extracts them, so an interrupted extraction is never trusted.
A mismatch refuses execution and fails an ordinary test even when adapters are optional. Only verified
archives are extracted; fetched code never lives beside tracked source.

CI caches the mock-debug build and the debugpy and netcoredbg archives from `artifacts/foreign-dap`, with a
key based on `ForeignAdapterAcquisition.cs`. The usual run reuses the mock-debug build, and changing an
adapter pin produces a new cache key ([#6266](https://github.com/hexide-io/HexIDE/issues/6266)).

The portable debugpy wheel needs Python 3 on PATH. CI explicitly installs Python **3.14** in both IDE
jobs; Python is a harness dependency, not a HexIDE dependency. No pip install, global package change or
new NuGet package is needed. netcoredbg debugs a small C# program built with the already required .NET
11 SDK and portable PDBs. Linux x64/Arm64, Windows x64
and macOS Arm64 archives are pinned. netcoredbg publishes no Windows Arm64 build, and its x64 build crashes with an
access violation launching an Arm program, so that test skips there and says why (#3548). Windows and macOS execution must be checked by their CI legs;
inspecting an archive's layout on Linux is not execution coverage there.

mock-debug needs Node on PATH (CI installs Node 22). The fixture caches it under
`artifacts/foreign-dap/mock-debug/<commit>/`. In a staging directory it runs
`npm ci --ignore-scripts --no-audit --no-fund`, then `node node_modules/typescript/bin/tsc -p .`.
Disabling lifecycle scripts keeps keytar's native binary download and esbuild's installer out of the build.
The completed tree is promoted only once both commands succeed. The adapter runs as
`node <cache>/extracted/out/debugAdapter.js` over stdio and reads a plain text program.

| Variable | Effect |
|---|---|
| `HEXIDE_FOREIGN_LSP_DOWNLOAD=0` (also `false` or `off`) | Use only cached archives and an existing mock-debug build. Missing adapters skip visibly with a reason. |
| `HEXIDE_REQUIRE_FOREIGN_LSP=1` (also `true` or `yes`) | Ordinary availability tests fail when an adapter or its runtime is unavailable on a supported platform. CI already sets this flag and runs the availability tests independently of session discovery. |

These fixtures always use the pinned adapters, never an unverified PATH copy of an adapter. Python is
located on PATH and checked for a Python 3 version. Successful resolutions and failures are memoized per
test process. Bump a pin by reading the new official licence and notices, recording the new digest and
its provenance, checking the archive layout and rerunning the complete sessions.

## What the sessions assert

`ForeignAdapterTests` launches a tiny real program in each adapter's language. The program initializes
`answer` to 41, stops before incrementing it, then prints 42 and exits. Tests check the verified breakpoint,
its stopped event and thread, stack source and line, and the local's name and value. They continue to
termination and check stdout, then send disconnect. The debugpy and netcoredbg tests check the debuggee's
exit code and expect a disconnect reply. The mock-debug test expects an unanswered disconnect after
termination. All three check for adapter exit code 0, no forced termination and no cleanup failure.

The armed conversation log also checks request order, initialize's coordinate/path conventions,
breakpoint source and line, and disconnect's `terminateDebuggee:true`. It checks successful incoming
responses by `request_seq` and command, and checks that mock-debug's disconnect is abandoned with
no reply, a skipped-text entry and a cleanup note. The tests inspect initialized, stopped, output and terminated events, and
check the exited event for debugpy and netcoredbg. The mock-debug test requires both breakpoint fields
and checks that the adapter sends no exited event.
The tests consume the session update queue and put a deadline around the whole exchange.

For netcoredbg, each session sets `LOG_OUTPUT` to a file in its own folder, preserving the
resolved environment. On any failure the test writes that native log after the DAP conversation,
and includes its last 40 lines and the adapter's stderr tail in the exception message before
removing the folder. Missing or empty logs are identified explicitly. At the pinned version,
`IfFailRet` logs the failing call and HRESULT: a line naming `CreateProcessForLaunch`,
`RegisterForRuntimeStartup` or `ResumeProcess` identifies that failure. The 5 s runtime-startup
wait returns `E_FAIL` without logging a failing call, so no such line points toward that wait;
it does not prove the cause. See [#4509](https://github.com/hexide-io/HexIDE/issues/4509).
`Netcoredbg_runs_a_complete_session` treats a `configurationDone` failure carrying `0x80004005`, with no
`process` event and a log that was read and names no failing call, as that wait running out on a loaded
runner. It says so in the test output and runs the session once more; a second failure reports both
attempts. A retry that then passes would leave no trace in a green run, so it also appends a `::warning`
line to the foreign-server report (`HEXIDE_FOREIGN_LSP_REPORT`), which CI's "Report resolved foreign
servers" step prints on every run; the hit then shows as an annotation on the run and the pull request.
This is a mitigation: the wait is a constant in netcoredbg, so a runner too slow twice still fails.
A real-adapter negative test launches a nonexistent program and requires the native failing-call
line in the resulting exception message.

## Linux findings (2026-11-07)

Both complete sessions passed against the existing client; no product-code accommodation was required.
The fixture uses debugpy's `console:"internalConsole"` to keep execution on the owned stdio session
rather than asking the client to open a terminal. netcoredbg uses `--interpreter=vscode` and a portable
PDB. These are explicit adapter launch settings, not protocol repairs.

The first test assumption did fail: a breakpoint need not be verified in the initial response.
At the pinned versions, the relevant incoming frames were (other fields omitted):

```json
{"command":"setBreakpoints","success":true,"body":{"breakpoints":[{"verified":true,"id":0,"line":2}]}}
```

That is debugpy. netcoredbg instead returns a pending breakpoint and verifies the same ID after loading
the program, before the breakpoint stop:

```json
{"command":"setBreakpoints","success":true,"body":{"breakpoints":[{"id":1,"line":7,"message":"The breakpoint is pending and will be resolved when debugging starts.","verified":false}]}}
{"event":"breakpoint","body":{"reason":"changed","breakpoint":{"id":1,"line":7,"verified":true}}}
```

The tests accept initial verification or a later verification event for the same ID, and still require
the real breakpoint stop, exact source line and local value. They do not convert a pending breakpoint
into a successful result themselves.

For a negative control, an isolated copy of `DapSession.VariablesAsync` was changed to send
`variablesReference:0` instead of the reference returned by scopes. **Both session tests failed**:

```json
{"command":"variables","success":false,"message":"Unable to find thread to evaluate variable reference."}
{"command":"variables","success":false,"message":"Failed command 'variables' : 0x80004005"}
```

The first refusal is debugpy, the second netcoredbg. The normal client was unchanged and both normal
sessions passed. This is mutation evidence, not a claim that either test failed on the original client.
Separately, all three new licence-guard self-tests failed against the original guard (tracked wheel,
Python source and extensionless binary accepted) and passed with the cache guard extended.

With both caches temporarily absent, `HEXIDE_FOREIGN_LSP_DOWNLOAD=0` produced two visible session skips
and two passing optional availability checks. Adding `HEXIDE_REQUIRE_FOREIGN_LSP=1` made those two
availability checks fail; the session tests still skipped. That negative control proves discovery's
skips cannot hide missing adapters in CI. The skips themselves are not interoperability coverage.

A fresh-cache run with adapters required also passed both sessions and all six adapter tests. Replacing
the cached debugpy wheel with corrupt bytes made its ordinary availability check fail even without the
CI-required flag (one failure, one passing netcoredbg availability check); the original archive was
restored afterwards.

## mock-debug findings (2026-12-03)

The adapter at this pin reads the deprecated `lines` array in `setBreakpoints`. Sending only
`breakpoints` returned this response, shown without its sequence fields, and the program ran straight to `terminated`.

```json
{"command":"setBreakpoints","success":true,"body":{"breakpoints":[]}}
```

With `lines: [3]` beside `breakpoints`, the reply verified line 3 with ID 1 and the adapter stopped
there. HexIDE sends both fields at launch and on replacements, including Run To Cursor. The Windows
probe observed lowercase source paths in `stackTrace` and `output`. The stack assertion compares
paths case-insensitively on Windows. Continuing produced a stdout event with `"42\n"` followed by
`terminated`. There was no `exited` event because the adapter runs the text program itself.
[Measurement and client change in #6219](https://github.com/hexide-io/HexIDE/issues/6219)

`disconnect` received no DAP response and wrote the unframed line
`disconnectRequest suspend: undefined, terminate: true` to stdout. The client abandons the unanswered
request after a quiet wait, closes stdin and captures the line. The test checks for exit code 0.
[Disconnect follow-up #6222](https://github.com/hexide-io/HexIDE/issues/6222)

The lockfile pins `@vscode/debugadapter` 1.56.0. The session exercises that version of the library.
