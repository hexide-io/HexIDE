### Added

- **Running VB6 programs can use `Printer` and `Printers`** (#7107). The single PDF device exposes its font and settings and supports ten measured paper sizes and portrait or landscape orientation, including changes between pages. The interpreter lays out text and assembles pages in memory, including blank pages. Selecting `Printers(0)` finishes the open document, and `KillDoc` discards it. Programs can set the Printer's scale, pen and fill settings. Saving from a made program or the headless runner, and drawing graphics, remain deferred.
