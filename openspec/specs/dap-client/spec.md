# dap-client Specification

## Purpose
Communicate with an external debug adapter over streams and own explicitly launched adapter processes without
depending on interpreter execution machinery or the language-server protocol. This capability provides the
library boundary, asynchronous launch/inspection sessions, and explicit JSON-configured IDE launches with
run-control routing and remote Locals/Call Stack presentation.
Optional shared capture makes wire traffic and process diagnostics available to inspector and export consumers.

## Requirements

### Requirement: Schema-derived protocol coverage

The DAP client documentation SHALL list every request, event and reverse request from a commit-pinned,
SHA-256-verified official DAP JSON schema, with direction derived from the schema and command/event support
derived from client code. A test SHALL reject drift in rows, support, directions and counts.

#### Scenario: A coverage row drifts

- **WHEN** a message is omitted, invented, duplicated or assigned the wrong direction or support
- **THEN** the documentation guard fails and asks for regeneration

### Requirement: Protocol schema acquisition

Schema acquisition SHALL use `artifacts/`, skip visibly when unavailable offline, and fail when
`HEXIDE_REQUIRE_FOREIGN_LSP` requires availability. A checksum mismatch SHALL fail even when availability is optional.

#### Scenario: The schema is unavailable in CI

- **WHEN** the schema cannot be obtained and `HEXIDE_REQUIRE_FOREIGN_LSP=1`
- **THEN** an ordinary test fails rather than losing the guard at discovery

### Requirement: DAP stream framing and envelopes

The client SHALL send and receive UTF-8 DAP messages framed by Content-Length, bound the header size,
reject malformed envelopes and invalid, duplicate, missing or oversized Content-Length, and retain
unknown response and event fields. The reader SHALL accept LF or CRLF header lines. Only CRLF CRLF SHALL
end a block. The reader SHALL skip lines other than Content-Length and capture them together, preserving
line endings in retained bodies. Skipped text SHALL count toward the header cap.

#### Scenario: A message arrives in fragments

- **WHEN** a valid header or multibyte JSON body arrives in multiple reads
- **THEN** the client assembles exactly one complete message before interpreting it
- **AND** bytes belonging to a following message remain available to that message

#### Scenario: An adapter writes plain text to its output

- **WHEN** an adapter writes a line of plain text before a valid frame
- **THEN** the client records the skipped text in the capture and delivers the frame

#### Scenario: A new capability appears

- **WHEN** an adapter's initialize response includes an unfamiliar capability object
- **THEN** the response preserves that object for the caller

### Requirement: Independent requests and ordered events

The client SHALL assign increasing sequences to outgoing messages, serialize complete writes, and match
responses to requests using request_seq. Events SHALL be available in received order. An unsuccessful
response SHALL fail its request with the complete response available, without closing an otherwise healthy
connection. Unsupported adapter-initiated requests SHALL receive an unsuccessful DAP response.

#### Scenario: Responses arrive out of order

- **WHEN** an adapter answers a later request before an earlier request
- **THEN** each response completes only the request its request_seq identifies

#### Scenario: An adapter refuses launch

- **WHEN** a launch response reports success false and includes a structured error
- **THEN** the launch caller receives that error and the connection can carry a subsequent request

### Requirement: Bounded connection lifetime and resource use

Each request SHALL have a finite configurable deadline and accept caller cancellation. A caller MAY override
the connection deadline for one request with a positive finite timeout; omission SHALL use the connection default.
The client SHALL bound pending requests and queued events. It SHALL NOT retry timed-out or cancelled requests automatically.

#### Scenario: A cancelled request receives a late reply

- **WHEN** a caller cancels its wait after a complete request was written
- **THEN** the late reply cannot complete another request
- **AND** subsequent requests can use the connection

### Requirement: Event queue backpressure

A full event queue SHALL pause stream reading until room is available, without dropping events or closing
the connection. Its consumer SHALL drain events independently of pending DAP responses, which can follow
queued events on the same stream.

#### Scenario: The event queue fills

- **WHEN** the event queue is full
- **THEN** stream reading pauses until room is available, without dropping events or closing the connection
- **AND** the consumer drains events independently of pending DAP responses

### Requirement: Connection failure and disposal

EOF and malformed input SHALL close the connection and fail pending work. After a failed write nothing more SHALL be
written, and what the adapter had written SHALL still be read, until its output ends or two seconds pass; then the
connection SHALL close, with the failed write as its cause.
Disposal SHALL settle pending requests with `IOException` and release owned streams; repeated disposal SHALL be safe.

#### Scenario: Cancellation interrupts a frame write

- **WHEN** cancellation interrupts writing a request frame
- **THEN** the connection is closed rather than reused with a potentially incomplete frame

#### Scenario: Disposal interrupts a request write

- **WHEN** disposal closes the output stream during an in-flight request write
- **AND** the write throws `ObjectDisposedException`
- **THEN** the request fails with `IOException`
- **AND** queued requests fail without writing another frame

#### Scenario: The adapter goes before it reads a request
- **WHEN** a request can't be written, and the adapter's answer to an earlier one is still unread
- **THEN** the earlier request completes with that answer, and events after it are delivered

#### Scenario: The adapter disappears

- **WHEN** the adapter closes its output with requests pending
- **THEN** every pending request completes with a connection failure
- **AND** the connection's completion reports the closure cause

### Requirement: Explicit adapter process ownership

The client library SHALL support launching one explicitly configured adapter executable directly, preserving
individual argument boundaries, an optional working directory and environment overrides. It SHALL own the
redirected stdio connection and SHALL NOT restart the process or negotiate a debug session automatically.
Invalid configuration and launch failures SHALL be reported to the caller.

#### Scenario: Arguments contain spaces and shell characters

- **WHEN** a caller supplies individual arguments containing spaces, quotes or shell metacharacters
- **THEN** the adapter receives each argument literally without shell expansion

#### Scenario: A command cannot start

- **WHEN** the configured executable does not exist
- **THEN** startup reports the failure without returning a live adapter owner

