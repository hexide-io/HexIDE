# Run engine

## Purpose
How the IDE runs a project and debugs it without depending on the interpreter that runs it: F5 goes through a run engine,
the debugger's front end through a contract in Core, and the facts a run reports in Core's own types. These are among the
seams by which the interpreter and the run-time forms engine can move out to an optional provider (#3411), and they let
another engine stand behind F5. Which parts move is decided on #3411, not here. What the automation tools say when no
engine runs a project is specified in `hexide-mcp-server`, and the IDE's own prompts in `localization`.

## Requirements

### Requirement: The keyboard SHALL come back to the code after a run
When a run ends, however it ends, the keyboard SHALL go to the tab in front, with the caret where it was, as VB6's does
([measured](../../../docs/vb6-fidelity-oracle/the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#where-the-keyboard-is-after-a-run-ends-2026-12-24-8308-ide-sp6)).
The Immediate window or the Project Explorer SHALL keep it if one of them had it. The windows a run hides SHALL come back without it (#8308).

It SHALL be given back only when nothing in the IDE's window has it, and never in a way that brings the IDE to the front.
A message box or an error box SHALL give it back to the control that had it (#8255).
A break while a box is open over the IDE SHALL leave the keyboard with the box.

#### Scenario: An error, End, and the fix
- **GIVEN** a program started with F5 from a code window
- **WHEN** it stops with a run-time error and the developer chooses End
- **THEN** what they type next goes into that code window, where the caret was

#### Scenario: Staying paused
- **GIVEN** a paused program and an edit that brings up the reset prompt
- **WHEN** the developer chooses Cancel
- **THEN** the code window has the keyboard, with the caret where it was

#### Scenario: Something else has the keyboard
- **WHEN** a menu, a dialog or another control has taken the keyboard before it's given back
- **THEN** it keeps it

### Requirement: F5 SHALL run a project through a run engine
When F5 starts a project, the project runner SHALL claim the run and set the debugger up, and a run engine (`IRunEngine`)
SHALL build the program and run it (#3412). The engine SHALL say first whether it runs the project, and no start SHALL
reach it when it doesn't. It SHALL say why it refuses to start, if it does, before the run is claimed. A failure to build
SHALL come back as a failed start, and SHALL NOT be thrown.

An engine that starts a program without some of its procedures, because they don't compile and it leaves each error to the
procedure's first call, SHALL be able to say which with the start: each one's name, its error's words, and the module and
line (#7297). The IDE SHALL show nothing for them, as VB6 shows nothing.

#### Scenario: A project with no startup object
- **WHEN** F5 starts a project the engine refuses, because it has no startup object
- **THEN** the refusal is shown, and no run is claimed and nothing is torn down

#### Scenario: A project no engine runs
- **WHEN** F5 starts a project the engine says it doesn't run
- **THEN** no start reaches the engine

### Requirement: Only the run engine SHALL name the interpreter
The built-in engine SHALL run a project exactly when its type offers running it (`project-file-format`). Within the IDE's
product code, only the engine SHALL name the interpreter's `BasicInterpreter` and `VBProgram` (#3412).

#### Scenario: A project an add-in read
- **WHEN** the startup project's type offers no run
- **THEN** the built-in engine says it doesn't run it

### Requirement: A project no engine runs SHALL be run another way
An add-in's debug launch SHALL run a project through the External Debug Session, and SHALL NOT reach a run engine (#3186).
The run and debug tools SHALL say when no run engine runs the startup project, and SHALL name what can run it
(`hexide-mcp-server`, #3514).

#### Scenario: An add-in's launch
- **WHEN** a project's add-in offers a debug launch and the user starts it
- **THEN** it runs through the External Debug Session, and the run engine isn't asked

### Requirement: Closing the IDE SHALL end a hosted run before the save prompt
File → Exit and the main window's close box SHALL end a run the IDE hosts through the End command's
path before any save prompt. An external debug session SHALL stop once the close is confirmed or no
save prompt is needed. The hosted run's order and form events were measured on VB6 SP6 in
[#5665](https://github.com/hexide-io/HexIDE/issues/5665) and [oracle PR #6833](https://github.com/hexide-io/HexIDE/pull/6833).

#### Scenario: Close with a hosted VB6 program running
- **WHEN** the user closes the IDE while a hosted VB6 program is running
- **THEN** the program ends without `QueryUnload`, `Unload` or `Terminate` events
- **AND** a Cancel at the save prompt leaves the IDE open in design mode

#### Scenario: Close with an external debug session active
- **WHEN** the user cancels the save prompt on close
- **THEN** the IDE and the external debug session stay active

### Requirement: The debugger's front end SHALL use a contract in Core
The IDE's debug views and the automation debug tools SHALL drive a run through `IDebugController` in Core, which SHALL name
nothing of any one engine's (#3499). It SHALL model the Debug Adapter Protocol's concepts, without its wire format.
What the interpreter calls at each statement SHALL extend that contract in the interpreter's own assembly.

#### Scenario: A breakpoint from the code window
- **WHEN** the user sets a breakpoint and the program reaches it
- **THEN** the debug views hear of the stop through the contract in Core, with its reason and place

### Requirement: A run's error SHALL reach the IDE in Core's types
A running program's error SHALL reach the IDE as a failure in Core's own type (`RunFailure`), carrying the error's text and
the module and line it was raised at (`ErrorLocation`). The IDE SHALL word the error from it, and SHALL NOT read an
interpreter exception (#3498, #3670).

#### Scenario: A run-time error
- **WHEN** a program raises an error nothing handles
- **THEN** the IDE's error text and `get_last_runtime_error` give the module and line from the failure

### Requirement: A program's Shell launches SHALL be recorded in Core
The processes a program starts with `Shell` SHALL be recorded in Core (`ShellLaunches`), and `get_process_windows` SHALL
read only those (#3566).

#### Scenario: A process the program didn't start
- **WHEN** a process has the ID that a `Shell` call returned, but started after that launch
- **THEN** `get_process_windows` doesn't read it

### Requirement: The user's regional settings SHALL be recorded in Core
The host SHALL record the user's regional settings in Core (`UserRegion`) as it starts, before it pins every thread's
culture to the invariant one. A running program SHALL format and read text from that record (#3567).

#### Scenario: A program formats a date
- **WHEN** a running program formats a date with `Format$`
- **THEN** it uses the user's regional settings, as recorded at start, not the invariant culture the IDE's threads run in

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

### Requirement: A program's connections SHALL be its own and end with it
Only a running program's own call SHALL connect to another computer or look up a name (#6394). Loading a form, showing it in
the designer, and reading a control in the debugger SHALL do neither. No program SHALL be able to wait for others to connect
until that is decided. Every connection SHALL close as the run ends, however it ends, and none SHALL begin after that.

#### Scenario: The run ends
- **WHEN** a program with an open connection ends, by End, a stop, an error, its last form closing or the system shutting down
- **THEN** the other computer sees the connection close
- **AND** nothing that wasn't sent by then goes out

#### Scenario: Files are closed in the middle of a run
- **WHEN** a program closes all its files with `Close` or `Reset`
- **THEN** its connections stay open

#### Scenario: The run ends while a name is looked up
- **WHEN** a program ends before the system has answered
- **THEN** the run doesn't wait for the answer, and nothing connects when it comes

### Requirement: What a program doesn't fetch SHALL have a limit
HexIDE SHALL stop reading from a connection while 64 MB that arrived on it wait to be fetched, so that the other computer
has to wait. Nothing SHALL be lost by it, and reading SHALL go on once the program fetches some. Immediate SHALL say so once
for each connection.

#### Scenario: A program fetches nothing
- **WHEN** another computer sends more than 64 MB and the program fetches none of it
- **THEN** that computer can't send on, and everything sent arrives in order once the program fetches it

### Requirement: The environment SHALL be able to take connections away
With `HEXIDE_NO_CONNECTIONS` set to anything but `0` or nothing, no program that HexIDE or its runner starts SHALL get a
connection or look up a name. It SHALL see what a program sees on a computer without a network. Every test suite that can run a
program SHALL set it.

#### Scenario: A program connects
- **WHEN** the variable is `1` and a program connects to an address or a name
- **THEN** its connection fails with the error for a network that can't be reached, and the program goes on
