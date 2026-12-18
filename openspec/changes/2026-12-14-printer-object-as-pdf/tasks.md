## 1. Review and measure

- [x] 1.1 The supervisor reviews this design, including decision 2 and 3's security points, before any slice is briefed.
      Reviewed 2026-12-14; slice 2's code gets its own security review.
- [ ] 1.2 Measure decision 9's rows on the oracle, in the IDE and as a native EXE, and record them in
      `docs/vb6-fidelity-oracle/` before the slice each one gates. Rows 1 to 8, 11 and 13 come first.
- [ ] 1.3 hexide-mcp names the tool that reports a run's printed documents (open question 1).

## 2. The object

- [x] 2.1 Seed `Printer` and `Printers` beside `Screen` and `Forms`, replacing #871's refusal for those two names.
      `TypeName(Printer)` is "Printer", as measured.
- [x] 2.2 The PDF device: `DeviceName` `PDF`, `Port` `PDF:`, and `DriverName` as decision 1 says. Row 1's defaults,
      with A4 or Letter by the host's region, and row 10's validation.
      Settings writes follow rows 9 and 10 and decision 1's PDF-device divergences. `EndDoc` and `KillDoc` restore
      the device settings. `TrackDefault = True` with a document open is refused.
- [x] 2.3 `Printers.Count`, `Printers(0)`, `For Each` and `Set Printer = Printers(0)`.
      Row 12's selection resets the device settings, clears `TrackDefault`, and delivers any open document.
      Nothing and a different object type raise the measured errors. With a document open, assigning `Printer`
      to itself is unmeasured and refused.
- [x] 2.4 Refusals naming #7107 for output and graphics, and naming #6383 for `hDC`. Tests for each.
      Empty EndDoc and KillDoc follow the measurements recorded in #7107.

## 3. The document (security review before merge)

- [x] 3.0 `HexIDE.Pdf` exists with #45's rule and the page writer, and `HexIDE.Runtime` references it.
- [x] 3.1 The text engine with #989: `Print`'s layout, `TextWidth` and `TextHeight`, the page device at the measured
      resolution, and rows 3 and 4. The page's bottom follows row 4. Slice 2a refuses font sizes not measured and output
      at a negative position. Font fallback remains task 3.4.
- [x] 3.2 `NewPage`, `EndDoc` and `KillDoc` as rows 5 to 7 measure. Slice 2a holds the pages in memory and hands them to
      an output interface at `EndDoc`, whose default refuses until 3.3 saves them. Selection of `Printers(0)`
      with a document open ends and delivers it as `EndDoc` does.
      A program ending with a document open follows row 8.
- [x] 3.3 The folder and the name: the default folder, the allowlist title, the temporary file created with `CreateNew`
      in the folder, and the rename that never replaces, with a number added. Tests for a hostile `App.Title`, a name
      already taken by a file and by a link, a default folder that is a link, a filesystem with no rename that refuses to
      replace (the output is refused), and `KillDoc` leaving no file.
      `FolderPrinterOutput` and `PrintedDocumentsFolder` do this, with `NoReplaceRename` for the rename. The run engine
      uses `FolderPrinterOutput` when its host offers a folder (3.5). `PrintedDocumentsFolder.Default` waits on 3.6.
- [ ] 3.4 The font rule at a face change, the runtime's fallback list in one place, text measured with the requested
      face and drawn fitted with the substitute, and the refusal when no face passes. A test reads the PDF's bytes and
      finds no restricted face in them.
