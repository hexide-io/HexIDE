## Which paths in a project VB6 opens, building it and opening it (2026-12-22, `/make` and IDE, SP6)

**The question.** A `.vbp`, a `.frm` and a `.ctl` name other files on many kinds of line. Which of those paths does VB6.EXE
open when it builds the project with `/make`, and which does its IDE open when the project is opened?

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, at 96 dpi, culture en-GB. Each project was a Standard EXE (an ActiveX DLL for `CompatibleEXE32`) with one local module and one
line of the kind being asked about, naming a file as `\\localhost\gen1222k\<kind>\named.<ext>`, on a share the guest
served to itself. Windows' "Detailed File Share" audit (event 5145) records every request a share gets, with the access
asked for, so a file whose attributes were only looked at shows as well as one that was read. The SMB client's caches were
set to 0 for the run. Nothing left the guest.
- **`/make`** ran in the console session, unelevated, as `VB6.EXE /make <project> /out <log>`, with `/outdir <folder>` but
  for the rows that say otherwise.
- **The IDE** opened each project in a fresh vb6.exe and showed the code window of the last item, with nothing saved or run.

**The method's controls:**

| Control | Seen |
|---|---|
| `Test-Path` on a file | an attribute query |
| reading a file | a read |
| `Test-Path` on a file that isn't there | an attribute query, naming it |
| ten seconds of nothing | nothing |
| `Module=`, a path VB6 must read | a read, both ways |
| a project that names nothing on the share | nothing, both ways |
| the second file in each folder, which no project named | nothing, in every case |

**What VB6 opened:**

| Line | `/make` | Opening the project in the IDE |
|---|---|---|
| `Module=`, `Class=`, `Form=`, `UserControl=`, `PropertyPage=` | **read** | **read** |
| `Designer=` | **read**, and the `.DCA` beside it | **read**, and the `.DCA` beside it |
| `RelatedDoc=` | **read** | **read** |
| `ResFile32=` | **read** | **read** |
| `Reference=`, a registered library | nothing | nothing |
| `Reference=`, a library no registry names | **read** | **read** |
| `Reference=*\A…`, another project | nothing | nothing |
| `Object=`, a registered library | nothing | nothing |
| `Object=`, a library no registry names | **read**, and the build failed | **read**, then "could not be loaded--Continue Loading Project?" |
| `CompatibleEXE32=` with `CompatibleMode="0"` | nothing | nothing |
| `CompatibleEXE32=` with `CompatibleMode="1"` or `"2"` | **read** | **read** |
| `Path32=`, without `/outdir` | **written**: the program, and an `.OBJ` for it and for each module, deleted again | nothing |
| `Path32=`, with `/outdir` | nothing | nothing |
| `ExeName32=` holding a full path, without `/outdir` | **written**, as `Path32=` | nothing |
| `HelpFile=` | nothing | nothing |
| `IconForm=` holding a path | nothing | nothing |
| a `.frm`'s `Picture = "<path>.frx":0000` | **read** | nothing until the form's designer opens, then **read** |
| an OLE container's `OleObjectBlob = "<path>.frx":0000` | **read** | the same |
| a `.frm`'s `Object = "{…}"; "<path>"`, registered or not | nothing | nothing, with the designer open too |

**Three more lines, with local paths out of the project's folder** (hexide-mcp, the same day, SP6): each file was moved to a folder
beside the project's, and a missing one is an error, with no fall back to a file of that name beside the source.

| Line | `/make` | Opening it in the IDE |
|---|---|---|
| a `.ctl`'s `Picture = "<path>.ctx":0000` | **read** | nothing until its designer opens, then **read** |
| a `.pag`'s `Picture = "<path>.pgx":0000` | **read** | the same |
| a group's `Project=` | **read** | **read** at once, and its members |

**What it shows:**
- **Every member, `Designer=`, `RelatedDoc=`, `ResFile32=` and `.frx` path is opened,** building or opening, but for the
  `.frx`, which the IDE leaves until it shows the form.
- **`RelatedDoc=` was the surprise:** the file is part of nothing VB6 builds, and `/make` reads it all the same.
- **A `Reference=` or `Object=` line's path is a fallback.** VB6 looks the library up by its id, and reads the path only when
  the registry doesn't know the id. (discriminating: the same kind of line, registered and not)
- **A `.frm`'s own `Object` line names no file VB6 opens.** A form with a control from an unregistered library, with that
  library only on the form's line, loaded with "Class Own.Thing of control Thing1 was not a loaded control class", and its
  path wasn't asked for. The `.vbp`'s `Object=` line is the one that counts.
- **`/outdir` keeps `Path32=` out of a build altogether.**
- **`CompatibleMode="0"` leaves `CompatibleEXE32=` unread,** though the line is still there.

**Not measured:**
- a `Reference=` or `Object=` whose id is registered but whose registered file is missing;
- `UserDocument=`;
- whether the IDE reads more when a project is saved, run, or its Components or References dialog is opened;
- a host that doesn't answer: how long VB6 waits, and whether it reports it;
- `ExeName32=` holding a path, with `/outdir`.

**HexIDE (#7806).** Make and Start with VB6 judge every line this page says `/make` opens, and any line HexIDE doesn't know, before VB6
starts. Code on another computer refuses the build. Anything else there is asked about in one question. A `Reference=` or
`Object=` path counts whether or not the library is registered, which asks more than VB6 needs. `Vb6BuildReads` holds the rules.
