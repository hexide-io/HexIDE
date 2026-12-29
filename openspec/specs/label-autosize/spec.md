# label-autosize Specification

## Purpose
Define Label AutoSize in the runtime and form designer, including its triggers, caption measurement, placement,
and the designer's undo behavior. Centered WordWrap avoids VB6's repeated width growth.
Sources: [#922](https://github.com/hexide-io/HexIDE/issues/922), the
[oracle](../../../docs/vb6-fidelity-oracle/autosize-on-a-label-and-a-picturebox.md), and
[measuring PR #4984](https://github.com/hexide-io/HexIDE/pull/4984) and
[measuring PR #6136](https://github.com/hexide-io/HexIDE/pull/6136).

## Requirements

### Requirement: Runtime Label AutoSize responds to content changes
A runtime Label with AutoSize True SHALL recompute its dimensions on a changed Caption, Font, BorderStyle or WordWrap. It SHALL recompute on every assignment of AutoSize True, including when already True. It SHALL retain saved dimensions on load and explicit Width/Height until a trigger.

#### Scenario: A changed caption fits and an identical assignment holds
- **GIVEN** an AutoSize Label loaded at 3000 by 1000 twips with Caption Hello
- **WHEN** the program assigns Caption Hi
- **THEN** it resizes to the text and keeps the left edge for Left Justify
- **WHEN** the program assigns Width 5000 and then Caption Hi again
- **THEN** Width remains 5000

#### Scenario: Adding a border refits the caption
- **GIVEN** a running AutoSize Label on Windows in MS Sans Serif 8.25 with Caption Hello, 3-D Appearance, no border and saved dimensions of 3000 by 1000 twips
- **WHEN** the program changes BorderStyle to Fixed Single
- **THEN** Width is 420 and Height is 255 twips

### Requirement: Caption measurement uses the Label's own font
On Windows, a runtime Label SHALL measure the drawn caption in its VBFont through GDI at 96 DPI. Elsewhere it SHALL approximate using whole-pixel glyph advances in the drawn font, without overhang. The extent SHALL include the border. CR, LF and CRLF SHALL delimit lines, including empty lines. WordWrap SHALL wrap at the old width less the border and widen only for a word needing more space.

#### Scenario: Windows measures the default font
- **GIVEN** a running AutoSize Label on Windows in MS Sans Serif 8.25 with no border and Caption x
- **WHEN** Caption becomes Hello
- **THEN** Width is 360 and Height 195 twips

### Requirement: Label drawing uses the caption layout
Fixed-size Labels and AutoSize Labels with WordWrap SHALL draw the lines determined by the caption measurement rule at the Label's width less its border. Lines SHALL break at spaces, after full-width letters and at explicit CR, LF and CRLF. The drawing SHALL keep an overlong word on its line and clip it at the border. Leading spaces SHALL count towards their line's width. A line that has only a part of its height SHALL show that part. Where the drawn font's letters are wider than VB6's, a line that fits in VB6 SHALL have them drawn closer, by a fifth of their width at most. See the [measurements](../../../docs/vb6-fidelity-oracle/an-empty-listbox-an-empty-image-and-a-label-narrower-than-its-caption.md).

#### Scenario: A hyphenated caption in a narrow box
- **GIVEN** a fixed-size Label in MS Sans Serif 8.25 with caption Hello-Hello and a 24-pixel box
- **THEN** it draws a single line clipped at the edge with either value of WordWrap

#### Scenario: A Japanese caption breaks without a space
- **GIVEN** a fixed-size Label whose caption has no space and is wider than its box, in Japanese letters
- **THEN** it goes on to the next line after a full-width letter

#### Scenario: Leading spaces take room
- **GIVEN** a fixed-size Label 54 pixels wide in MS Sans Serif 8.25 whose caption is two spaces and Hello Hello
- **THEN** the second word goes to the next line

#### Scenario: What a change redraws
- **WHEN** Caption, Width, Font, BorderStyle, AutoSize, WordWrap or UseMnemonic changes, in a run or in the designer
- **THEN** the lines are worked out again
- **AND** Alignment applies to each line, and the access key stays on its original character

### Requirement: Unwrapped break-only captions count pairs from the left
A caption drawn as only CR and LF with WordWrap False SHALL use one pixel of text width and one line plus one more per break. Adjacent CR and LF in either order SHALL count as one break, paired from the left.

#### Scenario: LF followed by CR is one break in a break-only caption
- **GIVEN** a running AutoSize Label on Windows in MS Sans Serif 8.25 with WordWrap False and no border
- **WHEN** Caption becomes vbLf & vbCr
- **THEN** Width is 15 and Height is 390 twips

### Requirement: Placement preserves the alignment edge without centered WordWrap creep
The Label SHALL round the old rectangle to whole pixels, keep the edge named by Alignment and grow downward. If the result equals the rounded old rectangle, it SHALL keep the original unsnapped values; otherwise it SHALL write all four whole-pixel values. With WordWrap and Center, content width equal to the old pixel width SHALL retain Left and Width to avoid VB6's repeated two-pixel growth.

#### Scenario: Centered WordWrap does not creep
- **GIVEN** a centered WordWrap Label on Windows in MS Sans Serif 8.25 at Left 600, Width 1000 and Height 195 twips
- **WHEN** its caption becomes the measured four-line sentence
- **THEN** Left is 600, Width 1005 and Height 780, deliberately diverging from VB6's 585 / 1035 / 780
- **AND** when content width equals the old rounded width, Center keeps its Left and Width

#### Scenario: An unchanged rectangle keeps fractional dimensions
- **GIVEN** a left-justified WordWrap Label at Width 1000 twips
- **WHEN** its new rectangle equals its rounded old rectangle
- **THEN** Width stays 1000 rather than snapping to 1005

### Requirement: Other assignments and designer edits retain dimensions
Alignment changes and identical Caption, Font, BorderStyle or WordWrap assignments SHALL retain existing dimensions. Identical BorderStyle and WordWrap assignments remain unmeasured in VB6. In the designer, changing the preview's Caption, BorderStyle or WordWrap SHALL retain its dimensions.

#### Scenario: Changing BorderStyle or WordWrap on the designer preview
- **WHEN** the designer preview changes the Label's BorderStyle or WordWrap
- **THEN** AutoSize does not recompute dimensions

### Requirement: Designer Label AutoSize fits Properties edits as one undo step
When a Properties edit changes Caption on a Label with AutoSize True or changes AutoSize to True, the designer SHALL use the runtime caption measurement and alignment rules to update Left, Width and Height as needed. The designer SHALL undo the edit and resize together, a deliberate divergence from VB6's [Properties window undo behavior](../../../docs/vb6-fidelity-oracle/autosize-on-a-label-and-a-picturebox.md#undo-after-vb6s-designer-resizes-an-autosize-label-2026-12-02-922-ide-sp6).

#### Scenario: A Caption edit fits an AutoSize Label
- **GIVEN** a left-justified AutoSize Label in MS Sans Serif 8.25 on Windows, without a border, at Left 600 and 3000 by 1000 twips
- **WHEN** Caption changes from Hello to Hello, world, a longer caption in Properties
- **THEN** Left stays at 600 and Width and Height become 2055 and 195 twips
- **AND** one Undo restores Hello and the saved dimensions

#### Scenario: Enabling AutoSize fits the existing caption
- **GIVEN** the same Label with AutoSize False and Caption Hello
- **WHEN** AutoSize changes to True in Properties
- **THEN** Width and Height become 360 and 195 twips
- **AND** one Undo restores AutoSize False and the saved dimensions

### Requirement: Opening the form and editing BorderStyle, WordWrap or Font retain Label dimensions
Opening the form and editing BorderStyle, WordWrap or Font SHALL retain the existing dimensions.

#### Scenario: Opening the form or editing BorderStyle, WordWrap or Font
- **WHEN** the form is opened or BorderStyle, WordWrap or Font is edited
- **THEN** the existing dimensions are retained

### Requirement: Runtime UseMnemonic applies without resizing
A running Label SHALL allow reading and assigning UseMnemonic. The assignment SHALL retain existing dimensions, and subsequent resizes SHALL measure the caption as drawn with the current setting ([#6153](https://github.com/hexide-io/HexIDE/issues/6153)).

#### Scenario: Changing UseMnemonic affects the next resize
- **GIVEN** a running AutoSize Label in MS Sans Serif 8.25 with Caption `&File`, UseMnemonic True, no border and saved dimensions of 3000 by 1000 twips
- **WHEN** the program assigns UseMnemonic False
- **THEN** UseMnemonic reads False and the dimensions stay 3000 by 1000 twips
- **WHEN** the program assigns AutoSize True
- **THEN** on Windows the width is 330 twips, compared with 240 twips when UseMnemonic stays True

### Requirement: Unmeasured captions consisting only of line breaks refuse sizing
A runtime AutoSize Label with WordWrap True given a caption consisting only of line breaks other than a single CRLF SHALL refuse with HexIDE's program-facing English not-implemented error naming #922.
The designer SHALL refuse and roll back a Properties edit that needs an unmeasured size for such a caption, using the localized not-implemented message.

#### Scenario: A wrapped LF-only caption has no measured size
- **GIVEN** a running AutoSize Label with WordWrap True
- **WHEN** Caption becomes vbLf
- **THEN** it refuses as not implemented
