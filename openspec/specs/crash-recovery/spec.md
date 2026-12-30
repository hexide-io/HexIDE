# crash-recovery Specification

## Purpose
Define how unsaved work survives an IDE that ends without a clean exit: a crash, a kill, a power loss, or a forced
close that discards edits without asking. The IDE keeps a private copy of what has not been saved, separate from the
project's own files, and offers it back the next time it can be placed: at start for a project that was never saved,
and when the project is opened for one that was.

> By reading, a twinBASIC source's unsaved text isn't backed up yet ([#8354](https://github.com/hexide-io/HexIDE/issues/8354)). The
> requirements below are what it should do.

## Requirements

### Requirement: Unsaved work SHALL be backed up without touching project files
The IDE SHALL copy what a save would write for every unsaved document to a private store, within a few seconds of a
change: a form's layout as well as its code. It SHALL do so whether or not the document has a file, and whether or not
its project has ever been saved. It SHALL NOT write to the project's own files other than by explicit save.

A VB6 developer expects the file on disk to be what they last saved. A backup elsewhere keeps that true.

#### Scenario: Editing without saving
- **WHEN** the developer edits and does not save
- **THEN** the content is backed up to the private store and the project's files are untouched

#### Scenario: Closing an editor with unsaved edits
- **WHEN** an editor with unsaved edits is closed without saving
- **THEN** those edits are still backed up

#### Scenario: A project that has never been saved
- **WHEN** the developer works in a new project and saves nothing
- **THEN** the text of each of its documents is backed up

#### Scenario: Typed just before the program starts
- **WHEN** the developer types, starts the program at once, and it runs into a loop that never ends and has no `DoEvents`
- **THEN** what was typed is backed up all the same

### Requirement: A backup that can't be written SHALL be visible
While unsaved work can't be backed up, the status bar SHALL say so and give the reason, until a backup succeeds or nothing is
unsaved (#8591). It SHALL NOT interrupt typing with a dialog. The log SHALL give each reason once. A failed backup SHALL leave the
last good one in place, and no files of its own. Where only one document can't be written, as after a fault in its designer, the
backup SHALL hold that document as it last could be written since it was last saved, beside the others as they are now.

#### Scenario: The disk is full
- **WHEN** a module has unsaved text, and the disk that holds the backups has no room left
- **THEN** the status bar says that unsaved work isn't backed up, with the system's reason on hover

#### Scenario: There is room again
- **WHEN** a later backup succeeds
- **THEN** the status bar no longer says so

#### Scenario: A form that can't be written any more
- **WHEN** a form's unsaved work has been backed up, and a fault then keeps the form from being written
- **THEN** the backup goes on holding the form as it was before the fault, with the other documents' newer text

### Requirement: Pending project-file text SHALL be recovered as an edit
The IDE SHALL capture a modified VB6 `.vbp` tab's text separately from the project model's rendered file,
even when the project has no other unsaved work. Restoring SHALL open that text through the project-file editor,
marked modified, without writing the file or applying settings. Saving the tab SHALL use the existing project-file
save transaction and its conflict and unsaved-change questions. An edit already held on disk SHALL NOT be offered.
Records without pending project-file text SHALL continue to restore their documents as before.

#### Scenario: Recovering only project-file typing
- **WHEN** a run ends uncleanly with only a modified `.vbp` tab
- **THEN** recovery offers the text and restores it in a modified project-file tab with the disk bytes unchanged

#### Scenario: Project without a file
- **WHEN** the project has no file
- **THEN** it has no project-file tab and its existing recovery behaviour is unchanged

### Requirement: A carried file's typing SHALL be recovered as an edit
The IDE SHALL capture the unsaved text of each carried file that is open in its editor, such as a README or a script in
another language, even when its project has no other unsaved work. Restoring SHALL put the text back in that file's editor,
marked modified, without writing the file. A carried file SHALL be found by its path, or by its place in the project's folder
when the project has moved. Text the file already holds SHALL NOT be offered. When the project no longer carries the file, or
it can't be read, the restore SHALL say so and keep the backup. So it SHALL where the file's editor holds other unsaved text, which stays.

A file that was added after the project was last saved isn't in the project's file. The restore SHALL add it to the project again, as long
as the project's file is the one the backup was taken over, and the file is still there and may be read (#9020).

#### Scenario: Recovering a README
- **WHEN** a run ends uncleanly with unsaved typing in a `README.md` the project carries, and the project is opened again
- **THEN** recovery offers it, and restoring shows the typing in the file's editor with the file unchanged

#### Scenario: The file changed after the crash
- **WHEN** somebody else changed the `README.md` after the crash, and its typing is restored and saved
- **THEN** HexIDE asks before it writes over their change, as it does when the file changes while it's open
- **AND** it still asks when HexIDE ended uncleanly once more in between

#### Scenario: The file had only just been added
- **WHEN** a run ends uncleanly with typing in a file that was added to a saved project, and the project wasn't saved after that
- **THEN** restoring adds the file to the project and shows the typing in its editor

#### Scenario: The file has been removed from the project
- **WHEN** the project no longer lists the file at the restore
- **THEN** HexIDE says that not everything could be restored, and the backup is still waiting

#### Scenario: Something else was typed in the file since
- **WHEN** the project was opened, its `README.md` was edited, and the backup's text of it is restored
- **THEN** the editor keeps the edit, HexIDE names the file, and the backup is still waiting

### Requirement: The backup SHALL stay private to the machine and the user
The private store SHALL live in the user's local, non-roaming application data, or under the user-data directory
named at start-up when one is. It SHALL NOT be written in the project's folder or in its user sidecar. Each run's
backup SHALL be deleted after a clean exit, and after it has been restored or discarded.

Kept beside the project, the backup could be committed and pushed. In a roaming profile, it could follow the developer
to a machine where it means nothing.

#### Scenario: The sidecar and the project folder stay as they were
- **WHEN** unsaved work is backed up
- **THEN** nothing is written beside the project, and its sidecar is unchanged

#### Scenario: A clean exit
- **WHEN** the IDE closes after the save prompt has been answered, or with nothing unsaved
- **THEN** the run's backup is deleted

### Requirement: An unclean exit SHALL be distinguished from a normal one
The IDE SHALL detect that a previous run ended without a clean exit, and SHALL offer recovery only in that case. An exit
that discards unsaved work without anyone deciding to, such as on a terminate signal, SHALL count as unclean. A close
that automation asks for SHALL count as clean. A run still going in another IDE window SHALL NOT be offered.

After a normal close the developer answered the save prompt, so nothing is owed. After a terminate signal nobody
decided, so the work is.

#### Scenario: A normal exit
- **WHEN** the IDE is closed normally and reopened
- **THEN** nothing is offered for recovery

#### Scenario: An abnormal exit
- **WHEN** the IDE is killed or the machine loses power, and it is reopened
- **THEN** the unsaved work from that run is available to recover

#### Scenario: A terminate signal with unsaved work
- **WHEN** the IDE is sent a terminate signal while edits are unsaved, and it is reopened
- **THEN** those edits are available to recover

#### Scenario: Automation closes the IDE and discards
- **WHEN** an automation client shuts the IDE down without saving, and it is reopened
- **THEN** nothing is offered for recovery

#### Scenario: Two IDEs at once
- **WHEN** one IDE is open with unsaved work and a second is started
- **THEN** the second offers nothing from the first

### Requirement: Recovery SHALL be offered where the work can be placed
Recovered work for a saved project SHALL be offered when that project is opened. Recovered work for a project that was
never saved SHALL be offered at start, and SHALL restore as an unsaved project holding its documents.

Asked at start, the developer has no context for a saved project's work; asked on opening, the question sits next to
its files. A never-saved project has nothing to open, so start is its only chance.

Nothing about one of the project's documents SHALL keep the offer from coming (#9238).

#### Scenario: Reopening the affected project
- **WHEN** the project that was open during the crash is opened again
- **THEN** the developer is offered the unsaved work from that run

#### Scenario: One of its forms can't be written
- **WHEN** that project has a form that HexIDE reads but can't write out again
- **THEN** the developer is offered the unsaved work all the same, and the form is read-only

#### Scenario: That form has been changed as well
- **WHEN** such a form is changed in the Properties window, another document has unsaved work, and the IDE ends uncleanly
- **THEN** the other document's work has been backed up, and is offered when the project is opened again

#### Scenario: A never-saved project
- **WHEN** the IDE ended uncleanly with work in a project that had never been saved, and it is started again
- **THEN** the developer is offered that project, and restoring it opens an unsaved project holding its documents

#### Scenario: A project in the IDE's own scratch folder
- **WHEN** the IDE ended uncleanly with work in a project it had saved into a scratch folder of its own
- **THEN** that project is offered at start, as a never-saved one is, and restored into that folder while it is still there

#### Scenario: A scratch project its files already hold
- **WHEN** such a project's files on disk already hold, byte for byte, everything its backup does
- **THEN** nothing is offered, and the backup is deleted

#### Scenario: A scratch project's file that now leads to another computer
- **WHEN** a file such a backup holds has come to lead to another computer since, as through a folder replaced by a link
- **THEN** that file is neither looked for nor read, and the project is offered

#### Scenario: A scratch folder that now leads to another computer
- **WHEN** such a project is restored, and its folder has come to lead to another computer
- **THEN** nothing is looked for or written there, and the developer is told that the work could not be restored
- **AND** the work stays waiting

### Requirement: A backup SHALL wait for a project type that can restore it
The IDE SHALL check registered project types by the saved project's path, or by the rendered file name for an
unsaved or scratch project. An unsaved or scratch project SHALL require a type with a format. A backup for which
no such type is registered SHALL be kept without being offered at start or on project open, including when its
scratch files already hold it. The pending-work dialog SHALL list it with a localized waiting explanation,
disable Restore and keep Discard available. The record format SHALL remain unchanged; an empty rendered file
name on an unsaved or scratch record SHALL retain its existing offer behavior (#4276).

#### Scenario: The type returns
- **WHEN** a never-saved project's backup waits because its type is not registered
- **AND** the type is registered on a later start
- **THEN** the backup is offered and can be restored

#### Scenario: Pending work without its type
- **WHEN** the developer opens Recover Unsaved Work with a backup whose type is not registered
- **THEN** the backup is listed as waiting for a type that reads its file name
- **AND** Restore is disabled, Discard is enabled, and showing the dialog resolves nothing

### Requirement: Restoring a saved project SHALL bring back its documents
Restoring a saved project's work SHALL put each backed-up document's content in place of what was opened, unsaved, and
SHALL add back any document the project no longer holds. The project SHALL start with the form it started with at the crash
(#8864), or at `Sub Main` where somebody had chosen that, unless its file has changed since. Its other settings, such as its references, SHALL NOT be restored. A backup holding
nothing the opened project's files don't SHALL NOT be offered, and SHALL be deleted. A startup form alone is no reason to offer one.

Such a backup is what a crash in the moment a project loads leaves, and every answer to it changes nothing.

#### Scenario: The startup form was renamed
- **WHEN** the startup form was saved under a new name and the project wasn't, and the work is restored
- **THEN** the project starts with that form

#### Scenario: A backup the files already hold
- **WHEN** a project is opened whose backup matches its files on disk, with designer documents compared by their
  rendered text and companion bytes and empty companions treated as absent
- **THEN** nothing is offered, and the backup is deleted

#### Scenario: Only the designer's companion changed
- **WHEN** a saved project's backup holds the same designer text but different companion bytes
- **THEN** recovery offers the backup and restores the companion change when the developer chooses Restore

#### Scenario: Restored work is unsaved
- **WHEN** a saved project's work is restored
- **THEN** its files on disk are unchanged, and the restored documents are saved only when the developer saves them

### Requirement: A restored backup SHALL stay until its work is backed up again
The IDE SHALL delete a backup it has restored only once this run's own backup holds that project's work. What was restored can end the
IDE again, as a form that can't be drawn does when it's opened, before the next regular backup. While the work can't be backed up,
the old backup SHALL stay under File → Recover Unsaved Work.

#### Scenario: The IDE ends again straight after a restore
- **WHEN** work has been restored, and the IDE ends before it has been saved
- **THEN** the next start offers that work again

#### Scenario: The disk is full at the restore
- **WHEN** restored work can't be backed up
- **THEN** its old backup stays, and is still listed under File → Recover Unsaved Work

### Requirement: A restore SHALL NOT replace unsaved work
A document in the open project with unsaved changes that somebody made, and that doesn't hold the backup's content already,
SHALL keep them, and so SHALL text typed in the project file's own tab. What is typed in an open window SHALL count. The rest
of the backup SHALL be restored, the developer SHALL be told which files weren't, and the backup SHALL stay. For these files the
message SHALL say that their unsaved changes were in the way, and that saving them and restoring again brings the backup's text
(#8728). It SHALL NOT say so of a file left out for another reason.

Those changes have no other copy, and a restore can't be undone. The backup does have one, so it can wait.

#### Scenario: Typing before an older backup is restored
- **WHEN** the developer chooses Decide Later, edits a module, and then restores a backup that holds another text for it
- **THEN** the module keeps what was typed, it is named, and the backup stays under File > Recover Unsaved Work
- **AND** once the module is saved, restoring puts the backup's text in it, unsaved

#### Scenario: Two backups of one project
- **WHEN** both hold a text for the same document, and one is restored and then the other
- **THEN** the first one's text stays, and the second backup stays listed

#### Scenario: A form that opening itself changed
- **WHEN** a form's two names disagree, so that opening its project changes it, and nothing else has changed it since
- **THEN** a backup's content is put in its place, as in any other form

### Requirement: Restoring a saved project SHALL find each document by its file
A backed-up document SHALL be put into the member that has its file, and SHALL give that member its name. By its name alone it
SHALL be matched only where it had no file, or where its file is no longer there. Work that had no file SHALL never be put into
a member that has one.

A name can have changed since the last save, and another file's member can have it by now.

#### Scenario: A renamed member
- **WHEN** a member was renamed before the crash, and its project is restored
- **THEN** the project holds it once, under its new name and with its file

#### Scenario: A new member with a removed one's name
- **WHEN** a member was removed from the project, a new one was given its name, and neither was saved
- **THEN** the new one comes back with no file, in place of the removed one, whose file stays as it is

#### Scenario: The project file changed after the crash
- **WHEN** a backed-up document needs the name of a member it isn't, and the project file has changed since the backup
- **THEN** that member stays, the developer is told that not all could be restored, and the backup is kept

#### Scenario: A document saved as another file
- **WHEN** a document was saved as another file, perhaps under a new name, and the IDE died before its project was saved
- **THEN** opening the project offers the work, and restoring it points the member the project lists at that file, unsaved
- **AND** the member keeps its place in the project and stays its startup form

#### Scenario: A document that can't take its other file
- **WHEN** that member has unsaved work, the other file can't be read, or the project file has changed since the backup
- **THEN** the member stays as it is, the developer is told which file it was, and the backup is kept

#### Scenario: A document saved over the file of a removed one
- **WHEN** a member was taken out of the project, another was saved over its file, and the project wasn't saved
- **THEN** opening the project offers the work, and after a restore the project holds that other member once, with that file

#### Scenario: A module renamed after the crash
- **WHEN** another program gives an unchanged module a new name, in its file and in the project file, before the restore
- **THEN** the module keeps that name

#### Scenario: A member whose file is gone
- **WHEN** a document comes back as a new member because its file is gone
- **THEN** the project file names it once, and no longer names the file that isn't there

### Requirement: Restoring a saved project SHALL change it in one step
A restore SHALL read every file it needs before it changes the project. From its first change on, it SHALL NOT wait for anything
or ask anything. It SHALL NOT leave two members with one name, which VB6 refuses: a document whose name stays taken SHALL wait
in its backup, and the developer SHALL be told which file it is.

An answer or some typing in the middle of a restore could leave the project half restored.

#### Scenario: Two members that changed names with each other
- **WHEN** two members had each other's name at the crash, and the backup of one can't be read
- **THEN** both keep the names they have, both files are named, and the backup is kept

#### Scenario: A removed member that opening itself changed
- **WHEN** a member has to go because another has its name now, and opening the project alone has changed it
- **THEN** it goes without a question

### Requirement: A restore SHALL ask before it changes the code of a running program

Before a restore changes a project whose program runs or is stopped, in the IDE or in an add-in's debugger, it SHALL ask with the
question that typing asks (#8991). OK SHALL end the program first, and then restore. Cancel SHALL leave the program, the code and the
waiting work as they are. It SHALL NOT ask where the backup has nothing the project doesn't hold already, or where the program is
another project's.

#### Scenario: Restore while the program runs

- **GIVEN** a project whose unsaved work was put off with Decide Later, and whose program runs
- **WHEN** the developer chooses File > Recover Unsaved Work, and Restore
- **THEN** the question comes before the code changes
- **AND** after Cancel the program runs on, and the work can still be restored

### Requirement: A save SHALL ask before restored work goes over a newer file
Restored work SHALL count as based on its file as the backup saw it (#8863). Where the file on disk is another version by then, the
next save SHALL ask before it writes over it, as a save does for a file that changed while its project was open. A document with
nothing unsaved in the backup SHALL count as read when the project was opened.

#### Scenario: Somebody changed the module after the crash
- **WHEN** a module's unsaved text is restored, and another program had changed the module's file after the crash
- **THEN** the next save asks whether to reload the file, write over it or cancel, and Cancel writes nothing

#### Scenario: Somebody changed the project file under text typed in its tab
- **WHEN** text typed in the project file's own tab is restored, and another program had changed that file after the tab was opened
- **THEN** saving the tab asks before it writes over the file (#8868)

#### Scenario: The file is as the backup saw it
- **WHEN** the file was changed and put back before the save
- **THEN** the save asks nothing

### Requirement: Restoring a never-saved project SHALL lose none of its unsaved text
Restoring a project that was never saved SHALL put each unsaved text into it, and SHALL delete the backup only once all of them
have a place there. A member with a file of its own SHALL be found by that file, since its name can have changed. Where a text
finds no place, the developer SHALL be told which file it is, and the backup, the only place that has it, SHALL be kept.

#### Scenario: A renamed member
- **WHEN** a module or form added from disk was renamed and edited before the crash, and its project is restored
- **THEN** it comes back once, under its new name, with its edits, and still belongs to its file

#### Scenario: A member whose file is gone
- **WHEN** a member's file has been moved or deleted since the backup, or now leads off this computer
- **THEN** its text comes back as an unsaved member with no file, and its next save asks for a place

#### Scenario: Two files with one file name
- **WHEN** a project holds files of one name from different folders
- **THEN** each member comes back with its own text

#### Scenario: A text that can't be put back
- **WHEN** one of the project's unsaved texts can't be put into it
- **THEN** the rest is restored, that file is named, and the backup stays under File > Recover Unsaved Work

### Requirement: Designer companion text SHALL use the backup's recorded read outcome
Recovery SHALL pass the recorded source encoding to the form file reader only when the backup records a successful
read in that encoding. For a byte-for-byte or unknown read, including older backups, recovery SHALL use the reader's
default companion-text handling. The read outcome of the member currently on disk SHALL NOT decide how a backup is read.
See [#6953](https://github.com/hexide-io/HexIDE/issues/6953).

#### Scenario: A backup records a successful ANSI read
- **WHEN** recovery restores a backed-up designer and its companion
- **THEN** the reader can decode companion text outside ASCII using the backup's code page

#### Scenario: A backup has no read outcome
- **WHEN** recovery restores an older backup over a member successfully read from disk
- **THEN** the backup uses the reader's default companion-text handling

### Requirement: Recovery SHALL follow a moved project without matching a copy
Recovered work SHALL be matched to a saved project by its path. Where nothing is at that path any more, it SHALL be
matched by the project file's content. The offer SHALL say where the work came from.

A path alone loses work when a project moves between the crash and the reopen. Content alone would offer one copy's
edits in another, and VB6 developers copy project folders often. Falling back to content only when the old path is
empty gives the first and refuses the second.

#### Scenario: The project has moved
- **WHEN** the project directory is renamed or moved before reopening
- **THEN** the recovered work is still offered, naming the folder it came from

#### Scenario: A copy of the project
- **WHEN** a copy of the project is opened while the original is still at its old path
- **THEN** the copy is not offered the original's work

#### Scenario: The old path now leads to another computer
- **WHEN** a project with the same content is opened, and the old path has come to lead to another computer
- **THEN** the old path is not looked for, and the work is not offered but stays waiting

### Requirement: Restoration SHALL warn where the file on disk has since changed
Where a file has been modified on disk since the backup was taken, restoring SHALL say so before replacing the
developer's current content.

Restoring silently over a newer version is one way this feature could itself destroy work: the developer recovers a
crashed run and unknowingly discards a change they made afterwards in another editor. The baseline needed to detect it
already exists for external-change detection.

#### Scenario: The file changed after the crash
- **WHEN** recovered content is offered for a file that has since changed on disk
- **THEN** the developer is told before anything is replaced

#### Scenario: A designer's companion differs from its recorded baseline
- **WHEN** recovery offers a designer backup and its companion on disk differs from the baseline recorded at capture
- **THEN** the warning SHALL name the designer once, including when its source file also differs

#### Scenario: A backup has no companion baseline
- **WHEN** a designer backup has no recorded companion baseline, including a backup written by an older build
- **THEN** only its source file SHALL be checked for the warning

#### Scenario: The file changed after the project was moved
- **WHEN** a project's folder is moved after the crash, one of its files is then changed there, and the project is opened
- **THEN** the offer names that file, comparing the project's files where they are now

### Requirement: Pending recovery SHALL stay reachable
The IDE SHALL list every run whose work is waiting to be recovered, from the File menu, and SHALL let the developer
restore or discard each one. Each SHALL say when it was backed up, to the second, and which documents it holds unsaved work of, so
that two of one project can be told apart (#8734).

A project that is never reopened would otherwise keep its recovered work out of sight indefinitely. Deleting it
unasked would destroy the developer's work, which is the one thing this capability must never do.
Discarding SHALL ask first, with No as the default, since it can't be undone (#8511).

A backup that has been restored or discarded SHALL NOT be offered again, also where another program held one of its files as it was
deleted (#8960). One that's there but can't be read SHALL still be offered.

A project restored from there that a group file had listed SHALL be judged against that group's folder when its own file is
saved, as in the session that ended (#6030). A backup that names no group SHALL change nothing.

#### Scenario: A group's project outside its folder, restored alone
- **GIVEN** a run ended with unsaved work in a project that `G\G.vbg` lists as `..\Other\O.vbp`
- **WHEN** the developer restores it from the File menu and saves the project
- **THEN** the save asks first, naming `O.vbp` and `G.vbg`, and a No leaves `O.vbp` as it was

#### Scenario: Enter on the question about discarding
- **WHEN** the developer chooses Discard and presses Enter on the question that follows
- **THEN** nothing is discarded, and the work is still offered

#### Scenario: A virus scanner reads the backup's list as it's deleted
- **GIVEN** a backup whose work has been restored, and of which only the list could not be deleted
- **WHEN** the IDE starts again
- **THEN** nothing is offered, and what is left of the backup is deleted

#### Scenario: A project that isn't reopened
- **WHEN** the IDE ended uncleanly with work in a saved project, and that project isn't opened again
- **THEN** the work is listed under the File menu until it is restored or discarded
