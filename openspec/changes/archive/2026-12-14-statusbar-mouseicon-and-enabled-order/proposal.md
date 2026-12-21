## Why

Saving a StatusBar moved a carried `MouseIcon` to the start of its block and wrote `Enabled` before `Panels`, where
VB6 SP6 writes both after it ([oracle PR #7019](https://github.com/hexide-io/HexIDE/pull/7019)).

## What Changes

- The StatusBar writer emits `MousePointer`, `Enabled`, the Font, `MouseIcon` and `OLEDropMode` after `Panels`.

## Impact

- `FormSerializer` and its StatusBar tests. Fixes [#6861](https://github.com/hexide-io/HexIDE/issues/6861).
