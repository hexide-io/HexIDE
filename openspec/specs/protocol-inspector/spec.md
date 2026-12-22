# protocol-inspector Specification

## Purpose
Define the record HexIDE keeps of its conversations with language servers: what is captured, what is
retained, what leaves the machine, and how a person reads it.

**A language feature that silently does nothing is the hardest kind of defect this project has**, because
every explanation looks identical from the editor. The request was never sent; it was sent and never
answered; the server answered and the client discarded it; the server never claimed the capability; the
server died. A diagnostics list cannot separate those, and neither can a log — the question is about
messages, and until this existed nothing in the IDE could show one.

**The record is therefore always on and content-free by default.** A conversation cannot be captured
retrospectively, and the thing a developer wants to look at is almost always something they noticed after
it happened; a tool that has to be armed first answers only the questions its user already knew to ask.
Envelopes cost a few dozen bytes each and disclose nothing, which is what makes always-on defensible.
Bodies are the opposite trade and are kept only when asked for — except each connection's handshake, which
cannot be captured after the fact and is always kept.

**Five kinds of entry are not messages at all, and they are the point.** What the client declined to send
and why; what the server offered that nothing took up; what this transport structurally cannot observe;
the process's own standard error and exit code; and a frame that could not be decoded. Each is the answer
to a question a wire trace alone cannot settle, and each was invisible before.

This replaced an interposed debug proxy. Comparing the two is what found three places where the record
claimed more than it held — standard error, the exit code, and an undecodable frame — and none of them had
a failing test. That is the standing hazard here: **a record that names the wrong cause for an absence is
worse than one that stays silent**, because the whole value of the thing is that its answers can be
trusted.

## Requirements

### Requirement: The IDE SHALL record every language-server conversation continuously
The IDE SHALL record, for every running language-server connection and without being asked, the direction,
method, correlation id, timestamp, size, outcome and elapsed time of every message.

#### Scenario: Something odd just happened
- **WHEN** a developer opens the inspector having armed nothing
- **THEN** the conversation that has already taken place is there to read

#### Scenario: A frame this client cannot read
- **WHEN** something arrives that cannot be decoded as a JSON-RPC message
- **THEN** the record says it could not be decoded, rather than holding nothing
- **AND** it holds the bytes when that connection is armed

A conversation cannot be recorded retrospectively. The thing a developer wants to look at is almost always
something they noticed after it happened, and a tool that must be turned on first answers only the questions
its user already knew to ask. Recording the envelope and not the content is what makes always-on defensible:
it is a few dozen bytes per message and it discloses nothing.

### Requirement: The continuous envelope record excludes document content
This record SHALL carry no content from the user's documents.

#### Scenario: What the record does not contain
- **WHEN** nothing has been armed
- **THEN** no document text and no user-authored string has been retained
- **AND** the only content held is each connection's initialization exchange, whose request names the
  workspace's folders and carries the server's configured options

#### Scenario: The first document of a language opens its server
- **WHEN** a server starts because a document of its language opened, and nothing has been armed
- **THEN** that document's text and address are not retained, though its open is in the envelope record

### Requirement: Message content SHALL be retained only for a connection that has been armed
Retaining message payloads SHALL require arming that connection explicitly.

#### Scenario: Arming one server
- **WHEN** one connection is armed
- **THEN** its messages are retained in full and no other connection's are

### Requirement: Connection arming is visible and survives server restarts within the IDE session
Arming SHALL be per connection, SHALL be visible wherever connections are listed, and SHALL NOT survive
a restart of the IDE. It SHALL survive a restart of the *server*, and SHALL be re-applied to the replacement
process.

#### Scenario: The IDE is restarted
- **WHEN** the IDE is closed and reopened
- **THEN** nothing is armed

#### Scenario: The server crashes and is replaced
- **WHEN** an armed server dies and is restarted within the session
- **THEN** the replacement is armed too, without the developer arming it again

The payload is where the user's source lives, so arming is the entire disclosure boundary and has to be a
decision somebody made. It does not survive an IDE restart because a capture does not either, and an arming
flag that outlives the thing it was arming quietly converts off-by-default into off-until-once. It does
survive a server crash, because a crash is what the developer armed capture to watch, and taking the tool
away at that moment is taking it away when it was about to earn its keep.

### Requirement: The handshake SHALL be recorded in full regardless of arming
The IDE SHALL retain the full content of each connection's initialization exchange whether or not that
connection is armed, and SHALL NOT discard it to make room for later messages. The exchange is the client's
`initialize` request, the reply to it and the `initialized` notification. For an unarmed connection it SHALL
be the only content retained.

