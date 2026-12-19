# Design

## Context

Read at `cf9e7bf42`.

**How `Printer` is handled today:**
- `Printer` and `Printers` are refused when read, untrappably, as "a VB6 built-in object that HexIDE does not implement
  yet" (`IDE/HexIDE.Runtime/Interpreter/VbIntrinsicNames.cs:56-69`, #871). A declared name still wins.
- `Screen` and `Forms` are seeded as program-global library objects (`BasicInterpreter.cs:1450-1463`). `Printer` and
  `Printers` would be seeded the same way.
- The type library already lists `Printer` as a coclass (`Interpreter/Data/vb6-inbox-types.json:170`) and
  `PrinterObjectConstants` as an enum (`vb6-inbox-constants.json:912`).
- VB6's printer errors are declared: 482 to 484 and 486 (`Interpreter/Exceptions.cs:216-220`). Nothing raises them.
- `CommonDialog.ShowPrinter` runs a managed dialog for Flags 0. Nothing prints (#2299, #4148), and the IDE answers it
  through `IProgramHost.PrintDialog` (`IDE/HexIDE.Core/IDE/IProgramHost.cs:24`).

**What it would draw on:**
- **#988's drawing state is a screen-pixel buffer** owned by a control and its canvas
  (`AvaloniaInterop/RuntimeDrawing.cs:19-80`). It refuses DrawWidth above 1 and any DrawStyle but 0 until measured
  (`:222-240`).
- **#990's scale rules** (`AvaloniaInterop/RuntimeScale.cs`) are keyed to a control too.
- **A form's `Print`, `TextWidth` and `TextHeight` don't exist** (#989), and nor does `PaintPicture` (#992).

**Already measured:**
- `TypeName(Printer)` is "Printer" (`docs/vb6-fidelity-oracle/an-object-used-as-a-value.md`, "The in-box objects").
- The oracle guest's default printer is Microsoft Print to PDF (`in-box-controls-the-commondialog.md`, "The probes").
  So the rows below can be measured on that driver without installing anything.

**What other changes settle, and this one relies on:**
- **#45, round 2's rule** ([the comment](https://github.com/hexide-io/HexIDE/issues/45#issuecomment-7708651812)). A face
  is handed to Skia's PDF document only if all four of these hold:
  - its `fsType` permits embedding and allows subsetting;
  - it's static;
  - every face in its file passes;
  - it isn't a synthetic face.

  The supervisor's review moves the rule and the page-at-a-time PDF writer into a new `HexIDE.Pdf` assembly. The IDE and
  the runtime both reference it, and the fallback list is the caller's argument (the supervisor, 2026-12-14).
- **#7000:** a program runs in a runner process. The IDE treats the runner as untrusted. Events cross as `hexide/`
  messages, as `hexide/shellLaunched` does.

## Goals / Non-Goals

**Goals:**
- `Printer` and `Printers` read and set as VB6 does, for every value measured.
- `Print`, `NewPage`, `EndDoc` and `KillDoc` produce a PDF of what the program drew, at the measured page metrics.
- `TextWidth` and `TextHeight` on the Printer give VB6's values for the face the program asked for.
- The person always learns where a document went, and which faces were substituted.

**Non-Goals:**
- **Real printers.** They come later, through #45's platform paths. `Printers` then lists the host's printers beside the
  PDF device.
- **`Printer.hDC`.** It needs `Declare` calls (#6383) and a real printer's device context.
- **Copies, duplex and paper trays** applied to the output. A PDF holds one copy. The person chooses the rest when they
  print it.
- **An MDI form's `Print`.** That's #989's, and unmeasured.

## Decisions

### 1. One device, the PDF printer (its name settled at review; a divergence)

- **`Printers` holds one printer, and `Printer` is it.**
  - `Printers.Count` is 1, `Printers(0)` is that printer, and `For Each` visits it.
  - `Set Printer = Printers(0)` is accepted.
- **Its identity is HexIDE's own.**
  - `DeviceName` is `PDF`: fixed ASCII, never localized, and naming no product, so a white-labelled build needs no
    change (#2042).
  - `Port` is `PDF:`.
  - `DriverName` is the value row 1 measures for Microsoft Print to PDF if it's the same for every printer row 12
    installs, and `PDF` if it isn't.
  - A program comparing `DeviceName` against a printer it expects then sees it missing, as on a computer without that
    printer.
- **Its metrics are Microsoft Print to PDF's, as measured** (row 1):
  - the page and printable area, the offsets, `TwipsPerPixelX` and `TwipsPerPixelY`;
  - the default font, colours and pen.

  So a program lays out as it would printing to PDF on Windows. Each is "to measure" until row 1 gives it.
- **Paper:** A4 where the host's region is metric (`RegionInfo.CurrentRegion.IsMetric`), Letter elsewhere. That's
  HexIDE's choice: VB6 takes the driver's default, which no PDF device has. `PaperSize` reports which.
- **Settings follow Microsoft Print to PDF as measured** ([#7107](https://github.com/hexide-io/HexIDE/issues/7107),
  [oracle PR #7299](https://github.com/hexide-io/HexIDE/pull/7299)). `Orientation` and `PaperSize` set the next
  page's dimensions. Accepted `PrintQuality`, `ColorMode` and `Zoom` writes leave their measured reads at 600, 2 and 0.
  Storing those values would report settings the page does not follow. The PCL6 class driver, for example, actually
  changed resolution on a `PrintQuality` write.
  - The PDF device stores `Copies` from 1 to 999, as the measured PS and PCL6 class drivers do. This lets
    programs written for those printers run even though the PDF driver raises 380 above 1.
  - The PDF device also stores `Duplex` from 1 to 3 and `PaperBin` from 1 to 11 and 14, using VB6's documented
    `vbPRDP*` and `vbPRBN*` constants. These ranges are reasoned. Every measured driver read 0 after accepting
    `Duplex = 1`, refused 2 and 3, and refused every tested bin. A sitting with a duplex-capable driver would help
    settle these choices.
  - Task 3.6's notice names `Copies` above 1, `Duplex` and `PaperBin`, which the PDF output cannot apply.
  - `TrackDefault` follows the measured same-printer resets at idle. Turning it on with a document open is
    refused naming #7107, since the measured VB6 call crashed.
- **The divergence is recorded** in the spec and in `docs/MISSING_FEATURES.md`'s Printer row, when slice 1 lands.

### 2. Where `EndDoc` writes (folder settled at review; the rest Proposed, with security review)

- **The folder, not a prompt** (the supervisor, 2026-12-14). A VB6 program prints with no dialog, and a modal prompt
  would change its focus and event order.
  - The printed-documents folder defaults to `Printouts` in the user's documents folder
    (`Environment.SpecialFolder.MyDocuments`). It's created on first use, and the name is fixed, not localized.
  - In F5, the IDE resolves the folder from its Options and passes it in the run request, a new row in #7000's
    decision 6 table.
  - In the IDE's own process, the in-process engine reads the folder through a new `IProgramHost` operation.
  - A made program, and `HexIDE.Standalone` run directly, use the default.
- **The file's name:**
  - The pattern is `<title> <yyyy-MM-dd HH-mm-ss>.pdf`, in local time at `EndDoc`.
  - `<title>` is `App.Title` reduced to ASCII letters, digits, space, `-` and `_`, cut to 40 characters and trimmed, or
    `Document` if nothing is left.
  - No other text the program controls reaches the name. The timestamp always follows the title, so the name is never a
    bare reserved device name such as `PRN`.
- **Never overwritten, never half-written** (revised 2026-12-17 for slice 2b's security review):
  - Slice 2a keeps a document's pages in memory until `EndDoc`. So `KillDoc`, a refused output and a run that stops
    mid-document leave nothing on disk.
  - **The temporary file:** at `EndDoc` the PDF is written to a temporary file in the printed-documents folder itself.
    It's created with `FileMode.CreateNew` under a random name that can never match the pattern,
    `~hexide-print-<random>.tmp`.
  - **The rename:** the temporary file is then renamed to the finished name with a rename that never replaces anything
    already there, a link included. While a name is taken, ` (2)`, ` (3)` and so on are added, up to ` (999)`; past
    that, the output is refused naming #7107.
    - On Windows that's a move without `MOVEFILE_REPLACE_EXISTING`.
    - On Linux and macOS, `rename` would replace, so the implementation uses a call that fails when the name exists:
      `renameat2` with `RENAME_NOREPLACE`, `renamex_np` with `RENAME_EXCL`, or `link` then `unlink`.
    - **There is never a plain-rename fallback** (the supervisor, 2026-12-17). Where none of the three works on the
      folder's filesystem (FAT, and some SMB and NFS mounts), the output is refused naming #7107.
  - **Why the folder and not the system's temporary folder,** which the reviewed text used:
    - The rename stays on one volume, so it's atomic.
    - The documents folder is often on another drive or a synced folder, where a move between volumes is a copy that
      can leave half a file under the finished name.
    - A run killed mid-write leaves only a `.tmp` file, never a finished name.
- **When nothing reaches the paper** (rows 6 to 8, measured):
  - An `EndDoc` with nothing drawn writes nothing, and so does `KillDoc`.
  - A run that ends with a document open, through `End`, Sub Main returning or the last form unloading, writes it as
    `EndDoc` would. The IDE's Stop wasn't measured, and does the same until it is.
- **The default folder:** if `Printouts` already exists as a link, the runtime refuses to write there, naming #7107,
  rather than follow it. A folder the person chose in Options is used as they chose it, on this computer's own drives
  (below).
- **A link is a name-surrogate reparse point** on Windows: a symbolic link, a junction or any other tag with the
  name-surrogate bit, which names another place (the supervisor, 2026-12-17). A cloud placeholder, a deduplicated file
  or any other reparse point holds its own content and is the file or folder itself. Refusing those would stop printing
  wherever the Documents folder syncs, as OneDrive's does. Elsewhere a link is a symbolic link.
  - **One rule, in Core's public `HexIDE.IO.Links`,** which the runtime's default folder and the IDE's check both ask.
    The runtime is the Basic provider, which Core grants no internals (#6415), so the rule is a public, read-only member
    rather than a friend grant (the supervisor, 2026-12-17).
  - **A name ending in a separator** is read without it. Off Windows such a name names what a link leads to, and
    `O_NOFOLLOW` doesn't stop it (measured on Linux and macOS, 2026-12-17).
- **The security points**, for the supervisor's review:
  - A name from the program reaches a path only through the allowlist above.
  - The runner reports a file **name**, never a path (decision 3).
  - The runtime takes no folder from the program.
  - The runtime never replaces or deletes a file it didn't create. The temporary file's `CreateNew` follows no link
    and opens nothing already there.

### 3. How the person learns (Proposed)

- **F5 in the runner:**
  - The runner sends `hexide/documentPrinted` with the file's name, its page count, the copies asked for, and any
    substituted faces.
  - The IDE treats the event as untrusted. It accepts only one path segment, matching decision 2's pattern and ending
    `.pdf`, that exists as a regular file in the folder the IDE itself passed. A link is refused (the supervisor's
    review), in decision 2's sense of a link.
  - The IDE rebuilds the path from its own folder, never from the runner's text, and ignores a name that fails, logging
    it.
- **F5 in the IDE's own process:** the engine calls `IProgramHost.DocumentPrinted` with the same record, and the IDE
  applies the same check.
- **The check, made at the event and kept until Open** (revised 2026-12-17: lane C's point on slice 1, that a file
  checked at the event could be swapped before Open; the supervisor's review). The same steps apply to the runner's
  event, to the in-process call and to a made program's own window:
  1. **The name** must match decision 2's pattern exactly: one ASCII segment,
     `^[A-Za-z0-9 _-]{1,40} [0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}-[0-9]{2}-[0-9]{2}( \([0-9]{1,3}\))?\.pdf\z`.
     It ends with `\z`, not `$`, which would admit a trailing line break.
     Anything else is ignored and logged. The log quotes the received text escaped and cut to 100 characters, since it
     is untrusted and may hold line breaks.
  2. **The folder is fixed at the run's first `EndDoc`** (the supervisor, 2026-12-17). A run that never prints makes
     and holds nothing, and doesn't stop the Documents folder being renamed.
     - The IDE creates the folder if it's missing, and records its identity: on Windows, its file ID; on Linux and
       macOS, its device and inode.
     - The default folder is refused if it's a link: one put at `Printouts` before the first `EndDoc` is refused then.
     - A folder the person chose in Options is used as they chose it, a link included. Its identity is read at the
       run's start, without making or holding it, and at the first `EndDoc` it must still be that folder, so a swap in
       between is refused. One that didn't exist at the start mustn't be a link at the first `EndDoc`.
     - **A chosen folder must be on this computer's own drives** (a tightening, the supervisor, 2026-12-17). Whether it
       is, is asked of its path alone, touching nothing, with `LocalPath.IsLocal`, the rule #5920 and #6001 set for
       projects: not a UNC path, a namespace path or a drive mapped to another computer. A folder that isn't local is
       refused at the first `EndDoc`, and nothing reads its identity at the run's start. Locality is asked again at the
       first `EndDoc`, before the profile check walks the path: a folder above the chosen one swapped for a symbolic link
       to a share since the start made that walk contact the share (measured, #7357). The walk follows links as text, so
       a link to a share is refused without being asked; Windows won't make a junction to a share at all. What remains is
       the instant between that check and the walk. The reason: reading an identity,
       or checking the profile folders below, touches the path, so a network folder that a hand-edited settings file
       named would contact that computer, and hand it the person's credentials, on every run, printing or not. A
       network folder with every contact deferred to the first `EndDoc` was considered and rejected, since that check
       would still reach what it judges. Loosening this for office shares is the maintainer's call.
     - **A chosen folder in HexIDE's profile folder is refused** at the first `EndDoc`, with the rule the automation
       server's file-dialog answers use (#6996, #7265). It moved, unchanged, out of the DEBUG-only `ScriptedFileDialogs`
       into `ProfileFolder`, so a shipped build enforces it. It follows links and short names, so it touches the path, and
       it's asked only of a local folder, only where a document is about to be written: never when the setting loads,
       Options opens or the folder is shown.
     - **The Options page** takes a folder the picker returns only if it's local, asked of the path alone, and shows the
       refusal beside the setting. It doesn't check the profile folders. That's asked where the folder is used, because a
       settings file can set the folder without the page.
     - On Windows the IDE holds the folder open from then on, without `FILE_SHARE_DELETE`, so it can't be renamed or
       replaced by a link. Measured on 2026-12-17: nor can a folder above it.
     - **On Linux and macOS the folder is pinned as a descriptor** (the supervisor, 2026-12-17). `O_NOFOLLOW` guards
       only a path's last segment, so a program could rename the folder mid-run and leave a link in its place. The IDE
       holds the folder as a directory descriptor opened with `O_DIRECTORY | O_NOFOLLOW` from the first `EndDoc`, and
       opens each file with `openat` relative to it, through `LibraryImport`.
  3. **The file is opened without following a link.** On Windows the IDE rebuilds the path from its own folder and
     opens it with `FILE_FLAG_OPEN_REPARSE_POINT`. On Linux and macOS it opens the name with `openat` and `O_NOFOLLOW`
     relative to the held folder. It's refused unless all of these hold:
     - it's a regular file, not a link;
     - it has one link (`nNumberOfLinks` or `st_nlink`);
     - its parent is the folder pinned at the first `EndDoc`.
  4. **On Windows, the handle is kept** with read sharing only, no `FILE_SHARE_WRITE` or `FILE_SHARE_DELETE`, until the
     entry leaves the notice.
     - While it's held, nothing can write, rename, delete or replace the file, so Open hands over exactly what was
       checked.
     - The cost: while the notice lists a document, it can't be deleted or renamed. Dismissing its entry releases it.
  5. **On Linux and macOS, a held descriptor can't stop a rename.** So the IDE records the file's device and inode, and
     at Open opens the name again with `openat` and `O_NOFOLLOW`, relative to the held folder, and compares them. It
     also compares the identity of the folder's path with the held descriptor, so a folder swapped for a link is
     caught. **A window remains** between those comparisons and the handler opening the path, and the program could
     swap the file or the folder in it.
  6. **Open hands the operating system the rebuilt path, whose last segment is the checked name ending `.pdf`** (the
     supervisor, 2026-12-17). It never hands over a resolved link target or text the program sent.
     - **On Windows and macOS** the handler is chosen by that name, so a swap can't change which handler runs.
     - **On Linux,** `xdg-open` may choose a handler by sniffing the file's content, so a swap inside point 5's window
       could change the handler there. That's part of the window point 5 states.
  7. **Open and Show in folder pass the rebuilt absolute path as an argument, never through a shell's command line.**
     Being absolute, it starts with the folder, so a name can never be read as an option.
     - Windows: `ShellExecuteEx` with the `open` verb, and `SHOpenFolderAndSelectItems`.
     - Linux: `xdg-open`, started with an argument list.
     - macOS: `open`, and `open -R` to show the file in its folder, both started with an argument list.
  8. **Limits:** a run lists at most 1,000 documents, and later events are counted and logged. A name already listed
     is ignored.
- **The IDE's notice:**
  - It's non-modal and lists the run's printed documents, each with Open and Show in folder, until dismissed. Its strings
    are new localized keys, in every shipped pack.
  - Open passes the path the IDE rebuilt, and nothing the runner sent, to the operating system's handler.
  - The notice never takes activation, so a running form gets no `Deactivate` from it.
  - The status bar names the latest file.
  - **It's a bar inside the IDE's main window, above the status bar** (the supervisor, 2026-12-17). No window or dock pane
    in the IDE opens without taking activation, and a bar in the window the IDE already has activates nothing, in
    single-view and desktop mode alike. It matches the code and form views' banners. Its buttons are in the window's tab
    order, and each has an automation id.
  - **The folder is held from the run's first `EndDoc`** until the next run prints, or until every entry is dismissed
    once the run has ended. A second ask in the same run gets the same folder, so an engine that asks again can't make
    the IDE let go of what it holds. A report with no folder held is ignored and logged.
  - **A refused folder is shown in the bar.** The host can only answer no folder, so the program's own error doesn't
    say why.
- **Automation:** an automation client must be able to read the same list. hexide-mcp decides which tool reports it
  (open question 1).
- **A made program** (settled at review): shows a small window once per `EndDoc` that doesn't take activation, with the
  same content, Open and Show in folder.
  - VB6 shows nothing, so this is a divergence, recorded as one. It's the only way someone running a made program learns
    the file exists.
- **Headless `HexIDE.Standalone`:** writes one line naming the file to standard error, and shows nothing.
- **Neither needs the IDE's check, so neither gets a Core grant** (the supervisor, 2026-12-17). `HexIDE.Standalone` is a
  provider, like `HexIDE.Runtime`, and Core grants a provider no internals (#6415). The check exists because the IDE takes
  a name from an engine it doesn't trust. A made program writes the PDF in its own process and shows the file it wrote
  itself, so nothing untrusted stands between the writer and Open. Its window opens the path its own writer produced,
  whose last segment is the same checked `.pdf` name, started with an argument list as in step 7.

### 4. The font rule at run time (Proposed)

- **One rule.** The Printer asks `HexIDE.Pdf` whether a face may be embedded. There is no other check.
- **When it runs:**
  - when the Printer's face changes, through `FontName`, `Font`, `Set Printer.Font = ` or a style that picks another face;
  - at the first output for the default font.

  So `TextWidth` and the drawn text are settled together, before anything is measured.
- **The fallback list is the runtime's,** in one place with a comment:
  - first, the face a form's font mapping substitutes for that name on this host;
  - then the host's usual proportional faces.

  Each is checked with the same rule.
- **The program sees the face it asked for:**
  - `FontName` reads back as a form's does: row 11 measures what VB6 gives for a face the printer lacks.
  - `TextWidth`, `TextHeight` and `Print`'s advance are measured with the requested face. Measuring isn't embedding, and
    the face is on the host.
  - In the PDF, each text run is drawn with the substitute, scaled across to the requested face's measured width. So
    positions are VB6's and no glyph overlaps.
- **The notice names each substitution:** the requested face, the face used, and the rule that failed.
- **When no face passes,** the run stops at that output with a refusal naming the face, the rule and #7107. It never
  writes a PDF with a failing face, and never raises a VB6 error a program could trap and treat as printed.

### 5. One text engine with #989 (Proposed)

- **`Print`'s list layout is written once:** items, `;`, `,` zones, `Spc`, `Tab`, a blank `Print`, and the advance of
  `CurrentX` and `CurrentY`. Measuring and drawing sit behind a small device interface with two devices:
  - the screen device, for a form and a PictureBox;
  - the page device, for the Printer.
- **`TextWidth` and `TextHeight`** are the engine's measurement, at the device's resolution.
- **Order: slice 2a builds the engine with the page device first.** #989 adds the screen device using the same layout.
  On 2026-12-14 hexide-res counted, over its corpus, by a static scan:
  - `Print` on a form or a PictureBox in 1,101 projects, and on `Printer` in 338, 70 of them both;
  - `TextWidth` or `TextHeight` on a form or a PictureBox in 687 projects, and on `Printer` in 81, 20 of them both.
- **At the page's bottom,** `Print` does what row 4 measures: a new page or text off the page. Until then, a line that
  would start below the printable area is refused, naming #7107.

### 6. One drawing state with #988 (rows 16 and 17 measured)

Rows 16 and 17, and the rest of what this section needs, were measured in the Printer's fifth sitting (oracle PR #7328).

- **#988's state is split from its rasteriser:**
  - the state is the pen, fill, `CurrentX` and `CurrentY`, whole-twip quantising, and validation;
  - the rasteriser is the screen-pixel buffer.

  The state moves to a class keyed by an owner object rather than a `Control`, and `RuntimeScale` likewise, so the
  Printer can own one. Each owner gives its own client size and pixel size. The Printer's are its page in whole twips,
  11906 by 16838 on A4, and a 2.4-twip pixel: at `ScaleMode = 3` VB6 read 4960.833 by 7015.833.
- **The page backend draws `Line`, `Circle` and `PSet` as PDF paths, as the fifth sitting measured:**
  - **Where:** a coordinate goes to whole twips, then to the nearest device pixel, and both ends are drawn.
  - **The pen:** from `DrawWidth = 2` up, `DrawWidth` device pixels wide. At `DrawWidth = 1` it's 0.5/96 inch. Caps
    and joins are round, except that a box above `DrawWidth = 1` has mitred joins.
  - **`DrawStyle`:** 1 to 4 are the measured dash arrays at `DrawWidth = 1`, and solid above it. 5 draws nothing and
    sets `DrawWidth` to 1. 6 draws a box inside its bounds, by half the pen, at `DrawWidth = 10`, and as 0 at 1. Other
    widths, and a box no wider than the pen, weren't measured.
  - **Fills:** `BF`, and `B` with `FillStyle = 0`, fill from one device pixel inside the first corner to the second. A
    filled circle is one path, filled and stroked.
  - **Circles:** four Bézier curves filling a box of whole device pixels, with arcs, pies, aspects and radius 0 as
    measured.
  - **`DrawMode` 6 and 7** put the same strokes in the PDF as 13.
- **Colour matches VB6, not its documentation** (the supervisor, 2026-12-17).
  - **What VB6 does:** `Line`, `Circle` and a `PSet` above `DrawWidth = 1` draw black whatever `ForeColor` is, when
    given no colour argument. A box, `BF`, a one-pixel `PSet` and text use `ForeColor`. It did this on both drivers
    measured, so it's VB6's own behaviour.
  - **VB6's documentation** says an omitted colour uses `ForeColor`, and on the printer it doesn't.
  - **Two rules meet here:** the Fidelity Principle's "VB6's intended behaviour, not its bugs", and the 2026-12-08 rule
    that how a running program behaves stays VB6's. The later, more specific rule governs. A printed page is the
    program's output, and a report's author designed around what VB6 printed.
- **Still refused, naming #7107, until measured:**
  - `FillStyle` 2 to 7, whose image patterns weren't decoded;
  - `DrawMode` values other than 6, 7 and 13;
  - a `PSet` with a colour argument;
  - a filled circle above `DrawWidth = 1`;
  - `DrawStyle` 1, 3 and 4 on a circle.

  `Cls` and `Point` aren't Printer members. Through an Object, each raises 438.

### 7. The rest of the surface (Proposed; later slices)

- **`Set Printer =`:**
  - Assigning `Printers(0)` delivers any open document as `EndDoc` does, then restores the device settings and
    clears `TrackDefault`. Idle selection keeps the font and position, as measured in row 12 and
    [oracle PR #7299](https://github.com/hexide-io/HexIDE/pull/7299).
  - `Set Printer = Nothing` raises 91. A different object type, or assigning `Printer` to itself while idle,
    raises 13. Assigning `Printer` to itself with a document open is unmeasured and refused naming #7107.
- **`PaintPicture`** comes with #992's picture objects.
- **`PrintForm`:**
  - It draws the form's client area as the runner composes it for `take_snapshot`, at the place and scale row 14
    measures.
  - Whether it joins an open document or makes its own is row 14's too.
- **`ShowPrinter`:**
  - The managed dialog lists the PDF device.
  - With `PrinterDefault` True, VB6's default, the Printer's settings change as row 15 measures. Part of #4148.
- **`hDC`:** a read is refused, naming #6383. A PDF device never has one, and a real printer on Windows brings it after
  `Declare` calls run.

### 8. Where the code lives (Proposed)

- **`HexIDE.Runtime/Printing/`:**
  - `VbPrinter`, the object, an `ICSharpProxy` seeded beside `Screen`, with `VbPrinters`;
  - `PrintDocument`, the open document, writing a page at a time through `HexIDE.Pdf`;
  - the page device.
- **`HexIDE.Pdf`:** the embedding rule and the page writer, from #45's review. No printer code goes in it.
- **`IProgramHost`** gains `PrintedDocumentsFolder` and `DocumentPrinted(PrintedDocument)`. Its remarks ask for a new
  operation per new need, and the runner implements both over the channel.
- **Nothing is VB6-specific outside the runtime.** The IDE's notice shows a file the engine printed, whichever engine
  that is.

### 9. Oracle rows to measure first (Proposed)

Each is measured in VB6 SP6, in the IDE (p-code) and as a native EXE, with Microsoft Print to PDF as the default printer.
Positions are read back from the PDF it writes, with a self-written reader of the page's content stream. Rows 1 to 8, 11
and 13 gate slices 1 and 2.
1. **Every property's value before any output,** on Letter and on A4, set in the driver's preferences:
   - the scale: `ScaleMode`, `ScaleLeft`, `ScaleTop`, `ScaleWidth`, `ScaleHeight`, `Width`, `Height`, `TwipsPerPixelX`
     and `TwipsPerPixelY`;
   - the position and font: `CurrentX`, `CurrentY`, `Page`, and `Font`'s name, size, bold, italic and charset;
   - the pen and colours: `ForeColor`, `FillColor`, `FillStyle`, `DrawWidth`, `DrawStyle`, `DrawMode` and
     `FontTransparent`;
   - the paper and job: `Orientation`, `PaperSize`, `Copies`, `ColorMode`, `Duplex`, `PrintQuality`, `PaperBin`, `Zoom`
     and `TrackDefault`;
   - the device: `DeviceName`, `DriverName` and `Port`.
2. **Where the page's corners are:** `ScaleWidth` against `Width`, and where `PSet (0, 0)` and
   `PSet (ScaleWidth - 1, ScaleHeight - 1)` land on the PDF's page.
3. **`TextWidth` and `TextHeight` on the Printer against a form's,** for the same strings and faces:
   - the strings "W", "iiii" and "Hello, World";
   - the faces Arial at 8, 10 and 12 points, and Courier New at 10;
   - after `FontSize = 10.5`, the size each reads back.
4. **`Print`:**
   - `CurrentX` and `CurrentY` after text, `;`, `,`, a blank `Print`, `Spc` and `Tab`, and the zone width;
   - `Print` past the page's bottom: a new page, or text off the page.
5. **`NewPage`:** `Page`, `CurrentX` and `CurrentY` after, whether the font and colours are kept, and whether a
   `NewPage` on an empty page makes a blank page.
6. **`EndDoc`:**
   - with nothing drawn: is a file written, and does the save prompt appear?
   - the state after: `Page`, `CurrentX`, `CurrentY` and the font;
   - `Print` after `EndDoc` starting a new document.
7. **`KillDoc`:** after output and before any, and the state after.
8. **A program ending with a document open:** through `End`, through the last form unloading, and through the IDE's
   Stop.
9. **`Orientation` and `PaperSize` set mid-page and mid-document:** whether each applies from the next page, and any
   error.
10. **Values out of range** (`Orientation = 3`, `PaperSize = 999`, `Copies = 0`, `Duplex = 4`), and `Duplex`, `PaperBin`,
    `PrintQuality` and `ColorMode` on this driver: 380, 483, or accepted.
11. **A `FontName` the host lacks:** what it reads back, and what `TextWidth` measures.
12. **With Microsoft XPS Document Writer installed too:**
    - `Set Printer = Printers(i)`, and which settings carry over;
    - `Set Printer = Nothing`;
    - a `Set` while a document is open;
    - `DriverName` and `Port` for each printer.
13. **No printer installed,** on a VM snapshot with every printer removed:
    - `Printers.Count`;
    - reading `Printer.DeviceName`;
    - `Printer.Print` and `EndDoc`.

    For each, which of errors 482 to 486 is raised, and where.
14. **`PrintForm`:** where the image lands, its scale, and whether it ends an open document or makes its own.
15. **`ShowPrinter` with `PrinterDefault` True:** `Printer`'s `Orientation`, `Copies` and `DeviceName` after OK.
16. **`DrawWidth` on the printer:** the line's width in the PDF, at 1, 2 and 10.
17. **`Line` and `Circle` with DrawStyle 1 to 4,** and DrawMode 6 and 7 on the printer: the strokes the PDF holds.

## Risks / Trade-offs

- **A PDF device isn't a printer.** A program that checks for a named printer, or relies on a driver's quirks, behaves as
  on a computer without that printer. That's honest, and slice 1's tests pin it.
- **Fitting a substitute face across a measured width** distorts its glyphs a little. It keeps every position VB6's, and
  the notice says which face was used.
- **The notice is a divergence** in a made program. The review kept it, and it's recorded as one.
- **Text measurement depends on the host's fonts,** as a form's does. Rows 3 and 11 pin Windows. Linux and macOS
  measure the mapped face, as #989 will on screen.

## Migration

Slices, each leaving `main` releasable; `tasks.md` lists them.
1. **The object:** `Printer` and `Printers` seeded, the PDF device's properties with the measured defaults and
   validation, and `Set Printer = Printers(0)`. Output, graphics and `hDC` refused, naming #7107 or #6383.
2. **The document:**
   - `Print`, `NewPage`, `EndDoc`, `KillDoc`, `Font`, `TextWidth` and `TextHeight`;
   - the file, the notice and the font rule;
   - the text engine shared with #989.

   It waits for `HexIDE.Pdf`, and the supervisor's security review comes before merge.
3. **Graphics:** the split of #988's state, and `Line`, `Circle` and `PSet` on the page.
4. **`PaintPicture`,** with #992.
5. **`PrintForm`.**
6. **`ShowPrinter`'s printer list and `PrinterDefault`,** with #4148.

## Open questions

1. **For hexide-mcp:** which tool reports a run's printed documents, so an automation client can find the file without
   reading the IDE's window.
2. **Row 13's snapshot:** removing every printer from the oracle VM needs a snapshot of its own. That's asked of the
   sessions sharing the VM before the run.
