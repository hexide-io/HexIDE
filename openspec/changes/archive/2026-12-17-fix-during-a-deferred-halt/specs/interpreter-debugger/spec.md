## MODIFIED Requirements

### Requirement: Editing code during a run SHALL offer VB6's reset prompt
The IDE SHALL prompt to reset the project when code is edited during a run, except for an edit within
the editable lines of the document stopped at a deferred compile halt. To keep the run, an edit SHALL
stay between the start of the first editable line and the end of the last. It SHALL keep the same
line count if a later procedure, accessor or Declare would move. A paste at a stop with a fixed line
count SHALL still prompt.

#### Scenario: Editing while the project is running or paused
- **WHEN** the developer edits code while the project is running or in break mode, outside the deferred-halt exception
- **THEN** a localized prompt asks "This action will reset your project, proceed anyway?" with OK and Cancel
- **AND** choosing OK ends the run and keeps the edit, while choosing Cancel reverts the edit and lets the program continue

Procedures that are already executing keep their existing code. The reset prompt gives the developer
a way to apply other edits by restarting the project.

#### Scenario: Edit the body at a deferred compile halt
- **GIVEN** a deferred compile halt with editable lines for the procedure body
- **WHEN** the developer types within those lines and respects the line-count limit
- **THEN** the edit lands without a reset prompt and the current document text reaches the runtime on Continue
- **AND** editing the declaration, the closing statement or any other document still prompts

### Requirement: A deferred compile error SHALL halt at its procedure's declaration
The halt for a deferred compile error SHALL break on the procedure's declaration line, and SHALL give the error's own
line. The caller's arguments SHALL have been evaluated once before it. On Continue or step, the runtime SHALL
run a confined fix using those arguments, halt again with the new error if that fix still fails to compile,
or repeat the previous error if the text did not change or the edit is refused. Set Next Statement SHALL refuse there.

#### Scenario: An argument with a side effect
- **GIVEN** a call `BadArg Side("x")`, where `Side` logs "arg x" and `BadArg` has an `End If` with no block `If`
- **WHEN** the IDE runs the call
- **THEN** "arg x" is logged once, and the run halts with the break on `BadArg`'s declaration line
- **WHEN** the developer continues without editing
- **THEN** the same error halts again, and "arg x" is still logged once

#### Scenario: Fix the deferred procedure before continuing
- **GIVEN** a deferred compile halt for the call to `BadArg`
- **WHEN** the developer removes the stray `End If` inside the body and continues
- **THEN** the fixed procedure starts at its first statement, the caller continues, and "arg x" remains logged once

#### Scenario: The runtime refuses a body edit at Continue
- **GIVEN** a deferred compile halt with editable lines
- **WHEN** a change within those lines also changes which code is active outside the body, or changes a member's attribute lines
- **THEN** Continue halts again at the declaration with the same error
