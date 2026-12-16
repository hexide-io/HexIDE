## ADDED Requirements

### Requirement: A granted owner SHALL be able to offer a toolchain for the project types it registers
An add-in SHALL be able to register a toolchain, on its own and not only as part of a project type's maker, for the
project types it builds. The registration SHALL be refused unless the add-in's grant lists each of those types in
`BuildsProjectTypes`, deny by default, and a grant SHALL list only types its own owner registers. HexIDE's own make SHALL
be the Basic provider's first toolchain, through the same registration.

#### Scenario: A toolchain for a type its owner doesn't register
- **WHEN** an add-in registers a toolchain for a project type another owner registered
- **THEN** the registration is refused, and the type's Make With lists nothing from that add-in

#### Scenario: The Basic provider's toolchains
- **WHEN** the Basic provider is installed on a machine with VB6's compiler
- **THEN** it offers HexIDE's runner, first, and VB6's compiler for VB6 projects, each captioned from its own pack

### Requirement: A toolchain SHALL describe itself in terms the IDE words
A toolchain SHALL give an id; a caption key from its provider's own pack, under a key its grant names; its availability
as installed, not installed or not supported on this platform, never as free text; the bitness of what it builds;
whether building runs the project's code (`untrusted-code`); and whether it can start what it made. Its build SHALL
return structured diagnostics, each with a document, range, severity and message, and the files it wrote.

#### Scenario: A compiler's diagnostics
- **WHEN** VB6's compiler reports an error in a module while making
- **THEN** the toolchain returns it as a diagnostic with that module, its range, its severity and its message, and the
  IDE parses no compiler text

#### Scenario: VB6's compiler describes itself
- **WHEN** the IDE asks the Basic provider's VB6 toolchain what it is
- **THEN** it reports building 32-bit programs, building that runs the project's code, and that it can start what it made

### Requirement: A toolchain SHALL run from its provider's install, and SHALL name a packaged project from its type
Where a toolchain is installed SHALL come from the machine, never from a project, and a step it declares SHALL run from
its provider's own install, never from whatever is first on `PATH` (#6448). A make that packages the project beside the
program SHALL name the project file from the owning type's declared file names, not from a name the IDE holds.

#### Scenario: A project naming a compiler
- **WHEN** a project's file names a folder holding a compiler
- **THEN** the toolchain runs the compiler the machine has installed, and never the one the project names

#### Scenario: HexIDE's own make packages a project
- **WHEN** HexIDE's runner makes a project whose type declares its project file's name
- **THEN** the packaged project file takes that declared name
