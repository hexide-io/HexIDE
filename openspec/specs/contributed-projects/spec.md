# contributed-projects Specification

## Purpose
Let an add-in contribute a kind of project file it reads, such as an RDCore `.rdproj`, which the IDE then opens as a
project of its own model: modules and their kinds, references and folders, with code editing. The project file stays
the add-in's program's to write, and its membership the program's to change.

## Requirements

### Requirement: The file name SHALL choose a project's format
The IDE SHALL choose a project format by the file name or extension, never by sniffing the content.
The chosen format SHALL check the content and refuse content it cannot read, giving its reason;
it SHALL NOT fall through to a different format based on those bytes.

#### Scenario: Content does not match the selected file's format
- **WHEN** the chosen format cannot read the file's content
- **THEN** opening is refused with that format's reason rather than trying another format

### Requirement: An add-in SHALL be able to contribute a project type
The host surface SHALL let an add-in register a project type: a title, the file names or `*.ext` patterns it reads, and
what reads a file of it. The names SHALL be copied at registration. A type SHALL NOT read a file HexIDE's own project
formats or another type already read. Open Project SHALL offer each type's names as contributed, a whole file name as
that name.

#### Scenario: A contributed type is offered
- **WHEN** an add-in contributes a type for `.rdproj`
- **THEN** Open Project offers files named `.rdproj`, and opening one asks the add-in to read it

#### Scenario: A type claims HexIDE's own files
- **WHEN** an add-in contributes a type for `*.vbp`
- **THEN** the registration is refused

### Requirement: Removing a contributed type calls off an open in progress
Disposing the registration, or a failed initialisation of its add-in, SHALL take
the type out and call off an open of it in progress; a project of it that is open stays open.

#### Scenario: A project type is taken out
- **WHEN** its registration is disposed of or its add-in fails initialisation
- **THEN** the type is taken out and an open of it in progress is called off
- **AND** a project of it that is open stays open

### Requirement: Command-line project paths SHALL wait for add-in discovery and consent
Startup SHALL wait for add-in discovery before choosing a reader. When no type claims
the path, startup SHALL wait for the first-load consent pass after the main window opens, then use the shared open
route again. A file still unclaimed SHALL receive the localized no-reader message naming the file, without showing
the New Project dialog.

#### Scenario: Consent supplies the reader
- **WHEN** a command-line project file is unclaimed before first-load consent
- **AND** allowing the add-in contributes a type for the file
- **THEN** the shared open route asks that type to read the file after consent completes

#### Scenario: No reader after consent
- **WHEN** no type claims the command-line file after the consent pass
- **THEN** a localized message names the file and the New Project dialog is not shown

### Requirement: Plain command-line file arguments are accepted as project paths
The command-line parser SHALL accept any plain, non-option argument naming an existing file as a project path,
relative to the invocation directory. Consumed option values and arguments beginning with `-` SHALL retain their
existing parsing behaviour.

#### Scenario: A command-line argument names an existing file
- **WHEN** a plain, non-option argument names an existing file
- **THEN** the command-line parser accepts it as a project path, relative to the invocation directory

