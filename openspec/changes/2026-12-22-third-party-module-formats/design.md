# A third-party project type brings a format for its modules: design (#4132)

Read on main at `c0ee1f7b4`, 2026-12-22, unless marked. Paths are under `IDE/`. "Measured" means a test run on Windows at
`388f0c6c3`. `ContributedProjects.cs` and VB6's format are the same in both; `ProjectService.cs` has changed since.

## The short answer

**Keep `AddinProjectType.Format` first-party for good, and give an add-in's type a smaller piece instead: a format for its
modules.** HexIDE goes on reading and writing every file itself. The add-in says only where a module's header ends, what
names it, and what else in it is read-only. With slice 8's forms and slice 9's project file, that covers every file a
project holds.

The reason is that a whole format reads the project's files itself. So it, not HexIDE, would decide which paths a downloaded
project may open.

## What main has

An add-in's type already brings most of a format, in pieces HexIDE contains:

| A project's files | What reads and renders them | Since |
|---|---|---|
| The project file | `OpenAsync` reads it, `ProjectFile` renders it | slice 9 (#3698) |
| Forms, UserControls, PropertyPages | `Forms`, or VB6's format named by `FormFormat` | slice 8 (#3666) |
| **Modules** | **VB6's format, whatever the files are** | the gap |
| Groups | nothing: refused at registration (`HexIDE/Projects/ContributedProjects.cs:447`) | |

**The gap is a bug today, not only a missing feature:**
- **A module that isn't a VB6 file is saved with a VB6 line added (#7797, measured).** `FormatForMembers` gives every such
  project VB6's format, by module kind alone (`ContributedProjects.cs:420`, `:666`). Editing and saving a listed `ascii.py`
  put `Attribute VB_Name = "ascii"` at its top. UTF-8 text with no byte-order mark, holding `é`, showed as `Ã©`.
- **With no VB6 type registered, the project throws halfway through opening (#7798, measured).** Nothing else registers a
  format for modules, so `Format` is null and the first render fails.

## Why not admit a whole format

`Format` is an `IProjectFileFormat` (`HexIDE.Core/IDE/IProjectFileFormat.cs`). The issue asks what opening it to any add-in
would need. Four things stand in the way, and a wrapper fixes only the last:

1. **It reads the files.** `ReadProjectAsync` is given the project's path and opens every member (`ProjectService.cs:919`, and
   crash recovery at `ProjectService.Recovery.cs:254`). The rule that a downloaded project can't reach another computer
   (#5943, #5959) is then the format's to apply. VB6's applies it in its own loader (`HexIDE.Runtime/Serialization/ProjectLoader.cs:468`).
   For an `OpenAsync` type, HexIDE applies it before touching anything (`ContributedProjects.cs:685`, `:740`). By the time a
   wrapper saw what a third-party format had read, the connection would have been made.
2. **It decides what the code-trust question knows.** A refused member is evidence that holds a project back from language
   servers (`CodeTrust.cs:326`, #7605). VB6's loader records it (`ProjectLoader.cs:475`). A format that didn't would leave
   the project looking clean.
3. **It builds the `ProjectDefinition`.** That object says what the project offers, and the default is everything
   (`HexIDE.Core/ProjectElements/ProjectDefinition.cs:92`), Make and Run included.
4. **It's called from about 60 places:** 42 calls of `ProjectFormats.Of` and 16 of its neighbours, across 17 files, plus
   `ProjectService`'s own helpers. Slices 8 and 9 taught the callers of a form's or a project file's render to expect a
   refusal. The rest haven't been gone through one by one. A single wrapper on `ProjectDefinition.Format` does cover
   them, and this design uses one.

An add-in runs in process with the user's rights, so none of this is a sandbox, and the consent dialog says as much. The
rules are about what HexIDE does on an add-in's behalf, and what a **downloaded project** can make an honest add-in do.

**Options:**

| | What a third party brings | For | Against |
|---|---|---|---|
| A | `IProjectFileFormat`, wrapped | One interface, as the provider's | Points 1 to 3 rest on each add-in getting them right |
| **B** | **A format for its modules, beside `Forms` and `ProjectFile`** | HexIDE keeps every read, write and path check | A second, smaller interface |
| C | Nothing | No new API | #7797 and #7798 stay, and no other language's project works |

**Recommended: B.**

## The contract

```csharp
public sealed record AddinProjectType(string Title)
{
    // What its modules' files say. Null: VB6's format for VB6's files, and plain text for any other.
    public IModuleFileFormat? Modules { get; init; }
}

public interface IModuleFileFormat
{
    // The file extension of a new module of this kind, without its dot.
    string Extension(ModuleKind kind);

    // How a file with no byte-order mark is decoded. Null: as HexIDE reads a VB6 file.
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

**The main choice: there is no render.** `HeaderLength` is a number, so HexIDE cuts the text at it and puts the same two
parts back. A split can't lose or add anything, and the bytes saved are the text the user saw. So:
- **No add-in code runs at a module's save, in the dirty check, in crash recovery's capture or at the close prompt.** The
  issue lists those four as the risk. For modules, they go.
- **A module outlives its add-in.** Once the add-in is turned off, its modules can still be edited and saved, because saving
  never needed it. Forms and the project file still go read-only, as slices 8 and 9 have it.

**Left out on purpose:**
- **The region rules and writer** (`IReadOnlyRegionRules`, `IReadOnlyRegionWriter`). Their answers replace the user's text
  (`Replace`, `SaveRewrites`). Only the reader comes in, and it returns positions.
- **Groups.** A group's paths would be judged by HexIDE already (`ProjectService.cs:832` on), but nothing asks for a second
  group format.
- **New projects and templates.** A project that has never been saved is read back through a whole format. An add-in's type
  opens projects that have a file.
- **Make and Run.** Those have their own grants (#6812).

## Where the add-in is called, and what happens when it fails

One wrapper, HexIDE's own, is the project's `Format`, so the 60 places go through it unchanged. It asks the add-in only
these:

| Asked | When | Withdrawn | A throw, or an answer outside its bounds |
|---|---|---|---|
| `HeaderLength`, `NameIn` | A module opens, reloads, is added or is recovered | The header it had, where the text still begins with it; otherwise none | At an open, that module is left out and named, and the project file can't be written, as for any left-out member. At a reload or a recovery, the module stays as it was and the user is told |
| `Extension`, `NewHeader` | A module is added | Refused: membership isn't offered | The add is refused with the add-in's words |
| `Renamed` | A module is renamed | Refused | The rename is refused with the add-in's words |
| `Regions` | Each version of an open code window's text | Not asked | The header alone is read-only, for the rest of the session |
| `Encoding` | Once, at registration, and kept | Kept | The registration is refused |

**Bounds.** `HeaderLength` is from 0 to the text's length, and not between the halves of a surrogate pair or of a CR LF.
`NameIn` is a name HexIDE would accept from the Properties window. `Renamed` returns a header that reads back at its own
full length and as that name. Regions lie inside the text, in order, without overlapping, and each is copied.

**The header is guarded by HexIDE,** which knows its length. So a reader that fails, or leaves the header out, can't make
it editable.

**Speed.** `Regions` runs on the UI thread while a keystroke waits, as the interface already says. A slow one slows typing,
and in process HexIDE can't stop it. Proposed: after three answers over 100 ms in a session, HexIDE
stops asking that type, logs it and says so once.

## How the issue's points are met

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
that render, since that capability is "create or change files in your open projects". `Modules` alone needs only
`project.read`. `RegisterProjectType` is missing from that design's table, and `IHexIdeHost.cs:118` notes the gap. This
change proposes the row. The host checks behind it aren't built, so nothing enforces it yet.

## A type that says nothing

With `Modules` null, today's behaviour is right for VB6 files and wrong for the rest (#7797, #7798). The wrapper decides per
module instead of per project:
- **VB6's format** for a module whose extension is one of VB6's (`.bas`, `.cls`, `.ctl`, `.pag`), or whose text begins with a VB6
  header, while VB6's type is registered. An add-in's project of VB6 files is served exactly as now, a document module's file
  included, whatever its extension.
- **Plain text** for any other, and for every module when no VB6 type is registered: no header, no read-only text, named by
  its file, and written back as it was read. A `.bas` opened with no VB6 type shows its `Attribute` lines as text.

This reads a header to serve one module. It doesn't choose a project's format by content, which the spec rules out.

## An unchecked name beside it

`AddinProjectComponent.FileName` goes into an `Object` line as given (`ContributedProjects.cs:628`), so one with a line break
would add lines, and one with a path would name a folder or another computer. No route writes that line to a file today
(read, not run). Hold it to the rule #7735 sets for a control library's file: a plain file name, or the component is left out
and named as the project opens. The version's two parts are held to 0 to 65535.

## When to build it

- **Now: a type that says nothing, and the file name.** Both bugs are measured, and neither needs new API.
- **When a provider needs it: `Modules`.** Nothing would use it today, and a seam is to be checked against a provider that
  exists (the 2026-12-12 decision on #6812). The issue itself says no current goal needs one. This design can wait until
  then without costing anything, since `Format` stays refused.
- **Now, in words only:** `Format`'s remarks say "for now" and point at #4132. They should say it stays HexIDE's own, and why.

## For the security review

1. Shape B, with `Format` staying first-party for good.
2. No render for modules, so nothing an add-in returns is written to a module's file, except a header at a rename or an add.
3. Which format serves a type that says nothing.
4. The capability row for `RegisterProjectType`.
5. Building the first slice now and holding `Modules`.
