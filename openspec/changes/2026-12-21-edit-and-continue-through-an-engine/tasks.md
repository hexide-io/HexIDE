## Design acceptance

- [x] Jen answers `q-enc-advertise-1221` (design.md open question 1), or its recommended option, A, applies once its
  default time passes. Jen chose A, 2026-12-21.
- [x] Jen answers `q-enc-save-1221` (open question 2), or its recommended option, (a), applies once its default time
  passes. Jen chose A, the IDE saves the edited modules, 2026-12-21.
- [x] The supervisor reviews the design (passed 2026-12-21, at `32da46293`).
  - **Slice 3 is a security row.** A launch-supplied field triggers saves, and those meet the untrusted-code mark
    (#7511). It opens as a security draft, and the supervisor reviews it.
  - **Slices 1, 2 and 4** hand no add-in new reach, so they take the ordinary review.
- [ ] #7502's live check: with an RDCore launch stopped at a breakpoint, typing in the module raises the reset prompt.
  Recorded on #7502 before slice 3 starts.

## 1. Core (S)

- [ ] `StoppedInfo.TakesEditsOnResume`, false by default.
- [ ] `IDebugController.ResumeRefused`, carrying the engine's reason and optional module and line.
- [ ] `IDebugController.EditsApplied`, naming the procedures restarted from their first statement.
- [ ] `PublicAPI.Unshipped.txt` updated in ordinal order.

## 2. The code window (M)

- [ ] No reset prompt for an edit while stopped where `TakesEditsOnResume` is true. The prompt stays while running.
- [ ] Before a resume that carries edits, the edited modules' breakpoints are sent again at the editor's lines.
- [ ] `ResumeRefused`: the reason in Immediate, then the reset prompt. OK ends the run and keeps the edits; Cancel
  keeps the edits and stays stopped.
- [ ] `EditsApplied`: one Immediate line naming the restarted procedures.
- [ ] The run's changed-documents note drops the documents an applied resume took.

## 3. External sessions (M, fixes #7502; security: a draft for the supervisor's review)

- [ ] `appliesSavedEditsOnResume` on `AddinLaunchConfiguration` and in the launch file, false by default.
- [ ] While such a session is stopped, an edit lands without the prompt.
- [ ] Before a resume, the IDE saves the modules edited since the stop (`q-enc-save-1221`, A). A save that would ask or
  refuse holds the resume, and Immediate names the module.
- [ ] A refused resume raises `ResumeRefused` with the adapter's message.

## 4. The in-box interpreter (S)

- [ ] D41's refused fix raises `ResumeRefused` instead of repeating the halt. Its stops never set
  `TakesEditsOnResume`.

## 5. Docs (S, after #7479)

- [ ] The rows in design.md section 6: D1, D2, D3, a new row for Cancel after a refusal, D41, `debug-launch.md`'s
  "Edits reach the program only through the adapter", and `MISSING_FEATURES.md`'s Edit-and-Continue row.