### Requirement: Every project file SHALL be read through one path
Open Project, a command-line project path, the recent projects list and a project group SHALL read a project file the same way: by a contributed
type that reads it (including VB6's registered type), or the archive service for its reserved files.
Any other file SHALL be refused with a localized reason, never read as a `.vbp`.

#### Scenario: A group lists a contributed project
- **WHEN** a `.vbg` names an `.rdproj` an add-in reads
- **THEN** the add-in reads it, as Open Project would have

#### Scenario: The add-in is not loaded
- **WHEN** the recent list names an `.rdproj` and no loaded add-in reads it
- **THEN** it is refused with a reason, and nothing opens

### Requirement: An absent first-party reader SHALL be named
A refusal SHALL name the file. When a first-party reservation covers it and its reader is absent, it SHALL
name that reservation's title and say that reader is not loaded. VB6's member patterns SHALL be kept as data
beside its project reservation, using VB6's unambiguous source extensions: `.cls` SHALL NOT name VB6, since a
LaTeX class file uses it too (#279). Only first-party readers
SHALL be named; HexIDE SHALL NOT claim that an unknown file is opened by an add-in.

#### Scenario: VB6 is not registered
- **WHEN** a `.vbp`, `.vbg` or VB6 member file is opened with no VB6 type registered
- **THEN** the refusal names "Visual Basic 6.0" and says it is not loaded

#### Scenario: A .cls with VB6 not registered
- **WHEN** a `.cls` is opened with no VB6 type registered
- **THEN** the refusal does not name Visual Basic 6.0, and reads as for any other unread file

### Requirement: An unknown project file SHALL explain the available readers
For any other unread file, the refusal SHALL name the file and list every registered type's project and group patterns in registration order,
then the archive reservation's patterns while the archive service is present. A `*.ext` pattern SHALL display
as `.ext`, a plain file name as itself, joined with `, `. With no registered type and no archive service, the
refusal SHALL say that no project type is loaded.

#### Scenario: An unknown file with readers loaded
- **WHEN** `notes.txt` is opened with VB6's type and the archive service present
- **THEN** the refusal names `notes.txt` and lists `.vbp, .vbg, .twinproj`
- **AND** registering another type adds its patterns without changing a translation

#### Scenario: No reader is loaded
- **WHEN** an unknown file is opened with no registered type and no archive service
- **THEN** the refusal names the file and says no project type is loaded

### Requirement: A contributed project SHALL open as a project of the IDE's model
Opening a file of a contributed type SHALL ask its add-in to read it, only then, and SHALL load what it returns as a
project: its standard and class modules from their files, each named by its `Attribute VB_Name` where it is a VB6 file that
has one, and otherwise by its file; its other files as related documents; its references; and the folders it lists, which
the Project Explorer SHALL show even when they hold nothing. The project SHALL record the add-in's manifest id, and show
its title.

#### Scenario: An .rdproj opens
- **WHEN** the user opens an `.rdproj` an add-in reads
- **THEN** its modules, references and folders are in the Project Explorer, and its code opens in code windows

### Requirement: Contributed project membership handles duplicate files and names
A file listed twice SHALL be loaded once, and a member whose name another member has SHALL be left out and named.

#### Scenario: An add-in lists a file twice and repeats a member name
- **WHEN** a contributed type lists a file twice and a member whose name another member has
- **THEN** a file listed twice is loaded once, and a member whose name another member has is left out and named

### Requirement: A host document's code module opens as a class module
A host document's code module SHALL be loaded as a class module with its header kept, for reading and editing.

#### Scenario: A project lists a host document's code module
- **WHEN** an add-in lists a host document's code module
- **THEN** its code module is loaded as a class module with its header kept, for reading and editing

### Requirement: Failed contributed project reads report the add-in's message
A read that fails SHALL open nothing and say why, with the add-in's message.

#### Scenario: The add-in cannot read the project file
- **WHEN** a read fails
- **THEN** nothing opens, and the IDE says why, with the add-in's message

### Requirement: Contributed project members follow the project-file path rules
The add-in builds its members' paths from a project file that may have come with a download, so each SHALL be judged by
the rule a `.vbp`'s member lines follow (`project-file-format`) before anything touches it (#5959). A member that names
another computer, or on Windows a device or a file stream, SHALL be left out and named, and one on the share the project
file was opened from SHALL open. A form's companion that is a link leading to another computer SHALL be read as absent, and named.

#### Scenario: A member on another computer
- **WHEN** an add-in lists a member at `\\host\share\Remote.bas`, or on Windows one naming a device or a file stream
- **THEN** nothing touches it, and it is left out and named, as an unreadable member is

#### Scenario: A contributed project on a network share
- **WHEN** the project file itself was opened from a network share
- **THEN** its members on that same share open as before

#### Scenario: A form's companion linked to another computer
- **WHEN** the companion beside a form is a link that leads to another computer
- **THEN** it is not read, the load names it, and the form opens without it

#### Scenario: A member in a network folder mounted on Linux or macOS
- **WHEN** on Linux or macOS, an add-in lists a member that leads into a network folder mounted or automounted there
- **THEN** it is judged local, since off Windows any path from `/` is, and asking about a path under an automount
  point contacts its host
- **AND** so this rule keeps contributed members off other computers on Windows only, for now (#7190)

### Requirement: An add-in's project type SHALL be able to carry forms
A project type SHALL be able to list a member as a form and supply what reads one, from the file's text and companion. The
IDE SHALL read the file and its companion, and SHALL ask the type's reader for the form, at open, at a reload of a changed
file and when restoring crash-recovery data alike. A form SHALL be named by what the reader gives it.

#### Scenario: A provider's form opens
- **WHEN** a project type lists a form and supplies only a reader
- **THEN** the form is in the Project Explorer and opens in the designer, read-only

### Requirement: A form's window is found by its role
The IDE SHALL take the component whose class has the form role as the form's window, whatever that class is called.

#### Scenario: A window class with a name of its own
- **WHEN** an add-in's format reads a form whose window class calls itself `Sample.Window`
- **THEN** the form opens in the designer, as one of VB6's does

### Requirement: Form reads report omitted forms and problems
A form that a type with no reader lists, that its reader cannot read, or whose reader throws, SHALL be left out and
named, with what the reader said, and the project SHALL still open. A form read with problems SHALL join the project
and the problems SHALL be shown.

#### Scenario: A form cannot be read
- **WHEN** a type with no reader lists a form, its reader cannot read it, or its reader throws
- **THEN** the form is left out and named, with what the reader said, and the project still opens

#### Scenario: A form is read with problems
- **WHEN** a form is read with problems
- **THEN** the form joins the project and the problems are shown

### Requirement: UserControls and PropertyPages are read with their designer halves
A UserControl or a PropertyPage SHALL be listed and read the same way, and SHALL join the project as a module with its
designer half. UserControls SHALL be read before the other members, because a form can hold them.

#### Scenario: A project type lists a UserControl or PropertyPage
- **WHEN** a project type lists a UserControl or a PropertyPage
- **THEN** it joins the project as a module with its designer half

### Requirement: A supplied form format handles every render
A type MAY supply a format in place of a reader: a reader that also renders a form, a UserControl's or PropertyPage's file,
and the header over its code. Where it does, the IDE SHALL write the forms it read through that format, as it writes a
`.vbp`'s, and every render of one SHALL go through it: to save, to tell whether it was edited, to check that its file's code
page can hold it, to keep a copy for crash recovery and to refresh the header over its code.

#### Scenario: Saving through a supplied form format
- **WHEN** the user saves a form the IDE read through the supplied format
- **THEN** the render goes through that format

### Requirement: Files of an add-in's project are watched for changes made outside
While HexIDE reloads files changed outside it, it SHALL watch the files of every loaded project's members, whatever their
extension, with the companion a form's format names, and treat a change to either as it does a change to a `.frm`.

#### Scenario: Another program changes a form's companion
- **WHEN** another program writes the companion of an add-in's form that has no unsaved changes
- **THEN** the form is read again through its format, and the designer shows it

### Requirement: Form renders write the companion first and refuse invalid output
The IDE SHALL write the companion before the text. It SHALL refuse a render that doesn't end with the code it was
given, because the code window takes the header to be the render less the code, and a companion the format names
outside its file's folder, which it SHALL NOT read either. A companion SHALL go with one file: one that is the companion of
another form in the project already SHALL be neither read nor written, so that a form which needs it opens read-only.

#### Scenario: Saving a form a provider's format renders
- **WHEN** a project type supplies a format, and the user edits one of its forms and saves
- **THEN** the format renders the form, and the IDE writes its companion and then its text

#### Scenario: Two forms name one companion
- **WHEN** a project's forms are read, and the format names the same companion for two of them
- **THEN** the first is read with it and can be saved, and the second opens read-only

### Requirement: The design in front of a form's code is read-only to its last character
The code window SHALL show an add-in's form as its file has it, the design first and then the code. The design SHALL be read-only up to
the character in front of the code, also where the code begins within a line. Automation SHALL replace the code only when it sends the
document's own design in front of it, whatever line ends that has, and SHALL otherwise be refused. The design and the code SHALL each
keep their own line ends.

#### Scenario: The design doesn't end with a line break
- **WHEN** a form's design and its code meet within a line
- **THEN** nothing can be typed into the design, and text typed right behind it is code

#### Scenario: Automation sends another design, or the code alone
- **WHEN** automation writes a file whose design isn't the document's, or only code
- **THEN** nothing changes, and the reply says to send the whole file with only the code changed

### Requirement: Form format failures keep forms read-only or stop saves
A form that the format refuses as it reads it, or can't render once read, SHALL open read-only, with
the add-in's words where it gave any. A render that throws, or is refused, at a save SHALL end the save before anything is
written and say why.

#### Scenario: A render the IDE can't write
- **WHEN** at a save the format throws, or renders text that doesn't end with the form's code
- **THEN** nothing is written, and the user is told which form and which add-in, with what the add-in said

### Requirement: A form its format can't render counts as changed
While the add-in is loaded, a form that its format rendered once and can't render now SHALL count as having unsaved changes,
so that HexIDE marks it and asks before it closes. A form that is read-only because its format couldn't render it once it was
read, when it was opened or after another program changed it, SHALL NOT count as changed. HexIDE can't tell that a format left something
out, so a form with something to undo SHALL be asked about before another program's change is taken.

#### Scenario: The only change is one the format can't write
- **WHEN** the user draws a control that the form's format refuses to write, on a form with no other changes, and quits
- **THEN** HexIDE asks about the form before it closes

### Requirement: Unsaved form changes are resolved before an add-in is turned off
Before an add-in is turned off, or its consent withdrawn, while a form its format writes has unsaved changes, the IDE SHALL
ask, as closing a project does. Save SHALL write them while the add-in can still write them, Don't Save SHALL let them go,
and Cancel SHALL leave the add-in as it was, as SHALL a save that fails.

#### Scenario: The add-in is turned off with a form edited
- **WHEN** the user turns the add-in off, or withdraws its consent, while one of its forms has an unsaved edit
- **THEN** the IDE asks first: Save writes the form, Don't Save lets the edit go, and Cancel leaves the add-in on

### Requirement: Taking out a project type leaves its forms read-only
Once the type has been taken out, a reload SHALL ask nothing and SHALL leave the form as it is.
Once the type has been taken out, the IDE SHALL NOT read or render through it again, and each of its forms SHALL be
read-only. A form whose unsaved changes nobody was asked about SHALL keep the copy crash recovery last took of it,
and the user SHALL be told that what changed after that copy wasn't kept.

#### Scenario: The add-in goes with nobody asked
- **WHEN** the type is taken out while one of its forms has an unsaved edit that nobody was asked about
- **THEN** its format isn't asked again, the form is read-only, crash recovery keeps the copy it last took, and the user is
  told that later changes weren't kept

### Requirement: Reader-only forms cannot be rendered or saved
Where the type only reads, a form it read SHALL open read-only in the designer and the code window, and a save SHALL refuse
it, say that the add-in that read it can't write it back, and leave its file as it was. The IDE's own writers are for its
own files, so it SHALL NOT render such a form as a `.frm` for any purpose, and the form SHALL NOT count as edited.

#### Scenario: Saving a form an add-in read
- **WHEN** the user saves such a form
- **THEN** the save is refused, the user is told why, and its file is unchanged

Rendering it through VB6's writer would change the file silently, which `docs/serialization-outcomes.md` forbids.

### Requirement: A project type can supply VB6's form format
VB6's own format is a format like any other here, so a type MAY supply it, and what it writes then SHALL be byte for
byte what the same project writes when opened from its `.vbp`.

#### Scenario: VB6's own format through a project type
- **WHEN** a project type supplies VB6's own format and lists a `.vbp` project's members, and the user saves its forms,
  UserControls and PropertyPages, edited or not
- **THEN** each file and its companion are byte for byte what the project's `.vbp` route writes for the same edit

### Requirement: A first-party project type can name a built-in form format
A type MAY instead name a built-in form format through `FormFormat`; `"vb6"` selects HexIDE's VB6 reader,
writer and controls for forms, UserControls and PropertyPages. `Forms` and `FormFormat` together SHALL be refused at
registration. The id SHALL be resolved at each use, not at registration; an unknown id SHALL leave each listed form out
and name it with the explanation that no installed format reads that id. Only first-party registrations MAY supply ids.

#### Scenario: A type names VB6's form format
- **WHEN** a type names `"vb6"` and lists forms, UserControls and PropertyPages
- **THEN** they open editable and save byte for byte as the `.vbp` route does, including their companions

#### Scenario: No installed format answers the id
- **WHEN** a type names an unknown form-format id
- **THEN** registration succeeds, each listed form is left out and named with the missing-format message, and modules open

### Requirement: Naming a form format keeps the whole-project Format restriction
The whole-project `Format` restriction SHALL remain unchanged.

#### Scenario: A type supplies FormFormat
- **WHEN** a type names a built-in form format through `FormFormat`
- **THEN** the whole-project `Format` restriction remains unchanged

### Requirement: Contributed projects declare component libraries for the designer
A contributed project's `Components` SHALL declare its component libraries by GUID, major and minor version, and file
name. The IDE SHALL apply these as project `Object=` lines, with hexadecimal versions, and its designer toolbox SHALL
offer the listed libraries' in-box controls. A form's own library lines SHALL continue to suffice for reading its controls.

#### Scenario: A contributed project lists component libraries
- **WHEN** a contributed project's `Components` declares component libraries
- **THEN** the IDE applies these as project `Object=` lines, with hexadecimal versions
- **AND** the designer toolbox offers the listed libraries' in-box controls

### Requirement: An omitted member prevents writing the project file
While any member was left out at open, the IDE SHALL NOT write that project's file or offer membership, References or
Project Properties changes. Saving SHALL still write the members it holds, leaving the project file's bytes unchanged.
The open warning SHALL name each omitted member and explain why it was left out.

#### Scenario: A member was left out at open
- **WHEN** a contributed project opens with an unreadable member or a form whose format id is unknown, and is then saved
- **THEN** held members save, the project file remains byte for byte unchanged, and membership, References and Project
  Properties changes are unavailable

### Requirement: The IDE SHALL write a contributed project's file only through its type's writer, and SHALL NOT make or run it
Where the type has no project-file writer, the save SHALL NOT write the project file, ask where
it goes, or add it to the recent list, and the file SHALL NOT count as edited. Where it has one, the IDE SHALL render the
project file through that writer and nothing else, and SHALL write it, in the encoding the writer names, only at the path
the project was opened from. Standalone saves retain the writer contract above.

#### Scenario: Saving
- **WHEN** the user edits a module of a contributed project whose type writes no project file, and saves
- **THEN** the module's file is written and the project file is left as it was

#### Scenario: A member added through the type's writer
- **WHEN** a type's writer carries members, and the user adds a module and saves
- **THEN** the module's file is written, and then the project file as the writer renders it, at the path the project was
  opened from

#### Scenario: Make
- **WHEN** Make reaches a contributed project
- **THEN** it is refused with a reason before the IDE asks where to put the program

### Requirement: Edited contributed project members save through their own formats
Saving a contributed project, Save As included, SHALL write its edited modules, and SHALL write its edited forms only
through its type's format. No member SHALL be written at the project's own path, whichever route names it.

#### Scenario: Saving edited members of a contributed project
- **WHEN** the user saves a contributed project, Save As included
- **THEN** the save writes its edited modules, and writes its edited forms only through its type's format

### Requirement: Save Project As depends on which project files can move
Save Project As SHALL be unavailable when no loaded project offers moving its project file.
A save that would write a `.vbg` listing a contributed project's non-`.vbp` file SHALL refuse before any write,
as specified by [serialization-round-trip](../serialization-round-trip/spec.md).

#### Scenario: Save Project As with contributed projects
- **GIVEN** contributed project files whose extensions are not `.vbp`
- **WHEN** only contributed projects are loaded
- **THEN** Save Project As is unavailable
- **WHEN** a VB6 project is loaded alongside a contributed project, and the user chooses Save Project As
- **THEN** only the VB6 project's file and the group ask for destinations
- **AND** writing the `.vbg` refuses before any file is written, naming non-`.vbp` members and explaining that VB6
  would open them as code modules ([oracle PR #4308](https://github.com/hexide-io/HexIDE/pull/4308))
- **AND** no contributed project is reported as saved in place
- **WHEN** a destination picker is dismissed
- **THEN** neither project file is written and no saved-in-place message is shown

### Requirement: The project-file writer determines which project settings can change
Adding and removing members SHALL be offered only where the type's writer carries members. References SHALL be offered only
where the writer carries references. Project Properties SHALL offer name and description only where the writer carries
properties; Project Type and startup object SHALL be disabled and left unchanged when the dialog is applied. Components
SHALL NOT be offered.

#### Scenario: References carried by the writer
- **WHEN** the type's writer carries references, and the user changes References and saves
- **THEN** the project file includes those references as its writer renders them
- **AND** a writer without references leaves References refused with a reason

#### Scenario: Properties carried by the writer
- **WHEN** the type's writer carries properties, and the user changes the project's name or description and saves
- **THEN** the project file includes those properties as its writer renders them
- **AND** Project Type and startup object are disabled, and applying the dialog leaves both unchanged
- **AND** a writer without properties leaves Project Properties refused with a reason about properties alone

### Requirement: Unavailable project settings are refused through every route
Whatever isn't offered SHALL be refused with a reason naming only the refused dialog's settings
from any other route, automation and crash recovery included.

#### Scenario: Automation requests a change the writer does not carry
- **WHEN** automation requests a change that isn't offered
- **THEN** the change is refused with a reason naming only the refused dialog's settings

### Requirement: A project-file writer failure stops the save
A writer that throws SHALL end a save before any file is written, and the user SHALL be told which project and which
add-in, with what the add-in said. Elsewhere the IDE SHALL count the project file as changed while the add-in is loaded,
unless the writer threw as the project opened, and SHALL keep the last crash-recovery copy the writer gave.

#### Scenario: The project-file writer throws
- **WHEN** a project-file writer throws during a save
- **THEN** the save ends before any file is written, and the user is told which project and which add-in, with what the add-in said

### Requirement: A save accounts for external project-file changes
A save that finds the project file changed outside the IDE since the IDE last read or wrote it SHALL leave it as it
is where the IDE has no change of its own to write there, and otherwise SHALL ask whether to reload it, overwrite it or
cancel, writing nothing until the user chooses.

#### Scenario: The project file changed outside the IDE
- **WHEN** the add-in's own program changed the project file since the IDE opened it, and the user saves changes of the
  IDE's own to it
- **THEN** the IDE asks whether to reload it, overwrite it or cancel, and writes nothing until the user chooses

### Requirement: The project-file writer is available only while its type is registered
The writer SHALL NOT be called once its type is withdrawn, and turning
its add-in off SHALL ask first about an unsaved project file, as it asks about forms.

#### Scenario: An add-in is turned off with an unsaved project file
- **WHEN** the user turns an add-in off and its project file is unsaved
- **THEN** the IDE asks first about the unsaved project file, as it asks about forms

### Requirement: A contributed project's program builds and runs through its add-in
The IDE's Make SHALL refuse a contributed project with a reason, and the IDE's interpreter SHALL NOT start it: its program
builds and runs it, through its add-in. The IDE SHALL NOT render it as a `.vbp`, for a language server's project import
or otherwise.

#### Scenario: Running a contributed project
- **WHEN** a contributed project is to be built or run
- **THEN** its program builds and runs it, through its add-in
- **AND** the IDE's interpreter does not start it

### Requirement: The add-in SHALL be able to report changes below the level of the project
While a contributed project is open, its add-in SHALL be able to report that a member was added, removed or moved, or
that its references changed. Each report SHALL be applied on the UI thread, once the one reported before it is, as the
same change to a `.vbp` project would be, so the Project Explorer, the language-server workspace and the file watcher
follow it.

#### Scenario: The add-in's program adds a module
- **WHEN** the add-in reports a module added to an open contributed project
- **THEN** the module joins the project as one added from the IDE would

### Requirement: Reported removals and moves preserve the handling of unsaved edits
A member removed SHALL be unloaded as Remove unloads one, its window closed and the language server told, after an
offer to save its unsaved edits, those of a form its format writes too. Where the user wants them saved and they can't be, the member SHALL
stay in the project. A form added to an open project SHALL count as changed only once it is edited.
A member moved SHALL keep its unsaved edits unsaved, and its window and the language server SHALL take its new name.

#### Scenario: Added then removed
- **WHEN** the add-in reports a module added and then the same module removed
- **THEN** the module is not in the project

#### Scenario: The add-in reports that an edited form has left the project
- **WHEN** the add-in reports a form removed that has unsaved edits, and the user answers Yes
- **THEN** the form is saved and then unloaded, or stays in the project where the save fails

#### Scenario: The add-in moves a member with unsaved edits
- **WHEN** the add-in reports that a member with unsaved edits was moved
- **THEN** the member keeps its unsaved edits unsaved, and its window and the language server take its new name

### Requirement: Reported member paths follow the same rules as at open
A member added at, or moved to, a path the project may not open, as at open, SHALL NOT be touched: the addition SHALL
be left out and named, and the move ignored (#5959).

#### Scenario: The add-in reports a member on another computer
- **WHEN** the add-in reports a member added at, or moved to, a path on another computer
- **THEN** nothing touches that path: the addition is left out and named, and the member stays where it was

### Requirement: The changes handle signals project closure or a failed open
The changes handle SHALL say when the project is closed or its open failed, without running the add-in's handlers on
the thread that closed it; reports after that SHALL be dropped. An exit that closes no project, as one forced without the
save prompt, ends the add-in with the process and SHALL NOT be signalled.

#### Scenario: A contributed project is closed or fails to open
- **WHEN** a contributed project is closed or its open fails
- **THEN** the changes handle says so without running the add-in's handlers on the thread that closed it
- **AND** reports after that are dropped

### Requirement: Only HexIDE's own types SHALL read a project whole
A project type that supplies a format for the whole project SHALL be refused at registration unless it is one HexIDE's own
grants reserve or its origin is first-party. The refusal SHALL name the add-in, and nothing SHALL be registered.

#### Scenario: A third-party type supplies a whole format
- **WHEN** a signed third-party add-in registers a type with a whole-project format
- **THEN** it is refused with a reason naming the add-in, and Open Project doesn't offer its files

### Requirement: A contributed module SHALL be a VB6 file only where something says so
While VB6's type is registered, the IDE SHALL read and write a contributed project's module as a VB6 file where its text
begins with a VB6 header, or where it has a VB6 module's extension and its type names VB6's form format. The extension alone
SHALL NOT be enough. Any other module SHALL be plain text, with no header and no read-only text, and named by its file.

#### Scenario: Saving a module in another language
- **WHEN** a contributed project lists a file that isn't a VB6 file as a module, and the user edits and saves it
- **THEN** the file holds the user's edit and is otherwise byte for byte as it was

#### Scenario: Another language's .cls
- **WHEN** a contributed project lists a `.cls` that has no VB6 header, and its type doesn't name VB6's form format
- **THEN** it opens as plain text, and saving it adds no line

#### Scenario: Saving a VB6 module
- **WHEN** a contributed project lists a module with a VB6 header, a host document's included, and the user edits and saves it
- **THEN** it is written as the same file in a `.vbp` project would be

### Requirement: What a module is SHALL be decided as it's read
The IDE SHALL decide whether a contributed module is a VB6 file as it opens, is added or is reloaded, and SHALL keep that answer
until it is next read. A save, a check for unsaved edits and a recovery copy SHALL NOT decide it again.

#### Scenario: An edit that looks like a VB6 header
- **WHEN** the user types `Attribute VB_Name = "x"` at the top of a plain module and saves
- **THEN** the file is saved as typed, and the line stays editable until the module is next opened or reloaded

### Requirement: A plain module SHALL be read as UTF-8 where it is valid UTF-8
A plain module with no byte-order mark SHALL be read as UTF-8 where its bytes are valid UTF-8, and in the host's code page
otherwise, and SHALL be saved in the encoding it was read in.

#### Scenario: A UTF-8 file with no mark
- **WHEN** a plain module holds `é` in UTF-8 with no byte-order mark, and the user types another and saves
- **THEN** both show as `é` and both are UTF-8 in the file

#### Scenario: An ASCII file gains an accented letter
- **WHEN** a plain module holds only ASCII, and the user types an `é` and saves
- **THEN** the file is UTF-8, with no byte-order mark

### Requirement: A UTF-16 or UTF-32 module SHALL be shown and never written
A contributed project's module that begins with a UTF-16 or UTF-32 byte-order mark SHALL open as plain text and read-only, with the
reason, whatever its extension and whatever form format its type names. A reload that finds it in another encoding SHALL make it
editable.

#### Scenario: A UTF-16 .bas where the type names VB6's form format
- **WHEN** a contributed project whose type names VB6's form format lists a `.bas` saved as UTF-16
- **THEN** its text shows as it is, it can't be edited, and saving the project leaves the file byte for byte as it was

### Requirement: A plain module's name and shape SHALL NOT be guessed
Renaming a plain module SHALL be refused with a reason, since nothing in it says its name. Adding a new module SHALL be refused
with a reason where the project's modules are all plain and its type doesn't name VB6's form format.

#### Scenario: Renaming a plain module
- **WHEN** the user or automation renames a plain module
- **THEN** it is refused with a reason, and its file is unchanged

### Requirement: A contributed project SHALL open with no VB6 type registered
A contributed project SHALL open, be edited, saved, reloaded and recovered whether or not VB6's project type is registered.

#### Scenario: HexIDE runs without its VB6 support
- **WHEN** no VB6 project type is registered and the user opens a contributed project
- **THEN** its modules open as plain text, and saving one writes the text the user sees

### Requirement: A component's file SHALL be a plain file name
A component a contributed project names SHALL be left out, and named as the project opens, unless its file is a plain file
name and its version is two numbers from 0 to 65535. Nothing SHALL be looked up at the file it gives.

#### Scenario: A component whose file names another computer
- **WHEN** a contributed project's component gives `\\host\share\Acme.ocx`, or a name with a line break, as its file
- **THEN** it is left out and named, and nothing touches that path
