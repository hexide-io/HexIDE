## 1. Design acceptance

- [ ] 1.1 The security review passes the design.

## 2. The format (#7797, #7798)

- [ ] 2.1 Give every project opened through `OpenAsync` HexIDE's own wrapper as its `Format`. It decides per module by the
  rule in design.md, as the module opens, is added or reloads, and keeps the answer with the module.
- [ ] 2.2 Decode a plain file by design.md's order.
- [ ] 2.3 Refuse a rename of a plain module, and an add where nothing says what a new module looks like, each with a reason,
  from the menus and from automation.
- [ ] 2.4 Leave out and name a component whose file isn't a plain file name, or whose version is out of range. Share the
  rule with #7735's rather than write it twice.
- [ ] 2.5 Say in `AddinProjectType.Format`'s remarks, and beside its refusal, that it stays HexIDE's own, and why.

## 3. Tests

- [ ] 3.1 Which format, one case each: a VB6 header with a VB6 extension and with any other; a headerless `.bas` and `.cls`,
  with and without `FormFormat = "vb6"`; a `.cls` of another language; no VB6 type registered.
- [ ] 3.2 A plain module saves byte for byte apart from the edit, with LF and with CR LF endings.
- [ ] 3.3 Decoding, byte for byte: a UTF-8 file with no mark, holding `é`, that gains another; an ASCII file that gains one, and
  is saved as UTF-8; a file in the host's code page; one with a mark.
- [ ] 3.4 An edit that makes a plain module's text begin with a VB6 header saves as typed, and is still plain until it's
  reopened. An edit that removes a VB6 module's header line doesn't make it plain.
- [ ] 3.5 A project of VB6 files with headers saves exactly as before, a host document's module included.
- [ ] 3.6 With no VB6 type registered, a project opens, edits, saves, reloads and recovers.
- [ ] 3.7 The wrapper is never asked for a project file, a group or a whole-project read.
- [ ] 3.8 A component's file name holding a line break, a folder or another computer is left out before anything touches it.

## 4. By hand

- [ ] 4.1 Under `--no-vb6`: open, edit, save, close and recover an add-in's project.
- [ ] 4.2 With VB6's type: the same for a project that mixes `.bas` files and another language's.

## 5. Finish

- [ ] 5.1 `openspec validate 2026-12-22-contributed-modules-keep-their-text --type change --strict`, then archive.
