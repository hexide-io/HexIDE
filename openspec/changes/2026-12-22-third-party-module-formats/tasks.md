**These tasks wait for a provider that needs them.** Until task 1.1 names one, none of them is work in hand.

## 1. Before any code

- [ ] 1.1 Name the provider this is checked against, and go through the contract with them.
- [ ] 1.2 `2026-12-22-contributed-modules-keep-their-text` is built and archived.
- [ ] 1.3 The security review passes the contract as it then stands.

## 2. `Modules` (M, public API)

- [ ] 2.1 Add `IModuleFileFormat` and `AddinProjectType.Modules`, read and checked once at registration.
- [ ] 2.2 Ask it from the wrapper only, with the bounds and failures in design.md's table.
- [ ] 2.3 Say in `AddinProjectType`'s remarks that a rename is refused where the header can't carry the name.

## 3. Tests

- [ ] 3.1 One for each cell of design.md's table.
- [ ] 3.2 Once the type is withdrawn, nothing calls its format: at open, save, dirty check, recovery capture, close, reload,
  rename or typing.
- [ ] 3.3 A module of a withdrawn type still saves, byte for byte.
- [ ] 3.4 A save, a dirty check, a recovery capture and a close never call it, withdrawn or not.
- [ ] 3.5 A rename leaves every byte after the header as it was, with LF and with CR LF endings, and one whose new header is
  too long, holds a NUL or reads back differently is refused with the file unchanged.
- [ ] 3.6 A new module's header is held to the same limits.
- [ ] 3.7 A source test fails if product code calls an add-in's module format outside the wrapper.

## 4. Finish

- [ ] 4.1 `openspec validate 2026-12-22-third-party-module-formats --type change --strict`, then archive.