### Requirement: An adapter that is a batch file SHALL be started safely
An adapter that is a `.cmd` or `.bat` SHALL receive each argument as it was written, or SHALL NOT be started, with a reason that
names the adapter and not the argument. On Windows it SHALL be started with `NoDefaultCurrentDirectoryInExePath` set, unless its
environment removes it. An adapter that is a program SHALL NOT be given that variable, since the program it debugs would inherit it.

#### Scenario: An argument with an ampersand
- **WHEN** a `.cmd` adapter's argument is a path holding `R&D`
- **THEN** it receives the whole path as one argument

### Requirement: Bounded adapter diagnostics

The process owner SHALL continuously drain standard error independently of protocol output. It SHALL retain
only a configurable tail and report the number of discarded characters. Its final result SHALL expose the
exit code, connection failure and cleanup failure separately.

#### Scenario: An adapter floods stderr without newlines

- **WHEN** standard error exceeds the retained diagnostic budget without a newline
- **THEN** the pipe continues to drain, the retained tail stays bounded and discarded characters are counted
- **AND** the adapter can continue writing protocol messages to standard output

#### Scenario: The adapter exits unsuccessfully

- **WHEN** the process exits with a nonzero code and diagnostic text
- **THEN** completion retains both the exit code and the diagnostic tail

### Requirement: Adapter process cleanup

Process exit, connection failure and local disposal SHALL trigger cleanup. Local disposal SHALL settle
pending requests and close the connection. After a bounded grace period, the owner SHALL attempt to terminate
the still-running adapter's process tree and wait for its exit. Each asynchronous cleanup wait SHALL be
bounded, and failures SHALL be reported. Repeated or concurrent disposal SHALL join the same cleanup.

#### Scenario: The adapter ignores closed input

- **WHEN** local disposal closes the connection but the adapter remains running
- **THEN** cleanup forcibly terminates its process tree after the grace period
- **AND** completion reports forced termination and the observed exit status

#### Scenario: A process exits immediately after replying

- **WHEN** the adapter writes a complete response and exits
- **THEN** the client allows buffered protocol input to drain before closing its read stream
- **AND** the waiting request can receive that response

#### Scenario: Invalid protocol output leaves a process alive

- **WHEN** malformed output closes the DAP connection but the adapter remains running
- **THEN** process cleanup runs without requiring another disposal request

### Requirement: Optional shared protocol capture

The DAP library SHALL accept optional per-session capture into the shared conversation log. It SHALL record
requests, successful and unsuccessful responses, events, reverse requests, connection lifecycle and owned
process diagnostics. Capture SHALL NOT wait for a consumer or propagate diagnostic failures into protocol
operation. Existing capture retention limits, arming and drop accounting SHALL apply.

#### Scenario: Request ids overlap across directions

- **WHEN** the client and adapter both send a request with the same sequence number
- **THEN** each response is paired with the request from the opposite direction using request_seq
- **AND** unsuccessful responses mark only the corresponding exchange as failed

#### Scenario: Capture cannot keep up

- **WHEN** the capture queue is full
- **THEN** protocol traffic continues without waiting for the capture consumer
- **AND** the log reports lost capture entries

#### Scenario: An unarmed session starts

- **WHEN** a session starts and its capture has not been armed
- **THEN** the content of its `initialize` request, the reply and the adapter's `initialized` event is retained
- **AND** no other content is, so `launch`, `attach` and the program's output keep only their envelopes

### Requirement: Honest captured DAP evidence

Retained DAP bodies SHALL preserve the original JSON bytes independently of parsed fields. Outbound records
SHALL identify write attempts rather than claim delivery. Failed writes SHALL produce connection diagnostics.
Local cancellation and closure SHALL end unanswered captured requests, subject to reported capture loss.
Late responses SHALL NOT replace a locally completed request's outcome.

#### Scenario: An adapter writes invalid JSON

- **WHEN** a fully framed body is not valid JSON
- **THEN** capture retains the invalid body according to its retention policy
- **AND** connection closure records the protocol failure

#### Scenario: A caller cancels before the reply

- **WHEN** a sent request is locally cancelled and the adapter later replies
- **THEN** the capture retains the cancelled request outcome and records the late reply separately

### Requirement: DAP path pseudonymisation at export

Pseudonymised exports SHALL rewrite complete JSON path string fields using the existing local-path policy.
Local inspection SHALL retain the original body, and opting out of pseudonymisation SHALL retain the path
in exported bodies. Document URI paths SHALL use the URI policy without a second transformation.

#### Scenario: A source has a filesystem path

- **WHEN** a captured DAP message contains a plain source path
- **THEN** the pseudonymised export replaces its path segments
- **AND** the original raw message remains available for local inspection

### Requirement: Asynchronous launch configuration
The client SHALL provide a single-launch session that initializes an external adapter, waits for initialized,
configures source breakpoints and exception filters, and sends configurationDone only
when supported. It SHALL permit launch responses to follow configuration and release ownership on startup
failure or cancellation within a bounded startup deadline.

#### Scenario: Launch refused during configuration
- **WHEN** launch fails while a configuration request is unanswered
- **THEN** the client SHALL fail startup with the launch error without waiting for that request's deadline,
  release ownership, and send no further configuration requests

#### Scenario: Early successful launch response
- **WHEN** launch succeeds before configuration completes
- **THEN** the client SHALL finish the same configuration sequence

#### Scenario: Deferred launch response
- **WHEN** the adapter sends initialized but defers its launch response until configurationDone
- **THEN** the client configures breakpoints and completes the handshake without waiting for launch first
- **AND** breakpoint verification responses remain available to the caller

### Requirement: The Error Trapping option in an external session
A launch SHALL be able to name the adapter's exception filters for stopping at every error, and those for stopping only at an unhandled
one. The IDE SHALL send the first for Break on All Errors, and the second for the other two choices, at the start and at each change of
the option during the session. Where a launch names none the adapter offers, the adapter's defaults SHALL be sent.

#### Scenario: Changing the option while the program is stopped
- **WHEN** the person changes from Break on Unhandled Errors to Break on All Errors during a session whose launch names filters for both
- **THEN** the filters for every error are sent at once, and the program stays stopped

