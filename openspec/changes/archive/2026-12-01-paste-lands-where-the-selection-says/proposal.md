## Why

The designer pasted each copy a grid step from its original, back into the container it was copied from, and the
spec asked for that offset so a copy would not land on top of its source. VB6 does neither: it pastes where the
selection says, with the group's top-left at that container's top-left (#1480, oracle PR #6058).

## What Changes

- Rename the requirement "Controls SHALL be copyable within the IDE, pasting offset and renamed" to "Controls SHALL be
  copyable within the IDE and renamed on paste".
- Choose the paste's container from the selection: the form when it or several controls are selected; one selected
  container unless the copy came from it; otherwise the selected control's container.
- Place the pasted group with its smallest Left and Top at that container's top-left, keeping its spacing, with a
  Line counted by its endpoints.
- Drop the paste offset and the source-container rebase.

## Impact

- Affected spec: `form-designer`.
- Affected code: `DesignerClipboard` and `FormEditViewModel.PasteControls`.
