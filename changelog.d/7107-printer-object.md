### Added

- **Running VB6 programs can inspect `Printer` and `Printers`** (#7107). One PDF device exposes its default font, settings and A4 or Letter page metrics. Programs can select the device and call `EndDoc` or `KillDoc` on an empty document. Printing and graphics still report that they are unimplemented.
