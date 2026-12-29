## MODIFIED Requirements

### Requirement: F5 SHALL run a project through a run engine
When F5 starts a project, the project runner SHALL claim the run and set the debugger up, and a run engine (`IRunEngine`)
SHALL build the program and run it (#3412). The engine SHALL say first whether it runs the project, and no start SHALL
reach it when it doesn't. It SHALL say why it refuses to start, if it does, before the run is claimed. The engine SHALL
start a run asynchronously from a run request, which SHALL carry the project, its start options, the user's regional
settings and the program to start when debugging a library (#6812), so that an engine running programs in another
process can be started without blocking the IDE. A failure to build SHALL come back as a failed start, and SHALL NOT be
thrown.

An engine that starts a program without some of its procedures, because they don't compile and it leaves each error to the
procedure's first call, SHALL be able to say which with the start: each one's name, its error's words, and the module and
line (#7297). The IDE SHALL show nothing for them, as VB6 shows nothing.

#### Scenario: A project with no startup object
- **WHEN** F5 starts a project the engine refuses, because it has no startup object
- **THEN** the refusal is shown, and no run is claimed and nothing is torn down

#### Scenario: A project no engine runs
- **WHEN** F5 starts a project the engine says it doesn't run
- **THEN** no start reaches the engine

#### Scenario: A start that fails after it took time
- **WHEN** an engine's start launches a process and the program then can't be built
- **THEN** whoever started the run is told so by the same start, and nothing reads as running

#### Scenario: A start that takes time
- **WHEN** an engine's start has to launch a process before the program runs
- **THEN** the IDE stays responsive while the start completes

### Requirement: A program's Shell launches SHALL be recorded in Core
The processes a program starts with `Shell` SHALL be recorded in Core (`ShellLaunches`), and `get_process_windows` SHALL
read only those (#3566). A program running in another process SHALL report each launch to the IDE, which SHALL record it
in Core as if the program ran in the IDE's own process.

#### Scenario: A process the program didn't start
- **WHEN** a process has the ID that a `Shell` call returned, but started after that launch
- **THEN** `get_process_windows` doesn't read it

#### Scenario: A launch from a runner
- **WHEN** a program running in a runner process starts another program with `Shell`
- **THEN** `get_process_windows` lists that program's windows

### Requirement: The user's regional settings SHALL be recorded in Core
The host SHALL record the user's regional settings in Core (`UserRegion`) as it starts, before it pins every thread's
culture to the invariant one. A running program SHALL format and read text from that record (#3567). A program running in
another process SHALL be given the IDE's record when its run starts, and SHALL format and read text from it.

#### Scenario: A program formats a date
- **WHEN** a running program formats a date with `Format$`
- **THEN** it uses the user's regional settings, as recorded at start, not the invariant culture the IDE's threads run in

#### Scenario: A program in a runner formats a date
- **WHEN** a program running in a runner process formats a date with `Format$`
- **THEN** it uses the regional settings the IDE recorded, not the runner's own threads' culture
