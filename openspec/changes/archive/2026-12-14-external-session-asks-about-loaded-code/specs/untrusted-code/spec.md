## MODIFIED Requirements

### Requirement: Every route that runs the code SHALL ask
The question SHALL be asked by every route that runs a project's code: F5, F8, Run To Cursor, Start With Full Compile,
Restart, an add-in's launch and Run with VB6. Starting an external debug session SHALL ask too, because a launch file
names the program it starts, and that program usually runs the loaded project's code. Its question SHALL cover the
launch file when it is itself marked as downloaded, and every loaded project's code that came from outside this
computer and hasn't been allowed, each file once, in one question.

#### Scenario: Run with VB6
- **WHEN** Run with VB6 is chosen for a project with a downloaded module
- **THEN** HexIDE asks before VB6 makes or runs it

#### Scenario: A downloaded launch file
- **WHEN** an external debug session is started from a launch file marked as downloaded
- **THEN** HexIDE asks before the session starts

#### Scenario: A downloaded project started through a local launch file
- **WHEN** an external session starts from a launch file nothing marks, while a loaded project has a downloaded module
- **THEN** HexIDE asks, naming that module, before the session starts
