## VB6's Resource Editor: what a save writes, and when it can be used (2026-12-25, #2005, IDE, SP6)

**The questions.** What does the Resource Editor write to a project's `.res` when an entry is added, deleted or edited? What happens to unsaved changes, to letters outside the code page, and to the file when the project is saved somewhere else? Can it be used while a program runs?

**The probe.** VB6's IDE, SP6 (6.00.9782), a fresh vb6.exe for each case, in a Windows 10 guest's console session through the agent on 2026-12-25 (hexide-vb6), en-GB, 96 dpi. The add-in that comes with VB6, `ResEdit6.Connect`, was turned on. The project
`Book` has one module and a `Book.res` of an empty entry, a string block with 101 "Original" and 102 "Second", and a `CUSTOM` entry 101. The editor was opened by a double click on `(Book.res)` in the Project Explorer, and worked by its toolbar. Its saved files were
read entry by entry.

### What a save writes

| Done, then Save | The file |
|---|---|
| Add Custom Resource, a file | a `CUSTOM` entry **102**, after 101 |
| Add Icon, a file of three sizes | images 1, 2 and 3, then the group, **101** |
| Add Icon again, a file of one size | image 4, then the group 102 |
| Add Cursor, a file of two sizes | images 1 and 2, then the group 101 |
| Delete on the `CUSTOM` entry | that entry is gone |
| Delete on icon 101, the group of three | **its three images are gone too, and the one left goes from 4 to 1,** in the group 102 as well |
| Delete on the cursor | the group and both images are gone |
| a new language column in *Edit String Tables*, with one text | a second string block of the same number, 7, with that language |
| nothing | the entries put in the editor's own order, below |

- **An entry gets the next id of its own kind,** and the first of a kind gets 101. Images are numbered from 1 by the save, through every group of that type. (discriminating: the image that went from 4 to 1; rules out ids given once)
- **Every save puts the file in one order,** changed or not: **strings, cursors, icons, bitmaps, and then everything else as it stood.** A version entry is last. It's shown below.
- **An added icon or custom entry has flags `1030`, and an added language's string block has 0.** Both icons and `CUSTOM` got language `0409`.
- **An icon's height is written doubled in its group:** 16 by 32 and 32 by 64 for images of 16 by 16 and 32 by 32. A cursor's isn't.
- **A new language column starts as "2087"** until one is picked from its list.

**The order, from files saved with nothing changed.** `SOUND`, `CUSTOM` and `AAA` are types with a name, and 24, a manifest, is a type with a number that the editor has no kind for:

| Entries in the file | After Save |
|---|---|
| `SOUND`, 24, bitmap | bitmap, `SOUND`, 24 |
| 24, `SOUND`, bitmap, string | string, bitmap, 24, `SOUND` |
| cursor, string, bitmap, icon | string, cursor, icon, bitmap |
| icon, bitmap, cursor, string | string, cursor, icon, bitmap |
| `CUSTOM`, string, `AAA` | string, `CUSTOM`, `AAA` |
| `CUSTOM` 105, bitmap 120, `CUSTOM` 102, bitmap 110 | bitmap 120, bitmap 110, `CUSTOM` 105, `CUSTOM` 102 |
| version, string, `CUSTOM` | string, `CUSTOM`, version |

- **The entries the editor calls custom keep their order, whether their type is a name or a number.** (discriminating: `SOUND` before 24 in the first row, and after it in the second; rules out numbers first. hexide-docs saw it first.) Neither ids nor names are sorted.
- **Strings are written one language at a time,** in the order the languages first appear, each language's blocks in the file's order: 1, 19, 7 German, 7 came back as 1, 19, 7, 7 German.

**A version entry is kept, but not byte for byte.** A complete one came back with the same length and the same values, with its `VarFileInfo` part moved before its `StringFileInfo`.

**One with no strings at all stops the save halfway.** With an entry that held only the fixed block of numbers, Save said "Error: Unable to save changes to...", named the file, and asked "Would you like to save your changes to another file?" **`Book.res` had been written over by then, without the version entry.** Whether real files have such an entry wasn't looked at.

### Letters outside the code page

On code page 1252, `Ωμέγα é €` pasted into a string **shows as `Oµ??a é €`, is saved so, and the program reads it so.** The nearest letter stands in where there is one, and `?` for the others. The `.res` itself holds UTF-16, so the loss is the editor's.

### Unsaved changes

| Done with a changed text | What happens |
|---|---|
| F5 | "The resource file in Book has changed.  Click Yes to save the changes, or No to discard." |
| **No** there | the program reads the old text. **The editor keeps the change,** still marked (Modified) |
| *File, Save Project* | the `.vbp` is saved. **The `.res` isn't, and nothing says so** |
| VB6 closed | the same question as at F5 |

### While a program runs

**The editor can't be used while a program runs or is paused.** Its window goes away at the start, *Tools, Resource Editor* is grey, and a double click on `(Book.res)` does nothing. The window comes back when the program ends. So a running program never meets a changed `.res` that way.

### Save Project As into another folder

Saved as `sub\Copy.vbp`, the project's line became `ResFile32="..\Book.res"`, as its module's did. The `.res` wasn't copied.

### Opening it, a second `.res`, and a missing one

Measured by hexide-docs the same night, in the same way on another Windows 10 guest, and checked here against its logs and pictures.

- **The add-in adds two menu items:** *Tools, Resource Editor*, and *Project, Add New Resource File*. With the `.res` selected, *Project* also has *Remove Book.res*. With the add-in off, the first two aren't there.
- **The editor is a floating window** titled with the file's path. Its tree has a folder for each kind, in alphabetical order: types with a name in quotes, 24 as its number, then Bitmap, String Table and so on.
- **A second `.res`,** by *Add File*, is refused: "Only one resource file allowed".
- **A new file** starts in *Edit String Tables* with one row, 101, in English (United States). Save asks for a name, and the project then has the file. Its string block has language `0409` on a Windows with United Kingdom formats, and flags 0.
- **After a Save in the editor, F5 reads the new text** with no reopening.
- **A `.res` that's missing when the project opens:** "File not found: 'Book.res'", and the project opens without it. `LoadResString` is then error 326. **Saving the project drops its `ResFile32` line,** with no message.

**Not measured:** an icon of more than 256 colours; two entries of one name in different languages, but for strings; what *Undo* takes back.
