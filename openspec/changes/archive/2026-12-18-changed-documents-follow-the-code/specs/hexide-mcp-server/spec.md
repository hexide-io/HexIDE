## MODIFIED Requirements

### Requirement: Debugger replies name documents edited during the run

Until an interpreter or external run ends, `get_debug_state` and `set_breakpoints` replies SHALL name
documents whose current code differs from their code at the start of the run, including edits outside
these tools, and explain the possible line mismatch. The current code is the latest code reported by
either the code window or the document model. A document added during a run SHALL remain named once it
reports an edit, since it has no starting code to compare.

#### Scenario: Inspect lines after an edit
- **WHEN** code changes during a run
- **THEN** debug-state and breakpoint replies name the changed document while its code differs from its starting code

#### Scenario: An edit undone during the run
- **WHEN** a document's code is changed during a run and then changed back to what it was when the run started
- **THEN** debug-state and breakpoint replies no longer name it
