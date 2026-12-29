# HexIDE as an LSP client — what it speaks

This document describes the protocol HexIDE speaks, **independently of who answers**. It applies equally to
the bundled VB6 server and to any server you attach yourself.

Its companion, [`lsp-server-features.md`](./lsp-server-features.md), describes what the *bundled VB6 server*
analyses. The two used to be one document, and conflating them hid a real distinction: what the client can
consume is bounded by the LSP specification, while what the bundled server can produce is bounded by
HexIDE's CST-not-AST limit. Those bounds are different, and a feature can be perfectly reasonable on one
side of the seam and forbidden on the other.

An unrecognised `pipeRole` on a pipe entry is reported as a configuration problem; the entry remains
registered with the `connect` fallback.

Invalid JSON escapes in the server configuration remain errors, with guidance to use forward slashes or
doubled backslashes. Escaped control characters in path-bearing fields produce a warning showing the
likely intended path, including the index for array arguments and the variable name for environment values,
without changing the value; see [Windows path syntax](language-servers.md#a-worked-example).

For *configuring* a server, see [`language-servers.md`](./language-servers.md). For the third-party servers
the test suite drives, see [`foreign-language-servers.md`](./foreign-language-servers.md).
For the separate DAP client’s independent session checks, see [foreign debug adapters](foreign-debug-adapters.md).
Launch-file breakpoint options and their DAP capability gating are described in [external debug sessions](debug-launch.md) (#4143); they do not change the LSP client contract.
A pinned foreign-server download with a checksum mismatch fails an ordinary guard test even outside CI;
the affected protocol tests skip visibly with a checksum-specific reason (#487).

LSP positions use the editor's CR, LF and CRLF line boundaries. U+2028, U+2029 and U+0085
remain within a line, and the full document text is sent unchanged. `LineSeparatorPositionTests`
pins the editor model, outgoing definition positions and incoming prepare-rename ranges through the
rename prompt ([#5287](https://github.com/hexide-io/HexIDE/issues/5287)).

Signature help accepts parameter labels as strings or UTF-16 offset pairs into the signature label.
The popup bolds the active parameter range without changing the signature label or its optional-parameter
brackets ([#2632](https://github.com/hexide-io/HexIDE/issues/2632)), and uses its text for parameter documentation. String labels
retain their existing first-match highlighting. An offset outside the signature has no highlight.
If deferred result deserialization fails, the protocol inspector marks the exchange Failed with an
“answer dropped” detail and retains any captured reply body (#2186).

---

Linked editing (`textDocument/linkedEditingRange`, #5015) is opt-in through Options → Editor → General.
It defaults to off; profiles may set `linkedEditing`. The client declares it without dynamic registration and asks only a server whose `initialize` result offers
`linkedEditingRangeProvider`. It
requests ranges after a 500 ms caret/edit debounce and a document flush, and mirrors only identical, validated ranges supplied
by the server. Escape, leaving the ranges, an outside change or a failed `wordPattern` ends the link.
Each mirrored edit is one undo step. The separate carried-file editor does not use this code-window path.

## Document links

HexIDE caches capable servers' `textDocument/documentLink` answers per document version,
including carried files, and invalidates them on analysis refresh or connection changes. Hold the platform's
command modifier (Ctrl, or ⌘ on Mac) over a returned range to underline it, show its tooltip
(or target), and use a hand cursor. Command-click follows without moving the source caret.
Loaded project members and carried files open through the `window/showDocument` navigation
path; `#L<n>` and `#<n>` fragments select a one-based target line, and `,<column>` after either a
one-based column, as vscode-json-language-server writes a `$ref`'s. Other targets go through
the unchanged external-document policy: http, https and mailto ask every time; other schemes,
including unloaded file URIs, are refused. A status message identifies a target not open in
HexIDE. Links without targets do nothing; `documentLink/resolve` remains unsupported ([#7559](https://github.com/hexide-io/HexIDE/issues/7559)).

## The design claim this document is accountable to

> The backend is replaceable. Any conformant language server should work, and where one does not, that is a
> defect in this client.

That claim is only worth as much as its evidence. HexIDE's client and HexIDE's server were written by the
same hand, so their agreeing with each other proves nothing about the specification — three defects hid in
exactly that gap until a server nobody here had written was pointed at the client. The suite therefore
drives foreign servers across several LSP frameworks, including `vscode-languageserver-node`, the
library the specification is written around, and gopls on Go's own JSON-RPC stack.

The bundled-server tests in `HexIDE.Tests` skip when the executable is missing or more than a minute
older than a C# or `.g4` grammar file under `LspServer/HexIDE.VbLspServer`, excluding `bin/` and `obj/`.
Editing the server test project does not make that executable stale. Rebuild with
`cd LspServer && dotnet build HexIDE.VbLspServer/`; `HEXIDE_REQUIRE_FOREIGN_LSP=1` makes a missing or
stale bundled server fail rather than skip.

---

## Subprocess launch configuration

Subprocess launch configuration accepts `arguments` as a legacy command-line string or an argv array,
forwarded through `ProcessStartInfo.ArgumentList`. An optional `environment` map overrides individual
inherited variables. Both apply to stdio and launched pipe servers; pipe placeholders expand per argument.
Processes have no shell or tty. See [the configuration guide](language-servers.md).

## The wire contract

Optional members whose LSP 3.17 types exclude null are omitted when unset, including formatting's
`trimTrailingWhitespace` and initialize's `capabilities.textDocument.foldingRange` (#2668).
This is a per-property rule: initialize's `processId`, `rootUri` and `workspaceFolders` still allow
explicit null, as do opaque `LSPAny` values. `OptionalMembersWireShapeTests` reads framed JSON through
the production formatter and source-generated context to guard absence and preserve explicit values.

**Sent by the client:**

| Phase | Methods |
|---|---|
| Lifecycle | `initialize`, `initialized`, `shutdown`, `exit` |
| Document sync | `textDocument/didOpen`, `didChange`, `didClose`, `didSave` |
| Language requests | `hover`, `documentSymbol`, `foldingRange`, `completion`, `signatureHelp`, `definition`, `declaration`, `implementation`, `typeDefinition`, `references`, `documentHighlight`, `prepareRename`, `rename`, `formatting`, `rangeFormatting`, `codeLens`, `codeAction`, `diagnostic`, `inlayHint`, `inlineValue`, `semanticTokens/full`, `semanticTokens/full/delta`, `selectionRange`, `prepareCallHierarchy`, `prepareTypeHierarchy` |
| Completion resolve | `completionItem/resolve` |
| Actions | `codeLens/resolve`, `codeAction/resolve`, `callHierarchy/incomingCalls`, `callHierarchy/outgoingCalls`, `typeHierarchy/subtypes`, `typeHierarchy/supertypes`, `workspace/executeCommand` — see *Commands and lenses* |
| Workspace | `workspace/symbol`, `didChangeWorkspaceFolders`, `didChangeConfiguration`, `didCreateFiles`, `didRenameFiles`, `didDeleteFiles` |
| Protocol | `$/setTrace`, `$/cancelRequest` |
| Custom | None of its own since #6215: `vb/builtinSymbols` is sent by the Basic provider. See *Custom methods* |

Initialize declares `textDocument.completion` with all 25 LSP completion kinds, `preselectSupport: true`,
`documentationFormat: ["plaintext"]`, `snippetSupport: true`, `insertReplaceSupport: true`,
`insertTextModeSupport` with modes 1 and 2, and default `insertTextMode: 1` (`asIs`). List item defaults advertise only `insertTextMode`.
Completion resolve advertises `resolveSupport.properties: ["documentation", "detail"]`. Commit
characters, context and other list item defaults are not advertised.
This follows the [LSP 3.17 completion capability contract](https://microsoft.github.io/language-server-protocol/specifications/lsp/3.17/specification/#completionClientCapabilities).
Items from all servers are ordered by `sortText ?? label`, ordinal, but for the VB6 code window where no item has a `sortText`: there by label as in a dictionary, ignoring case, as VB6's list is (#9087). Matching uses `filterText ?? label`,
while the displayed label and insertion fallback remain the label. The full list stays visible. Matching
ignores case and prefers a whole-word match over a prefix match. Within each, a preselected item comes first,
followed by list order. An empty or unmatched word leaves no item selected. In the VB6 code window, a list
opened by typing a letter keeps the match as the Tab target with no selection. VB6 SP6 opens no list for
a bare word, so this keeps ordinary typing on Space and Enter while still offering suggestions.
The first Down or Up selects that match, as VB6's first Down selects its outlined item (#3056).
A list opened by typing a letter closes when the word is whole and its item would change nothing, in the code window and in a carried file, and Esc or a move out of
the word also stops one that hasn't been answered yet (#8317). In the code window case doesn't count for that. In a carried file it does, and the item spelt like the
word is matched first. An item is matched against all that its own `textEdit` range covers up to the end of the word, so `background-c` finds the CSS server's
`background-color`, and `"ver` the JSON server's `"version"`. A snippet whose text is the word itself has no fields, and counts as a plain item: the JSON server marks all
of its items as snippets. A letter opens no list, and closes the one it opened, where no item fits the word: in the code window one that begins with it, in a carried file
one that has its letters in that order. Nor does it beside a name being made up, as after `Dim` or in the lines of a `Type`, which the language's own helper tells (`LanguageEditing.NewNames`,
#8707). Complete Word and the server's trigger characters open the whole list wherever they did.
Trigger-character and Complete Word lists select matches. VB6 was measured for
[#3613](https://github.com/hexide-io/HexIDE/issues/3613).

Enter accepts a selected item then commits a new line. Space accepts then types a space. With no selection,
those keys close the list and type through. Tab accepts the selected item, the unselected match if present,
or the first item, replacing the whole word. Escape closes the list. Complete Word inserts a unique prefix
match immediately (#3056). Descriptions show detail alongside string or MarkupContent documentation,
rendered as plain text (including markdown
source until a markdown renderer is available). Kind glyphs reuse the Object Browser's member and class
glyphs; kinds without a counterpart have none.

Selecting an item sends `completionItem/resolve` only to the server that supplied it, and only when
that server advertises `completionProvider.resolveProvider: true`. The request preserves the item's
opaque `data`. Only returned detail and documentation update the tooltip. Each item is requested at
most once per list. Moving the selection or closing the list cancels the pending request, and accepting
an item uses the insertion supplied in the list without waiting for resolve ([#5445](https://github.com/hexide-io/HexIDE/issues/5445)).

The VB code editor suppresses completion in comments and string literals, independently of the server
(#3577). It also dismisses an existing list before accepting a key there and checks late replies against
the current caret context. A caret immediately after `Rem` remains in code until a following delimiter
has been typed; a member such as `x.Rem` is not a comment. Space in ordinary code keeps its completion behaviour.

The editor applies a completion's `textEdit` in preference to `insertText` or `label`; without
a `textEdit`, it replaces the completion segment. An insert/replace edit applies its `insert` range,
keeping the suffix after that range. A server's ranges are for the position it was asked at, and the
code window asks at the word start, so the word typed before the caret lies after a range that stops
there. A main range on the caret's line that starts at or before the request position and ends between
it and the caret is therefore taken on to the caret, so the item replaces what was typed instead of
going in front of it (#4189); any other range is applied as sent. `additionalTextEdits` use the same original
document coordinates and commit with the main edit as one undo step. The caret follows the main
insertion, including shifts from earlier edits. Invalid, overlapping or protected edit sets are
refused in full. The editor expands numbered snippet tabstops (`$1`, `${1}`), defaults
(`${1:Item}`), repeated linked placeholders, choices (`${1|one,two|}`), escaped `$`, `}` and
backslashes, nested placeholders (`${1:Dim ${2:x}}`), and final `$0`.
Editing an inner field updates linked copies of its enclosing field. Replacing an outer field retires
its consumed nested stops and copies, while navigation continues to the remaining fields.
A surviving linked occurrence becomes editable if its earlier copy was retired. Edits confined to a
child, or deletions beside an empty child, keep that child. Touching fields keep independent boundaries,
including empty linked copies.
Tab visits positive stops in numeric order, Shift+Tab goes back, and Tab after the last stop
finishes at `$0` (or the insertion end); Escape ends linking. Multiline whitespace remains as sent
under `asIs` (the default). An item requesting `adjustIndentation` (mode 2), directly or through
`CompletionList.itemDefaults`, prefixes each later line with the caret line’s leading whitespace up to the caret,
keeping that line’s own indentation. Tabs and spaces in both prefixes are preserved exactly.
An explicit item mode overrides the list default. Snippet stops follow the adjusted text; additional
edits remain literal. Indentation adjustment applies to snippet text before variable resolution;
multiline variable values retain their original whitespace.
Unsupported or malformed snippet syntax refuses the whole completion before applying additional edits.
Numbered field values are cached during expansion; rendered text over 1 MiB (1,048,576 UTF-16
code units) also refuses the item, bounding repeated nested defaults.
Choice placeholders offer their values in the completion picker; selecting a value updates linked
occurrences. Choice pickers also appear under their editor in automation dumps and snapshots,
with each choice named by its text. Enter accepts a choice without a line break and keeps snippet navigation active (#3056). Commas and pipes can be escaped within choices.
After typing in a placeholder, Tab advances when no completion list is open. With a completion
list open, Tab accepts its selected item, following the editor's ordinary completion rule;
close that list before using Tab to navigate the snippet.
Snippet variables use the original selection, caret line/word, zero/one-based line numbers, and
file URI for the nine `TM_*` variables listed in LSP 3.17. An unset variable uses its default (which
can contain placeholders), or empty text. Unknown names without defaults become editable placeholders after
numbered stops. A leading dot alone does not count as a filename extension (`.gitignore` keeps its
whole name in `TM_FILENAME_BASE`). A `$` that begins no expression is literal text; an unterminated
`${…` still refuses the item. Unsaved documents have no file path, so their file variables use defaults or empty text.
Variable transforms remain unsupported and refuse the entire item, even inside an unused default.
`CompletionForeignTests` requests a function completion from clangd and checks the inserted argument,
editable stop, and final caret (#3483).

Completion replies accept `CompletionItem[]`, `CompletionList`, or `null` (#2204). Bare arrays
are normalized to a complete list (`isIncomplete: false`); list objects retain their supplied flag.
The editor receives the items from either shape; it does not currently use `isIncomplete`.
Malformed replies follow the request-failure warning path.

The #2204 result-union audit used the pinned LSP metamodel. Among implemented requests,
`definition` and `declaration` already normalize single locations, location arrays and location-link
arrays; `documentSymbol` and `workspace/symbol` already normalize both symbol shapes. Hover's
nested content union is handled by its converter. Diagnostic reports are read by `kind`, and
`workspace/executeCommand` retains arbitrary JSON. Semantic-token deltas accept either edits or a
replacement full result. Folding ranges, full semantic tokens, signature help, highlights, rename,
formatting and code lenses accept their single non-null result shape or
`null`. Resolve requests have a single result shape.

`textDocument/codeAction` accepts its mixed Command/CodeAction array or null (#453). Other unimplemented
request methods remain outside this fix. One nested signature-help union also remains outstanding:
signature/parameter documentation accepts only strings. Parameter labels accept offset pairs as well as
strings (`ParameterLabelConverter`, #2632). These need separate changes and wire tests; this audit does not claim full
coverage of unions inside every result member.

Hover replies accept `MarkupContent`, a legacy `MarkedString` (Markdown string or `{language, value}`
code block), or an array of marked strings (#2022). Legacy forms are normalized to Markdown markup
content, with blank lines between array parts; `MarkupContent` keeps its kind and value. The editor's
tooltip renders Markdown paragraphs, emphasis, inline code, lists and fenced code blocks (#2905).
ATX headings (`#` through `######`) render bold without their markers; thematic breaks of three or
more matching `-`, `*` or `_` markers, with optional spaces, render as thin separators (#4129).
Setext headings and HTML remain outside the supported subset.
The renderer owns the advertised `contentFormat` preference: `["markdown", "plaintext"]`.
`vb` and `vba` fences use the editor's font and shared VB6 colours; other fences use its font
without highlighting. Raw HTML is literal text. An HTTP(S) link, once clicked, goes the way a document link
does: HexIDE shows its address and asks before the browser opens it (#7807). A file link opens only a document the project already holds, and does nothing for any other file.
Command links remain inert text. Plain-text content stays literal. Typing closes the hover tip, as does
opening completion or signature help; moving into the tip keeps its links reachable (#3042).

Command links remain inert text. List markers align with the first line of linked text using the caption's measured baseline,
including the link button's top inset, across font families and sizes (#3043).
Plain-text content stays literal.

`initialize.initializationOptions` carries a registration's server-specific JSON unchanged (#3317).
An omitted or null configuration leaves the wire member absent; an explicitly configured empty object is retained.

`initialize.locale` carries the resolved Options → Language UI language as a BCP 47 tag.
System default uses the localization service's system resolution; pseudo-locales send `en`.
A language change takes effect on the next connection: reconnect the server to send the new locale.
Changing the UI language does not automatically restart servers (#2210).

A connection records one `disconnected:` lifecycle entry even when client teardown finishes before
the transport reports its hangup. A disconnection during client shutdown is not a fault (#4273).
Each connection observes its JSON-RPC `Completion` task, including a stdio crash or a WebSocket
close followed by reconnect, so a read-loop fault does not become an unobserved task exception.
The completion fault is logged at Debug level; the existing disconnection warning remains the
report of the loss. `StopAsync` retains its bounded completion wait (#4875).

Byte-stream transports and test stand-ins use `LspMessageHandler` (#4484). It retains the stream
ownership of StreamJsonRpc's Stream constructor, with explicit .NET adapters and a private read-buffer
pool per connection. StreamJsonRpc's read loop can release a buffer in its last `AdvanceTo` while
`DisposeReader` completes the reader on another thread. Returning the same shared buffer twice lets
other connections rent it simultaneously and read each other's bytes. This is a StreamJsonRpc race,
rather than a .NET or Nerdbank adapter fault. The connection pool wraps its own `ArrayPool<byte>`;
each owner returns its array at most once using an interlocked swap. Second disposals are counted,
and the first per connection is logged at Debug. Arrays are reused within that connection and become
collectible with it. The handler closes its write stream after completing the writer and its separate
read stream on disposal, including cancellation of reads that ignore their token. A stream used both ways
(TCP, named pipes) is closed only once its last write ends, so a server that stops reading holds the
connection open until its transport closes it. Every transport closes its socket or pipe right after RPC
disposal, on stop, restart and reconnect, and `BlockedConnectionStopTests` checks TCP and named pipes.

The [#3520 measurements](https://github.com/hexide-io/HexIDE/issues/3520) caught both release stacks
as connections ended. Round 8 suppressed three second disposals and observed zero subsequent rents
from those pools. The per-connection TCP arm checked 2.51 million frames over 240,000 teardowns; the
in-memory arm checked 827,000 over 122,000. Both recorded zero bad frames. The race is reported upstream
as [microsoft/vs-streamjsonrpc#1605](https://github.com/microsoft/vs-streamjsonrpc/issues/1605). These
measurements support a mitigation, rather than a claim that teardown is race-free.

IDE exit cancels the first desktop shutdown request while the language servers stop, then requests
shutdown again (#4554). Save-on-exit confirmation comes first: cancelling the save prompt leaves the
servers running, and a confirmed or forced close does not prompt again. The file watcher is disposed
before stopping, and logging is flushed afterwards. The exit wait is bounded to **seven seconds**:
two seconds for a shutdown reply, two for exit, two for the server process to exit before it is ended
(`LaunchedServerGuard.ExitTimeout`, 1.5 on Linux and macOS), and one of scheduling room. A server whose exit
is sent waits up to one second for its output to end (#4484) in place of the exit's two. A failed or timed-out stop is logged and exit proceeds. Repeated requests during that wait
remain cancelled. The bound covers the whole stop, including every configured server.

**Windows ending the session** (a sign-out, shutdown or restart) takes its own path, because Avalonia turns
`WM_QUERYENDSESSION` into that same shutdown request, and the cancel above became a veto of every sign-out
(#4646). The IDE replaces the procedure of Avalonia's hidden platform window and answers Windows itself,
following Microsoft's contract:
- **With nothing unsaved,** or when the end is forced (`ENDSESSION_CRITICAL`), the query is allowed at once,
  and nothing else happens yet: another app may still veto the session.
- **With unsaved work,** the query is refused with a reason naming the project (`ShutdownBlockReasonCreate`),
  and then the save prompt File > Exit shows appears. Yes or No closes the IDE as File > Exit does, and
  Cancel keeps it open. The prompt is never held open inside the query, because after five seconds Windows
  covers it with its own screen of the apps preventing sign-out. Someone who picks that screen's "Sign out
  anyway" while the prompt is up has chosen to lose the unsaved work; it is still backed up for the next start
  (#499).
- **When `WM_ENDSESSION` says the session is ending,** the language servers and the external debugger are stopped
  before the message returns, bounded at **4.5 seconds**, inside the five Windows waits. The stop runs in a nested
  dispatcher frame, so work it posts to the UI thread still runs. The IDE then exits as File > Exit does,
  disposing add-ins and flushing logging. When the session goes on, the refusal's reason is cleared and nothing
  else happens.
- **At a real sign-out, Windows may end a server first.** A launched server is started with a hidden console
  (`CreateNoWindow`), and Windows ends a console's processes through it, independently of the IDE's window. On a
  Win10 VM sign-out (`shutdown /l`), the recording stand-in ended with exit code `0x40010004` 8 ms after
  `WM_ENDSESSION` arrived, and got neither message. So the stop reaches only servers still running. That isn't a
  regression: before #4554 no server got `shutdown` or `exit` at sign-out. Launching servers without a console, so
  that they last until the stop, is #4666.
- **The internal it depends on** is the hidden window's class name. `PlatformWindowProbeTests` fails if Avalonia
  stops creating that window. If it can't be found at run time, the IDE logs it and falls back to clearing the
  cancel from a late subscriber to Avalonia's platform shutdown event, which allows the sign-out and closes the
  IDE through its usual exit.

On stop, once `initialize` has been answered, the client allows two seconds for the parameterless
`shutdown` request to answer, then attempts the parameterless `exit` notification even if shutdown timed out or failed (#392).
Once `shutdown` is sent, the common outbound RPC gate permits no request or notification but `exit`, including
during a workspace-root restart (#2924). Replies still go: a server may ask something before it answers
`shutdown`, as RDCore's does with `workspace/diagnostic/refresh`, and a reply withheld there dropped the
connection before `exit` could be sent. Pending folder updates and imports for that connection are dropped; the replacement
receives the current folders in `initialize` and its own project import. When the connection ends,
unanswered requests are marked Abandoned in the protocol inspector.
When `exit` was sent successfully, stdio closes the server's stdin and TCP shuts down its send side.
The client then waits at most `ServerOutputEndTimeout` (one second) for RPC completion, so the server
can finish its output before reader disposal. Named pipes cannot half-close and use the pool guard;
WebSockets are unchanged. An attached transport that leaves its server running is never half-closed.
If sending `exit` timed out behind a blocked write, half-close and this wait are skipped. Afterwards
the existing order remains: dispose RPC, then dispose the transport. Closing stdin is essential for
servers such as rumdl that wait for end-of-input even after receiving `exit`. The other RPC disposal
sites (abandoned handshake, reconnect and unanswered-initialize restart) retain their order and
rely on the connection pool guard.
The registry stops all its servers at once, so these waits overlap: stopping several servers takes
about as long as the slowest one, not the sum of them.

Before an initialize reply, neither message is sent. An externally owned pipe server receives neither
on stop: HexIDE closes only its connection. On Windows, a launched pipe server gets two seconds to
exit before HexIDE kills its remaining process tree, including during bring-up (#313). Windows stdio
also allows two seconds for orderly exit and up to two more to reap a killed process (#2023).
On Linux and macOS, both launched transports share a two-second disposal deadline: 1.5 seconds for
orderly exit, then group termination and only the remaining time for reaping (#4152). The guard
leaves the server's group, sends SIGTERM and polls for an empty group, returning immediately when it
is empty; after at most 500 ms it sends SIGKILL to any remaining descendants (#2297, #4152).
The stdio exit code is recorded even during client stop, except when HexIDE ends a server that answered
`shutdown` successfully and was sent `exit`: that timeout termination is recorded once as
"stopped after shutdown; still exiting after N s, so ended", without a fault or a killed-process exit
code (#3217). Both launched transports publish that stop classification before killing the process,
and keep process termination and exit-code reads outside the exit handler's lock so Windows teardown
cannot deadlock on it. A natural non-zero exit and a timeout kill without a successful shutdown still
retain their exit code and fault. Stop and restart currently await teardown before continuing, so they keep
the same bound as IDE exit; no path gets a ten-second wait. Both process-owning transports retain their exit
handlers through disposal and record the end once. Deliberate disposal logs a natural exit code at
information level with the server identity; a timeout kill is logged separately. Unexpected exits
remain warnings. Launched named-pipe transports attach their exit handler before enabling process
exit events. Notices are replayed to the first Notice subscriber, then that startup buffer is cleared
and no further history is retained; later subscribers receive only future notices. Unexpected closure
remains replayable for the current connect attempt (#2685). Subscriber callbacks run serially in
publication order outside the process/readers' gate, so a Closed handler can await disposal without
blocking the readers. Deliberate teardown still suppresses unexpected closure.
The Unix deadline includes guard cleanup and post-kill waits, meeting #491's requested two-second
total with scheduling tolerance; the separate shutdown-reply deadline precedes it (#4152).
Whole-composition IDE tests use a per-test owner that awaits disposal of the language registry,
including when an assertion fails (#2588). A source guard rejects direct `DISetup` construction
elsewhere in `HexIDE.Tests`; this guards ownership rather than enumerating all test-host children.

A test-only process server covers orderly exit, ignored
exit, wrapper children, a truncated reply followed by a crash, and an unsolicited non-zero exit.
Stdio and launched-pipe tests also cover a delayed exit after an answered shutdown and a server
that never answers shutdown (#3217). Both modes hold the process and pipe open after receiving
shutdown while draining and discarding input, then wait one minute after disconnect. Only slow mode
answers shutdown. The unanswered helper used to keep parsing frames, letting a disconnect during a
frame end it with an unhandled read exception before the transport needed to kill it (#3599).
Disconnect regressions cover both modes and transports with bounded writes and flushes, including data larger
than the pipe buffer so a stalled reader fails on Linux too. Timeout-kill assertions first check that
a kill occurred and report the stop duration if it did not (#3244).

**Consumed from the server:** `textDocument/publishDiagnostics`, `$/logTrace`, `$/progress` (work-done
progress below), plus `window/logMessage` and
`window/showMessage` — the channel a server uses to talk about *itself* rather than about a document.
Both map Error to Error, Warning to Warning, Info and Log (types 3 and 4) to Information, and
3.18 Debug (type 5) and unknown values to Trace. Type 4 therefore reaches the default log;
type 5 needs `HEXIDE_LOG_LEVEL=Verbose`. The second goes there **and** to the
status bar, because a message the user never sees was the bug and a message with no trace afterwards
is the next one. The status-bar prefix is localized (with a separate error form); the server’s
message text stays as sent. The log keeps its English connection tag.

The window also offers Add and Edit for user language-server definitions and Customize for bundled
ones (#1209). Its field form validates through the configuration loader and previews the full command
before Save records it as seen. The JSONC file remains authoritative: saves patch only changed values,
preserve unrelated entries and comments, and refuse a file changed since the form opened. See
[editing connections](language-servers.md#editing-in-the-window). Each definition also has a [Test](language-servers.md#testing-an-entry) button. File watching remains deferred.

Server-card labels share a content-sized column, keeping their values aligned with a gap even
for longer translations. State ages refresh once per second while the view is visible; the
view stops its timer when hidden or detached (#2865, #2866). Switching the IDE language
refreshes status, connect-chain stages, age and empty-output text immediately. Age units use
localized range formats, and the label column can shrink as well as grow without reopening the tab (#3012).
Connect-chain elapsed times use a localized millisecond format that follows the same live language switch;
digit grouping continues to use the process culture (#3026).
Configuration problems likewise resolve message codes and verbatim arguments through the active language
pack, and refresh on a language switch (#3031). Complete translated field-list headings replace English
plural fragments. The original English messages remain in the registry for logging; exception details,
JSON keys and values, paths and pointers remain verbatim in the translated display. JSON syntax
errors use a separate code with a 1-based line and character column converted from the parser’s UTF-8
byte offset; the labels are translated and the JSON path stays verbatim (#3065).

**Live server output** (#2388): Tools → Language Servers… opens the Language & Debug Servers window, which shows an Output box on each
server's card, beside its existing protocol-inspector link. It updates as `window/logMessage`, stderr,
the notes a server returns from its project-import command (under that command's name) and HexIDE's
workspace-generation notes arrive, including before the view opens. Log entries retain the
wire type number (1 Error, 2 Warning, 3 Info, 4 Log, 5 Debug); unknown numbers are kept verbatim.
This session-only buffer is independent of protocol-body arming and clearing. Each server keeps its
latest 65,536 characters, with an ellipsis at the start when older output was discarded. Output is local,
verbatim text; the pseudonymised Copy Report does not include it.

The metamodel guard also checks the numeric values of the wire enums (`DiagnosticSeverity`,
`MessageType`, `SymbolKind` and `CompletionItemKind`), including all 25 completion kinds.
`SaveNotification` describes local save negotiation state rather than a wire enum.

**Server-initiated requests.** Nine are handled: `client/registerCapability` and
`client/unregisterCapability` (watched files honoured; unsupported methods logged and refused),
`workspace/diagnostic/refresh`, which re-asks open documents and workspace diagnostics when offered,
`window/workDoneProgress/create`, which registers a progress token and succeeds, and
`workspace/configuration`, `window/showMessageRequest`, `workspace/applyEdit`, `window/showDocument`,
`workspace/codeLens/refresh`, `workspace/inlayHint/refresh`, `workspace/inlineValue/refresh` and `workspace/semanticTokens/refresh`, each
described in its own section below. Everything
else gets whatever StreamJsonRpc answers an unknown method with, which is an error response rather than
silence, on the library's own account; those rows are the library's documented behaviour, not a measurement
taken here. A server awaiting a reply it never gets hangs rather than degrading, which is invisible until
you drive a server that asks.

**A handled request is not the same as an answered one, and the gap is silent.** `workspace/diagnostic/refresh`
takes no parameters, so a conformant server sends no `params` member — and the handler, declared like every
other one here with single-object deserialization, had a required argument nothing supplied. The client
answered `-32602 "An argument was not supplied for a required parameter"` and the refresh was refused, while
the connection stayed healthy and the coverage table said the message was implemented. It is declared
parameterless now, and `PullDiagnosticsReportKindTests` drives a scripted server that sends one and asserts
the client asks again.

---

### Work-done progress

The client declares `window.workDoneProgress: true`, accepts `window/workDoneProgress/create` with
string or integer tokens and replies with a null result. `$/progress` begin/report/end updates the
status bar through `LanguageServerMessageReporter`. Begin without create is accepted (measured with
rumdl 0.2.64 in #360).
Report retains omitted title, message and percentage; end removes the task immediately, restoring another
active task when present. Tokens are scoped to each server, and disconnect ends its outstanding tasks. An end does not erase
a later status message from another IDE operation. Server text uses the reporter's whitespace flattening
and 200-character cap. Temporary status messages retain the bar for their duration (#3886):
progress is remembered underneath and only the latest still-active progress appears afterwards.
A replacement temporary message restarts the duration. With no persistent update, the previous
persistent text returns (or localized Ready). `MessageVersion` advances when text is displayed,
including repeated assignments, rather than when a persistent update is deferred, so key replies
can still quote their refusal during server activity.

`SetMessage` callers were audited for #3886: `LanguageServerMessageReporter.OnProgress` and
`MainViewViewModel.ReportSkippedPanelWindows` defer behind temporary feedback. The latter's cleanup
conditionally removes its persistent notice even while hidden. `MainViewViewModel.UpdateRunState`
uses `SetImmediateMessage` for Running and breakpoint-condition errors; its other states use the
existing immediate `ClearMessage`. These run/debug transitions need to be visible at once.
No refused-save path calls `SetMessage`.

The localized status format names the originating registration’s display name,
separates title and message with a colon, and omits absent parts (including percentage). Cancellation and partial-result progress remain unwired.

StreamJsonRpc 2.24.92 reserves `$/progress` for `IProgress<T>`, but measured dispatch falls back to the
ordinary target for both string and integer tokens; no custom formatter is needed. The foreign Markdown
test records inbound method names during a workspace session and checks that progress reaches subscribers
too (#360). The current rumdl fixture indexes only with a workspace root, so the test supplies one.

## Request failure logging

Hover also logs at debug why it returned no result: no RPC connection, initialization still
incomplete, `hoverProvider` unavailable, or a server reply of `null` (#2302).
Exceptions retain the failure/supersession logging below. These diagnostics contain no document
content and do not change the nullable hover API. The notification-flood regression includes the
client log and whether the server received hover in its failure message; the original intermittent
null result has not been reproduced or attributed to a cause.

A failed request returns an empty or absent result and warns once per method per connection; further
failures of that method are logged at debug. Local cancellation and server error replies `-32801`
(ContentModified), `-32800` (RequestCancelled), or `-32802` (ServerCancelled) are logged at debug as superseded requests. They leave
that method's warning available for a later genuine failure (#723, #3190). Document diagnostic pulls instead
retry ContentModified and retriggerable ServerCancelled replies as described below (#2209).

Every outbound request has a 30-second local deadline, using the same named default as `initialize`
(#486). This is a consistency choice, not a measured server response budget. A shorter caller token stops
the local wait sooner. Shutdown retains its existing shorter two-second budget; initialize still tears down an unanswered handshake.
For language operations, a deadline returns the request's empty or absent result, warns once per method per connection, and records `TimedOut` rather than
an answer. Cancellation sends `$/cancelRequest` best effort; returning never depends on its acknowledgement.
StreamJsonRpc retains abandoned pending entries until the connection ends. That connection-lifetime leak
is accepted so one silent method cannot block the caller or disable a healthy connection.

Semantic-token requests declare `full: {"delta": true}`. The client retains a result ID and data per
open document on a connection. When the server offers `full.delta`, subsequent requests send
`textDocument/semanticTokens/full/delta` with `previousResultId`. Edits index the previous integer array
and are applied in descending start order; a full reply replaces it. A failed delta or invalid edit
clears the held result, logs once and falls back to full. Close/reopen and reconnect clear held results.
Callers still receive a complete token array (#5447).

Full and delta semantic-token requests answered with Content Modified (`-32801`) retry after 250 ms,
with exponential backoff capped at 4 seconds (#2913). These replies do not spend the document's
once-only warning. Cancellation, a document change or close, or a connection change stops the retry.
The backoff uses an injectable `TimeProvider` (system time by default); retry tests advance it by hand.
Semantic-token refresh requests invalidate attached editors’ analysis (#4254).

Before a document change, the client cancels outstanding diagnostic pulls, semantic-token requests
and folding requests for that document and waits for their cancellation frames to be sent before
`didChange` (#2365). Hover, completion and other user requests are left alone, as are requests for other
documents. The change starts a fresh diagnostic pull; editor refreshes request fresh tokens and folds.

Stopping has a deadline of its own, `VBLspClient.ShutdownTimeout` (two seconds), applied twice: once to the
answer to `shutdown`, and once to sending `exit`. The second is what the first does not cover. A server that
has stopped reading fills the pipe, so the write ahead of `exit` never finishes, and `exit` once waited behind
it for good. Then the connection is disposed, which ends the stuck writes (#1221).

`WireStressTests` independently checks framing beside unchecked connections torn down mid-write.
Set `HEXIDE_WIRE_STRESS_SECONDS`, `HEXIDE_WIRE_STRESS_CHURN=12`, and
`HEXIDE_WIRE_STRESS_CHURN_ORDER` to `stdio-client-first`, `stdio-half-close`, or `tcp-client-first`.
The stdio arms use two anonymous pipes; the half-close arm drains sends, closes input and waits for
output to end before RPC disposal. With no churn, a 60-second run reports allocations per checked
frame and frames per second. All runs report checked frames, bad frames, teardowns and managed memory
after full GC. Clients use `NullLogger`, so the harness does not retain logged cancellation exceptions.

`FaultServerTests` drives these paths with a server that misbehaves on demand. It ignores `shutdown`, stops
reading, never answers, stalls or dies halfway through a reply, and sends malformed frames, floods and
requests the client does not support. Each scenario asserts what a user would see. Lost-connection scenarios
wait separately for the stopped client and its warning, since the warning may be logged after `IsRunning`
clears (#2244). It is an in-process server over raw frames, so it proves nothing about interoperability:
that stays with the foreign servers.

A stdio server that remains alive but sends no bytes after `initialize` times out is restarted once
(#808), provided the channel tap confirms that the request was flushed and a read was waiting.
The inspector records the restart and both process IDs; the status bar names the restarted server.
If the second handshake also times out, the failed attempt says “tried twice”. An exit, error reply,
partial response, blocked write or cancellation does not trigger this restart. Pipe and socket reconnect
policy is unchanged. `SilentStdioRestartTests` checks receipt of initialize in two distinct real processes.

`SilentServerTests.GivingUpIsReportedAtWarning_BecauseSilenceIsTheSymptom` keeps the timeout warning
assertion strict and includes the last connection attempt and recorded logs (with exceptions) on failure.
Other handshake failures (including an error reply or EOF before the deadline) also log a giving-up
Warning with the exception and reason, tear down the RPC connection, and retry where the transport
allows it (#1937). Caller cancellation and direct `StopAsync` teardown remain ordinary shutdown at Debug. The deterministic
regression checks that the server received initialize before returning an error or closing its stream.
The historical 6 ms Windows failure remains unreproduced; the early-return audit and repetition
results are recorded on #1937.

---

## Describing the workspace

Each project's folder precedes its outside source folders. Missing source files add no folder; shared
folders are deduplicated, and an outside source still belongs to the project listing it (#2364).
Membership changes use the same 300 ms debounce as project import.
Opted-in servers receive deduplicated added and removed folders before the import command (#2364).

`initialize` carries **both** `workspaceFolders` — each loaded project’s folder, plus existing outside source folders — and the deprecated `rootUri`,
and the client declares `workspace.workspaceFolders`. Sending both is not belt-and-braces: four of the five
servers this suite drives were measured, and they show three different behaviours. (ruff, the fifth, was
added later for the pull model and has not been measured on this question — which is stated rather than
quietly folded into the count.)

| Server | Reads `workspaceFolders` | Reads `rootUri` |
|---|---|---|
| texlab | **only** — no fallback | no |
| clangd | **never parses it** | **its sole root channel** |
| rumdl | preferred | falls back |
| vscode-json-language-server | no | no — resolves relative to the document |

So omitting either field silently un-scopes whichever servers read the other, with nothing observable from
the client side. texlab had **no root at all** until the folders were sent; dropping `rootUri` as
"deprecated" would do the same to clangd.

**One folder per loaded project**, because a `.vbg` group names its members by relative path and they
routinely live in different directories. Before this, every server was rooted at whichever project happened
to be the *startup* one, and changing that silently re-rooted every server — including for documents that
had not moved ([#261](https://github.com/hexide-io/HexIDE/issues/261)). Folders sharing a directory collapse
to one entry, so a server does not index the same tree twice.

An unsaved project with neither a project file nor a chosen folder has no root. Querying the workspace
chooses no scratch folder. A pipe server requiring `{workspaceUri}` or `{workspaceDir}` waits in
`NotStarted`, retaining the refusal reason in the Language Servers window. The warning is logged once
per entry; later opens retry, and the first project save starts it without reopening a document.
Scratch file storage never supplies a workspace or artifact root. Other startup failures remain
terminal for automatic startup within the session (#1382). A user can explicitly restart one entry
from Language & Debug Servers, using its loaded registration and reopening its documents without
reloading configuration or restarting other entries (#3761).

`workspaceFolders` is **null, never an empty array**, when no project has a chosen folder: the protocol gives those two
different meanings, and "no folders are open" is the true one.

`workspace/didChangeWorkspaceFolders` is sent on that trigger only when the server declares
`workspace.workspaceFolders.changeNotifications` as true or a registration string.
Unchanged folders produce no notification. Folder updates also reach connections without project import.
An entry can opt into `restartOnProjectChange` (off by default) for a server that ignores these notifications.
The same debounce detects projects joining or leaving, restarts only that running connection through the
registry's restart path, and reopens its documents. Two projects sharing a folder still count separately;
a source-list edit alone does not change membership. A project without a chosen folder gives a server no
folder to load, so it counts from when its folder is chosen. The replacement initializes with the current
folders and the same startup-project root. See [the RDCore entry](language-servers.md#rdcore) and
[#261](https://github.com/hexide-io/HexIDE/issues/261).

---

Entries declaring a workspace artefact or project import process only the first loaded project in each
resolved folder. A shared folder produces a configuration problem naming its projects in Tools → Language
Servers, refreshed on the workspace debounce and cleared when the collision ends. Folder deduplication in
the handshake remains unchanged; this protection prevents one project's descriptor/import from replacing
another's (#261).

## Asking a server to describe its own work

A wire capture shows what a server said. It cannot show *why*. That a request took two seconds is on the
wire; that the server fell back to a slower parsing strategy to answer it is not, and only the server knows.

The protocol's answer is a trace level, and this client speaks all of it:

- **`trace` at `initialize`**, taken from the server's own entry in `lsp-servers.json`. It travels in the
  handshake, so it has to be known before the process exists, which is why it is configuration rather than
  a setting. It is sent even when the level is `off`, so a capture of a quiet session says *we asked for
  nothing* rather than leaving a reader to infer it from an absence.
- **`$/setTrace`** changes the level on a server that is already running, without restarting it.
- **`$/logTrace`** is what comes back, raised as an event rather than buried in a log.

Three levels, and only three: `off`, `messages`, `verbose`. A fourth spelling circulates because one
editor's client-side rendering enum carries it, but the specification's own model does not, so offering it
would mean sending a value no server is obliged to understand.

**No server ever confirms any of this.** `$/setTrace` is a notification, so there is no reply and no error,
and the protocol defines no capability by which a client can discover whether a server honours tracing at
all. The only signal available is negative — we asked, and nothing arrived. Any interface built on this must
therefore say *asked*, never *accepted*.

That distinction is not pedantic, because silence is the normal case. Five servers were driven with
`trace: "verbose"` **and** an explicit `$/setTrace`: not one emitted a single `$/logTrace`, and three of the
binaries contain no trace machinery at all. A fourth's framework implements the types and its server never
calls them. So a trace pane that is empty against most servers is correct, and has to say why.

## Carried-file language features (#266)

The code window and carried-file editor attach the same text-area component for completion,
snippets, signature help, hover, formatting, document highlights and navigation. It flushes pending edits before querying the document and cancels
requests, closes popups and ends snippet navigation when detached, including a dock move.

A carried file asks its claiming servers only for advertised capabilities. Completion opens on a
letter, an advertised completion trigger or the Complete Word command (the platform command key
plus Space), with Auto List Members enabled. A letter opens a new list only when List members as you
type is also on (the default); with it off, letters still refresh a list opened by a trigger or
Complete Word, including a request still pending. Requests use the caret position. Enter accepts without
a line break, and Tab also accepts. With nothing selected, Enter closes the list and starts a new
line, while Tab accepts the first item. Space and other non-word input close the list without accepting.
Snippets select their first stop whether accepted with Enter or Tab, and Tab advances through them.
Signature help opens on the server's advertised signature triggers.
The code window keeps its word-start position, VB6 free-text/read-only rules, Space commit and fixed
`(` / `,` signature triggers. Each split pane owns its own component.

Resting the pointer on text requests hover only when a claiming server advertises `hoverProvider`.
It uses the code window's 400 ms delay, cancellation and tooltip renderer, including Markdown and
code fences. Format Document and Format Selection use the claiming server's corresponding advertised
provider, flush pending edits, and pass the configured Tab Width with spaces. Each reply applies as
one undo step; a reply to an older buffer or detached view is discarded. A read-only editor refuses
formatting with an explanation. Archive and project-file views have
no formatting commands. Carried files do not format on save. The code window retains its guarded
formatting and format-on-save paths, diagnostic tips and debugger data tips.

A caret resting for 500 ms requests document highlights from a claiming server that advertises them.
Moving the caret clears the highlights and cancels the previous request. Go to Definition and Go to
Declaration each require an open language-server document and their corresponding advertised
capability. They take the first location, focus and scroll to it in the same file, or open it in
another loaded document. A location is in the same file when its URI is, or when both paths lead to one file once
links are followed: clangd names a file by its real path, so one opened through a linked folder, as macOS's
temporary folders are, came back under another name ([#6334](https://github.com/hexide-io/HexIDE/issues/6334)). The walk
stops at any step that leaves this computer, touching nothing there. Both commands work in read-only text. Last Position remains a code-window
feature. Rename and Find References in carried files remain stage 3b of #266.

Headless coverage is in `CarriedFileCompletionTests`, `CarriedFileHoverFormattingTests` and
`CarriedFileNavigationTests`, with clangd coverage in `CarriedFileHoverFormattingForeignTests` and
`CarriedFileNavigationForeignTests`. Both stages were also checked on a running IDE on 2026-12-03, in a project carrying
a clangd-claimed file. Stage 2's hover and formatting were checked on main ([#266](https://github.com/hexide-io/HexIDE/issues/266#issuecomment-7385713456)). Stage 3a's highlights,
Go to commands and their gating were checked at #6275's head ([#6275](https://github.com/hexide-io/HexIDE/pull/6275#issuecomment-7385056765)).

## Capability negotiation

The client reads the server's `initialize` result and gates on it. Nothing is called unconditionally.

**Every capability is read permissively, in both shapes the protocol allows.** Most are
`boolean | XxxOptions`, and a conformant server may send either. An options object counts as *enabled* — a
server returning options is describing *how* it supports a feature, which necessarily means it does. Only an
absent field or an explicit `false` means unsupported.

This is not fussiness. Modelling one capability narrowly (`bool?` rather than a raw element) threw during
`initialize`, and a swallowing catch turned that into a **total silent LSP blackout** — no diagnostics, no
completion, no error visible anywhere ([#238](https://github.com/hexide-io/HexIDE/issues/238)). The cost of
being permissive is one helper call per use site. The cost of being precise is that a conformant backend can
silently disable every language feature by answering in its other legal shape, which is the opposite of what
a replaceable-backend seam is for.

`textDocumentSync` is the exception that needs its own reader: it is the one field whose two shapes mean
*different things* rather than the same thing said twice. A bare number is the sync kind; an object carries
that kind under `change`. Kind `0` means "send me nothing", so presence alone cannot be read as consent.

---

## Document synchronization

**Full text only.** Every `didChange` carries the whole document.

The client reads a server's declared sync kind to decide whether to send changes at all: None suppresses
them. For both Full and Incremental, it deliberately sends one change event containing the entire new text
and no `range`. LSP permits this: a server must accept full-document changes whatever sync kind it advertises.

This is the decision in [#282](https://github.com/hexide-io/HexIDE/issues/282), not pending incremental-sync
work. Full synchronization avoids dropped or misapplied deltas silently desynchronizing the server and
editor, at negligible cost for typical VB6 source files. Texlab and a second backend both declared
Incremental and were measured accepting these full-text changes. Incremental sync is deferred until a server needs it;
the cost on large files remains recorded under *Known client limitations*.

**`didClose` publishes an empty diagnostic set, and this is a hard requirement.** Three consumers — the
editor's marker service, `AddinDiagnosticsService`, and the MCP `DiagnosticsCache` — depend on that empty
publish to evict stale entries. A server that closes a document silently leaves squiggles behind. What it
evicts is that *server's* entries rather than the document's — see *Diagnostics have an owner* below, and
note that this is the honest scope: a server closing a document has stopped having an opinion about it,
while a compile error in the same file has not stopped being true.

**A document's versions run on from its open.** A document is first opened at version 1
(`LspDocumentVersion.Opening`), and its session numbers its changes from there, so the first change is 2. The
client sends the open and the session sends the changes, which is how they once came apart: the session
counted from 0, its first change repeated the open's 1, and a server that discards a change no later than
what it holds lost it. A foreign server measured against this does exactly that, so a single edit followed by a
pause was not analysed until the next one ([#470](https://github.com/hexide-io/HexIDE/issues/470)). The session takes a change's
version together with its text at the moment of the edit, so a number always describes the text it is sent
with.

**An edit made while a server starts reaches it.** A server is opened on a document only once it has
started, and starting takes long enough to type in. So a change made meanwhile is recorded rather than sent:
the session hands it on whether or not a server is running, the registry and the client each record it, and
the open that server receives carries the text as edited. Each document records which connection's server has
been opened on it. An open the reconnect replay has already sent is not sent again, and a change waits for its
connection's open rather than going ahead of it. Before this, the change was dropped while nothing was running,
and a second server still starting was opened twice, the second time at a lower version with the text from
before the edit ([#719](https://github.com/hexide-io/HexIDE/issues/719)).

**Every window holding one name holds one document.** One file shared by two projects of a group opens two code
windows that both name it by its file, and a server has one document for that name. So the windows' sessions share
it, per client: the first window to hold it opens it, every window draws its versions from one sequence, and the
last holder to let go closes it. A rename closes the old name only for its last holder and opens the new one only
for its first. A window that joins an open document sends nothing of its own, because its copy as it opened could
undo another window's unsaved edits on the server. It shows what was last published for the document, and its own
edits reach the server as the next versions. The sequence is drawn where the edits are made, as above, so a send
cannot renumber older text. Before this, each window kept its own count, the server was opened twice and discarded
whichever count was behind, and either window's close closed the document for both
([#721](https://github.com/hexide-io/HexIDE/issues/721)).

**Closing a dirty code window keeps its server document open** (#3064). The project holds an independent
session with the edited text until save, discard/reload or removal. Closing normally gives no save prompt. A dirty
shared copy asks whether to save when the person closes its code window, as
[#2756 measured](vb6-fidelity-oracle/a-file-shared-by-two-projects-of-a-group.md); No keeps the edits in the
project session.
Pending edits are flushed before the window lets go; reopening joins the same document without a second
`didOpen` or a version reset. A server starting later receives that retained text in `didOpen`.
Saving a closed document updates its whole-file text and wire name, announces the save, then releases the
project holder. A clean window still releases its document immediately.

The client drops a change whose version is no later than the one it tracks, keeping the newer text and
version for reconnect replay. Checking, tracking and sending changes are serialized, so a debounced change
crossing the flush that superseded it cannot send a lower version after the flush
([#720](https://github.com/hexide-io/HexIDE/issues/720)).

**On reconnect, tracked documents are replayed** through the same code path as a first open, carrying the
version this connection has been tracking rather than `1`. Resetting to `1` would put the client's count
behind the session's, so the next change would arrive bearing a version the server had already seen. Requests
about a tracked document wait for that document's `didOpen` write on the current connection, including
requests made from the initialized state change before replay begins. Reserving an open for replay is
not enough to release a request. Pending waits respect caller cancellation and the request timeout
([#2920](https://github.com/hexide-io/HexIDE/issues/2920)).

That replay used to be a *second* implementation, and it drifted: it hardcoded the language identifier to
`vb6` and skipped the capability gate, so after any reconnect an attached foreign server was told every one
of its documents was Visual Basic — the exact global answer a per-server identifier exists to prevent,
reintroduced in the one path nobody looked at ([#272](https://github.com/hexide-io/HexIDE/issues/272)). The
symptom was language features that worked, silently stopped, and never came back. There is now one method.

### Save notifications

`didSave` is sent **only when negotiated**, in whichever of three modes the server asked for: not at all,
without text, or with the document's text attached. Sending it unasked would be harmless on the wire and
wrong in principle — the server said how it wants this, and overriding that makes the client unpredictable
to its author.

`includeText: false` does **not** imply "the server will read the file from disk". That was measured and
falsified; it means only that the notification carries no text.

---

## Naming a document

**A document that has a file is named by that file's `file:` URI** — a form, module, class, UserControl or
PropertyPage of the project exactly as much as a file the project carries. A server can therefore read it
from disk, resolve something relative to it, and recognise it when it indexes the workspace folder. A
UserControl or PropertyPage is named by its *module's* file, which is the one the project file names; its
designer half is given the same path, as every load gives it ([#474](https://github.com/hexide-io/HexIDE/issues/474)).

**An archive member is named `archive-entry:/<segments>?container=<file URI>`** (#1118).
Each ordinal entry name segment is percent-encoded independently, including embedded `/`, `\`, spaces and `#`;
the container's complete `file:` URI is percent-encoded as the query value. `ArchiveEntryUri`, beside
`LspDocumentUri`, builds and parses it. Containers compare as host file paths (case-insensitively on Windows),
while entry segments remain case-sensitive. Distinct containers never share document identity.
An available twinBASIC text preview opens a session with its text and closes it with the tab. Source entries
(`.twin` and the VB6 source extensions, ignoring case) carry the `twinbasic` language label: only servers
claiming the extension and declaring `languageId` `twinbasic` receive them (#1122). Other entries route by
extension. Without a matching server, no diagnostics are produced. Reload recreates that session and its
diagnostic markers. Read-only entries send no `didChange`; editable project-backed `.twin` sources send
text changes through the same session (#5143). No shadow file is written. `get_project_info` pairs entry paths with their URIs in `entryUris`.
The protocol inspector and `list_lsp_messages` record the conversation normally; pseudonymised exports redact
both entry names and the nested container URI.

RDCore was measured on 2026-10-05 answering every request about a non-file URI empty
([#389](https://github.com/hexide-io/HexIDE/issues/389)). That is RDCore's to change; it was not measured again here.
Office VBA modules use the same browser identities (#4331), with an export extension appended only to the
wire name (#4453): `.bas` for standard modules, `.cls` for class and document modules, and `.frm` for UserForms.
For example, `/Standard/Module1` opens as `archive-entry:/Standard/Module1.bas?container=…`.
The tab and `get_project_info` use the same URI. Modules open as project members, so a stored class needs
no `VERSION 1.0 CLASS` header, and only servers establishing VB6 claim them. Routing still reads the extension;
the bundled server receives `languageId` `vb6`, while other claimants receive their own configured identifier.
Available source gets the same read-only diagnostic session as an archive preview: `didOpen`, no `didChange`,
and `didClose` on tab/container close or reload. Locked projects expose no modules and open no sessions.
Copying entries to files for servers that need them remains outside this change. See [Office containers](office-containers.md).

**A document of the project with no file yet is named `untitled:<Project>/<Name>.<ext>`** — the
project's name, the document's own name, and the extension its kind will be saved with: `.frm`, `.bas`, `.cls`,
`.ctl` or `.pag`. The extension is there because routing reads it. Three rules:

- **No leading slash.** `untitled:/Project1/Form1.frm` and `untitled:Project1/Form1.frm` normalise
  differently, so one spelling is chosen and never mixed. Two spellings of one name are two documents to a
  server.
- **Each segment is percent-encoded** (`LspDocumentUri.ForUntitled`), never interpolated raw. texlab drops a
  notification whose URI is not strictly valid without a word: no response, no error, nothing on standard
  error, and the connection stays up and answers about other documents normally. A request about that
  document is then never answered by the server; the client gives up after its request deadline
  ([#486](https://github.com/hexide-io/HexIDE/issues/486)). The same server, in the same process, answers the
  percent-encoded form.
- **Compared without regard to case**, because both segments are VB6 names. This is only ever exercised
  against a server that echoes the name back: a pushing server returns it byte for byte, while a pulled
  report carries no URI at all, so the client files the answer under the name it asked about.

The rule reads the path and nothing else: a document whose path is unset is named `untitled:`, and any
other is named by its path. A newly added form or module has no file until the project is saved, as in VB6
([#500](https://github.com/hexide-io/HexIDE/issues/500)), so `untitled:` is the ordinary name of every new
document. Its first save writes the file and renames it to its `file:` name, as a close of the `untitled:`
name and an open of the file. A file in a folder the IDE chose, such as the temporary folder the
`--newproject` option saves its project into, is named `file:` like any other, because that is where the
bytes are and it is inside the root servers are told about; naming it `untitled:` would show a server that
indexes the root the same module twice. **A saved document whose file is then deleted keeps its `file:`
name**: `untitled:` means "no file yet", not "file missing".

The five foreign servers in the suite on 2026-09-20 were asked about an `untitled:` document, each under
an extension it claims, and the frames were read rather than the client's own events. The table records the
versions measured then, which are not all the suite's current pins; `UntitledDocumentNamesTests` keeps
asking at whatever is pinned:

| Server | `untitled:Project1/Module1.<ext>` | leading slash | raw non-ASCII | percent-encoded | delivery |
|---|---|---|---|---|---|
| rumdl 0.2.64 | accepted | accepted | accepted | accepted | pull **and** publishes |
| texlab 5.26.0 | accepted | accepted | **dropped in silence** | accepted | push |
| vscode-json-language-server | accepted | accepted | accepted | accepted | pull |
| ruff 0.16.7 | accepted | accepted | accepted | accepted | pull |
| clangd 22.1.6 | **refused** | refused | refused | refused | push |

clangd's refusal is read off its standard error (`only supports 'file' URI scheme`), and it refuses the
scheme rather than a spelling. A server like it cannot serve a document until the document has a file.

### What this replaced

Until [#273](https://github.com/hexide-io/HexIDE/issues/273) a form was `vb6://form/Form1` and a module or
class `vb6://module/Module1`, minted by string interpolation in eight places. It was a scheme HexIDE had
invented, so a server not written for HexIDE could not open the document, read it from disk, watch it,
resolve anything relative to it, or route it by extension — even once the project was saved and every one of
those documents had a file. A server asking for saves without text was told that `vb6://module/Module1` was
saved, and could do nothing with it. The same string was also the breakpoint key, the bookmark key,
the sidecar key and what automation reported, and some holders froze it while others recomputed it from the
live name, so after a rename they named different documents
([#269](https://github.com/hexide-io/HexIDE/issues/269)). Breakpoints and bookmarks now belong to the
document itself, and the wire name is only the wire name (`DocumentWireName.For`).

The cost was concrete. `demo/spring-tide` used to carry its module as `RelatedDoc=` rather than `Module=`,
because a module would have been named `vb6://module/TideTable`, which the demo's server could not read. It
is a `Module=` now, named by its file, and the server's answers are the ones it gave the carried copy.

### A name is fixed when the document opens

The name is chosen when the document is opened to the language layer and changes only by the close-and-open
below. It is **never** re-read from the document's current path. Make EXE points every document's path into
a temporary folder for the length of the build and back afterwards; a name recomputed from the path would
name a document no server was told about, twice. A build therefore tells no server anything
(`ABuildSaysNothingAtAllAlthoughItRepointsEveryPath`).

Every request is sent under the name the document's session holds, and only while the session is open. That
closed a silent defect: each request used to mint a fresh name from the document, which reads its path
live, so from a document's first save the lifecycle notifications still said `untitled:` while every
request said `file:`. The bundled server answers a URI it does not hold with an empty result and no error,
so hover, completion, folding, Go To Definition, rename and formatting went quiet with nothing logged.

### When the name changes: close, then open

A document's name changes when it is written to a file other than the one it is named by — its first save, a
Save As, a project saved into another directory — and, for a document with no file, when it or its project
is renamed. A saved form that is renamed keeps its wire name, because its file has not changed.

Each server that has the document open is then told it **closed under the old name, and then that it opened
under the new one**, with its current text and with its versions starting again where an open's do. This
is the shape the protocol itself prescribes for a rename, for the reason it gives: more than the name can
change, including which servers claim the document. Both halves are awaited, so they arrive in that order on
every connection, and `RenameWireShapeTests` asserts it on the bytes of a server spoken to by hand. Opens and
closes are otherwise fire-and-forget, and an open that overtook its close would leave a server holding the
document twice under a name it is never told to release. No request is sent between the two. Where a save
caused the change, the save notification follows, under the new name.

**Diagnostics follow the name.** Everything recorded under the old name is withdrawn as the document is
closed under it, from every source, the compiler's injected rows included (`DiagnosticLedger.Forget`), and
the client records an empty set for the old name on each closing connection, a pushing server's as much as a
pulled one's. An ordinary close does less on purpose: it clears a pulled server's set, leaves a pushing server
to clear its own, and leaves the compiler's rows alone, because a build's claim about a form outlives the
editor that showed it. On a rename no later publication is coming, because no server will ever be told about
the old name again, and a mark left under it would be one nothing could clear.

**Nothing the developer set moves.** Breakpoints and bookmarks belong to the document, not to the name it is
known by on the wire.

---

## A server is sent the whole file

A form, module or class reaches a server as the **whole file**: a class's `VERSION` and `BEGIN … END` block,
a form's `VERSION` line, object references and designer block, the run of `Attribute` lines that opens the
code, and every member's `Attribute` lines further down. It used to be sent what the code window then showed:
a module's code without its header, and a form's without its designer block. A position now means the same
line to the editor, to a server that reads the file from disk, to the interpreter, and to anything reading
the file afterwards.

The header and the members' `Attribute` runs are the IDE's to change, and read-only in the code window. A
server is expected to keep off them — the bundled one does, by the rule in
[`lsp-server-features.md`](./lsp-server-features.md) — but the client does not depend on it:

- **Folds.** The header's fold and each member's attribute fold are the code window's own, made from the
  file's layout with or without a server, and they do not come through the language-client interface at all.
  They describe the file format, which is the same whichever server is attached, and a fold that vanished with
  the server would expose the text it exists to keep out of the way. A server's folds are merged with them on
  every answer (`Vb6FoldingAdapter.Merge`): one that nests inside or around them is kept, including one
  with the same start, and one that crosses one of them is dropped. Server folds honour character offsets,
  defaulting to the end of each line when a character is absent. Folded states are restored by range after
  every update, so a surviving fold cannot inherit a vanished fold's state when their starts coincide
  ([#1022](https://github.com/hexide-io/HexIDE/issues/1022)).
- **Formatting.** An answer is applied to a copy, reduced to the lines it actually changes, and any change to
  a line of the header or a member's attribute run is dropped. A kept empty whole-line hunk deleting a
  complete logical declaration then takes its run with it (#1890). All kept changes form one undo step.
  Lines are compared without their terminators, so a server answering in `\n` for a `\r\n` buffer does not
  rewrite every line.
- **Rename** is not clipped, because a rename partly applied leaves one name meaning two things. An answer
  with any edit in the header or a member's attribute run is refused whole, and the developer is told why.
  The one edit let through is a member's own name where it qualifies one of its attribute lines
  (`Attribute Total.VB_Description`), when the same answer renames that member's declaration to the same new
  name. The code window also refuses some renames before it sends the request. Before it prompts for a
  name, it refuses when the caret is on a read-only line or on a name the designer block declares (the
  form's, a control's or a menu's, which is renamed in the Properties window). After the prompt, it refuses
  a new name that is not a VB6 name: a letter, then letters, digits and underscores, and not one of `Rem`,
  `Empty`, `New`, `Nothing`, `Me` and `Attribute`, the six words `vb6.exe` was measured to refuse though each
  has a name's shape.
- **Rename refusals** from any server are shown through the code window's refusal dialog. A
  `-32803 RequestFailed` reply is logged at debug without consuming the method's failure warning; other
  remote errors also show their message and retain the once-per-connection warning. Cancellation replies
  (`-32800`, `-32801`) stay silent. A successful `null` result still means no change required (#1015).
- **Diagnostics** inside the header or an attribute run are shown like any other, because they are a
  server's claim about the file. The bundled server raises none there.
- **Rename applies across loaded code members, all or none** (#1024). Every edited member's window
  opens, using the navigation URI rule. Before any window opens or buffer changes, each target is checked
  for a read-only form, protected header/attribute edits, and stale versions. A refusal names the member,
  or the URI when no loaded code member answers. Stale-version and unsaved-change refusals explain the
  reason in the IDE language and ask the user to try again, or save and try again (#3047). A successful
  rename returns to its source window with the caret at the renamed name. Each changed buffer has one
  independent undo step;
  the status bar reports “Renamed in N modules”. Empty edit lists are ignored.
- **Versioned workspace edits** are declared with `workspace.workspaceEdit.documentChanges: true`.
  `documentChanges` takes precedence over `changes`, which remains supported. Only text document edits
  are accepted; resource operations are neither declared nor applied. An edit with a version must
  match the last version sent for a document already opened to the answering connection, with no newer
  unsent edits or buffer text differing from that connection’s last sent copy. Unversioned edits to open
  documents compare against the answering connection’s snapshot taken when the request was sent
  (the last sent `didChange` for server-initiated edits). Unsaved changes alone do not refuse an edit;
  a buffer changed since that baseline does, even if undo restores identical text. Documents not
  previously opened to that server require a member with no unsaved changes. Rename previews and change annotations remain outside
  this workflow.

---

## Diagnostics for a renamed document

The automation diagnostics cache forgets a URI when the client closes it for a rename, including the old
`untitled:` name on save and the old file name on Save As (#2975). An empty diagnostic
publication alone still means an analysed, clean document. After a rename close, the client
ignores push publications and pull reports for that URI until it is reopened, including empty sets sent in
response to `didClose`. URI identity uses `LspDocumentUri.Comparer`; unopened workspace
documents can still receive diagnostics. Ordinary editor closes retain cached analysis and accept
later server publications. The Diagnostics panel reads the registry ledger
instead; rename withdraws its old rows, and late server publications cannot restore them.

Delivery is queued in acceptance order, outside the lifecycle lock. A throwing delivery is logged and
remaining deliveries still run (#2985). If a delivery is already in progress, rename returns before
its clear runs: the clear follows that delivery. Waiting would deadlock when a publication handler
waits for a rename on another thread. Consumers must observe `DocumentRetired` for cache eviction
rather than assume a cache snapshot immediately after rename is current. The save caller
(`LspDocumentSession.RenameAsync`) opens the new URI without reading the diagnostics cache; the registry
queues its own ledger/cache retirement after closing its claimants.

## Diagnostics panel

Tools → Diagnostics shows the registry's current diagnostic store, including reports for unopened
workspace documents. Each row names its publishing server (the configured display name), document,
severity, source (when supplied by the server), line and message. Counts beside each severity switch
follow the current-document filter and include severities hidden from the list (#1871). Documents use the loaded member name or outside file name, with the full
path in a tooltip; navigation retains the URI. Severity captions are singular and headers size to
their localized text. Severity switches and a current-document filter narrow the list; the latter
retains the last editor while the panel has focus. Reports replace their publisher's previous rows and
withdrawals clear them without reopening the panel. Double-click a row to open the project document at
its reported position, including carried files. Navigation uses the existing project resolver: a URI
outside loaded projects cannot be opened by this panel. No additional diagnostic requests are issued.
The list and Hint count exclude Hints tagged Unnecessary (#5813).

## Diagnostics have an owner

More than one source publishes onto the one diagnostics channel: each attached server, and the real VB6
compiler injecting what only a compiler knows. The protocol has no notion of who published what — a
`publishDiagnostics` is a whole-document replacement, and every consumer here implements it that way.

So the channel keeps the last set per **(document, source)** and raises the union. A source replaces only
its own rows; the event subscribers see is still one whole-document set, which is what they were written
for. Each connection is a source, keyed by its registration id; an injecting caller names its own key
(`DiagnosticOwner`).

The compiler's rows are filed under the document's wire name, found from the absolute path `vb6.exe` prints,
for every kind of document. They used to be matched to a form by its file's stem and filed under
`vb6://form/<Name>`, forms only, so a module's errors were dropped, and the pattern they were read with
expected a format `vb6.exe` never writes, so in
practice none had ever arrived ([#477](https://github.com/hexide-io/HexIDE/issues/477)). The line `vb6.exe`
prints counts only the code it showed, without the header or any `Attribute` line, and is converted to a
file line where the log is read and nowhere else. The conversion skips each logical line whose first word is
`Attribute`, with its `_` continuations, as VB6 does (measured, [#968](https://github.com/hexide-io/HexIDE/issues/968);
`Vb6CompileLogTests`).

Without that, replacement meant last-writer-wins. Building with VB6 cleared its previous errors by
publishing an empty set for every form, which deleted whatever the language server had published for those
forms — on a *successful* build as much as a failed one, and the marks only returned on the next keystroke
([#358](https://github.com/hexide-io/HexIDE/issues/358)). Two servers claiming one document overwrote each
other by the same rule.

A source can also withdraw everything it published anywhere, which is how a build expires the previous
build's errors. That is driven by what the source published rather than by a list of documents the caller
assembles, because the two disagree exactly when it matters — a form renamed since the last build is absent
from the caller's list and still carries the marks.

Diagnostic underlines and text colouring, and document-highlight boxes, are anchored to the editor's
document. Replacing a designer header moves their ranges with the code before another server response
arrives ([#512](https://github.com/hexide-io/HexIDE/issues/512)).

`get_diagnostics` names an open carried file by its URI in the pending note when a running server claims
it and no diagnostics have arrived since it was opened or last edited. An empty report clears the wait
([#6302](https://github.com/hexide-io/HexIDE/issues/6302)).

### What a diagnostic carries

`range`, `message`, `severity`, `source`, `code` and `codeDescription.href`. `code` is the rule that fired
— ruff's `F401`, rumdl's `MD012` — and is `integer | string` in the specification, so it is held as a raw
JSON element and read through `CodeText`, which renders a number as the digits it arrived as. A server
using numeric codes is as usable as one using names, and neither can throw on the way in.

Diagnostic codes reach the automation server's `get_diagnostics`, the add-in API and the AI-chat tool.
The editor's squiggle tooltip shows overlapping messages and supplied sources alongside quick info in
every profile (#451), even with Auto Quick Info disabled. When quick info arrives after a diagnostic
tip opens, the displayed content updates with diagnostics first, followed by the server hover (#3057). The Diagnostics tool lists reports from
all attached servers and navigates to their primary locations (#1991).

Both inbound paths retain `tags` 1 (Unnecessary) and 2 (Deprecated), ignoring unknown values,
and `relatedInformation` locations and messages, skipping malformed entries (#453). Unnecessary
text is faded and deprecated text is struck through in the editor and diagnostics list. The editor omits
the squiggle for a Hint tagged Unnecessary (#5808). All other diagnostics keep their severity squiggle.
`get_diagnostics` returns each diagnostic's tags, Hints tagged Unnecessary included, and its note says why the window
leaves those Hints out. A module in a contributed `.rdproj` project takes its `#If` greying from RDCore's pull diagnostics
alone (#5813), so nothing is greyed before the server first answers, and nothing at all when it can't start.
A `.vbp` with `[HexIDE] Targets=RDCore` keeps the reader's greying.
The tooltip lists related messages below their diagnostic, with clickable locations
labelled by loaded member name and one-based line, falling back to the URI. Links use the editor
navigation service, and the tooltip stays open while the pointer moves into it. The client advertises
`publishDiagnostics.relatedInformation: true` and `tagSupport.valueSet: [1, 2]`.
Both paths also retain opaque `data`, including explicit JSON null, without changing the token's
JSON spelling (#453). Pull values are cloned so they outlive the reply document. The code-action relay
echoes it verbatim in `context.diagnostics` when the user opens Quick Fixes. The client computes no fixes itself.

### Some servers publish; some only answer

A server may deliver diagnostics by answering `textDocument/diagnostic` rather than by publishing
(LSP 3.17's *pull* model). The client asks on open, on change and on save, and feeds the answer through the
same call push takes — so **nothing downstream can tell the two apart**, which is the requirement rather
than a convenience. There is no separate pacing for this: edits are already coalesced before they reach the
client, and a second authority over the same question would answer it differently.

Four things about the model are worth stating because each one fails quietly if missed.

**Declaring it is half a negotiation, and shipping that half alone is worse than shipping neither.** A
server is entitled to read `textDocument.diagnostic` as "the client will ask, so I need not announce" and
stop publishing. Measured: `ruff` publishes freely to a client that declares nothing and publishes *nothing
at all* to one that declares this. So a client that declares the capability and never asks has talked a
working server into silence — a strictly worse position than never having declared it.

**An `unchanged` answer is not an empty one.** A server may reply that its previous answer still stands,
carrying no diagnostics at all. Treating that as an empty set erases exactly the marks it was sent to
preserve — and only on the *second* request, so they render correctly and then vanish. The result
identifier that makes such an answer possible is retained per document and sent back with the next request.

**A server that advertises the capability has its publications ignored.** Both models on one connection
would put two whole-document sets under one source, where each replaces the other and the winner is decided
by arrival order. This is not hypothetical: `rumdl` advertises `diagnosticProvider` *and* publishes, and
once this client declares it can ask, what `rumdl` publishes is an empty set while the real diagnostics come
back as the answer. The dropped publications are recorded in the protocol inspector rather than discarded
silently, because "my `publishDiagnostics` is ignored" otherwise looks like a broken client to the person
whose server advertised the alternative.

**A server that takes no document sync is still asked, by design.** It is sent no document contents, so it
answers from what it can read itself, such as the file on disk, and the protocol does not require a document
to be open before it is asked about. Such a server is asked on open and when it asks for a refresh; it hears
of no change and no save, so those asks never reach it. Asking only about documents that had been sent would
leave it no way to give diagnostics at all, which is why
[#432](https://github.com/hexide-io/HexIDE/issues/432) was closed rather than fixed.

A document pull answered `-32801` (ContentModified), or `-32802` (ServerCancelled) unless
`data.retriggerRequest` is `false`, is retried after 250 ms, doubling to a 4-second cap (#2209).
Each attempt is a separate request in the protocol inspector. A change, close, newer pull or connection
replacement stops the old retry loop; a changed document gets its own fresh pull.

Unless workspace diagnostics are offered, closing a pulled document clears its marks under the same gate
that checks and publishes answers.
The reopen regression distinguishes the initial answer from the reopen answer: #963's empty final
publication was the close's clear, observed before the reopen answer had arrived because the test mistook
its identically labelled initial answer for the fresh one. Its failure trace labels that empty clear.

`workspace/diagnostic` requests closed-file findings when the provider declares `workspaceDiagnostics`.
It runs after initialization, diagnostic refresh and document close, with held result IDs and the provider
identifier. A new trigger cancels the previous request. Full reports replace closed-file findings,
unchanged reports retain them, and omitted URIs are cleared. Open files retain their per-document pull
authority. Closing a file retains its last findings until the workspace answer replaces them (#4263).

---

## Routing: which server gets which document

Language & Debug Servers refreshes each server's tracked open-document count after document opens
and closes, including the close half of a rename (#2485). Startup alone is too early: the first
`didOpen` follows the running-state notification. This applies to Full and Incremental sync alike.

Two questions the protocol keeps separate, and so does HexIDE:

- **`extensions`** — which files a server *serves*. This is what routing reads, for every document.
- **`languageId`** — what that server wants those files *called* on the wire. It routes nothing on its own.

**HexIDE holds no global opinion about what a file is.** The identifier sent for a document is the one the
*receiving server* declared, not a project-wide constant. That is why the same file can be offered to two
servers under two different names, and why a server keying its state on the identifier stays coherent. An
extension no entry claims routes nowhere, and the document opens with language features absent. That is an
ordinary outcome, and nothing reports it as an error.

**Every form, module and class carries an extension on the wire**, including one with no file yet (see
*Naming a document* above), so there is one rule and no exception for HexIDE's own documents. That was not
true until [#273](https://github.com/hexide-io/HexIDE/issues/273): a form or module used to be named
`vb6://form/Form1` or `vb6://module/Module1`, which carries no extension, so routing had a second branch that
read the scheme instead, and a server's `languageId` doubled as a claim. A VB6 server attached as `vba` rather
than `vb6` therefore started, initialized and was never sent a document
([#277](https://github.com/hexide-io/HexIDE/issues/277)). The scheme branch, `SchemeLanguageOf`, and the
identifier as a claim are gone.

### Projects opened by an add-in's project type

The opener carries `ProjectDefinition.ContributedBy`, the owning add-in's manifest id, into the document
session. If that add-in registered any servers claiming the document's extension, those servers alone
claim the project member (#5055). The bundled server, configuration entries and other add-ins' servers
neither start for nor receive that document. Requests, changes, saves and closes use the same claim.

If the owner is null, or none of its servers claims the extension, ordinary extension and membership
routing applies. HexIDE's own projects (including `.vbp` groups) and carried files keep that routing.
The registration's `AddinId` identifies the owner; `Origin` remains the display title.

A configuration entry can also displace the bundled `hexide.vb6` entry
([#5384](https://github.com/hexide-io/HexIDE/issues/5384)). After the project-owner route, for each extension,
the bundled entry is excluded if another entry with no `AddinId` claims that extension, establishes VB6
through `DocumentLanguage.EstablishesVb6`, and ranks above the bundled entry's current priority. Members
and carried files use this rule before the membership and carried `.cls` content gates. Unclaimed
extensions stay bundled; equal or lower priorities, a LaTeX `.cls` claim, and add-in entries outside their
own project type keep ordinary routing. Overriding `hexide.vb6` itself displaces nothing. A displaced
bundled entry never starts unless it still claims another opened document.

### The one place the identifier still counts: a project's class modules

The `.cls` collision ([#279](https://github.com/hexide-io/HexIDE/issues/279)) is the worked example: a `.cls`
is a VB6 class module *and* a LaTeX class file. A lone `.cls` claim therefore cannot be read as "serves VB6"
— a real LaTeX server claims it too, and routing a VB6 module there would have it parse Visual Basic as
LaTeX and report confident nonsense about the developer's own source.

So **a member of the project** is offered only to an entry whose claim establishes VB6
(`DocumentLanguage.EstablishesVb6`): one that claims a VB6 extension no other language uses — `.bas`, `.frm`,
`.ctl`, `.pag`, `.dob` or `.dsr`, every VB6 source extension but `.cls` — or that declares the identifier
`vb6`. The gate is applied to every member, and it only ever bites on `.cls`: on any other VB6 extension the
extension that matched already establishes VB6. It is deliberately about *VB6's* unambiguous extensions.
Stated loosely as "an extension no other language uses", it would admit a Markdown server through `.md`.

**A file the project carries is not a member** and normally routes by extension. For a carried `.cls`,
a VB6 entry (as established above) receives it only when its first non-blank line equals
`VERSION 1.0 CLASS`, case-insensitively (#279). Other claimants still receive it by extension, or it
opens without language support if none claim it. The registry records the content check at open/reload;
edits do not change routing until the next open. Project members and other extensions keep their existing
routing.

**Membership is stated by whoever opens the document, not worked out by the router.** The code window opens
members and says so; the carried-file editor opens carried files and says not. The registry remembers the
answer for as long as the document is open, and routes its changes, its close, its save and any re-open by
the same record, so a server that starts later cannot be handed a document it was never offered. The router
deliberately holds no model of the project, and the two ways it could have answered for itself both fail:
parsing the project and document names back out of an `untitled:` name, which nothing is allowed to do, or
matching paths, which cannot see a document that has no file. It is an overload of `OpenDocumentAsync`
rather than a defaulted argument, because a defaulted `bool` would compile at every existing call site and
silently change what each one meant.

Two behaviours changed with this, and both are narrower than before:

- An entry that claims `.bas` and nothing else no longer receives forms and classes. The scheme branch used
  to hand it every VB6 document.
- An entry that declares `languageId: vb6` and claims no VB6 extension receives nothing. Declaring `vb6`
  narrows a claim on `.cls`; it does not make one.

**What was overturned on the way, and it is worth knowing because the guards said otherwise.** The `.cls`
gate used to live inside the scheme branch. Once documents stopped being named `vb6://`, that branch could
no longer be reached, so the gate silently went with it and a LaTeX server would again have been offered
class modules. Both existing guards stayed green, because both opened `vb6://module/Module1`: a name with no
extension routes nowhere, so "the LaTeX server did not receive it" held without ever reaching the rule.
Building the member gate before deleting the branch is what showed it. The guard
`ALatexServerClaimingClsIsNotOfferedVb6Modules` now opens `untitled:Project1/Class1.cls` against real texlab,
and `DeclaringTheLanguageWithoutClaimingAnExtensionNoLongerRoutesAnything` pins the second behaviour change
above so it reads as a decision rather than an accident.

### When the workspace moves

A project's first save, setting another project as the startup project, and Save Project As all move the
workspace root, and a root is sent once, at `initialize`. So the running servers are stopped and started
again at the new root, and **every document still open is opened again on each restarted connection that
claims it**, with its latest text, before any change to it is forwarded
([#469](https://github.com/hexide-io/HexIDE/issues/469)). Without that, a restarted connection holds nothing,
and every document except the one whose opening noticed the move goes silently dark. The re-open is driven by
the registry's own record of what is open rather than by the document that triggered it, because the
teardown stops every server and the triggering document's claimants are a smaller set. The root is checked
after a project save has assigned the `.vbp` its path and when the startup project changes, as well as when a document opens (#1051). Saving only the project file therefore restarts
and reopens the held documents immediately; no new editor needs to open. An unchanged root does not restart
anything, and failed entries remain failed. Reloading from disk holds the startup project's definition until
its replacement is loaded, so an unchanged directory never passes through a rootless workspace and
restarts no server (#4044). If reopening fails, the hold ends as an unload: the remaining startup
project (or no project) supplies the root, with one workspace-change notification.

### Real-server close and teardown coverage

`RealServerShutdownTests` reads retained wire bodies for non-empty diagnostics before closing and
for publications after `didClose`, then asserts the observed integer exit code after normal
`StopAsync` teardown. The six foreign servers on standard I/O and the bundled server exited 0 on
Linux (2026-11-04, #491, and 2026-12-13 for gopls, #6948). Texlab and gopls retain their diagnostics
after close. The JSON server publishes nothing within three seconds. Rumdl, clangd, ruff and the
bundled server publish empty sets. PowerShell Editor Services 4.7.0 also clears the closed document's
diagnostics and exits 0 over the pipe on WSL. See [the teardown measurements](foreign-language-servers.md#normal-teardown-and-document-close-2026-11-04-491)
and [the pipe tests](foreign-language-servers.md#powershell-editor-services-over-a-named-pipe-6949).

### Transports

`stdio`, `pipe` (named pipe, connecting or listening), `websocket` (connecting by default, or listening with `websocketRole: "listen"`) and `tcp` (connect or listen via `tcpRole`) are all supported. The foreign suite
drives real servers over `stdio` and PowerShell Editor Services over `pipe` in connect mode.

Cancelling a WebSocket listener observes the pending HTTP accept even if it faults after the
cancellable wait ends (#4833). Closing the endpoint does not leave that task for the finalizer.

TCP uses `tcp://host:port` endpoints and Content-Length framing in both directions (#386).
Listen uses `localhost` (IPv4 loopback) unless an explicit IP address is named. A non-loopback
bind exposes the unauthenticated connection to that network. Optional launches share the pipe
process-lifetime rules and workspace placeholders, adding `{host}` and the actual `{port}`.
`TcpLspTransportTests` reads initialize wire frames over real loopback sockets in both roles,
and exercises a launched server dialing a port allocated by the OS. See
[configuration](language-servers.md#tcp-language-servers).

On Linux and macOS, an absolute `pipeName` connects verbatim to a Unix domain socket path, including a
raw socket peer; a bare name becomes `/tmp/CoreFxPipe_<name>`. Windows uses Windows named pipes.
`NamedPipeLspTransportTests` pins the absolute-path round trip against a raw Unix socket on non-Windows hosts.

Named-pipe process-notice and workspace-argument tests await the specific stderr/exit/close callbacks, with a
two-minute safety bound for a loaded runner (#892). A timeout names the callback still awaited and
reports scheduling uncertainty; it does not establish that the server omitted an exit code.

Stdio process logs include the configured server ID as a structured `Server` property and in the
rendered message for startup, start failure, stderr (Debug level) and exit. Direct transport callers
that supply no ID use the executable name. The identity test's process waits for an `exit` frame
before writing stderr and exiting, so startup/job assignment finishes before it can exit (#2347).
A ping response confirms it is serving requests before the test releases it.
The test awaits each server's matching log callback with the shared two-minute safety bound and
reports received logs on timeout.

Launched pipe servers can receive HexIDE's process ID through `{pid}` in `arguments` (#406),
with or without an open workspace. A server can use it to watch its owner and exit after an unclean
IDE shutdown. On Windows, both stdio and launched pipe servers are assigned to the shared
`ChildProcessJob` kill-on-close job immediately after launch. The OS ends assigned processes and
their subsequent descendants even when HexIDE is killed without shutdown or disposal. Assignment
failure fails the connection and tears down the launched process; externally owned pipe servers
are never assigned. `Process.Start` cannot start suspended, so children spawned before assignment
are outside this guarantee. On Linux and macOS, `HexIDE.LspGuard` starts each launched server
in its own process group with inherited stdio. Every 500 ms it checks whether its parent has changed;
after an unclean IDE exit, or when the server exits on its own, it leaves the group and sends SIGTERM.
It returns as soon as the group disappears, or sends SIGKILL after at most 500 ms (#4152).
Leaving the group lets it preserve a naturally exiting server's exit code. Normal shutdown still attempts the
protocol first; a guard left after the transport's grace period is terminated with its group. Externally owned
pipe servers are never guarded. Descendants that deliberately leave the group are outside this guarantee.
The lifetime tests kill the owner without disposal and check both server and child on Windows,
Linux and macOS; Unix clean-exit tests also check children that accept or ignore SIGTERM and the
server's exit code. The helper runs with its own dependencies and runtime configuration.
Clean shutdown continues to terminate launched servers. See
[configuration](language-servers.md#placeholders-in-arguments).

The transports do not carry the same framing, and the difference is load-bearing rather than incidental: the three
byte-stream transports delimit messages with a `Content-Length` header, while a WebSocket carries message
boundaries itself and must therefore send **one JSON-RPC message per Text frame with no header at all**.
Both directions of that are asserted against a real socket in `WebSocketWireShapeTests`, including a proof
that the header framing genuinely would appear if the wrong handler were used — without which the
assertion would be guarding against nothing.

---

### Contributed server settings

An add-in's contributed servers keep their settings in the user's `settings.json`, under
`languageServerSettings` keyed by server id (#4307). Resolution is per id: a user's object is used whole. Without one, the
add-in's own entry `settings` (#4255) apply, with what a profile may add to them, and otherwise settings are absent.
Writes never change a profile or use an add-in's data folder.

**What a profile may add is what the add-in names.** A profile's settings-defaults payload can hold objects under that same
key. HexIDE takes the values the add-in lists in `AddinLanguageServer.ProfileSettings`:

```csharp
new AddinLanguageServer(entry)
{
    ProfileSettings = ["/myserver/hints/enabled", "/myserver/formatting/indent"],
}
```

- Each is a JSON Pointer into the server's settings object, with `~1` for a slash in a name and `~0` for a tilde. Names are
  matched exactly, capitals included. A registration with something else throws `ArgumentException`.
- A value is text, a number, `true`, `false`, `null` or a list of those. An object is never taken, so name each setting in it.
- They're meant for settings of taste, such as hints or formatting. Leave the others to the user.
- An add-in that names none gets nothing from a profile. What is left out is logged by name, without its value.
- When the user has written `settings` for the server in `lsp-servers.json`, a profile adds nothing to them.
- If the profile's object for the server holds text that can't be read (half of a surrogate pair), nothing in it is used, and the
  log and the Language & Debug Servers window say so.

An add-in that also has to run in a HexIDE without this member asks for it by name,
`typeof(AddinLanguageServer).GetProperty("ProfileSettings")?.SetValue(server, names)`. Written in an initializer instead, the
method that holds it can't run there at all.

`IAddinServerConnection.GetSettings()` returns this connection's resolved object or `null`.
`SetSettingsAsync(JsonElement, CancellationToken)` accepts only an object, saves it in the user's layer,
and uses the registry's existing settings-update path to send `workspace/didChangeConfiguration` when
changed. A connection has no server-id argument and cannot write another server's settings. After removal,
a write throws `ObjectDisposedException` without saving. `workspace/configuration` resolves these objects
through the same section and dotted-path reader as file entries; missing paths return `null`.

Tools → Options → Add-Ins → the add-in lists its servers by display name with read-only, indented JSON.
Settings from the add-in or a profile are labelled **(default)** and absent ones **(none)**. **Reset** is enabled
only with a user object: it removes that object immediately, independently of Options' OK/Cancel,
and notifies a running server with its fallback (the entry's settings with the profile's values, or `{}` when there are none).
Scripted peers in `AddinServerRegistrationTests` check configuration answers and received notifications;
`OptionsViewIntegrationTests` checks the rendered JSON and Reset button. The live RDCore add-in check
follows once it calls `SetSettingsAsync`.

### Add-in server trust

Add-in-contributed servers re-check the contributing add-in’s enabled state, consent and active
revocation list before launch, including after its own asynchronous gate returns (#3177). A refusal
names the add-in in the connection attempt. Disabling an add-in or revoking its consent unregisters
its servers immediately; already loaded in-process add-in code still requires a restart to unload.

### Projects waiting for their code-trust answer

A project holding code from outside this computer that hasn't been allowed, or naming a member its load refused, is
held until a code-trust answer clears it (#7484, #6907; `untrusted-code`'s spec and
[untrusted-code.md](untrusted-code.md)). So is the path each refused member or group project names, and any folder
holding it, which none of the project's folders holds (#7632). The registry asks `ILanguageServerReach` before it tells
a server anything:
- **Claimants leave out held servers.** `ClaimantsFor` drops a server not HexIDE's own from a held project's document,
  so no open, change, save, close or request reaches it. File operations and the IDE's watched-file notices are
  filtered the same way.
- **The registry asks again as each document is sent, and as each server finishes starting** (#7906). A server is chosen
  before it starts, and a start can wait for a person, so a project can come to be held in between. A server whose
  handshake named that project's folder is told the folder has gone, or is started again if it doesn't hear of folder
  changes or was rooted there. If that start names it too, the server is stopped and stays so until what servers may be
  told changes.
- **A connection that comes back asks for each document it would open again.** A project can come to be held while a
  WebSocket connection is down. Its documents are then forgotten on that connection rather than opened, so nothing else
  names them either, and an answer opens them with the text they have then.
- **So are the connection's own watches** (#7632). A server can register a watch on any folder it names, and what the
  connection's disk watcher sees there goes to the server without coming back through the registry. So the registry
  hands each connection it makes its own held check, and the watcher asks it as each batch is sent. An event held back
  isn't replayed once an answer clears the project: the server hears of later changes only, and may have to rescan.
  A trial launch from the Language Servers window has no registry, so its watches aren't held back for the seconds it
  runs.
- **The workspace a server is given is the told one.** The factory hands a server not HexIDE's own `ReachWorkspace`,
  which leaves held projects and any folder holding one out of its root, folders, working directory and artefacts.
- **HexIDE's own server is the located binary,** with HexIDE's arguments, stdio, no environment and no working
  directory, not whatever entry uses the bundled id.
- **The question comes after the open.** A document goes to the servers it may reach first, so HexIDE's own server
  never waits on the question, which the opener doesn't wait on either.
- **An answer is heard through `Changed`.** On it, cleared documents are opened, folders are sent again, a question
  passed over is asked, and a server already told about a project that has since come to wait is restarted on the
  told workspace, or left waiting when only held documents claim it.

## Reading the conversation

Conversation exports ask before replacing any existing messages or derived manifest file, naming both
when both exist. Declining writes neither file. Automation exports each use a fresh temporary directory,
so a later export preserves earlier returned files (#2504). The broader
[file-safety audit](file-safety-audit.md) records the remaining write-path risks.

**The protocol inspector is how you see what crossed the wire**, and it is the answer to the question a
diagnostics list cannot settle: whether a request was even sent, what came back, and how long it took. A
`Tools → Protocol Inspector` tab shows one interleaved timeline across every attached server; the same
record is reachable from automation through `list_lsp_messages` and `get_lsp_message`.

In Debug builds, `get_lsp_capture_state` reports `connections` from the capture and `servers` from the registration
list (#7608). A server can appear in `servers` before it connects. Its `state` and last-step `detail` can explain a
wait for the project's code-trust answer. When `list_lsp_messages` finds no connections, its note includes any such
details. If other connections exist and the requested id belongs to a server the capture has never seen, the note
identifies that registration and gives its last-step detail or the file extensions it claims. A failed server's note
adds that opening a document doesn't start it again, and that the Language & Debug Servers window can restart it.

Envelopes — direction, method, id, size, outcome, latency — are recorded for every connection
**always**, without arming anything and without retaining any document content. Bodies are kept only for a
connection that has been armed, except each connection's handshake, which is always kept because it cannot be
captured after the fact: the `initialize` request, its reply and `initialized`. The handshake names the
workspace's folders. Nothing else is kept unarmed, not even the `didOpen` of the document whose opening
started the server, though the tap copies a connection's first few frames before it can tell which of them
is the handshake (#7066). `--capture-lsp` arms everything before the first connection exists.
Captured request and notification bodies are stored before their envelopes become visible to readers
(#4839). Retention limits can still evict or refuse bodies.

The grid stays fixed until Refresh. While the tab is visible, its pending indicator polls a monotonic
entry counter every half second, without copying the record. The count covers all connections regardless
of the selected filter and survives eviction or clearing; Refresh resets its baseline. Replies completing
an existing request do not add an entry to this count.

### Workspace names in a shareable conversation

HexIDE assigns the `workspaceFolders[].name` it sends in `initialize` the same session pseudonym as
that folder's URI segment (#397). The server still receives the real URI so it can access the workspace;
the exported conversation pseudonymises that URI with the same mapping. This name is assigned at the
source, so even the raw handshake contains the pseudonym rather than the project's display name.
The IDE's exports always enable redaction; callers supplying a non-pseudonymising redactor retain the
original names.

Body redaction remains textual, including for a body the client cannot decode. It adds no sweep for
occurrences of the project name. **A name a server echoes back in its own fields is outside this fix** and
may survive export; review the preview before sharing it.

**A server's configured settings are the one structural step** (#7114). A registration's
`initializationOptions` and `settings` come from `lsp-servers.json`, where some servers take a token, and the
client sends them in `initialize`, in `workspace/didChangeConfiguration` and in its reply to
`workspace/configuration`. In an export, the inspector's copy and a redacted fetch, each string or number in
them is replaced whole by a pseudonym, as a launch argument is. The keys, the nesting, `true`, `false` and
`null` are kept, so a reader can still see which settings were sent. Only those bytes change. A carrier that
can't be read whole, because the frame limit cut it short or it isn't JSON, is withheld, since the text rule
alone would let a token through. A value the server echoes back is not covered.

The shared body rule also replaces plain absolute drive-letter, UNC and Unix paths in prose (#2205),
using the same segment mapping as `LocalPath`. Before that pass, the user profile and temp roots are
replaced literally with `<home>` and `<temp>`; Language Servers reports also register every open project
and connection workspace root as `<workspace>`. Longest roots win, including slash, backslash, Windows
case variants and percent-encoded URI spellings, so spaces in these roots cannot disclose an account name.
Quoted paths can contain spaces; remaining unquoted paths stop at whitespace and prose punctuation. Language Servers reports apply this rule to failure details and
configuration problems as well as capabilities. Relative paths and unquoted paths containing spaces outside the known roots are
ambiguous in prose and are outside this guarantee; review reports before sharing.

### A request and its answer are one row and two bodies

A response completes its request's entry rather than making one of its own. That is right for a timeline
whose whole job is to be read in order — showing both would double every exchange — and it is why sequence
numbers have gaps: the response consumed one and nothing displayed it.

**The reply's bytes were dropped along with the entry, and that was a defect rather than the same
decision** ([#429](https://github.com/hexide-io/HexIDE/issues/429)). No answer could be fetched by any
surface: not a hover's contents, not an error object's code, and not the `InitializeResult` that decides
what every later message is allowed to be. Reading a foreign server's capability table meant writing a
second client and driving the server from outside the IDE — which is exactly the work this inspector
exists to abolish.

The answer now keeps the sequence it was already allocated, so the gap is the address:

| On the request's row | Means |
|---|---|
| `answerSizeBytes` | How big the reply was. Recorded **whether or not bodies are being kept** — size is metadata, so it belongs to the tier that is always on. |
| `answerSequence` | Where the reply's body is. Present only when one was retained, so a row that has it can always be read. A row with an `outcome` and no `answerSequence` may be an unretained answer or a local cancellation, timeout, or abandonment. |

Pass `answerSequence` to `get_lsp_message` and the reply comes back with `isAnswer`, `answerTo`, and the
request's method — a response carries none of its own on the wire. In the window, both halves appear under
the one row, separated by a rule stating the reply's size; they are never joined, because two JSON
documents run together are not a third one.

`export_lsp_conversation` writes a line per **frame** rather than per envelope for the same reason: the
format's claim is that it replays into a client, and a conversation with every reply missing replays into
nothing. The reply's manifest row carries `answerTo` and the opposite direction.

The Outline tool window (View → Outline) consumes document symbols for the active code or carried-file
editor. It preserves hierarchy, accepts flat replies, follows the caret, navigates to selection ranges,
filters by kind while retaining ancestors, and refreshes after edits independently of diagnostics (#1992).
Symbol refreshes flush only unsent edits; an unchanged buffer sends no `didChange`, so diagnostics
cannot feed a change/request loop. A diagnostic-driven symbol update also cancels the Outline’s pending
refresh for that edit. It displays the server’s structure; it does not infer missing symbols or regions.
Symbol `detail` appears beside the Outline name and is included in its automation name, without changing
the identifier or document order (#4783). The code window’s General Procedure list formats Property Get,
Let and Set details (or the bundled server’s accessor suffixes) as `Value [PropertyGet]`,
`Value [PropertyLet]` and `Value [PropertySet]`, ordered by name then Get/Let/Set, as
[measured in VB6](vb6-fidelity-oracle/the-procedure-boxs-entries-for-a-propertys-accessors.md). Each displayed entry maps to its own
symbol for navigation and selection across refreshes. Other details do not appear in that list.

Signature help asks eligible document claimants concurrently within one shared one-second budget
(#2027). A typed `(` or `,` goes only to servers advertising that character in
`signatureHelpProvider.triggerCharacters`; explicit parameter info asks all claimants. The highest-priority
non-empty answer received within the budget wins (registration order breaks ties). Empty answers and
servers exceeding the budget contribute nothing; signatures from different servers are not merged.

For folding ranges, document symbols, formatting and rename, the highest-priority claimant that
advertises the capability supplies the single answer (registration order breaks ties). Each other
advertising claimant records a `NeverSent` entry naming the winner's registration id and the capability,
once per capability per connection. These routing notes also appear in exported conversations.

The editor flushes its debounced document change before requesting completion (for both letters and
advertised triggers) or signature help, so the server receives the current typed text first (#2227).
Document formatting (including format-on-save) sends the editor’s Tab Width as `options.tabSize`
and `insertSpaces: true`, matching the editor’s conversion of tabs to spaces (#2669). A carried file sends what its
own lines indent with instead, and those two only when nothing in it says (#8327). It also sends
`insertFinalNewline: true` when the file ends with a line end, since a server may drop it otherwise (#8339).
Wire tests cover widths 2 and 8 with both `insertSpaces` values; editor delegation tests cover
both widths with spaces. Format Selection appears beside Format Document in the code editor's
context menu. It requires a nonempty selection and a claimant advertising
`documentRangeFormattingProvider` (boolean or options object). The highest-priority advertiser receives
`textDocument/rangeFormatting` with the selection's zero-based UTF-16 range and the same formatting
options. The client declares `textDocument.rangeFormatting` at initialization. Returned edits use
Format Document's guarded path: one undo step, with IDE-only header and member attribute lines protected.
The keymap command `FormatSelectionCommand` has no default shortcut.

On-type formatting transfers typing to the declaring server (#2672). Only the highest-priority running
document claimant declaring the typed character in
`documentOnTypeFormattingProvider.firstTriggerCharacter` or `moreTriggerCharacter` receives
`textDocument/onTypeFormatting`, after didChange is flushed, with the post-typing UTF-16 position
and configured formatting options. For a claimed newline, Enter immediately inserts the document's
line break and the current line's indentation, skipping HexIDE's closer and keyword correction.
Without that trigger, the local Enter behavior stays unchanged. Other declared characters also request
formatting after typing; the editor has no local quote or bracket insertion to suppress.

A request has a 250 ms budget and sends `$/cancelRequest` on timeout. On timeout or failure for
newline, the editor applies the indentation local Enter would supply, without a closer or keyword
correction (#4057). A successful empty or null server reply leaves the initial indentation unchanged;
other triggers have no fallback. The fallback uses the same document, version, view, generation and undo
group guards as server edits and continues the line break's undo group. Replies are discarded if the
document version or identity changed, even when an intervening edit restored the same text. Accepted edits use the guarded formatting writer, map the
caret through insertions/replacements, and continue the typing undo group so typing and formatting
undo together. An edit reaching the caret keeps it on the corresponding line of the replacement: count
line breaks from the old edit start to the caret, then stop before the next line break in the replacement
(or at its end). Later insertions at that boundary do not move it past the body into a closer.
Same-position insertions retain server array order, including for Format Document.
No undo group stays open while awaiting a server. A detached view discards its answer.
`OnTypeFormattingTests` drives a scripted server through headless keyboard input; a live IDE check is
still needed for the editing gesture and rendering.

Automation's `type_text` keyboard mode and `press_key` wait for this work through applying or discarding
the edits before reporting the caret (#3657), alongside completion and parameter info. The automation
budget is 2 s per key; reaching it adds a warning that a popup or formatting edit may still arrive.
A key with nothing pending adds no fixed delay. The formatting request's own 250 ms budget is unchanged.

Completion requests use the start of the identifier around the caret, including for Complete Word,
so servers that filter by the preceding word return the full list for that context ([#3340](https://github.com/hexide-io/HexIDE/issues/3340)).
The editor keeps that list visible and matches the whole word around the caret, using only whole-word and
prefix matches. A list opened by typing a letter in the VB6 code window leaves the match unselected.
A position after `.` or `(` stays after that punctuation.

Completion asks every document claimant concurrently, with a shared **one-second popup budget**.
It returns when all answers arrive or that budget expires, taking only answers received in time. Items
with the same ordinal label and kind collapse to the higher-priority claimant's item, with registration
order breaking ties; its detail and insertion text stay intact. Advertised trigger characters are unioned
for the document, and typing a trigger asks only its advertisers. Letters retain the ordinary completion
route. A late answer is dropped rather than moving selection in the open popup; a debug log and a
`textDocument/completion` inspector note record that it was answered after the popup opened. The
underlying request keeps its normal cancellation and 30-second deadline. The popup delay and
arrival timestamps share an injectable `TimeProvider` (the system clock by default), so budget tests
advance time explicitly rather than waiting on the runner’s clock (#2200).

Before committing pasted frames, run `bash scripts/check-tree-hygiene.sh`: its path scan rejects
Windows user-profile paths regardless of case, slash direction, or a percent-encoded drive colon.
Use synthetic paths outside a user profile in fixtures. Windows clone roots under `Repos` warn
about portability; installed tool paths remain allowed (#366).

**This replaced an interposed debug proxy** (`HexIDE.LspProxy`, reached by setting `VB6_LSP_DEBUG_PROXY=1`),
which relaunched the server underneath a byte-forwarding process that wrote every frame to its own stderr.
The inspector reads strictly more, and the difference is not one of convenience:

| | the proxy | the inspector |
|---|---|---|
| Reached by | an environment variable and a restart | always on |
| Covered | `stdio` only | every transport, including `websocket` and named pipes |
| Retrospective | no — it had to be running already | yes |
| Requests never sent | invisible: nothing crossed the wire | recorded, with the capability that declined them |
| A message this client could not serialize | invisible for the same reason | recorded as never sent |
| Standard error and the exit code | its own stderr, mixed with the frames | on the same timeline, attributed per connection |
| When bytes actually reached the server | seen, as it sat on the bytes | `stdio` and named pipes: when the first write began and was flushed through, when the first read began waiting, and when the first bytes came back |
| Several servers at once | one proxy per server, one log each | one timeline, filterable |
| Output | a text log to read by eye | a grid, a redacted export, and an automation surface |

For a named-pipe server HexIDE launches, both stdout and stderr are redirected and drained. Their lines
appear verbatim on the connection's timeline as Received entries of kind `StandardOutput` and
`StandardError`, respectively, including when startup fails before a pipe exists. The inspector,
trace copy and `list_lsp_messages` distinguish the streams; these entries have no protocol body.
Attaching to a process started elsewhere cannot observe its output or exit code.

**"Sent" is when a message was serialized, not when its bytes reached the server.** Between the two sit
StreamJsonRpc's pipe writer and the loop that copies it into the channel, and a message held anywhere there
looks, from the timeline, exactly like a server that received it and said nothing. So the `stdio` and
named-pipe transports tap their channel and add four lifecycle entries, once each per connection: `began
writing N bytes to the server`, `the first N bytes reached the server's channel` (the write's flush returned),
`began waiting for the server's first bytes`, and `the first N bytes arrived from the server`. They carry their
times like every entry, so `list_lsp_messages` shows them. A server that answered nothing to `initialize`, then
died of SIGPIPE the moment the connection was torn down, is the case they were written for (#390): the four
say whether the request left this process and whether anything came back. `websocket` frames whole messages
and has no such gap to observe.

The foreign-server diagnostics waits in the lazy-start, configuration-file and untitled-document tests
also inspect this record while waiting (#449). A captured non-zero process exit fails with the connection
id, exit code, outstanding request names (including requests abandoned when the connection closed), and
the conversation, rather than waiting out a diagnostics timeout. A clean exit or an exit on another
connection is not classified as that failure. This adds no retry and does not establish the cause of the
intermittent SIGPIPE.

The in-memory pairs in `ServerApplyEditTests`, `TheTapStaysOutOfTheWayTests` and
`RequestFailureLoggingTests` share `WireDiagnosis` (#3520, #3908, #3677).
`SilentServerTests` also taps every reconnect and diagnoses its 20-second waits (#4446), excluding
intentional handshake abandonment, stop and stand-in closure from unexpected-drop failures. A connection drop during a test
fails with a `#3520:` diagnosis: elapsed time, test-token and thread-pool state, disconnect reasons,
client logs and the last 4 KB read by each stand-in. The snapshot precedes deliberate teardown; it adds
no retry and does not identify the cause of the intermittent CI drops by itself.
`BundledServerRespectsTheIdesRegionsTests` captures the real server conversation for publish waits
(#4430, #4446). A timeout or captured process failure includes methods, directions, outcomes and
details, client logs and process liveness; exit notices retain the exit code. These failures use the
same `#3520:` prefix and keep the existing deadlines.

Transport wait failures also report `RunnerLoad` history (#4465): in-memory wire diagnoses (#4446),
first `publishDiagnostics` waits (#4430), child-process notices (#4201), and the WebSocket listen
handshake/frame exchange (#4462). One background thread samples every 250 ms, retaining 150 seconds
of dispatch delay, pool threads and queue size, process CPU share, GC pauses and lock contention.
The summary covers the wait window (capped at 150 seconds), including work still queued, and current
minimum/available threads and processor count. The WebSocket failure names the pending step. This is
test-only evidence for distinguishing runner starvation from transport-specific failures; it changes
no timeout, retry or product behaviour.

The untitled-document tests drain and poll for clangd's URI refusal, with a five-second deadline, before
asserting on standard error (#2269). Diagnostics arriving does not mean the independent stderr reader
has finished recording those lines. The ruff test checks watched-file negotiation alongside pull diagnostics (#456).

A stdio server that exits before its Windows job assignment completes still supplies its stderr and
exit-code notices (#2752). A refused assignment is ignored only if the process has already exited;
a refusal for a running process still fails the connection rather than leaving it outside the job.
`StdioProcessNoticeTests` drives both exit/assignment orders with a shell waiting on stdin, and injects
the native assignment failure after waiting for exit, so this regression also runs on Linux.

The one thing the proxy could do that the inspector cannot is observe a client so broken it never reaches
its own serializer — a failure outside the process is immune to a tap inside it. That was worth one
mitigation rather than keeping the whole thing: a serialization failure is now recorded as a never-sent
entry, and an inbound frame this client cannot decode is recorded with its bytes rather than lost.

**A second thing went with it, and it was not a logging feature.** The proxy had a `--ws-server` mode that
listened on a port and bridged a WebSocket to a freshly spawned stdio server, moving opaque bytes in both
directions. It logged nothing useful — connection events only — but it was the only WebSocket server this
repository could point the IDE at, so it was how the socket transport got exercised at all. Removing it
without replacing that would have left the transport untested rather than merely unlogged, which is why
[#382](https://github.com/hexide-io/HexIDE/issues/382) had to close first: `WebSocketWireShapeTests` stands
up a real socket server and asserts the framing. **What no longer exists is a runnable local bridge**, so
driving the IDE by hand over `ws://` now needs a WebSocket server of your own.

---

## Reference requests

The reference-request contract (`RequestReferencesAsync`) sends `textDocument/references` with the
caret position and `context.includeDeclaration: true`, gated on `referencesProvider` (true or options).
The registry uses `GatherAsync` and record equality to deduplicate URI/range pairs. Null results become
empty arrays. `FindReferencesAsync` preserves successful locations alongside per-server errors.
Shift+F12, Edit → Find References and the code editor context menu open the results pane in the
Immediate window's bottom group. When opened or brought forward for results, the pane grows to
show six rows, borrowing available document height above the document area's minimum (at least
120 DIP), then height from sibling tools in the same dock down to their minimums. Call Hierarchy
and Type Hierarchy use the same policy. A sufficiently tall slot keeps its exact proportion; growth is saved with
the layout (#3094, #3114). Call Hierarchy's Edit and code context entries use separate localized
menu labels with access keys in Latin-script packs; its pane title has no access key marker.
Each search replaces the list, grouped by module in project order,
with line numbers and the returned range emphasized. Enter or double-click navigates through
`EditorService.NavigateTo`; empty answers and server errors appear as localized rows. Result rows
expose their module, line number and line text as their accessible name.
When no running server for the document offers references, the pane instead names the document
and explains that Find References is unavailable; no request is sent. The command stays enabled
so its menu and shortcut explain the missing provider (#3758). A server still initializing is not
running for this check. An empty answer from an available provider still shows “No references”.
`FindReferencesToolViewModel.ShowLocations` fills the same pane without a request, for code-lens callers
(#2906). Binding remains the server's responsibility.

## Type hierarchy

Type Hierarchy follows Call Hierarchy in the code context menu and Edit menu (#4056). It is enabled
only when a running server for the document offers `typeHierarchyProvider`. The client advertises
`textDocument.typeHierarchy` and sends `textDocument/prepareTypeHierarchy` at the flushed caret.
Each prepared item becomes a root in a reusable results pane beside Immediate. Each type has Subtypes
and Supertypes groups; opening a group requests that level once from the server that supplied the type,
using the original item, including `data`. Returned types have their own independent groups. Empty
prepares and groups show a localized empty row; request failures name the owning server. Enter or
double-click navigates a type to its URI and selection range; group and message rows do not navigate.
The bundled VB6 server does not offer this capability. No relationships are computed in the IDE.
Menu access keys use free letters in each pack; English's existing menus leave no letter free in
“Type Hierarchy”, so its entries omit the marker.

## Commands and lenses

`textDocument/codeLens` is how a server offers an action against a range — the protocol's affordance for
*Run test* above a procedure — and `workspace/executeCommand` is how the client invokes it. They are
implemented as a pair because neither is useful alone: a lens carries a command, and a command with
nothing to trigger it is unreachable.

**Fetching and resolving are separate.** `RequestCodeLensesAsync` returns ranges without resolving
commands. `ResolveCodeLensAsync` resolves an individual lens when requested; a caller can pass a
cancellation token when visibility changes. The registry retains the issuing connection by object
identity, so equal lens values from different servers resolve independently. A copied or unknown lens
is refused by the registry. Already complete lenses need no round trip, and servers without resolve
support are not asked. The code window draws resolved lenses above their member lines and runs their commands on click.
The registry retains each command's producing connection by object identity too: declared commands go
to that server, and undeclared commands can run only that server's contributed client handler (#4258).
The visual spacer reserves ascent using the editor font metrics so the whole lens row fits above the member text.
Edits refetch lenses after the same 300 ms document-change debounce that triggers diagnostics pull,
after the new text is sent. The old labels remain until the replacement answer arrives. Options →
Editor → General offers **Show code lenses**, on by default and persisted with editor settings. Turning
it off removes the rows and cancels lens work, including server refresh requests; turning it on asks again.
**Run code lens** in the code context menu acts on the caret's line, offering a menu when several lenses
share it. `RunCodeLensCommand` is assignable in the keymap, with no default shortcut. It uses the click
handler, including supplied Find References locations. Selection and current-line backgrounds do not
cover lens rows; those retain the editor background (#2906).

`CodeLensSession` supplies the viewport scheduling layer for that editor work: it fetches a document's
lenses, resolves only starts inside the supplied zero-based visible line interval, cancels resolutions
that leave view, and discards late replies after cancellation, rediscovery or disposal. Completed lenses
are retained across viewport updates. `Changed` and `RequestFailed` are raised on the request context;
UI consumers must dispatch them. The code document owns the session and supplies its visible
line interval through the attached view as it scrolls. Detach suspends new viewport work while retaining pending requests and completed lenses; reattachment resumes it without rediscovery (#3082).
Tokens, folding ranges and inlay hints are also retained by the document, including pending requests,
so rebuilding the visual tree for a tool pane does not send new requests or discard the last answers.
An edit, URI change, hint setting change or server state transition invalidates those answers. A detached
view removes its subscriptions and discards late replies intended for its previous attachment.
A queued folding continuation checks cancellation again before touching the lens session, so a timer
that expired before detach cannot resume the detached view (#3205).

The client declares `workspace.codeLens.refreshSupport: true` and answers parameterless
`workspace/codeLens/refresh` with null. `CodeLensRefreshRequested` preserves the issuing connection through
the registry; active code windows refetch on that event. A suspended session only invalidates its answer
until a view resumes it.

The client also declares `workspace.inlayHint.refreshSupport` and
`workspace.semanticTokens.refreshSupport` and answers both refresh requests with null (#4254).
The issuing connection is preserved through the registry: only documents attached to that server
invalidate and refetch their analysis. Refresh bursts coalesce per document, including while its
refresh requests are pending. Code windows replace their cached hints and semantic tokens and repaint.
Carried-file editors draw diagnostics only, with no hint or semantic-token renderer, so a refresh
doesn't ask the server anything for them.

`editor.action.showReferences` fills the existing Find References pane from the locations in the third argument, without asking for
references again. Claimed commands use the contributed-command route below. Other lens commands use
the declared-command routing below; undeclared commands are logged once per command.

**A command is routed by who declared it, not by the document.** Every other request here is about a file,
so "which server" is answered by "which one claims this file". A command has no file. The only thing that
says who owns it is the list the server published in `executeCommandProvider.commands`, so that list is
the routing key — and a command no started server declares is not sent anywhere. Guessing would not fail
quietly; it would run something.

**Lenses combine across servers, and that is deliberate.** Two servers listing the same procedure as a
document symbol produce one duplicated dropdown entry; two servers offering a lens on the same line offer
two genuinely different things, and dropping either would hide something the user could have done.

## Inlay hints

The client declares `textDocument.inlayHint` and requests `textDocument/inlayHint` only from servers
advertising `inlayHintProvider` (a flag or options object). The highest-priority claimant returning nonempty
hints supplies labels for the whole open document after edits settle and after a connection starts. Edits
clear old labels and obsolete replies are discarded. String labels and label-part arrays render inline at
their reported positions in the theme's read-only text colour, honouring left and right padding, without
inserting text, affecting undo or adding caret stops. End-of-line hints stay at the line end. Empty answers fall back to the next claimant (#4253).
Options → Editor → General → **Show inlay hints** hides them and stops requests; it defaults on.

The bundled server supplies syntactic block-end labels (#1998), an explicit exception to the analysis
boundary below. Parameter names and inferred types still need binding and remain a backend's job.
The client consumes label text, positions and padding. `inlayHint/resolve`, refresh requests, tooltips,
navigation, commands and hint text edits are not supported or advertised.

## Inline values while debugging

The client declares `textDocument.inlineValue.dynamicRegistration: false` and
`workspace.inlineValue.refreshSupport: true`. It requests `textDocument/inlineValue` only when the server
advertises `inlineValueProvider` (a flag or options object), the interpreter is paused in the document's
module or the external debug adapter's selected stopped frame is in the document, and **Show inline
values while debugging** is enabled in Options → Editor → General (on by default; profiles can set
`showInlineValues`). This is an optional modern display, absent from VB6.
The first nonempty answer in server priority order supplies each pane's visible lines. The request
includes the stopped statement's line as `context.stoppedLocation`. The interpreter sends `frameId: 0`
because its debugger seam has no DAP frame id; an external session sends the selected frame's own DAP id
and line, including when a caller is selected in the Call Stack (#5049). RDCore's measured
variable-lookup reply is recorded in [#5014](https://github.com/hexide-io/HexIDE/issues/5014).

Literal text is displayed as supplied. Variable lookups use the provided name or text in the reported
range, search Locals with the requested case sensitivity, and reuse its formatted value. Expressions
use the provided expression or range text and `EvaluateWatchAsync`, never the Immediate statement
executor. External lookups use the selected frame’s non-expensive scope variables, and expressions send
DAP `evaluate` with `context: "watch"`, never `"repl"`. Only successful evaluations appear;
missing locals and unsuccessful evaluations are omitted.
Entries on a line are joined with `, ` after its text in the inlay-hint style. They add no document
characters, saved text, copied text or caret columns.

New stops, scrolling while paused, and `workspace/inlineValue/refresh` request fresh values (refresh
answers null). External sessions also refresh when the selected frame or its variables list changes;
unrelated adapter changes do not request values again. Continuing or ending the session clears them;
disabling the setting stops requests.
Obsolete replies cannot restore cleared values. The bundled server offers no inline values.

## Custom methods

`vb/builtinSymbols` is the VB family's own method, not an LSP one. Since #6215 the client doesn't send it. The Basic
provider asks it of its own server, under the `vb/` message prefix its grant allows, and lists the answer in the Object
Browser as the VBA library, through `IHexIdeHost.RegisterObjectBrowserLibrary`.
- **What the server advertises:** the bundled server still advertises the method under `experimental.vbBuiltinSymbols`,
  where the protocol says to put a method it doesn't define. Like every entry under `experimental`, the Protocol
  Inspector doesn't report it as unused.
- **The provider can't see capabilities,** so it asks whenever its server is running. A configuration that replaces
  the bundled server takes the provider's registration with it, and with that the library, so the Object Browser then
  says no provider offers VBA's functions.
- **A server that answers with an error** shows as the VBA library's error in the Object Browser. One that doesn't answer
  within 15 seconds shows as not having arrived.

### Tools for AI Chat

A server offers AI Chat tools and a context fragment by declaring (#4257):

```json
"experimental": { "hexide.chatTools": { "list": "<method>", "call": "<method>", "context": "<method>" } }
```

`list` and `call` are required and `context` is optional. The server names its own methods, so an existing
catalogue keeps its names. The shapes follow MCP's `tools/list` and `tools/call`:

| Method | Params | Result |
|---|---|---|
| `list` | `{}` | `{"tools": [{"name", "description", "inputSchema", "annotations": {"readOnlyHint", "destructiveHint", "hexide.runsCode"}}]}` |
| `call` | `{"name", "arguments"}` | `{"content": [{"type": "text", "text"}], "isError"}`; a non-text part is replaced by a note |
| `context` | `{}` | a string, or `{"text"}` |

- **`hexide.runsCode` is HexIDE's own annotation**, beside MCP's two hints. A tool that sets it to anything but
  `false` asks before every call, whatever its other hints say. A tool that runs the user's code should set it
  `true`. A tool without it is judged by `readOnlyHint` and `destructiveHint` alone, so a server that doesn't know
  the annotation can't mark a tool that runs code; it should leave such a tool's hints unset, which asks.
- **A named method stays a chat request.** It is sent only to the server that named it, and only as AI Chat's
  list, call or context request. Approval applies to a call whatever the method is called, so naming
  `textDocument/rename` gains nothing (`ServerChatToolsTests` drives exactly that).
- **The host decides approval.** On each call it lists that server's tools again and reads the tool's hints and
  the entry's `chatTools` from that answer, not from what the caller passes, and refuses a name the server no
  longer lists. Add-ins run in HexIDE's own process, so this keeps the decision in one place rather than
  sandboxing anything.
- **Only registrations made from a configuration entry or a consented add-in's** offer tools. A registration
  made any other way offers nothing, whatever the person chooses. The person's choice in Options wins over the
  entry's `chatTools` otherwise.
- **Only HexIDE's own add-ins reach the tools** (`IHexIdeHost.ServerChatTools`): the caller supplies the approval
  callback, so another add-in sees an empty list. A developer-unsigned add-in exists only in a Debug build's
  developer mode.
- **Refusals HexIDE writes have two readers** (#4332). The AI service receives the existing English text;
  the chat shows the reason in the IDE's language, with server/tool names and exception messages left as
  arguments. A server's own error text passes through unchanged. The displayed reason is cut at 300 characters.
- Control characters and format characters (the bidirectional overrides among them) are removed from what a
  server returns. The limits are in [`language-servers.md`](language-servers.md#tools-for-ai-chat).

---

## Editor configuration (#2669)

The client declares `workspace.configuration` and answers `workspace/configuration` with one value
per requested item, in order. `editor.tabSize` returns the current Tools > Options Tab Width as a
number, including for scoped items. Other sections resolve by dotted path within the entry’s `settings`
object; absent or empty sections return the whole object, and missing paths return `null`. `scopeUri`
is accepted and ignored. Saving an entry in Language & Debug Servers reloads the file and applies changed
settings only to the named server, sending `workspace/didChangeConfiguration` with that object. An edit made
outside HexIDE applies at the next start or the next save in that window. Running connections
receive `workspace/didChangeConfiguration` with empty `settings` when Tab Width changes, so a server
can request its configuration again. New connections read the current value on their first request.
`WorkspaceConfigurationWireTests` checks the capability, response array and change notification frames.

### Server-requested document navigation (#2908)

`window/showDocument.support` is declared. `window/showDocument` resolves URIs using
`EditorService.NavigateTo`'s loaded-member rule, including unsaved members and carried files. It opens
that editor, applies the optional selection using zero-based LSP positions (clamped to the buffer),
and takes focus only when `takeFocus` is true. The response is `{ success: true }` for a loaded member;
unknown URIs without `external: true` return `{ success: false }` without opening anything.
An external request asks every time in the shared server-question queue, showing the full URI, escaped as it's launched and with its host in ASCII (#7917), under
the server's display name. One whose host isn't a valid name is refused (#7807). No receives initial focus, so Enter and Escape decline. Only Yes invokes the
system launcher; No, dismissal, an invalid URI or launch failure returns `{ success: false }`. A successful launch returns `{ success: true }`. Only `http`, `https`
and `mailto` links are offered: any other scheme, such as a `file:` URI naming a program, is refused with
`{ success: false }` without asking, because the system launcher would run it.
`ShowDocumentWireTests` checks the declaration and response frames; `EditorServiceNavigationTests`
checks the range, focus routing and URI refusal. Headless `CodeEditorSelectionTests` checks that both
editor views restore a selection placed before they attach. `ExternalServerDocumentTests` checks the
real dialog's full URI and Yes/No launch routing headlessly.

### Server-requested workspace edits (#2908)

Applying an accepted edit preserves the active document tab, keyboard focus and the originating
code window's caret. Targets are opened without activating their tabs (#3123).

The client declares `workspace.applyEdit: true` and retains `workspaceEdit.documentChanges`.
`workspace/applyEdit` is accepted only while that connection has an unanswered user-started
`workspace/executeCommand` or a running claimed client-command handler. The shared command sender tracks overlapping commands per server; other
connections, unsolicited edits and edits after the command answer receive `applied: false` with a
`failureReason`. Internal project-import commands do not grant this permission.
Authorized edits use the rename workspace applier, including the answering connection's version and
snapshot checks, buffer freshness checks, protected IDE lines and read-only forms. Both `changes` and
`documentChanges` are supported. Preflight refuses the whole edit with the applier's reason, or applies
it with one undo step per document and answers `applied: true` without a `failureReason`.
Open code windows and open carried text files become modified without saving: their tabs show `*`,
`get_document_tabs` reports `isModified: true`, and the editor's Save command is available. Undo restores
the entire previous text; Redo reapplies the edit. Each target has its own independent undo step.
A loaded code member whose window is closed opens with the edit applied and unsaved; its disk file is
untouched. A closed carried file or a file outside the loaded code members is refused, rather than
opened or written. An edit reaching an IDE-only header or another guarded run refuses the whole
workspace edit with `applied: false` and a nonempty `failureReason`. Open carried targets use the same
snapshot freshness, version, range and overlap checks before any target changes (#4043).
Resource operations remain refused. Every
refusal also shows its reason in the status bar through
`LanguageServerMessageReporter`, including unsolicited edits and edits following a lens, code-action
command or direct command (#3175). A client-only flag marks every refusal, including changed targets,
so the localized “Server edit not applied: {0}” form identifies HexIDE’s decision rather than using
the server-message prefix. Client-generated refusals use localization keys for display;
the command-required and unavailable-applier replies on the wire remain English. Changed-target
refusals retain the editor’s localized text. Rename and direct code-action refusals retain their
information dialog.
`ServerApplyEditTests` drives a scripted server through a code lens command and checks the wire answers,
per-server permission, stale-version refusal, both edit representations and independent undo.
Consecutive unversioned edits can change an unsaved open target without saving between commands
(#3154). The baseline is captured when the command is sent (or the claimed handler starts), and overlapping commands use the oldest
unanswered command's snapshot on that connection. Typing after that snapshot refuses the whole edit
with `ChangedTarget`, whether or not its `didChange` has already been sent. Versioned edits still check
the latest sent version. With no unanswered user command, edits remain refused, including dirty targets;
the latest `didChange` alone does not establish a baseline.
`ServerApplyEditFocusTests` checks the production dock with two code windows: editing the other
member keeps keyboard focus and the originating caret without a focus loss.

### Contributed server command registration (#4258)

`AddinLanguageServer` accepts a `CommandPrefix` and a `ClientCommands` map of `AddinClientCommand`
handlers alongside its message claims. Registration checks a nonempty name followed by `.`, without
whitespace; `editor.`, `vscode.` and `hexide.` (including nested prefixes) are reserved, ignoring case.
Every command must have a name below the exact, case-sensitive prefix. Claims without a prefix are
refused. Registration copies the map before checking it and installs those claims on each client it
creates, so later dictionary changes cannot introduce unchecked claims or remove checked ones.
`AddinServerRegistrationTests` checks these refusals and the connection's independent copy.

### Publisher namespaces (#4258 part D)

A publisher record (`publisher.json`, signed by the marketplace intermediate) can carry the namespaces its
publisher was issued, such as `"namespaces": ["rdcore."]`. HexIDE reads them only from that record, once its
signature is checked, and never from `addin.json` or anything else the publisher signs alone. An entry that
isn't a name followed by `.`, or is `hexide.` or under it, grants nothing and is dropped.

- **With namespaces,** a contributed server's `MessagePrefix` must be `<namespace>/` (or under it) and its
  `CommandPrefix` `<namespace>.` (or under it) for one of them. Otherwise registration is refused, naming the
  prefix and the namespaces issued. A record whose list grants nothing allows no prefix.
- **Without them,** as in records issued before the field existed (the alpha chain, re-issued ahead of v1 in
  #4109), today's rule applies. The Language Servers window shows one notice for each add-in that uses a
  prefix, never a refusal.
- **`hexide/` and `hexide.`** are core's whatever a record says (`hexide/projectProperties`, the
  `hexide.chatTools` capability).

The packer's `sign-publisher` takes `--namespaces rdcore.,…` and refuses one of the wrong shape or under
`hexide.`. Routing is per connection, so the binding is about honest names, not isolation: another add-in
already can't reach a server it didn't contribute.

Code actions and lens commands route to their producing connection. A declared command still goes to
that server as `workspace/executeCommand`; otherwise its claimed handler runs on the thread pool with
the original arguments. RDCore's `rdcore.rename` and `rdcore.showReferences` commands belong to its
add-in; core has no compatibility handlers for them (#4259). The generic `editor.action.rename` and
`editor.action.showReferences` commands always use core. Another server's action or lens cannot invoke the claim. Handler failures are logged in full and shown with
only their message, through the action's refusal path or the lens's status bar.

`IAddinServerConnection.ApplyEditAsync` uses the same workspace applier and user-command window as
`workspace/applyEdit`, restricted to that connection's running claimed handlers. Unversioned edits use
the snapshot at handler start. Typing after that snapshot refuses the whole edit; accepted edits mark
buffers modified and provide one undo step per document. Completion, removal or client stop closes the
window; removal and stop also cancel the handler's token. An accepted edit shows localized attribution
naming the server and the action or lens title. Code windows have no undo labels.
`AddinServerRegistrationTests` and `ServerApplyEditTests` cover routing, isolation, checked edits,
attribution and message-only failures. Settings and publisher namespace binding are separate work.

`IAddinServerConnection.StartRenameAsync(uri, position, cancellationToken)` opens the document if needed,
checks the position, navigates and uses the existing rename refusal checks and prompt. It returns false
if the document cannot be opened or the position is outside it, and true when handled.
`ShowReferencesAsync(locations, cancellationToken)` fills Find References with the supplied locations.
`GoToLocationAsync(uri, range, cancellationToken)` opens or activates the document and selects the
zero-based LSP range. It returns false without changing selection if the document is unavailable,
an endpoint is outside the text, or the range is reversed. No native `rdcore.goToLocation` handler is
provided; the add-in claims the command.
All three marshal to the UI thread and are allowed only while that connection's claimed-command handler is
running, like `ApplyEditAsync`. Outside that window they throw `InvalidOperationException` and show
nothing. Core and the host calls share the same actions, including the code window's current VB6
new-name validation. `AddinCodeEditorCommandTests` covers claimed-command routing, the host calls,
their dispatcher route and their window. Without an add-in claim or a server declaration, an RDCore
code action reports an unsupported command and an RDCore lens does nothing.

### Server questions (#2908)

The client declares `window.showMessage.messageActionItem`, including additional property support.
`window/showMessageRequest` queues an IDE message box owned by the main window, titled with the server's
display name, with the server's actions as buttons. A click returns that original action item (including
extra properties); its first action receives focus on opening, so Enter chooses it (#3095).
Closing without choosing or pressing Escape returns `null`. The box uses the IDE
message box icons: Error, Warning, and Information for both Info and Log. Questions wait while a program runs or
another modal is open, and queue one at a time across connections. Diagnostics and other messages keep
flowing meanwhile. `$/cancelRequest` closes an open question or removes a queued one and answers -32800.
`ShowMessageRequestWireTests` checks the frames and nonblocking queue; headless
`ServerMessagePromptTests` checks ownership, title, buttons, message type icons, initial focus and Enter,
Escape dismissal and cancellation.

Go to Implementation and Go to Type Definition appear beside Definition in the View and code context
menus (#3074). The View menu uses bare nouns; context labels follow each pack’s existing go-to phrasing.
In Latin-script packs, the four navigation entries have distinct access keys within each menu (#3096).
Each is enabled only for a document whose running server advertises the corresponding
provider. Both client capabilities declare `linkSupport`; neither command has a default key binding.
Single locations navigate directly; multiple locations populate the existing Find References pane.
HexIDE displays the server's answer without computing implementations or types itself.

### Preparing a rename (#3073)

After the code window's protected-line and declared-name checks, pending text is flushed and every
opened claimant advertising `renameProvider.prepareProvider: true` is asked `textDocument/prepareRename`.
Any null or error reply prevents the prompt; an error's reason uses the existing refusal dialog.
The first participating claimant's range or placeholder seeds the prompt. A `defaultBehavior: true`
reply keeps the existing word, as do servers without preparation support. Menu and keymap Rename,
`editor.action.rename` and
`IAddinServerConnection.StartRenameAsync` share this preparation and prompt flow. Initialize declares
`textDocument.rename.prepareSupport: true` and `prepareSupportDefaultBehavior: 1`.

## Coverage against the specification

LSP 3.17 defines **93 messages** — 67 requests and 26 notifications. The table below is generated from the
specification's own [`metaModel.json`](https://raw.githubusercontent.com/microsoft/language-server-protocol/gh-pages/_specifications/lsp/3.17/metaModel/metaModel.json),
the canonical machine-readable list, so the method names and directions are the specification's rather than
this document's recollection of them.

**HexIDE implements 69 of the 93.** That is not a deficiency in itself: no client implements them all. It is
here so the shape of the gap is visible rather than inferred.

**Legend** — ✅ implemented · ◐ partial · ○ not wired. Direction is → client-to-server, ← server-to-client,
↔ either.

> **○ on a ← row is not neutral.** Those are messages a server may *initiate*, and an unhandled one is
> refused or ignored — which looks, from the far side, like a client that does not work. Watched-file
> registrations are supported (#456). Other dynamic registrations are logged and refused
> ([#288](https://github.com/hexide-io/HexIDE/issues/288)). A server reporting its own problems is heard
> ([#289](https://github.com/hexide-io/HexIDE/issues/289)).

### `Lifecycle` — 4 of 4

| | Method | Dir | Notes |
|---|---|---|---|
| ✅ | `exit` | → |  |
| ✅ | `initialize` | → |  |
| ✅ | `initialized` | → |  |
| ✅ | `shutdown` | → |  |

### `textDocument/*` — 33 of 41

| | Method | Dir | Notes |
|---|---|---|---|
| ✅ | `textDocument/codeAction` | → | Relays server quick fixes, refactorings and source actions on request; computes none |
| ✅ | `textDocument/codeLens` | → |  |
| ○ | `textDocument/colorPresentation` | → |  |
| ✅ | `textDocument/completion` | → |  |
| ✅ | `textDocument/declaration` | → | Where a name is declared, which a server may answer differently from `definition` |
| ✅ | `textDocument/definition` | → | All three reply shapes; opens the document a cross-file answer names |
| ✅ | `textDocument/diagnostic` | → | The pull model. Asked on open, change and save; honours `unchanged` reports and result identifiers |
| ◐ | `textDocument/didChange` | → | Full text only; a declared incremental kind is ignored ([#282](https://github.com/hexide-io/HexIDE/issues/282)) |
| ✅ | `textDocument/didClose` | → |  |
| ✅ | `textDocument/didOpen` | → |  |
| ✅ | `textDocument/didSave` | → |  |
| ○ | `textDocument/documentColor` | → |  |
| ✅ | `textDocument/documentHighlight` | → |  |
| ✅ | `textDocument/documentLink` | → | Per-version links in both editors; command-click follows loaded targets or the existing external prompt policy (#5446). |
| ✅ | `textDocument/documentSymbol` | → | Both answers are read. The client declares `hierarchicalDocumentSymbolSupport`, because a server that honours it sends the flat form to a client that does not, and the outline loses its nesting ([#463](https://github.com/hexide-io/HexIDE/issues/463)). The code window asks again after each diagnostics publish, from any server; a request for the same text that is still waiting answers a later publish too, and one for older text is cancelled ([#4162](https://github.com/hexide-io/HexIDE/issues/4162)) |
| ✅ | `textDocument/foldingRange` | → | Asked when an editor attaches, 500 ms after a change, and when a server comes up — the first of those runs before the first server of a session has initialized. Character offsets are honoured, defaulting to each line’s length when absent. The temporary `lineFoldingOnly` declaration (#1363) is removed; same-start folds retain state by range ([#1022](https://github.com/hexide-io/HexIDE/issues/1022)) |
| ✅ | `textDocument/formatting` | → |  |
| ✅ | `textDocument/hover` | → |  |
| ✅ | `textDocument/implementation` | → | Capability-gated navigation; all three location shapes, multiple results in Find References (#3074) |
| ✅ | `textDocument/inlayHint` | → | Inline labels at their positions; first nonempty provider; bundled syntactic block ends |
| ○ | `textDocument/inlineCompletion` | → |  |
| ✅ | `textDocument/inlineValue` | → | Visible-line debug values; text, locals and read-only watch expressions |
| ✅ | `textDocument/linkedEditingRange` | → | Opt-in code-window linked editing, from the server's static `initialize` offer (#5015) |
| ○ | `textDocument/moniker` | → |  |
| ✅ | `textDocument/onTypeFormatting` | → | Claimed typing triggers, guarded edits, caret mapping and one-step undo (#2672) |
| ✅ | `textDocument/prepareCallHierarchy` | → | Shows the server's call hierarchy; computes none |
| ✅ | `textDocument/prepareRename` | → | Asks every claimant advertising prepareProvider before the prompt; range/placeholder seeds it, null/error refuses it (#3073) |
| ✅ | `textDocument/prepareTypeHierarchy` | → | Shows the server's type hierarchy; computes none |
| ✅ | `textDocument/publishDiagnostics` | ← |  |
| ✅ | `textDocument/rangeFormatting` | → |  |
| ○ | `textDocument/rangesFormatting` | → |  |
| ✅ | `textDocument/references` | → | Shift+F12 and menus; grouped results, navigation and per-server error rows; supplied locations reuse the pane (#2907) |
| ✅ | `textDocument/rename` | → | Atomic edits across loaded code members, with version checks and one undo step per member (#1024) |
| ✅ | `textDocument/selectionRange` | → | Expand/Shrink Selection commands and server parent chains (#3076) |
| ✅ | `textDocument/semanticTokens/full` | → | Full relative tokens, highest-priority full provider only; lexical colours remain outside token ranges (#2054) |
| ✅ | `textDocument/semanticTokens/full/delta` | → | Per-document result IDs; applies edits against the previous array, with full fallback (#5447) |
| ○ | `textDocument/semanticTokens/range` | → |  |
| ✅ | `textDocument/signatureHelp` | → |  |
| ✅ | `textDocument/typeDefinition` | → | Capability-gated navigation; all three location shapes, multiple results in Find References (#3074) |
| ○ | `textDocument/willSave` | → |  |
| ○ | `textDocument/willSaveWaitUntil` | → |  |

### `workspace/*` — 14 of 21

| | Method | Dir | Notes |
|---|---|---|---|
| ✅ | `workspace/applyEdit` | ← | Checked workspace edits during a user command on that server; otherwise refused with a reason (#2908) |
| ✅ | `workspace/codeLens/refresh` | ← | Answers null and refetches lenses in attached code windows |
| ✅ | `workspace/configuration` | ← | Returns editor.tabSize from Tab Width; other sections resolve entry settings by dotted path; missing paths return null |
| ✅ | `workspace/diagnostic` | → | Capability-gated workspace pull on initialization, refresh and close; closed-file reports share the diagnostics store (#4263) |
| ✅ | `workspace/diagnostic/refresh` | ← | Re-asks open documents and, when offered, workspace diagnostics (#4263) |
| ✅ | `workspace/didChangeConfiguration` | → | Notifies running servers when Tab Width changes; entry settings changes notify only that server |
| ✅ | `workspace/didChangeWatchedFiles` | → | Registered globs, masks, relative patterns and coalesced disk events (#456) |
| ✅ | `workspace/didChangeWorkspaceFolders` | → | Shared project-change debounce; opted-in servers, before import |
| ✅ | `workspace/didCreateFiles` | → | First saves and Save As to new files, filtered per running server (#2248) |
| ○ | `workspace/didDeleteFiles` | → |  |
| ○ | `workspace/didRenameFiles` | → |  |
| ✅ | `workspace/executeCommand` | → | Declared commands go to their server; contributed action/lens claims run on the offering connection (#4258) |
| ○ | `workspace/foldingRange/refresh` | ← |  |
| ✅ | `workspace/inlayHint/refresh` | ← | Answers null and refetches analysis in attached documents |
| ✅ | `workspace/inlineValue/refresh` | ← | Answers null and refreshes inline values in paused editors |
| ✅ | `workspace/semanticTokens/refresh` | ← | Answers null and refetches analysis in attached documents |
| ✅ | `workspace/symbol` | → | Asked of every running server that offers it, and unioned |
| ○ | `workspace/willCreateFiles` | → |  |
| ○ | `workspace/willDeleteFiles` | → |  |
| ○ | `workspace/willRenameFiles` | → |  |
| ○ | `workspace/workspaceFolders` | ← |  |

### `window/*` — 5 of 6

| | Method | Dir | Notes |
|---|---|---|---|
| ✅ | `window/logMessage` | ← | Raised as an event **and** logged at the severity the server declared. It used to be logged only, at a level the default configuration discards |
| ✅ | `window/showDocument` | ← | Loaded members with selection/focus; external URIs require consent every time (#2908) |
| ✅ | `window/showMessage` | ← | Shown in the status bar, and logged |
| ✅ | `window/showMessageRequest` | ← |  |
| ○ | `window/workDoneProgress/cancel` | → | No cancellation UI; cancellable is not acted on |
| ✅ | `window/workDoneProgress/create` | ← | Registers string or integer tokens; replies with null |

### `client/*` — 2 of 2

| | Method | Dir | Notes |
|---|---|---|---|
| ◐ | `client/registerCapability` | ← | Watched files only; unsupported methods logged and refused (#288, #456) |
| ◐ | `client/unregisterCapability` | ← | Removes watched-file registrations per connection (#456) |

### `$/*` — 4 of 4

| | Method | Dir | Notes |
|---|---|---|---|
| ✅ | `$/cancelRequest` | ↔ | Sends the original numeric or string request ID (#944) and honours cancellations from the server. The local wait ends on cancellation even if the server never answers. [#231](https://github.com/hexide-io/HexIDE/issues/231) and [PR #291](https://github.com/hexide-io/HexIDE/pull/291) measured the earlier wait. |
| ✅ | `$/logTrace` | ← | Raised as an event and logged. A server's own account of its reasoning, which a wire capture cannot reconstruct |
| ◐ | `$/progress` | ↔ | Work-done begin/report/end in the status bar; no partial results |
| ✅ | `$/setTrace` | → | Changes the level on a running server. A notification, so **no server ever confirms it**, and the protocol defines no capability for asking |

### `notebookDocument/*` — 0 of 4

| | Method | Dir | Notes |
|---|---|---|---|
| ○ | `notebookDocument/didChange` | → |  |
| ○ | `notebookDocument/didClose` | → |  |
| ○ | `notebookDocument/didOpen` | → |  |
| ○ | `notebookDocument/didSave` | → |  |

### `completionItem/*` — 1 of 1

| | Method | Dir | Notes |
|---|---|---|---|
| ✅ | `completionItem/resolve` | → | Selected item, routed to its server for detail and documentation |

### `codeAction/*` — 1 of 1

| | Method | Dir | Notes |
|---|---|---|---|
| ✅ | `codeAction/resolve` | → | Resolves the selected action on its originating server |

### `codeLens/*` — 1 of 1

| | Method | Dir | Notes |
|---|---|---|---|
| ✅ | `codeLens/resolve` | → | Requested individually on the issuing connection |

### `documentLink/*` — 0 of 1

| | Method | Dir | Notes |
|---|---|---|---|
| ○ | `documentLink/resolve` | → |  |

### `inlayHint/*` — 0 of 1

| | Method | Dir | Notes |
|---|---|---|---|
| ○ | `inlayHint/resolve` | → |  |

### `callHierarchy/*` — 2 of 2

| | Method | Dir | Notes |
|---|---|---|---|
| ✅ | `callHierarchy/incomingCalls` | → | Shows the server's call hierarchy; computes none |
| ✅ | `callHierarchy/outgoingCalls` | → | Shows the server's call hierarchy; computes none |

### `typeHierarchy/*` — 2 of 2

| | Method | Dir | Notes |
|---|---|---|---|
| ✅ | `typeHierarchy/subtypes` | → | Lazy subtype groups (#4056) |
| ✅ | `typeHierarchy/supertypes` | → | Lazy supertype groups (#4056) |

### `workspaceSymbol/*` — 0 of 1

| | Method | Dir | Notes |
|---|---|---|---|
| ○ | `workspaceSymbol/resolve` | → |  |

### `telemetry/*` — 0 of 1

| | Method | Dir | Notes |
|---|---|---|---|
| ○ | `telemetry/event` | ← |  |

### This table is checked, not merely written

`ProtocolCoverageDocTests` fails the build when the table drifts from the model: a message missing, a method
name that no version of the protocol defines, a row listed twice, a direction that disagrees with the
specification, or a headline count that no longer matches the rows beneath it. All five were confirmed to
fail by mutating this file, which is the only way to know a guard has teeth.

The model is fetched once at test time into the gitignored `artifacts/lsp-metamodel/`, pinned to the commit
that last touched it — not a branch, so its bytes cannot change underneath the digest — and verified by
SHA-256 before it is read. It is never committed and never shipped. Set `HEXIDE_LSP_METAMODEL` to a local
copy to work offline; the tests otherwise skip visibly, except where `HEXIDE_REQUIRE_FOREIGN_LSP=1` forbids
that, which is CI.

**Regenerate rather than hand-edit.** Adding a row by hand is how the counts and the directions drift apart
in the first place; the guard will catch it, but the guard is a backstop, not a workflow.

Run `python3 scripts/regenerate-lsp-coverage.py <cached-metaModel.json>` to regenerate while retaining
coverage marks and notes. Supply `--set METHOD MARK NOTES` to change a method's status as part of generation.
The script verifies the same pinned model digest as the tests.

### File-operation notifications (#2248)

`VBLspClient` has explicit `DidCreateFilesAsync`, `DidRenameFilesAsync` and `DidDeleteFilesAsync`
entry points for successfully completed disk operations. Each connection reads
`workspace.fileOperations.didCreate`, `didRename` or `didDelete` from the server's initialize reply
and sends only matching files. Filters support URI schemes, file/folder selection, glob alternatives,
character ranges and `ignoreCase`; rename matches either URI. Empty matching batches send nothing.
These are notifications and carry no request id. Wire tests read the frames and use a shutdown response
as a barrier when asserting silence.

The registry fans out to every running server whose operation filter matches, regardless of its document
language claims, except entries with `workspaceArtifact` and no `projectImport`: those receive no create,
rename or delete notifications. HexIDE's generated artefact already describes their project, so only one
writer maintains it. A declared `projectImport` replaces generation, so an entry that declares it, as RDCore's
does ([language-servers.md](language-servers.md#rdcore)), receives matching notifications, whether or not it
also declares `workspaceArtifact` (#2915). File events do not start servers. Initialize advertises the three
notification capabilities.
First saves and Save As to a destination that does not exist report creation after the write succeeds;
ordinary overwrites and temporary Make EXE copies report nothing. Save As keeps the original file, so it
reports no rename. Save Project and SaveProjectToDirectory use the same creation rule. Failed writes,
including I/O and access-denied failures, send no creation notification; a wire test checks silence
after a shutdown barrier.

Disk rename and Remove-with-delete hooks remain outstanding: explorer name changes currently leave
paths unchanged, and Remove only detaches a member. Neither is a disk event. The generated rename/delete
rows remain ○ until IDE actions perform those disk operations; their explicit protocol senders and
registry routes are ready.
`willCreate`, `willRename` and `willDelete` remain outside the issue's scope.

### What the shape of that table says

Three clusters account for nearly all of the gap:

- **Features needing a bound AST in the backend** — code actions and call hierarchy remain outside
  the bundled server. The client shows references (#2907) and server call hierarchies (#3080) in
  reusable tool panes. The client computes none of these relationships.
  `workspace/symbol` is wired through the Object Browser. A backend offering deeper analysis can answer
  these requests without changing HexIDE's own analysis boundary.

- **Features needing a bound AST in the bundled server** — references, call hierarchy and code actions.
  The client relays all three from servers that offer them (#2907, #3080, #453); computing them remains a
  backend boundary. The other methods are not wired because nothing here would answer them; see *What the client
  would consume* below. `workspace/symbol` used to sit in this list and no longer does: the client speaks it
  and the Object Browser surfaces it, so the missing half is a *server*, which is exactly the point of the
  seam.
- **Workspace-level protocol** — `workspace/*` is 10 of 21. The client sends project folders,
  updates them as group membership changes, sends file-operation notifications, answers editor
  configuration requests, and applies server-initiated workspace edits (#2908). Registered watched-file
  notifications report disk changes and completed IDE writes (#456).
- **Server-to-client courtesy** — `window/*` and `client/*` are 7 of 8 between them. Alongside work-done progress (#360), the messages that landed
  are the ones that cost no analysis depth and buy diagnosability: a server can now explain its own
  problems instead of appearing broken ([#289](https://github.com/hexide-io/HexIDE/issues/289)). Dynamic registration is honoured for
  `workspace/didChangeWatchedFiles` (#456). Other registration methods are logged and refused (#288).
  Registrations belong to one connection and are discarded on disconnect. Both string globs and relative
  patterns (URI or WorkspaceFolder bases) support create/change/delete masks. String globs follow workspace
  folder additions and removals; relative patterns retain their registered base. Registrations that would
  recursively watch a filesystem root (including a missing base whose existing ancestor is a root) are
  logged and refused with `InvalidParams`, installing nothing. Recursive disk watches feed
  the same matcher as completed project saves and workspace artefact writes, with 150 ms batching.
  On macOS, disk Created events are corrected to Changed at batch flush when the file was already
  reported without a subsequent Deleted, or its birth time predates the disk watch
  ([#3650](https://github.com/hexide-io/HexIDE/issues/3650)).
  The corrected kind is checked against the registration again. Unreadable files retain the reported type;
  IDE reports and Windows/Linux disk events retain their existing handling. A file moved in from outside
  the watched folders retains its birth time and is consequently reported Changed on macOS.
  Direct writes work independently of editor reload watching. Unregistering removes pending matches.
  `showMessageRequest` uses a queued IDE message box (#2908).

`notebookDocument/*` is 0 of 4 and will stay there — notebooks are not a VB6 concept.

---

## In-memory wire stress test (#3520)

`WireStressTests.ConcurrentConnectionsKeepEveryFrameValid` drives eight independent
`VBLspClient`/StreamJsonRpc pairs for `HEXIDE_WIRE_STRESS_SECONDS`. It runs only when that
variable is set, because its load occupies thread-pool workers that other test classes, running
in parallel, also need. Checking streams validate
Content-Length framing and JSON in both directions, retaining the last 4 KB read and the
last 64 headers written per endpoint for corruption diagnostics. The load includes large
full-document updates, requests, early cancellation, server requests and notifications,
with bounded blocking work on the thread pool. `HEXIDE_WIRE_STRESS_PAIRS` sets the number
of pairs (8 by default). A passing run is a count of checked
frames, not evidence that the intermittent corruption reported in
[#3520](https://github.com/hexide-io/HexIDE/issues/3520) is fixed.

The checker's own tests (`CheckerAcceptsFragmentedAndCoalescedFramesAndMatchesForeignHeaders`
and `CheckerDetectsCorruptAndTruncatedFrames`) always run. The measured attempts so far are
in `scripts/probes/3520-validation.md`.

## Unobserved task probe (#4833)

Set `HEXIDE_UNOBSERVED_PROBE` to an output file when running `HexIDE.Tests` to diagnose
faulted tasks that nobody awaited or observed. The assembly-level `UnobservedTaskProbe`
forces two garbage-collection/finalizer cycles after each test and appends the test display
name and each exception. With the variable unset it does nothing. Attribution can land
one test late, so rerun a suspected class alone before assigning a cause. The deliberate-leak
self-test uses a separate output file. The teardown regression checks in
`UnobservedTaskProbeTests` also run only with the variable set; each launches a separate
MTP host and includes the existing final collection to collect the last fixture's faults.
This is an opt-in diagnostic, not a CI guard.

## Known client limitations

| Limitation | Consequence | Tracked |
|---|---|---|
| Full-text sync only, deliberately including servers declaring Incremental | Wasteful on large files; incremental sync is deferred until a server needs it to justify the desynchronization risk | Decision: [#282](https://github.com/hexide-io/HexIDE/issues/282) |

---

## What the client would consume, given a server that offers it

These are ordinary LSP features or analysis depths that HexIDE's **own** server will never implement. They require a bound AST,
which is outside its hard limit and belongs to a real language engine delivered over this seam. They are
listed here rather than as a roadmap because the distinction is the point: they are not HexIDE features
awaiting effort, they are **server** features awaiting a server.

| Feature | Method | Client support today |
|---|---|---|
| Find all references | `textDocument/references` | Shift+F12 and menus; grouped, navigable results and per-server errors (#2907) |
| Code actions / quick fixes | `textDocument/codeAction` | Relays server quick fixes, refactorings and source actions on request; computes none (#453, #4256) |
| Semantic tokens | `textDocument/semanticTokens/full` | **Wired** — full and delta requests, with refresh; range remains unwired (#2054, #4254, #5447) |
| Parameter-name and inferred-type hints | `textDocument/inlayHint` | **Wired** — labels from any offering server; these binding-dependent hints remain outside the bundled server |
| Call hierarchy | `textDocument/prepareCallHierarchy` | Shows the server’s call hierarchy; computes none (#3080). Provider-gated command, lazy Calls To / Calls From tree and node/call-site navigation |
| Type hierarchy | `textDocument/prepareTypeHierarchy`, `typeHierarchy/*` | Provider-gated code context and Edit commands; each prepared item has lazy Subtypes and Supertypes groups, empty/error states and selection-range navigation (#4056). Items retain their owning server and opaque data. Shows server answers; computes none |
| Workspace symbols | `workspace/symbol` | **Wired** — see below |

**`workspace/symbol` was wired before any server here needed it, and it is worth saying why.** The bundled server
does not advertise it and will not — finding a name anywhere in a workspace is a binding question, and
binding is outside its hard limit. The client speaks it regardless, and the Object Browser's search box
asks every running server that offers it. So attaching a server that *can* answer is now the whole of what
it takes, with no client work in between. That is the seam working as designed, and every row above has since taken
the same shape.

The Object Browser therefore has to distinguish three empty answers that look identical: **nothing has
started yet** (servers start lazily, when a document with an extension they claim is opened), **nothing running offers
the feature**, and **nothing matched**. Only the third is "not there", and a search box that said so for
all three would be confidently wrong two-thirds of the time.

---

*The behaviour contracts live under [`openspec/specs/lsp-client/`](../openspec/specs/lsp-client/spec.md).*

### Workspace artefact generation

Registrations can declare `workspaceArtifact` (relative path, provider id and provider settings).
The client prepares it before launching the server, once per workspace project, behind the
`IWorkspaceArtifactProvider` / DI seam. Core owns path containment (including links), per-server and
per-workspace consent, hash-based ownership, and regeneration 300 ms after the last material project change.
The debounce uses an injectable `TimeProvider`; tests advance its clock and await the pending regeneration
task before checking the generated file and provider call count. An entry that sets `restartOnChange`
has its server restarted, alone, when a regeneration changes the file (#2072).
Artefact and moved-root restarts share the stop/reopen path and run serially; when both are queued,
each restarts in turn. Requests wait for the replacement connection to reopen their document.
A refusal or a foreign file does not prevent launch; its reason is logged and recorded as a local
failure note on that server’s connection in the protocol inspector. Notes name only the configured
workspace-relative artefact path and exception type; absolute targets and exception messages stay in
the application log so conversation exports do not expose workspace locations. Writes use a temporary file in the
same directory and atomically replace the owned target, with ownership checked under a lock. Identical
bytes skip the write, preserving the timestamp and avoiding needless server watcher work. A provider with nothing to
describe returns null: nothing is prompted or written, and a target HexIDE still owns is deleted under the same
confinement and ownership check as a replace, while an edited one is left alone with its reason. Providers return
content and never write files. The first provider, `clangd`, projects carried C/C++ files into `compile_commands.json`.
The second, `rdcore`, projects the project's code files, references and Conditional Compilation Arguments into the
`.rdproj` RDCore's language server needs at the workspace root. RDCore entries can also seed it before importing (below).
In a group, `Reference=*\A` lines naming another loaded project become ordered `IsProject` references by that
project's name; these select format `1.3` unless settings override it, and references outside the group are omitted
([#4899](https://github.com/hexide-io/HexIDE/issues/4899)).

Completed artefact writes and removals feed `workspace/didChangeWatchedFiles` registrations directly
(#456). There is no public add-in contract (#457), no undeclared generation,
no unconsented write, and no write outside the workspace. See [configuration](language-servers.md#generated-workspace-files).
### Project imports

The loader recognises a server-neutral `projectImport` command and JSON argument array (#2363).
Exact `{uri}` and `{text}` string values expand recursively, preserving JSON types and property names.
After initialization and on the artefact service's 300 ms project-change debounce, the registry calls
that command with the first loaded project's saved URI and in-memory `.vbp` serialization in each
resolved folder. Shared folders are configuration problems, as described above. Entries declaring both
fields seed a missing artefact before launch, with the same consent and confinement checks (an existing one is left
without asking), using a temporary
file and a move that cannot overwrite a target. The seed is never recorded as owned; regeneration stays
import-only. Seed failures are noted without preventing launch. This first-open bridge is to be removed
when RDCore re-reads the language after import (#3317). The server must advertise the command; errors become configuration problems and
reply notes reach the same server log as `window/logMessage` (object notes use their `message` text).
Successful imports invalidate and re-pull open-document diagnostics until
the connection first requests `workspace/diagnostic/refresh`, after which server refreshes take over
for that connection alone. The client declares `workspace.diagnostics.refreshSupport: true` in
`initialize`, so servers can request that refresh. Pinned rumdl 0.2.79 still sends this request
with `"params":null` (measured 2026-11-16, [#4144](https://github.com/hexide-io/HexIDE/issues/4144));
StreamJsonRpc 2.26.150 decodes it directly and the client answers with `"result":null`, without an
undecodable-frame fault or a recovery note ([#4472](https://github.com/hexide-io/HexIDE/issues/4472)).
The reply completes the refresh request's own conversation entry as `Answered`. The null-params
repair remains a fallback if a formatter rejects this shape again.
Automatic transport reconnect currently replays documents but does not re-import until the next
project change; immediate imports cover registry startup and workspace-root replacement.
Projects without a saved path are reported rather than assigned an invented project URI. Folder updates
precede the import on the same debounce (#2364).
See [configuration](language-servers.md#project-import-declarations).

### Semantic colours

The client declares standard token types and modifiers, relative encoding, full requests only, and no
overlapping or multiline tokens. An editor asks on attachment, 500 ms after edits, and when a server
comes up. Only the highest-priority full provider is asked; its legend travels with its answer.
Keywords, comments, strings, numbers and operators use the named syntax palette; names use Identifier,
and types use Type. Both palettes follow the theme. Read-only region and diagnostic colours retain
precedence. Uncovered text retains lexical colouring. Empty or failed answers clear the overlay and
log once per document per connection; the next change retries. Invalid ranges are discarded and stale
responses are ignored. No range request is sent (#2054).


## Code actions on request

With the caret on a line that has a diagnostic, open **Quick Fixes** in the code window’s context menu
(#453), or press Ctrl+. or Alt+Enter, or click the lightbulb, or choose **Edit > Quick Fixes**. That sends `textDocument/codeAction`, with
`context.only: ["quickfix"]`, to every document claimant advertising
`codeActionProvider` that has a diagnostic under the caret, with that server’s own first diagnostic
range and only its diagnostics there, including their opaque data (#3120). Where a server has none under the caret, its nearest
on the line stands in. That goes for each server by itself: a compile error from VB6 lies over the whole line, and hides no server's
fix (#8977). A server with none of its own on the line is not asked, matching the lone-server behaviour.
From the key and the bulb the fixes come as one list, which starts at the first that its server marks `isPreferred`.
It's Ctrl+. on macOS too, which keeps Cmd+. for itself.

**The lightbulb** stands after the end of the caret's line while a server has a fix for it. To know, HexIDE asks by itself once the
caret has rested for 400 ms on a line with a diagnostic, in a window that isn't read-only: the same request, with `context.triggerKind: 2`. A server gets one such
request at a time, and the next waits for its answer to the last, a cancelled one included. After a change it gets none before it has
published diagnostics again: it's busy with the new text until then, and a fix for the old one may not fit. Nor is it asked twice in a row about the same text and
the same diagnostics, and no more than four times in a row about one place in the same text, so a server that publishes whenever it's asked isn't asked
without end. A server that doesn't
publish again after a change, or answers that nothing has changed, gives no bulb from then on, though the key still asks it. A disabled action doesn't count, and
neither does one of another kind from a server that ignores `only`. Nothing is resolved, applied or run before somebody chooses,
and a server that fails only means no bulb. *Tools, Options, Editor General, Show a lightbulb where there is a quick fix* turns off
the bulb and these requests.

Answers are grouped by server id with display names as headers, so servers with equal names remain separate. Disabled actions show their reason and cannot
be selected. An empty answer or an action with neither edit nor command explains that no applicable fix
was supplied.

**Refactor** and **Source Actions** in the code window’s context menu and the Edit menu request actions
for the selection, or the caret as an empty range, even without a diagnostic (#4256). Each capable
claimant receives that range and only its own overlapping diagnostics, possibly none. Refactor requests
`context.only: ["refactor"]` and Source Actions `context.only: ["source"]`. Each lists its kind and
descendants, plus actions without a kind that aren't diagnostic fixes: asked with `only`, those are the
ones the server filtered for that menu. RDCore sends every action with the first kind the client
declares, `""` here, so its sort action reaches Source Actions only this way. These menus list each
server, then its actions as sent, as Quick Fixes does, with the server's titles and disabled reasons.
A kind is an identifier, not a label, so it isn't shown. RDCore’s custom
`rdcore/refactor/*` name dialogs remain outside this relay.

Selecting a lazy action resolves it with its originating server when `resolveProvider` is advertised.
Edits use the workspace-edit applier: validate every loaded target before writing, one undo step per
module, and refuse IDE-only lines, stale versions, unsaved disk targets and resource operations. A refusal
shows its reason and does not execute a command. After an edit succeeds, pending document changes are
flushed before its command runs. A command is sent to the originating server only when it declares that
command in `executeCommandProvider.commands`.
Client commands share the code-lens handler: `editor.action.rename` opens HexIDE’s rename at the
supplied URI and position; `editor.action.showReferences` displays the supplied locations. RDCore's
commands run through its add-in's claims (#4259). Unlisted, unclaimed commands produce a localized
refusal naming the command. Server-initiated
`workspace/applyEdit` is handled separately (#2908); see its own section.

The client declares `codeActionLiteralSupport`, `dataSupport`, `disabledSupport` and `resolveSupport`
for `edit`, with LSP 3.17 base kinds (`""`, `quickfix`, `refactor`, `refactor.extract`,
`refactor.inline`, `refactor.rewrite`, `source`, `source.organizeImports`, `source.fixAll`),
plus `publishDiagnostics.dataSupport` for diagnostic tokens. The bundled server supplies no code actions.
### Expand and Shrink Selection (#3076)

The client declares `textDocument.selectionRange: {}` without dynamic registration and exposes
`RequestSelectionRangesAsync` with a document URI and an ordered array of positions. The registry
chooses one highest-priority claimant offering `selectionRangeProvider` (boolean or options object).
The response retains each range's recursive parent chain; HexIDE computes no ranges itself. Null
responses and failed requests yield empty arrays.

Expand Selection and Shrink Selection are code-window context-menu and keymap commands, with no
default shortcuts. Both require a provider for the current document. Expand asks at the caret or
both selection endpoints, then selects the smallest enclosing range supplied for either endpoint;
repeated invocations climb its parent chain. Shrink restores the previous selection, down to the original caret or selection.
An edit or an outside caret/selection move clears the chain, and stale replies are ignored.

The separate [DAP client coverage table](dap-client.md#protocol-coverage) uses DAP’s own pinned JSON schema
and reads command/event support from the debug client code (#3302).

### Diagnostic project attribution in groups

Tools > Diagnostics shows a **Project** column when more than one project is loaded.
A diagnostic belongs to the startup project if it lists the document, otherwise to the
first loaded project that lists it. A shared module has one owner; switching the startup
project recomputes it. A document no loaded project lists has no owner. The column is hidden
for a single project. This attribution does not change editor diagnostics, server routing,
`rootUri` or workspace folders ([#261](https://github.com/hexide-io/HexIDE/issues/261)).

The automation tool `get_diagnostics` uses the same rule for its existing `project` and
`document` fields, including shared files. Unknown documents leave those fields empty;
single-project replies retain their existing values. Separate results for each project
that lists a shared module remain outside this change (#2756).
