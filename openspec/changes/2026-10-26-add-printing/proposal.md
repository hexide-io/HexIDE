# Code text printing

## Why

File → Print, File → Print Setup and Project Explorer → Print are stubs (#45). Printing code lets
users review a selection, module or project on paper without exporting it through another editor.
Jen accepted the platform paths and defaults from `docs/printing.md` on 2026-10-25. This change records
those contracts and tracks implementation by phase.

## What Changes

- Introduce the `printing` capability for code scopes, immutable snapshots, pagination, session Setup,
  platform dialogs, submission, cancellation and failure handling.
- Use one snapshot and paginator with Windows printer-DC output, macOS PDF print operations and Linux
  PDF submission through the host's printing client tools, preceded everywhere by a shared scope dialog.
- Record accepted defaults: printer-default paper, 12.7 mm margins, editor font, black on white and
  line numbers off. Setup is session-only.
- Keep form images, Form As Text, runtime printing and rectangular selections outside this delivery.

## Capabilities

### New Capabilities

- `printing`: code text printing and page setup on Windows, macOS and Linux.

### Modified Capabilities

None. Existing commands and live capability specs remain unchanged until implementation lands.

## Impact

Phase 1 supplies editor and project snapshots, layout and PDF output. `design.md` records the accepted
design from `docs/printing.md` and the renderer version and licence provenance. Future phases cover
command routing, localized dialogs and platform adapters.

`tasks.md` tracks implementation and platform verification. Keep this change open until the phases
are complete. The Print commands are still stubs and MISSING_LANGUAGE counts remain unchanged.
