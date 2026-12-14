## MODIFIED Requirements

### Requirement: TextBox text in a form companion

A `VB.TextBox` SHALL load up to 65,535 bytes of supported `Text` from a companion record whose declared
length accounts for all of it: a one-byte length, `FF` and a two-byte length, or, after `$`, a four-byte
length, little-endian. A longer or otherwise unreadable record SHALL leave `Text` unset and keep the form
unsaveable, including on Save As ([#6724](https://github.com/hexide-io/HexIDE/issues/6724)).
The reader SHALL also leave `Text` unset and keep the form unsaveable when saving the decoded value
would write a NUL into the designer text ([#6750](https://github.com/hexide-io/HexIDE/issues/6750)).

Saves of text up to 65,535 bytes SHALL follow the forms measured in
[#5843](https://github.com/hexide-io/HexIDE/issues/5843) and
[#6686](https://github.com/hexide-io/HexIDE/pull/6686).
The reader and writer SHALL use the form's ANSI code page for text outside ASCII and count bytes for
the threshold and each length. Reads with no known ANSI code page, UTF-8 forms and byte-for-byte fallback
forms SHALL use ASCII only.
Invalid ANSI bytes SHALL keep the existing unreadable citation outcome and name the code page in the cause.
A save SHALL refuse companion text the form's code page cannot represent. The ANSI rule is measured at
1252 and 932 in [oracle PR #6794](https://github.com/hexide-io/HexIDE/pull/6794).
A CR or LF SHALL put text outside ASCII in a record whatever its length, as it does ASCII, holding the code
page's bytes with the line break, measured at 1252 and 932 in [oracle PR #7018](https://github.com/hexide-io/HexIDE/pull/7018).

#### Scenario: Saving multi-line text
- **WHEN** a multi-line TextBox holds non-empty encodable text within the supported range
- **THEN** the form writes a plain citation, with a one-byte length through 254 bytes and `FF` followed by a two-byte length from 255 bytes
- **AND** multiple records are laid out in control order

#### Scenario: Saving single-line or empty text
- **WHEN** a single-line TextBox holds encodable text within the supported range that has 131 or more bytes or contains a CR or LF
- **THEN** the form writes a dollar-prefixed citation with a four-byte length
- **WHEN** a single-line TextBox holds 130 or fewer bytes with neither CR nor LF, or a multi-line TextBox is empty
- **THEN** the text is quoted in the form and produces no companion record

#### Scenario: Round-tripping a line break in a single-line TextBox
- **WHEN** a single-line TextBox loads text containing CR LF, LF alone, or CR alone from a dollar-prefixed companion record within the supported range, in ASCII or in the form's ANSI code page
- **THEN** saving writes the line break's original bytes in the companion record

#### Scenario: A line break in text outside ASCII
- **WHEN** a TextBox in a form read with an ANSI code page holds text outside ASCII with a CR or LF that the code page can represent
- **THEN** the save writes a companion record of the code page's bytes, the line break included, whatever its length
- **AND** loading that record reads the same text back, and a run reads it whole

#### Scenario: Loading a form with an unreadable TextBox record at run time
- **WHEN** a run loads a form whose TextBox cites a companion record HexIDE cannot decode
- **THEN** form loading refuses and names the TextBox, its `Text` property and the cause, with [#6771](https://github.com/hexide-io/HexIDE/issues/6771) for an encoding refusal and [#6731](https://github.com/hexide-io/HexIDE/issues/6731) for other causes

### Requirement: Captions, tags, tooltips and ComboBox text in a form companion

Whole dollar-prefixed citations for `Caption` on forms, Labels, CommandButtons, Frames, CheckBoxes and
OptionButtons and menus, modelled `ToolTipText`, modelled non-menu `Tag` and editable ComboBox `Text` SHALL load up to
65,535 bytes of supported text when the record is well-formed and the text can be saved without quoting a NUL.
Saves SHALL use the single-line TextBox encoding for these strings.

#### Scenario: Loading text stored in a companion
- **WHEN** a supported property cites a whole dollar-prefixed record with a four-byte little-endian length and exactly that many supported bytes
- **THEN** the property holds the decoded text. [Oracle PR #6699](https://github.com/hexide-io/HexIDE/pull/6699), [oracle PR #6747](https://github.com/hexide-io/HexIDE/pull/6747), [oracle PR #6794](https://github.com/hexide-io/HexIDE/pull/6794)

#### Scenario: Round-tripping a cited line break
- **WHEN** a supported property's dollar-prefixed record holds CR LF, LF alone or CR alone, with ASCII or with text in the form's ANSI code page ([oracle PR #7018](https://github.com/hexide-io/HexIDE/pull/7018))
- **THEN** the property holds the decoded text, including the line break
- **AND** the save writes a dollar-prefixed citation and a four-byte length followed by the original text bytes

#### Scenario: Saving a single-line value at the threshold
- **WHEN** a supported string value has 131 or more bytes and fits the supported range
- **THEN** the save writes a dollar-prefixed citation and a four-byte length followed by the text bytes
- **WHEN** the value has 130 bytes with neither CR nor LF
- **THEN** the save quotes it in the form

#### Scenario: A short cited value saves quoted
- **WHEN** a supported property loads a dollar-prefixed record holding `abcd`
- **THEN** the property holds `abcd` and the save writes it quoted in the form with no record for it

#### Scenario: Accepting a decoded record that can be saved
- **WHEN** the writer can encode the decoded text as a companion record or quote it with no NUL
- **THEN** the reader loads the text
- **WHEN** the record cannot be decoded or when quoting the decoded text would write a NUL
- **THEN** a dollar-prefixed `Caption` or `Tag` stays unset and its line and record are carried through save
- **AND** an unreadable `ToolTipText` or ComboBox `Text` stays unset and keeps the form unsaveable
- **AND** a run refuses an unreadable `Caption` or editable ComboBox `Text` during form load and names the cause ([#6731](https://github.com/hexide-io/HexIDE/issues/6731))

#### Scenario: Reading a Tag from an unreadable citation
- **WHEN** a run loads a form whose `Tag` cites a record HexIDE cannot decode, including a carried dollar-prefixed record
- **THEN** the form loads and the read refuses with the control, property and cause, even under `On Error Resume Next`
- **AND** a Locals read shows the refusal as that property's error and leaves the run going

#### Scenario: Assigning a value before reading it
- **WHEN** a running program assigns `Tag` or `ToolTipText` before using the property with an unreadable citation
- **THEN** the assignment clears the mark and later reads or hovers use the assigned value

#### Scenario: Hovering over a control whose ToolTipText has an unreadable citation
- **WHEN** a pointer hover would show a marked `ToolTipText` in a running form
- **THEN** the run reports the same refusal as a property read and the tooltip stays closed

#### Scenario: A carried FlatScrollBar cites a Tag or ToolTipText
- **WHEN** a carried FlatScrollBar has a whole plain or dollar-prefixed citation for `Tag` or `ToolTipText`
- **THEN** the runtime marks the property unreadable because it does not read the record for this control
- **AND** a read or tooltip hover refuses with the control, property and cause until the program assigns the property ([#6782](https://github.com/hexide-io/HexIDE/issues/6782))

#### Scenario: A cited Dropdown List's Text
- **WHEN** a ComboBox with `Style = 2` cites a companion record for its `Text`
- **THEN** `Text` stays unset and the form is unsaveable, even when the style line follows the citation
- **AND** the running Dropdown List ignores the saved `Text`, as for quoted text in [#926](https://github.com/hexide-io/HexIDE/issues/926)

### Requirement: Refuse a save that would quote a line break or NUL

When HexIDE's VB6 designer writer would emit a CR, LF or NUL inside a quoted property value, the IDE
SHALL refuse the entire save or Make before writing any file. The refusal SHALL name every affected
form or designer module, control, and property, including the index of a control-array element and the
project name for duplicate form names. Save As SHALL check after the path is chosen. This save rule
protects the files until HexIDE writes these values as VB6 does, which the [measurements](../../../../../../docs/vb6-fidelity-oracle/a-caption-tag-tooltiptext-or-combobox-text-in-the-frx.md) now describe. [#6687](https://github.com/hexide-io/HexIDE/issues/6687), [#6771](https://github.com/hexide-io/HexIDE/issues/6771)

#### Scenario: A line break beyond the companion codec's range
- **WHEN** a user saves a caption or TextBox text outside ASCII that contains a line break in a form read as UTF-8 or byte for byte, which has no ANSI code page for a record, so the text would be written quoted
- **THEN** the save refuses with the affected property's name and leaves the files untouched

#### Scenario: A line break in a menu caption
- **WHEN** a menu's caption contains ASCII text with CR or LF within the supported size
- **THEN** the save writes a dollar-prefixed companion record for the caption

#### Scenario: A quoted NUL
- **WHEN** a short caption or single-line TextBox value containing a NUL would be quoted
- **THEN** the save refuses and names its location

#### Scenario: A quoted NUL beside a companion record
- **WHEN** the designer renders a quoted NUL beside a companion citation for a dirty check, header refresh or recovery copy
- **THEN** the render preserves the quoted value and places the companion citation
- **AND** a save still refuses before writing either file

#### Scenario: A value that the writer does not quote
- **WHEN** a line break or NUL is written in a companion record, or an omitted property such as Dropdown List `Text` contains one
- **THEN** the quoted-text check allows the save
