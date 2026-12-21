# A save keeps a downloaded file's mark until its code is allowed to run (#7511)

## Why

HexIDE asks before running code from outside this computer, and it knows that code by the mark the operating system puts
on a downloaded file (#1121). A save writes a new file, which carried no mark. So one edit and a save made a downloaded
module local: the next session ran it without asking, even after the developer had answered No. Measured on 2026-12-21
on a running IDE: a Zone 3 module, edited and saved, lost its `Zone.Identifier`, and after a restart F5 ran it unasked.

The maintainer chose the rule on the Team Desk (`q-7511`, answer C): ask once, and let a Yes remove the mark, as Windows'
Unblock does.

## What changes

- **Until the code is allowed to run, a save keeps the mark.** The mark HexIDE read is written onto the save's
  temporary file before it replaces anything, so the new file is never unmarked, and a Save As carries it too.
- **A mark that can't be kept refuses the save**, leaving the file and the edit as they were and saying why. A volume
  that can't hold a mark at all, as FAT32 and exFAT can't, takes the save without one, and the log says so.
- **A Yes to running the code removes the mark** from each file the question listed as downloaded, where HexIDE read
  the mark itself and the file still holds what HexIDE last read or wrote. The question says so when it will.
- **Nothing else removes a mark**: a No, a Yes to a language server (#7484), `HexIDE.Standalone --allow-downloaded`, an
  Office document's mark, and a debug launch file's.

## Out of scope

- A backup crash recovery puts back from its record, which keeps no mark yet (#7619).
- Make's staging and the archive it makes, which `untrusted-code` already covers.
- A form's binary file and a group file, which the question doesn't ask about.
