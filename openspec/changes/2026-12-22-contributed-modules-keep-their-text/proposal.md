# A contributed project's modules keep their text (#7797, #7798)

## Why

HexIDE treats every module of an add-in's project as a VB6 file:
- **#7797:** saving an edited module that isn't a VB6 file adds an `Attribute VB_Name` line to it, and its UTF-8 text is read
  in the wrong encoding.
- **#7798:** with no VB6 project type registered, the project throws halfway through opening.

This is the first slice of [#4132](https://github.com/hexide-io/HexIDE/issues/4132)'s design.

## What Changes

- **Each module gets the right format:** VB6's for a file with a VB6 header, or with a VB6 extension in a project whose type
  names VB6's form format. Any other is plain text, saved as the user sees it.
- **Plain text is read as UTF-8 where it's valid UTF-8,** and in the host's code page otherwise.
- **A contributed project opens whether or not VB6's type is registered.**
- **A component's file name is checked** before it goes into an `Object` line, as a control library's is (#7735).
- **`AddinProjectType.Format` stays first-party for good,** and its remarks say why.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `contributed-projects`: what reads and writes a contributed project's modules, and which component libraries it may name.

## Impact

- `ContributedProjects` and `ProjectService` in `HexIDE`, and an internal format. No public API.
- **Projects whose modules have VB6 headers** see no change.
- **A headerless `.bas` or `.cls`** in a project whose type doesn't name VB6's form format is no longer given the line. design.md
  says what else changes for one.
- Labelled `security`: it gets a security review.
