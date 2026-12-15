## MODIFIED Requirements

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
