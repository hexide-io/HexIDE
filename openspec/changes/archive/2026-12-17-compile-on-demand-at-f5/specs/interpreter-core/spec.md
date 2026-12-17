## MODIFIED Requirements

### Requirement: Parse-time compile errors carry their file location
A compile error leaving `BasicInterpreter.Parse` with a `Line` SHALL carry an `ErrorLocation` with the module
being parsed and that line, counted from the top of the whole file as the code window numbers it (#3960).
The exception type SHALL remain unchanged. A compile error without a line SHALL remain unlocated. A compile error
deferred to its procedure's first call SHALL keep that line for the halt.

#### Scenario: A project fails to start while parsing
- **WHEN** a syntax error that still fails the start, such as one outside any procedure, or a classic-dialect refusal,
  is found while parsing a standard module, class or form
- **THEN** the failed start exposes that module and whole-file line through `FailureLocation` while reporting
- **AND** `get_last_runtime_error` returns them in its `module` and `line` fields
- **AND** the compile-error dialog still offers only End
