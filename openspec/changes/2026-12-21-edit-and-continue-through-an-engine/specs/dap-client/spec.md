## ADDED Requirements

### Requirement: A launch SHALL say whether its adapter applies saved edits
A launch SHALL say that its adapter applies saved edits when the program resumes only through
`appliesSavedEditsOnResume`, which SHALL default to false. While such a session is stopped, an edit SHALL land without
the reset prompt, and no resume SHALL be sent while an edit made since the stop is unsaved. A session whose launch
doesn't say so SHALL keep the reset prompt (#7478, #7502).

#### Scenario: An adapter that applies saved edits
- **GIVEN** a session whose launch sets `appliesSavedEditsOnResume`, stopped at a breakpoint
- **WHEN** the developer edits a module and steps
- **THEN** no reset prompt asks, and the step is sent only once the edit is saved

#### Scenario: The adapter refuses the edit
- **WHEN** the adapter answers that step with an error
- **THEN** the program stays stopped, the adapter's message is shown, and the reset prompt asks

#### Scenario: A launch that says nothing
- **GIVEN** a session whose launch doesn't set `appliesSavedEditsOnResume`
- **WHEN** the developer types in a module while it is stopped
- **THEN** the reset prompt asks, as it does for the interpreter
