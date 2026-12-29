## A form whose `.frx` has another name (2026-12-27, #9088, IDE and `/make`, SP6)

**The question.** Somebody renames `Form1.frm` and leaves `Form1.frx` as it was. The form's lines still say `"Form1.frx":0000`. What does VB6 read, and what does it write?

**The probe.** A form saved by VB6 with five records in its `.frx`: an empty `Icon`, a ComboBox's `ItemData` and `List`, and two Images' `Picture`. The name in its lines was changed, and the `.frx` was put where the lines said, or elsewhere. A second `.frx` of the same length held other texts and colours, so the content showed which file had been read. An add-in opened the project in VB6's IDE, read the list and the pictures, changed the form's `Caption`, and chose **Save Project** from the File menu. The same projects were built with `/make`. Then the same with a UserControl and its `.ctx`, which VB6 had saved too.

| `F.frm` cites | Beside it | VB6 reads | After the save |
|---|---|---|---|
| `other.frx` | `other.frx` | **`other.frx`** | the lines cite `F.frx`, a new file. `other.frx` stays as it was |
| `other.frx` | `other.frx` and an `F.frx` with other content | **`other.frx`** | the same, and **`F.frx` is overwritten without a question** |
| `a.frx` for the lists, `b.frx` for the pictures | both | **both, each for its lines** | all of it in one new `F.frx`. The two stay |
| `sub\other.frx` | the file in that folder | it | a new `F.frx` beside the form |
| `..\up.frx` | the file one folder up | it | the same |
| `C:\…\abs.frx` | the file there | it | the same |
| `other.frx`, the form in a folder of its own | one in the form's folder, another in the project's | **the one in the form's folder** | a new `F.frx` in the form's folder |
| `other.frx`, the form in a folder of its own | one in the project's folder only | nothing: the form doesn't load | |
| `none.frx` | nothing | nothing: the form doesn't load | |

- **VB6 goes by the name in each line, seen from the form's folder.** The form's own name plays no part in reading.
- **It always writes one file with the form's own name,** beside the form, and leaves the ones it read where they were.
- **A file that isn't there stops the form.** The IDE says "Errors during load. Refer to 'F.log' for details", and `/make` fails with "'F.frm' could not be loaded". The log has a line for each: "Line 8: Property Icon in Form1 had an invalid file reference."
- **A UserControl's `.ctx` does the same** where it was tried: another name, an unrelated `U.ctx` beside it, two files, and a folder in the name.
- **`/make` reads the same files as the IDE.** The program held the list of the cited file in every row that built.

**HexIDE isn't to do all of this,** as #9088 says: only a plain file name beside the form is to be opened, since the name comes from a file somebody else wrote.
And a save isn't to overwrite a `.frx` that has the form's name but isn't cited by it: it may belong to something else.

**Not measured:** a network path, a property page's `.pgx` and a designer's file, and Save As under a new name.
