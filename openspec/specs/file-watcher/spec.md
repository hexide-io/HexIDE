# file-watcher Specification

## Purpose
Define what happens when a project's files change on disk while the IDE has them loaded.

VB6 predates the workflow that makes this necessary. Today a developer switches branches, pulls, or edits a
file in another editor while the IDE is open, and an IDE holding a stale copy does not merely show the wrong
text — it writes that stale copy back over the change on the next save. That is silent data loss with no
error and no prompt, and it is the reason this exists.
## Requirements
### Requirement: Externally changed files SHALL be detected while loaded
The IDE SHALL detect when a loaded project's source files or their binary companions are modified on disk by
anything other than the IDE itself, whether or not the file is open in a tab.

#### Scenario: A file changed by another tool
- **WHEN** a loaded file is modified on disk by another process
- **THEN** the IDE detects it

#### Scenario: A file that is not open
- **WHEN** the changed file is loaded but has no open tab
- **THEN** it is detected in the same way as an open one

#### Scenario: A program that saves by renaming
- **WHEN** another program saves a loaded file by renaming the old one away and putting a new one in its place
- **THEN** it is detected as a change to that file, whether or not a program is running (#8538)

Restricting detection to open tabs would leave the dangerous case uncovered. A branch switch rewrites files
the developer is not currently looking at, and those are precisely the ones whose staleness goes unnoticed
until a save destroys the change.

### Requirement: A carried file SHALL be followed while it is open
The IDE SHALL detect a change made outside it to a file the project carries, such as a `README.md` or a `.py`, from when
the file is opened in an editor, wherever the project keeps it. With nothing unsaved in it, its editor SHALL take the new
text by itself, replacing only what differs. With an unsaved edit, it SHALL be asked about with the other conflicts.

A closed one isn't followed. HexIDE holds no copy of it to go stale, and opening it reads the file. A folder that's watched for a
carried file alone SHALL have nothing else in it read.

Once an edit is kept over a version of the file, nothing in the editor SHALL count as saved until the file is seen to hold it, or a
save writes it. An edit undone to a text that was kept over is unsaved too, since the file can have changed again or gone.
That answer was about the edit. So once an Undo has brought back the text from before it, a save SHALL ask about the file once more, whatever has been typed since,
unless a Redo has brought back what was kept (#8852).

After every answer the editor SHALL look at the file again, until the text in it was made from what the file holds, or was kept over
that. A version SHALL be told by what the file holds, so HexIDE's own writes need no other mark. A file that can't be read just now
SHALL count as unknown: the edit and the question it's owed stay, and the IDE looks again for a while.

#### Scenario: git changes an open README
- **WHEN** an open carried file with nothing unsaved in it changes on disk
- **THEN** its editor shows the new text, without a question, and the caret stays with the text it was in

#### Scenario: An edited carried file changes
- **WHEN** an open carried file with an unsaved edit changes on disk
- **THEN** the developer chooses between the file and the edit, and the file isn't written until a save

#### Scenario: The answer covers what was asked
- **WHEN** the file changes again while its question is up, or another project's editor of it holds an edit made since the change
- **THEN** Keep My Changes accepts only the version the question was about, and neither answer touches the other editor
- **AND** the later version is asked about too, unless it holds the text that's in the editor

#### Scenario: The edit grows while its question is up
- **WHEN** the text in the editor has changed since the question was put, and the answer is Reload from Disk
- **THEN** nothing is discarded, and the developer is asked about the text as it is now

#### Scenario: The edit is undone while its question waits
- **WHEN** the question waits for HexIDE's window, and the edit is undone to the text the file last held
- **THEN** the editor takes the file's text, with no question

#### Scenario: Reload is chosen and the file can't be read
- **WHEN** the answer is Reload from Disk, and another program has the file locked, or has deleted it to write it again
- **THEN** the text stays until the file can be read, and the editor takes it then without a second question
- **AND** where something was typed meanwhile, or the developer saves, the text isn't given up any more

#### Scenario: Another program holds the file open
- **WHEN** a carried file that changed can't be read yet
- **THEN** its editor keeps its text, and takes the change or asks about it once the file can be read

#### Scenario: The question is closed without an answer
- **WHEN** the developer chooses Cancel, presses Escape, or closes it with its X
- **THEN** the edit stays, and the next save asks
- **AND** the same version doesn't bring the question back by itself, and a later one does

#### Scenario: A carried file changes while an edit can be half done
- **WHEN** an open carried file changes while a dialog is open, a property's text is typed and not entered, or a control is being dragged
- **THEN** its editor takes the change, or asks about it, once that is over

#### Scenario: A file one project compiles and another carries
- **WHEN** both hold an unsaved edit of it and it changes on disk
- **THEN** neither edit is discarded until the developer chooses

### Requirement: Saving a carried file SHALL ask before it replaces an outside change
Where a carried file is not as its editor last read or wrote it, saving SHALL ask first: Reload from Disk, Keep My Changes,
or Cancel, which leaves the file and the edit as they are. It SHALL ask whether or not changes are being watched, since a
save is where one would be lost. A file that is gone SHALL be written without a question.

#### Scenario: A save finds the file changed
- **WHEN** a carried file is saved after another program changed it
- **THEN** nothing is written until the developer chooses Keep My Changes

#### Scenario: The file changes again while the question is up
- **WHEN** the developer keeps their edit and the file has changed once more
- **THEN** the save asks about that change too

#### Scenario: The file changes in the last moment of a save
- **WHEN** another program writes the file after the save has looked at it, and before the new text is in its place
- **THEN** the save asks about that change like any other, and the file is as the other program left it until then

#### Scenario: A save meets a question that's already there
- **WHEN** a carried file is saved while the question about its change is on the screen
- **THEN** the one answer is for both, and no second question is asked
- **AND** a question that was still waiting for the window is asked by the save instead, and so is any that follows it

#### Scenario: The tab closes, or the file moves, while its save waits
- **WHEN** a save is waiting for an answer and the editor closes
- **THEN** nothing is written, and the save ends
- **AND** where the file moved instead, the save is judged again and lands where the file is now

### Requirement: Reloading a file includes its binary companion
A companion binary SHALL be re-read with the file that owns it, since the two are one unit and reconciling
either alone leaves them disagreeing.

#### Scenario: Reloading a file with a binary companion
- **WHEN** a file has been reloaded from disk
- **THEN** a companion binary is re-read with the file that owns it

### Requirement: Directory watches follow loaded source paths
The IDE SHALL keep watches on the directories holding loaded forms and modules, including subfolders and
shared directories outside the project folder. It SHALL update those watches when documents are added,
removed or repointed, including first save and Save As, and release the directories actually attached when
a project unloads. Projects sharing a directory SHALL retain detection until the last user releases it.

#### Scenario: Saving a new project or moving its files
- **WHEN** a loaded project's first save or Save As assigns new source paths
- **THEN** changes at the new paths are detected and directories no longer used are released

#### Scenario: Adding or removing a source document
- **WHEN** a form or module is added, removed or assigned a different path
- **THEN** the watched directories reflect the current loaded source paths

#### Scenario: Unloading after relocation
- **WHEN** a project is unloaded after its paths change
- **THEN** all its attached directories are released without stopping watches required by another project

### Requirement: The IDE's own writes SHALL NOT be treated as external changes
A change the IDE itself made SHALL NOT be reported as an external change.

Every save would otherwise raise the very prompt this feature exists to raise on real conflicts. Beyond the
annoyance, a prompt that appears when nothing happened teaches the developer to dismiss it without reading —
which is exactly the habit that makes the real one useless.

#### Scenario: Saving from the IDE
- **WHEN** the IDE writes a file it is watching
- **THEN** no external change is reported

### Requirement: A change with no unsaved edits SHALL be adopted silently
Where the IDE has no unsaved edits for a changed file, it SHALL reload from disk without prompting, updating
any open editor and designer.

There is nothing to decide. The developer has no work to lose, so a prompt asks them to confirm the only
sensible outcome — and a branch switch touching thirty files would ask thirty times. Silent adoption is what
makes the feature invisible in the common case, which is what a good version of this feels like.

#### Scenario: Pulling changes with no local edits
- **WHEN** files change on disk and the IDE holds no unsaved edits for them
- **THEN** they are reloaded silently and any open views show the new content

#### Scenario: A not-open module with non-ASCII source or a byte-order mark
- **WHEN** an untouched `.bas` or `.cls` changes on disk while no window is open for it
- **THEN** its reconstructed model is compared to the recorded bytes in the module's retained source encoding,
  including its byte-order mark, and it is reloaded silently

#### Scenario: A not-open UserControl or PropertyPage
- **WHEN** a `.ctl` or `.pag` changes on disk while no window is open for it
- **THEN** the project service's render comparison decides whether it has unsaved edits, including its designer
  and code, just as for a not-open form

#### Scenario: A form's own properties change
- **WHEN** a form open in the designer gets a new caption, client size or background colour from another program
- **THEN** the designer draws the form with them, and draws what the developer changes in the Properties window next (#8636)
- **AND** the Form Layout window shows the form's new size

### Requirement: A change conflicting with unsaved edits SHALL be resolved by the developer
Where the IDE holds unsaved edits for a changed file, it SHALL NOT discard either version on its own; it
SHALL present the conflict and let the developer choose to take the disk version or keep their edits.

#### Scenario: What was kept is undone
- **GIVEN** a form or module that was kept over another program's version, or whose question was closed without an answer
- **WHEN** the edit is undone
- **THEN** it still counts as unsaved and its window shows so, until it's saved or read again, since the file holds something else (#8852)
- **AND** nothing is read by itself, so Redo can bring the edit back
- **AND** the next save asks about the file once more before it writes over it, also when something else was typed after the undo
- **AND** a Redo to just what was kept brings the answer back, and that save doesn't ask
- **AND** crash recovery's backup of it names the version its text was read from, so that restoring it says that the file has changed, and the save after that asks

#### Scenario: Something is typed while the file is read
- **WHEN** a form or module is edited after its reload began and before its file has been read, whether it was untouched or Reload was chosen for it
- **THEN** the edit stays, nothing is taken from the file, and the change is asked about like any other conflict (#9081)

#### Scenario: A conflict
- **WHEN** a file with unsaved edits changes on disk
- **THEN** the developer is asked whether to take the disk version or keep their edits, and neither is discarded until they choose

#### Scenario: Open code applied to the model without saving
- **WHEN** an open module or form's edited code is copied into its model without saving, and its file changes externally
- **THEN** the model's unsaved changes still make it a conflict, even though the editor and model now agree
- **AND** after saving those edits, a subsequent external change is adopted silently if there are no further edits

#### Scenario: A form saved from the designer
- **WHEN** a form, UserControl or property page was edited in the designer and saved, and its file changes externally
- **THEN** the change is adopted silently, although the designer can still undo the saved edit
- **AND** an edit, an Undo or a Redo that leaves the designer different from what was saved makes it a conflict

#### Scenario: An edit that can be half done
- **WHEN** a file changes externally while a dialog is open, a property's text is typed and not entered, or a control is
  being dragged (#8579)
- **THEN** nothing is reloaded or asked until that is over, and the change is then judged like any other
- **AND** what was accepted, entered or moved by then is an unsaved edit

#### Scenario: Keeping local edits
- **WHEN** the developer chooses to keep their edits
- **THEN** the disk content is not applied, and the same change does not prompt again

#### Scenario: The file changes again while the question is open
- **WHEN** a file changes again before the developer answers with Keep My Changes
- **THEN** the answer counts for the version the file had when the question opened
- **AND** the later version is a question of its own, from the watcher or from a save that comes first

#### Scenario: One version, one question
- **WHEN** a file is written again with the same contents while the question about them is open
- **THEN** the developer isn't asked about them a second time

#### Scenario: Choosing neither
- **WHEN** the developer chooses Cancel, presses Escape, or closes the question with its X (#8635)
- **THEN** nothing is reloaded or written, and the next save of each file asks before it writes over the disk version
- **AND** the version that was asked about does not bring this question back, and a later one does, also one that came while
  the question was open

Both versions are somebody's work and the IDE has no basis for choosing.

### Requirement: Each project's copy of a changed file SHALL be judged on its own
Where several loaded projects list the changed file, each has its own copy of it (#2756). The IDE SHALL reload every copy
without unsaved edits, and SHALL ask about the others, naming each with its project (#8741). A copy left behind by No to
updating it SHALL be asked about too, since its text is in no file any more. A copy that can't be read again SHALL NOT keep
the others from it.

#### Scenario: Neither project has unsaved edits
- **GIVEN** a group whose two projects list one module
- **WHEN** another program changes its file
- **THEN** both copies hold the new text, and a later save from either asks nothing about that change

#### Scenario: One project has unsaved edits
- **WHEN** another program changes a shared file that only the second project has edited
- **THEN** the first project's copy is reloaded, and the developer is asked about the second's alone
- **AND** after Keep, a save of it still asks before it writes over what the other program wrote

#### Scenario: The file changes again while the question is open
- **WHEN** a shared file that was asked about changes once more before the answer
- **THEN** the developer is asked about the new version next, and Keep speaks only for the one it was asked about

#### Scenario: Neither choice for a shared file
- **WHEN** the question about a shared file is closed with neither choice made (#8635)
- **THEN** that version doesn't bring it back for the copies it was about, and a save of each asks before it writes over the file

#### Scenario: Half of the copies are read when an edit begins
- **WHEN** an edit that can be half done begins after one project's copy was read, and before the others were judged
- **THEN** no other copy is reloaded without a question, and what was still to be asked is asked once the edit is over

### Requirement: A module read again SHALL take the name in its file
A checkout, a merge or VB6 can rename a module in its file. Reading the file again SHALL take that name, whichever way it
came to be read again: silently, by Reload, or by updating another project's copy (#8587). The project, its tabs, its line
in the project file, and its breakpoints and bookmarks SHALL follow. Where the project can't use the name, because a form or module has it or it isn't a valid
one, the module SHALL keep its own and count as unsaved, and the IDE SHALL say so. Files that changed together SHALL all be
read before a name is refused. A project whose file on disk already holds what a save would write SHALL NOT count as unsaved.

#### Scenario: Renamed by another program
- **WHEN** the file of a loaded class changes, and its `Attribute VB_Name` with it
- **THEN** the project calls the class by the new name, and a later save keeps that name in the file

#### Scenario: Reload over a rename that wasn't saved
- **WHEN** a module was renamed in the IDE and not saved, its file changes, and the developer chooses Reload
- **THEN** the module has the name in the file again

#### Scenario: The name is taken
- **WHEN** a module's file changes to a name that another module of the project has
- **THEN** the rest of the file is taken, the module keeps its name and shows as unsaved, and a message says that the next
  save writes that name into the file
- **AND** the message waits, as the question about changed files does, until HexIDE's window is active, and it comes after that
  question, whose answer can set the name free

#### Scenario: A name passed on
- **WHEN** one change renames `Two` to `Three` and `One` to `Two`, in two files
- **THEN** both modules have the names in their files, whichever was read first
- **AND** where an edit that can be half done has the second file wait, the first one's name waits with it

#### Scenario: The project file was changed as well
- **WHEN** a checkout renames a module in its file and in the project file
- **THEN** closing the project doesn't ask to save it
- **WHEN** only the module's file was renamed
- **THEN** the project counts as unsaved, since its line for the module has the old name

### Requirement: Conflicts arising together are presented once
Multiple conflicts arising together SHALL be presented once rather than one at a time.

#### Scenario: Several conflicts at once
- **WHEN** several files with unsaved edits change together
- **THEN** they are presented as one decision rather than one prompt per file

Consolidating matters as much as asking: a burst of changes producing one dialog per file is a dialog the
developer clicks through without reading, which converts a careful design back into data loss.

### Requirement: Whether a file has unsaved edits SHALL be decided by comparing renders, not raw bytes
For a file whose format the IDE does not reproduce byte-for-byte, the decision SHALL compare what the IDE
would write now against what it would have written when the file was last loaded or saved, rather than
comparing against the bytes on disk.

#### Scenario: An untouched file the IDE cannot reproduce exactly
- **WHEN** an externally changed file has not been edited in the IDE, but the IDE would not write it
  byte-for-byte as it found it
- **THEN** it is treated as having no unsaved edits, and the change is adopted silently

#### Scenario: A file edited in the IDE
- **WHEN** an externally changed file has been edited in the IDE
- **THEN** it is treated as a conflict

#### Scenario: An edited file that goes away and comes back as it was
- **GIVEN** a form or module with an unsaved edit, open or not
- **WHEN** its file is deleted, and later comes back with the same contents, as when a git branch without it is checked out and
  left again (#8607)
- **THEN** nothing is asked, since nothing on disk has changed, and the edit and its crash backup stay

#### Scenario: An edited file that goes away and comes back changed
- **GIVEN** a form or module with an unsaved edit, open or not
- **WHEN** its file is deleted, and later comes back with other contents
- **THEN** it is treated as a conflict
- **AND** the edit and its crash backup stay until the developer has answered

#### Scenario: An unedited file that goes away and comes back changed
- **GIVEN** a form or module with nothing unsaved, open or not
- **WHEN** its file is deleted, and later comes back with other contents
- **THEN** it is read again without a question

This is what keeps the feature honest about a format the IDE cannot round-trip perfectly. Comparing a fresh
render against the disk bytes conflates two different questions — "did the developer change something?" and
"does our serializer reproduce this file exactly?" — and since the answer to the second is often no, every
untouched file would look edited and every external change would raise a false conflict.

### Requirement: Adopting a change SHALL re-establish the baseline it is compared against
After reloading a file from disk, the IDE SHALL record what it would now write as the new comparison point,
and SHALL re-establish every judgement it had formed about the previous contents — including whether the
file can be reproduced faithfully, and therefore whether it is editable.

#### Scenario: After a silent reload
- **WHEN** a file has been reloaded from disk
- **THEN** it is reported as having no unsaved edits

#### Scenario: A reload that removes the reason a file was read-only
- **WHEN** a form held read-only is changed externally so that it can now be reproduced, and the change is
  adopted
- **THEN** the form becomes editable and the explanation is withdrawn, without the developer reopening it

#### Scenario: A reload that introduces a reason
- **WHEN** an editable form is changed externally so that it can no longer be reproduced, and the change is
  adopted
- **THEN** the form becomes read-only and the reason is shown, without the developer reopening it

Without it the file it just adopted still looks edited: closing the project would prompt to save something
the developer never touched, and the next external change to that file would be reported as a conflict when
there is none. Re-establishing the baseline is what makes adoption a complete operation rather than one that
leaves the file in a permanently suspicious state.

The reproduction verdict is part of that baseline and is the half most easily missed, because adopting the
new contents makes the file look correct while the verdict silently still describes the old ones. It fails
in both directions and both are bad: a file whose problem was fixed elsewhere stays locked with a banner
explaining a reason that no longer applies, and — worse — a file that has just acquired one is presented as
editable and saveable, so the developer is invited to make changes that the save must then refuse.

### Requirement: A project SHALL follow a change to its own project file
When a loaded project's own `.vbp` changes on disk, as when git switches branches, and nothing in the project is unsaved, the IDE
SHALL open the project again from it, with the same checks and questions as File > Open, and SHALL say so in the status bar.
Unsaved counts whatever closing the project would ask about, and a copy of a shared form or module that was kept as it is when another
project's was saved: its text is in no file any more. The project SHALL be closed only once it has been read again.

#### Scenario: Another branch
- **GIVEN** an open project with nothing unsaved
- **WHEN** git switches to a branch whose `.vbp` lists other modules, and whose files differ
- **THEN** the project is opened again once, with that branch's modules and text, in its place in the group
- **AND** its tabs, breakpoints and bookmarks stay, the `.vbp`'s own tab included, and each caret stays with its text
- **AND** what closing a project forgets is lost: undo, its recent edits, and the places that Last Position goes back to
- **AND** the group's other projects lose nothing: their designers keep their undo steps, and a control cut there can be pasted

#### Scenario: Back again
- **GIVEN** a project that has followed a switch to another branch, or that wasn't open at the time
- **WHEN** git switches back, and forth again
- **THEN** it follows each time, whatever was answered about the same version of the file before it was opened

#### Scenario: Where the keyboard is
- **GIVEN** the keyboard in a code window, in a carried file's tab, or in a tool window such as Immediate
- **WHEN** the project, or its group, is opened again in its place, whether HexIDE is the active window or not
- **THEN** the keyboard is there afterwards too, and none of the tabs that open again takes it

#### Scenario: A carried file with the project file
- **GIVEN** an open tab of a file the project carries, with unsaved text in it, typed before the checkout or while it's still running
- **WHEN** the checkout changes that file and the `.vbp`
- **THEN** one question names both. Reload takes both from disk, and doesn't offer the text that was given up to be saved; Keep leaves both

#### Scenario: What opening it has to say
- **GIVEN** a project that names a module which isn't there, and which was said as it was opened
- **WHEN** it's opened again by itself
- **THEN** that isn't said again, and what's new is

#### Scenario: A module another project shares
- **GIVEN** a group whose projects A and B both list `Module1.bas`
- **WHEN** a checkout changes `A.vbp` and `Module1.bas`
- **THEN** A is opened again, and B stays open with its own copy of the module read again
- **AND** B's copy is asked about instead where it has unsaved edits, or was kept as it is when A's was saved

#### Scenario: Files that come after the project file
- **WHEN** the new `.vbp` names a file that isn't there yet
- **THEN** the IDE waits for it for up to 3 seconds before it opens the project again, and for as long as such files keep coming
- **AND** it looks only for files that opening the project may read, so none on another computer
- **AND** the project is opened from the files as they are after the wait

#### Scenario: Reload during a checkout
- **WHEN** Reload is chosen, in this question or in a save's, while git is still writing files that the new `.vbp` names
- **THEN** the IDE waits for them in the same way before it opens the project, and before it opens a group
- **AND** what's typed meanwhile is asked about, also in a form or module that the question named
- **AND** a save, a build, a run or a dialog that begins meanwhile goes first. After a save that wrote the `.vbp` nothing is opened again

#### Scenario: Yes to saving a copy that was kept back
- **GIVEN** a copy of a shared module that was kept as it is when another project's was saved, and that nobody has typed into since
- **WHEN** its project is reloaded, and the developer answers Yes to saving it
- **THEN** the copy is written, once the question about the file on disk is answered Yes too
- **AND** a No there leaves the project open with the copy in it

#### Scenario: A checkout that takes its time
- **GIVEN** a checkout that writes files for longer than that, one after another, each deleted before it's written anew
- **THEN** the project is opened again once, when the folder has been quiet for a moment, or after a minute if it never is
- **AND** until then the open project stays as it is

#### Scenario: Files that are written while it's opened again
- **WHEN** git writes a form, a module or the `.vbp` once more after the IDE has read it for this, in a folder that's new to the project too
- **THEN** that change is followed as any other is

#### Scenario: What's typed while it's opened again
- **WHEN** something is typed into the project before it's closed, or into the `.vbp`'s own tab before that shows the new file
- **THEN** the project's is asked about as other unsaved work is, and the tab's stays there as an unsaved edit of the file as it was,
  so saving it asks

#### Scenario: Not the moment
- **WHEN** the `.vbp` changes while a program runs, a build or a save is under way, a dialog is open, or a control is being dragged
- **THEN** nothing happens until that's over

#### Scenario: A project file that can't be read
- **WHEN** the changed `.vbp` is empty, damaged, or holds git's marks of an unfinished merge
- **THEN** the open project stays as it is, and the status bar says that the file can't be read
- **AND** a save that would write the `.vbp` still asks first
- **AND** one that another program holds, such as git or a virus scanner, is tried again for up to 3 seconds before that
- **AND** all this holds too where the file becomes one while the IDE waits for another file or for an answer

Not followed: a project file an add-in reads and writes, a group file, and a `.vbp` that's gone altogether (#8850).

### Requirement: A changed project file with unsaved work SHALL be one question
Where something in the project is unsaved, the IDE SHALL ask once, Reload or Keep My Changes, naming the `.vbp` and every form and
module that changed with it and has unsaved edits. Projects of a group that change together SHALL share the question.

#### Scenario: Reload
- **WHEN** the developer chooses Reload
- **THEN** the edits in the files the question named are discarded, and the other unsaved files are listed to be saved, as closing
  lists them, before the project is opened again
- **AND** Cancel in that list leaves the project and every edit as they were

#### Scenario: An edited module the branch has deleted
- **GIVEN** unsaved text in Module2, which the new `.vbp` no longer names
- **WHEN** the developer chooses Reload
- **THEN** the list shows it as "Module2 (no longer in the project)"
- **AND** Yes writes its file but adds nothing to the project, which the status bar says, and No discards the text
- **AND** where its file is still there with other contents, writing it asks first, as for any changed file

#### Scenario: Keep My Changes
- **WHEN** the developer chooses Keep My Changes
- **THEN** the project stays as it is, and while it stays open the same version of the `.vbp` isn't asked about again
- **AND** the next save writes the `.vbp` only if the project itself has unsaved changes; otherwise it leaves the branch's there, and
  the status bar says so

### Requirement: Settings the IDE passes through SHALL be taken over without opening the project again
Where a changed `.vbp` differs from the open project only in settings that the IDE keeps as they are written, the IDE SHALL take
those lines over, and everything in the project SHALL stay as it is, unsaved edits included. A line the IDE acts on as it opens a
project, `Object=`, `Reference=` or `CondComp=`, isn't such a setting.

#### Scenario: VB6 makes the program
- **GIVEN** a project with `AutoIncrementVer=1`, whose `.vbp` VB6 writes itself at each Make with the next `RevisionVer`
- **WHEN** its program is made while a module has unsaved text
- **THEN** the project stays open with that text, without a question, and its next save keeps the new `RevisionVer`
- **AND** for a build that HexIDE started, this holds with watching turned off as well (#8505)
- **AND** where the project itself has an unsaved change, such as its description, made before the build or during it, the new `RevisionVer` joins it, unless
  the developer has typed another, or something besides settings has changed in the file

### Requirement: Watching SHALL be optional and SHALL be quiet when the developer is elsewhere
The developer SHALL be able to turn external-change watching off, and a conflict SHALL NOT be raised while
the IDE is not the focused application.

Some workflows rewrite project files constantly and the feature is noise there, so it has an off switch.
Deferring the prompt until the IDE is focused matters more: a modal that appears while the developer is
typing in another window steals focus and takes the next keystroke as an answer to a question they have not
read.

#### Scenario: Changes arriving while the IDE is in the background
- **WHEN** conflicting changes arrive while the IDE is not focused
- **THEN** the prompt waits until the developer returns to the IDE

#### Scenario: Returning to deferred conflicts
- **WHEN** the main window is activated with conflicts waiting, including when the activation event precedes
  the window's active-state update
- **THEN** the IDE shows the consolidated conflict prompt once after the active-state update, without another
  disk change being needed

#### Scenario: Turning watching off
- **WHEN** the developer disables external-change watching
- **THEN** no reloads or prompts occur
- **AND** saving a file that changed outside the IDE still asks first, where its save asks at all

