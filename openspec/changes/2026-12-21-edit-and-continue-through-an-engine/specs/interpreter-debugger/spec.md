## MODIFIED Requirements

### Requirement: Editing code during a run SHALL offer VB6's reset prompt
The IDE SHALL prompt to reset the project when code is edited during a run, with two exceptions. At a deferred compile
halt, an edit within the document's editable lines SHALL land without the prompt. It SHALL keep the line count if a
later procedure, accessor or Declare would move, and a paste at a stop with a fixed line count SHALL still prompt. While
stopped where the engine takes edits on resume, an edit SHALL land without the prompt.

#### Scenario: Editing while the project is running or paused
- **WHEN** the developer edits code while the project is running or in break mode, outside both exceptions
- **THEN** a localized prompt asks "This action will reset your project, proceed anyway?" with OK and Cancel
- **AND** choosing OK ends the run and keeps the edit, while choosing Cancel reverts the edit and lets the program continue

Unless the stop's engine takes edits on resume, procedures that are already executing keep their existing code. The
reset prompt gives the developer a way to apply other edits by restarting the project.

#### Scenario: Edit the body at a deferred compile halt
- **GIVEN** a deferred compile halt with editable lines for the procedure body
- **WHEN** the developer types within those lines and respects the line-count limit
- **THEN** the edit lands without a reset prompt and the current document text reaches the runtime on Continue
- **AND** editing the declaration, the closing statement or any other document still prompts

#### Scenario: Editing at a stop whose engine takes edits
- **GIVEN** the program is stopped where its engine takes edits on resume
- **WHEN** the developer edits any of the project's documents
- **THEN** the edit lands without a reset prompt, and the engine is given it at the next resume

#### Scenario: Editing while the program runs, whatever its engine
- **WHEN** the developer edits code while the program is running rather than stopped
- **THEN** the reset prompt asks, whatever the engine takes at a stop
