## MODIFIED Requirements

### Requirement: A project no engine runs SHALL be run another way
An add-in's debug launch SHALL run a project through the External Debug Session, and SHALL NOT reach a run engine (#3186).
A toolchain's make and start SHALL start the program its build wrote, and SHALL NOT reach a run engine.
The run and debug tools SHALL say when no run engine runs the startup project, and SHALL name what can run it
(`hexide-mcp-server`, #3514).

#### Scenario: An add-in's launch
- **WHEN** a project's add-in offers a debug launch and the user starts it
- **THEN** it runs through the External Debug Session, and the run engine isn't asked

#### Scenario: A toolchain's make and start
- **WHEN** the user starts a project with a toolchain's "Make and start with" entry
- **THEN** the toolchain makes the program and HexIDE starts what it wrote, and the run engine isn't asked
