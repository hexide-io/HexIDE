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
- **WHEN** the developer closes it by its close box
- **THEN** the edit stays, and the next save asks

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

### Requirement: A change conflicting with unsaved edits SHALL be resolved by the developer
Where the IDE holds unsaved edits for a changed file, it SHALL NOT discard either version on its own; it
SHALL present the conflict and let the developer choose to take the disk version or keep their edits.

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
- **AND** it stays a conflict while an edit can be half done, with a dialog open, a property's text typed and not entered,
  or a control being dragged

#### Scenario: Keeping local edits
- **WHEN** the developer chooses to keep their edits
- **THEN** the disk content is not applied, and the same change does not prompt again

Both versions are somebody's work and the IDE has no basis for choosing.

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

#### Scenario: An edited file that goes away and comes back
- **GIVEN** a form or module with an unsaved edit, open or not
- **WHEN** its file is deleted, and later comes back, as when a git branch without it is checked out and left again (#8607)
- **THEN** it is treated as a conflict, even where the file holds what it held before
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

