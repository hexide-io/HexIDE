## ADDED Requirements

### Requirement: Only HexIDE's own types SHALL read a project whole
A project type that supplies a format for the whole project SHALL be refused at registration unless it is one HexIDE's own
grants reserve or its origin is first-party. The refusal SHALL name the add-in, and nothing SHALL be registered.

#### Scenario: A third-party type supplies a whole format
- **WHEN** a signed third-party add-in registers a type with a whole-project format
- **THEN** it is refused with a reason naming the add-in, and Open Project doesn't offer its files

### Requirement: A module that isn't a VB6 file SHALL be kept as plain text
Where a contributed type supplies no module format, the IDE SHALL read and write a module as a VB6 file only while VB6's type
is registered and the file has a VB6 module's extension or begins with a VB6 header. Any other module SHALL have no header
and no read-only text, SHALL be named by its file, and SHALL be saved as the text the user sees.

#### Scenario: Saving a module in another language
- **WHEN** a contributed project lists a file that isn't a VB6 file as a module, and the user edits and saves it
- **THEN** the file holds the user's edit and is otherwise byte for byte as it was

#### Scenario: Saving a VB6 module
- **WHEN** a contributed project lists a `.bas` or a host document's code module, and the user edits and saves it
- **THEN** it is written as the same file in a `.vbp` project would be

### Requirement: A contributed project SHALL open with no VB6 type registered
A contributed project SHALL open, be edited, saved, reloaded and recovered whether or not VB6's project type is registered.

#### Scenario: HexIDE runs without its VB6 support
- **WHEN** no VB6 project type is registered and the user opens a contributed project
- **THEN** its modules open as plain text, and saving one writes the text the user sees

### Requirement: A type SHALL be able to supply a format for its modules
A contributed type MAY supply a module format, which says where a module's header ends, the name the header gives, a new
module's header and extension, how its files are decoded, and which other text is read-only. The IDE SHALL read and write the
module's file itself, and SHALL keep the header read-only whatever the format says.

#### Scenario: A module with a header of its own
- **WHEN** a type's format says a module's first three lines are its header
- **THEN** the code window shows them read-only, and the module takes the name the format finds there

#### Scenario: The format gives a header that isn't in the text
- **WHEN** the format throws, or gives a length outside the text, as a project opens
- **THEN** that module is left out and named with the add-in's title, the others open, and the project file isn't written

### Requirement: Saving a module SHALL NOT ask its add-in
The IDE SHALL NOT call a type's module format to save a module, to tell whether it was edited, to keep its recovery copy or as
its project closes. Once the type is taken out the IDE SHALL NOT call its module format at all, and its modules SHALL stay
editable and SHALL still save.

#### Scenario: The add-in is turned off with a module edited
- **WHEN** the user turns off the add-in whose type opened a project, and then saves an edited module
- **THEN** the module's file is written with the edit, and the add-in isn't asked

### Requirement: A component's file SHALL be a plain file name
A component a contributed project names SHALL be left out, and named as the project opens, unless its file is a plain file
name and its version is two numbers from 0 to 65535. Nothing SHALL be looked up at the file it gives.

#### Scenario: A component whose file names another computer
- **WHEN** a contributed project's component gives `\\host\share\Acme.ocx`, or a name with a line break, as its file
- **THEN** it is left out and named, and nothing touches that path

## MODIFIED Requirements

### Requirement: A contributed project SHALL open as a project of the IDE's model
Opening a file of a contributed type SHALL ask its add-in to read it, only then, and SHALL load what it returns as a
project: its standard and class modules from their files, each named by its header where it has one that names it, a VB6
module's `Attribute VB_Name` among them, and otherwise by its file; its other files as related documents; its references;
and the folders it lists, which the Project Explorer SHALL show even when they hold nothing. The project SHALL record the
add-in's manifest id, and show its title.

#### Scenario: An .rdproj opens
- **WHEN** the user opens an `.rdproj` an add-in reads
- **THEN** its modules, references and folders are in the Project Explorer, and its code opens in code windows
