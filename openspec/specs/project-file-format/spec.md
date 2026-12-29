# Project file format

## Purpose
How the IDE reaches what a project's files say: reading and rendering them, what a project's type offers, the read-only
text in a document, what the code window asks about a module's text, and the form designer's control classes. Each is
reached through one interface, bound once where the IDE is composed. These interfaces are among the seams by which the
interpreter and the run-time forms engine can move out to an optional provider (#3411), and they let another
implementation stand behind any of them. Which parts move is decided on #3411, not here. An add-in's own project type is
specified in `contributed-projects`, and what the code window does with read-only text in `code-editor`.

The #2756 shared-file save questions are measured in [the shared-file oracle](../../../docs/vb6-fidelity-oracle/a-file-shared-by-two-projects-of-a-group.md)
and [the multiple-copy save oracle](../../../docs/vb6-fidelity-oracle/a-module-shared-by-two-projects-in-a-group.md).

## Requirements

### Requirement: Shared member saves SHALL preserve each project's copy
Loaded forms and modules naming the same normalized host path SHALL retain separate project copies. A save batch
containing several copies SHALL write only its one modified copy, write none if unchanged, and require a choice when
several are modified. The choice SHALL label each copy with its file and project. Cancel SHALL leave that shared file
untouched while the rest of the save continues (#2756, round 1).

#### Scenario: One edited copy in a group save
- **WHEN** only one of the selected copies has changes
- **THEN** its content alone is written
- **AND** the IDE asks whether to update the other projects' copies from the saved file
- **AND** No leaves their text and their own baselines unchanged

#### Scenario: Both copies are edited
- **WHEN** a group save selects two modified copies of one file
- **THEN** the IDE warns and shows a save list with project-qualified names
- **AND** selecting both warns again without writing that file
- **AND** choosing one writes only that copy, followed by the update question

### Requirement: Shared copy overwrites and updates SHALL guard against lost edits
HexIDE deliberately exceeds VB6's protection: it SHALL require consent before overwriting disk content changed since
that copy was loaded or saved, and before an update discards another copy's unsaved changes. Each copy SHALL retain its
own disk and render baselines after No to an update. A project close or reload SHALL be cancelled if a selected shared copy
remains unsaved after saving (#2756).

#### Scenario: A stale copy or unsaved update target
- **WHEN** a shared copy's disk baseline differs from the file before a save
- **THEN** No to the overwrite guard preserves the file and the unsaved copy
- **WHEN** Yes to the update question would replace another project's unsaved changes
- **THEN** a separate confirmation names that project before its model and open views are reloaded

#### Scenario: Two spellings of one file
- **WHEN** two projects name a shared file with different capitals, in its own name or a folder's, and the disk has one file for both names, as a Mac's usually does
- **THEN** a save of either asks about the other's copy as for one name (#9110)
- **AND** where the disk has a file for each name, they stay two files

#### Scenario: A selected shared copy remains unsaved during closing
- **WHEN** the developer declines a shared overwrite, cancels the copy choice, or keeps another selected copy's edits
- **THEN** other selected files can finish saving, but the project close or reload is cancelled
- **AND** the group keeps its name, project order and startup project, with unsaved copies still loaded

### Requirement: Closing SHALL ask about everything that is unsaved
Exit, Remove Project, and a command that closes the open projects for another SHALL ask about each form, module, project file and carried file with something
unsaved, save what's chosen, and look again before anything closes. Whatever is unsaved by then SHALL be asked about, unless it's something that wasn't chosen and
is as it was. A save can take as long as a language server takes to start again, and it can leave something unsaved.

#### Scenario: Something is typed while the files are saved
- **WHEN** a module is typed into after its question was answered and before its project has closed
- **THEN** the IDE asks about that module, and closes nothing before that is answered

#### Scenario: A form gets a new file on the way out
- **WHEN** a form that loaded with errors is saved under a new name as the project closes
- **THEN** the IDE asks about the project file, which has to name the new file

#### Scenario: Something wasn't to be saved
- **WHEN** the developer clears a file's box in the question and saves the rest
- **THEN** that file isn't asked about again unless it's typed into
- **AND** a project file is asked about again if one of its forms or modules got a new file in that save, which no project would name otherwise
- **AND** a file that was saved and hasn't changed since isn't asked about again

#### Scenario: A save fails
- **WHEN** a file can't be written as the projects close
- **THEN** nothing closes, and the question doesn't come again by itself

### Requirement: Unattended shared saves SHALL refuse when consent is needed
An unattended save SHALL refuse before writing a shared file that needs a question, with an English reason for its
program caller (#2756).

#### Scenario: A shared copy saved without a person
- **WHEN** an unattended save would require a copy choice, overwrite confirmation or update question
- **THEN** no question is shown and no shared file is written
- **AND** the caller receives a refusal naming the reason

### Requirement: Shared members SHALL use one open code window
When another loaded copy of the same file has a code window open, opening a copy SHALL show the localized
VB6 already-open warning with OK, activate the existing window and open no second code window, whether or
not the existing copy is modified. This SHALL apply to modules, classes and form code after UserControl
routing, without changing designer opening (#2756, round 2).

#### Scenario: Another project's code window is already open
- **WHEN** the developer opens a second project's copy of a shared member
- **THEN** the warning appears and the first copy's code window becomes active
- **AND** the requested copy has no new code window

### Requirement: Person-driven shared code closes SHALL offer to save
A person-driven close of a dirty shared code window SHALL ask whether to save, naming the member and its
project, with Yes and No. Yes SHALL save that member interactively through the ordinary save pipeline,
including the shared update question. No SHALL leave the file unchanged. The window SHALL close either
way; retained unsaved text SHALL remain in the project session. IDE-driven closes, including Close All,
unload and reload replacement, SHALL bypass this window question and retain their existing unsaved-changes
flow. Clean shared code windows SHALL retain their existing close without a question (#2756).

#### Scenario: Saving on a person-driven close
- **WHEN** a dirty shared code window is closed through the tab's close command or `close_document_tab`
- **AND** the developer answers Yes
- **THEN** that member is saved and the shared update question follows
- **AND** the code window closes

#### Scenario: Keeping edits in a closed window
- **WHEN** the developer answers No to the shared window's save question
- **THEN** the window closes without writing the file
- **AND** another project's copy can open without the already-open warning

### Requirement: Save pickers SHALL ask explicitly before replacement
The IDE SHALL ask its own localized Yes/No replacement question, with No the default, after a form, module, project,
group or interpreter Make picker selects an existing file. It SHALL disable the platform overwrite prompt and apply
the same rule to scripted answers, first Save and Save As onto the current file. The separate Make archive question
SHALL remain unchanged (#4505).

#### Scenario: Confirming a picked file
- **WHEN** a picker returns an existing file
- **THEN** the IDE asks “{0} already exists. Do you want to replace it?”, naming the file

#### Scenario: Declining an existing destination
- **WHEN** the developer answers No to the replacement question
- **THEN** the same picker reopens with the chosen name and folder retained
- **AND** cancelling it leaves destinations and model paths unchanged

#### Scenario: Ordinary Save
- **WHEN** an item already has a file and Save does not open a picker
- **THEN** the IDE does not ask this replacement question

### Requirement: Companion writes SHALL respect replacement consent
A render with companion content SHALL replace an existing designer file's companion after the designer's one
confirmation. An orphan companion SHALL be confirmed only when companion content will be written, and otherwise
preserved. A render without companion content SHALL delete a previously cited companion only beside the item's own
current file. Orphan protection deliberately exceeds VB6's behavior (#4505; oracle PR #4501).

#### Scenario: An orphan companion
- **WHEN** a designer's selected destination does not exist but its companion does
- **THEN** the IDE asks about the companion only if the render will write companion content
- **AND** a render without companion content leaves that companion untouched, including on a later ordinary Save

#### Scenario: Replacing a designer and its companion
- **WHEN** the developer agrees to replace an existing designer file at a different destination
- **THEN** its companion is replaced without another question if the render has companion content
- **AND** a render without companion content leaves that destination's companion untouched
- **AND** later saves do not claim ownership of an unwritten companion

### Requirement: Project outside-change checks SHALL apply only at the current project path
The IDE SHALL check a project destination for outside changes only when its path is the project's current file.
A picked destination SHALL be written after replacement consent whether the project is locally edited or clean,
including when the developer picked its current file (#4505).

#### Scenario: Save Project As to a different existing file
- **WHEN** the developer agrees to replace a different project destination
- **THEN** the project is written there without outside-change conflict handling
- **AND** an ordinary Save at the project's own current file still checks for outside changes

#### Scenario: Confirming the current project file in Save As
- **WHEN** the developer picks the current project file and agrees to replace it
- **THEN** Save As writes it without a second outside-change question

### Requirement: A project file that holds no project SHALL NOT be opened
HexIDE SHALL refuse a project file in which no line can be read as one of a project's, such as an empty one, and one that holds a mark
git leaves of an unfinished merge (`<<<<<<<`, `|||||||` or `>>>>>>>`), and SHALL say which it is (#8508). It SHALL leave the file
as it is. Opened, the first would show as an empty project and the second as a mixture of both sides, and the next save would hide
the damage. VB6 refuses the first too. At each mark it asks whether to go on, drops the line under the mark, and its next save writes
one side without the marks (measured, SP6).

A line that can't be read in a file that holds a project SHALL be named as the project opens, and SHALL be kept by a save. A line
without a key in a section at the end SHALL be one of them, since VB6 opens no file with such a line. Zero bytes and Ctrl+Z after the
last line hold nothing, so a save SHALL leave them out. Such a line SHALL NOT stop anything: not a run without a window, and not a
save from the project file's own tab. An unknown `Type=` SHALL be named the same way, and the project opens as a Standard EXE.

#### Scenario: An empty project file
- **WHEN** the developer opens a `.vbp` of 0 bytes
- **THEN** a message says that it's empty or damaged, no project opens, and the file isn't changed

#### Scenario: An unfinished merge
- **WHEN** the developer opens a `.vbp` in which git has marked two versions of a line
- **THEN** a message gives the line of the first mark and says what to do, and no project opens

#### Scenario: A line that can't be read
- **GIVEN** a `.vbp` with a line `Hello` in it that is otherwise whole
- **WHEN** the developer opens it, changes its title in the project file's own tab, and saves
- **THEN** the message names the line, the save goes through, and `Hello` is still in the file

#### Scenario: Zero bytes at the end
- **GIVEN** a `.vbp` that ends in zero bytes, as a power cut can leave it, and that VB6 refuses as corrupt
- **WHEN** the developer opens it, changes its title, and saves
- **THEN** the project opens, a message names the zero bytes, and the saved file ends where its last line does

#### Scenario: One project of a group
- **WHEN** a group is opened that lists such a project
- **THEN** the group's other projects open, and a save of the group goes on naming the one that didn't

#### Scenario: A reload
- **GIVEN** an open project whose file has become such a one
- **WHEN** a save finds the change and the developer chooses Reload
- **THEN** the message comes, and the open project stays open with its unsaved changes

#### Scenario: Unsaved work after a crash
- **GIVEN** a backup of a project whose file can no longer be opened
- **WHEN** the developer restores it
- **THEN** nothing is restored, and the backup stays on offer until the file has been mended

#### Scenario: A file without a Type line
- **WHEN** a `.vbp` without `Type=` is opened that is otherwise whole
- **THEN** it opens as a Standard EXE without a message, as in VB6

### Requirement: A project save SHALL NOT bring back a deleted member that the project file no longer names
A project save that leaves the project file as it is on disk SHALL NOT write a member with nothing unsaved whose file is gone and
which that file no longer names, as after a switch to a git branch that deleted it (#8586). It SHALL write one whose file is gone and
which the project file, as the save leaves it, still names: HexIDE may hold the last copy. A project file that can't be read counts as
naming it. A member with an unsaved edit SHALL be written.

#### Scenario: A branch without the module
- **GIVEN** an open project with nothing unsaved
- **WHEN** git switches to a branch that has neither `Module2.bas` nor its line in the `.vbp`, and the developer saves the project
- **THEN** no `Module2.bas` is written, and the `.vbp` stays as the branch has it

#### Scenario: Only the file was deleted
- **WHEN** `Module2.bas` is deleted, the `.vbp` still names it, and the developer saves the project
- **THEN** `Module2.bas` is written again

#### Scenario: Keep My Changes
- **GIVEN** a project with a change of its own, and a branch that has removed `Module2.bas` and its line
- **WHEN** a save asks about the `.vbp`, and the developer chooses Keep My Changes
- **THEN** the `.vbp` names `Module2.bas` again, and the file is written with it

### Requirement: File pickers SHALL use the owning type's file names and format's extensions
Save As SHALL offer the project's type's `FileNames`, matching its contributor and format when one contributor registers
several types. The first pattern SHALL supply the default extension and suggested name; a whole-name entry SHALL itself
be the suggested name. Form and module file names and Add File SHALL use the owning format's `FormExtension` and
`MemberExtension`. Picker labels and titles SHALL be localized (#4243).

#### Scenario: A type with its own extensions
- **GIVEN** a type naming `*.xproj` and `*.xgrp`, whose format names forms `xfrm` and class modules `xcls`
- **WHEN** the user chooses Save As or Add File for that project's members
- **THEN** the picker offers that type's names and format's extensions
- **AND** Add File offers the form extension followed by each module kind's extension

### Requirement: Add File SHALL classify a picked file using the owning format
Add File SHALL compare a picked file's extension without regard to case against the project's format's `FormExtension`
and each module kind's `MemberExtension`. A match SHALL join as that form or module kind. An unmatched or extensionless
file SHALL join as a related document (#4423).

#### Scenario: A format names class modules xcls
- **GIVEN** the focused project's format names forms `xfrm` and class modules `xcls`
- **WHEN** Add File picks `C.XCLS`
- **THEN** the file joins as a class module
- **AND** `notes.md` and `C.cls` would join as related documents

### Requirement: A group picker SHALL name the type that writes the group
A group SHALL offer the type that reads its existing path, or VB6's registered type. A new group SHALL use the first loaded
project's type with `GroupFileNames`, then VB6's registered type. With no group writer, saving the group SHALL show a
localized refusal before writing anything (#4243).

#### Scenario: A provider without group file names comes first
- **GIVEN** the first loaded project's type has no group file names and VB6's type is registered
- **WHEN** the user saves a new group
- **THEN** its picker offers the first loaded type with group file names, or VB6's names if none has them

### Requirement: A project's files SHALL be read and rendered only through the project file format
The IDE SHALL read a project's file, its group's file and its members, and SHALL render each of them, only through the
project file format (`IProjectFileFormat`), bound once where the IDE is composed (#3564). No other part of the IDE SHALL
name a built-in reader or writer.

#### Scenario: Opening a project
- **WHEN** the user opens a `.vbp`
- **THEN** the project, and every member its file names, is read through the format

#### Scenario: A member or companion is a device or pipe on Unix
- **GIVEN** Linux or macOS reports that a member or companion path leads to a non-regular file, following links
- **WHEN** the VB6 project loader reaches that file
- **THEN** it refuses the file before opening it (#5964)
- **AND** a refused member is reported by its project-file path and its item line is preserved
- **AND** a refused companion is treated as absent, allowing its designer file to load
- **AND** regular files and links to regular files still load, and Windows behavior is unchanged

### Requirement: A format SHALL only render, and the IDE SHALL write
A format SHALL render a file's text and companion and SHALL write nothing: the IDE SHALL do the writing itself, atomically,
with the companion before the text (#3564). A render SHALL change nothing, and the same model SHALL render the same text,
because a document counts as edited when a fresh render differs from the last.

#### Scenario: Saving a form
- **WHEN** the user saves a form
- **THEN** the format renders its text and companion, and the IDE writes the companion first and then the text, each
  atomically

#### Scenario: Checking whether a project is edited
- **WHEN** the IDE checks whether a document has unsaved changes, captures it for crash recovery, or hands a project's
  text to a language server
- **THEN** it renders through the same format, and nothing is written

### Requirement: The IDE SHALL ask a project's type what it offers
The IDE SHALL decide what it can do with a project from what the project's type offers (`ProjectOffers`), and SHALL NOT ask
which add-in opened it (#3598). The offers SHALL cover saving and moving the project's own file, rendering its forms,
making a program and running it, changing its members, and Project Properties, References and Components. A project the
IDE read itself SHALL offer all of them; an add-in's type SHALL offer what its writer carries (`contributed-projects`).

#### Scenario: A project whose type offers no run
- **WHEN** a project's type doesn't offer running it
- **THEN** F5 doesn't start it through the IDE's run engine, whoever opened the project

#### Scenario: A `.vbp`
- **WHEN** the IDE reads a `.vbp` itself
- **THEN** every offer is available

### Requirement: The code window SHALL read a document's read-only text through the format
The code window SHALL compose a form's or module's text as the format's prefix followed by its code, asking the format for
that prefix (#3731). It SHALL read the regions only the IDE may change through the region reader (`IReadOnlyRegionReader`),
as positions alone, with no knowledge of what their text says (#3624, #3668). What it does with those regions is specified
in `code-editor`.

#### Scenario: A form's code window
- **WHEN** a form's code window opens
- **THEN** its text is the format's prefix for that form followed by the form's code, and its read-only regions are the
  positions the reader gives

### Requirement: Writes to read-only text SHALL follow the format's rules and writer
The IDE SHALL decide writes into read-only regions through the format's rules (`IReadOnlyRegionRules`), and SHALL let the
format name its read-only text in refusals and save notes (#3680, #3716). Where the format decides nothing, the IDE SHALL
accept incoming text only when the regions keep their text and order (#3732). The IDE's own changes to that text, what a
save rewrites and the name line a rename writes, SHALL come from the region writer (`IReadOnlyRegionWriter`) (#3694).

#### Scenario: A save rewrites a member's attributes
- **WHEN** a save brings a member's attribute lines into step with its code
- **THEN** the region writer supplies the change, inside a region the reader marks for the same text, and Undo in the code
  window skips it

#### Scenario: A replacement keeps the header
- **WHEN** an add-in replaces a document's whole text, and the format's rules decide nothing
- **THEN** the IDE accepts it only if every read-only region keeps its text and order

### Requirement: The code window SHALL ask about a module's text without running it
The code window SHALL colour parentheses from the bracket reader (`IBracketReader`), which SHALL leave out any in a string
or a comment (#3572). The code window and the archive view SHALL grey the lines conditional compilation leaves out, as the
conditional-code reader (`IConditionalCodeReader`) gives them, and that reader SHALL NOT run or change the module (#3559).
A function call in an `#If` SHALL read as 0, and a block whose branch can't be decided SHALL NOT be greyed.
For a project contributed from an `.rdproj` path, the code window SHALL NOT use the reader to grey inactive lines in its
modules. The editor SHALL fade the ranges the project's language server reports as Hints tagged Unnecessary (#5813).
Before the server's first answer for a module, and when the server can't start, none of the module's lines SHALL be greyed.

#### Scenario: A parenthesis in a string
- **WHEN** a line holds `MsgBox "(" & Len(x)`
- **THEN** only the parentheses of `Len(x)` are coloured

#### Scenario: An `#If` that can't be decided
- **WHEN** an `#If` condition comes to Null
- **THEN** neither of its branches is greyed

#### Scenario: A module in a contributed `.rdproj`
- **WHEN** a module opens in a project contributed from an `.rdproj` path
- **THEN** its inactive branches are faded when the server reports them as Hints tagged Unnecessary
- **AND** the reader supplies no greying, including while the first server answer is pending
- **AND** no line is greyed when the server can't start

#### Scenario: A `.vbp` selects the RDCore target
- **WHEN** a module opens in a `.vbp` with `[HexIDE] Targets=RDCore`
- **THEN** the code window greys the inactive lines the reader gives it

### Requirement: The form designer SHALL reach a control class and its picture through the designer's interfaces
The form designer SHALL reach what it asks of a control class through `IDesignerComponentClass`, and SHALL NOT reach the
class that also runs the control (#3482). It SHALL ask for a control's picture through one call (`IDesignerPictures.Draw`)
and SHALL show the pixels that come back. A control that refuses to draw SHALL be shown with its message in its place
(#3505).

#### Scenario: A control that can't draw
- **WHEN** a control's class throws while drawing its picture
- **THEN** the designer shows the message where the control would be

### Requirement: The in-box controls SHALL come from the component registry
The toolbox, the Components dialog and `add_control` SHALL take the in-box control classes and libraries from the
component registry (`IComponentRegistry`) (#3601). A class an add-in registers SHALL join the toolbox after them, and
leave it when its registration is disposed.

#### Scenario: An add-in registers a control
- **WHEN** an add-in registers a control class
- **THEN** the toolbox lists it after the in-box controls, and it leaves the toolbox when the add-in's registration is
  disposed

### Requirement: Project member paths SHALL resolve from the project that names them
The VB6 loader and Standalone `--check` SHALL resolve member paths by their written shape and judge each resolvable path
through the reach gate before a lookup (#5896). Unresolvable drive paths SHALL be missing without a lookup; a different
mapped network drive SHALL be refused before its path components are read. `--check` SHALL report `[REFUSED]` and count
refused members separately from missing ones.

#### Scenario: A relative member
- **WHEN** a project names `Module=Util; src\Util.bas`
- **THEN** it resolves inside that project's `src` folder

#### Scenario: A local drive member on Windows
- **WHEN** a Windows project names `Module=Util; D:\Shared\Util.bas` on a local drive
- **THEN** it loads that file after the reach gate allows it

#### Scenario: A member relative to a drive root
- **WHEN** a project names `Module=Util; \Shared\Util.bas`
- **THEN** it resolves from the root of the project's folder, independent of the process's current drive

Root selection is reasoned behavior, not a measurement against `vb6.exe`.

#### Scenario: A drive path off Windows
- **WHEN** a non-Windows host reads `Module=Util; C:\Shared\Util.bas`
- **THEN** it reports the member missing, keeps the line and makes no member lookup
- **AND** a `C:` folder inside the project cannot supply that member

#### Scenario: A drive-relative member
- **WHEN** a project names `Module=Util; C:Util.bas`
- **THEN** it reports the member missing and keeps the line without consulting a drive's current folder

#### Scenario: A different mapped network drive
- **WHEN** a member names a drive other than the project's own and that drive is mapped to a network share
- **THEN** it is refused without asking about the member or its path components
- **AND** the drive-type query uses only the drive root
- **AND** members on the project's own mapped drive remain allowed

### Requirement: A loaded rooted member SHALL retain its written path while its file stays put
A form, module of any kind or explicit related document loaded from a rooted path SHALL retain that written path while its
effective save path still names the loaded file (#5896). A moved member SHALL use the relative-path writer. A Save As
to another root SHALL qualify a single-leading-separator path with the original root, for loaded and kept lines (#6005).
Two-leading-separator paths SHALL remain unchanged.

#### Scenario: Save As on the same drive
- **WHEN** a rooted member has not moved and its project is saved in another folder on the same drive
- **THEN** its path text is unchanged, including an explicit `RelatedDoc=` path

VB6's own same-drive save spelling is unmeasured; preserving the input avoids guessing it.

#### Scenario: A member moves
- **WHEN** the member's current path or a proposed save path names another file
- **THEN** its line names that new location relative to the saved project

#### Scenario: Save As crosses drives
- **WHEN** a project in `C:\P` is saved in `D:\P` with a loaded or kept `\Shared\Util.bas` path
- **THEN** it writes `C:\Shared\Util.bas`
- **AND** a kept `\\host\share\x.bas` path stays unchanged

#### Scenario: Save As between a share and a drive
- **WHEN** a project in `\\host\share\P` is saved in `D:\P` with a loaded or kept `\Shared\Util.bas` path
- **THEN** it writes `\\host\share\Shared\Util.bas`, which the next open refuses as a network path
- **AND** saved the other way, from `D:\P` to `\\host\share\P`, it writes `D:\Shared\Util.bas`

### Requirement: A project SHALL open only members it may reach
Loading a project SHALL judge each member path the project file names, a related document's included, before anything
touches it, and SHALL NOT open one that reaches another computer, or on Windows a device or a file stream (#5920,
#5959). The load SHALL say which members were not opened, and SHALL keep each one's line, as it keeps a missing member's.

#### Scenario: A project names a member on another computer
- **WHEN** a downloaded `.vbp` holds `Module=Remote; \\host\share\Remote.bas`
- **THEN** the project loads without it, nothing asks the file system about that path, and the load says it was not opened
- **AND** saving the project writes the line back unchanged

#### Scenario: A member in a file stream
- **WHEN** on Windows, a member path holds a `:` anywhere but a drive letter's, such as `Module=Hidden; Hidden.bas:secret`
- **THEN** it is not loaded, even where that stream exists

#### Scenario: A companion binary linked to another computer
- **WHEN** a form's `.frx`, a UserControl's `.ctx` or a property page's `.pgx` is a link that leads to another computer
  than the one the project was opened from
- **THEN** it is not read, when the project loads or when the IDE reloads, adds or compares the file (#5946)
- **AND** the load says so, and a form citing records in it can't be saved, as with any missing companion

#### Scenario: A device's name or a colon elsewhere than Windows
- **WHEN** on Linux or macOS, a member path names `aux.bas` or holds a `:`, as `Notes:1.bas` does
- **THEN** it loads as any other member does: those are ordinary names there, and refusing them protects nothing

#### Scenario: A project on a network share
- **WHEN** the project file itself was opened from a network share
- **THEN** its members and their companions on that same share load as before
- **AND** a member or companion there that is a link leading off that share is refused, as one on a local disk is
  (#5946)

#### Scenario: A link to a mapped network drive
- **WHEN** on Windows a member, its folder or its companion is a link that leads to a drive mapped to another computer,
  such as `Z:\x.bas` where Z: is mapped to `\\host\share` (#6001)
- **THEN** it is refused as a link to that computer is, and nothing on that drive is asked
- **AND** a project opened from a mapped network drive opens, and saves, its members on that drive, as one opened from a
  share does

#### Scenario: A network folder mounted on Linux or macOS
- **WHEN** on Linux or macOS, a member path, or a link on the way, leads into a network folder that is mounted or
  automounted there, such as `/net/host/s/Remote.bas`
- **THEN** it is judged local, since off Windows any path from `/` is, and asking about a path under an automount
  point contacts its host
- **AND** so this rule keeps members off other computers on Windows only, for now (#7190)

### Requirement: A project group SHALL open only projects it may reach
Opening a project group SHALL judge each project path the group file names before anything touches it, and SHALL NOT
open one that reaches another computer, or on Windows a device or a file stream (#5920, #5959). The person SHALL be told
which projects were not opened, and a `.vbg` SHALL keep each refused project's line, so that saving the group still names
it.

#### Scenario: A group names a project on another computer
- **WHEN** a downloaded `.vbg` holds `Project=\\host\share\Remote.vbp`
- **THEN** HexIDE opens the group's other projects, never touches that path, and says it was not opened
- **AND** saving the group writes the line back unchanged

#### Scenario: A group's project in a network folder mounted on Linux or macOS
- **WHEN** on Linux or macOS, a project path leads into a network folder that is mounted or automounted there
- **THEN** it is judged local, since off Windows any path from `/` is, and asking about a path under an automount
  point contacts its host
- **AND** so this rule keeps a group's projects off other computers on Windows only, for now (#7190)

#### Scenario: A refused startup project beside a loaded one
- **WHEN** a group's `StartupProject=` line was refused, and a loaded project is the startup project when the group is
  saved
- **THEN** the kept line is written as `Project=`, so the group has one startup line and reopening it still loads the
  startup project

#### Scenario: A group names a device, a stream or the device namespace
- **WHEN** a project path begins `\\?\` or `\\.\`, or on Windows names a device such as `NUL` or `COM1` in any component,
  or holds a `:` anywhere but a drive letter's
- **THEN** that project is refused in the same way

#### Scenario: A local path leads through a link to another computer
- **WHEN** a project path resolves through a link to another computer
- **THEN** it is refused, unless it is on the network share the group itself was opened from

#### Scenario: A path rooted anywhere but a drive
- **WHEN** a project path resolves to a root other than a drive's (`X:\`) on Windows, or a single `/` elsewhere, as
  `\??\UNC\host\share\x.vbp` does (#5932), or to a drive Windows reports as mapped to another computer (#6001)
- **THEN** it is refused before anything touches it, unless it is on the group's own share or network drive

#### Scenario: A group names a local project
- **WHEN** a `.vbg` names a project by a relative path or an absolute local one
- **THEN** it opens as before, and nothing is said

### Requirement: A save SHALL ask before it writes a member outside its project's folder
A save SHALL NOT write a member's file outside its project file's folder without the developer's consent, judged where each
path leads once its links are followed (#5920). It SHALL ask, naming the files. A Yes SHALL be kept in the user's profile,
never in the sidecar or the project file, which can come with a download. A No SHALL NOT be kept. Options SHALL list each
kept Yes, with the project or group file it was given for and the file it covers, and the developer SHALL be able to
forget it there, after which the next save of that file asks again (#5984).

#### Scenario: Every member is inside the folder
- **WHEN** a project whose members all lie in its folder is saved
- **THEN** nothing is asked

#### Scenario: An edited member outside the folder
- **WHEN** a project names `..\Common\Util.bas` and that member has been edited
- **THEN** the save asks, naming the file where it would land
- **AND** a Yes writes it, and no later save of that project file asks about that file again, in this session or the next

#### Scenario: A member reached through a link
- **WHEN** a member lies under a link inside the project's folder that leads outside it
- **THEN** it counts as outside, and the question names where the write would land

#### Scenario: A member that is itself a link
- **WHEN** a member's file, a form's companion, a project's own file or a carried file is a link to another file, and it's saved
- **THEN** the file it leads to is written, the one the question named where that is outside, and the link stays (#8756)
- **AND** a file that has neither a project's folder nor a group's to be judged against, as a lone project's own, is outside where its link leads out of its own folder
- **AND** where the link has come to lead elsewhere before the write, nothing is written to either, and the save asks about the new place
- **AND** a link that leads nowhere, or round in a circle, is replaced by a file of the member's own

#### Scenario: Two open files with one file behind them
- **WHEN** a member's file, a form's companion or a project's own file is a link, and the file it leads to is open too, in any loaded project, or is where another
  open file's link leads
- **THEN** its save replaces the link by a file of its own and doesn't write the one behind, so neither text replaces the other
- **AND** where that place is outside the project's folder, the save asks before it writes there, as for any member
- **AND** where the file behind is outside the project's folder, the save asks before what that file holds comes into the folder, and names that file. The answer holds for that
  link and that file in this session, isn't kept in the profile, and consent to write the file doesn't cover it. An automation caller is refused
- **AND** one link that several projects list is one file, and is written through

#### Scenario: A project opened from a share
- **WHEN** a project opened from a network share is saved, and its members lie in its folder there
- **THEN** nothing is asked

#### Scenario: A member outside the folder that hasn't changed
- **WHEN** the project is saved and a member outside its folder, with no consent kept, hasn't changed
- **THEN** it isn't asked about and isn't written

#### Scenario: The developer says No
- **WHEN** the developer declines
- **THEN** the file outside, and its folder, are left exactly as they were, and the rest of the project is saved
- **AND** the status bar names the members not saved, they stay unsaved, and the next save asks again
- **AND** a close or unload that the save was for is cancelled, so the edit isn't lost

#### Scenario: A sidecar shipped beside the project
- **WHEN** a user sidecar beside the project file claims consent, in any shape
- **THEN** the save still asks, and a Yes is written to the profile only

#### Scenario: An automation caller
- **WHEN** a save from automation would write a member outside its folder with no consent kept
- **THEN** it is refused before anything is written, naming the files, and nothing is asked or kept

#### Scenario: Paths HexIDE or the developer chose
- **WHEN** a path is picked in the save's own picker, or Make copies the sources into a folder of its own
- **THEN** nothing is asked
- **AND** a link at that name, or at its companion's, is replaced by a file. What it led to isn't written, and the pick is no consent for it (#8756)

#### Scenario: A carried file outside the folder
- **WHEN** a carried file the project names at `..\Common\Notes.txt` is edited in its own editor and saved
- **THEN** the save asks first, as for a member, and the answer is kept or not kept the same way (#6002)

#### Scenario: A carried file's editor with nothing to judge where it leads
- **WHEN** a carried file's editor was opened with no write gate, so nothing decides whether its file may be written there, and it is saved
- **THEN** nothing is written, the edit stays unsaved, and the developer is told why (#6015)

#### Scenario: A kept Yes forgotten in Options
- **WHEN** the developer forgets a kept Yes in Tools > Options > Outside project folders and chooses OK
- **THEN** the next save that would write that file asks again, in the same session, and the other files' answers stay kept
- **AND** choosing Cancel instead forgets nothing

### Requirement: A save SHALL NOT write a member outside this computer's own drives
A save SHALL NOT write a member's file, a form's companion, or a project's or group's own file outside this computer's own
drives, whatever consent says, as a load never reads one from there (#5998, #6024). That is another computer, other than the
share the project was opened from, or a device or namespace path. It SHALL NOT ask first, SHALL NOT read such a file to find
whether it changed outside HexIDE, and SHALL ask another computer nothing to judge where a path leads: asking contacts it
and offers the signed-in account's credentials.

#### Scenario: A link in the folder to another computer
- **WHEN** an edited member, its folder or a form's companion is a link to another computer, and the project wasn't opened from that computer's share
- **THEN** the member isn't written, and nothing is asked
- **AND** the status bar names it, it stays unsaved, and a close or unload that the save was for is cancelled

#### Scenario: A project's or group's own file that became a link to another computer
- **WHEN** a lone project's file, or a group's, became a link to another computer after it opened, and it wasn't opened from that computer's share
- **THEN** neither the save nor the project file tab reads or writes it, and nothing is asked
- **AND** the status bar names it, an edited project stays unsaved, and a group's projects are still saved (#6024)

#### Scenario: A Yes or kept consent for other files
- **WHEN** the same save asks about another file outside the folder and gets a Yes, or the profile holds consent for the file on the other computer
- **THEN** the member that leads to another computer is still not written

#### Scenario: A carried file that leads off this computer
- **WHEN** an edited carried file leads outside this computer's own drives
- **THEN** its editor writes nothing and asks nothing, and the status bar says why (#6002)

#### Scenario: An automation caller writing outside this computer's own drives
- **WHEN** a save from automation would write a member outside this computer's own drives
- **THEN** it is refused before anything is written, naming the files

### Requirement: A save SHALL ask before it writes a project file outside its group's folder
A save SHALL NOT write a project's own file outside the folder of the group file that lists it without the developer's
consent, judged as a member is against its project's folder (#5983). A Yes SHALL be kept in the user's profile for that
group file and project file. A project file that leads outside this computer's own drives SHALL NOT be written or read,
and nothing SHALL be asked, judged from where the project was opened.

#### Scenario: Every project is inside the group's folder
- **WHEN** a group whose projects all lie in its folder is saved
- **THEN** nothing is asked

#### Scenario: An edited project outside the group's folder
- **WHEN** `G.vbg` lists `..\Other\O.vbp`, that project has changed, and the group or the project alone is saved
- **THEN** the save asks, naming the file where it would land
- **AND** a Yes writes it, and no later save of that group file asks about that file again, in this session or the next

#### Scenario: The developer says No to a project file
- **WHEN** the developer declines
- **THEN** the project file is left exactly as it was, and the rest of the group is saved
- **AND** the status bar names it, it stays unsaved, and a close that the save was for is cancelled

#### Scenario: A project outside the group's folder that hasn't changed
- **WHEN** the group is saved and a project outside its folder, with no consent kept, hasn't changed
- **THEN** it isn't asked about and isn't written

#### Scenario: A group saved to a file picked in that save
- **WHEN** a group with no file yet is saved, and one of its projects lies outside the folder picked for it
- **THEN** that project is asked about: picking where the group goes grants nothing for its projects
- **AND** a project file picked in the same save isn't asked about

#### Scenario: The project file tab
- **WHEN** a project's file is edited in its own tab and saved, and the project lies outside its group's folder
- **THEN** the tab asks first by the same rule, and a No writes nothing

#### Scenario: A project file that leads off this computer
- **WHEN** an edited project's file became a link to another computer after its group opened
- **THEN** it isn't written or read, nothing is asked, kept consent changes nothing, and the status bar says why
- **AND** a project the developer opened from a network share is asked about as any project outside the group's folder

### Requirement: Make and Run with VB6 SHALL ask before using a program folder on another computer
A project's `Path32` names the folder its program is made in, relative or absolute, as VB6 allows (#5622). Where that
folder, or a link on the way to it, leads outside this computer's own drives and the share the project was opened from,
Make with VB6 and Make Project Group SHALL ask before anything touches it, and Run with VB6 SHALL ask before making the
program there and starting it from there (#5930). A No SHALL make, start and touch nothing there. A Yes SHALL be kept in
the user's profile for that project file, folder and use, never in the sidecar or the project file, which a download can
carry. A Yes to Run covers Make; a Yes to Make SHALL NOT cover Run, since whoever controls the folder can replace the
program after it is made. Judging the folder SHALL ask that computer nothing. The question SHALL show the project's name and
the folder with nothing hidden or reversed in them, the computer's name whole, and the end of a long folder (#7965). Options SHALL list each kept Yes, one for
each project and folder, and the developer SHALL be able to forget it there, after which Make and Run there ask again
(#6486).

#### Scenario: A downloaded project whose Path32 is a share
- **WHEN** a project's `Path32` is `\\host\share\bin` and Make with VB6 is chosen
- **THEN** it asks first, naming the folder, and a No makes nothing and asks nothing of that folder

#### Scenario: Run after a Make there was agreed
- **WHEN** Make there was agreed, and Run with VB6 is chosen
- **THEN** Run asks whether to make and start the program there, and a No builds and starts nothing

#### Scenario: A kept Yes
- **WHEN** the developer said Yes for this project and folder, in this session or an earlier one
- **THEN** the same use asks nothing, and a consent file shipped beside the project changes nothing

#### Scenario: A local folder, or the project's own share
- **WHEN** `Path32` names a folder on this computer, relative or absolute, or the project was opened from a share and `Path32` stays on it
- **THEN** Make and Run with VB6 don't ask this. One outside the project's folder gets the next requirement's question instead, and never both

#### Scenario: A kept Yes forgotten in Options
- **WHEN** the developer forgets a project's program folder in Tools > Options > Outside project folders and chooses OK
- **THEN** the next Make with VB6 and the next Run with VB6 there ask again, in the same session, and other folders' answers stay kept
- **AND** listing or forgetting it asks that folder's computer nothing

### Requirement: A make that shows no save dialog SHALL ask before it writes outside the project's folder
Make Project Group with its default options makes a program where the project file's `Path32` and `ExeName32` say, and shows no
save dialog. So does a toolchain that builds the project in place, such as VB6's, from File > Make, File > Make With,
Run > Start Once With, or F5 when it's set to make and start. Where the program, or a file made beside it, would land
outside the project's own folder and its open group's, with each link on the way followed, they SHALL ask before anything is
written, giving each program's full path. It SHALL be a security prompt with No the default. A Yes SHALL be kept in the user's
profile for that project file and the folder the program lands in, SHALL cover making and starting the program there, and SHALL
be listed in Options, where it can be forgotten. Each list in the question SHALL say how many it holds, and a question that would
also replace files SHALL ask about that too. Where the project's or the group's folder is a drive's root, or the user's
profile folder or one that holds it, only files directly in it SHALL count as inside. The paths SHALL scroll when they don't
fit, with the question and its buttons always in view. A program on another computer SHALL get the network question instead, and
never both.

#### Scenario: A program outside the project's folder
- **WHEN** Make Project Group is chosen with its default options, and a project's `Path32` names a folder on this computer outside the project's folder and the group's
- **THEN** it asks, giving the program's full path, and a No makes none of the group's programs

#### Scenario: Each way to build in place
- **WHEN** a project's `Path32` names a folder outside the project's folder, and it's built in place from File > Make, File > Make With, Run > Start Once With, or F5
- **THEN** each asks, giving the program's full path, before the toolchain is given the project
- **AND** a No builds nothing and starts nothing

#### Scenario: A program in the group's folder
- **WHEN** a project's `Path32` is `..\bin`, which is in the open group's folder
- **THEN** nothing is asked about where the program goes

#### Scenario: A project in the user's home folder
- **WHEN** a project's file is in the user's profile folder, and its program would land in a folder below that
- **THEN** it's asked about, and a program made beside the project file isn't

#### Scenario: A folder agreed to before
- **WHEN** the developer said Yes for this project and folder, in this session or an earlier one
- **THEN** making or starting the program there asks nothing about the folder
- **AND** a link on the way that now leads to another folder is asked about again

#### Scenario: The place changed after the question
- **WHEN** a folder became a link, or a file came or changed, between the question and the write
- **THEN** it's asked about again, or, once the build is about to start, nothing is written and a message says so

### Requirement: A build SHALL ask before it passes on compiler switches HexIDE doesn't know
A project file can give its compiler switches of its own, as VB6's `LinkSwitches` and `C2Switches` do, and a switch can name a file
for the build to write. A toolchain SHALL say which of them it can't vouch for, and before every build the IDE SHALL show those
lines as written, whole, in a security prompt with No the default, under how many switches they hold and the project's name,
quoted, on a line of its own. Only switches known to name no file SHALL pass without it, so
one nobody thought of asks. A Yes SHALL NOT be kept. Lines too long to show SHALL be refused, and never cut. The toolchain SHALL
read them again as the build starts, and SHALL build nothing if they aren't the ones agreed to, whoever called it.

#### Scenario: Known switches
- **WHEN** a VB6 project's only switches are `/LARGEADDRESSAWARE /SUBSYSTEM:CONSOLE`
- **THEN** it's built with no question about them

#### Scenario: Any other switch
- **WHEN** a VB6 project with any other switch is built from File > Make, File > Make With, Run > Start Once With, or F5
- **THEN** the question shows the line, and a No builds nothing, starts nothing and saves nothing

#### Scenario: The switches changed after the answer
- **WHEN** the project file's switches are changed between the answer and the build
- **THEN** nothing is built, and a message says so

### Requirement: A build SHALL NOT open files on another computer that nobody agreed to
VB6 opens what a project file names whether or not HexIDE did, and opening a file on another computer offers that computer the
person's sign-in (#7806). A toolchain that builds the project in place SHALL say which files its build would open on another
computer, following links and touching none of them, and SHALL give the project's code apart from the rest. While any of the code
is there, or is a device or a file stream, the build SHALL be refused before anything is asked, naming it. The rest SHALL be listed
in one security prompt with No the default, each by where it leads. It SHALL say that opening them offers that computer the person's
sign-in, and that whoever controls it decides what goes into the program, then and later. A Yes SHALL be kept in the profile for that project and each
file, and Options SHALL list it so it can be forgotten. A file on the share the project was opened from isn't on another computer.
The toolchain SHALL look again as the build starts, and SHALL build nothing if a file it finds wasn't agreed to, whoever called it.

A VB6 build opens every member, `Designer=`, `RelatedDoc=`, `ResFile32=`, the library on a `Reference=` or `Object=` line,
`CompatibleEXE32=` unless `CompatibleMode` is 0, and the binary files a form, control or designer cites
([VB6 SP6](../../../docs/vb6-fidelity-oracle/which-paths-in-a-project-vb6-opens.md)). A line HexIDE doesn't know SHALL count too when
its value names another computer.

#### Scenario: A resource file on a share
- **WHEN** a project whose `ResFile32=` names a share is made with VB6, started with it, or built by F5
- **THEN** one question gives the file's path, and a No builds nothing and contacts nobody
- **AND** after a Yes, the next build of that project doesn't ask about that file

#### Scenario: A module on another computer
- **WHEN** a project names a module there, which HexIDE didn't open when the project loaded
- **THEN** the build is refused, and the message names the module

#### Scenario: A line VB6 doesn't open
- **WHEN** only `HelpFile=`, `IconForm=` or a `Reference=` to another project names a share
- **THEN** the project is built with no question about it

#### Scenario: The files changed after the answer
- **WHEN** the project file names another such file, or a link leads somewhere else, by the time the build starts
- **THEN** nothing is built, and a message says so

### Requirement: A VB6 build SHALL stop when its project file can't be read for certain
HexIDE works out which program a VB6 build makes, and where, from the project file VB6 is given. Before any question about the build,
and again as the build starts, it SHALL read that file strictly, and SHALL build nothing, saying which line stopped it (#8426, #8458), when:

- a line has a line end in the middle of it, or a control character other than a tab, or a zero byte outside a value;
- a key or a section heading holds anything but printable ASCII, or a heading isn't one pair of brackets on a line of its own;
- `ExeName32` or `Path32` comes after a section heading, is there twice, or isn't written as VB6 writes it, the value in plain quotes.
  An `ExeName32` of ASCII letters, digits, `.`, `_` and `-` alone may have no quotes;
- `Path32` is a path that needs a current folder or drive.

As the build starts it SHALL also build nothing when the program those lines name isn't the one that was judged and asked about. A file
VB6 saved SHALL build, and so SHALL one with LF line ends, with no heading, or with values in the machine's own code page. Opening a
project stays as forgiving as it was.

#### Scenario: A line that isn't plain
- **WHEN** a VB6 project whose file has a second `ExeName32` line is made or started with VB6
- **THEN** nothing is built or started, and a message gives the line's number and what's wrong with it

#### Scenario: The file names another program by the time it's built
- **WHEN** `ExeName32` is changed in the file after the project was opened, and the project is made with VB6
- **THEN** nothing is built, and a message says so

#### Scenario: The line is mended while the project is open with unsaved work
- **WHEN** the line is taken out of the file outside HexIDE, and the project, still open with code unsaved, is made with VB6
- **THEN** nothing is built, and the message says the file changed since it was opened, and to save, open it again and build it again

#### Scenario: A file from a repository
- **WHEN** a VB6 project file has LF line ends and an accented `Title`
- **THEN** it builds as it did

### Requirement: Make Project Group SHALL ask before it replaces a file HexIDE didn't make there
With its default options, Make Project Group SHALL ask once, before its first build, about every program and archive it would
write over a file already there, giving each full path, in the same question as any program outside its project's folder. No
SHALL be the default, and SHALL make none of them. A file SHALL be replaced without asking only when it holds what the same
toolchain last wrote there for that project, by SHA-256, as recorded in the user's profile. The question SHALL be a security
prompt when any file it names is outside its project's folder. Make with VB6's own replace question SHALL give the full path of
such a file, and SHALL then be a security prompt too.

#### Scenario: Building a group twice
- **WHEN** a group is made, and made again with nothing else touching the programs
- **THEN** the second make replaces its own programs and archives without asking

#### Scenario: A file HexIDE didn't make
- **WHEN** a program's path already holds a file that HexIDE didn't make, or that changed since it did
- **THEN** the group's question names it, and a No leaves it as it was

### Requirement: Make with VB6 SHALL use the measured output name

The Basic provider SHALL use the file name set in `ExeName32` subject to its file-name guard. Without
`ExeName32` it SHALL use the project file's stem with `.dll` for an ActiveX DLL, `.ocx` for an ActiveX control,
and `.exe` for Standard and ActiveX EXEs (#6647, #6654).
[VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/where-make-puts-its-output.md)

#### Scenario: A library project has no explicit output name
- **WHEN** Make with VB6 builds a saved ActiveX DLL project named `Q.vbp` without `ExeName32`
- **THEN** it uses `Q.dll` as the output path in the project folder and asks before replacing an existing `Q.dll`

### Requirement: A file a project names SHALL NOT take a Windows device's name

HexIDE SHALL refuse to make a program whose file name is a Windows device's, whatever its extension, on every host: on
Windows 10 `NUL.exe` in any folder is the null device (#5629). A form or module MAY have such a name, as in VB6, and a file
HexIDE names after it SHALL start with an underscore.
[VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/where-make-puts-its-output.md)

#### Scenario: ExeName32 names a device
- **WHEN** a project with `ExeName32="NUL.exe"` is made with Make Project Group, Make with VB6 or Start with VB6
- **THEN** nothing is written, and the message names `ExeName32` and its value

#### Scenario: A module named CON
- **WHEN** Make packages a project whose module is named `CON`
- **THEN** the package holds it as `_CON.bas`, with `VB_Name` still `CON`, and its project file names `_CON.bas`

### Requirement: Run with VB6 SHALL start only a program its build has just written
Run with VB6 SHALL start a program only if a build that succeeded changed it: at the path the build watched, readable,
and either new or with different bytes from just before VB6 started (#6666). Otherwise it SHALL say so and start
nothing. A write time SHALL play no part, and equal bytes, or earlier bytes that couldn't be read, SHALL be refused.
Run with VB6 SHALL ask the maker whether the type makes a program and refuse types that make none before choosing a path (#6654).

#### Scenario: A program planted beside an ActiveX DLL project
- **WHEN** an ActiveX DLL project `Q.vbp` arrives with a `Q.exe` beside it, dated after any build could run, and Run with VB6 is chosen
- **THEN** it says the project makes no program to run, names the toolchain's Make command, and builds and starts nothing
- **AND** that holds whatever the file is: VB6 names the DLL's program `Q.dll` (oracle PR #6650)

#### Scenario: A build that leaves the program as it was
- **WHEN** a Standard EXE's build reports success but leaves the file at the program's path with the bytes it had before
- **THEN** Run with VB6 says it couldn't confirm the build wrote the program, starts nothing, and records nothing as its last build

#### Scenario: Running again after a rebuild
- **WHEN** Run with VB6 builds a project whose program it built before, and the build writes it again
- **THEN** it starts the new program, since a rebuild of the same source gives different bytes, natively and as p-code (oracle PR #6692)
