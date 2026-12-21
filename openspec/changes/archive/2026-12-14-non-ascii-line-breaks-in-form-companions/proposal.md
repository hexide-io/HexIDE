## Why

Text outside ASCII with a line break was the one form companion case left unmeasured by oracle PR #6794, so HexIDE
refused it at a run and at a save. [oracle PR #7018](https://github.com/hexide-io/HexIDE/pull/7018) measured it in VB6 SP6 at code pages 1252 and 932: the line break puts
the value in a record whatever its length, and the record holds the code page's bytes, the break included.

## What Changes

- The companion codec reads and writes text outside ASCII holding a CR or LF, by the code-page rule it already uses.
- A form read as UTF-8 or byte for byte has no ANSI code page for a record, so such text stays quoted and the save
  still refuses it. A NUL with text outside ASCII stays unmeasured and refused.

## Impact

- `TextBoxTextPersistence` and its tests. Refs [#6771](https://github.com/hexide-io/HexIDE/issues/6771).