#### Scenario: A debugger that can't stop at every error
- **WHEN** Break on All Errors is chosen, and the launch names no filter for it that the adapter offers
- **THEN** one line in Immediate says that the option has no effect in this session, and names the debugger
- **AND** it does so too where the debugger lacks a named filter, and those left are no more than an unhandled error's

#### Scenario: A line about something that isn't happening, with Immediate closed
- **GIVEN** Immediate is closed, or behind another tab
- **WHEN** a session's first line comes about something the debugger ignores: this option, a breakpoint's condition, hit count or
  message, or the stop that F8 asked for
- **THEN** Immediate is shown, and a code window that had the keyboard keeps it, also under a dialog that closes later
- **AND** a person who closes it again isn't shown it a second time in that session

#### Scenario: The debugger refuses a change
- **WHEN** the adapter refuses the filters during the session
- **THEN** its reason is reported, and the session goes on

### Requirement: Source breakpoint line compatibility

The client SHALL include the legacy `lines` array alongside `breakpoints` in every `setBreakpoints`
request. Both arrays SHALL represent the same line numbers in the same order.

#### Scenario: Run To Cursor adds a temporary line

- **WHEN** a live replacement includes a temporary breakpoint
- **THEN** both arrays end with its line

#### Scenario: Clearing a source's breakpoints

- **WHEN** a source's breakpoints are cleared
- **THEN** both arrays are empty

### Requirement: Stop-scoped asynchronous inspection
The session SHALL preserve remote thread/frame IDs, source information and variable references and SHALL
reject inspection results belonging to a different session or expired stop. Consumers SHALL be able to
check a stop identity again when applying a result after UI dispatch.

#### Scenario: Delayed locals response
- **WHEN** a variable response arrives after resume and a new stop, even with reused remote IDs
- **THEN** the old inspection fails instead of being offered as current locals

### Requirement: Race-safe execution state
The session SHALL invalidate stopped inspections before sending continue or a step command and SHALL NOT
overwrite a newer stopped event when that request completes. A definitive refusal SHALL establish a fresh
stop; an uncertain resume cancellation or timeout SHALL fault and release the session.

#### Scenario: Immediate second breakpoint
- **WHEN** a stopped event arrives before a successful continue response
- **THEN** the session remains at that new stop after the response

### Requirement: Observable session lifetime
The session SHALL expose bounded, ordered updates and raw events, including output. A full queue SHALL
await room outside the snapshot lock and backpressure the connection. Consumers SHALL drain updates
independently of responses. Program termination and adapter process completion SHALL be distinct.
Disconnect SHALL request debuggee termination, retain process diagnostics and release ownership even
on failure. An unanswered disconnect SHALL end after a bounded quiet wait with a capture note.

#### Scenario: Adapter remains alive after program termination
- **WHEN** the program terminates but the adapter still awaits disconnect
- **THEN** the session reports the program ended and can explicitly disconnect and await owned cleanup

#### Scenario: The program ends while a request is on its way
- **WHEN** the adapter says that the program has ended, and is gone before a request reaches it
- **THEN** the session has ended, and no failure is reported

#### Scenario: An adapter never answers disconnect
- **WHEN** the reply wait expires without a disconnect response
- **THEN** the client abandons the request and closes the adapter's input through the usual cleanup path
- **AND** the capture records the missing reply as a note and mentions any unconfirmed debuggee termination

### Requirement: Batched IDE updates
The IDE SHALL apply waiting session updates in order in one UI dispatch per batch and join consecutive
output texts without losing or duplicating bytes. Run To Cursor restoration SHALL start ahead of the stop's
dispatch without awaiting its response in the reader.

#### Scenario: Output flood while the UI is busy
- **WHEN** an adapter sends 10,000 output events after a stop and then a pending stackTrace response
- **AND** the consumer temporarily stops draining updates
- **THEN** the session remains stopped and resumes delivering every output byte in order
- **AND** the inspection completes once the queues drain

### Requirement: Explicit IDE debug launch
The IDE SHALL offer an explicit JSON-file launch command and SHALL NOT execute launch files merely because
a project opens. Executable, working-directory and source paths SHALL resolve from the selected file's
directory; command arguments and adapter launch fields SHALL pass unchanged without shell interpretation.

#### Scenario: Launch an existing workspace
- **WHEN** the user selects a valid launch file from the Run menu
- **THEN** the IDE owns one external session and prevents concurrent interpreter runs
- **AND** F5, Break, End and stepping route to that session according to its state

### Requirement: A launch file SHALL start only a command the person has agreed to
Before a launch file starts its adapter, the IDE SHALL ask the person, unless they have agreed to exactly that command for
that launch file. The command is the resolved executable, the arguments in order, the working directory, and the name and
value of each environment variable the file sets or removes, with where the executable and the working directory lead once
links are followed. The question SHALL show all of it with nothing cut, and SHALL write a character that would start a
line, reorder the text or not show as its code. Each of its lists SHALL say how many it holds, since a long one scrolls. No
theme or look SHALL change how it is drawn. It SHALL be a security prompt that no automation tool can answer, with
declining as its default. The IDE SHALL start the configuration it asked about, never the file read again.

An add-in's launch SHALL NOT be asked about here: the person's consent to the add-in covers what its launches start.

#### Scenario: A command that is new or has changed
- **WHEN** the person picks a launch file whose command they haven't agreed to, or that differs in any part from the one
  they last agreed to for that file
- **THEN** the IDE asks, and says which of the two it is
- **AND** the adapter starts only on a Yes, and a No leaves no session behind

#### Scenario: A command agreed to before
- **WHEN** the person picks a launch file whose command is the one they last agreed to for it
- **THEN** the adapter starts without that question, in a later session too

#### Scenario: Code from outside this computer as well
- **WHEN** the launch file, or a loaded project's code, came from outside this computer and hasn't been allowed
- **AND** the command isn't agreed to either
- **THEN** one question covers both, and one Yes answers both

#### Scenario: A path that leads to another computer
- **WHEN** the executable or the working directory names another computer, or a link on the way does
- **THEN** the question says so
- **AND** nothing contacts that computer before the person has answered

#### Scenario: What is kept, and what is told
- **WHEN** the person agrees
- **THEN** the agreement is kept in the user's profile, with a hash in place of the command, and never beside the launch file
  or the project
