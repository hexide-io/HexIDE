## MODIFIED Requirements

### Requirement: Every route that runs the code SHALL ask
The question SHALL be asked by every route that runs a project's code: F5, F8, Run To Cursor, Start With Full Compile,
Restart, an add-in's launch, and a toolchain's make and start. A toolchain's Make SHALL ask too where the toolchain
declares that building runs the project's code. The Basic provider SHALL declare that VB6's compiler does, until a VB6
measurement shows whether making runs a project's UserControl code. Starting an external debug session SHALL ask too,
because a launch file names the program it starts, and that program usually runs the loaded project's code. Its
question SHALL cover the launch file when it is itself marked as downloaded, and every loaded project's code that came
from outside this computer and hasn't been allowed, each file once, in one question.

#### Scenario: Run with VB6
- **WHEN** VB6's compiler's make and start is chosen for a project with a downloaded module
- **THEN** HexIDE asks before VB6 makes or runs it

#### Scenario: A Make whose build runs the code
- **WHEN** a project with a downloaded module is made with VB6's compiler, from File > Make or Make With
- **THEN** HexIDE asks before VB6 makes it, and a No makes nothing

#### Scenario: A Make whose build runs no code
- **WHEN** a project with a downloaded module is made with a toolchain that declares its build runs none of the
  project's code
- **THEN** HexIDE makes it without asking this question

#### Scenario: A downloaded launch file
- **WHEN** an external debug session is started from a launch file marked as downloaded
- **THEN** HexIDE asks before the session starts

#### Scenario: A downloaded project started through a local launch file
- **WHEN** an external session starts from a launch file nothing marks, while a loaded project has a downloaded module
- **THEN** HexIDE asks, naming that module, before the session starts
