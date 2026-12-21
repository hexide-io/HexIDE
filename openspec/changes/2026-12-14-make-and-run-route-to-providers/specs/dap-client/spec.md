## MODIFIED Requirements

### Requirement: F5 Runs lists applicable choices
Run > F5 Runs SHALL list every contributed launch that runs the startup project, with the effective choice checked.
It SHALL list In the IDE only if the IDE's own run engine can start the project or In the IDE is the project's
stored choice. It SHALL also list, as "Make and start with" and the toolchain's caption, every toolchain offered for
the project that can start what it made (`main-menu-model`).

#### Scenario: The IDE's run engine cannot start an add-in project
- **GIVEN** the IDE's own run engine cannot start the startup project and an add-in offers a launch for it
- **WHEN** the user opens the Run menu
- **THEN** F5 Runs lists the launch and checks it if it is the effective choice
- **AND** In the IDE appears only for a stored In the IDE choice, which is shown checked

#### Scenario: A toolchain that can start what it made
- **GIVEN** a VB6 project, with the Basic provider installed and VB6's compiler present
- **WHEN** the user opens the Run menu
- **THEN** F5 Runs and Start Once With each list a "Make and start with" entry captioned by the provider, beside In
  the IDE and any launches

### Requirement: Stored F5 launch choice
The choice SHALL be remembered per project, for that user, in the user's profile by the project file's path, never in
the user sidecar, which a download can carry (#5922). A contributed launch SHALL be kept by the contributing add-in's
id and the launch's title, and a toolchain's make and start by its provider's id and the toolchain's id. A make and
start SHALL be F5's only when the user chose it. A chosen launch or toolchain that is gone or no longer runs the
project SHALL leave F5 to the interpreter, with a status message that says so, and SHALL stay chosen, shown under F5
Runs as not available so the user can set it back.

#### Scenario: The chosen launch is gone
- **WHEN** F5 is pressed for a project whose chosen launch is no longer contributed
- **THEN** the interpreter runs, a status message says why, and the choice stays

#### Scenario: F5 set to make and start
- **WHEN** the user chooses a toolchain's "Make and start with" entry under F5 Runs, and presses F5
- **THEN** F5 makes the program with that toolchain and starts it, for that project and user, across restarts
- **AND** the choice is written to neither the project file nor its sidecar

### Requirement: Scope of the F5 launch choice
Run > Start Once With SHALL run a contributed launch, or a toolchain's make and start, once without changing what F5
runs. Only F5 and Run > Start SHALL follow the choice: stepping in from idle, Run To Cursor, Restart and Start With
Full Compile SHALL stay the interpreter's.

#### Scenario: Starting once with a contributed launch
- **WHEN** the user selects a contributed launch under Run > Start Once With
- **THEN** Run > Start Once With runs that launch once without changing what F5 runs

#### Scenario: Making and starting once
- **WHEN** the user selects a toolchain's "Make and start with" entry under Run > Start Once With
- **THEN** the project is made with that toolchain and the program started, and F5 still runs what it ran before
