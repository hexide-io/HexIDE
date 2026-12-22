# A third-party project type brings a format for its modules: design (#4132)

**Held until a provider needs it.** Nothing would use this today, and a seam is to be checked against a provider that exists
(the 2026-12-12 decision on #6812). It builds on `2026-12-22-contributed-modules-keep-their-text`, which fixes what's wrong
today and says why `AddinProjectType.Format` stays HexIDE's own.

Read on main at `c0ee1f7b4`, 2026-12-22. Paths are under `IDE/`.

## The short answer

An add-in's type already brings most of a format, in pieces HexIDE contains:

| A project's files | What reads and renders them | Since |
|---|---|---|
| The project file | `OpenAsync` reads it, `ProjectFile` renders it | slice 9 (#3698) |
| Forms, UserControls, PropertyPages | `Forms`, or VB6's format named by `FormFormat` | slice 8 (#3666) |
| **Modules** | **this change** | |
| Groups | nothing: refused at registration (`HexIDE/Projects/ContributedProjects.cs:447`) | |

HexIDE goes on reading and writing every module itself. The add-in says only where a module's header ends, what names it,
and what else in it is read-only.

An add-in runs in process with the user's rights, so none of this is a sandbox, and the consent dialog says as much. The
rules are about what HexIDE does on an add-in's behalf, and what a downloaded project can make an honest add-in do.

## The contract

```csharp
public sealed record AddinProjectType(string Title)
{
    // What its modules' files say. Null: decided per module, as the change before this one has it.
    public IModuleFileFormat? Modules { get; init; }
}

public interface IModuleFileFormat
{
    // The file extension of a new module of this kind, without its dot.
    string Extension(ModuleKind kind);

    // How a file with no byte-order mark is decoded. Null: as plain text is.
    Encoding? Encoding => null;

    // How much of the start of a module's text is a header HexIDE keeps apart from the code. 0: none.
    int HeaderLength(string text, ModuleKind kind) => 0;

    // The header of a new module.
    string NewHeader(ModuleKind kind, string name) => "";

    // The name the header gives. Null: the module is named by its file.
    string? NameIn(string header) => null;

    // The same header, giving this name. Null: it can't be renamed.
    string? Renamed(string header, string name) => null;

    // What else in the text only HexIDE may change, besides the header.
    IReadOnlyRegionReader? Regions => null;
}
```

**There is no render.** `HeaderLength` is a number, so HexIDE cuts the text at it and puts the same two parts back. A split
can't lose or add anything, and the bytes saved are the text the user saw. So:
- **No add-in code runs at a module's save, in the dirty check, in crash recovery's capture or at the close prompt.** #4132
  lists those four as the risk of a format. For modules, they go.
- **A module outlives its add-in.** Once the add-in is turned off, its modules can still be edited and saved, because saving
  never needed it. Forms and the project file still go read-only, as slices 8 and 9 have it.

**What an add-in can put in a module's file** is a header, at two moments the user starts: a rename and a new module. Each is
at most 16,384 characters, with no NUL. A rename replaces the header and leaves every byte after it as it was.

**Left out on purpose:**
- **The region rules and writer** (`IReadOnlyRegionRules`, `IReadOnlyRegionWriter`). Their answers replace the user's text
  (`Replace`, `SaveRewrites`). Only the reader comes in, and it returns positions.
- **Groups.** HexIDE already judges a group's paths itself (`HexIDE/Projects/ProjectService.cs:832` on), but nothing asks for a
  second group format.
- **New projects and templates.** A project that has never been saved is read back through a whole format. An add-in's type
  opens projects that have a file.
- **Make and Run.** Those have their own grants (#6812).

## Where the add-in is called, and what happens when it fails

The wrapper from the change before this one is the project's `Format`. It's the only thing that asks the add-in, and it asks
only these:

| Asked | When | Once withdrawn | A throw, or an answer outside its bounds |
|---|---|---|---|
| `HeaderLength`, `NameIn` | A module opens, reloads, is added or is recovered | The header it had, where the text still begins with it; otherwise none | At an open, that module is left out and named, and the project file can't be written, as for any left-out member. At a reload or a recovery, the module stays as it was and the user is told |
| `Extension`, `NewHeader` | A module is added | Refused: membership isn't offered | The add is refused with the add-in's words |
| `Renamed` | A module is renamed | Refused | The rename is refused with the add-in's words |
| `Regions` | Each version of an open code window's text | Not asked | The header alone is read-only, for the rest of the session |
| `Encoding` | Once, at registration, and kept | Kept | The registration is refused |

**Bounds:**
- `HeaderLength` is from 0 to the text's length, and not between the halves of a surrogate pair or of a CR LF.
- `NameIn` is a name HexIDE would accept from the Properties window.
- `Renamed` and `NewHeader` keep to the size above, and read back at their own full length and as the name asked for.
- Regions lie inside the text, in order, without overlapping, and each is copied.

**The header is guarded by HexIDE,** which knows its length. So a reader that fails, or leaves the header out, can't make
it editable.

**Speed.** `Regions` runs on the UI thread while a keystroke waits, as the interface already says. A slow one slows typing,
and in process HexIDE can't stop it. Proposed: after three answers over 100 ms in a session, HexIDE stops asking that type,
logs it and says so once.

## How #4132's points are met

| #4132 asks | Here |
|---|---|
| Never called once withdrawn | The wrapper checks before each call, as `ContributedFormFormat` does. One place, one test per row above |
| Open projects go read-only, unsaved work kept | Forms and the project file, as today. **Modules stay editable,** which is better than the issue asked for |
| Writes only where the project was opened, never over a project file it didn't open | The add-in writes nothing. HexIDE's own save keeps its rules: a member is never the project's file (`ContributedProjects.cs:688`), and a path is judged first |
| What the consent dialog names | See below |
| Not Make, Run, Project Type or Startup Object | `Offers` is worked out from the pieces (`ContributedProjects.cs:42`), and `Modules` adds nothing to it |
| Tests | In tasks.md |

**Consent.** The dialog says today that an add-in "can read and change your files", which covers this. #459's five
capabilities need no sixth: `project.read` for any project type, and `project.write` where it brings `ProjectFile` or `Forms`
that render, since that capability is "create or change files in your open projects". `Modules` needs `project.write` too,
because of the two headers. `RegisterProjectType` is missing from that design's table, and `IHexIdeHost.cs:118` notes the
gap. The row is proposed there separately, since it's right without this change.
