## ADDED Requirements

### Requirement: A running program SHALL have one printer, the PDF device
A running program SHALL expose `Printer` and `Printers` for the single PDF device. Its `DeviceName` SHALL be the fixed,
unlocalized name `PDF`, and its `Port` SHALL be `PDF:`. Its page metrics and defaults SHALL match the Microsoft Print to PDF
measurements. Unmeasured values SHALL be refused with an error naming #7107.

#### Scenario: The printers a program sees
- **WHEN** a program reads `Printers.Count` and `Printers(0).DeviceName`
- **THEN** it reads Integer 1 and `PDF`

#### Scenario: Printer object identity
- **WHEN** a program reads `Printers(0)` twice
- **THEN** each read gives a fresh object for the PDF device selected by default as `Printer`

#### Scenario: The device context
- **WHEN** a program reads `Printer.hDC`
- **THEN** the read is refused with an error naming #6383, and no handle is made up

#### Scenario: An empty document
- **WHEN** a program calls `EndDoc` or `KillDoc` before any output
- **THEN** the call completes without writing a file or changing the page or drawing position

### Requirement: EndDoc SHALL write a new PDF and never overwrite a file
Each `EndDoc` after output SHALL write the document as a new PDF file in the printed-documents folder. The file's name
SHALL be built only from the program's title reduced to ASCII letters, digits, space, `-` and `_`, then the time. A name
that is taken SHALL get a number added rather than replace the file. `KillDoc` SHALL write no file. A run that fails or
crashes mid-document SHALL leave no file under a finished name.

#### Scenario: Two documents with one name
- **WHEN** a program prints and calls `EndDoc` twice within one second
- **THEN** two files are written, the second with ` (2)` added, and neither replaces the other

#### Scenario: A title holding a path
- **WHEN** a program whose `App.Title` is `..\..\x:y` calls `EndDoc`
- **THEN** the file is written in the printed-documents folder, and its name holds no separator, dot-dot or colon

#### Scenario: A document killed
- **WHEN** a program prints and then calls `KillDoc`
- **THEN** no file is written

### Requirement: The person SHALL be told where each document went
After each `EndDoc`, the person SHALL be shown the file and any substituted face, without the notice taking activation
from the program's windows. The IDE SHALL open or show only a file it has checked: one name, in the folder the IDE itself
chose, ending `.pdf`, and a regular file that is neither a reparse point nor a link. The IDE SHALL NOT use a path a
runner reports, and Open SHALL pass only the path the IDE rebuilt.

#### Scenario: A document printed in F5
- **WHEN** a program running under F5 calls `EndDoc`
- **THEN** the IDE lists the file with Open and Show in folder, and the program's form receives no `Deactivate`

#### Scenario: A runner reports a path
- **WHEN** a runner reports a printed document whose name holds a separator or doesn't end `.pdf`
- **THEN** the IDE ignores it and opens nothing

#### Scenario: A link in the folder
- **WHEN** a runner reports a name that is a link in the printed-documents folder
- **THEN** the IDE ignores it and opens nothing

### Requirement: A face SHALL reach the PDF only if the shared embedding rule passes it
The Printer SHALL hand a face to the PDF writer only when `HexIDE.Pdf`'s embedding rule passes it, the same rule the
IDE's code printing uses. A face that fails SHALL be replaced by the first face in the runtime's fallback list that
passes. The program SHALL measure text with the face it asked for, and the substitute SHALL be drawn fitted to those
measurements. When no face passes, output SHALL be refused with an error naming the face, the rule and #7107, and no PDF
SHALL be written.

#### Scenario: A restricted face
- **WHEN** a program prints in a face whose licence forbids embedding
- **THEN** the PDF holds none of that face's bytes, the text's positions are the ones measured with it, and the notice
  names the face used instead

#### Scenario: No face passes
- **WHEN** neither the program's face nor any face in the fallback list passes the rule
- **THEN** the run stops at that output with a refusal naming the face and the rule, and no PDF is written
