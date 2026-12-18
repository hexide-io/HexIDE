## MODIFIED Requirements

### Requirement: A procedure that doesn't parse SHALL wait for its first call in an IDE run
In an IDE run started as F5 starts one, when a module's parse fails inside one procedure's body, and that procedure's
own text fails to parse alone, the IDE SHALL run the program with the rest of the module. It SHALL raise that compile
error when the procedure is first called, before any of the procedure's own statements run. A made program SHALL NOT
do this, and neither SHALL a run started with Start With Full Compile (#7311).

#### Scenario: A block error in an event Sub
- **GIVEN** a form whose `Form_Load` logs "load" and calls a Sub in the same form that logs "goodform"
- **AND** whose Timer handler disables the Timer, logs "tick", then has an `End If` with no block `If`
- **WHEN** the IDE runs it
- **THEN** "load" and "goodform" are logged
- **AND** when the Timer fires, "End If without block If" halts the run, and "tick" is never logged

#### Scenario: A sibling in a standard module
- **GIVEN** a standard module holding a Sub that compiles and a Sub with an `End If` with no block `If`
- **WHEN** the IDE runs a program that calls the first, then the second
- **THEN** the first runs, and the compile error comes at the call to the second

#### Scenario: The fault lies in another procedure
- **GIVEN** a module whose parse fails inside one procedure because of an unclosed block in the procedure before it
- **WHEN** the IDE runs it
- **THEN** the run fails to start, as before, and no procedure raises a deferred compile error

#### Scenario: Start With Full Compile
- **GIVEN** a project with an `End If` with no block `If` in a procedure of the startup form, of a standard module, of a
  form nothing shows, or of a class nothing creates
- **WHEN** Start With Full Compile starts it
- **THEN** the start fails with "End If without block If", naming that module, and nothing is logged

#### Scenario: A missing Sub at Start With Full Compile
- **GIVEN** a Timer handler that calls a Sub that doesn't exist
- **WHEN** Start With Full Compile starts the project
- **THEN** the program runs, and the call fails when it's reached, because telling it before running needs binding
