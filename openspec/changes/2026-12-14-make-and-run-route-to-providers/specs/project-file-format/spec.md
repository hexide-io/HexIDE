## RENAMED Requirements

- FROM: `### Requirement: Make and Run with VB6 SHALL ask before using a program folder on another computer`
- TO: `### Requirement: A toolchain's make, and its make and start, SHALL ask before using a program folder on another computer`
- FROM: `### Requirement: Run with VB6 SHALL start only a program its build has just written`
- TO: `### Requirement: A toolchain's make and start SHALL start only a program its build has just written`

## MODIFIED Requirements

### Requirement: A toolchain's make, and its make and start, SHALL ask before using a program folder on another computer
A project's `Path32` names the folder its program is made in, relative or absolute, as VB6 allows (#5622). Where that
folder, or a link on the way to it, leads outside this computer's own drives and the share the project was opened from,
a toolchain that makes the program there, from File > Make, Make With or Make Project Group, SHALL ask before anything
touches it, and its make and start SHALL ask before making the program there and starting it from there (#5930). The
question SHALL name the toolchain by its provider's caption. A No SHALL make, start and touch nothing there. A Yes
SHALL be kept in the user's profile for that project file, folder, use and toolchain, never in the sidecar or the
project file, which a download can carry, so a Yes for one toolchain SHALL NOT cover another writing to the same folder.
A Yes to make and start covers Make; a Yes to Make SHALL NOT cover make and start, since whoever controls the folder can
replace the program after it is made. Judging the folder SHALL ask that computer nothing. Options SHALL list each kept
Yes, one for each project, folder and toolchain, and the developer SHALL be able to forget it there, after which Make and
make and start there ask again (#6486).

#### Scenario: A downloaded project whose Path32 is a share
- **WHEN** a project's `Path32` is `\\host\share\bin` and the user makes it with VB6's compiler
- **THEN** it asks first, naming the folder and the toolchain, and a No makes nothing and asks nothing of that folder

#### Scenario: Run after a Make there was agreed
- **WHEN** Make there with VB6's compiler was agreed, and its make and start is chosen
- **THEN** it asks whether to make and start the program there, and a No builds and starts nothing

#### Scenario: A kept Yes
- **WHEN** the developer said Yes for this project, folder and toolchain, in this session or an earlier one
- **THEN** the same use with the same toolchain asks nothing, and a consent file shipped beside the project changes
  nothing

#### Scenario: Another toolchain, the same folder
- **WHEN** the developer said Yes to making with one toolchain in a share, and then makes with another toolchain there
- **THEN** it asks again, naming the second toolchain

#### Scenario: A local folder, or the project's own share
- **WHEN** `Path32` names a folder on this computer, relative or absolute, or the project was opened from a share and `Path32` stays on it
- **THEN** Make and make and start ask nothing new

#### Scenario: A kept Yes forgotten in Options
- **WHEN** the developer forgets a project's program folder in Tools > Options > Outside project folders and chooses OK
- **THEN** the next Make and the next make and start there, with that toolchain, ask again, in the same session, and
  other folders' answers stay kept
- **AND** listing or forgetting it asks that folder's computer nothing

### Requirement: A toolchain's make and start SHALL start only a program its build has just written
A toolchain's make and start SHALL start a program only if a build that succeeded changed it: at the path the build
watched, readable, and either new or with different bytes from just before the build started (#6666). Otherwise it
SHALL say so and start nothing. A write time SHALL play no part, and equal bytes, or earlier bytes that couldn't be
read, SHALL be refused. It SHALL ask the maker whether the type makes a program and refuse types that make none before
choosing a path (#6654).

#### Scenario: A program planted beside an ActiveX DLL project
- **WHEN** an ActiveX DLL project `Q.vbp` arrives with a `Q.exe` beside it, dated after any build could run, and VB6's
  compiler's make and start is chosen
- **THEN** it says the project makes no program to run, points to Make With, and builds and starts nothing
- **AND** that holds whatever the file is: VB6 names the DLL's program `Q.dll` (oracle PR #6650)

#### Scenario: A build that leaves the program as it was
- **WHEN** a Standard EXE's build reports success but leaves the file at the program's path with the bytes it had before
- **THEN** make and start says it couldn't confirm the build wrote the program, starts nothing, and records nothing as
  its last build

#### Scenario: Running again after a rebuild
- **WHEN** VB6's compiler's make and start builds a project whose program it built before, and the build writes it again
- **THEN** it starts the new program, since a rebuild of the same source gives different bytes, natively and as p-code (oracle PR #6692)
