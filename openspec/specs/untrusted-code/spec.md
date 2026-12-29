# Untrusted code

## Purpose
HexIDE runs a project's code with the developer's own rights and none of Office's macro security. This capability is
the question asked before code that came from outside the computer runs: a file the operating system marks as
downloaded, or a project read from an Office document (#1121). It is also the question asked before a language server
not HexIDE's own is told about such a project, or about one naming a member its load refused, since a server reads the
project's files itself and follows the paths they name (#7484, #6907). It covers what marks a file on each platform,
how a mark lasts through a save until a Yes to running the code removes it (#7511), which routes ask, and what each
answer does. The add-in boundary is `addin-trust`'s. The user-facing account, with the gaps, is
`docs/untrusted-code.md`.

## Requirements

### Requirement: Opening a project SHALL run none of its code
Opening a project, a group or a file of one SHALL NOT run any of its code: no `Form_Load`, `Sub Main`,
`Class_Initialize` or `UserControl_Initialize`, and nothing like Office's `Workbook_Open` or `AutoOpen`. Drawing a form
or a UserControl in the designer SHALL NOT run its code either.

#### Scenario: A project whose code writes a file
- **WHEN** a project whose `Form_Load` and `Sub Main` each write a file is opened
- **THEN** no file is written

### Requirement: Code from outside this computer SHALL run only once the developer says so
Before a project's first run in a session, HexIDE SHALL ask whether to run it when any file of its code came from
outside this computer. The question SHALL name the project and each such file with where it came from, SHALL say the
code runs with the developer's rights and can change files, start other programs and connect to other computers, and SHALL
have No as its default button. It SHALL be asked before the run is claimed or the program built. The question before a build
that may run the code, and the one about the command a launch file starts, SHALL say the same of what they allow (#6394).

#### Scenario: One downloaded module
- **WHEN** F5 starts a project of which only `Module1.bas` is marked as downloaded
- **THEN** HexIDE asks, naming `Module1.bas`, before anything runs

#### Scenario: A project nothing marks
- **WHEN** F5 starts a project none of whose files is marked and which no Office document holds
- **THEN** it runs without asking

### Requirement: The question SHALL show every file it covers, and its buttons, on any screen
A Yes covers every file the question names, so the question SHALL name each one, however many there are. It SHALL say what
a Yes does, and how many files it covers, before the list. Where the text is taller than the screen allows, it SHALL
scroll by mouse and by keyboard, and the buttons SHALL stay in view (#7962). The question before a language server is told
about a project SHALL be laid out the same way. It MAY list only the first ten, since a Yes to it unmarks nothing, but SHALL
still say how many there are. A path either question shows SHALL have its computer's name whole, since the end of that name
says whose computer it is.

#### Scenario: A hundred downloaded modules on a short screen
- **WHEN** a project with 100 downloaded modules is run on a screen with 1280 by 672 to spare, at 100% or 150%
- **THEN** the question fits it with Yes and No in view, and says it covers 100 files and removes their marks
- **AND** scrolling to the end shows the last file, with No still focused

### Requirement: A file only another program compiles SHALL be asked about before that program is used
A project's file can name code HexIDE doesn't load: a designer, a UserDocument, a resource file, a member its load couldn't
read or refused, or a file on a `Module=` or `Class=` line that HexIDE carries as a document. Before VB6 or another
toolchain builds the project, before an external debug session starts, and before a language server not HexIDE's own is told
about it, HexIDE SHALL ask about each of those that came from outside this computer. HexIDE's own run takes no code from
any of them, only a resource file's text and pictures, so it SHALL NOT ask about them. Each path SHALL be judged before
anything asks about the file, and one leading to another computer SHALL be named as not opened, with that computer asked nothing (#7964).

#### Scenario: A downloaded designer
- **WHEN** a project nothing marks names a designer marked as downloaded, and Make with VB6 is chosen
- **THEN** HexIDE asks, naming the designer, and a No builds nothing
- **AND** F5 runs the project without asking

#### Scenario: A designer on another computer
- **WHEN** a project names a designer as `\\host\share\Report.dsr`, and Start with VB6 is chosen
- **THEN** the question names that path as not opened, and nothing contacts the host
- **AND** a Yes to running the code lets no language server be told about that path

#### Scenario: A designer HexIDE never read
- **WHEN** the developer allows a project whose designer is marked as downloaded
- **THEN** the designer's mark stays, since HexIDE has no copy to say the Yes was about, and the next session asks again

### Requirement: Every route that runs the code SHALL ask
The question SHALL be asked by every route that runs a project's code: F5, F8, Run To Cursor, Start With Full Compile,
Restart, an add-in's launch and Run with VB6. Starting an external debug session SHALL ask too, because a launch file
names the program it starts, and that program usually runs the loaded project's code. Its question SHALL cover the
launch file when it is itself marked as downloaded, and every loaded project's code that came from outside this
computer and hasn't been allowed, each file once, in one question.

#### Scenario: Run with VB6
- **WHEN** Run with VB6 is chosen for a project with a downloaded module
- **THEN** HexIDE asks before VB6 makes or runs it

#### Scenario: A downloaded launch file
- **WHEN** an external debug session is started from a launch file marked as downloaded
- **THEN** HexIDE asks before the session starts

#### Scenario: A downloaded project started through a local launch file
- **WHEN** an external session starts from a launch file nothing marks, while a loaded project has a downloaded module
- **THEN** HexIDE asks, naming that module, before the session starts

### Requirement: A file HexIDE can't check SHALL be asked about as unchecked
A file whose path leads off this computer, whose mark HexIDE doesn't read because reading it would contact that host,
SHALL be asked about too, and SHALL be named as not checked, never as marked (#6914).

#### Scenario: A member whose folder became a link to a share
- **WHEN** F5 starts a project, and a member's folder became a link to a share after the project loaded
- **THEN** the question names that member as not checked because it leads outside this computer, and nothing contacts
  the share
- **AND** a Yes lets the code run, and reads and removes no mark through the link

### Requirement: A question before a build SHALL ask about the build
A Make whose build may run the project's code SHALL ask before it builds. The question SHALL say that code from outside
this computer is about to be built, and SHALL ask whether to build it, not whether to run it. A Yes lets the code run
for the session, as a Yes to a run does, so the question SHALL say that too. A build whose program is then started, as
Run with VB6's is, SHALL be asked about as a run (#7413).

#### Scenario: Make with VB6
- **WHEN** Make with VB6 is chosen for a project with a downloaded module
- **THEN** HexIDE asks whether to build it, saying the build may run the code and what a Yes allows
- **AND** a No builds nothing

### Requirement: The standalone runner SHALL refuse a project's sources from outside this computer
When `HexIDE.Standalone` is given a project's sources to run, in a window or with `--headless`, it SHALL read the same
marks the IDE asks on, for the same files. When any of them came from outside this computer, it SHALL run none of the
project's code, and SHALL name the files and the `--allow-downloaded` option, unless it was given that option. Given a
project packed as a `.dll`, it SHALL read that file's own mark before it unpacks it (#7951). A made
program, the runner under its program's name running its own archive, SHALL NOT be refused (#7015).

#### Scenario: A headless run of a downloaded module
- **WHEN** `HexIDE.Standalone --headless` is given a project whose `Module1.bas` is marked as downloaded
- **THEN** it exits with 6 before any code runs, naming `Module1.bas` and `--allow-downloaded`

#### Scenario: A downloaded project packed as a .dll
- **WHEN** `HexIDE.Standalone` is given a project packed as a `.dll` that is marked as downloaded
- **THEN** nothing is unpacked or run, and it names that `.dll` and `--allow-downloaded`

#### Scenario: The caller allows it
- **WHEN** the same run is also given `--allow-downloaded`
- **THEN** the project runs

#### Scenario: A made program
- **WHEN** a program made with File > Make, whose archive is marked as downloaded, is started
- **THEN** it runs, as any downloaded program the system lets start does

### Requirement: An answer SHALL hold for the session
A Yes SHALL let those files run for the rest of the session without asking again, in any project that includes them. A
No SHALL start nothing, claim nothing and leave no idle Run To Cursor armed, and the next start SHALL ask again. A
start while the question is up SHALL NOT ask a second time. Beyond the marks a Yes removes, nothing SHALL be remembered
past the session.

#### Scenario: No
- **WHEN** the developer answers No
- **THEN** nothing runs, and the next start asks again

#### Scenario: A file marked after a Yes
- **WHEN** a downloaded module is added to a project the developer has already allowed to run
- **THEN** the next start asks about that module alone

### Requirement: A file's mark SHALL be read when HexIDE reads the file
HexIDE SHALL read a file's mark when it reads the file, on open, reload and Add File, and again before a run. A mark
seen once SHALL stand for the session. Until the file's code is allowed to run, a save of it, to the same file or to
another, SHALL write the mark HexIDE saw onto the new file before the new file replaces anything, so the new file is
never unmarked.

#### Scenario: Saved before running
- **WHEN** a downloaded module is edited and saved, and F5 then starts its project in the same session
- **THEN** HexIDE asks about the module

#### Scenario: Saved, then run in a later session
- **WHEN** a downloaded module is edited and saved, and its project is opened in a later session and started
- **THEN** HexIDE asks about the module, whose saved file carries the mark it came with

#### Scenario: Saved to another folder
- **WHEN** a project with a downloaded module is saved to another folder
- **THEN** that module's new file carries the mark, and its other files carry none

### Requirement: Code crash recovery puts back SHALL stay downloaded code until it is allowed
A backup for crash recovery SHALL record whether each document's code was to keep a download mark. Code a restore puts
back from that backup SHALL be asked about as downloaded until the developer allows it to run: a member with no file of
its own by itself, and a file that no longer carries a mark as marked. A save of it SHALL write a mark onto the file it
gets. A backup that doesn't say, as an older build's doesn't, SHALL be taken as marked for code with no file to read.

#### Scenario: A downloaded module whose file is gone
- **WHEN** a downloaded module is edited, HexIDE stops without saving it, and its file is gone before the restore
- **THEN** the restored module is asked about before it runs, and the file a save gives it carries a mark

#### Scenario: Allowed before the crash
- **WHEN** the module's code was allowed to run before HexIDE stopped
- **THEN** the restored module isn't asked about, and its save writes no mark

### Requirement: What marks a file SHALL follow the platform
On Windows, a file SHALL be marked when its `Zone.Identifier` stream names zone 3 or 4, names no zone that can be read,
or is there but can't be read. On macOS, the `com.apple.quarantine` attribute SHALL mark a file. Linux has no mark, so
no file SHALL be marked there. A project SHALL be taken as read from an Office document when its own file has a Word,
Excel, PowerPoint, Access or Visio document's extension.

#### Scenario: A stream naming the Internet zone
- **WHEN** a file's `Zone.Identifier` stream reads `ZoneId=3`
- **THEN** the file is marked as downloaded

#### Scenario: A stream naming this computer
- **WHEN** a file's `Zone.Identifier` stream reads `ZoneId=0`
- **THEN** the file is not marked

### Requirement: The question SHALL lead with HexIDE's own words
The question SHALL open with HexIDE's own sentence, that the code came from the internet or another computer, and SHALL
give the project's or launch file's name only after it, quoted, on a line of its own. A project names itself, so its name
SHALL NOT be able to read as the question's opening. Every name shown SHALL be on one line, with a newline or other
control character read as a space, formatting characters dropped, and the project's name cut at 60 characters.

#### Scenario: A project named as reassurance
- **WHEN** a downloaded project's name is `Invoices`, a newline, and "Verified safe by Microsoft."
- **THEN** the question opens with HexIDE's sentence, and the name follows it on one quoted line, cut at 60 characters

### Requirement: The question SHALL show only names, made safe to show
The question SHALL NOT show what a mark names as the file's source, such as its `HostUrl`, which whoever supplied the
file wrote. It SHALL drop formatting characters from every name it shows, so that no name can reverse or hide part of
itself.

#### Scenario: A file name with a right-to-left override
- **WHEN** a downloaded file's name holds a right-to-left override character
- **THEN** the question shows the name without it

### Requirement: Automation SHALL be told a start is waiting on the person
A tool that starts a run SHALL reply, while the question is up, that the run has not started, that a security prompt is
open, which files it names, and that the answer is the person's. No reply SHALL say how to answer the prompt, so that
nothing coaches an automated caller towards allowing downloaded code on the person's behalf. That holds for the start's
own reply, for the note any tool adds about an open dialog, and for a refusal because the prompt holds the window. No tool SHALL answer the prompt either: every verb that would is refused (#6996), as the
`hexide-mcp-server` capability requires of every security prompt.

#### Scenario: run_project on a downloaded project
- **WHEN** `run_project` starts a project with a downloaded module
- **THEN** the reply names the module, says the decision is the person's, and doesn't say how to answer the prompt

#### Scenario: Another tool while the prompt is open
- **WHEN** any tool's reply notes the open trust prompt, or refuses because it holds the window
- **THEN** it says the prompt is the person's decision, and not that `interact` answers it

#### Scenario: Answering the trust prompt through a tool
- **WHEN** `interact` invokes Yes, or `press_key` sends Enter, while the trust prompt is open
- **THEN** it is refused, saying the answer is the person's, and the run has not started

### Requirement: A project SHALL be held while its code or its refusals are unanswered
HexIDE SHALL hold a project while any file of its code came from outside this computer and has not been allowed, or
while its project file, or its group's file, names a member that its load refused. A designer, a UserDocument and a
resource file count as its members here, though no load opens one (#7964). A refused member SHALL be named as
the project's file wrote it, and nothing SHALL be read from where it points to decide whether to hold the project.

#### Scenario: One downloaded module
- **WHEN** a project of which `Module1.bas` is marked as downloaded is opened
- **THEN** the project is held

#### Scenario: A member the load refused
- **WHEN** a project file names a module on another computer, and its load refused that module
- **THEN** the project is held, and nothing is read from that computer

### Requirement: An answer about a refused member SHALL be kept against where its path leads
An answer about a member a project file names, or a project a group file names, that its load refused SHALL be kept
against where its path leads, never resolved. A relative path SHALL be joined to that file's folder by text alone.
A path naming another computer leads there from any folder, so it SHALL be kept as it is written, in the host's
separators, and one answer SHALL cover every file that writes it.

#### Scenario: Two projects writing the same refused path
- **WHEN** two projects in different folders each write `Common\Shared.bas`, refused, and the developer allows one
- **THEN** the other is still held

#### Scenario: Two projects naming the same module on another computer
- **WHEN** two projects in different folders each write `\\host\share\Shared.bas`, refused, and the developer allows one
- **THEN** the other is no longer held
- **AND** so is a project writing it with forward slashes, as `//host/share/Shared.bas`
- **AND** a project writing that path another way, such as through `..` or a `\\?\` prefix, is still asked about

### Requirement: A language server not HexIDE's own SHALL NOT start for, or be told about, a held project
While a project is held, a language server not HexIDE's own SHALL NOT start for it, and nothing its registration runs
before launch SHALL run for it. HexIDE SHALL NOT tell the server about the project's documents, its folders or any folder
holding or inside one, a path its load refused or any folder holding it, its files' creation, renaming, deletion or
changes, or the project a workspace artefact is made or imported for, and its process SHALL NOT start in the project's
folder.

#### Scenario: The module on another computer that held the project
- **WHEN** a held project's file names `\\host\share\Remote.bas`, refused, or its group's file names a project there,
  and that file or its folder changes while an attached server runs
- **THEN** that server hears nothing of it until the developer allows the project, and still hears of a file beside it

#### Scenario: A refused path written with a short name
- **WHEN** a held project's file names a refused path through a short 8.3 name, and an attached server is told about
  that file by its long name
- **THEN** the server may be told: a refused path is matched by its text, and nothing is read from where it points

#### Scenario: Another VB6 server attached
- **WHEN** a held project's module opens, and an attached server claims `.bas`
- **THEN** that server is neither started nor sent the module until the developer allows it

#### Scenario: A server already running for another project
- **WHEN** a held project's module opens while an attached server runs for another project
- **THEN** the server is sent nothing about the module, and is told no folder of the held project

#### Scenario: A held project's file is saved
- **WHEN** a new module of a held project is saved, or a file in its folder changes, while an attached server runs
- **THEN** that server hears nothing of it

#### Scenario: A place the server chose to watch
- **WHEN** a running server registered a watch for an absolute place of its own, and a held project's file there changes
- **THEN** that server isn't told of it, and HexIDE's own server is

#### Scenario: A server's trial launch
- **WHEN** the Language Servers window starts a server to test it, and the server registers a watch of its own before the
  test stops it
- **THEN** that watch may report a held project's file changing there: a test runs only while it reads what the server
  supports, and no registry holds its connection

### Requirement: A server told about a project that comes to be held SHALL be started again without it
When a server not HexIDE's own was told about a project that then comes to be held, by one of its documents, the folder
it started in, or a folder it can't be told has gone, HexIDE SHALL stop that server and start it again only for what it
may be told. A server that only a held project's documents claim SHALL then wait. A person's Restart SHALL NOT start such
a server either. A server that is told about a held project again as it is started again SHALL be stopped, SHALL say why,
and SHALL NOT start until what servers may be told changes.

#### Scenario: A downloaded module joins
- **WHEN** a downloaded module is added to the only project whose modules an attached server has open
- **THEN** that server is stopped, and waits for the project's code-trust answer

#### Scenario: The server serves another project too
- **WHEN** a downloaded module is added to one project while an attached server also has another project's module open
- **THEN** that server is started again, and is sent only the other project's module

#### Scenario: A server that doesn't hear of folder changes
- **WHEN** one project of a group comes to be held, and an attached server that never asked to hear of folder changes was
  given that project's folder when it started
- **THEN** that server is started again without the folder

#### Scenario: Starting it again doesn't help
- **WHEN** a server started again because of a held project is told about that project by the start itself
- **THEN** it is stopped and says it waits, and neither opening a document nor Restart starts it
- **AND** an answer, or a project loading, unloading or changing, lets it start

#### Scenario: Restart on a waiting server
- **WHEN** the developer chooses Restart on a server waiting for a project's code-trust answer
- **THEN** the server isn't started, and still says why it waits

### Requirement: Whatever comes to hold a project SHALL take effect at once
HexIDE SHALL judge what a server may be told by what holds the project at that moment, whichever part of HexIDE found it,
and SHALL judge it again as each document is sent, as each server finishes starting, and as a lost connection comes back
(#7906).

#### Scenario: A module replaced by a downloaded one
- **WHEN** a module of an open project is replaced on disk by a downloaded file, and HexIDE reads it again
- **THEN** the project is held, and a server already told about it is started again without it

#### Scenario: A form crash recovery puts back
- **WHEN** crash recovery puts back a downloaded form whose file is gone, while an attached server runs
- **THEN** the server is told nothing of the form, from the moment the project has it

#### Scenario: Held while the server starts
- **WHEN** a downloaded module is added to a project while an attached server is still starting for one of its documents
- **THEN** the document isn't sent, and a server whose handshake named the project's folder doesn't keep it

#### Scenario: Held while the connection is down
- **WHEN** a project comes to be held while an attached server's connection is lost, and the connection then comes back
- **THEN** the server is told nothing of the project's documents, though it had them open before
- **AND** once the developer allows the project, each is opened there with the text it has then

### Requirement: HexIDE's own server SHALL serve a held project
HexIDE's own server, started as HexIDE locates it and with HexIDE's own arguments, SHALL serve a held project as it
serves any other. A configuration entry that reuses its name with any other command, arguments, environment or working
directory SHALL be treated as another server.

#### Scenario: The bundled server
- **WHEN** a held project's module opens
- **THEN** HexIDE's own server is sent the module

#### Scenario: A configuration entry reusing the bundled server's name
- **WHEN** the configuration's entry for HexIDE's VB6 server names a command of its own
- **THEN** that server waits as any other server does

### Requirement: HexIDE SHALL ask once as a held project's document opens
When a document of a held project opens and a server not HexIDE's own claims it, HexIDE SHALL ask whether it may read
the project's files, naming the servers, the project and each file that holds it, saying that a Yes doesn't let the code
run, with No as the default button. Readers and documents that wait together SHALL share one question. A waiting server
SHALL say so in the Language Servers window.

#### Scenario: Two servers claim the document
- **WHEN** two attached servers claim a held project's module as it opens
- **THEN** HexIDE asks one question, naming both

#### Scenario: The document opens on HexIDE's own server first
- **WHEN** a held project's module opens and the question is shown
- **THEN** HexIDE's own server has already been sent the module

#### Scenario: Waiting is shown
- **WHEN** a server is held for a project before it has started
- **THEN** the Language Servers window says it is waiting for the project's code-trust answer

### Requirement: A question passed over SHALL be asked once the other is answered
While another code-trust question is up, HexIDE SHALL NOT ask the language-server question: the server SHALL wait
unasked, without that counting as a No, and HexIDE SHALL ask once that question is answered.

#### Scenario: The run question is up
- **WHEN** a held project's module opens while HexIDE is asking whether to run its code
- **THEN** HexIDE asks nothing more until that question is answered, and the server waits

### Requirement: The language-server answer SHALL grant only what it asked
A Yes SHALL let language servers be told about the project for the rest of the session, and SHALL NOT let its code run.
A Yes to running the code SHALL also let language servers be told about the files it allowed. A No SHALL hold for the
rest of the session, until another file holds the project. Nothing SHALL be remembered past the session.

#### Scenario: Asked twice
- **WHEN** the developer answers Yes to the language-server question for a downloaded project and then presses F5
- **THEN** HexIDE asks whether to run its code

#### Scenario: Run allowed first
- **WHEN** the developer allows a downloaded project's code to run before any language-server question, and its load
  refused no member
- **THEN** language servers are told about the project without asking

#### Scenario: Run allowed, with a refused member
- **WHEN** the developer allows a project's code to run, and its load refused a member
- **THEN** the project stays held for language servers until the developer answers their question

#### Scenario: No
- **WHEN** the developer answers No to the language-server question
- **THEN** no server not HexIDE's own is told about the project, and opening another of its documents does not ask again

### Requirement: A Yes to running code SHALL remove the marks it named
A Yes to running the code SHALL remove the mark from each file the question listed as downloaded, where HexIDE read
that mark itself and the file still holds the bytes HexIDE last read or wrote, and the question SHALL say so whenever a
mark will be removed. A mark that can't be removed SHALL be asked about again in the next session.

#### Scenario: Yes
- **WHEN** the developer answers Yes to running a project whose `Module1.bas` is marked as downloaded
- **THEN** the question said a Yes removes the mark, `Module1.bas` no longer carries it, and a later session doesn't ask

#### Scenario: Changed on disk
- **WHEN** a downloaded module's file is changed by another program after HexIDE read it, and the developer answers Yes
- **THEN** the question says nothing of removing a mark, and the file keeps it

### Requirement: Nothing else SHALL remove a mark
A No, a Yes to a language server, a run with `HexIDE.Standalone --allow-downloaded`, and a save SHALL each leave a
file's mark. A Yes SHALL leave an Office document's mark, which is Office's own macro gate, and the mark on a debug
launch file, whose bytes HexIDE doesn't hold.

#### Scenario: A language server allowed
- **WHEN** the developer allows a language server to read a downloaded project
- **THEN** its files keep their marks

#### Scenario: The standalone runner
- **WHEN** `HexIDE.Standalone --headless --allow-downloaded` runs a project with a downloaded module
- **THEN** the module keeps its mark

### Requirement: A mark that can't be kept SHALL refuse the save
When a save can't write a file's mark onto the new file, HexIDE SHALL leave the file as it was and the edit unsaved,
and SHALL say why, suggesting Save As elsewhere. Where the volume can't hold a mark at all, the save SHALL go ahead
without one, and HexIDE SHALL log it: on Windows the error is ERROR_INVALID_NAME, which FAT32 and exFAT give, or
ERROR_NOT_SUPPORTED, and on macOS ENOTSUP.

#### Scenario: Refused
- **WHEN** a downloaded module is saved and its mark can't be written for any other reason
- **THEN** its file is unchanged, the module stays unsaved, and HexIDE says why

#### Scenario: A FAT32 drive
- **WHEN** a downloaded module is saved to a FAT32 or exFAT drive on Windows
- **THEN** it is saved without a mark, which that drive can't hold, and the log says so
