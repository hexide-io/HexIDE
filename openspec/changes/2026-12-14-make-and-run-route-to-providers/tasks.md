## Design acceptance

- [ ] Jen chooses a shape on `q-6812-make-run-shape-1214` (design.md section 1), or its default, A, applies from
  2026-12-15 at 06:05Z. Either way, nothing is briefed until she has seen the deltas.
- [ ] #7000 (#6805's change) merges with `RunRequest` carrying the library start program (decision 9).
- [x] hexide-frm reviews sections 4 and 8 (2026-12-14, folded in).
- [x] rdcore checks section 8 against RDCore's tree (2026-12-14, folded in).
- [x] hexide-mcp reviews section 6 (2026-12-14, folded in).
- [ ] The supervisor's security review of the four items design.md lists.
- [ ] A VB6 probe (hexide-int): does `VB6.EXE /make` run a project's UserControl code, and does the `.vbp` store the
  Debugging tab's start program? Record both in the oracle.
- [ ] A VB6 probe (hexide-frm offered, this week's oracle sitting): does VB6's own Save Project keep a `.vbp`'s
  trailing `[HexIDE]` section? If not, a claim is lost silently on a VB6 save (section 8).
- [ ] Turn the chosen shape into spec deltas in this change (remove `skip_specs`), and validate them with
  `openspec validate --strict`.

## Implementation (not started; each slice briefed separately once the deltas are accepted)

- [ ] The toolchain interface, its `BuildsProjectTypes` grant, and the Basic provider's two toolchains (M).
- [ ] Make and Make With, with the per-user default (M).
- [ ] Make-and-start in Start Once With and F5 Runs (M).
- [ ] Caption and consent templates, in every shipped pack (S).
- [ ] Retire `MakeWithVb6Command` and `RunWithVb6Command`, with keymap migration (S).
- [ ] The library start program, carried in `RunRequest`, after #6805 (S).
- [ ] The claim grant and the prepare-on-open step (#6448) (M).
- [ ] Each slice: behaviour tests that fail before the change, every surface checked in the running IDE, and
  `MISSING_FEATURES.md` rows updated in the same change.
