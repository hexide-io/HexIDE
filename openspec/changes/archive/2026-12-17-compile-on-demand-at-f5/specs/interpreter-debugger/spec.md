## ADDED Requirements

### Requirement: A procedure that doesn't parse SHALL wait for its first call in an IDE run
In an IDE run, when a module's parse fails inside one procedure's body, and that procedure's own text fails to parse
alone, the IDE SHALL run the program with the rest of the module. It SHALL raise that compile error when the procedure
is first called, before any of the procedure's own statements run. A made program SHALL NOT do this.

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

### Requirement: A deferred compile error SHALL halt at its procedure's declaration
The halt for a deferred compile error SHALL break on the procedure's declaration line, and SHALL give the error's own
line. The caller's arguments SHALL have been evaluated once before it. Continue and Step Into SHALL raise the same
error again without evaluating them again, and Set Next Statement SHALL refuse there.

#### Scenario: An argument with a side effect
- **GIVEN** a call `BadArg Side("x")`, where `Side` logs "arg x" and `BadArg` has an `End If` with no block `If`
- **WHEN** the IDE runs the call
- **THEN** "arg x" is logged once, and the run halts with the break on `BadArg`'s declaration line
- **WHEN** the developer continues
- **THEN** the same error halts again, and "arg x" is still logged once

### Requirement: A deferred compile error on the start path SHALL halt a started run
When a procedure deferred for a parse failure is first called on the start path, such as `Form_Load` or `Sub Main`,
the run SHALL have started, and the error SHALL halt it as at any other first call, rather than failing the start.

#### Scenario: A broken Form_Load
- **GIVEN** a startup form whose `Form_Load` has an `End If` with no block `If`
- **WHEN** the IDE runs it
- **THEN** the IDE is running, the compile error halts the run before the form is shown, and the developer can end it

## MODIFIED Requirements

### Requirement: Compile errors outside the IDE run-time halt path
Without that host the existing reporting route SHALL remain, including standalone runs. A made program SHALL parse each
module whole and SHALL refuse to start on any syntax error, as `/make` does. In an IDE run, a syntax error outside any
procedure, or one that the procedure's own text doesn't reproduce, SHALL remain a failed start.

#### Scenario: A syntax error before a run starts
- **WHEN** the IDE finds a syntax error outside any procedure before a run starts
- **THEN** the run fails to start

#### Scenario: A made program with a procedure that doesn't parse
- **GIVEN** a project whose form has an event Sub with an `End If` with no block `If`
- **WHEN** it runs as a made program
- **THEN** it refuses to start, and none of its code runs
