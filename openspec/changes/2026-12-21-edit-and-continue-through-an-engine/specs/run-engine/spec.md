## ADDED Requirements

### Requirement: A stop SHALL say whether its engine takes edits
Each stop an engine reports SHALL say whether the engine takes edits made while stopped there, which it SHALL judge at
the next resume. An engine that says nothing SHALL count as taking none. The IDE SHALL NOT judge whether an edit can be
applied to a running program: that is the engine's. The contract SHALL name no engine (#7478).

#### Scenario: An engine that takes edits at a breakpoint
- **GIVEN** the program stops at a breakpoint, and the stop says its engine takes edits
- **WHEN** the developer edits a procedure and continues
- **THEN** the engine is given the edited text as the program resumes, and the program runs it

#### Scenario: An engine that says nothing
- **WHEN** an engine's stop doesn't say whether it takes edits
- **THEN** an edit made there asks the reset prompt, as for an engine that takes none

### Requirement: A refused resume SHALL be reported, and SHALL fall back to the reset prompt
When an engine refuses a resume because it can't apply an edit, the program SHALL stay where it stopped. The IDE SHALL
show the engine's reason and ask VB6's reset prompt. OK SHALL end the run and keep the edits. Cancel SHALL keep the
edits and leave the program stopped. An edit the engine applied by restarting a procedure SHALL be reported, naming
the procedure, because its statements before the edit run again.

#### Scenario: An edit the engine can't apply
- **WHEN** the developer continues after an edit the engine can't apply
- **THEN** the program stays stopped, the engine's reason is shown, and the reset prompt asks

#### Scenario: Cancel after a refusal
- **WHEN** the developer answers Cancel to the prompt after a refusal
- **THEN** the program stays stopped and the edits stay in the editor, so the developer can change them and resume again

#### Scenario: A procedure restarted to take an edit
- **WHEN** the engine applies an edit by restarting the procedure the program stopped in
- **THEN** the IDE says which procedure was restarted from its first statement
