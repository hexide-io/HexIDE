## ADDED Requirements

### Requirement: File > Make SHALL make with the project's toolchain, and Make With SHALL offer every toolchain for it
File > Make SHALL make the focused project with the toolchain kept for it, or with none kept, with the first toolchain
offered for its project type. File > Make With SHALL list every toolchain offered for the project, each captioned from
its provider's own pack, and choosing one SHALL make the project with it once. Where those toolchains build at
different bitnesses, Make With SHALL show each one's bitness.

#### Scenario: Making with another toolchain once
- **GIVEN** a project offered two toolchains, with none kept for it
- **WHEN** the user chooses the second under File > Make With
- **THEN** the project is made with the second toolchain
- **AND** the next File > Make uses the first

#### Scenario: Two bitnesses
- **WHEN** a project is offered a toolchain that builds 32-bit programs and one that builds 64-bit programs
- **THEN** Make With shows each entry's bitness

### Requirement: A project's toolchain for Make SHALL be the user's choice, and SHALL NOT switch on its own
File > Make With SHALL hold a group, File > Make Uses, that lists the same toolchains with the one File > Make uses
checked, and choosing one there SHALL keep it for the project. It SHALL be kept for that user, in the user's profile by
the project file's path, never in the project file or its sidecar, which a download can carry (#5922). Where the kept
toolchain isn't available, File > Make SHALL refuse, name it and why, and point to Make With, never making with another.

#### Scenario: Keeping a choice
- **WHEN** the user chooses the second toolchain under File > Make Uses
- **THEN** File > Make makes with it from then on, for that project and user, across restarts
- **AND** the project file and its sidecar are unchanged

#### Scenario: The kept toolchain isn't installed here
- **WHEN** a project's kept toolchain isn't installed on this machine, and the user chooses File > Make
- **THEN** Make refuses, names the toolchain and says it isn't installed, points to Make With, and makes nothing

### Requirement: The IDE's own Make and Run items SHALL name no language, toolchain or provider
The IDE's own text on the File and Run menus SHALL name no language, toolchain or provider. A toolchain's name SHALL
reach a menu only as a caption from its provider's pack. Neither menu SHALL have an item for one toolchain outside
Make With, Start Once With and F5 Runs. With nothing offered for a project, File > Make, Make With and F5 SHALL be
unavailable (#5649).

#### Scenario: No provider is installed
- **WHEN** a VB6 project is open and no add-in offers a toolchain or a run for it
- **THEN** File > Make, Make With and F5 are unavailable, and no menu item names VB6

#### Scenario: The Basic provider is installed
- **WHEN** a VB6 project is open with the Basic provider installed and VB6's compiler present
- **THEN** File > Make With lists the provider's two toolchains by its own captions, and neither the File menu nor the
  Run menu has an item that names VB6 outside Make With, Start Once With and F5 Runs
