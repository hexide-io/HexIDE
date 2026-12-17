## Design acceptance

- [x] The VB6 probe: a block error beside procedures that compile, in a form and in a standard module, an argument
  with a side effect, a fix during the break, and a broken `Form_Load` (2026-12-17, recorded in the oracle).
- [x] hexide-int agrees the seams (2026-12-17, five changes folded in).
- [x] The supervisor's review of the design (2026-12-17, passed).
- [x] Slice 4's note (design.md section 5): not now, the supervisor's review. It comes, if at all, as its own
  security draft with hexide-mcp's wording.
- [x] The smoke reruns' headline is the F5 mode, with two columns: procedures deferred, and what made-program mode
  would have stopped on (the supervisor, 2026-12-17).

## Implementation (not started; each slice briefed separately once the design is agreed)

- [ ] 1.1 Pull `ParseFailureMessage`'s statement split out, so procedure extents and the classifier share it.
- [ ] 1.2 Isolation in `BuildModule` (design.md section 1): extents, the conditions, the extent-alone parse, blanking
  that keeps `Attribute` statements, the record and the bounded retry.
- [ ] 1.3 `ProcedureInfo.DeferredCompileError`, set by `PrePass`, and the raise in `RunProcedure` before binding.
- [ ] 1.4 The halt at the declaration line, with the callee's frame pushed. Continue and F8 halt again with no second
  argument evaluation. Set Next Statement refuses.
- [ ] 1.5 The Runtime-internal `compileOnDemand` flag, set only by `InterpreterRunEngine.Prepare`. A test that a made
  program still refuses.
- [ ] 1.6 D22 reworded, and the new divergence rows (design.md section 7).
- [ ] 2.1 The start path: a deferred error in `Form_Load` or `Sub Main` halts a started run, or stays a failed start with
  its divergence row.
- [ ] 3.1 The smoke runner's F5 mode as the headline, with the two columns (design.md section 6).
- [ ] 4.1 Not now: an optional list on `RunStart` of what was deferred, and `run_project`'s note. If it comes, it's its
  own security draft.
