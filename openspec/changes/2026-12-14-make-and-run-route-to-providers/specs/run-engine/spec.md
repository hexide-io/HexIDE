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

## ADDED Requirements

### Requirement: F5 SHALL start the program the developer set for a library project
A project that makes no program (`IProjectMaker.RefusedProgramType`) MAY have a start program. When one is set, F5 SHALL
give it to the target it routes to: a run engine in its `RunRequest`, an add-in's debug launch with the configuration it
creates, and a toolchain's make and start in place of the library it made. A target that can't use one SHALL say so and
SHALL start nothing. The status bar SHALL name the program F5 started.

#### Scenario: A start program is set
- **GIVEN** an ActiveX DLL project whose start program the developer set in HexIDE
- **WHEN** the developer presses F5
- **THEN** the target F5 routes to is given that program, its arguments and its working directory
- **AND** the status bar names the program once it has started

#### Scenario: The target can't use one
- **WHEN** F5 routes to a target that can't start a library in another program
- **THEN** nothing starts, and the developer is told why

#### Scenario: None is set
- **WHEN** a library project has no start program, and its file names none
- **THEN** F5 does what it does without this requirement

### Requirement: A start program SHALL be kept in the user's profile
HexIDE SHALL keep a start program's full path, arguments and working directory in the user's profile, by the project's
path. It SHALL NOT write them to the project's files or its sidecar.

#### Scenario: The project is copied to somebody else
- **GIVEN** a project whose start program is set in one developer's profile
- **WHEN** another developer opens a copy of the project
- **THEN** no start program is set, because the project's files hold none of it

### Requirement: HexIDE SHALL ask before it starts a program that a project file names
A project file can name a start program, as a `.vbp` does with `DebugStartupOption=2` and `DebugStartupComponent=`. Unless the
developer has set one in HexIDE, HexIDE SHALL ask before it first starts that one. The question SHALL be a security prompt,
which no tool may answer, and SHALL show the full path on a line of its own, made safe to show as `untrusted-code` requires
of a name. A value that isn't a full path SHALL NOT be offered.

#### Scenario: A project names a program
- **GIVEN** a `.vbp` with `DebugStartupOption=2` and `DebugStartupComponent=C:\Tools\host.exe`, no start program set in
  HexIDE, and no answer about that one
- **WHEN** the developer presses F5
- **THEN** HexIDE asks whether to start `C:\Tools\host.exe`, and nothing starts while the question is open

#### Scenario: The project's code is from outside this computer
- **WHEN** the project also holds downloaded code that nobody has allowed
- **THEN** that is asked about first, as `untrusted-code` requires, and a No there asks nothing more

#### Scenario: Automation starts the project
- **WHEN** `run_project` starts a project whose file names a program nobody has answered for
- **THEN** the reply says that a security prompt is open and that the answer is the person's, and nothing has started

### Requirement: A start program on another computer SHALL be judged before it is touched
A path that a project file names as its start program SHALL be judged as a member's path is, before anything asks whether
the file exists, so that naming one can't make HexIDE contact another computer.

#### Scenario: The program is on another computer
- **WHEN** the file names `\\server\share\host.exe`
- **THEN** nothing contacts that computer before the developer has answered

### Requirement: An answer about a file's start program SHALL hold for that program alone
A Yes SHALL be kept in the user's profile, for the project's path and that program's. A No SHALL start nothing, and SHALL be
kept for the session. When the file comes to name a program that hasn't been answered for, HexIDE SHALL ask about that
one. A start program the developer set in HexIDE SHALL be used in place of the file's, without a question.

#### Scenario: Yes
- **WHEN** the developer answers Yes
- **THEN** that program starts, and the next F5 starts it without asking

#### Scenario: No
- **WHEN** the developer answers No
- **THEN** nothing starts, and F5 doesn't ask about that program again in this session

#### Scenario: The file is changed to name another program
- **GIVEN** the developer has said Yes to the program a project file names
- **WHEN** the file comes to name another, and the developer presses F5
- **THEN** HexIDE asks about the new one, and doesn't start it on the earlier Yes

#### Scenario: The developer has set one in HexIDE
- **WHEN** the developer has set a start program in HexIDE, and the file names another
- **THEN** F5 starts the developer's, and asks nothing about the file's

### Requirement: HexIDE SHALL start nothing from a project file's other start options
A project file can also name a component to start, or a browser with a URL. HexIDE SHALL start neither of them.

#### Scenario: The file names a URL
- **WHEN** a `.vbp` holds `DebugStartupOption=3` and a URL
- **THEN** F5 opens no browser
