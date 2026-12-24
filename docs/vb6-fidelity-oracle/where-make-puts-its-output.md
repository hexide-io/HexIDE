## Where `/make` puts its output: Path32, /outdir, a failed build, and an ActiveX DLL's registration (2026-11-18, #4538, #2503, SP6)

**The question.** HexIDE's Make with VB6 and Run with VB6 run `VB6.EXE /make`, then look for the exe beside the `.vbp`
(#4538). Which folder does `/make` actually write to, given the `.vbp`'s `Path32=` and `ExeName32=` lines and the
command line's `/outdir`? What does a failed build leave behind? What else does a build write? #2503 asks for the last
two, to decide whether Make can build into a staging folder and then swap the result in.

**The probe.**
- **The projects:** fourteen Standard EXE projects, each one form, and three ActiveX DLL projects, each one `MultiUse`
  class. Two said `Startup="(None)"`, and one had no `Startup=` line.
- **The runs:** in the Win10 guest's session 0, through PowerShell Direct. Each ran `/make "<project>.vbp" /out
  "<log>"`, adding `/outdir "<folder>"` where a row says so.
- **vb6.exe's working folder** was an empty folder elsewhere, so a relative path resolved against it would have shown
  up there. Nothing ever did.
- **What was compared:** every file under the probe's root was hashed before and after each build, and the table lists
  every file a build added, changed or removed.
- **Builds:** p-code, except the two rows marked native. The DLLs were unregistered afterwards with
  `regsvr32 /u`, and their ProgIDs were then gone.

| `.vbp` and command line | `/make` | What the build wrote |
|---|---|---|
| `ExeName32="m1.exe"`, `Path32="out"`, `out` there | succeeded | `out\m1.exe` under the `.vbp`'s folder, and nothing else |
| the same, `out` missing | `Path not found`, failed | nothing, and no folder is made |
| `Path32` absolute, the folder there | succeeded | the exe in that folder |
| `Path32="out"`, `out` there, **no `ExeName32`** | succeeded | **`m3b.exe` beside the `.vbp`**, named after the project's `Name`. `out` stayed empty. **Overturned 2026-12-09:** the name is the project file's, which this row can't tell from `Name` ([below](#what-names-the-program-and-a-copy-of-the-project-file-beside-it-2026-12-09-6647-749-sp6)) |
| `ExeName32` and `Path32="out"`, with `/outdir` an existing folder | succeeded | the exe in the `/outdir` folder only; `out` stayed empty |
| no `Path32`, `/outdir` an existing folder; p-code, then native | succeeded | the exe in the `/outdir` folder: 12288 bytes, and 16384 native. Nothing else is left, native included |
| `/outdir` a folder that doesn't exist | `Path not found`, failed | nothing |
| `AutoIncrementVer=1`, `RevisionVer=0`, `/outdir` | succeeded | the exe in the `/outdir` folder, **and the `.vbp` rewritten**: see below |
| `AutoIncrementVer=0`, no `/outdir` | succeeded | the exe beside the `.vbp`; the `.vbp` unchanged |
| a compile error ("Variable not defined"), an older exe of the same name beside the `.vbp`; p-code, then native | failed | nothing: the older exe keeps its bytes |
| the same compile error, the older exe in the `/outdir` folder | failed | nothing: the older exe keeps its bytes |
| a good build over an older exe beside the `.vbp` | succeeded | the exe replaced where it was, and nothing set aside |
| ActiveX DLL, `ExeName32="HxMkA2.dll"`, no `/outdir` | succeeded | `HxMkA2.dll`, `.exp` and `.lib` beside the `.vbp`. The class registered machine-wide, in the 32-bit view, with `InprocServer32` naming that `.dll` |
| ActiveX DLL, no `Startup=` line | "Sub Main() doesn't exist", failed | nothing |
| ActiveX DLL, `/outdir` an existing folder | succeeded | `.dll`, `.exp` and `.lib` in the `/outdir` folder. **`InprocServer32` names the `.dll` in the `/outdir` folder** |

**The `.vbp` that `AutoIncrementVer=1` wrote back under `/outdir`.** The project file held fifteen lines. VB6 wrote
back thirty:
- `RevisionVer=1`;
- **`Path32="..\..\stage\m7"`**, the `/outdir` folder written relative to the `.vbp`. The file had no `Path32` line;
- `IconForm="Form1"`, `HelpContextID="0"`, `CompatibleMode="0"`, `ServerSupportFiles=0`, and the native-code options
  (`FavorPentiumPro(tm)=0` through `UnroundedFP=0`), `ThreadPerObject=0` and `MaxNumberOfThreads=1`, none of which it
  had.

**What it shows:**
- **`Path32` is the exe's folder only when `ExeName32` names the exe.** A relative `Path32` is resolved against the
  `.vbp`'s folder, not the working folder. Without `ExeName32`, `/make` ignores `Path32` and writes `<Name>.exe` (the project file's name, as corrected [below](#what-names-the-program-and-a-copy-of-the-project-file-beside-it-2026-12-09-6647-749-sp6)) beside
  the `.vbp`. That fits [What Save Project As does to the paths in a project file](what-save-project-as-does-to-the-paths-in-a-project-file.md),
  where Save Project As drops a `Path32` that has no `ExeName32`.
- **`/make` makes no folder.** A missing `Path32` or `/outdir` folder fails the build with "Path not found".
- **`/outdir` beats `Path32`.** The `.vbp` itself is left alone, unless VB6 writes it back for another reason.
- **When VB6 does write the `.vbp` back, it records the `/outdir` folder as `Path32`.** `AutoIncrementVer=1` is one
  such reason.
- **A failed compile writes nothing,** and leaves an older exe as it was, p-code and native, with or without
  `/outdir`.
- **A good build replaces the exe in place.** Nothing is staged or kept aside.
- **An ActiveX DLL registers itself where it was built.** A DLL built under `/outdir` and then moved elsewhere would
  leave its registration naming the old folder. It also writes an `.exp` and a `.lib` beside itself.

**Not measured:**
- a build interrupted while it writes the exe;
- a target that is read-only or locked by a running copy;
- an ActiveX EXE or an OCX. Measured 2026-12-12, [below](#which-settings-make-make-write-the-project-file-back-and-an-activex-exes-and-a-controls-extension-2026-12-12-6680-6654-sp6). Their registration still isn't;
- binary compatibility. A build where it holds was measured on 2026-12-12, [below](#which-settings-make-make-write-the-project-file-back-and-an-activex-exes-and-a-controls-extension-2026-12-12-6680-6654-sp6). One that breaks it wasn't;
- which other settings make `/make` write the `.vbp` back. Measured 2026-12-12, [below](#which-settings-make-make-write-the-project-file-back-and-an-activex-exes-and-a-controls-extension-2026-12-12-6680-6654-sp6).

### A path in `ExeName32` (2026-11-25, #5622, SP6)

**The question.** `ExeName32` is meant to be the program's file name, with `Path32` naming its folder. What does
`/make` do when `ExeName32` holds a path: one that climbs out of the project's folder, or a rooted one?

**The probe.**
- **The projects:** five Standard EXE projects, each one module with an empty `Sub Main`, `Startup="Sub Main"` and no
  `Path32`. Each sat in a folder of its own, two levels below the probe's root.
- **The runs:** in an oracle clone of the Win10 guest (Win10-D, VB6 6.00.9782), in session 0 through PowerShell Direct,
  as `/make "<project>.vbp" /out "<log>"`, adding `/outdir "<folder>"` where a row says so. p-code.
- **What was compared:** every `.exe` under the probe's root, listed after each build. Nothing outside the root was
  searched.

| `ExeName32` | `/outdir` | `/make` | Where the program landed |
|---|---|---|---|
| `..\escA.exe` | none | succeeded | **beside the project's folder**, one level up |
| a rooted path | none | succeeded | **at that rooted path** |
| `..\escB.exe` | a folder under the project's | succeeded | in the `/outdir` folder, as `escB.exe` |
| a rooted path | a folder under the project's | succeeded | in the `/outdir` folder, by its file name |
| `plainE.exe` | a folder under the project's | succeeded | in the `/outdir` folder |
| `sub\x.exe` (2026-12-22) | none | succeeded | in the existing folder `sub`, under the project's |
| `sub\x.exe` (2026-12-22) | a folder outside the project's | succeeded | in the `/outdir` folder, as `x.exe` |

**What it shows:**
- **Building in place, `/make` takes `ExeName32` as a path,** relative to the project's folder or rooted, and writes
  the program wherever it points. The build log names only the file: "Build of 'escA.exe' succeeded."
- **Under `/outdir`, only `ExeName32`'s file name is used.** That fits `/outdir` beating `Path32`, above.

**HexIDE diverges here, deliberately (#5622).** HexIDE refuses an `ExeName32` holding a separator, `..` or a rooted path
before it builds, for Make Project Group, Make with VB6 and Start with VB6. A project from elsewhere would otherwise
choose where its program is written, and Start with VB6 would then start it there. `Path32` keeps VB6's meaning: the
folder the project names, relative or absolute.

**Not measured:** what VB6's own Make dialog writes to `ExeName32` and `Path32`, which is reasoned to keep the folder
in `Path32`; and an `ExeName32` holding a path for an ActiveX DLL, which registers where it's built.

### What names the program, and a copy of the project file beside it (2026-12-09, #6647, #749, SP6)

**The question.** #749 has Make with VB6 build a copy of the project file, written beside the developer's, when something
is unsaved. The copy is named `.hexide-vb6build-<guid>.vbp` and hidden, and it names each unsaved member in a hidden
folder of the same name. Does `/make` accept those names, which name does the program get, and how does the log print an
error in a member in that folder?

**The probe.**
- **The projects:** a Standard EXE, `P.vbp` with `Name="Pnm"` and no `ExeName32`, holding `Module1.bas` and
  `Module2.bas`, with `Startup="Sub Main"`. The copy, `.hexide-vb6build-0123456789abcdef0123456789abcdef.vbp`, was
  `P.vbp` with `Module2`'s line naming `.hexide-vb6build-0123456789abcdef0123456789abcdef\Module2.bas`. Both the copy and
  that folder were hidden. An ActiveX DLL, `Q.vbp` with `Name="Qnm"`, no `ExeName32`, one `MultiUse` class and
  `Startup="(None)"`.
- **The runs:** in an oracle clone of the Win10 guest (Win10-D, VB6 6.00.9782), in session 0 through PowerShell Direct,
  as `/make "<project>" /out "<log>"`, adding `/outdir "<folder>"` where a row says so. vb6.exe's working folder was an
  empty folder elsewhere. p-code.
- **What was compared:** every file under the probe's root was hashed before and after each build.

| Project file and command line | `/make` | The log | What the build wrote |
|---|---|---|---|
| `P.vbp`, in place | succeeded | `Build of 'P.exe' succeeded.` | **`P.exe`**, not `Pnm.exe` |
| the copy, `/outdir` a hidden-named folder beside it | succeeded | **no log file at all** | `.hexide-vb6build-<guid>.exe` in the `/outdir` folder |
| the copy, in place | succeeded | `Build of '.hexide-vb6build-<guid>.exe' succeeded.` | **`.hexide-vb6build-<guid>.exe`** beside it |
| the copy, `Module2` in its folder holding `x = 1` under `Option Explicit`, `/outdir` | failed | `Compile Error in File 'C:\p749\proj\.hexide-vb6build-<guid>\Module2.bas', Line 2 : Variable not defined` | nothing |
| the same, with the copy's line spelling the folder in capitals and the file as `module2.BAS` | failed | `Compile Error in File 'C:\p749\proj\.HEXIDE-VB6BUILD-<GUID>\module2.BAS', Line 2 : ...` | nothing |
| `Q.vbp`, ActiveX DLL, in place | succeeded | `Build of 'Q.dll' succeeded.` | **`Q.dll`**, `Q.exp` and `Q.lib` |

In the table, `<guid>` stands for the 32 digits in the names above. The DLL was unregistered afterwards with `regsvr32 /u`,
and its ProgID was then gone.

**What it shows:**
- **With no `ExeName32`, the program is named after the project file, not `Name`:** `P.vbp` gave `P.exe`, and `Q.vbp`
  gave `Q.dll`. The extension follows the project's type. This overturns the `m3b.exe` row above, whose project file isn't
  recorded. HexIDE expected `<Name>.exe` (#6647).
- **A leading dot and the hidden attribute stop nothing.** `/make` builds a hidden `.hexide-…vbp`, and reads a member from a
  hidden folder whose name starts with a dot.
- **The log prints a member's path as the project file spells it,** joined to the project file's folder as the command
  line gave it: capitals where the line has them, and the long name. The folder's short name, `HEXIDE~1`, wasn't printed.
- **A build that succeeds under `/outdir` can leave no log.** The same copy in place wrote one. Why isn't known.

**Not measured:** an ActiveX EXE's or an ActiveX control's extension with no `ExeName32`; whether VB6's Save Project As
keeps `Name`; and whether any setting makes `/make` write back into a copy it was given, as `AutoIncrementVer=1` writes
back into the project file. The extensions, and five settings that don't write back, were measured on 2026-12-12,
[below](#which-settings-make-make-write-the-project-file-back-and-an-activex-exes-and-a-controls-extension-2026-12-12-6680-6654-sp6).

### Whether a rebuild of the same source changes the program's bytes (2026-12-10, #6666, SP6)

**The question.** #6666 makes HexIDE's Run with VB6 start the program only if the build changed it, judged by its bytes. If
`/make` gave the same bytes for the same source, every Run after the first would then refuse. Does it?

**The probe.**
- **The project:** a Standard EXE, `P.vbp`, holding one module with an empty `Sub Main`, with `Startup="Sub Main"`, built
  once with `CompilationType=0` (native) and once with `CompilationType=-1` (p-code).
- **The runs:** Win10-D (VB6 6.00.9782), in session 0 through PowerShell Direct. Three builds of each, about 2 s apart:
  two in place, as `/make "<project>" /out "<log>"`, then one adding `/outdir` to an empty folder. vb6.exe's working
  folder was an empty folder elsewhere. Each program was hashed with SHA-256, and its PE header's `TimeDateStamp` read.

| Build | Native: PE stamp | Native: same bytes as build 1 | p-code: PE stamp | p-code: same bytes as build 1 |
|---|---|---|---|---|
| 1, in place | `6B19F70F` | - | `6B19F719` | - |
| 2, in place | `6B19F713` | no | `6B19F71C` | no |
| 3, `/outdir` | `6B19F716` | no | `6B19F71F` | no |

**What it shows:**
- **A rebuild of the same source gives different bytes,** native and p-code, in place and under `/outdir`. So Run after
  Run still starts the program, under #6666's rule.
- **The PE header's time stamp moved with each build,** 3 to 4 s apart, as far apart as the builds were. That fits it being
  the build's time, which would also account for the different bytes. No byte-by-byte comparison was made, so whether
  anything else differs isn't known.

**Not measured:** two builds within one second, which this reading suggests could give the same bytes. Each build here
took about 3 s.

### Copies HexIDE wrote, built by real `vb6.exe` (2026-12-09, #749, SP6)

**The probe.** HexIDE's draft for #749 had a stand-in compiler capture each copy it wrote, hidden files included, so real
`vb6.exe` could build it with the arguments HexIDE passed, in the same guest as above (Win10-D, VB6 6.00.9782):
- a Standard EXE with an unsaved form, holding a picture in its `.frx`, and a module never saved, under `/outdir`:
  `Build of 'Project1.exe' succeeded.`, and only `Project1.exe` was added;
- an ActiveX DLL, `Q.vbp` with `Name="Qnm"` and no `ExeName32`, in place: `Build of 'Q.dll' succeeded.`, adding `Q.dll`,
  `Q.exp` and `Q.lib`.

Once the copies were removed, nothing named after them was left in either folder. **This `/outdir` build did write its
log,** where the copy above, built under `/outdir` into a dot-named folder, wrote none. This folder's name had a leading
dot too. Why the two differ isn't known.

### Which settings make `/make` write the project file back, and an ActiveX EXE's and a control's extension (2026-12-12, #6680, #6654, SP6)

**The question.** #749's copy of unsaved work (draft PR #6670) has `vb6.exe` build a copy of the project file. If a setting
made `/make` write the project file back, the write would land in the copy, which is removed after the build, and be lost.
`AutoIncrementVer=1` is the one such setting measured so far ([above](#where-make-puts-its-output-path32-outdir-a-failed-build-and-an-activex-dlls-registration-2026-11-18-4538-2503-sp6)).
Are there others (#6680)? And with no `ExeName32`, what extension do an ActiveX EXE and an ActiveX control get (#6654)?

**The probe.**
- **The projects,** each `Q.vbp` with `Name="Q"` and no `IconForm`:
  - a Standard EXE with `Startup="Sub Main"` and no `ExeName32` or `Path32`, which are among the defaults
    `AutoIncrementVer=1` adds when it writes back;
  - an ActiveX EXE (`Type=OleExe`, one `MultiUse` class) and an ActiveX control (`Type=Control`, one empty UserControl),
    both with no `ExeName32`;
  - an ActiveX DLL with `ExeName32="Q.dll"` and one `MultiUse` class. It was built once and copied to `ref\Q.dll`. Then it
    was built with `CompatibleMode="1"` (project compatibility) and with `CompatibleMode="2"` (binary compatibility), each
    with `CompatibleEXE32="ref\Q.dll"`. The class was unchanged, so compatibility held.
- **The runs:** in Win10-B, another oracle clone of the same guest, in session 0 through PowerShell Direct, as
  `/make "<project>" /out "<log>"`. Each project was built in place, and again under `/outdir` with a new folder, as native
  code and then as p-code. vb6.exe's working folder was an empty folder elsewhere.
- **What was compared:** the project file's hash before and after each build. Each `/outdir` build started from the
  project file's original lines.
- **Afterwards:** each DLL and OCX was unregistered with `regsvr32 /u`, and each EXE was run with `/unregserver`.

| Project | `/make`, in place and under `/outdir` | The log | What the build wrote | The project file |
|---|---|---|---|---|
| Standard EXE, no `ExeName32` or `Path32` | succeeded | `Build of 'Q.exe' succeeded.` | `Q.exe` | unchanged |
| ActiveX EXE, no `ExeName32` | succeeded | `Build of 'Q.exe' succeeded.` | **`Q.exe`** | unchanged |
| ActiveX control, no `ExeName32` | succeeded | `Build of 'Q.ocx' succeeded.` | **`Q.ocx`**, `Q.exp` and `Q.lib` | unchanged |
| ActiveX DLL, the reference build, in place | succeeded | `Build of 'Q.dll' succeeded.` | `Q.dll`, `Q.exp` and `Q.lib` | unchanged |
| ActiveX DLL, `CompatibleMode="1"` | succeeded | `Build of 'Q.dll' succeeded.` | under `/outdir`, `Q.dll`, `Q.exp` and `Q.lib`; in place, over the reference build's files | unchanged |
| ActiveX DLL, `CompatibleMode="2"` | succeeded | `Build of 'Q.dll' succeeded.` | the same | unchanged |

Native code and p-code gave the same rows.

**What it shows:**
- **None of these makes `/make` write the project file back,** in place or under `/outdir`. That covers binary and project
  compatibility, an ActiveX EXE, an ActiveX control, and a project missing the lines `AutoIncrementVer=1` adds. So far,
  `AutoIncrementVer=1` is the only setting measured to write back.
- **With no `ExeName32`, an ActiveX EXE's program is `.exe` and an ActiveX control's is `.ocx`.** A control's build also
  writes an `.exp` and a `.lib`, as a DLL's does. Here `Name` and the project file's name were both `Q`, so these rows show
  the extension only. [Above](#what-names-the-program-and-a-copy-of-the-project-file-beside-it-2026-12-09-6647-749-sp6), the name follows the project file.

**Not measured:**
- a build that breaks binary compatibility, where VB6 has to decide what to do about the broken interface;
- other settings: this probe tried the five candidates #6680 named, not every line a project file can hold;
- where an ActiveX EXE or a control registers. Registration wasn't read here, only removed.

### A program or a module named after a Windows device (2026-12-22, #5629, SP6)

**The question.** `NUL`, `CON`, `COM1` and the like are devices. What does `/make` do when `ExeName32` names one with an
extension, or when a module's `VB_Name` is one?

**The probe.**
- **The projects:** six Standard EXE projects, each a folder of its own with one module, `m.bas`, holding an empty
  `Sub Main`, and `Startup="Sub Main"`.
- **The runs:** in the Win10 guest (Windows 10.0.19044, VB6 6.00.9782), in session 0 through PowerShell Direct, as
  `/make "<project>.vbp" /out "<log>"`, as native code (`CompilationType=0`) and as p-code (`CompilationType=-1`).
- **What was compared:** the exit code, the log, and each project's folder before and after.

| `ExeName32` | The module's name | Native code | p-code |
|---|---|---|---|
| `plain.exe` | `Module1` | succeeded, `plain.exe` written | the same |
| `NUL.exe` | `Module1` | **failed**, exit 1, nothing written: "fatal error C1083: Cannot open compiler generated file: '\\.\m.OBJ'" | **failed**, exit 1, nothing written: "File not found" |
| `CON.exe` | `Module1` | the same failure | the same failure |
| `COM1.exe` | `Module1` | the same failure | the same failure |
| `plain.exe` | `CON` | succeeded, `plain.exe` written | the same |
| `plain.exe` | `NUL` | succeeded, `plain.exe` written | the same |

**How Windows reads such a name,** with `<folder>` an ordinary folder. The full path is .NET Framework's
`Path.GetFullPath`, and on build 26100 .NET 11's gave the same:

| Name | Windows 10.0.19044 | Windows 10.0.26100 |
|---|---|---|
| `<folder>\NUL` | the device, `\\.\NUL` | the device, `\\.\NUL` |
| `<folder>\NUL.bas`, `\NUL.exe` | **the device**; a write succeeds and makes no file | **an ordinary file** in the folder |
| `<folder>\NUL .bas` | the device; a write makes no file | an ordinary file |
| `<folder>\CON.frm`, `\AUX.bas`, `\PRN.bas`, `\COM1.frm`, `\LPT1.bas`, `\CONOUT$.bas` | the device (the path only; not written) | a path in the folder (not written) |
| `<folder>\COM0.bas` | an ordinary file | not asked |

**What it shows:**
- **VB6 can't make a program whose file name is a device's.** It fails without saying why. The native build's object file
  takes the program's folder, which Windows gives as `\\.\`.
- **A module's name may be a device's,** since `/make` never names a file after it.

**HexIDE:** it refuses such an `ExeName32` before it builds, on every host. Its own Make packages each member in a file
named after the member, so a module named `CON` goes in as `_CON.bas`.

**Not measured:** a form so named; what VB6's IDE does when asked to save a new module named `CON`; `/make` on Windows 11,
where `NUL.exe` could be an ordinary file.
