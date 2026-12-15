## Why

Configuration a user writes by hand reaches the wire in two protocols, and the body rule that pseudonymises an export is
textual: it finds paths and document addresses, so a token, an environment variable or an internal host in that
configuration went out as written. A language server's settings were covered by #7114, which left the requirement
saying body redaction has no structural pass. A debug session's launch configuration was still uncovered (#7118).

## What Changes

- Modify "An export SHALL be shown before it leaves, and SHALL pseudonymise rather than erase": the messages that carry
  configuration a user wrote get one structural step, every string and number in that configuration replaced whole by
  its session pseudonym, and a carrier that can't be read whole is withheld.
- Add a scenario naming the carriers: a language server's `initializationOptions`, `settings` and the client's reply to
  `workspace/configuration`, and a debug session's `launch`, `attach`, `restart`, `runInTerminal` and
  `startDebugging` arguments.

## Impact

- Affected spec: `protocol-inspector`.
- Affected code: `ConversationRedactor.Message` and its carrier table.
- Affected docs: `docs/dap-client.md`.
