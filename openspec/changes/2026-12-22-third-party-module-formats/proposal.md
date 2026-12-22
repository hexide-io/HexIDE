# A third-party project type brings a format for its modules (#4132)

**Held until a provider needs it.** Nothing here is work in hand.

## Why

An add-in's project type can read its project file, and render that file and its forms (#3666, #3698). It can't say what its
modules' files look like. `2026-12-22-contributed-modules-keep-their-text` makes those files safe: a module that isn't a VB6
file is plain text. That still leaves a language whose files have a header with no way to say so.

[#4132](https://github.com/hexide-io/HexIDE/issues/4132) asks to let any add-in bring a whole format instead. The change above
says why that stays HexIDE's own.

## What Changes

- **A type may bring `Modules`,** a format for its modules. It says where a header ends, what names the module, what a new one
  looks like and what else is read-only.
- **HexIDE reads and writes the files.** No add-in code runs at a module's save, and modules can still be saved once the
  add-in is turned off.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `contributed-projects`: a type's own format for its modules.

## Impact

- `IModuleFileFormat` and `AddinProjectType.Modules` in Core's public API.
- Labelled `security`: it gets a security review of its own when it's built.
