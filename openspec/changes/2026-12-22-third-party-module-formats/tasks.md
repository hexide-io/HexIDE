## 1. Design acceptance

- [ ] 1.1 The security review accepts or changes the five points at the end of design.md.

## 2. A type that says nothing (#7797, #7798; S to M, no public API)

- [ ] 2.1 Give every project opened through `OpenAsync` HexIDE's own wrapper as its `Format`. It serves each module with VB6's
  format or as plain text, by the rule in design.md. Forms and the project file go where they go today.
- [ ] 2.2 Leave out and name a component whose file isn't a plain file name, or whose version is out of range. Share the
  rule with #7735's rather than write it twice.
- [ ] 2.3 Tests:
  - a non-VB6 module saves byte for byte apart from the edit, with LF and CR LF endings, and named by its file;
  - a project of VB6 files saves exactly as before, a document module and a headerless `.bas` included;
  - with no VB6 type registered, a project opens, edits, saves, reloads and recovers;
  - a project file, a group or a whole-project read is never asked of the wrapper;
  - a component's file name holding a line break, a folder or another computer is left out before anything touches it.
- [ ] 2.4 Check by hand under `--no-vb6`: open, edit, save, close and recover an add-in's project.
- [ ] 2.5 Say in `AddinProjectType.Format`'s remarks, and in the refusal's comment, that it stays HexIDE's own, and why.

## 3. `Modules` (#4132; M, public API; held until a provider needs it)

- [ ] 3.1 Name the provider it's checked against, and go through the contract with them.
- [ ] 3.2 Add `IModuleFileFormat` and `AddinProjectType.Modules`, read and checked once at registration.
- [ ] 3.3 Ask it from the wrapper only, with the bounds and failures in design.md's table.
- [ ] 3.4 Tests, one for each cell of that table, and:
  - once the type is withdrawn, nothing calls its format at open, save, dirty check, recovery capture, close, reload,
    rename or typing;
  - a module of a withdrawn type still saves, byte for byte;
  - a save, a dirty check, a recovery capture and a close never call it, withdrawn or not;
  - a source test fails if product code calls an add-in's module format outside the wrapper.
- [ ] 3.5 Update the "Membership through the type's writer" remarks: a rename is refused where the header can't carry it.

## 4. Capabilities (#459)

- [ ] 4.1 Add `RegisterProjectType` to the table in `2026-10-26-addin-capability-declarations/design.md`: `project.read`, and
  `project.write` for a type with `ProjectFile` or `Forms` that render.

## 5. Finish

- [ ] 5.1 `openspec validate 2026-12-22-third-party-module-formats --type change --strict`, then archive once slices 2 and 3
  are both done. If `Modules` is still held, move it to a change of its own first, so slice 2's delta can merge.
