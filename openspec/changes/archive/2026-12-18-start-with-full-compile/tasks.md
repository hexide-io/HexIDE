## Design acceptance

- [x] The VB6 probe: Ctrl+F5 with Compile On Demand on, for a broken procedure in the startup form, a standard module,
  an unshown form and an unused class, and a missing Sub, with F5 as the control (2026-12-18, oracle PR #7425).
- [x] The supervisor's review of the Core member's shape and its fail direction (2026-12-18, approved).

## Implementation

- [x] 1.1 `RunPreparation` and the `Prepare(ProjectDefinition, RunPreparation)` default member in Core, with its public
  API entries.
- [x] 1.2 `RunEngineForwarder` passes the request on through the same contained call and tracked run as `Prepare`.
- [x] 1.3 The runner's `fullCompile` flag on its one start path, set only by the Ctrl+F5 command.
- [x] 1.4 `InterpreterRunEngine` turns the deferral off at its three start shapes when asked.
- [x] 1.5 Tests: the request reaches a registered engine through the forwarder; an engine without the override starts
  as F5 does; Ctrl+F5 refuses each measured case before anything runs, F5 still defers, and a missing Sub still waits.
