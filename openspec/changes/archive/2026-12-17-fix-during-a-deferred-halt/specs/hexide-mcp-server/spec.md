## MODIFIED Requirements

### Requirement: Code edits during a run explain the running snapshot

During a run, `set_file_content` and document-mode `type_text` SHALL edit without a reset prompt.
Replies SHALL explain when edits take effect and which line numbers can be stale. At a deferred
compile halt with editable lines, the note SHALL report the range, any line-count constraint and
what Continue does with the edit wherever the running snapshot is reported. Design-mode replies
and tool descriptions SHALL remain unchanged.

#### Scenario: Prepare the next run while paused
- **WHEN** a caller changes a module using `set_file_content` at a stop without editable lines
- **THEN** the edit succeeds, the run remains paused, and the reply explains that the edit takes effect at the next run
- **AND** the note says the break location and breakpoints keep the running code’s line numbers

#### Scenario: Edit in design mode
- **WHEN** a caller edits code with no run active
- **THEN** the reply contains no running-snapshot warning

#### Scenario: Edit at a deferred compile halt
- **GIVEN** a deferred compile halt with editable lines
- **WHEN** the caller edits the halted procedure with `set_file_content`
- **THEN** the edit reply and the note in `get_debug_state` name the module and its editable lines
- **AND** the notes explain any line-count constraint, that Continue compiles a confined edit, and that a refusal by the runtime repeats the halt
- **AND** the notes say other edits take effect at the next run
