## Design acceptance

- [x] Jen answers `q-2904-profile-source-1214`: what selects a profile that names a suite at first start. Update
  design.md's built-in folder index and the proposal to match. She chose A on 2026-12-18: a separate HexIDE for VB6
  download starts in the `vb6` profile, and `vb6` names RDCore.
- [x] The supervisor accepts the §8 reconciliation (design.md section 2), then ticks package-format's §8 task
  (2026-12-17).
- [x] The supervisor's security review of section 5: the first grant's revocation fetch, closed for downloads and
  against the newest held list for local files (#7340, 2026-12-17).
- [x] The supervisor's security review of section 6: the consent dialog's disclosure wording (#7337, 2026-12-17).
  Sections 5 and 6 each came to the supervisor as a design-only PR before their slice is built.
- [x] The supervisor's security review of section 8's items 3 to 5 (passed 2026-12-14): how HexIDE's consent and RDCore's add-in's own
  platform consent compose, the plain code-tier wording, and what revocation covers under shapes (a) and (b).
- [x] Jen chooses the pilot's shape on `q-2904-pilot-shape-1214` (section 8): (a) for the pilot, (b) the target
  (2026-12-17).
- [ ] Shape (b) is asked of RDCore only through rdcore's draft for Jen: the add-in taking the platform's location from
  HexIDE.
- [x] Package-format is corrected: A3's null revocation address, A3's pipe direction (section 8), and
  `platform-settings.json` beside A4's `Extensions` question (2026-12-17, reviewed by the supervisor).
- [x] Settle where a downloaded artifact is extracted, and which token names that directory (section 8, `{platformRoot}`):
  a digest-named folder and `${artifactDir}`, package-format A4 (2026-12-17).
- [x] Depends on #6996 (security): the security-prompt marker, and automation refusing marked prompts (sections 4
  and 6). No implementation slice with a consent dialog starts before it lands. It's on main
  (`IDE/HexIDE.Core/IDE/ISecurityPrompt.cs`, `SecurityPromptRefusalTests`).
- [x] Section 7: Jen answers `q-2904-runtime-1214`. She chose option 4 on 2026-12-18, accept the step for now:
  the floor, option (a), that the design already proceeds on.
- [ ] `openspec validate 2026-12-14-first-start-suite-offers --type change --strict` passes, and so do
  `DesignRecordTests`.

## Implementation (each slice briefed separately)

- [x] The `suites` member: shape validation and envelope byte capture (S).
- [ ] The built-in folder index, once a built-in first names a suite. Until then, a built-in that names one is refused
  as it loads (`ProfileCatalog.ParseBuiltin`).
- [ ] Suite state resolution, on #1208's install slice (M).
- [ ] The notice bar region, shared with #2820 (M).
- [ ] The package consent dialog, extending the add-in consent dialog, marked as a security prompt (M).
- [ ] Download, the first-grant revocation fetch, progress and cancel, on #1208's acquisition slice (L).
- [ ] The pilot: a loopback fixture first, then RDCore's real release once a publisher-signed manifest exists (M).
- [ ] Behaviour tests that fail before each change; every new string in every shipped pack; each surface checked in
  the running IDE; archive through the OpenSpec CLI, then read each touched spec's Purpose.
