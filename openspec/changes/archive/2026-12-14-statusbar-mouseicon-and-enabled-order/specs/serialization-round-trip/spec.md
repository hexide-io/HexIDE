## MODIFIED Requirements

### Requirement: Unchanged inherited control fonts stay implicit on save

When saving a `VB.Form`, HexIDE SHALL omit an intrinsic control's copied Font block while both
the control and the form still have the font copied at load. It SHALL preserve an explicit control
Font block and write the control's current font if either font differs from the copy. The omitted
blocks were measured in [#5836](https://github.com/hexide-io/HexIDE/issues/5836) and
[oracle PR #5856](https://github.com/hexide-io/HexIDE/pull/5856).

When saving a loaded `MSComctlLib.StatusBar`, HexIDE SHALL also omit its inherited Font block while
both the control and the form still have the font copied at load. It SHALL write an explicit Font
block even when its value equals the default or the form's font. A Font block written for a loaded
StatusBar SHALL use GUID `{0BE35203-8F91-11CE-9DE3-00AA004BB851}` and follow the saved `Panels` block
when present. HexIDE SHALL preserve the seven fields of an unchanged Font block in their saved order.
If either font differs from the inherited copy, the block SHALL record the StatusBar's current font.
[#6554](https://github.com/hexide-io/HexIDE/issues/6554) and
[oracle PR #6560](https://github.com/hexide-io/HexIDE/pull/6560).

On a StatusBar, the writer SHALL emit `MousePointer`, `Enabled`, `Font`, `MouseIcon` and `OLEDropMode` in that order
after `Panels`, whenever those properties are written. A carried `MouseIcon` SHALL keep its line and picture record.
[#6861](https://github.com/hexide-io/HexIDE/issues/6861), [oracle PR #7019](https://github.com/hexide-io/HexIDE/pull/7019).

#### Scenario: A form is saved with unchanged inherited fonts

- **GIVEN** a form declaring Arial 8.25 bold and intrinsic controls without Font blocks, including inside a Frame or PictureBox
- **WHEN** the form is saved with its original font and the controls still have their copied font
- **THEN** the form keeps its Font block and the controls' blocks still omit Font

#### Scenario: An unchanged StatusBar inherits Tahoma from its form

- **GIVEN** a form with Tahoma 8.25 and a StatusBar without a Font block
- **WHEN** the form is saved and reloaded
- **THEN** the StatusBar has no Font block in the saved form and reloads with Tahoma 8.25

#### Scenario: A StatusBar explicitly uses MS Sans Serif on a Courier New form

- **GIVEN** a form with Courier New 9.75 and a StatusBar with an explicit MS Sans Serif 8.25 Font block
- **WHEN** the form is saved and reloaded
- **THEN** the StatusBar's Font block keeps its GUID and fields after `Panels`
- **AND** the StatusBar reloads with MS Sans Serif 8.25

#### Scenario: A StatusBar saves its own run after Panels in VB6's order
- **GIVEN** a StatusBar whose file puts `OLEDropMode`, `Enabled = 0` and a Font block before `_Version`, and `MousePointer = 99` and a `MouseIcon` citation after `Panels`
- **WHEN** the form is saved
- **THEN** the block reads `_Version`, `Panels`, `MousePointer`, `Enabled`, the Font block, `MouseIcon` and `OLEDropMode`, and the icon's record is unchanged
