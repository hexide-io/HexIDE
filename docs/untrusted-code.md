# Code from outside this computer

HexIDE runs a project's code with your own rights. A program can read, change and delete your files, start other
programs and connect to other computers, and HexIDE has none of the macro security Office puts in front of a workbook's
code. So HexIDE asks before it runs code that came from outside your computer (#1121).

**In short:**

- **Opening a project never runs its code.** So if you're unsure, answer **No**, read the code, and press F5 again when you've
  decided.
- **Answer Yes only if you trust where the project came from.** Its code can then do anything you can do.
- **HexIDE goes by the mark** that Windows and macOS put on a file when a browser or a mail program saves it. **Linux puts no such
  mark on files,** so HexIDE can't tell a downloaded file from your own there, and doesn't ask.

The rest of this page says exactly when HexIDE asks, how long an answer holds, and what isn't covered. "A session" is the time
from HexIDE's start until you close it.

## What HexIDE does

- **Opening a project never runs its code.** No `Form_Load`, no `Sub Main`, no `UserControl_Initialize`, and nothing
  like Office's `Workbook_Open` or `AutoOpen`. Showing a form in the designer doesn't run it either.
- **The first run asks.** When any file of a project's code came from outside this computer, HexIDE asks before the
  first run in a session. The question names each such file and says what HexIDE goes by, such as "marked as downloaded". **No** is
  the default button.
- **The question fits the screen, however many files it names** (#7962). It says what a Yes does and how many files it
  covers, and then lists every one of them. A long list scrolls, with the mouse or with Page Up, Page Down, Home and End,
  and the buttons stay in view.
- **Every way of running the code asks:** F5, F8, Run To Cursor, Start With Full Compile, Restart, an add-in's launch,
  and starting it with the VB6 compiler. Starting an external debug session, with another debugger, asks too. A launch file
  names the program it starts, and that
  program usually runs your loaded project's code, so the question covers the launch file you pick, when it's marked
  as downloaded, and the loaded projects' files from outside this computer, in one question (#6987). It also covers the
  command the launch file starts, when you haven't agreed to it (#1209): see [external debug sessions](debug-launch.md).
- **A Make asks when its build may run the code,** as VB6's compiler may. It asks whether to build, not whether to run,
  and says that a Yes also lets the code run for the rest of the session (#7413).
- **Files HexIDE doesn't open are asked about too, before anything that does open them** (#7964). A project's file can
  name a designer file (`.dsr`), a UserDocument, a resource file, or a member HexIDE couldn't load. HexIDE's own F5 runs no code
  from those, so F5 alone doesn't ask about them. VB6 compiles them, and an external debugger or a language server can read them, so
  making or starting with VB6, an external debug session and a language server wait on them as on any other file. One that names
  another computer is listed as not opened, and nothing contacts that computer to find out. HexIDE does read a resource
  file's text and pictures, when the project runs or a form is previewed, but not when the file is off this computer and the
  project's own share.
- **A file that leads off your computer is asked about unchecked.** If a member's folder becomes a link to a share after
  the project loads, looking for its mark would contact that computer. HexIDE doesn't look, and the question says the
  file wasn't checked (#6914).
- **A Yes holds for the rest of the session**, for those files, in any project that includes them. A file marked
  later, such as one you add, is asked about on its own.
- **A Yes also removes the mark** from each file the question listed as downloaded, as Windows' Unblock does, so
  HexIDE and other programs treat it as local from then on, and a later session doesn't ask (#7511). The question says
  so when it will. It leaves a file that another program changed after HexIDE read it, an Office document, a debug
  launch file, and a file HexIDE doesn't open, such as a designer: the Yes wasn't about what's in them now, or the mark is
  someone else's gate, or HexIDE has no copy to compare. So a designer's mark is asked about again in the next session,
  until you unblock the file yourself: on Windows, tick **Unblock** in the file's Properties in Explorer.
- **A No starts nothing,** leaves every mark, and the next start asks again.
- **Nothing else about code is remembered between sessions.** There's no "don't ask again" beyond the Yes kept in the
  file. The command a launch file starts is another matter, and a Yes to that is kept.
- **`HexIDE.Standalone`, the program that runs a project without the IDE, refuses sources from outside this computer** (#7015), whether it's given the
  project to run in a window or with `--headless`. It can't ask, so it names the files and runs nothing unless it's also
  given `--allow-downloaded`. A project packed as a `.dll` is asked about by that file's own mark, before it's unpacked
  (#7951). A program made with File > Make is the runner under the program's own name, running its
  own archive: that's your own executable, which Windows' marks cover as for any program, so it doesn't refuse.

**A save keeps the mark until you allow the code to run** (#7511). Saving a downloaded module, saving it under a new
name, or saving the project to another folder writes the mark HexIDE read onto the new file, before the new file
replaces the old one. So an edit can't make downloaded code local. A project you created doesn't ask: nothing ever
marked it.

If the mark can't be written, the save is refused: the file is left as it was, your edit stays unsaved, and HexIDE
says why. Save it somewhere else with Save As. A drive that can't hold a mark at all, FAT32 or exFAT on Windows, takes
the save without one, and the log says so.

**Crash recovery keeps it too** (#7619). A backup records whether each file's code was to keep its mark. Code a restore
puts back from the backup, because its file is gone or no longer carries a mark, is asked about before it runs, and a
save writes a mark onto the file it gets. A backup an older version of HexIDE took doesn't say, so code it puts back
with no file of its own is taken as downloaded.

`HexIDE.Standalone --allow-downloaded` runs the code once and removes nothing.

## Where a program is made

A project file names the folder and the file name its program is made with (`Path32` and `ExeName32`). HexIDE's own Make shows
a save dialog. Two things show none: Make Project Group with its default options, and building with VB6, whether from File > Make,
File > Make With, Run > Start Once With, or F5 when it's set to make and start. So they ask, with **No** as the default button,
before they:

- **make a program outside the project's folder and the open group's.** When one of those folders is a drive's root, or your
  home folder or one that holds it, only files directly in it count as inside. The question gives the full path, following any link
  on the way. A Yes covers making and starting that project's program in that folder, and is remembered until you forget it in
  **Tools > Options > Outside project folders**;
- **use a program folder on another computer** (#5930), which has a question of its own, answered separately for making a
  program and for starting it;
- **give VB6's compiler or linker switches that HexIDE doesn't know.** A VB6 project file can hold some, on `LinkSwitches` and
  `C2Switches` lines, and a switch can name a file for the build to write. The question shows the lines as written, and how many switches they hold.
  If you didn't put them there yourself, answer No. HexIDE passes
  on without asking only switches it knows name no file, such as `/LARGEADDRESSAWARE` and `/SUBSYSTEM:CONSOLE`. It asks before
  every build, and doesn't remember a Yes;
- **open files on another computer to build with VB6** (#7806). VB6 opens what a project file names whether or not HexIDE did, and
  connecting offers the other computer your sign-in. Whoever controls that computer decides what those files hold, now and at
  every later build, and a library or a resource becomes part of your program. One question lists every such file: a library, a resource, a related
  document, a designer, a program to stay compatible with, or a picture file that a form names. A Yes is remembered for that
  project and each file, until you forget it in the same place;
- **replace a file.** Make Project Group asks once, before its first build, and doesn't ask about a file HexIDE made there for
  that project and that hasn't changed since. The other commands ask as they did before.

**Code on another computer isn't built at all.** When a form, module, class or control is one HexIDE wouldn't open, because it's on
another computer or is a device or a file stream, building with VB6 stops before asking anything, and names it.

If the folder, what's in it, the switches or the files change after you answer, HexIDE asks again, or stops without writing.

Make with VB6 also stops when a line of the project file can't be read for certain, and says which line (#8426). A file VB6 saved
never stops it.

## Language servers

This part matters only if you've [attached a language server](language-servers.md) of your own.

A language server reads a project's files itself, with your rights, and follows the paths they name, which can lead to
other computers. So a server you've attached, one that isn't HexIDE's own, waits too (#7484):

- **A project waits** while any file of its code came from outside this computer and hasn't been allowed, or while its
  project file names a member HexIDE didn't open because it names another computer, a device or a file stream. An
  answer about such a member is kept against where it leads, so two projects that write the same relative path are
  asked about separately. A path naming another computer leads to the same place from any project, so one answer
  covers every project that writes it the same way, with either kind of slash. A project group's file is read
  the same way.
- **Until you answer, that server isn't started for the project and is told nothing about it**: not its documents, not
  its folders or any folder holding one, not the path of a member or project it didn't open, not a file of it being
  created, renamed, deleted or changed, and not the project a workspace file is made for. The Language & Debug Servers window
  shows it as waiting for the project's code-trust answer, and its Restart button doesn't start it: a restart isn't an
  answer.
- **A server already told about a project that comes to wait is stopped**, and started again only for what it may still
  be told. That happens when you add a downloaded module to a project the server has open, for instance, or when HexIDE
  recovers a downloaded form after a crash. If that project was all it served, it waits with the project. A server that
  can be told a folder has gone is told that instead, unless it started in that folder or has one of its documents open.
- **HexIDE's own VB6 server serves the project throughout.** It reads the project file's entries as text and opens none
  of the paths they name. An entry in `lsp-servers.json` that reuses its name with a command of its own is treated as
  someone else's server.
- **HexIDE asks once, as a document of the project opens**, naming the servers, the project and the files that hold it,
  and saying that a Yes doesn't let the code run. **No** is the default button. The document has already gone to
  HexIDE's own server by then. If another code-trust question is up at that moment, HexIDE waits and asks when that one
  is answered.
- **The two questions grant different things, so a downloaded project can be asked twice**: about its language servers
  when it opens, and about running its code at F5. A Yes to a server never lets the code run. A Yes to running the code
  also lets servers be told about those files, so after it you aren't asked about servers, unless the project also names
  a member HexIDE didn't open: running the code allowed its files, not the paths it names elsewhere.
- **A No to a server holds for the session**, until another file comes to hold the project. Nothing is remembered
  between sessions, so if you change your mind, start HexIDE again.

## What counts as "from outside this computer"

| Where it came from | What HexIDE reads |
|---|---|
| A file **Windows** marks as downloaded | The file's Mark of the Web: its `Zone.Identifier` stream, which browsers, mail clients and Explorer's own unzipping write, and which Office reads. Zone 3 (Internet) or 4 (Restricted sites) marks the file. So does a stream that is there but can't be read, or names no zone. Zones 0 to 2 (this computer, the intranet, trusted sites) don't. |
| A file **macOS** quarantines | The `com.apple.quarantine` extended attribute, which Gatekeeper reads. Any value marks the file. |
| A project read from an **Office document** | Always asked about, whatever marks the file: a project whose own file is a Word, Excel, PowerPoint, Access or Visio document. HexIDE can't open those yet; this is in place for when it can. |

The files that count are the project file and each form, module, class, UserControl, property page, UserDocument, designer
and resource file. The last three count only before something other than HexIDE uses them, since HexIDE runs no code from them.
A related document, such as a text file, isn't run, so it isn't asked about. One a `Module=` or `Class=` line names is, before VB6 builds, since VB6
compiles that line's file whatever it's called.

The question opens with HexIDE's own sentence, and gives the project's name only after it, quoted on a line of its own.
A project names itself, so its name never opens the question, and it's cut at 60 characters. Every name shown stays on
one line: a newline reads as a space, and formatting characters, which can reverse or hide part of a name, are removed.
HexIDE never shows what a mark says about where the file came from, such as its `HostUrl`, because whoever supplied the
file wrote that.

## What isn't covered

These are gaps, not guarantees. Code that reaches HexIDE without a mark runs without asking.

- **A server's trial launch.** The Test button in the Language & Debug Servers window starts it, reads what it supports and
  stops it. A watch the server registers in those seconds isn't held back, so it could hear of a held project's file
  changing at a place it named itself.
- **Libraries a project's file names** (`Reference=` and `Object=`), the program its interface stays compatible with
  (`CompatibleEXE32=`) and its program's folder (`Path32=`) aren't checked, so a path to another computer there doesn't
  hold a server (#7607), and a downloaded library isn't asked about.
- **A refused path written with a short name.** A path a project's or group's file names and HexIDE refused is held
  from a server as it's written, made full by its text alone. If it's written with a short 8.3 name, such as
  `PROGRA~1`, and a server is told about that file by its long name, the server is told: matching the two would mean
  reading where the refused path points (#7632).
- **Linux has no download mark.** The system writes none, so nothing is asked about there except an Office document.
- **A mark lost before HexIDE sees the file.** An archive tool that doesn't carry the mark onto what it extracts, a
  copy through a volume that can't hold one (FAT or exFAT on Windows), a `git clone`, or a copy made by a tool that
  drops it: each leaves files HexIDE can't tell from your own.
- **A save to a drive that can't hold a mark.** On Windows, FAT32 and exFAT refuse a mark with ERROR_INVALID_NAME
  (measured 2026-12-21), so a downloaded module saved there loses it. On macOS a FAT drive keeps it, in a `._` file
  beside it (measured the same day).
- **macOS hasn't been tried with a real download.** A test sets the attribute and reads it back, but it runs only on CI's macOS
  job.
- **A file changed on disk after a Yes.** A Yes is for the file by its path, so new content at the same path, read in
  the same session, isn't asked about again. Its mark, if it has one, isn't removed: the file no longer holds what was
  allowed.