- [ ] 3.5 `IProgramHost.PrintedDocumentsFolder` and `DocumentPrinted`. #7000's run request carries the folder, and its
      runner sends `hexide/documentPrinted`. The IDE checks the name and rebuilds the path itself. Tests: a name with a
      separator, a link (a name-surrogate reparse point) or another extension is ignored, and Open passes only the
      rebuilt path. The check follows decision 3's steps: the folder fixed at the first `EndDoc`, the file opened
      without following a link and held on Windows, and its identity compared again at Open elsewhere. Tests also for
      a hard link, a file swapped after the event, a folder swapped for a link mid-run off Windows, and Open and Show in
      folder started with an argument list.
      The check is done: `PrintedDocumentList`, `PinnedFolder` and `DocumentLauncher` in `HexIDE.Core/Printing`, with
      every test above, and a chosen folder's identity read at the run's start. Nothing calls it yet.
      `IProgramHost`'s two operations are in Core. The IDE's run engine asks its host for the folder once, at the run's
      first `EndDoc`, saves each document there with 3.3's writer, and reports it. A folder that isn't an absolute path
      counts as none. The IDE's own host offers no folder until 3.6, so its runs still refuse. The run request's folder
      and `hexide/documentPrinted` wait on #7000's runner.
- [ ] 3.6 The IDE's notice, its Options folder and its localized keys in every shipped pack. A made program's notice,
      and headless standard error. Both notices are checked live for taking no activation. Open is run live against
      the default PDF handler while the IDE holds the file with read sharing only, on a VM if the machine's own handler
      is in use (the supervisor, 2026-12-17). In three parts (the supervisor, 2026-12-17):
  - [x] 3.6a The IDE with the default folder: `PrintedDocumentsViewModel` answers the host's two operations, pinning
        `Printouts` once a run at its first `EndDoc` and checking each report with `PrintedDocumentList`. The bar above
        the status bar lists the run's documents with Open, Show in folder and Dismiss, and the status bar names the
        latest. Its keys are in every shipped pack. Tests: the view model's, and a run through the IDE's host from the
        writer to the bar, on Windows and Linux.
  - [x] 3.6b The folder chosen in Options, on Environment > General, with a folder picker that
        `answer_next_file_dialog` answers: one existing folder only, and a file picker now refuses a folder (agreed with
        hexide-mcp). A chosen folder must be local, asked of its path alone; then `Identify` at the run's start,
        `ProfileFolder.Refusal` and `PinChosen` at the first `EndDoc`. `ProfileFolder` is #6996's rule, moved out of the
        DEBUG-only dialog seam unchanged. Tests: the picker kinds, the moved rule's wording, a chosen folder used, refused
        off this computer's drives, in the profile folder, swapped after the start or a link that appeared, and used as a
        link chosen before the start; the page's Browse, cancel and Use default.
  - [ ] 3.6c A made program's window and the headless runner's line on standard error, with no Core grant (design
        decision 3).

## 4. Graphics

- [x] 4.1 Split #988's state from its rasteriser, and key it and `RuntimeScale` by an owner object. #988's tests pass
      unchanged.
- [x] 4.2 The Printer's scale and drawing members through 4.1's state and scale: `ScaleMode`, `Scale`, `ScaleLeft`,
      `ScaleTop`, `ScaleWidth` and `ScaleHeight` on the page, and `DrawWidth`, `DrawStyle`, `DrawMode`, `FillStyle` and
      `FillColor`, with the measured 380s and `DrawStyle = 5`'s reset of `DrawWidth`.
      `Print` with a non-zero `ScaleLeft` or negative `ScaleWidth`, and `ScaleMode` outside 0 to 7, are refused
      naming #7107 (oracle PR #7374).
- [ ] 4.3 `Line`, `Circle` and `PSet` on the page, as rows 16 and 17 measure and decision 6 says, with its colour rule,
      keeping its refusals for anything unmeasured.

## 5. The rest

- [ ] 5.1 `PaintPicture`, with #992.
- [ ] 5.2 `PrintForm`, as row 14 measures.
- [ ] 5.3 `ShowPrinter`'s printer list and `PrinterDefault`, as row 15 measures, with #4148.

## 6. Docs

- [ ] 6.1 `docs/MISSING_LANGUAGE.md`'s `Printer` and `Printers` rows, and the Printer methods note.
      `docs/MISSING_FEATURES.md`'s Screen / Printer row, with the device divergence, as each slice lands.
- [ ] 6.2 `openspec archive`, then write `printer-object`'s `## Purpose`: what a running program prints to, where its
      documents go, and which faces they may embed.
