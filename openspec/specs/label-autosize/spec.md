# label-autosize Specification

## Purpose
Define runtime Label AutoSize: its triggers, caption measurement and placement, including the deliberate
correction to VB6's repeated centered WordWrap growth. Implementing the measured designer sizing remains pending.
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
Alignment changes and identical Caption, Font, BorderStyle or WordWrap assignments SHALL retain existing dimensions. Identical BorderStyle and WordWrap assignments remain unmeasured in VB6. In the designer, changing the preview's Caption, BorderStyle or WordWrap SHALL retain its dimensions. Runtime UseMnemonic assignment remains unbound (#6153).

#### Scenario: Changing BorderStyle or WordWrap on the designer preview
- **WHEN** the designer preview changes the Label's BorderStyle or WordWrap
- **THEN** AutoSize does not recompute dimensions

### Requirement: Unmeasured captions consisting only of line breaks refuse sizing
A runtime AutoSize Label with WordWrap True given a caption consisting only of line breaks other than a single CRLF SHALL refuse with HexIDE's program-facing English not-implemented error naming #922.

#### Scenario: A wrapped LF-only caption has no measured size
- **GIVEN** a running AutoSize Label with WordWrap True
- **WHEN** Caption becomes vbLf
- **THEN** it refuses as not implemented
