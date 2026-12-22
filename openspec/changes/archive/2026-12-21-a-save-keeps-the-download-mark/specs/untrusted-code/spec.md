## RENAMED Requirements

- FROM: `### Requirement: An answer SHALL hold for the session and no longer`
- TO: `### Requirement: An answer SHALL hold for the session`

## MODIFIED Requirements

### Requirement: An answer SHALL hold for the session
A Yes SHALL let those files run for the rest of the session without asking again, in any project that includes them. A
No SHALL start nothing, claim nothing and leave no idle Run To Cursor armed, and the next start SHALL ask again. A
start while the question is up SHALL NOT ask a second time. Beyond the marks a Yes removes, nothing SHALL be remembered
past the session.

#### Scenario: No
- **WHEN** the developer answers No
- **THEN** nothing runs, and the next start asks again

#### Scenario: A file marked after a Yes
- **WHEN** a downloaded module is added to a project the developer has already allowed to run
- **THEN** the next start asks about that module alone

### Requirement: A file's mark SHALL be read when HexIDE reads the file
HexIDE SHALL read a file's mark when it reads the file, on open, reload and Add File, and again before a run. A mark
seen once SHALL stand for the session. Until the file's code is allowed to run, a save of it, to the same file or to
another, SHALL write the mark HexIDE saw onto the new file before the new file replaces anything, so the new file is
never unmarked.

#### Scenario: Saved before running
- **WHEN** a downloaded module is edited and saved, and F5 then starts its project in the same session
- **THEN** HexIDE asks about the module

#### Scenario: Saved, then run in a later session
- **WHEN** a downloaded module is edited and saved, and its project is opened in a later session and started
- **THEN** HexIDE asks about the module, whose saved file carries the mark it came with

#### Scenario: Saved to another folder
- **WHEN** a project with a downloaded module is saved to another folder
- **THEN** that module's new file carries the mark, and its other files carry none

## ADDED Requirements

### Requirement: A Yes to running code SHALL remove the marks it named
A Yes to running the code SHALL remove the mark from each file the question listed as downloaded, where HexIDE read
that mark itself and the file still holds the bytes HexIDE last read or wrote, and the question SHALL say so whenever a
mark will be removed. A mark that can't be removed SHALL be asked about again in the next session.

#### Scenario: Yes
- **WHEN** the developer answers Yes to running a project whose `Module1.bas` is marked as downloaded
- **THEN** the question said a Yes removes the mark, `Module1.bas` no longer carries it, and a later session doesn't ask

#### Scenario: Changed on disk
- **WHEN** a downloaded module's file is changed by another program after HexIDE read it, and the developer answers Yes
- **THEN** the question says nothing of removing a mark, and the file keeps it

### Requirement: Nothing else SHALL remove a mark
A No, a Yes to a language server, a run with `HexIDE.Standalone --allow-downloaded`, and a save SHALL each leave a
file's mark. A Yes SHALL leave an Office document's mark, which is Office's own macro gate, and the mark on a debug
launch file, whose bytes HexIDE doesn't hold.

#### Scenario: A language server allowed
- **WHEN** the developer allows a language server to read a downloaded project
- **THEN** its files keep their marks

#### Scenario: The standalone runner
- **WHEN** `HexIDE.Standalone --headless --allow-downloaded` runs a project with a downloaded module
- **THEN** the module keeps its mark

### Requirement: A mark that can't be kept SHALL refuse the save
When a save can't write a file's mark onto the new file, HexIDE SHALL leave the file as it was and the edit unsaved,
and SHALL say why, suggesting Save As elsewhere. Where the volume can't hold a mark at all, the save SHALL go ahead
without one, and HexIDE SHALL log it: on Windows the error is ERROR_INVALID_NAME, which FAT32 and exFAT give, or
ERROR_NOT_SUPPORTED, and on macOS ENOTSUP.

#### Scenario: Refused
- **WHEN** a downloaded module is saved and its mark can't be written for any other reason
- **THEN** its file is unchanged, the module stays unsaved, and HexIDE says why

#### Scenario: A FAT32 drive
- **WHEN** a downloaded module is saved to a FAT32 or exFAT drive on Windows
- **THEN** it is saved without a mark, which that drive can't hold, and the log says so
