# A contributed project's modules keep their text: design (#7797, #7798)

Read on main at `c0ee1f7b4`, 2026-12-22, unless marked. Paths are under `IDE/`. "Measured" means a test run on Windows at
`388f0c6c3`. `ContributedProjects.cs` and VB6's format are the same in both; `ProjectService.cs` has changed since.

This is the first slice of #4132's design, and needs no new API. What a type may one day say about its own modules is a
separate change, `2026-12-22-third-party-module-formats`, which waits for a provider that needs it.

## What main does

A project opened through an add-in's `OpenAsync` gets one format for all its modules: whichever is registered for their
kinds (`HexIDE/Projects/ContributedProjects.cs:420`, `:666`). Only VB6's type registers one.
- **#7797 (measured).** Editing and saving a listed `ascii.py` put `Attribute VB_Name = "ascii"` at its top. A UTF-8 file with
  no byte-order mark, holding `é`, showed it as `Ã©`. The bytes were kept, but an `é` typed there would have gone in as
  one byte of the wrong encoding (reasoned).
- **#7798 (measured).** With no VB6 type registered the format is null. Opening the project threw after it had been added.

## Which format serves a module

Each module opened through `OpenAsync` is marked as it's read: a VB6 file, or plain text. A plain one is served by a small
format of HexIDE's own, `PlainModuleFormat`, whatever its project's format is, and everything that asks about a module asks
through `ProjectFormats.Of(project, module)`. The project's `Format` is the plain one where no VB6 type is registered, and
otherwise what it is today. Forms and the project file go where they go today.

**Nothing asks the plain format for a project file.** Two places did, for a file HexIDE never writes: the baseline taken as a
project opens, and the check that its file can hold a new name. Both now skip a project whose type has no writer for its file.

**VB6's format, while VB6's type is registered, when either holds:**
1. **The text begins with a VB6 header:** its first line that isn't blank or a comment is a `VERSION` line as VB6 writes one,
   or an `Attribute VB_` line. VB6 puts no comment there, but people do, and HexIDE already reads such a file (#3777).
2. **The file has a VB6 module's extension, and its type names VB6's form format** (`FormFormat = "vb6"`).

**Plain text otherwise.** No header, no read-only text, named by its file, and saved as the user sees it.

**Why an extension isn't enough.** `.cls` is also a class file in Apex, OpenEdge and LaTeX, and `.bas` is used by other
BASICs. On the extension alone, their files would gain the line again.

**What else could say a project is VB:**

| Signal | Usable? |
|---|---|
| The type names `FormFormat = "vb6"` | **Yes.** The add-in says so itself, and it's known at registration |
| The language HexIDE gives the file | **No.** HexIDE gives it none: language servers claim extensions, two may disagree, and which are attached can change while the project is open (`HexIDE.Core/Lsp/DocumentLanguage.cs:6-14`) |
| HexIDE's list of extensions that mean only VB6 (`DocumentLanguage.UnambiguousVb6Extensions`) | **No.** It leaves out `.cls`, but it's still the extension alone |
| Another module of the project has a VB6 header | **No.** The answer for one file would depend on the others, and on the order they're read |

**What that changes for a headerless `.bas`,** in a project whose type doesn't name VB6's form format:

| | Today | After |
|---|---|---|
| Saved | HexIDE adds `Attribute VB_Name`, as VB6 does (#3823) | Saved as the user sees it. VB6 adds the line when it next saves the file |
| Its name | From the file's name | The same |
| Renaming it in HexIDE | Changes the name in the line that a save adds | Refused, with a reason: nothing in the file says its name |
| Decoded, with no byte-order mark | In the host's code page | As UTF-8 where that's valid, as below |

A module with a header is served as now, whatever its extension, and so is a host document's module.

**Decided once.** HexIDE decides as a module opens, is added or reloads, and keeps the answer with the module. A save,
the dirty check and crash recovery's capture use the answer they find. So an edit that makes a plain file's text begin like
a VB6 header changes nothing until the file is next opened or reloaded. Crash recovery puts text back into a module under
the answer its open gave. A module that has no file yet keeps the answer it was made with.

## How plain text is decoded

The header is looked for first, on the bytes, since a VB6 header is ASCII. Then a plain file is read by the first rule that
fits:
1. a UTF-8 byte-order mark: UTF-8, and the mark is kept;
2. bytes that are valid UTF-8, plain ASCII included: **UTF-8**, with no mark;
3. on a reload, the encoding it was last read in;
4. the host's code page;
5. byte for byte, with the warning a `.vbp`'s member gets.

An ASCII file that gains an `é` is therefore saved as UTF-8. A file in the host's code page that already holds an accented
letter stays in it, except where its bytes happen to be valid UTF-8 as well. That's rare in real text, and it costs display,
not bytes, until the user types another such letter. A VB6 file keeps `Vb6TextFile.ReadDocument`'s order.

**A UTF-16 or UTF-32 file with a mark is shown, and never written,** and that's asked before anything else: VB6 never writes such a
mark, so a `.bas` holding one isn't a VB6 file, whatever its type names. HexIDE has no such encoding to save it in, so it's
read-only, with the reason. If the file is converted outside HexIDE, a reload makes it editable.

## A new module

A module added in HexIDE is made in VB6's format, as now, where VB6's type is registered and either the type names VB6's form
format, or the project has no modules, or one of its modules is served by VB6's format. A project opened with no VB6 type keeps
the plain format, and makes none. Otherwise the add is refused with a
reason, since nothing says what a new file of that language looks like. Adding an existing file follows the rule for opening.

## An unchecked name beside it

`AddinProjectComponent.FileName` goes into an `Object` line as given (`ContributedProjects.cs:628`), so one with a line break
would add lines, and one with a path would name a folder or another computer. No route writes that line to a file today
(read, not run). It has to be a plain file name by HexIDE's own rule, `ConfinedPath.IsFileName`, with no quote, line break or
other control character, or the component is left out and its GUID named as the project opens. #7735's rule for a control
library HexIDE registers allows only ASCII, which would drop a user's `Größe.ocx`. The version's two parts are held to 0 to
65535.

## `Format` stays first-party

#4132 asked what it would take to let any add-in bring a whole-project format (`IProjectFileFormat`). It stays HexIDE's own
types' for good, for three reasons:
1. **It reads the files.** `ReadProjectAsync` opens every member (`ProjectService.cs:919`, and crash recovery at
   `ProjectService.Recovery.cs:254`). The rule that a downloaded project can't reach another computer (#5943, #5959) is then
   the format's to apply, as VB6's does in its own loader (`HexIDE.Runtime/Serialization/ProjectLoader.cs:468`). For an
   `OpenAsync` type, HexIDE applies it before touching anything (`ContributedProjects.cs:685`, `:740`). By the time HexIDE
   saw what a third-party format had read, the connection would have been made.
2. **It decides what the code-trust question knows.** A refused member is evidence that holds a project back from language
   servers (`HexIDE/IDE/CodeTrust.cs:326`, #7605), and VB6's loader records it (`ProjectLoader.cs:475`).
3. **It builds the `ProjectDefinition`,** which offers everything by default
   (`HexIDE.Core/ProjectElements/ProjectDefinition.cs:92`), Make and Run included.

`AddinProjectType.Format`'s remarks say "for now" and point at #4132. They will say this instead.
