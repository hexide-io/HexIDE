# A linked file in a `.twinproj` (#8157)

**The question.** twinBASIC BETA 1064 added [linked files](https://docs.twinbasic.com/tB/IDE/Projects/Linked-Files): a
project file kept as its own file on disk, where "the `.twinproj` file holds the path, not the text". What does the
container hold for one, and what does twinBASIC make of a file whose linked entry another program edited?

Measured on 2026-12-23 with the twinBASIC IDE **BETA 1064** in the harness's Windows 11 VM. The compiler was
launch-and-watch only: everything here was read from the files the IDE saved, and from its screens.

## The probe

A script added six files to the Sources of `tb1044-01-new-project`, in the
[container's layout](twinproj-container-v1.md): `RelMod`, `AbsMod`, `UpMod` and `NetMod` as `.twin`, `Legacy.bas` and
`Thing.cls`. The IDE opened that project. For each file in turn, **File storage > Linked File** was chosen, a location
was typed or the offered one kept, and **Store as Linked File** was pressed. The IDE saves the project each time, and
each save was kept.

A second run linked `RelMod.twin` into a folder with accented and Japanese letters in its name, then `Form1.tbform` and
`Form1.twin`, then `AbsMod.twin` with a location typed with forward slashes.

The last save of each run is a fixture, `tb1064-01-linked-files` and `tb1064-02-linked-form`.

## What the container holds

**A linked entry has flag `0x8`, and its content is the path and nothing else.** Its kind and category don't change, it
has no revision trailer, and it keeps its name and its place in the tree.

| Entry | Location typed | Content |
|---|---|---|
| `RelMod.twin` | `\NewProject\Sources\`, as offered | `\NewProject\Sources\RelMod.twin` |
| `AbsMod.twin` | `C:\tbo\abs\` | `C:\tbo\abs\AbsMod.twin` |
| `UpMod.twin` | `\..\up\` | `..\up\UpMod.twin`, **with no leading backslash** |
| `NetMod.twin` | `\\localhost\C$\tbo\net\` | `\\localhost\C$\tbo\net\NetMod.twin` |
| `Legacy.bas` | as offered | `\NewProject\Sources\Legacy.bas` |
| `Thing.cls` | as offered | `\NewProject\Sources\Thing.cls` |
| `RelMod.twin`, second run | `\café Ω 日\` | `\café Ω 日\RelMod.twin`, **in UTF-8** |
| `AbsMod.twin`, second run | `C:/tbo/fwd/` | `C:\tbo\fwd\AbsMod.twin`, with backslashes |
| `Form1.tbform`, `Form1.twin` | as offered | `\NewProject\Sources\Form1.tbform`, `\NewProject\Sources\Form1.twin` |

- **Any kind of path is accepted:** relative, absolute, upwards with `..`, and on a network share.
- **`.twin`, `.bas`, `.cls` and `.tbform` files** can each be linked.
- **The files on disk hold what the entries held,** byte for byte. A `.bas` with an `é` in Windows-1252 kept its single
  byte, and the `.twin` files are UTF-8 with no byte-order mark.

This agrees with twinBASIC's own [TWINPACK File Format](https://docs.twinbasic.com/Features/Packages/File-Format) page,
which names flag 8 Linked, 1 Hidden, 2 SuperHidden and 4 Virtual, calls the other bits reserved, and says that in
practice only a linked file's entry has a flag. Flags 1, 2 and 4 haven't been seen in a saved file here.

## What twinBASIC makes of an edited project

| What was changed | twinBASIC, on opening it |
|---|---|
| nothing | each linked file opens with no error, with a chain icon in the tree. The two looked at, `Legacy.bas` and `UpMod.twin`, show their own text |
| `Form1.twin` edited and saved in HexIDE | each linked file opens with no error |
| a linked entry's name changed, its content kept | the renamed entry opens with no error, still linked |
| a linked entry's content edited | **"Unable to open file", and diagnostic TB5261 "unable to open file"**. The file on disk isn't touched |

- **The edited content** came from HexIDE 0.11.0, which showed the path as source: one `x` typed at its start, then saved.
  A script's edits, a line added above the path and source in place of the path, gave the same error.
- **The renamed entry** was written by a script. twinBASIC's docs say that renaming a linked file in its own IDE drops
  the link and stores the text in the project, so a kept link after a rename is something its IDE doesn't write.

## What the obvious guesses were

- **"The link is in the revision trailer, or is a new kind of entry."** It's a flag, and the content is reused.
- **"An older reader would refuse it."** It wouldn't: nothing about the entry is malformed, so a reader that ignores
  flags shows the path as the file's source.

## Not measured

- **The encoding twinBASIC expects** when it reads a linked file it didn't write.
- **A path with `..` further in,** or one that's longer than Windows allows.
- **A linked entry with another flag as well.**
- **What the IDE saves** after it opens a project whose link is broken.