#### Scenario: Arming after a server has started
- **WHEN** a developer arms a connection whose server started earlier
- **THEN** that connection's initialization exchange is available in full

#### Scenario: A long session
- **WHEN** the record has filled and older messages are being discarded
- **THEN** the initialization exchange is still there

#### Scenario: The rest of the opening
- **WHEN** nothing has been armed
- **THEN** whatever else arrives or is sent while a connection starts keeps its envelope and not its content,
  including a frame the client could not decode

Servers here start lazily, when a document of their language is first opened, so arming after the fact
cannot reach a handshake that has already happened. That is where the expensive failures live: several of
the defects this project has paid for turn on what was in the initialization reply, which an envelope does
not carry. The cost is fixed and small, one exchange per server per process, which is what makes an
exception affordable here and nowhere else.

### Requirement: The record SHALL carry what did not cross the wire
The record SHALL include requests this client declined to send because the server did not advertise them,
naming the capability responsible; requests this client tried to send and could not; capabilities the server
advertised that this client does not consume; and, for a connection whose transport the IDE cannot fully
observe, a statement of what cannot be observed. These entries SHALL be distinguishable from messages that
were actually sent.

#### Scenario: A feature that never fired
- **WHEN** a request was not sent because the server advertised no such capability
- **THEN** the record says so and names the capability, marked as never sent

#### Scenario: Another server has priority
- **WHEN** a server advertises a one-answer capability but another claimant wins selection
- **THEN** its record SHALL explain which claimant has priority for that capability, marked as never sent, once per capability per connection

#### Scenario: A request that failed inside this client
- **WHEN** a message cannot be serialized and so never reaches the transport
- **THEN** the record says so, naming the method, marked as never sent

#### Scenario: An offer nobody took up
- **WHEN** a server advertises a capability this client does not use
- **THEN** the record says so

#### Scenario: A server the IDE did not start
- **WHEN** a connection uses a transport whose process the IDE does not own
- **THEN** the record states which observations are unavailable for it

An absence has causes, and reporting the wrong one is worse than reporting nothing. A feature that is off
because a server never claimed it looks exactly like a feature that is broken, and a wire trace alone cannot
tell them apart because the request was never made. The inverse is the entry a server author most wants: a
list of what they have offered that this client is not yet taking. And "this transport produced no lifecycle
events" reads identically to "lifecycle for this transport cannot be observed", the first of which is wrong.

### Requirement: The record SHALL carry the process, not only its messages
For a connection whose process the IDE started, the record SHALL include its start, its termination, its
exit code, and everything it wrote to standard error, attributed to that connection and interleaved with its
messages in one timeline.

#### Scenario: A server crashes
- **WHEN** a language server terminates unexpectedly
- **THEN** its exit code and its final standard-error output appear in the timeline at the point it died

#### Scenario: Client shutdown races a transport hangup
- **WHEN** a server goes away while the client stops its connection
- **THEN** the record SHALL contain exactly one non-fault `disconnected:` lifecycle entry, whether the hangup callback or client teardown finishes first

#### Scenario: Several servers attached
- **WHEN** more than one server is running and one writes to standard error
- **THEN** the output is attributed to the server that produced it

A stdio server that fails badly may not explain itself in the protocol. Standard error is its only channel for a
crash, because a server speaking over standard output may write nothing else there, and measurement bears
this out: when servers in this project's own fixture genuinely failed, the human-readable cause appeared
only on standard error and in a protocol error reply, and nothing at all appeared in the protocol's
user-facing message channels. The exit code is the other half and is easy to miss: LSP gives that number a
meaning — a server exits 0 when a shutdown preceded exit and 1 otherwise — which is how a defect making every
clean exit look like a crash was found by reading one. The record is the only place this codebase surfaces
it.

### Requirement: The record includes standard output from launched named-pipe servers
For a named-pipe server it launches, the IDE SHALL also redirect and drain standard output, recording its
lines verbatim as Received entries of kind StandardOutput, distinct from StandardError. The inspector and
automation vocabulary SHALL distinguish both streams, and neither kind SHALL imply a missing protocol body.

#### Scenario: A pipe server explains a startup failure only on stdout
- **WHEN** a launched named-pipe server writes to stdout and exits before creating its pipe
- **THEN** its output appears on that connection’s timeline as StandardOutput, even though connecting fails

### Requirement: A capture SHALL NOT outlive the session
The IDE SHALL NOT write captured content to disk of its own accord, and a capture SHALL be discarded when
the IDE closes. Exporting SHALL be the only way a capture is kept.

