# Tasks: IDE looks (#7491)

Security work: each slice is a Claude security draft, reviewed by the supervisor. None goes to a Codex lane. hexide-gen
reviews the trust slices (§2, §3).

## 0. Decisions before building

- [x] 0.1 The maintainer answers design.md §15: the VB6 build's default, where the look's code lives, the icon route,
      and a bundled font. Done 2026-12-21.
- [x] 0.2 Admin and the supervisor change CLAUDE.md's `Classic.Avalonia.Theme` paragraph (design.md §9), under the
      two-key rule. Done with 3.3.

## 1. The spike, before anything else

- [x] 1.1 In a scratch branch, merge a look's `Button` theme into a window's resources. Inside a scope that
      re-supplies the core's `Button` theme, check whether the subtree draws with the core theme. If it can't, stop and
      revise design.md §4 before any other task. Done 2026-12-21 with a stand-in theme, on branch `spike/7491-scope`:
      it can, if the themes are in place before the content attaches (design.md §4).
- [x] 1.1b Extend the spike: a control in a scope whose context menu opens in a popup, and a menu item pinned to the
      core look, with its submenu. Check that both keep the core theme (design.md §5). Done 2026-12-21 on the same
      branch. The popup is covered, and an item is pinned by its own resources, not its `Theme` (design.md §4).
- [x] 1.2 Render a button under Classic.Avalonia's theme at 100%, 125% and 150%. Sample its bevel pixels, and record
      whether one-pixel edges stay unblended. Find what it takes: layout rounding, snapping, or the decorator's own
      drawing. Done 2026-12-21: unblended at both scales with nothing added (design.md §10).
- [x] 1.3 Dump the main window's paths with and without the look, and record how many differ (design.md §16). Done
      2026-12-22 with the retro look's own themes: none of the main window's 172.
- [x] 1.4 Load `Classic.Avalonia.Theme` through an `AddinLoadContext` for a package without its own copy, and check
      that it resolves to the host's (design.md §7, check 3). Done 2026-12-21: it does, an older request does too, and
      a newer one throws.

## 2. The grant

- [x] 2.1 Add the `Looks` family to `RegistrationGrant`, for HexIDE's own add-ins only, with two allowlists: `LookThemeTypes`
      and `LookSetterProperties` (design.md §2). Don't widen `ResourceTypeAssemblies`.
- [x] 2.2 Extend `RegistrationGrantsTests`: no look grant reaches a key the trust and consent views read, and only the
      provider HexIDE composes matches a look grant.
- [x] 2.3 Tests for the setter check: a look setting `Command` on `Button` is refused, so is one setting `IsVisible`
      under a nested selector, and so is a setter bound to anything but a colour theme key.

## 3. The seam and activation

- [x] 3.1 Add `RegisterLook` to the owned host, with its PublicAPI entries. It reads every key and every setter
      against the look's allowlists and records the look without activating it.
- [x] 3.2 Add the `activeLook` setting, and classify it as an allowed profile setting (`ProfileBundle.cs`,
      `docs/white-label.md`, `openspec/specs/profiles`).
- [x] 3.3 Activate at start-up after add-ins register. Apply the checks in order (design.md §7): the owner's state,
      the framework version (same major, not newer, for `Avalonia*` and `Classic.Avalonia.Theme`), and no carried
      Classic.Avalonia theme package. Fall back to the core look with a notice and a log line on any failure. Load
      nothing in recovery mode.
- [x] 3.3b The crash-loop guard: mark the look in the profile before the first frame, clear it after, and skip a look
      whose mark survived the last start, with a notice in Options.
- [x] 3.4 Apply the look to the main window and to the allowlisted IDE dialogs (design.md §4), deciding as each dialog
      opens: a view model whose `IsSecurityPrompt` is true gets no look, whatever its type. A test opens a message box
      with `MessageBoxLayout.SecurityPrompt` and checks it.
- [x] 3.5 Add `CoreLook.Pinned`, which gives an element the core's themes before it's shown. Pin the form design surface,
      every trust surface design.md §5 lists, and Tools → Stop Automation. The look setting's own pin comes with 3.6, and
      the icon keys with 3.8.
- [x] 3.5b Add the `CoreLook.Indicator` mark, on both automation sections and Tools → Stop Automation.
- [x] 3.6 Add Options → Environment → Look: the core look and each registered look, with the next-start note, the
      suspended note under high contrast, and the reason a look didn't load.
- [x] 3.7 Suspend the look under high contrast (design.md §8).
- [ ] 3.8 Make a look's icons replace the core's by key, through the icon factory.

## 4. The guards

- [x] 4.1 The trust-surface test: with a test look active, every pinned surface draws with the core themes, and each
      indicator is shown once its parent is open. It reads the surfaces from the code, as design.md §5 says.
- [ ] 4.2 The path test: dumps of the main window, a docked tool and Options are the same under the core look and
      under each shipped look.
- [ ] 4.3 The scope test: a running program's form, the runtime's `MsgBox` and the designer's pictures draw the same
      with a look active.

## 5. The retro look (in `hexide.basic`, or its own package, per 0.1)

- [ ] 5.1 `HexIDE.Basic.Look`, MIT, binding to the core's copy of Classic.Avalonia's theme package. The packer
      refuses a look package that carries its own copy.
- [x] 5.2 Theme the common controls in design.md §10's first group, each with a `ClassicRenderTests` case at 100%,
      125% and 150%. First list, by reading the core themes, which parents give their item containers a theme through
      `ItemContainerTheme`, and theme those parents too (design.md §10). Done 2026-12-22, in `RetroLookTests`. `Menu` is the
      only such parent, and a test says so.
- [x] 5.3 For each control in §10's second and third groups (Dock, `DataGrid`, `ColorPicker`, the editor, and
      HexIDE's own controls), decide whether to draw it in the look or leave it in the core look. Record each
      decision in design.md, with its test. Done 2026-12-22 (design.md §10).
- [ ] 5.4 The icon set, under the clean-room checklist, with provenance for each drawing (design.md §12).
- [x] 5.5 Fonts: the system's, per 0.1. Done 2026-12-22: the look names no font family.
- [ ] 5.6 A live check in the Debug IDE at 150% scaling: the main window, a docked tool, Options, and a running
      program under the look. A person presses Allow at the add-in's first load, since automation can't answer that
      prompt.

## 6. Specs and docs

- [ ] 6.1 Revise the live requirements in design.md §13 as MODIFIED deltas in this change.
- [ ] 6.2 `docs/MISSING_FEATURES.md` and a changelog fragment, when the retro look ships.
- [ ] 6.3 `openspec validate --strict`, then archive.
