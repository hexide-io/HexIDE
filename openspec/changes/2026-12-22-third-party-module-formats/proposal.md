# A third-party project type brings a format for its modules (#4132)

## Why

An add-in's project type can read its project file, and render that file and its forms (#3666, #3698). It can't say what its modules' files
look like, so HexIDE treats every one as a VB6 file:
- **#7797:** saving an edited module that isn't a VB6 file adds an `Attribute VB_Name` line to it.
- **#7798:** with no VB6 project type registered, the project throws halfway through opening.

[#4132](https://github.com/hexide-io/HexIDE/issues/4132) asks what it would take to let any add-in bring a whole format,
`AddinProjectType.Format`, which today only HexIDE's own types may.

## What Changes

- **`AddinProjectType.Format` stays first-party for good.** A whole format reads the project's files itself, so it would
  decide which paths a downloaded project may open. design.md gives the reasons.
- **A type that says nothing gets the right format per module:** VB6's for VB6 files, and plain text for any other or where
  no VB6 type is registered. This fixes #7797 and #7798, and adds no API.
- **A type may bring `Modules`,** a format for its modules. It says where a header ends, what names the module and what else
  is read-only. HexIDE reads and writes the files, so no add-in code runs at a module's save. Held until a provider needs
  it.
- **A component's file name is checked** before it goes into an `Object` line, as a control library's is (#7735).
- **`RegisterProjectType` gets its row in #459's capability table.** No new capability is needed.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `contributed-projects`: what reads and writes a contributed project's modules, and which component libraries it may name.

## Impact

- **The first slice** changes `ContributedProjects` and adds an internal format in `HexIDE`. It adds no public API.
- **The second** adds `IModuleFileFormat` and `AddinProjectType.Modules` to Core's public API.
- **Add-ins whose modules are VB6 files** see no change.
- Labelled `security`: each slice gets a security review.