- **AND** neither a log nor an automation reply gives an environment variable's value or an argument
- **AND** a reply that says the question is open puts each name the launch file wrote on one line, cut short, and names at most
  ten variables

### Requirement: A launch an add-in contributes SHALL run only when the user asks for it
An add-in MAY contribute a debug launch: a title, which projects it runs, and what makes the launch
configuration for a run. The IDE SHALL ask it for a configuration only when a run of it starts, never when a
project opens, under the session's cancellation, and SHALL check the configuration as a launch file is
checked, with its executable and working directory fully qualified. The session SHALL be given the saved
gutter marks of the project, as a launch file's is. When the launch is taken out, as it is when its add-in is
disabled or loses its consent, a session it started SHALL end as End ends it, even while it is still starting,
and the user SHALL be told why.
The person's consent to the add-in covers the command it makes, so the IDE SHALL NOT ask about that command.

#### Scenario: The user chooses the launch for F5
- **WHEN** the user chooses the launch under F5 Runs, and presses F5
- **THEN** the add-in is asked for the configuration then, and an external session starts with the project's
  saved gutter marks
- **AND** the choice is there the next time the project opens

#### Scenario: The add-in is turned off while its session is starting
- **WHEN** an add-in is disabled after its launch started an adapter that hasn't answered `initialize`
- **THEN** the session ends, no adapter process is left running, and Immediate names the add-in

#### Scenario: The add-in is turned off during someone else's session
- **WHEN** an add-in is disabled while a session from a launch file, or from another add-in's launch, is running
- **THEN** that session goes on

### Requirement: F5 launch choice and profile default
F5 SHALL honor an explicit choice first, including the interpreter. Otherwise it SHALL use the profile's
`defaultRunner` if registered and claiming the project, and SHALL leave the user sidecar and project files untouched.
If the profile runner is unavailable, F5 SHALL follow the runner prompt and usual default rules. The status bar SHALL
report the unavailable runner once per project in a session when F5 starts a runner.

#### Scenario: A profile names an applicable launch
- **GIVEN** a profile names a registered launch that claims the startup project and the project has no stored choice
- **WHEN** the user presses F5
- **THEN** that launch starts without asking which runner to use, and F5 Runs checks it
- **AND** the project files and stored run choice are untouched

#### Scenario: A stored interpreter choice overrides the profile
- **GIVEN** a profile names a registered launch that claims the startup project
- **WHEN** the project's stored choice is In the IDE and the user presses F5
- **THEN** the interpreter runs and F5 Runs checks In the IDE

#### Scenario: The profile's launch is unavailable for the project
- **GIVEN** an interpreter startup project without a stored choice
- **WHEN** its profile names a launch that is missing or does not claim it and the user presses F5
- **THEN** the interpreter runs and the status bar names the unavailable profile runner once per project in the session

#### Scenario: A stored choice names one add-in's launch
- **GIVEN** two add-ins whose id and launch title, joined by a slash, read alike
- **WHEN** the user chooses one's launch under F5 Runs and presses F5, in that session or a later one
- **THEN** that launch starts, and never the other add-in's
- **AND** a choice an earlier version kept as one text that could name either counts as no choice
- **AND** a choice made since in an earlier version, which leaves this version's launch in the record, stands over that launch