Retaining a developer's source on disk continuously is a decision taken on their behalf that they did not
make. An export is a decision they did make.

#### Scenario: Closing the IDE
- **WHEN** the IDE is closed with a capture in memory
- **THEN** nothing of it remains on disk

### Requirement: An export SHALL be shown before it leaves, and SHALL pseudonymise rather than erase
Exporting or copying SHALL apply a redaction that replaces identifying values with stable substitutes,
consistently within one capture, rather than removing them. The developer SHALL be shown what the export
contains before it leaves, and SHALL be told the scale of the disclosure in terms of their own material.
Configuration a user wrote by hand SHALL have each of its values replaced whole, because no content-agnostic
rule would recognise a token in it.

#### Scenario: Exporting a conversation
- **WHEN** a developer exports a capture
- **THEN** they are shown the redacted content, and how much of their material it contains, before it is written

#### Scenario: A normalisation defect surviving redaction
- **WHEN** a client and a server referred to one document by two spellings
- **THEN** the two spellings remain distinguishable in the exported capture

#### Scenario: Absolute paths in diagnostic prose
- **WHEN** an exported body or Language Servers report detail or configuration problem contains a plain absolute drive-letter, UNC or Unix path
- **THEN** redaction SHALL apply the local-path segment mapping, preserving separators
- **AND** quoted paths SHALL support spaces, while unquoted paths end at whitespace or prose punctuation
- **AND** before matching prose paths, redaction SHALL replace the user profile and temp roots literally with fixed tokens; Language Servers reports SHALL also register each open project and connection workspace root
- **AND** longest roots SHALL win, supporting either separator, Windows case variants, trailing separators and percent-encoded URI spellings
- **AND** relative paths and ambiguous unquoted paths containing spaces outside these roots remain outside this guarantee

#### Scenario: A client-supplied workspace folder name
- **WHEN** HexIDE initializes a language server with pseudonymisation enabled
- **THEN** it SHALL send each workspace folder's name as the same session pseudonym used for that folder's URI segment in an export
- **AND** the URI sent to the server SHALL remain the real workspace URI
- **AND** body redaction SHALL remain textual outside the configuration a user wrote, with no project-name sweep

#### Scenario: Configuration a user wrote
- **WHEN** an export, the inspector's copy or a redacted fetch holds a language server's `initializationOptions`, its `workspace/didChangeConfiguration` settings or the client's reply to `workspace/configuration`, or the `arguments` of a debug session's `launch`, `attach`, `restart`, `runInTerminal` or `startDebugging`
- **THEN** each string and number in that configuration SHALL be replaced whole by its session pseudonym, the same one wherever the value appears
- **AND** its keys, its nesting, `true`, `false` and `null` SHALL be kept, and the rest of the message SHALL keep the bytes that crossed the wire
- **AND** a carrier the frame limit cut short, or that is not JSON, SHALL be withheld rather than redacted by the text rule alone
- **AND** a message of the other protocol that shares a carrier's name, and has no such configuration in it, SHALL keep its bytes

#### Scenario: A credential in a web address
- **WHEN** an exported body or detail, or a Language Servers report, contains a `ws`, `wss`, `http` or `https` address with user information or query or fragment parameters
- **THEN** redaction SHALL mask the user information and each parameter's value with `<redacted>`
- **AND** the scheme, host, port, path and parameter names SHALL be kept

A name a server echoes back in its own fields is outside this guarantee and may survive export, and so is a value
a server or an adapter echoes back in a log message, a diagnostic or a debuggee's output.

Erasure makes a trace safe and useless, and a redactor that produces useless traces gets switched off. A
client sending one spelling of a path and a server echoing another is a real, already-paid-for defect class
that vanishes the moment both become the same placeholder; stable substitutes keep it visible. Display is a
different question, because the person reading their own conversation is the person who owns the files, and
redacting the view would break the one affordance that proves what actually crossed the wire.

A preview is the only way somebody catches a secret sitting inside a string literal, which no
content-agnostic redactor can recognise. And the size of a disclosure has to be stated in terms a person can
weigh, because a message count tells them nothing about how much of their source they are about to send.

### Requirement: The inspector displays captured messages unredacted
Redaction SHALL apply to what leaves, not to what is displayed.

#### Scenario: Reading your own conversation
- **WHEN** a developer views a captured message in the IDE
- **THEN** it is shown as it was, unredacted

### Requirement: The inspector SHALL present one timeline across all servers
The inspector SHALL present every connection's activity as a single ordered timeline, with the server
available as a filter rather than as a separate view, and SHALL default to the connection relevant to what
the developer is working on.

