## ADDED Requirements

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

## MODIFIED Requirements

### Requirement: A contributed project SHALL open as a project of the IDE's model
Opening a file of a contributed type SHALL ask its add-in to read it, only then, and SHALL load what it returns as a
project: its standard and class modules from their files, each named by its `Attribute VB_Name` where it is a VB6 file that
has one, and otherwise by its file; its other files as related documents; its references; and the folders it lists, which
the Project Explorer SHALL show even when they hold nothing. The project SHALL record the add-in's manifest id, and show
its title.

#### Scenario: An .rdproj opens
- **WHEN** the user opens an `.rdproj` an add-in reads
- **THEN** its modules, references and folders are in the Project Explorer, and its code opens in code windows
