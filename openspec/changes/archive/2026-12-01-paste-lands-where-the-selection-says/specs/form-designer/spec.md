## RENAMED Requirements

- FROM: `### Requirement: Controls SHALL be copyable within the IDE, pasting offset and renamed`
- TO: `### Requirement: Controls SHALL be copyable within the IDE and renamed on paste`

## MODIFIED Requirements

### Requirement: Controls SHALL be copyable within the IDE and renamed on paste
The designer SHALL support copying, cutting and pasting the selected controls, retaining their properties.
Pasted controls SHALL take the next available name in their series. The clipboard SHALL be private to the IDE.
Copying a container SHALL copy what it holds and retain the contents' container-relative positions.

The designer SHALL paste into the form when the form or several controls are selected. With one control
selected, it SHALL paste into that control if it is a container and did not supply the copy. Otherwise it
SHALL paste into the container holding that control, or into the form if the control is on the form. A paste
into an SSTab SHALL join the page showing. A control restored by a paste after cutting is a fresh instance.

The pasted group SHALL keep its spacing, with the smallest Left and Top at the target container's origin.
A Line SHALL contribute the smaller X and smaller Y of its endpoints in the source container's scale and
move both endpoints with the group.

VB6 uses the target container's top-left as the paste origin, including on a repeated paste. The selection
determines the target, and the copied positions determine the spacing within the group. Generated names keep
the pasted controls distinct. The private clipboard holds designer controls for reuse within the IDE.
[VB6 measurements](../../../../../../docs/vb6-fidelity-oracle/the-tabindex-a-new-or-pasted-control-takes.md#renaming-a-control-to-a-name-in-use-and-pasting-a-copied-control-2026-11-21-1397-1480-design-time-ide-sp6),
[#1480](https://github.com/hexide-io/HexIDE/issues/1480), [oracle PR #6058](https://github.com/hexide-io/HexIDE/pull/6058).

#### Scenario: Copying and pasting a control
- **WHEN** a control is copied and pasted with the form selected
- **THEN** a copy appears at the form's top-left, with its properties and a newly generated name

#### Scenario: Pasting twice
- **WHEN** a button is pasted twice on the form, leaving the first copy selected for the second paste
- **THEN** both copies land at the form's top-left

#### Scenario: Pasting a container twice
- **WHEN** a container is pasted on the form, then pasted again with the first copy selected
- **THEN** the second copy lands inside the first, at its top-left

#### Scenario: Cutting controls
- **WHEN** controls are cut and then pasted with the form selected
- **THEN** they are removed and reappear with their group's top-left at the form's origin

#### Scenario: Copying a container
- **WHEN** a container is copied and pasted
- **THEN** the copy holds copies of the contents, and changing one copy's contents does not change the other's

#### Scenario: Cutting a container that holds a control HexIDE does not model
- **WHEN** a container holding a control HexIDE does not model is cut and pasted on the same form
- **THEN** the pasted container holds that control, which is written back as it was read, with the companion records
  it cites

#### Scenario: A control's own properties HexIDE does not model
- **WHEN** a control with properties HexIDE does not model is copied or cut, and pasted
- **THEN** the pasted control has them, with the companion records they cite

#### Scenario: Pasting a control back into the container it was copied from
- **WHEN** a control copied out of a container is pasted with that container or one of its non-container children selected
- **THEN** the copy is placed at that container's top-left

#### Scenario: Pasting a control where its container is not present
- **WHEN** a control copied out of a container is pasted on another form with that form selected
- **THEN** the copy is placed at that form's top-left

#### Scenario: Pasting with several controls selected
- **WHEN** controls are pasted while several controls are selected, even if the selection is entirely in one container
- **THEN** the paste goes to the form

#### Scenario: Pasting a group of controls
- **WHEN** a group of controls is pasted into a container
- **THEN** the smallest Left and Top of the group land at the container's origin and the controls keep their spacing
- **AND** a Line's endpoints move with the group

#### Scenario: Pasting a container with its source selected
- **WHEN** a container is pasted with the source of the copy still selected
- **THEN** the copy is placed at the top-left of the container that holds the source, or of the form if the source is on it
