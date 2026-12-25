## ADDED Requirements

### Requirement: A running program SHALL have one printer, the PDF device
A running program SHALL expose `Printer` and `Printers` for the single PDF device. Its `DeviceName` SHALL be the fixed,
unlocalized name `PDF`, and its `Port` SHALL be `PDF:`. Its page metrics and defaults SHALL match the Microsoft Print to PDF
measurements. Unmeasured values SHALL be refused with an error naming #7107, except the `Duplex` and `PaperBin` values
stored as a divergence ("The Printer SHALL store the settings a real printer accepts").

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

### Requirement: Printer settings SHALL follow the measured PDF device
The Printer's settings SHALL follow the measured PDF device, apart from the settings the next requirement stores. Each
page SHALL use the paper size and orientation in force when it begins. `EndDoc` and `KillDoc` SHALL restore device
defaults and preserve `TrackDefault`. Selecting `Printers(0)` SHALL end any open document as `EndDoc` does, restore
device defaults and clear `TrackDefault`.

#### Scenario: A program requests monochrome before output
- **WHEN** a program sets `ColorMode = 1` before output
- **THEN** the write succeeds and `ColorMode` reads 2

#### Scenario: A program requests landscape after output on a page
- **WHEN** a program sets `Orientation = 2` after output on the current page
- **THEN** the write raises 396 and leaves the orientation unchanged

#### Scenario: A program ends a landscape document
- **WHEN** a program sets `Orientation = 2`, prints, and calls `EndDoc`
- **THEN** the page is delivered in landscape and `Orientation` reads 1 afterwards

#### Scenario: A program reselects the PDF device with a document open
- **WHEN** a program with an open document executes `Set Printer = Printers(0)`
- **THEN** the open document is written as `EndDoc` would write it and a subsequent `EndDoc` writes nothing

### Requirement: The Printer SHALL store the settings a real printer accepts
The Printer SHALL store `Copies` from 1 to 999, `Duplex` from 1 to 3 and `PaperBin` from 1 to 11 and 14, so that a
program written for a printer that accepts them runs, though Microsoft Print to PDF refused most of these values. The PDF
output doesn't apply them. The `Duplex` and `PaperBin` ranges are VB6's documented constants, reasoned rather than
measured.

#### Scenario: A program sets the copy count
- **WHEN** a program sets `Copies = 2` before output
- **THEN** `Copies` reads 2, as it does on the measured printer class drivers

#### Scenario: A program asks for two-sided printing
- **WHEN** a program sets `Duplex = 1` before output
- **THEN** `Duplex` reads 1, where Microsoft Print to PDF read 0

### Requirement: The Printer's scale and pen SHALL follow the measured page

The Printer SHALL store positions in whole twips and expose positions and text metrics in the active scale's units.
It SHALL store pen and fill settings with the measured validation and width rules ([oracle PR #7374](https://github.com/hexide-io/HexIDE/pull/7374)).

#### Scenario: A program sets a position in inches

- **WHEN** a program selects `ScaleMode = 5` and sets `CurrentX` to `0.020625`
- **THEN** the position is stored as 30 whole twips and reads back as 30 divided by 1440, as a Single

#### Scenario: A program selects an invisible pen

- **WHEN** a program sets `DrawStyle = 5` and then writes a positive `DrawWidth`
- **THEN** the style change sets `DrawWidth` to 1 and the width write leaves it at 1

#### Scenario: A line runs past the page's bottom in a flipped scale

- **WHEN** a program sets `Scale (0, 100)-(100, 0)` and `CurrentX = 10`, then prints a line that doesn't fit the page
- **THEN** the line starts at the top edge of the next page, 10 units across, though `NewPage` would go to the bottom edge

#### Scenario: A program prints with a horizontal origin

- **WHEN** a program calls `Print` with a non-zero `ScaleLeft`
- **THEN** the Printer refuses the call naming #7107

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
chose, ending `.pdf`, and a regular file that isn't a link. The IDE SHALL NOT use a path a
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
measurements. When no face passes, output SHALL raise 482, "Printer error", and open no page.

#### Scenario: A restricted face
- **WHEN** a program prints in a face whose licence forbids embedding
- **THEN** the PDF holds none of that face's bytes, the text's positions are the ones measured with it, and the notice
  names the face used instead

#### Scenario: No face passes
- **WHEN** neither the program's face nor any face in the fallback list passes the rule
- **THEN** that output raises 482 with a message naming the faces and the rule, the program's own handler runs, and no PDF is
  written
- **AND** an `EndDoc` after it, with nothing else printed, raises nothing and writes nothing

### Requirement: A document that can't be saved SHALL stay open
An `EndDoc` that can't save the document SHALL raise 482, "Printer error", so a program with work open can go on. The
document SHALL stay as it was, with its page, position and settings, until an `EndDoc` saves it, `KillDoc` discards it or
the program ends. This is HexIDE's choice: what VB6 does after an `EndDoc` that fails wasn't measured (#8551).

#### Scenario: A handler tries again
- **WHEN** a program traps the 482 from `EndDoc` and runs `Resume`, and the document still can't be saved
- **THEN** `EndDoc` raises 482 again

### Requirement: A program's end SHALL report only what the program wasn't told
At the program's end the error can't be trapped. A document the program has had that error for SHALL be discarded with
nothing more said. Any other open document that can't be saved SHALL end the run with the reason.

#### Scenario: The program ends after handling the error
- **WHEN** a program traps the 482 from `EndDoc` and later ends, having printed nothing more
- **THEN** the run ends without an error, and nothing is saved

#### Scenario: The program ends with something it wasn't told about
- **WHEN** a program ends with a page open that no `EndDoc` has tried to save, and it can't be saved
- **THEN** the run ends there, none of the program's own code runs on, and the reason is shown
