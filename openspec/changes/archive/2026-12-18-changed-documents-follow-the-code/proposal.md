## Why

After the reset prompt's Cancel restores the code, debugger replies can still list the document as changed and send callers looking for an edit that is gone (#7395).

## What Changes

- Debugger replies list documents whose latest reported code differs from their code at the start of the run.
- Documents added during the run stay listed after they report an edit.

## Impact

- Modified capability `hexide-mcp-server`.
