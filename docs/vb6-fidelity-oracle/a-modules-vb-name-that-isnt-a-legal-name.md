## A module whose VB_Name isn't a legal name, or is taken (2026-12-09, #5623, `/make` and IDE, SP6)

**Asked because** HexIDE names a loaded module by its `Attribute VB_Name` whatever the value, so a `.bas` whose
attribute reads `..\x` loads as a module named `..\x` (#5623). [A module's name line below the top of its
file](a-modules-name-line-below-the-top-of-its-file.md#a-modules-name-line-below-the-top-of-its-file-2026-11-12-3757)
found that a `VB_Name` beats the `.vbp`'s name, but every name it tried was legal.

**The probe.** VB6 SP6 (VB6.EXE 6.00.9782, English). Six projects, each with:
- **`Project1.vbp`:** `Type=Exe`, `Form=Form1.frm`, `Module=Module1; Module1.bas`, `Startup="Form1"`, `Name="Project1"`
  and `ExeName32="Project1.exe"`;
- **`Form1.frm`:** an empty form whose `Form_Load` calls `Hello`;
- **`Module1.bas`:** the case's `Attribute VB_Name` line, then `Public Sub Hello()` and `End Sub`.

**Two ways in:**
- **`/make`:** `VB6.EXE /make Project1.vbp /out make-out.txt` in the guest's session 0, then the exit code, the
  `/out` text and whether an EXE appeared.
- **The IDE:** a fresh vb6.exe opened each project.
  - The driver logged each dialog raised during the load and answered OK.
  - A screenshot of the Project Explorer showed each member and its name.
  - In a second run, `Hello` was typed into the Immediate window. Then `Module1`'s code window was opened from the
    Project Explorer and saved with Ctrl+S, and `Module1.bas` was read back.

| `VB_Name` | `/make` | Its `/out` text | Loading in the IDE | Project Explorer | `Hello` in the Immediate window | `Module1.bas` after Ctrl+S |
|---|---|---|---|---|---|---|
| `Good` | exit 0, built | Build of 'Project1.exe' succeeded. | no dialog | `Good (Module1.bas)` | no error | unchanged |
| `..\x` | exit 1, no EXE | Not a legal object name: '..x' | no dialog | `Module1 (Module1.bas)` | no error | `Attribute VB_Name = "Module1"`, then the code |
| `x y` | exit 1, no EXE | Not a legal object name: 'x y' | no dialog | `Module1 (Module1.bas)` | no error | `Attribute VB_Name = "Module1"`, then the code |
| `1x` | exit 1, no EXE | Not a legal object name: '1x' | no dialog | `Module1 (Module1.bas)` | no error | `Attribute VB_Name = "Module1"`, then the code |
| `L` and 40 `a`s, 41 characters | exit 0, built | Build of 'Project1.exe' succeeded. | no dialog | that name | no error | unchanged |
| `Form1`, the form's name | exit 1, no EXE | Name conflicts with existing module, project, or object library | two dialogs, below | `Module1 (Module1.bas)` | Compile error: Sub or Function not defined | `Attribute VB_Name = "Module1"` and nothing else |

**The `Form1` case's two dialogs,** each titled "Microsoft Visual Basic", with OK and Help:
1. "Name conflicts with existing module, project, or object library".
2. "An error occurred while background loading module 'Module1'. Background load will now abort and the code for
   some modules may not be loaded. Saving these modules to their current file name will result in code loss. Please
   load a new project."

**What the rows settle:**
- **`/make` refuses an illegal `VB_Name`,** with "Not a legal object name", and builds nothing.
- **The IDE doesn't refuse it.** It takes the `.vbp`'s name instead, silently, and loads the code: `Hello` ran. A save
  then writes the `.vbp`'s name into the file's `VB_Name`.
- **A legal `VB_Name` still beats the `.vbp`'s name,** as #3757's page found (`Good`).
- **41 characters is legal,** under `/make` and in the IDE.
- **A `VB_Name` that names another member** is refused by both.
  - The IDE keeps the member, under the `.vbp`'s name, but doesn't load its code, as its second dialog warned.
  - A save then writes the file without its code.

**Also seen:** `/make`'s message for `..\x` showed the name as `'..x'`, without its backslash. The file held the
backslash.

**Not measured:**
- a `.vbp` line whose own name isn't legal, as #5623's HexIDE reading had (`Module=..\y; Module1.bas`);
- a reserved word as the `VB_Name`, such as `Rem` or `Nothing`;
- a class module, a form's `Begin` line, or a UserControl;
- a `VB_Name` that names another module rather than a form;
- what Save Project writes for an unchanged module;
- a run (F5) of these projects.

**In HexIDE,** read at main `3453aba44`, not run:
- **The loader adopts the `VB_Name`** (`ProjectLoader.cs:322-338`), legal or not. #5623 measured a `..\x` loading as
  `..\x` at `fe98ad6d3`.
- **A collision keeps the `.vbp`'s name:** a `VB_Name` that names another member, or that another member's `.vbp`
  line names. The code loads, so HexIDE doesn't lose it as VB6 does.
- **A save rewrites only the header's `VB_Name`,** to the member's name (`ModuleDefinition.OriginalHeader`).
