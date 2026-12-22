## ADDED Requirements

### Requirement: A launch SHALL say whether its adapter applies saved edits
A launch SHALL say that its adapter applies saved edits when the program resumes only through
`appliesSavedEditsOnResume`, which SHALL default to false. While such a session is stopped, an edit SHALL land without
the reset prompt, and no resume SHALL be sent while an edit made since the stop is unsaved. A session whose launch
doesn't say so SHALL keep the reset prompt (#7478, #7502).

#### Scenario: An adapter that applies saved edits
- **GIVEN** a session whose launch sets `appliesSavedEditsOnResume`, stopped at a breakpoint
- **WHEN** the developer edits a module and steps
- **THEN** no reset prompt asks, and the step is sent only once the edit is saved

#### Scenario: The adapter refuses the edit
- **WHEN** the adapter answers that step with an error
- **THEN** the program stays stopped, the adapter's message is shown, and the reset prompt asks

#### Scenario: A module that can't be saved without asking
- **GIVEN** a session whose launch sets `appliesSavedEditsOnResume`, stopped, with an edited module that has no file yet,
  or one that Save would ask about or refuse
- **WHEN** the developer steps
- **THEN** nothing is sent to the adapter, no question or picker opens, and Immediate names the module

#### Scenario: An edit refused after it was saved
- **GIVEN** a step that carried saved edits
- **WHEN** the adapter refuses it
- **THEN** the program stays stopped, Immediate shows the adapter's message, the reset prompt asks, and the next resume
  saves the same edits again

#### Scenario: A launch that says nothing
- **GIVEN** a session whose launch doesn't set `appliesSavedEditsOnResume`
- **WHEN** the developer types in a module while it is stopped
- **THEN** the reset prompt asks, as it does for the interpreter

### Requirement: A resume SHALL save no code from outside this computer that hasn't been allowed to run
Before a resume, it SHALL put every file of the loaded projects' code that came from outside this computer and hasn't
been allowed to run to the question F5 asks, before anything is saved or sent, whether or not that file is about to be
saved. A No SHALL leave the program stopped with nothing saved, and a question already open SHALL hold the resume. A file
allowed at the start SHALL NOT be asked about again. The question SHALL NOT be answered through automation (#7616).

#### Scenario: A downloaded module added during the break
- **GIVEN** a session whose launch sets `appliesSavedEditsOnResume`, stopped, and a module from outside this computer
  added and edited during the break
- **WHEN** the developer steps and answers No
- **THEN** the module's file and its mark are unchanged, the adapter is sent nothing, and Immediate says why

#### Scenario: The developer allows it
- **WHEN** the developer answers Yes instead
- **THEN** the module is saved, and the step is sent after it

#### Scenario: A downloaded module saved into the project but never edited
- **GIVEN** a session whose launch sets `appliesSavedEditsOnResume`, stopped, and a module from outside this computer
  added during the break and saved into the project, with no code window edit
- **WHEN** the developer steps and answers No
- **THEN** the adapter is sent nothing, the module's file and its mark are unchanged, and Immediate says why

#### Scenario: A mark a Yes couldn't remove
- **GIVEN** a module allowed at the start whose mark the Yes couldn't remove, edited during the break
- **WHEN** the developer steps
- **THEN** nothing is asked, the module is saved, and its file still carries the mark
