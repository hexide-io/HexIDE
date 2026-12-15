## RENAMED Requirements

- FROM: `### Requirement: The IDE SHALL write a contributed project's file only through its type's writer, and SHALL NOT make or run it`
- TO: `### Requirement: The IDE SHALL write a contributed project's file only through its type's writer, and SHALL make it only with a toolchain offered for its type`

## MODIFIED Requirements

### Requirement: The IDE SHALL write a contributed project's file only through its type's writer, and SHALL make it only with a toolchain offered for its type
Where the type has no project-file writer, the save SHALL NOT write the project file, ask where
it goes, or add it to the recent list, and the file SHALL NOT count as edited. Where it has one, the IDE SHALL render the
project file through that writer and nothing else, and SHALL write it, in the encoding the writer names, only at the path
the project was opened from. Standalone saves retain the writer contract above. Make SHALL make a contributed project
only with a toolchain offered for its type (`addin-system`), and with none SHALL refuse it with a reason before the IDE
asks where to put the program.

#### Scenario: Saving
- **WHEN** the user edits a module of a contributed project whose type writes no project file, and saves
- **THEN** the module's file is written and the project file is left as it was

#### Scenario: A member added through the type's writer
- **WHEN** a type's writer carries members, and the user adds a module and saves
- **THEN** the module's file is written, and then the project file as the writer renders it, at the path the project was
  opened from

#### Scenario: Make
- **WHEN** Make reaches a contributed project whose type is offered no toolchain
- **THEN** it is refused with a reason before the IDE asks where to put the program

#### Scenario: Make with a toolchain its owner offers
- **WHEN** the add-in that registered a project type also offers a toolchain for it, and the user chooses File > Make
- **THEN** the project is made with that toolchain
