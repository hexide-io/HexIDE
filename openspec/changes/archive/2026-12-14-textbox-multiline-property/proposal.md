## Why

A TextBox drawn in the designer could not be made multi-line: its Properties window had no `MultiLine` row, because
HexIDE read the property only from a loaded file's own line ([#6775](https://github.com/hexide-io/HexIDE/issues/6775)).

## What Changes

- `MultiLine` becomes a modelled TextBox property. The layout, the writer's `Text` rule and the run read it.
- A file's line is modelled only where the shared Boolean reading and the raw reading agree. Any other spelling keeps
  its line and the raw reading, so no file changes meaning.

## Impact

- `VBProperties`, `TextBoxComponentClass`, `FormDeserializer`, `FormSerializer`, and every shipped pack's
  `Str.PropDesc.MultiLine`.
