## ADDED Requirements

### Requirement: Installing the automation add-in SHALL NOT start automation
The host SHALL listen for automation only in a launch that opts in, through the `--automation` option or the setting that
starts automation with HexIDE, which is off by default and read only at startup. Installing, updating or loading the
`hexide.automation` add-in SHALL NOT start it, and no add-in SHALL be able to start it through the host API.

#### Scenario: The add-in is installed and the IDE starts normally
- **WHEN** HexIDE starts without `--automation`, with the setting off
- **THEN** no pipe is created and the status bar shows no automation indicator

#### Scenario: A launch opts in
- **WHEN** HexIDE starts with `--automation` and the add-in installed
- **THEN** the host listens and the status bar shows that it does

#### Scenario: Opting in without the add-in
- **WHEN** HexIDE starts with `--automation` and the add-in isn't installed
- **THEN** a bridge's call is answered with an error saying the automation add-in isn't installed, and the log and status
  bar say the same

### Requirement: The host SHALL own the automation pipe and SHALL claim its name exclusively
The host SHALL create the pipe itself, as a named pipe on Windows or a Unix domain socket in a per-user directory created
with mode 0700, current-user-only and as the first instance of its name. It SHALL open no network port, SHALL hand
connected streams only to the granted add-in, and SHALL refuse a connection from its own process.

#### Scenario: Another HexIDE already serves the session
- **WHEN** an opted-in launch finds the session's pipe name already held
- **THEN** automation doesn't start, and the log and status bar say another process already serves that session

#### Scenario: Another user's process
- **WHEN** a process running as another user tries to open the pipe
- **THEN** the operating system refuses it

#### Scenario: An add-in opens the pipe from inside the IDE
- **WHEN** code running in the IDE's own process connects to the automation pipe
- **THEN** the host closes the connection without handing it to the add-in

### Requirement: The bridge SHALL refuse a pipe owned by another user
`HexIDE --mcp-bridge` SHALL open the pipe current-user-only, SHALL refuse a server owned by another account, and SHALL
report that refusal, including a connect refused by file permissions, as a refusal and not as an IDE that isn't running.

#### Scenario: A squatter holds the session's name
- **WHEN** a process running as another account created the pipe name first
- **THEN** a call through the bridge returns an error saying the session's pipe belongs to another user account

### Requirement: The host SHALL grant the automation context only to the first-party automation add-in
The host SHALL hand the automation context only to an add-in signed with the first-party key whose id is
`hexide.automation`, or to Debug's composed copy, and only in a launch that opted in. Every other caller SHALL be refused,
and the refusal logged with the caller's id.

#### Scenario: A third-party add-in asks for the automation context
- **WHEN** an add-in signed by another publisher asks for the automation context
- **THEN** it is refused, and the log names the add-in

#### Scenario: A developer-unsigned build of the add-in
- **WHEN** an unsigned package with the id `hexide.automation` loads in developer mode and asks for the context
- **THEN** it is refused

#### Scenario: A first-party add-in with another id
- **WHEN** a first-party package whose id isn't `hexide.automation` asks for the context
- **THEN** it is refused

### Requirement: The add-in SHALL refuse to load into another IDE version
The add-in SHALL name the exact IDE version it was built for, and the host SHALL refuse to load it into any other version,
with a message naming both versions and saying to install the matching add-in.

#### Scenario: An add-in from the previous release
- **WHEN** the add-in built for an earlier IDE version is installed in a newer IDE
- **THEN** it doesn't load, and the add-ins list names both versions

### Requirement: The IDE SHALL show a running automation server and SHALL let the user stop it
While the host listens, the status bar SHALL show that it does, and how many calls it has served. A Stop command in the core
IDE SHALL close the host's listener and every stream it handed over, and revoke the grant, whatever the add-in does. A
stopped server SHALL stay stopped until the next launch that opts in.

#### Scenario: The user stops automation
- **WHEN** the user chooses Stop on the automation indicator
- **THEN** the pipe closes, a bridge's next call reports that HexIDE isn't running, and the indicator goes

### Requirement: The bridge SHALL report an undeliverable call as a tool error
The bridge SHALL answer the client's `initialize` itself, and SHALL answer a call it can't deliver with a tool error that
names the session, never the pipe, and says why: no IDE answered within the wait, or the IDE closed the connection during
the call. It SHALL NOT end the client's connection for either.

#### Scenario: No IDE running
- **WHEN** a client calls a tool and no IDE answers on the session's pipe within the wait
- **THEN** the call returns an error naming the session and saying HexIDE isn't running, and the client stays connected

#### Scenario: The IDE exits during a call
- **WHEN** the IDE's process ends while a call is in progress
- **THEN** that call returns an error saying the IDE closed the connection during the call

### Requirement: The bridge SHALL announce a changed tool list after it reconnects
Each time the bridge connects to an IDE, it SHALL replay the client's `initialize` to that IDE, then SHALL send the client
`notifications/tools/list_changed`, so tools that appeared or changed in a rebuild are listed again without reconnecting the
client.

#### Scenario: The IDE is rebuilt with a new tool
- **WHEN** the IDE restarts with a tool it didn't have, while a client stays connected to the bridge
- **THEN** the client is told the tool list changed, and the new tool is listed

### Requirement: The host SHALL answer the bridge's health check
`HexIDE --mcp-bridge --health` SHALL exit 0 and print the IDE's process id, its session, and whether the add-in is serving,
when the session's IDE answers, and SHALL exit 1 saying nothing answered otherwise. The host SHALL answer this itself, so a
launcher can wait for the IDE it started.

#### Scenario: Waiting for a launched IDE
- **WHEN** a script starts HexIDE with `--automation` and polls the bridge's health
- **THEN** it exits 0 with the started IDE's process id once the host listens
