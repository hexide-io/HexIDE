### Added

- **Running VB6 programs can inspect `Printer` and `Printers`** (#7107). One PDF device exposes its default font, settings and A4 or Letter page metrics. The interpreter measures text, lays it out, and assembles pages in memory, including blank pages. Programs can discard an open document with `KillDoc`. Saving documents and drawing graphics remain deferred.
