## RENAMED Requirements

- FROM: `### Requirement: Run with VB6 SHALL remember its last built executable`
- TO: `### Requirement: A toolchain's make and start SHALL remember its last built executable`

## MODIFIED Requirements

### Requirement: A toolchain's make and start SHALL remember its last built executable
A toolchain's make and start SHALL keep its successful output's filename and SHA-256 in the user's profile by the
project file's full path and the toolchain, never in the sidecar, which a download can carry (#5922). The record SHALL
survive reopening. Make and start SHALL ask once before replacing existing output unless both match, with No the
default; No SHALL build and run nothing. A toolchain's Make SHALL always ask before replacement and SHALL NOT record
this state (#4504).

#### Scenario: Running again after reopening
- **WHEN** a project is reopened and VB6's compiler's make and start finds its last output with the recorded filename
  and hash
- **THEN** it builds and runs without a replacement question

#### Scenario: Another build replaces the executable
- **WHEN** make and start finds different bytes in the output file and the user answers No
- **THEN** it asks once and leaves the executable untouched without building or starting it

#### Scenario: A project that arrives with a sidecar naming its program
- **WHEN** a project's sidecar holds a `lastRunExe` matching the program beside it, and no toolchain's make and start
  has made it for this user
- **THEN** make and start asks before replacing it, and No builds and starts nothing

#### Scenario: A build that leaves the program as it was
- **WHEN** make and start's build reports success but leaves the program's bytes as they were, so it starts nothing
  (#6666)
- **THEN** nothing is recorded, and the next make and start asks again before replacing that file