#### Scenario: Two servers claiming one document
- **WHEN** a document is served by more than one language server
- **THEN** both conversations appear in one timeline, ordered together

#### Scenario: Narrowing to one
- **WHEN** the developer filters to a single server
- **THEN** only that server's activity is listed, and the filter is visible

#### Scenario: Narrowing to failures
- **WHEN** the developer, or an automation client through `list_lsp_messages`' `failuresOnly`, asks for failures only
- **THEN** the timeline lists error responses, requests that failed, were cancelled or never came back, and every
  entry recorded as a fault: a message this client could not serialize or decode, a connection it could not make, a
  server that went away unasked or exited non-zero
- **AND** a request withheld because the server advertised no such capability is not listed, since that is the
  protocol working as designed
- **AND** the inspector's failure count and the automation filter apply one rule, so they cannot disagree

This IDE sends a document to every server that claims it and merges the answers, so "which of you answered,
and was the other even asked" is an ordinary question here rather than an exotic one. A view that shows one
server at a time cannot express it, and would make a second server's silence indistinguishable from its
absence.

### Requirement: A full record SHALL discard the oldest and say that it did
When a limit is reached the IDE SHALL discard the oldest material rather than stop recording, SHALL report
how much was discarded, and SHALL account for it per connection.

#### Scenario: A long editing session
- **WHEN** a connection's record reaches its limit
- **THEN** the oldest entries are discarded, recording continues, and the number discarded is visible

#### Scenario: One noisy server beside a quiet one
- **WHEN** one server produces far more traffic than another
- **THEN** the quiet server's record is not evicted to make room for it

Stopping leaves the developer holding the least interesting part of a long session. Discarding silently is
worse than either, because a truncated record reads exactly like a complete one, which is the failure mode
this project has already met in a guard that skipped instead of failing.

Per connection matters because the volume is wildly uneven: measured on an identical editing script, one
server produced around a hundred times another's traffic. Under a single shared budget the noisy server
evicts the quiet one's history and a single count reports a loss nobody can attribute.

### Requirement: Capture limits are configurable and out-of-range values are reported
Limits SHALL be configurable, globally and per server, and a configured value outside the range the capture
can honour SHALL be clamped rather than refused — with the correction reported through a channel the
developer sees.

#### Scenario: A limit written outside the range the capture can honour
- **WHEN** a configured limit is below the floor or above the ceiling
- **THEN** it is clamped, the capture runs, and the correction is reported where the developer will see it

#### Scenario: A shared ceiling written against one server
- **WHEN** an entry for a single server sets a limit that governs every connection together
- **THEN** it is not applied, and the developer is told it was not

A limit arrives from a file written by hand, so a zero or three extra digits are ordinary
typing accidents: refusing the whole configuration over one would cost a working capture, and accepting a
budget the machine does not have would cost the machine. A clamp nobody is told about is the worst of the
three, because the capture then behaves in a way its own configuration does not explain.

### Requirement: The inspector SHALL report new entries without moving the grid
The visible inspector SHALL poll a cheap monotonic entry counter every half second and show how many
entries were appended since Refresh. It SHALL keep the grid unchanged until explicitly refreshed. The
counter SHALL cover all connections independently of filters and SHALL NOT reset on eviction or clearing.
Replies completing existing requests SHALL NOT count as appended entries. Polling SHALL stop while the
view is hidden or detached.

#### Scenario: Traffic arrives while the grid is being read
- **WHEN** an entry is recorded while the inspector is visible
- **THEN** its pending indicator appears without adding or moving grid rows
- **AND** Refresh fills the grid again and resets the pending indicator

### Requirement: Conversation exports SHALL protect existing files
The inspector SHALL ask for explicit replacement consent, naming every existing output, before writing
its messages file or its derived manifest. Declining or dismissing that question SHALL write neither file.
An output absent when consent is requested SHALL be created exclusively; a file arriving there while
the question is open SHALL cause a reported export failure instead of being overwritten.

#### Scenario: Only the derived manifest already exists
- **WHEN** the chosen messages path is unused but its derived manifest exists
- **THEN** the inspector asks before writing either output
- **AND** declining leaves the manifest intact and creates no messages file

### Requirement: Automation conversation exports use a fresh directory per call
The automation conversation export SHALL use a fresh temporary directory per call so a later export
cannot replace the files returned by an earlier call.

#### Scenario: Exporting twice through automation
- **WHEN** an automation client exports two conversations
- **THEN** both returned file pairs remain available with distinct paths
