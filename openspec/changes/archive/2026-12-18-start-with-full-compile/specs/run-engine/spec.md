## ADDED Requirements

### Requirement: Start With Full Compile SHALL ask the engine to compile everything first
Start With Full Compile (Ctrl+F5) SHALL ask the run engine to compile all of the project's code before any of it runs,
in a request that names no language (#7311). An engine that compiles SHALL fail the start when code anywhere in the
project doesn't compile. An engine with no separate compile step SHALL start the program as F5 would. Anything between
the runner and a registered engine SHALL pass the request on.

#### Scenario: A registered engine hears the request
- **WHEN** Start With Full Compile starts a project that a registered engine runs
- **THEN** that engine is asked to compile everything first, and isn't asked to build as F5 does

#### Scenario: An engine with no separate compile step
- **WHEN** Start With Full Compile starts a project whose engine doesn't take the request
- **THEN** the program starts as it would at F5

#### Scenario: Other starts
- **WHEN** F5, F8, Run To Cursor or Restart starts a project
- **THEN** the engine is asked to build as F5 does
