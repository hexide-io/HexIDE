## Why

VB6 SP6 runs a confined fix made during a deferred compile halt when the developer presses F5, with the
caller's arguments already evaluated. HexIDE can rebuild the procedure (#7348), but the reset prompt
prevents making the fix in the code window. See [case C of the oracle](../../../../docs/vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md#a-syntax-error-beside-procedures-that-compile-2026-12-17-7204).

## What Changes

- Publish the editable lines on the debug stop and let edits inside those lines reach the suspended run.
- Keep the reset prompt for code-window edits outside those lines or across a fixed line-count boundary.
- Describe the editable lines and the runtime's refusal behavior in the automation note.

## Capabilities

### Modified Capabilities

- `interpreter-debugger`: allow a confined edit at a deferred compile halt and document how it is resumed.
- `hexide-mcp-server`: report the editable lines in running-snapshot notes.

## Impact

The debug stop gains a value-only range. The interpreter, code window and automation notes use it for
the duration of the halt.
