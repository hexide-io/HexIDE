## RENAMED Requirements

- FROM: `### Requirement: A program Shell started SHALL have its windows readable, and no other process`
- TO: `### Requirement: A program Shell or a make and start started SHALL have its windows readable, and no other process`

## MODIFIED Requirements

### Requirement: A Make from the menu SHALL say what it made, or why it made nothing
When `invoke_menu_item` starts a Make, from File > Make, an entry of Make With, or a toolchain's make and start, its
reply SHALL wait for Make to end and SHALL name the toolchain by the caption of the entry invoked, the program it wrote
and the project packaged beside it where the toolchain packages one, with their sizes and whether the program wrote over
a file. Otherwise it SHALL give why nothing was written, naming the toolchain by the same caption, and whether a message
box saying so is open. A Make waiting at a save dialog nothing answered SHALL be reported as that. A make and start that
started its program SHALL also give that program's process ID.

#### Scenario: A Make with its answer armed
- **WHEN** `answer_next_file_dialog` arms a program's path and `invoke_menu_item` runs File/Make
- **THEN** the note names the toolchain, that path and its size, and the project written beside it

#### Scenario: No standalone runner
- **WHEN** a Debug build with no published runner runs File/Make
- **THEN** the note says no program was made, names the folder the runner was looked for in, and says a box is open

#### Scenario: The project type builds a library or component
- **WHEN** `invoke_menu_item` runs File/Make for a project whose maker reports that its type builds no program
- **THEN** the note says the project builds a library or component and says a box is open before any output picker

#### Scenario: A Make With entry
- **WHEN** `invoke_menu_item` runs a Make With entry for VB6's compiler, and the build writes the program
- **THEN** the note says it made the program with that entry's caption, and names the program and its size, not a bare
  "Invoked"

#### Scenario: A make and start
- **WHEN** `invoke_menu_item` runs a toolchain's make and start and the program starts
- **THEN** the note names the program it made and gives the process ID of the program started

### Requirement: A program Shell or a make and start started SHALL have its windows readable, and no other process
`get_process_windows` SHALL describe the top-level windows of a process a VB6 program run in the IDE started with
`Shell`, of a program a toolchain's make and start started, and of the processes either one started, giving each one's
state, visibility, bounds and whether it has the foreground. It SHALL refuse any other process, a reused process ID
included, SHALL say why a reply has no window, and SHALL send nothing to any window.

#### Scenario: A program started minimized
- **WHEN** a program runs `pid = Shell("notepad.exe", 6)` and the caller passes that `pid`
- **THEN** Notepad's window is reported as Minimized and visible, with the window style Shell was given

#### Scenario: Another process
- **WHEN** the caller passes the ID of a process neither `Shell` nor a make and start started
- **THEN** the call is refused, naming the processes they did start

#### Scenario: A launcher that hands off
- **WHEN** the process `Shell` started has started the program and exited
- **THEN** the program's windows are read through it, and a reply with no window says whether the process exited, has
  no window yet, or its ID now names another process

#### Scenario: A program a make and start started
- **WHEN** a toolchain's make and start has started its program and the caller passes the process ID its reply gave
- **THEN** that program's windows are reported as a `Shell` program's are
