## ADDED Requirements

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

### Requirement: A module format SHALL change a file only through its header
What a module format gives for a rename or a new module SHALL be a header of at most 16,384 characters with no NUL, which the
format reads back whole and as the name asked for. Any other SHALL be refused with a reason. A rename SHALL leave every byte
after the header as it was.

#### Scenario: Renaming a module whose header names it
- **WHEN** the user renames a module and its type's format gives a new header
- **THEN** the file's header is the new one, and every byte after it is as it was

#### Scenario: The new header is too long
- **WHEN** the format gives a header over the limit for a rename
- **THEN** the rename is refused with a reason, and the file is unchanged
