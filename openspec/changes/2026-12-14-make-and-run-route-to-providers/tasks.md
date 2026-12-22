## Design acceptance

- [x] Jen chooses a shape on `q-6812-make-run-shape-1214` (design.md section 1), or its default, A, applies from
  2026-12-15 at 06:05Z. A applied by default, and Jen chose A herself on 2026-12-18. She confirmed the Run
  recommendation the same day, in the card's thread.
- [x] Jen has seen the deltas, or 24 hours have passed since the note on her card (the retro's card-default rule).
  Nothing is briefed before then. The 24 hours passed on 2026-12-16 at 12:04Z; the card stays open for her answer.
- [x] #7000 (#6805's change) merged in batch 695.
- [x] hexide-frm reviews sections 4 and 8 (2026-12-14, folded in).
- [x] rdcore checks section 8 against RDCore's tree (2026-12-14, folded in).
- [x] hexide-mcp reviews section 6 (2026-12-14, folded in).
- [x] The supervisor's security review of the four items design.md lists (passed 2026-12-16, at `347d2d4a3`).
- [x] A VB6 probe: does `VB6.EXE /make` run a project's UserControl code, and does the `.vbp` store the Debugging tab's
  start program? Yes to both. The first is in the oracle's `a-usercontrols-own-propertybag.md` (hexide-int), and the second
  in "What a project's Debugging tab saves" (hexide-gen, 2026-12-22).
- [x] A VB6 probe (hexide-frm, measured for oracle PR #7038): does VB6's own Save Project keep a `.vbp`'s
  trailing `[HexIDE]` section? If not, a claim is lost silently on a VB6 save (section 8).
- [x] Turn the chosen shape into spec deltas in this change (remove `skip_specs`), and validate them with
  `openspec validate --strict`.
- [x] Section 5's delta (the library start program, in `RunRequest`), in `run-engine`. The question before a program that
  a project file names is the supervisor's requirement (2026-12-22).
- [x] The supervisor's security review of section 5's delta (passed 2026-12-22 at `af9183688`, with five additions, all in).
- [ ] Section 8's delta (the claim grant and prepare-on-open), under #6448: a step over files from outside this computer
  waits for the code-trust answer, as #7605 made language servers wait (#6907).

## Implementation (each slice briefed separately once the deltas are accepted)

- [x] The toolchain interface, its `BuildsProjectTypes` grant, and the Basic provider's two toolchains (M).
- [x] What a toolchain builds from, so each make reaches only a toolchain that takes its request (#7448, S).
- [x] Make and Make With, with the per-user default (M).
- [x] Make-and-start in Start Once With and F5 Runs (M).
- [ ] Caption and consent templates, in every shipped pack (S).
- [ ] Retire `MakeWithVb6Command` and `RunWithVb6Command`, with keymap migration (S).
- [ ] The library start program, carried in `RunRequest`, after #6805 (S).
- [ ] The claim grant and the prepare-on-open step (#6448) (M).
- [ ] Each slice: behaviour tests that fail before the change, every surface checked in the running IDE, and
  `MISSING_FEATURES.md` rows updated in the same change.
