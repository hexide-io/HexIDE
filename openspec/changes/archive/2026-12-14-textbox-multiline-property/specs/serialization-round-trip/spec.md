## ADDED Requirements

### Requirement: A TextBox's MultiLine is a modelled property

HexIDE SHALL model a TextBox's `MultiLine` as a Boolean property that the Properties window lists and the designer
sets. The reader SHALL model a single line whose number is whole, as VB6's `-1` is, and keep any other spelling's
line as written. The writer SHALL write `MultiLine = -1 'True` for a multi-line box and no line for a single-line
one ([#6775](https://github.com/hexide-io/HexIDE/issues/6775)).

#### Scenario: Loading the line VB6 writes
- **WHEN** a TextBox's block holds `MultiLine = -1 'True`
- **THEN** the property reads True, the box is multi-line, and the save writes the line between `Left` and `TabIndex`

#### Scenario: A spelling VB6 does not write
- **WHEN** a TextBox's `MultiLine` line holds `0.5`, `1&`, `True` or `NaN`, or the block holds two `MultiLine` lines
- **THEN** the lines are saved as written, and the box is multi-line where the first line with a number has one other than 0

#### Scenario: Making a drawn TextBox multi-line
- **WHEN** the designer sets a TextBox's `MultiLine` to True
- **THEN** the save writes `MultiLine = -1 'True`, and the box's `Text` is saved by the multi-line rule
- **WHEN** it is set back to False
- **THEN** the save writes no `MultiLine` line
