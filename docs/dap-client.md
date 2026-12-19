# DAP client implementation

`HexIDE.Dap` is the byte-stream client foundation for [#696](https://github.com/hexide-io/HexIDE/issues/696).
The IDE can explicitly [launch an external debug session](debug-launch.md) from a JSON configuration and
route its run controls and inspection windows to it. Ordinary interpreter launches remain available when no
external session is active. The wire foundation is [#1160](https://github.com/hexide-io/HexIDE/issues/1160);
process ownership is [#1162](https://github.com/hexide-io/HexIDE/issues/1162), and shared capture is
[#1166](https://github.com/hexide-io/HexIDE/issues/1166). Asynchronous sessions and real-process acceptance
are [#1168](https://github.com/hexide-io/HexIDE/issues/1168).

## Available API

Construct `DapConnection` with readable adapter output and writable adapter input. Successful construction
transfers ownership of both streams. Reading begins immediately; consume `Events` through a single consumer.
A full event queue pauses stream reading, so pressure reaches the adapter's pipe rather than ending the
connection. Keep draining events independently of requests: a response on the same stream can be behind
queued events. The caller supplies any UI dispatch, event handling and session policy.

`RequestAsync(command, arguments, cancellationToken)` sends a DAP request. Arguments are an optional JSON
object. A successful response retains the complete JSON message; a failed response raises
`DapRequestException`, whose `Response` retains the adapter message and structured error body. Unknown
capability and extension fields are preserved. No capability is automatically advertised or negotiated.

The client uses DAP `seq`, `type`, `command`, `arguments`, `request_seq`, `success`, `event` and `body` fields.
It does not use JSON-RPC's `id`, `method` or `params`. Content-Length counts UTF-8 bytes, and writes are
serialized so concurrent requests do not interleave their frames. Replies may arrive out of order.

All reverse requests currently receive an explicit unsuccessful response. Do not advertise reverse-request
capabilities such as `supportsRunInTerminalRequest` until a host implementation is added.

## Lifetime and limits

Defaults in `DapConnectionOptions`:

| Limit | Default |
|---|---|
| Message body | 16 MiB |
| Header | 8 KiB |
| Pending requests | 256 |
| Queued events | 256 |
| Request deadline, including writer wait | 30 seconds |

The limits are configurable per connection. A full event queue pauses stream reading until its consumer
makes room. Consumers must drain output events as well as debugger state events, independently of pending
responses on the same stream. The pending-request limit refuses additional work without closing a healthy
connection.

Timeout/cancellation ends the local request wait; it does not undo remote execution. There is no retry or
automatic DAP cancel request. A late response to an abandoned request is ignored. Cancellation or failure
during writing closes the connection, since the peer may have received only part of a frame.

The reader accepts LF and CRLF header lines. Only CRLF CRLF ends the header block. Lines other than
`Content-Length` count toward the header limit and go into the capture as one note per block, with
their original line endings retained when armed. A completed block
still needs a valid `Content-Length`. EOF after only complete skipped lines is an end between frames.

EOF, malformed messages and connection disposal settle pending requests. Disposal fails requests with
`IOException`, including an in-flight write whose disposed stream throws `ObjectDisposedException`.
`Completion` returns the first closure exception, or null after intentional disposal. The event stream also
completes with the failure.
Dispose the connection even after input ends. Streams must support cancellation or unblock when disposed.

## Owning an adapter process

`DapProcess.Start(new DapProcessOptions(executable) { Arguments = [...], WorkingDirectory = ... })` launches
the given executable directly and returns an owner exposing `Connection`, `ProcessId` and `Completion`.
Arguments are individual strings, with no shell expansion. `Environment` overrides inherited variables;
a null value removes one. No executable discovery or managed-host fallback occurs: to launch a managed
assembly, choose the runtime host explicitly and pass the assembly path as its first argument.

Stderr drains continuously in chunks, even without newlines. `StandardErrorTail` retains the latest 16 Ki
characters by default, configurable through `StandardErrorTailCharacters`; `DroppedStandardErrorCharacters`
reports truncation. Stderr is never fed into the DAP frame reader.

Send any desired DAP `disconnect` request before disposal. Disposal itself closes the connection and stdin,
waits for process exit, then kills the still-live adapter's process tree if necessary. Protocol failure also
triggers cleanup automatically. `ShutdownTimeout` defaults to two seconds **per cleanup stage**, rather than
one total shutdown deadline. Concurrent disposals await the same completion task.

`Completion` returns `DapProcessResult`: the exit code, whether termination was forced, the connection failure,
any cleanup failure, the stderr tail and discarded-character count. Inspect it even after disposing. Process
exit first allows buffered protocol input to drain, with a timeout for inherited pipes that never reach EOF.
Tree termination is best effort through the operating system: it cannot contain descendants that detached
or survived a parent that already exited. It is not a process-group/job-object sandbox.

The process API does not send initialize/launch, select a backend, or register an IDE connection row. Its
diagnostics are available to callers and can feed the shared capture described below.

## Protocol capture

Create `new DapCapture(conversationLog, connectionId)` with a distinct id per session. Pass it as the optional
`capture` argument to `DapConnection`, or set `DapProcessOptions.Capture` to capture both process diagnostics
and wire traffic. The caller owns the log. The IDE session host supplies the application's shared log
and registers the latest external session in Language & Debug Servers with a distinct DAP identity.

The existing inspector, queries and exports can consume the resulting records. DAP events appear as the
shared model's Notification kind, with their event name as the method label. Requests and responses pair by
direction and seq/request_seq; failed responses mark the exchange failed. Cancelled or abandoned local waits
end their records, while late responses remain separately visible. Outbound rows explicitly record a write
attempt, not proof of delivery, and failed writes carry a connection diagnostic.

Retained bodies are the original UTF-8 JSON, including whitespace and extension fields. The shared log's
arming, truncation and budgets apply. Unarmed, a session keeps only its handshake's bodies: `initialize`, the
reply and the adapter's `initialized` event. `launch` and `attach`, which carry the program's path, arguments
and environment, keep only their envelopes, as do events and notes (#7066). Queue overflow drops capture entries and
increments its loss counter without blocking DAP. Stderr is captured in bounded chunks; process lifecycle
does not record executable arguments or environment values.

Raw local inspection preserves paths. Pseudonymised exports rewrite complete JSON `path` string fields,
including plain DAP source paths, through the existing path policy. URI paths retain the existing URI rule.

**A launch configuration is replaced value by value** (#7118), as a language server's configured settings
are (#7114). The `launch` request's `arguments` are the object the user wrote in a launch file, where an
adapter's `env`, `args` or a token sits. In an export, the inspector's copy and a redacted fetch, each string
or number under them is replaced whole by a pseudonym, the same one wherever that value appears. The keys, the
nesting, `true`, `false` and `null` are kept, so a reader can still see which fields were set; the rest of the
message is the bytes that crossed the wire. A `launch` the frame limit cut short is withheld, since the text
rule alone would let a value through. The same rule covers `attach` and `restart`, and the adapter's
`runInTerminal` and `startDebugging`, which carry the same configuration by specification; HexIDE sends only
`launch` today and advertises neither reverse request.

- **No field is exempt, DAP's own included.** `noDebug` survives because it is a boolean. `program` and `cwd`
  become whole-value names, so they no longer line up with the per-segment names a source path gets in later
  frames. A reader loses that alignment; an exempted field would have been one more place a secret could sit.
- **The rows are keyed on the command alone.** A language server's message has `params` and no top-level
  `arguments`, so one that happens to be called `launch` has nothing found in it and keeps its bytes.

This does not anonymise evaluated values, expressions, source text or free-form output/diagnostics, nor a
value the adapter echoes back in them; review those before sharing, as with other protocol captures.

## Asynchronous sessions

`DapSession.Start(processOptions)` owns the adapter process; `new DapSession(connection)` owns an existing
connection. Do not consume that connection's events or send commands independently once transferred.
The session has a single launch and cannot be restarted. Dispose it and create a new one for another run.

`LaunchAsync(adapterId, arguments, breakpoints, token)` sends initialize with one-based coordinates and
native paths, starts launch, waits for initialized, replaces each supplied source's breakpoints, selects
advertised default exception filters, and sends configurationDone only when supported. It awaits the launch
response **after** configuration, since adapters may defer that response. During every configuration
request it also watches for launch failure: a refusal immediately faults startup with the adapter
message, releases ownership, and prevents further configuration requests (#4160). An early successful
launch response does not skip or reorder configuration. Initialized may arrive before the
initialize response. All startup work shares a 60-second deadline (configurable for a supplied connection),
in addition to the wire request limits. Failed/cancelled startup releases the owned connection/process.
The returned breakpoint responses retain verified flags, relocated lines and adapter messages.
Every `setBreakpoints` request also sends the ordered line numbers in the legacy `lines` field,
including a Run To Cursor target. Some adapters read that field to set breakpoints.
[Microsoft mock-debug findings](foreign-debug-adapters.md#mock-debug-findings-2026-12-03)

Consume the bounded `Updates` channel from one background reader that never awaits a DAP response before
reading its next update. Each update carries a snapshot and, where applicable, the original event, including
output and extension fields. A full queue waits for room, backpressuring the connection's bounded event queue
and then the adapter's pipe. Floods slow the adapter without dropping output or faulting the session. The IDE
drains waiting updates in batches, applies them in order in one UI dispatch, and joins consecutive output
texts into one output notification. Inspection and Run To Cursor restoration run independently of the reader.
`Completion` means the event reader and owned cleanup have finished. `ProcessCompletion`, available for process-backed sessions,
retains exit code, forced termination and stderr/cleanup diagnostics. A program's terminated event sets
Ended but does not imply the adapter process exited: call `DisconnectAsync` to send disconnect with
terminateDebuggee and then dispose. Plain disposal is the bounded fallback, not a protocol disconnect.

`DisconnectAsync` awaits the reply while its consumer continues reading updates. `DisconnectReplyTimeout`
defaults to 1 second of quiet, measured from the request's send or the last incoming frame, whichever is
later. The connection's request deadline also bounds the wait. If either expires, the request is abandoned
and stdin closes through the usual drain and cleanup path. The capture and IDE log record a note and say
whether a `terminated` event had confirmed the debuggee's end. The slowest reply measured on Windows x64
was netcoredbg's, 33 ms while stopped at a breakpoint.
[Disconnect reply measurements in #6222](https://github.com/hexide-io/HexIDE/issues/6222#issuecomment-7367924859)

`DisconnectOutcome` reports `Answered` for a reply, including a refusal, or `UnansweredAfterTermination` or
`UnansweredBeforeTermination` when the reply wait expires. It stays null if no disconnect was sent or the
caller cancels or the connection closes before a reply. `DapSessionTests.Terminated_during_disconnect_keeps_stdin_open_until_the_response`
holds the reply and observes stdin EOF only after the reply.

For an adapter process, the reply doesn't end what it writes. debugpy answers `disconnect` and then sends a
`debugpySockets` event. So `DisconnectAsync` waits for 250 ms without an incoming message (restarted by each message, capped by
`ShutdownTimeout`, and ended early by stdout EOF), then closes stdin and goes on reading the adapter's stdout
until the adapter closes it, for at most `ShutdownTimeout`, before disposal closes the rest. It used to close stdout
on the reply too, and when that won the race, debugpy's late write failed with a broken pipe and it exited 1 (#3894).
The quiet window mitigates debugpy's race when stdin ends between its reply and trailing event (#4580);
there is no DAP signal for "done writing", and measured debugpy 1.8.22 waits for stdin EOF before ending stdout
([measurement](https://github.com/hexide-io/HexIDE/issues/4580)).
`DapProcessTests.Disconnect_reads_what_the_adapter_writes_after_its_reply` checks that an event written 300 ms after
the reply still reaches the capture. A session over a bare connection closes on the reply as before, since its
stream may never end.

Stopped snapshots carry a session-specific `DapStop`. Pass it to Threads/StackTrace/Scopes/VariablesAsync.
The raw response retains thread/frame IDs (including frame zero), source paths/references, variable
references and unknown fields. Reads reject a stop that expired before or during the request. Call
`IsCurrent(stop)` again **when applying a result on the UI thread**: a stop can expire after a method returns.
The library never dispatches UI work. This first session models one globally stopped program; per-thread
running state and partial-thread resumes are not implemented.

`ResumeAsync` accepts continue, next, stepIn or stepOut. It invalidates inspection before sending and never
overwrites a later stopped event on receipt of its response. A definitive refusal restores a fresh stop;
timeout/cancellation is uncertain and ends the session rather than claiming it is still paused. `PauseAsync`
requests a break while running; only a stopped event confirms it. Capabilities retain the initialize response.
`SetNextStatementAsync(stop, path, line, threadId)` requires `supportsGotoTargetsRequest`, queries
`gotoTargets` and resumes with `goto` using the first returned target. Empty targets and adapter refusals
retain stopped inspection; a successful move takes its location from the next stopped event.
`EvaluateAsync(stop, frameId, expression)` sends adapter-specific Immediate syntax with `context: repl`.
Frame zero is valid. The raw result preserves type, variable reference and extension fields. The stop is
validated before and after the request; callers must also validate their selected-frame identity before
presenting the result. REPL evaluation has no optional capability flag and can have side effects. A failed
or timed-out request is never retried. The IDE displays result text/errors and refreshes selected-frame locals.
MCP `evaluate` returns output delivered during that evaluation followed by the response result, and
reports an adapter refusal as `success: false` with its message in `error` (#4323). Output already read
is awaited through a local delivery barrier in the connection event and session update queues, acknowledged
after earlier updates in the same UI batch. The barrier waits for room in a full event queue and follows
the session publication chain; session shutdown cancels the wait. The update reader only acknowledges
delivery; it never waits for a DAP response.
The Immediate window receives output events separately, so it still prints each event only once.
`EvaluateWatchAsync(stop, frameId, expression)` uses `context: watch` and preserves result text, type and
variable references. The Watches window owns a separate external list for the IDE session and discards
replies superseded by frame/stop changes or edits. Watch requests do not refresh Locals recursively.
`EvaluateHoverAsync(stop, frameId, expression)` uses `context: hover` only when
`supportsEvaluateForHovers` is explicitly true. Editor identifier tips use the selected frame, suppress
adapter refusals and discard pending/displayed values whenever the inspection or pointer changes.
`SetBreakpointsAsync(path, lines)` replaces one source's complete set while running or stopped; an empty
array clears it. This operation is session-scoped rather than stop-scoped. The IDE serializes/coalesces
replacements per source, separates requested and resolved lines, and applies matching breakpoint events.
Verification appears in the editor gutter; source edits remain session-only. Dynamic capability changes
remain a future session operation.

## Protocol coverage

The table below is generated from Microsoft's
[`debugAdapterProtocol.json`](https://github.com/microsoft/debug-adapter-protocol/blob/d2387e875a1ec4c2ed9964edea22617c81651cc0/debugAdapterProtocol.json),
pinned to commit `d2387e875a1ec4c2ed9964edea22617c81651cc0` (#3302).
Its SHA-256 is `5dc16664b5cd7a08a769c14dc19be900dc4c3e7d227cd922583780d25480877a`,
**computed here**, not publisher-attested. The pinned
[`License.txt`](https://github.com/microsoft/debug-adapter-protocol/blob/d2387e875a1ec4c2ed9964edea22617c81651cc0/License.txt)
states documentation is CC BY 3.0 US and code is MIT; it also includes CC BY 4.0 legal text.
The schema is a test fixture fetched into gitignored `artifacts/dap-schema/`, never a release asset.
The table uses protocol names and implementation facts, without reproducing schema descriptions.

✅ means a named request is sent by `DapSession`, or an event has specific handling in `DapSession`
or `ExternalDebugService`. This is command/event coverage, not a claim that every optional argument,
capability or multi-thread behavior is implemented. ○ means no such implementation. The generic
`DapConnection.RequestAsync` API and forwarding/capturing arbitrary events do not count as feature support.
All reverse requests are rejected. → is client to adapter; ← is adapter to client. The schema identifies
reverse requests in their descriptions; other requests travel to the adapter and events to the client.

`DapProtocolCoverageDocTests` compares the entire generated block against the schema and source code,
including support marks and headline counts. Do not hand-edit the table. To regenerate it:

```sh
HEXIDE_UPDATE_DAP_COVERAGE=1 dotnet test --project IDE/HexIDE.Tests/HexIDE.Tests.csproj -- --filter-method '*CoverageMatchesSchemaAndClientCode'
```

The schema downloads on demand and every copy, including an override, must match the pinned digest.
`HEXIDE_DAP_SCHEMA` selects a local copy; `HEXIDE_FOREIGN_LSP_DOWNLOAD=0` disables downloading.
Unavailable schemas skip the table check visibly; `HEXIDE_REQUIRE_FOREIGN_LSP=1` (also `true` or `yes`)
makes an ordinary availability test fail instead. A corrupt schema fails even outside CI.

<!-- BEGIN GENERATED DAP COVERAGE -->
The pinned schema defines **62 messages**. HexIDE implements 27 of the 62 at the command/event level.

| Support | Message | Kind | Direction |
|---|---|---|---|
| ✅ | `breakpoint` | event | ← |
| ○ | `capabilities` | event | ← |
| ✅ | `continued` | event | ← |
| ○ | `exited` | event | ← |
| ✅ | `initialized` | event | ← |
| ✅ | `invalidated` | event | ← |
| ○ | `loadedSource` | event | ← |
| ○ | `memory` | event | ← |
| ○ | `module` | event | ← |
| ✅ | `output` | event | ← |
| ○ | `process` | event | ← |
| ○ | `progressEnd` | event | ← |
| ○ | `progressStart` | event | ← |
| ○ | `progressUpdate` | event | ← |
| ✅ | `stopped` | event | ← |
| ✅ | `terminated` | event | ← |
| ○ | `thread` | event | ← |
| ○ | `attach` | request | → |
| ○ | `breakpointLocations` | request | → |
| ○ | `cancel` | request | → |
| ○ | `completions` | request | → |
| ✅ | `configurationDone` | request | → |
| ✅ | `continue` | request | → |
| ○ | `dataBreakpointInfo` | request | → |
| ○ | `disassemble` | request | → |
| ✅ | `disconnect` | request | → |
| ✅ | `evaluate` | request | → |
| ✅ | `exceptionInfo` | request | → |
| ✅ | `goto` | request | → |
| ✅ | `gotoTargets` | request | → |
| ✅ | `initialize` | request | → |
| ✅ | `launch` | request | → |
| ○ | `loadedSources` | request | → |
| ○ | `locations` | request | → |
| ○ | `modules` | request | → |
| ✅ | `next` | request | → |
| ✅ | `pause` | request | → |
| ○ | `readMemory` | request | → |
| ○ | `restart` | request | → |
| ○ | `restartFrame` | request | → |
| ○ | `reverseContinue` | request | → |
| ✅ | `scopes` | request | → |
| ✅ | `setBreakpoints` | request | → |
| ○ | `setDataBreakpoints` | request | → |
| ✅ | `setExceptionBreakpoints` | request | → |
| ○ | `setExpression` | request | → |
| ○ | `setFunctionBreakpoints` | request | → |
| ○ | `setInstructionBreakpoints` | request | → |
| ○ | `setVariable` | request | → |
| ○ | `source` | request | → |
| ✅ | `stackTrace` | request | → |
| ○ | `stepBack` | request | → |
| ✅ | `stepIn` | request | → |
| ○ | `stepInTargets` | request | → |
| ✅ | `stepOut` | request | → |
| ✅ | `terminate` | request | → |
| ○ | `terminateThreads` | request | → |
| ✅ | `threads` | request | → |
| ✅ | `variables` | request | → |
| ○ | `writeMemory` | request | → |
| ○ | `runInTerminal` | reverse request | ← |
| ○ | `startDebugging` | reverse request | ← |
<!-- END GENERATED DAP COVERAGE -->

## Verification

`HexIDE.Tests/DebugAdapter/DapConnectionTests.cs` provides an independent peer that reads and writes literal
DAP wire frames over pipes. It checks envelopes, UTF-8 framing, fragmentation, response correlation, error
preservation, reverse requests, bounds, late replies, EOF, disposal and cancellation during/around writes.
`DapProcessTests` launches the independent `HexIDE.Dap.TestAdapter` fixture and checks launch parameters,
stderr pressure, exit codes, final responses, pending requests and process-tree cleanup.
`DapCaptureTests` checks correlation, exact bodies, retention, local outcomes, capture overflow, process
diagnostics and path pseudonymisation through the shared exporter.
`LaunchConfigurationRedactionTests` sends a `launch` through the same writer and checks that an export and a
redacted fetch carry none of its values, and that one cut short is withheld (#7118).
`DapSessionTests` checks handshake ordering, capability gating, breakpoint replies, stale inspections,
fast stops, refused/cancelled resumes, startup deadlines, terminal state, output floods, ordered backpressure and disposal while
queues are full.

```text
dotnet test --project IDE/HexIDE.Tests/HexIDE.Tests.csproj -- --filter-class "*DapConnectionTests"
dotnet test --project IDE/HexIDE.Tests/HexIDE.Tests.csproj -- --filter-class "*DapProcessTests"
```

Launch-file breakpoint entries accept `condition`, `hitCondition` and `logMessage` strings (#4143).
Each is sent only with the corresponding adapter capability; unsupported fields are omitted with one
localized notice per field per session, keeping the breakpoint. Launch conditions take precedence over
gutter conditions. `ExternalDebugServiceTests` captures the requests to `HexIDE.Dap.TestAdapter` and checks
initial/live wire fields, capability omissions, notice lifetime, Run To Cursor preservation and removal.
See [external debug sessions](debug-launch.md) for the launch format.

The opt-in [real adapter smoke](dap-adapter-smoke.md) launches a separately installed adapter and its real
components. It is not downloaded or run by ordinary CI; the smoke executable is built with the IDE solution.

## Remaining work

- Rich launch settings UI and workspace preparation, including any VB6 project conversion.
- Multi-thread inspection.
- Command-specific MCP inspection and gutter editing for hit conditions and log messages.
- External break-condition watches, dynamic capabilities and further capability-dependent UI.
- Automated acquisition and cross-platform real-adapter acceptance in CI.
- An add-in contributing a debug adapter, [#891](https://github.com/hexide-io/HexIDE/issues/891). An add-in can already
  contribute a launch ([debug-launch.md](debug-launch.md#a-launch-an-add-in-contributes)).

Protocol reference: [Debug Adapter Protocol specification](https://microsoft.github.io/debug-adapter-protocol/specification).

MCP run control follows the menu routes for `step_into` (`stepIn`), `step_over` (`next`),
`step_out` (`stepOut`), `continue_program` (`continue`) and `break_program` (`pause`). Replies
wait up to two seconds for the new stopped stack, report its top source frame or running/ended,
and preserve the adapter's refusal message. `set_next_statement` resolves a saved module to its
source path for the capability-gated `gotoTargets`/`goto` route. In a stopped external session,
`run_to_cursor` adds a temporary breakpoint to the saved source's user set, keeping conditions,
and continues only if the adapter verifies the exact target line. The next stop (including a user
breakpoint or exception first), End or a failure restores the user set, and an ended session takes
the temporary line with it. Replies report the
actual stop and identify a stop before the cursor target (#4045; live check pending).