### Requirement: Usual F5 default launch
F5 SHALL default to the IDE's run engine when it can run the project and no usual add-in default applies.
For a project whose type came from an add-in, the usual default SHALL be that add-in's first registered launch
that claims the project if the project type does not offer IDE runs or the run engine declines it (#4111, #7702).
The add-in SHALL be matched by its whole id. One F5 SHALL ask each launch at most once whether it runs the project before
it either starts one or shows the runner prompt.

#### Scenario: An add-in project has its own launch
- **GIVEN** the startup project's type came from an add-in, the IDE's run engine declines it, and neither a stored F5 choice
  nor an applicable profile runner exists
- **WHEN** the user presses F5 and the only launch that claims the project comes from that add-in
- **THEN** F5 starts that launch and F5 Runs checks it
- **AND** the status bar names it and points to F5 Runs once per project in the session

### Requirement: Default F5 launch notice
When F5 starts a default launch, the status bar SHALL name it and direct the user to Run > F5 Runs once per project
in a session. A start that asks which runner to use SHALL show no default launch notice. If both notices are due,
the status bar SHALL show the unavailable profile runner first for 10 seconds and then the default launch for 10
seconds. If only one notice is due, it SHALL appear immediately for 10 seconds. Both notices SHALL survive ordinary
adapter startup updates.

#### Scenario: F5 uses a default launch
- **WHEN** F5 uses the default launch
- **THEN** the status bar names the default launch and directs the user to Run > F5 Runs once per project in a session

#### Scenario: The profile runner is unavailable and F5 uses a default launch
- **GIVEN** both notices are due for the project
- **WHEN** F5 starts the default launch
- **THEN** the status bar shows the unavailable profile runner for 10 seconds, followed by the default launch for 10 seconds

#### Scenario: A pending default launch notice is interrupted
- **GIVEN** the status bar is showing the unavailable profile runner and a default launch notice is pending
- **WHEN** a newer message replaces the first notice, the project closes, or the default notice comes due for
  a project that is no longer the startup project or now has a stored F5 choice, or names a launch its add-in has
  since withdrawn
- **THEN** the status bar skips the pending default launch notice and keeps it due for the next eligible F5

### Requirement: First F5 runner prompt
When two or more runners can run the project and no stored choice or applicable profile runner exists, the first
F5 SHALL ask which runner to use (#696). It SHALL list In the IDE first if available, then the launches that claim
the project. If only launches can run it, the first eligible launch from the project's own add-in SHALL come first
when offered. F5 SHALL select the first entry and store the answer as the project's choice. Cancelling SHALL start
nothing and keep nothing.

#### Scenario: An add-in offers a launch
- **GIVEN** the stock profile and an interpreter startup project with no stored choice
- **WHEN** an add-in contributes a launch that runs the project and the user presses F5
- **THEN** F5 asks whether to run it in the IDE or with the launch, and F5 Runs and Start Once With list the launch
- **AND** the answer is kept as the stored choice, and later F5s run it without asking

#### Scenario: Only contributed launches run the project
- **GIVEN** the IDE's run engine cannot run the startup project and it has no stored choice or applicable profile runner
- **WHEN** two or more contributed launches claim it and the user presses F5
- **THEN** F5 asks which launch to use without showing In the IDE or a default launch notice
- **AND** the first eligible launch from the project's own add-in is selected if offered
- **AND** the answer is kept as the stored choice, and later F5s run it without asking

#### Scenario: The first F5's question is cancelled
- **GIVEN** F5 asks which runner to use for the startup project
- **WHEN** the user cancels F5's question
- **THEN** nothing starts, no choice is kept, and the next F5 asks again

### Requirement: F5 Runs lists applicable choices
Run > F5 Runs SHALL list every contributed launch that runs the startup project, with the effective choice checked.
It SHALL list In the IDE only if the IDE's own run engine can start the project or In the IDE is the project's
stored choice.

#### Scenario: The IDE's run engine cannot start an add-in project
- **GIVEN** the IDE's own run engine cannot start the startup project and an add-in offers a launch for it
- **WHEN** the user opens the Run menu
- **THEN** F5 Runs lists the launch and checks it if it is the effective choice
- **AND** In the IDE appears only for a stored In the IDE choice, which is shown checked

### Requirement: Stored F5 launch choice
The choice SHALL be remembered per project, for that user, in the user's profile (#5922), by the contributing add-in's id
and the launch's title. A chosen launch that is gone or no longer runs the project SHALL leave F5 to the
interpreter, with a status message that says so, and SHALL stay chosen, shown under F5 Runs as not available so
the user can set it back.

#### Scenario: The chosen launch is gone
- **WHEN** F5 is pressed for a project whose chosen launch is no longer contributed
- **THEN** the interpreter runs, a status message says why, and the choice stays

### Requirement: Scope of the F5 launch choice
Run > Start Once With SHALL run a contributed launch once without changing what F5 runs. F5, Run > Start and stepping
from idle SHALL follow the choice. Run To Cursor, Restart and Start With Full Compile SHALL stay the interpreter's.

#### Scenario: Starting once with a contributed launch
- **WHEN** the user selects a contributed launch under Run > Start Once With
- **THEN** Run > Start Once With runs that launch once without changing what F5 runs

### Requirement: Stepping from idle with a contributed launch
A contributed launch SHALL be able to say which launch arguments make its debugger stop where the program's code begins. With
nothing running, Step Into, Step Over and Step Out SHALL start the launch F5 would start, after F5's questions, with those
arguments set over its own.

#### Scenario: A debugger that can stop at the start
- **GIVEN** F5 would start a launch that has arguments for the stop
- **WHEN** the person presses F8 with nothing running
- **THEN** the program starts with them, and its first stop is shown like any other

#### Scenario: Only a debugger that can't stop at the start runs the project
- **GIVEN** F5 would start a launch without such arguments, and the interpreter doesn't run the project
- **WHEN** the person presses F8 with nothing running
- **THEN** nothing starts, and the status bar says why and that F5 starts it

#### Scenario: The interpreter runs the project too
- **GIVEN** F5 would start a launch without such arguments, and the interpreter runs the project
- **WHEN** the person presses F8 with nothing running
- **THEN** the interpreter starts it and stops where its code begins, and the status bar says that this run is in the IDE
- **AND** that notice stays up through the stop

#### Scenario: Nothing runs the project
- **WHEN** neither the interpreter nor a contributed launch runs the startup project
- **THEN** the step commands are disabled

#### Scenario: The debugger doesn't stop
- **WHEN** the program ends without having stopped, though F8 started it with the arguments for the stop
- **THEN** one line in Immediate says so, and names the debugger

### Requirement: Contributed launch eligibility and F5 enablement
Whether a launch runs the project SHALL be asked when the Run menu opens or a run starts. For F5's enabled
state on an add-in project, answers from its effective launch or the launches checked to enable the runner prompt
SHALL be reused at requery until the choice, launch or described project changes.

#### Scenario: A run starts
- **WHEN** a run starts
- **THEN** the IDE asks whether a launch runs the project

### Requirement: Ending a contributed launch during configuration
Ending a session whose configuration is still being made SHALL end it, whether or not the add-in heeds its
cancellation.

#### Scenario: Ending before the configuration is ready
- **WHEN** the user ends a session whose configuration is still being made
- **THEN** the session ends, whether or not the add-in heeds its cancellation

### Requirement: Remote debugger presentation
The IDE SHALL populate Call Stack and Locals asynchronously from the current stop, reject stale inspection
results, and fetch aggregate children without blocking the UI. It SHALL expose output and failures and SHALL
refuse unsupported remote operations rather than applying them to the interpreter.

#### Scenario: Fetching aggregate children
- **WHEN** the IDE fetches aggregate children
- **THEN** the UI is not blocked

### Requirement: Remote inspection during a resume
Pending resume commands SHALL retain the displayed inspection while disallowing evaluation. A definitive
refusal without an intervening execution event SHALL preserve frames, selected frame, locals and execution
location under the fresh stop identity. An accepted resume SHALL clear inspection even when the adapter sends
no continued event.

#### Scenario: Resume during inspection
- **WHEN** the adapter accepts continue while a locals request is pending
- **THEN** the old locals are cleared and the late response does not repaint them

#### Scenario: Adapter refuses a resume
- **WHEN** a continue or step request fails definitively without a new stopped or continued event
- **THEN** the displayed stop and selected caller remain visible and usable, and the refusal is reported
- **AND** pending inspection results from before the request remain expired

### Requirement: External session visibility and cleanup
The IDE SHALL expose its current or most recent external debug connection in the shared servers view and
capture its traffic using the shared conversation log. Program completion, End and IDE closure SHALL release
the owned adapter and return run controls to their idle route.

#### Scenario: End while starting
- **WHEN** the user ends a session while its adapter is initializing
- **THEN** startup is cancelled and the adapter is cleaned up without starting an interpreter run

### Requirement: Selected external frame inspection
The IDE SHALL select the top frame at every new external stopped event and SHALL allow selection of another frame
from that stop in Call Stack. Locals SHALL clear immediately and asynchronously display the selected frame's
non-expensive scopes. Late results from an earlier selection or expired stop SHALL NOT replace current
locals. Unrelated session notifications SHALL preserve selection.

#### Scenario: Switch frames before locals arrive
- **WHEN** a caller's variables request is pending and the user selects the top frame again
- **THEN** only the top frame's variables may populate Locals, even if the caller's response arrives last

#### Scenario: Select a caller without moving execution
- **WHEN** the user selects a caller in the external Call Stack
- **THEN** its loaded source is revealed and its locals are inspected
- **AND** the execution highlight and Show Next Statement still identify the actual top frame

#### Scenario: Resume and stop again
- **WHEN** a selected caller's inspection overlaps a resume and a new stop
- **THEN** the old selection and inspection expire and the new stop selects its top frame

### Requirement: A stop on an error says which error
When an external session stops with the reason `exception`, the IDE SHALL show the run-time error dialog with what the debugger
says of the error, and SHALL name the debugger in the dialog's title. The dialog SHALL offer Continue, End and Debug. The same text
SHALL go into Immediate, and into the last run-time error that the automation tools report.

#### Scenario: Answering the dialog
- **WHEN** the person chooses Continue, End or Debug
- **THEN** the program is resumed, the session is ended, or the program stays stopped at the line

#### Scenario: The program goes on without an answer
- **WHEN** the program leaves the stop or the session ends while the dialog is open
- **THEN** the dialog closes, and neither resumes nor ends anything

### Requirement: Where the text of an external error comes from
The text SHALL be the message in the adapter's answer to `exceptionInfo`, with its `exceptionId` in front unless the message holds it.
Without that answer, the text SHALL be the stop's own `text` and `description`, each said once. The IDE SHALL wait about a second at most
for the answer. The text SHALL be shown as plain text, without control or hidden characters, and SHALL be cut at 1,000 characters.

#### Scenario: A debugger that sends the name and the message apart
- **WHEN** a stop has the text `ZeroDivisionError` and the description `division by zero`, and the adapter has no `exceptionInfo`
- **THEN** the dialog says `ZeroDivisionError: division by zero`

#### Scenario: A debugger that says nothing
- **WHEN** neither the stop nor the adapter says anything of the error
- **THEN** the dialog says that the program stopped on an error, and that the debugger didn't say which one

#### Scenario: An answer that comes too late
- **WHEN** the program has left the stop before the adapter answers
- **THEN** no dialog is shown for it

### Requirement: The stopped line is marked in the file's editor
When an external session stops in a file of a loaded project, that file's editor SHALL mark the line and scroll to it,
opening a fold over it. That holds for a code window and for the text editor of a file the project carries. The mark SHALL
move with each stop, and SHALL go when the program resumes or the session ends.

#### Scenario: Stepping through a carried file in another language
- **WHEN** a debugpy session stops at line 9 of an `app.py` that the project carries
- **THEN** the text editor for `app.py` marks line 9, and no other editor marks a line

### Requirement: External Immediate evaluation
While an external session owns the run, the IDE SHALL evaluate Immediate lines through that adapter,
using the selected stopped frame and DAP REPL context. It SHALL preserve adapter-specific syntax,
display successful result text and adapter errors, and never fall back to the interpreter.

#### Scenario: Evaluate in the caller
- **WHEN** a stopped external caller is selected and the user submits an Immediate line
- **THEN** the adapter receives the line with that caller's frame ID and REPL context
- **AND** the response is displayed and locals are refreshed without moving execution

### Requirement: External Immediate evaluation lifetime
The IDE SHALL permit only one pending Immediate evaluation and SHALL refresh selected-frame locals
after a completed evaluation while the original stop remains current. It SHALL NOT automatically retry
evaluation, which can have side effects.

#### Scenario: Inspection changes during evaluation
- **WHEN** the selection, stop or external session changes before an evaluation completes
- **THEN** the old response is replaced by an expired-context diagnostic
- **AND** adapter output events remain visible independently, except those in the `telemetry` category

#### Scenario: Output arrives during evaluation
- **WHEN** the adapter emits output while an Immediate request is pending
- **THEN** output and the eventual response are appended without using a stale editor line

#### Scenario: Adapter refuses a line
- **WHEN** the adapter rejects a current-frame evaluation
- **THEN** Immediate displays its error and permits another submission

### Requirement: Session-only external breakpoint editing
The IDE SHALL initialize external source breakpoints from launch JSON and saved IDE marks and SHALL route gutter/F9 and Clear All
to the active external session once launch configuration is complete. Changes SHALL NOT modify the launch file
or saved interpreter marks. Per-source replacements SHALL include the complete desired set, including an empty
set for removal, and SHALL be allowed while running or stopped. Late replies SHALL NOT replace newer intent
or affect another session.

#### Scenario: Rapid edits to one source
- **WHEN** the user changes a source's breakpoints while its replacement request is pending
- **THEN** the newest complete set is sent after that request and only its reply supplies final verification

#### Scenario: Verification and relocation
- **WHEN** an adapter verifies, relocates or rejects a requested breakpoint
- **THEN** the gutter distinguishes that state at the requested line and exposes the requested line, adapter line,
  verification and adapter message on hover

#### Scenario: Clear refused
- **WHEN** the adapter refuses a removal or its outcome is uncertain
- **THEN** the affected markers remain visible as unverified and the failure is reported
- **AND** the IDE does not claim the backend has cleared them

#### Scenario: Adapter changes verification
- **WHEN** a breakpoint event names the ID of an owned non-pending breakpoint
- **THEN** its verification and resolved line update without changing the requested line

#### Scenario: Another launch
- **WHEN** an external session ends and another is launched
- **THEN** session edits are discarded and the launch file seeds the new set

### Requirement: External expression watches
The IDE SHALL keep a separate external expression-watch list for the IDE session and SHALL evaluate it
in the selected stopped external frame using DAP context `watch`. It SHALL preserve result text, type and
expandable variable references, display refusals per expression, and discard replies from obsolete stops,
frames or watch definitions. External watch definitions SHALL NOT alter interpreter watches.

#### Scenario: Adapter rejects an expression
- **WHEN** an adapter refuses one watch expression
- **THEN** its row displays the error while other expressions remain evaluable

#### Scenario: Expand a watch
- **WHEN** a watch result has a nonzero variables reference and the user expands it
- **THEN** children are fetched asynchronously for the same stop

#### Scenario: Break-condition types
- **WHEN** an external watch is added or edited
- **THEN** only expression watches are offered; interpreter break-condition watches remain unchanged

### Requirement: External watch value refresh and clearing
Resume and End SHALL clear remote values. Stop, frame selection, watch edits and Immediate completion SHALL
refresh values.

#### Scenario: Select another frame
- **WHEN** the user selects another external call-stack frame
- **THEN** old values clear and expressions are evaluated in that frame, including frame ID zero

### Requirement: External hover data tips
While an external session is active, the editor SHALL evaluate hovered identifiers only against the selected stopped external frame, using evaluate context hover, and only when the adapter advertises supportsEvaluateForHovers as true. It SHALL NOT evaluate these tips through the interpreter. An unsuccessful evaluation SHALL display no value tip. External data tips SHALL take precedence only while a stop and selected frame exist; otherwise the editor SHALL retain language-server quick info.

#### Scenario: Running external session
- **WHEN** the external program is running without a stop
- **THEN** hovering an identifier requests language-server quick info

#### Scenario: Selected caller value
- **WHEN** the user selects a caller frame and dwells over an identifier with a hover-capable adapter
- **THEN** the editor displays the adapter result for that identifier in the selected caller frame

#### Scenario: Unsupported or unresolved hover
- **WHEN** the adapter does not advertise hover support or refuses the identifier
- **THEN** the editor displays no external value tip

### Requirement: External hover inspection lifetime
The editor MUST discard pending and displayed external tips when the pointer moves away, the editor detaches, or the external inspection changes, including frame selection, Immediate evaluation, stepping, resume, End and relaunch.

#### Scenario: Late reply after frame selection
- **WHEN** a hover reply arrives after the selected frame changes
- **THEN** the old result is not displayed

#### Scenario: Visible tip after resume
- **WHEN** execution resumes with a data tip visible
- **THEN** the tip closes and its attached text is cleared

### Requirement: External inspection invalidation
The client SHALL advertise `supportsInvalidatedEvent` during initialization. An `invalidated` event while
stopped SHALL expire pending inspection replies and refresh the stopped stack, scopes, variables and watch
values without resuming execution. The IDE SHALL retain the selected frame ID if present in the refreshed
stack, otherwise select the top frame.

#### Scenario: Adapter changes stopped values
- **WHEN** the adapter emits `invalidated` while a caller is selected
- **THEN** the stack and selected caller's scopes, Locals and Watches refresh
- **AND** replies belonging to the earlier inspection cannot repaint the refreshed values

### Requirement: Scope of external inspection invalidation
The single-thread inspection SHALL refresh in full regardless of area, thread or frame hints, including
omitted, empty and unknown areas. Events without a current stop SHALL NOT initiate stopped inspection.

#### Scenario: Invalidation while running
- **WHEN** the adapter emits `invalidated` while execution is running
- **THEN** no stopped frame inspection is requested
- **AND** the next stop refreshes normally

### Requirement: External Set Next Statement
The IDE SHALL gate external Set Next Statement on `supportsGotoTargetsRequest`. While stopped it SHALL
request `gotoTargets` with the active editor's source path and one-based caret line, then send `goto` with
the first target ID and stopped thread ID. Without the capability it SHALL retain the existing unsupported
command message and send neither request.

#### Scenario: Move to the caret
- **WHEN** a capable stopped adapter returns multiple targets for the caret line
- **THEN** goto receives the first target and the stopped thread
- **AND** the next stopped event supplies the displayed current line

### Requirement: External Set Next Statement inspection and location
Empty targets or a refused request SHALL report the adapter's message and preserve stopped inspection and
location. A successful move SHALL use the following stopped event for its new location, with the same
inspection lifetime rules as other resumes.

#### Scenario: Move refused
- **WHEN** gotoTargets returns no targets or either request is refused
- **THEN** Immediate reports the adapter's message and the stopped inspection remains available

#### Scenario: Refused resume does not navigate the editor
- **WHEN** a goto, continue or step request is refused without an adapter stopped event
- **THEN** the IDE SHALL retain the editor caret and scroll position alongside the stopped inspection

### Requirement: Launch breakpoint options
The IDE SHALL accept optional `condition`, `hitCondition` and `logMessage` strings on launch-file breakpoint
entries, applying each to every line. Non-string values, including null, SHALL be refused before starting
an adapter using the existing localized diagnostic naming the file and one-based entry. A launch-file
condition SHALL take precedence over a gutter condition on the same line for that session (#4143).

#### Scenario: Launch condition precedence
- **WHEN** a launch entry and gutter mark have conditions on the same line
- **THEN** initial and live setBreakpoints requests use the launch condition, including after a gutter condition edit

#### Scenario: Invalid launch option type
- **WHEN** a launch breakpoint option has a non-string value
- **THEN** no adapter starts and Immediate identifies the file and one-based entry

### Requirement: Launch breakpoint option capabilities
The IDE SHALL gate `condition`, `hitCondition` and `logMessage` on `supportsConditionalBreakpoints`,
`supportsHitConditionalBreakpoints` and `supportsLogPoints`, respectively. It SHALL omit each unsupported
field while keeping the breakpoint and supported fields, explaining each omission once per session in
localized Immediate output. Live updates and Run To Cursor cleanup SHALL preserve options on retained
user breakpoints (#4143).

#### Scenario: Supported launch options
- **WHEN** a launch entry contains string breakpoint options and the adapter advertises their capabilities
- **THEN** initial and subsequent setBreakpoints requests carry those options on each retained line

#### Scenario: Unsupported launch options
- **WHEN** the adapter does not advertise one of the requested breakpoint capabilities
- **THEN** the corresponding field is omitted, the breakpoint remains and one notice names the ignored field
- **AND** repeated breakpoint updates do not repeat that notice during the session

#### Scenario: Run To Cursor and removal
- **WHEN** Run To Cursor adds and removes its temporary breakpoint
- **THEN** retained user breakpoint options remain intact and the temporary breakpoint has no options
- **AND** removing a user breakpoint and re-adding it does not restore that breakpoint's launch options

### Requirement: External run state in the IDE chrome
The IDE SHALL derive the title tag and status message from the external session while it is active,
without changing the interpreter debugger's state. External state changes SHALL refresh the title and
OS window title. A stopped session SHALL show the localized break tag and clear the status message to
Ready, as an interpreter break does; a running session SHALL show the run tag and running message.

#### Scenario: External stop and resume
- **WHEN** an external session stops at a breakpoint or after a step
- **THEN** the title shows the break tag and the status bar shows Ready
- **WHEN** the external program resumes
- **THEN** the title shows the run tag and the running status message returns

### Requirement: IDE chrome after an external session ends
Ending the session SHALL immediately restore the design tag and Ready when its state becomes Ended
or Faulted, even while adapter cleanup remains active (#2965).

#### Scenario: External session end
- **WHEN** the session ends
- **THEN** the title shows the design tag and the status bar shows Ready before adapter cleanup completes

### Requirement: Unresponsive adapter End notice
When End requires forced adapter termination, Immediate SHALL show one localized sentence naming the
adapter and elapsed wait in seconds, without the cancelled disconnect exception or raw exit diagnostics.
Nonempty standard error SHALL follow as a separate block; empty standard error SHALL add no output.
Raw exit and forced-termination details SHALL remain in the log and protocol inspector (#2980).

#### Scenario: Adapter does not answer End
- **WHEN** cleanup kills the adapter after an unanswered disconnect
- **THEN** Immediate reports the adapter name and wait once in the selected IDE language
- **AND** the protocol inspector retains the exit code and forced-termination detail

#### Scenario: End cancels startup after stopped inspection becomes available
- **WHEN** stopped-frame inspection is available while the startup thread request is still pending
- **AND** End cancels startup and the adapter does not answer disconnect
- **THEN** startup cleanup SHALL await End's disconnect cleanup before disposing the session
- **AND** Immediate SHALL show the same single localized notice and separate standard-error block,
  without a connection-closed diagnostic (#3858)

### Requirement: IDE breakpoint condition storage
The IDE breakpoint store SHALL retain an optional condition expression on an existing breakpoint and
SHALL persist it in the per-user sidecar with the breakpoint's header-relative code line (or file-relative
header line). Removing a breakpoint SHALL forget its condition; an empty expression SHALL remove only
the condition.

#### Scenario: Header changes without losing a condition
- **GIVEN** an IDE breakpoint has a condition expression
- **WHEN** a header refresh moves its line
- **THEN** the condition moves with the breakpoint and survives saving and reopening the project

#### Scenario: Clearing a condition
- **WHEN** an existing breakpoint receives an empty condition expression
- **THEN** its line remains a breakpoint and reopening the project does not restore the condition

### Requirement: Gutter editing and presentation of breakpoint conditions
The gutter context menu SHALL offer Condition… with one expression field; confirming an empty expression
SHALL remove the condition, while cancelling SHALL keep it. A conditional breakpoint SHALL have a distinct
glyph and a tooltip showing its expression and adapter verification/message (#2914).

#### Scenario: Confirming an empty breakpoint condition
- **WHEN** the developer confirms an empty expression
- **THEN** the IDE removes the condition

### Requirement: Conditional breakpoint capability and fallback
The IDE SHALL include breakpoint conditions in initial and live `setBreakpoints` requests only when the
adapter advertises `supportsConditionalBreakpoints`. Without that capability it SHALL omit the condition from
breakpoints and explain once per session in localized Immediate output that conditions are ignored.
Launch-file conditions SHALL follow the launch breakpoint options requirement.

#### Scenario: Capable adapter
- **WHEN** an IDE breakpoint with a condition is sent to a capable adapter
- **THEN** its source breakpoint contains the line and condition expression

#### Scenario: Incapable adapter
- **WHEN** a run first receives a conditional breakpoint without condition evaluation support
- **THEN** it keeps the breakpoint without the condition and emits one localized notice for that run

### Requirement: Interpreter evaluation of breakpoint conditions
Interpreter runs SHALL evaluate conditions in the executing frame using the read-only watch evaluator,
stop only for true results, and stop with the expression and error in Immediate when evaluation fails.

#### Scenario: Interpreter condition
- **WHEN** an interpreter breakpoint has a condition
- **THEN** the condition reads the executing frame's scope and a false result skips the breakpoint
- **AND** an evaluation error stops and reports the expression and error in Immediate
- **AND** stepping, pause, watches and Run To Cursor still stop independently of a false condition

### Requirement: External Run To Cursor

A stopped external session SHALL support Run To Cursor from the Debug command and automation
using a saved source path and a temporary breakpoint alongside the user's breakpoints, including
conditions. The temporary breakpoint SHALL NOT change the saved breakpoint set or editor gutter.
An unverified or relocated temporary breakpoint SHALL refuse the command with the adapter's reason
without continuing.

#### Scenario: The adapter refuses the temporary target
- **WHEN** the adapter returns an unverified breakpoint or moves it to another line
- **THEN** Run To Cursor restores the source's user set without sending continue
- **AND** the refusal reports the adapter's message and any relocated line

### Requirement: External Run To Cursor breakpoint restoration
The next stop, End or a request failure SHALL restore the user's source
breakpoints, without holding up the reader of the adapter's events; a session that has ended SHALL
drop the temporary line without a request. A refused restoration SHALL be reported with the line
where the adapter may stop again, and SHALL NOT end the session.

#### Scenario: A user breakpoint stops before the cursor
- **GIVEN** an external session stopped with user breakpoints and conditions
- **WHEN** Run To Cursor continues and stops at another breakpoint first
- **THEN** the temporary line is removed and the user breakpoints and conditions remain

### Requirement: External Run To Cursor automation result
Automation SHALL report the actual top source frame and line, running or ended, and identify a stop before
the requested target.

#### Scenario: Automation reports an earlier stop
- **WHEN** Run To Cursor continues and stops at another breakpoint first
- **THEN** automation reports the actual stop and that it was before the cursor target
