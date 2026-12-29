# form-designer Specification

## Purpose
Define how controls are selected, arranged and edited on the design surface — the multi-select model, the
alignment and spacing commands that act on it, locking, and clipboard operations.

This is the surface a VB6 developer spends most of their time on, and it is judged by muscle memory rather
than by feature list. Laying out a form without alignment tools means dragging controls a pixel at a time,
which is the difference between a designer someone can work in and one they try once. Almost everything here
depends on being able to select more than one control, which is why the selection model is specified first
and everything else is expressed in terms of it.

Undoing these operations is a separate capability (`form-designer-undo-redo`); this one covers what the
operations do.

> **Known divergence.** "Copying a container SHALL copy what it holds" is still not met when a carried
> block declares several controls and any name is taken. Tracked in [#1458](https://github.com/hexide-io/HexIDE/issues/1458).
> A single carried control whose name is taken now gets its class's next free default name, matching the
> [measured No answer for ImageList](../../../docs/vb6-fidelity-oracle/the-tabindex-a-new-or-pasted-control-takes.md).
> Applying the class's last segment to other carried classes is the naming decision recorded in #1458,
> reasoned rather than measured. The control-array question remains unimplemented for modelled and carried controls.
> A cross-form paste that includes a carried control can bring declarations for libraries it does not use.
> HexIDE cannot map a carried class to its library without reading type libraries. VB6 writes declarations for
> libraries the form uses ([#1103](../../../docs/vb6-fidelity-oracle/the-components-dialog-and-an-in-box-librarys-lines.md)).
> VB6 loads a form with a declaration no control uses and drops it on its next save. It loads a control by the
> project's `Object=` lines, not the form's (measured, oracle PR #6129). When the destination project lacks the
> library, VB6 refuses the paste and asks the user to add the library through Project/Components. HexIDE adds
> the reference so the pasted control will load, since the cut has already removed the control from its source
> ([#6130](https://github.com/hexide-io/HexIDE/issues/6130)).

The run-mode rows follow the [VB6 SP6 IDE measurements](../../../docs/vb6-fidelity-oracle/the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#a-forms-designer-while-a-run-is-paused-2026-11-21-870-ide-sp6).
The broader tab scope, state preservation, documents added during a run and external-session scope follow the
decisions in [#870](https://github.com/hexide-io/HexIDE/issues/870).

## Requirements

### Requirement: Control placement respects VB6's nesting limit

The designer SHALL NOT place a control more than 24 levels below the form by drawing, placing or
pasting. The form's direct children are at level 1. A paste SHALL check every descendant that would
be copied and refuse the whole paste if any would exceed the limit. The designer SHALL explain the
refusal in the status bar without opening a dialog.

#### Scenario: A control is drawn inside a container at level 23

- **WHEN** the developer draws a control inside a container 23 levels below the form
- **THEN** the control is placed at level 24

#### Scenario: A placement would exceed level 24

- **WHEN** drawing, placing or pasting would place any control at level 25 or deeper
- **THEN** nothing is placed and the selection and undo history stay unchanged
- **AND** the status bar shows the nesting-limit reason
- **AND** `add_control` returns `success: false` with the reason and no control name for a refused placement

VB6 SP6 refuses an over-deep draw or paste without a visible message. HexIDE shows the reason because a
silent no-op reads as a broken tool. See [#5948](https://github.com/hexide-io/HexIDE/issues/5948) and
[#5942](https://github.com/hexide-io/HexIDE/issues/5942).

### Requirement: An opened form has the keyboard

Opening a form's designer, or bringing back one that's open, SHALL give the form the keyboard, so that the commands for a
form act on it without a click ([VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#where-the-keyboard-is-after-a-form-is-opened-from-the-project-window-2026-12-24-8390-ide-sp6), #8390).

#### Scenario: A form opened from the Project window
- **WHEN** a form is opened by a double-click on its row in the Project window
- **THEN** the form has the keyboard, and Ctrl+E opens the Menu Editor
- **AND** Ctrl+Z undoes a resize of the form

#### Scenario: A form brought back from the Project window
- **GIVEN** a large form whose designer is open and scrolled, with a code window in front
- **WHEN** the form's row is double-clicked
- **THEN** the form has the keyboard and is scrolled as it was

### Requirement: The designer during a run

The IDE SHALL shut out designer tabs and design tools throughout an in-box run, running or paused. It SHALL
preserve their state for restoration at run end and SHALL refuse designer opening and mutation. External debug
sessions SHALL retain their existing behaviour.

#### Scenario: Start and pause with a designer open
- **WHEN** an in-box run starts with a form designer, Toolbox and Properties showing, then pauses
- **THEN** every open form, UserControl and PropertyPage designer leaves the document area without disposal
  or a Recently Closed entry, and no route opens or activates a designer, including one added during the run
- **AND** Toolbox, Properties and Form Layout are hidden
- **AND** View Object, Properties Window, Form Layout Window and Toolbox, their buttons and keys (F4 and
  Shift+F7), and the Project Explorer's View Object and Properties are disabled and requeried
- **AND** Property Pages stays disabled, while View Code and the Project Explorer remain available
- **AND** Immediate, Locals, Watch, Call Stack, Project Explorer, Object Browser and Color Palette retain
  their normal availability through the focused control
- **AND** if the suspended designer held keyboard focus, focus moves to the document now active in its area,
  or to the main view when that area has no document, so routed commands and their keys remain reachable
- **AND** `set_control_property`, `move_control`, `add_control`, `invoke_designer_undo`, `invoke_designer_redo`,
  `invoke_format_command` and `view_designer` refuse unchanged, explain that a project is running and the designer
  is shut until it ends, and name `stop_project`

#### Scenario: End restores only what was open
- **WHEN** the in-box run ends by any route, including a failed start
- **THEN** suspended designers return to their areas and order with their selection and undo history
- **AND** the active document stays active, and only previously visible design tools return
- **AND** a Form Layout window hidden before the run stays hidden, and opening commands are requeried

#### Scenario: Close the IDE during a run
- **WHEN** the layout is saved while the design tools are temporarily hidden
- **THEN** it retains their layout from before the run

#### Scenario: An external session
- **WHEN** an add-in debug adapter starts an external debug session
- **THEN** designer tabs and design tools retain their visibility and their View commands remain enabled

### Requirement: Changing a form's BorderStyle applies the measured designer consequences

A form's Properties window SHALL offer BorderStyle values 0 through 5, defaulting to 2 (Sizable).
Changing to a different style SHALL apply the table below as one undoable edit, leaving ControlBox
unchanged. Choosing the existing style SHALL preserve hand-set values and add no undo step.
A VB.Form root SHALL save MinButton, MaxButton and ShowInTaskbar only when False.

#### Scenario: A form changes to a different style

- **WHEN** a form's BorderStyle changes in the Properties window
- **THEN** these consequences apply, as [measured on VB6 SP6](../../../docs/vb6-fidelity-oracle/a-forms-window-styles-borderstyle-controlbox-minbutton-and-maxbutton.md) (#1596, oracle PR #5216):

| BorderStyle | MinButton | MaxButton | ShowInTaskbar |
|---|---|---|---|
| 0 None | unchanged | unchanged | False |
| 1 Fixed Single | False | False | True |
| 2 Sizable | True | True | True |
| 3 Fixed Dialog | False | False | False |
| 4 Fixed ToolWindow | False | False | False |
| 5 Sizable ToolWindow | False | False | False |

- **AND** one undo restores BorderStyle and all three consequences to their earlier values
- **AND** a save omits Sizable's BorderStyle line and writes other styles with their VB6 names in property order

#### Scenario: A form changes from Sizable to another style and back

- **WHEN** a Sizable form changes to each other style and then back to Sizable
- **THEN** each intermediate save writes only the False consequences from the table
- **AND** the save back at Sizable omits BorderStyle, MinButton, MaxButton and ShowInTaskbar
- **AND** undoing a change from Sizable to Fixed Dialog also saves none of the three boolean lines

#### Scenario: A form holds an explicit True

- **WHEN** MinButton, MaxButton or ShowInTaskbar is True, whether loaded from a file or set by hand
- **THEN** a save omits that property line

Client-origin movement is not specified here: the oracle measured only one starting position.

### Requirement: Windowless controls draw below windowed siblings regardless of file order

Within each container, the designer SHALL draw Label, Shape, Line, Image and the OLE container below windowed siblings,
regardless of their block order in the file. The existing first-block-on-top rule SHALL remain within
each plane. An unedited form SHALL remain clean and SHALL NOT be rewritten. A save after an edit SHALL
write windowed blocks before windowless blocks, preserving each plane's order and every property,
including TabIndex, as measured in [#1517](https://github.com/hexide-io/HexIDE/issues/1517) and
[oracle PR #4518](https://github.com/hexide-io/HexIDE/pull/4518).

In a container without carried controls, Timer, ImageList and CommonDialog SHALL count as windowed siblings
in the designer's draw order and the form's save order. [#6536](https://github.com/hexide-io/HexIDE/issues/6536) records the save
measurements in [oracle PR #6538](https://github.com/hexide-io/HexIDE/pull/6538) and the Timer's
stacking measurements in [oracle PR #6548](https://github.com/hexide-io/HexIDE/pull/6548).

[#7943](https://github.com/hexide-io/HexIDE/issues/7943) records where VB6 saves and draws an empty OLE container beside a
Label and a CommandButton. One holding an object wasn't measured.

#### Scenario: A form with an OLE container is saved untouched

- **WHEN** a form holding Command1, Label1 and OLE1 in that block order is opened and saved
- **THEN** the file lists them in that order, and the designer and a running form draw OLE1 under Label1

#### Scenario: A Label precedes a button in a hand-edited form

- **WHEN** the form opens with a Label block before a CommandButton block in the same container
- **THEN** the Label draws underneath the button and the form has no unsaved changes
- **WHEN** the developer edits the code and saves
- **THEN** the button block precedes the Label block, with their property lines unchanged
- **AND** the same rule applies independently to nested containers

#### Scenario: A Timer follows a Label between two buttons

- **WHEN** a hand-edited form opens with Command1, Label1, Timer1 and Command2 in that block order
- **THEN** from top to bottom the designer stacks Command1, Timer1, Command2 and Label1, and the form stays clean
- **WHEN** the developer edits the code and saves
- **THEN** the file lists Command1, Timer1, Command2 and Label1 in that order, with their property lines unchanged

### Requirement: An unselected Line takes a press near its segment

The designer SHALL hit-test an unselected Line by the distance to its segment in designer pixels.
The press is within reach when its distance is at most half the pen width plus 3 pixels, including
past either endpoint. This rule fits the symmetric cases measured at 96 dpi in
[#163](https://github.com/hexide-io/HexIDE/issues/163) and [oracle PR #6041](https://github.com/hexide-io/HexIDE/pull/6041).

#### Scenario: A press near a Line extends beyond its preview

- **WHEN** the developer presses 3 designer pixels above an unselected horizontal 1-pixel Line
- **THEN** the Line takes the press

#### Scenario: A press in the empty part of a Line's preview

- **WHEN** the developer presses inside the preview box of an unselected diagonal Line, beyond the stroke's reach
- **THEN** the press reaches whatever is underneath at that position

### Requirement: A control designer double-click writes its measured default event

The designer SHALL use the declared default event independently of event-list order, matching the
[VB6 SP6 measurements in #4411](https://github.com/hexide-io/HexIDE/issues/4411) from
[oracle PR #4460](https://github.com/hexide-io/HexIDE/pull/4460).

#### Scenario: Double-click a measured in-box control

- **WHEN** a control in this table is double-clicked
- **THEN** the code window opens its named handler, creating it if absent

| Controls | Event |
|---|---|
| PictureBox, Label, CommandButton, CheckBox, OptionButton, ListBox, Image | Click |
| FileListBox | Click ([VB6 SP6 measurement](../../../docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md)) |
| TextBox, ComboBox, HScrollBar, VScrollBar, DriveListBox, DirListBox | Change ([VB6 SP6 measurement](../../../docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md)) |
| Frame | DragDrop(Source As Control, X As Single, Y As Single) |
| Timer | Timer |
| Shape, Line | None: open code without creating a handler |

#### Scenario: An unmeasured control or control-array element

- **WHEN** a control outside the measured table is double-clicked
- **THEN** its first-event behavior is retained pending measurement
- **WHEN** a control-array element's handler is created
- **THEN** its existing `Index As Integer` argument is retained pending measurement
- **AND** runtime DragDrop delivery is unchanged

#### Scenario: Double-click a TextBox

- **WHEN** the user double-clicks Text1 in the designer
- **THEN** the code window opens Text1_Change, creating its stub if absent, even if KeyDown is listed first

#### Scenario: Double-click a Frame or Shape

- **WHEN** the user double-clicks Frame1
- **THEN** the code window creates or navigates to Frame1_DragDrop with the measured arguments
- **WHEN** the user double-clicks Shape1
- **THEN** the code window opens without creating an event handler

### Requirement: Refuse negative designer control sizes

The Properties window and `add_control`, `move_control` and `set_control_property` SHALL refuse a
negative Width or Height before changing any control, recording undo or saving. Zero and positive
sizes SHALL retain existing behaviour within the typed position bounds below. Negative Left and Top SHALL remain allowed.

#### Scenario: Refuse a negative size atomically
- **WHEN** a designer edit supplies a negative Width or Height
- **THEN** the control collection, properties, undo history and saved file remain unchanged
- **AND** the Properties window shows a localized "Invalid property value" refusal
- **AND** an automation reply explains that VB6 cannot load a form holding a negative size, naming
  #589 where that was measured, and reports the control's unchanged state, or that no control was created

### Requirement: An add-in's own form is in pixels

On a form whose window isn't one of VB6's classes, the Properties window, the toolbar's readout and automation SHALL show and
take Left, Top, Width and Height in pixels, as the form holds them, inside a container as on the form.

#### Scenario: A width typed inside an add-in's container
- **WHEN** a control stands in a container of an add-in's form, and `120` is typed for its Width
- **THEN** the control is 120 pixels wide, and its row shows 120

### Requirement: Bound typed designer positions

The Properties window and `set_control_property` SHALL check typed Left, Top, Width and Height as
Single-precision twips. For non-twips scales, the check SHALL use the twips represented by the
provider's converted pixels. Accepted values SHALL be converted using the registered scale rules and
clamped by default to −16384 through 16383 pixels for Left and Top, or 0 through 16383 pixels for Width and Height.
For a form's own Left and Top the clamp SHALL apply to the typed outer position before the frame is added.
A successful typed edit to either form property SHALL set StartUpPosition to Manual.

For a form's own Width and Height in any ScaleMode, the upper bound SHALL apply to the typed outer size before subtracting the frame.
The bound SHALL be the primary screen's width or height in whole device-independent pixels, at 15 twips per pixel.
With no screen available, the designer SHALL retain the 16383-pixel bound on the client size.
Neither edit SHALL change StartUpPosition. The row SHALL show the accepted outer size.
The save SHALL write the corresponding whole-pixel client and scale measurements for typed edits.
The same exponent format as for ClientLeft and ClientTop SHALL apply to large ClientWidth and ClientHeight values.
Primary-screen selection, DPI handling, and that exponent spelling are HexIDE choices.
[VB6 SP6 measurements on a second screen size](../../../docs/vb6-fidelity-oracle/a-forms-width-and-height-on-a-second-screen-size.md) (#6140).

For a User form with a declared scale value and a nonzero loaded client size on an axis, the save SHALL multiply the
loaded scale value by the ratio of the saved client size to the loaded client size when that axis changes, and round
the result to six significant digits. The scale value for an unchanged axis SHALL keep its loaded value.
[VB6 SP6 measurements for Pixel and User forms](../../../docs/vb6-fidelity-oracle/a-forms-width-and-height-when-its-scalemode-is-pixel-or-user.md) (#6434).

For a control's position or size of 100000 through 999999 whole twips in magnitude, the designer
SHALL save edited values with six significant digits, trailing zeros kept, and a lowercase `e5`.
The Properties window SHALL use the same spelling for rows in twips. An unchanged position SHALL
retain its file spelling.
The threshold is fitted between the measured saves of `99990` and `100005`.
[Oracle PR #6133](https://github.com/hexide-io/HexIDE/pull/6133)

The same exponent format SHALL apply to a form's own Left and Top rows and to its saved ClientLeft
and ClientTop values. A form with Manual startup SHALL be saved without a StartUpPosition line.
[VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-forms-own-left-top-width-and-height-typed-out-of-range-2026-12-07-6140-design-time-ide-sp6) (#6140).

#### Scenario: A position within Single and signed Long range exceeds the designer's pixel bounds

- **GIVEN** a control on a twips form at 15 twips per pixel ([oracle PR #6133](https://github.com/hexide-io/HexIDE/pull/6133))
- **WHEN** the control is given Width `300000` or Left `-300000`
- **THEN** the designer stores the appropriate bound, 245745 twips for Width or −245760 twips for Left
- **AND** the Properties window shows the clamped value without a dialog, and automation reports the clamp
- **AND** a Left or Top whose Single is exactly −2³¹ clamps to −16384 pixels ([#5762](https://github.com/hexide-io/HexIDE/issues/5762))

#### Scenario: Show and save a large control position in exponent form

- **GIVEN** a control on a twips form at 15 twips per pixel
- **WHEN** Width `300000` or Left `-300000` is entered in the Properties window and the form is saved
- **THEN** the row and the saved property line show `2.45745e5` or `-2.45760e5`, respectively
- **AND** pressing Enter again on the unchanged row keeps its value

#### Scenario: A form's outer position exceeds the designer's pixel bounds

- **GIVEN** a twips form with a frame of 120 twips at the left and 465 at the top, and StartUpPosition set to Windows Default
- **WHEN** Left `300000` or Top `-300000` is entered and the form is saved
- **THEN** the row shows `2.45745e5` for Left or `-2.45760e5` for Top
- **AND** the save writes `ClientLeft = 2.45865e5` or `ClientTop = -2.45295e5`, respectively, and omits StartUpPosition

#### Scenario: A form's outer size exceeds a 1920 by 1200 screen

- **GIVEN** a twips form with a frame of 240 twips across and 585 down, and StartUpPosition set to Windows Default
- **AND** the primary screen is 1920 by 1200
- **WHEN** Width or Height is entered as `300000` or `2147483520` and the form is saved
- **THEN** the row shows `28800` for Width or `18000` for Height without a dialog
- **AND** the save writes `ClientWidth = 28560` or `ClientHeight = 17415` with the corresponding scale measurement
- **AND** the save retains StartUpPosition

#### Scenario: A form's outer size exceeds a 1280 by 1024 screen

- **GIVEN** a twips form with a frame of 240 twips across and 585 down, and StartUpPosition set to Windows Default
- **AND** the primary screen is 1280 by 1024
- **WHEN** Width or Height is entered as `300000` and the form is saved
- **THEN** the row shows `19200` for Width or `15360` for Height without a dialog
- **AND** the save writes `ClientWidth = 18960` or `ClientHeight = 14775` with the corresponding scale measurement
- **AND** the save retains StartUpPosition

#### Scenario: A form's accepted outer size is between whole pixels

- **GIVEN** a twips form with a frame of 585 twips down
- **WHEN** Height is entered as `4000` and the form is saved
- **THEN** the row shows `4000` and the save writes `ClientHeight = 3420` with the corresponding scale measurement

#### Scenario: A Pixel or User form's outer width exceeds the screen

- **GIVEN** a 1920 by 1200 screen and a Pixel or User form with a 240-twip frame across and a loaded `ClientWidth = 4560`
- **AND** the loaded `ScaleWidth` is `304` for Pixel or `100` for User
- **WHEN** Width is entered as `300000` and the form is saved
- **THEN** the row shows `28800` and the save writes `ClientWidth = 28560`
- **AND** the save writes `ScaleWidth = 1904` for Pixel or `ScaleWidth = 626.316` for User
- **AND** the save retains the loaded height measurements and StartUpPosition

#### Scenario: The Single is outside the signed Long range

- **WHEN** the Single is at least 2³¹ or below −2³¹
- **THEN** the Properties window shows localized "Overflow" with a warning icon, or automation reports "Overflow" and that nothing changed
- **AND** the property, undo history and saved form remain unchanged

#### Scenario: The twips value exceeds Single range

- **WHEN** a numeric value cannot be represented as a finite Single
- **THEN** the Properties window shows localized "Invalid property value" with an error icon, or automation reports "Invalid property value" and that nothing changed
- **AND** the property, undo history and saved form remain unchanged


### Requirement: Properties window filter

The Properties window SHALL offer a localized live filter above its Alphabetic and Categorized tabs.
Matching SHALL use a case-insensitive substring of the property name, independently of category collapse.

#### Scenario: Narrow and restore the property list
- **WHEN** the user types a property-name fragment
- **THEN** both tabs show only matching properties, and categories without matching children are omitted
- **WHEN** the filter is cleared
- **THEN** the full property lists return, preserving category expansion state


### Requirement: A value still being typed in the Properties window counts for a save

A value typed into a Properties row and not yet entered SHALL be handed over, as Enter does, before a save, a close, an exit, a run
or a Make looks at what has changed (#8501). The focus, the caret and the text SHALL stay as they were, so typing can go on. A row
whose text still says what its property holds SHALL change nothing. A value the property refuses SHALL be refused once, as after
Enter, and the rest SHALL go on with the old value. The copy crash recovery takes every few seconds SHALL NOT hand a value over,
since it may be half typed.

VB6 keeps only some of them. A button's Caption reaches the button as it is typed, so its Ctrl+S saves it. A Height typed over and
not entered is left out: Ctrl+S writes the old one, and Alt+Q closes VB6 without a question (measured in its IDE on 2026-12-24). That
loses work without a word, so HexIDE differs on purpose.

#### Scenario: Ctrl+S right after typing a caption

- **GIVEN** a button selected in the designer, and a new caption typed without Enter
- **WHEN** the user presses Ctrl+S
- **THEN** the form's file holds the new caption, and the designer's tab isn't marked as changed

#### Scenario: Closing right after typing

- **GIVEN** the same
- **WHEN** the user closes the window instead
- **THEN** the IDE asks about the form, and Yes saves it with the new caption

#### Scenario: A value the property refuses

- **GIVEN** `abc` typed over a button's Height
- **WHEN** the user presses Ctrl+S
- **THEN** one message says that the value is invalid, the file keeps the old height, and the row shows it again

### Requirement: The Properties window shows which property is selected

The Properties window SHALL draw the selected property's name in the theme's highlight colours, in both tabs, and every other
name as an ordinary cell. A read-only row's name SHALL follow the same rule, and its value SHALL stay greyed.

#### Scenario: Select a property

- **WHEN** the user selects `Caption`
- **THEN** its name is drawn in the highlight, and no other property's is

### Requirement: The Properties window keeps its selected property

The Properties window SHALL keep the same property selected when another control that has one of its name is selected, and when
the filter changes and the property still matches. That includes a read-only row. A click in the window SHALL reach the row
under the pointer, whichever window had the focus before.

#### Scenario: Select another control

- **GIVEN** `Caption` is selected for `Command1`
- **WHEN** the user selects `Command2` on the designer
- **THEN** `Caption` is still selected, and text typed on the designer edits `Command2`'s

#### Scenario: Select a control of another type

- **GIVEN** `BorderStyle` is selected for `Form1`
- **WHEN** the user selects a Label on the designer
- **THEN** the Label's own `BorderStyle` is selected

#### Scenario: Select a control that doesn't have the property

- **GIVEN** `BorderStyle` is selected for `Form1`
- **WHEN** the user selects a CommandButton on the designer, and then a Label
- **THEN** `Caption` is selected for both, as
  [VB6 does](../../../docs/vb6-fidelity-oracle/which-property-is-selected-for-another-control.md)

#### Scenario: Click a property from the designer

- **GIVEN** the designer has the focus
- **WHEN** the user clicks `BorderStyle` in the Properties window
- **THEN** `BorderStyle` is selected by that click

### Requirement: Unmodelled properties remain visible and read-only

The Properties window SHALL append a greyed read-only row for each raw property carried by the
selected modelled component that has neither an editable design-time adapter nor an unreadable
companion row. These rows SHALL follow the modelled properties in both tabs and be included in name
filtering. Text values SHALL retain the file's textual representation. A property with a binary record
or companion citation SHALL show a localized `(binary)` marker. Displaying these rows SHALL NOT alter
the saved form or companion bytes. This is the presentation contract decided in [#158](https://github.com/hexide-io/HexIDE/issues/158).

#### Scenario: Inspect a carried property

- **WHEN** a selected component carries an unmodelled textual property
- **THEN** both tabs show its name and saved value after the modelled rows, without an editor
- **AND** saving after inspecting or filtering the row preserves the form and companion byte for byte

#### Scenario: Inspect a binary record

- **WHEN** the carried property cites a companion record
- **THEN** its value is the localized binary marker, never the citation or binary bytes

### Requirement: Unreadable companion properties have a read-only row

The Properties window SHALL show a property that the form's format reports as unreadable from a
companion record in its usual place in both tabs. The row SHALL retain the property's name, accessible
name and description, show the localized `(binary)` value and offer no editor. Any carried raw line
for the same property SHALL stay available to the save without appearing as a second row.
[#6731](https://github.com/hexide-io/HexIDE/issues/6731)

#### Scenario: Inspect an unreadable caption

- **WHEN** the form's format reports that a selected Label's `Caption` record could not be read
- **THEN** each tab shows one read-only `Caption` row in its normal position
- **AND** typing into the selected row leaves the property unset
- **AND** changing the IDE language refreshes the binary marker and property description

### Requirement: PictureBox designer bitmap assignment honors AutoSize
When a bitmap is assigned to a PictureBox with AutoSize True, the designer SHALL set Width and Height to the bitmap's pixel dimensions plus two pixels on each side for the default 3-D Fixed Single border, or no extra pixels with BorderStyle None. It SHALL record those dimensions with the picture edit as one undo step. This implements the measured bitmap cases in [#922's oracle](../../../docs/vb6-fidelity-oracle/autosize-on-a-label-and-a-picturebox.md). See [label-autosize](../label-autosize/spec.md) for Label sizing in the designer and at runtime, and [container-controls](../container-controls/spec.md) for PictureBox sizing at runtime and on form load.

#### Scenario: A 40 by 30 bitmap is assigned
- **WHEN** the designer assigns a 40 by 30 pixel bitmap to an AutoSize PictureBox
- **THEN** the model holds 44 by 34 pixels with the default border, or 40 by 30 with none
- **AND** saving writes 660 by 510 twips with the default border, or 600 by 450 with none
- **AND** undo restores the picture and both previous dimensions together

#### Scenario: Clearing the picture and explicit assignments keep dimensions
- **WHEN** the picture is cleared or Width is assigned explicitly
- **THEN** AutoSize does not recompute the dimensions

#### Scenario: An unmeasured picture or border is used
- **WHEN** AutoSize would fit a non-bitmap picture or a flat Fixed Single border
- **THEN** the designer refuses sizing once with the not-implemented message explaining that the size is unmeasured
- **AND** it restores the picture without reporting a file-load or invalid-property error

### Requirement: The designer SHALL draw a form's client area at the size it is saved and run with
The area a form's controls are designed in SHALL be its client area, `ClientWidth` by `ClientHeight`, the size its
window has at run time. The frame, the caption bar and a menu bar SHALL be drawn outside it, and dragging the frame's
handles SHALL save the client size the drag leaves. That size SHALL be the old one plus the drag in whole pixels, off the
grid, which is for controls ([VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/a-forms-saved-client-size-in-whole-pixels.md#dragging-a-forms-edge-in-the-designer-with-a-menu-bar-and-without-2026-12-24-8376-design-time-ide-sp6), #8376).
Drawing the whole window at the client size put a margin around every running form (#924).

For an ordinary VB6 form, the designer and runtime SHALL round each saved client number to whole twips, half to even,
and only then divide each client edge by 15 twips per pixel and
round it to the nearest whole layout pixel. The right edge is `ClientLeft + ClientWidth` and the bottom edge is
`ClientTop + ClientHeight`, of the rounded numbers. The width and height are the differences between the rounded edges. An omitted
`ClientLeft` or `ClientTop` counts as zero. Opening and saving the form without edits SHALL keep the saved measurements.
[VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/a-forms-saved-client-size-in-whole-pixels.md)

#### Scenario: A form saved at 640 by 480 pixels
- **GIVEN** a form with `ClientWidth = 9600` and `ClientHeight = 7200`
- **WHEN** it is opened in the designer
- **THEN** the area its controls are placed in is 640 by 480 pixels, and the frame is drawn around it

#### Scenario: A form saved at 120 DPI opens at 271 by 271 pixels
- **GIVEN** a form with `ClientLeft = 48`, `ClientTop = 276` and both client dimensions set to 4056 twips
- **WHEN** it is opened in the designer or run
- **THEN** its client area is 271 by 271 pixels

#### Scenario: Rounding the client edges gives a smaller area
- **GIVEN** a form with `ClientLeft = 68`, `ClientTop = 353` and both client dimensions set to 3008 twips
- **WHEN** it is opened in the designer or run
- **THEN** its client area is 200 by 200 pixels

#### Scenario: A saved number lies between two twips
- **GIVEN** a form with `ClientLeft = 3000` and `ClientWidth = 4027.5`
- **WHEN** it is opened in the designer or run
- **THEN** the width counts as 4028 twips, and the client area is 269 pixels wide

#### Scenario: The form caption is wider than its title bar
- **GIVEN** a framed form whose caption exceeds the space in the title bar
- **WHEN** the designer draws the form
- **THEN** the frame width follows the client width, and the caption ends with an ellipsis before the caption buttons

The running form's title bar was observed on Windows in [#6764](https://github.com/hexide-io/HexIDE/issues/6764).

#### Scenario: Resizing the form by its frame
- **WHEN** the frame's corner handle is dragged 40 pixels right and 20 down from a 640 by 480 client
- **THEN** the form is saved with a client of 680 by 500 pixels

#### Scenario: A form with a menu bar
- **GIVEN** a form with a button whose bottom edge is the client area's
- **WHEN** the form gets its first menu
- **THEN** the form is drawn taller by the menu bar, the whole button still shows, and `ClientHeight` stays as it was

#### Scenario: A form with a Picture of its own
- **WHEN** a form that was saved with a Picture is opened in the designer
- **THEN** the picture is drawn at the top left of the client area, a designer pixel for each of its own, over BackColor and under the controls

### Requirement: A form's menus SHALL open and lead to their code in the designer
The designer SHALL show a form's menus as the running form does: each caption with its marked letter underlined, a rule for `-`, and a menu
in a menu. A click on an item that opens no menu of its own SHALL open the code window at its `Click`, writing the procedure first if it
isn't there, as in VB6 (SP6, 2026-12-24, #8314). The underlined letters SHALL only be drawn: Alt with one of them stays the IDE's own.

#### Scenario: Writing a menu item's code
- **GIVEN** a form with `Exit` in its File menu, and no code for it
- **WHEN** the developer clicks File on the form, and then Exit
- **THEN** the code window opens at a new `Private Sub mnuExit_Click()`

### Requirement: Typing in the Properties window SHALL edit the selected property
With a property's row focused, as F4 or a click on its name leaves it, text typed SHALL go into its value in place of the old one, as in
VB6 and as typing with the form focused does (#8315).

#### Scenario: F4, and a new caption
- **WHEN** F4 is pressed with Caption selected, and `New` is typed and Enter pressed
- **THEN** the caption is `New`

### Requirement: The designer SHALL support selecting several controls with one as the reference
The designer SHALL allow more than one control to be selected at once, and SHALL designate exactly one of
them as the reference for operations that need a target to align or size against. The reference SHALL be
visually distinguishable from the rest of the selection.

Every alignment and sizing command answers "align to what?", and the answer has to be visible before the
command runs — otherwise the developer finds out which control was the reference by looking at the result.
Making it the same control whose properties are being shown means one visual cue answers both questions.
This is a HexIDE presentation choice: VB6 uses the last selected control with solid handles as the reference,
but its toolbar keeps showing the first selected and its Properties caption can change after reselection
(measured 2026-10-22, #928/#929).

#### Scenario: Selecting a second control
- **WHEN** the developer adds a second control to the selection
- **THEN** both show selection handles
- **AND** the most recently clicked is the reference and is drawn distinctly

#### Scenario: Properties while several are selected
- **WHEN** several controls are selected
- **THEN** the properties window shows the reference control's properties

### Requirement: Controls SHALL be selectable by adding to the selection or by dragging a region
The designer SHALL support extending the selection with a modifier, and selecting by dragging a region over
the canvas. A modifier click on a control in a different container from the reference SHALL be ignored,
leaving the selection and reference unchanged (VB6 SP6 measurement, #2181). A plain click SHALL select
that control alone. Controls sharing a container, including a Frame and a form-level control, SHALL
remain selectable together. A dragged region SHALL select every control it intersects, not only those it
fully encloses. The region SHALL span the whole form rather than being confined to one container, and this is a stated
divergence from the original product.

Intersection rather than containment is what VB6 did, and it is the more useful rule: selecting a row of
controls by dragging across them is a natural gesture, whereas requiring full enclosure means starting the
drag outside the outermost control every time.

VB6 confines the region to whichever container the drag began in, so it never returns a container together
with what that container holds. HexIDE's region does return such a selection, and the drag rule above is
what makes that harmless rather than a defect. Confining the region needs the IDE to decide which container
a point belongs to — the same judgement that moving a control between containers by dragging needs — and
both are deferred together rather than half-built.

#### Scenario: Modifier click across containers
- **WHEN** a control is selected and the developer Ctrl-clicks or Shift-clicks a control in another container
- **THEN** the selection and reference remain unchanged

#### Scenario: Dragging a region across several controls
- **WHEN** the developer drags a region that partially crosses several controls
- **THEN** all of the crossed controls are selected

#### Scenario: Dragging a region with the modifier held
- **WHEN** a region is dragged with the extend modifier held
- **THEN** the controls it crosses are added to the existing selection rather than replacing it

#### Scenario: Clicking empty canvas
- **WHEN** the developer clicks the canvas away from any control
- **THEN** the form itself becomes selected and no control remains selected

#### Scenario: Clicking a control before its preview draws
- **GIVEN** a control's item is in the first rendered frame but its preview image has not drawn yet
- **WHEN** the developer clicks inside the item
- **THEN** that control becomes selected, without waiting for the preview image (#5603)

#### Scenario: Dragging a region across a container
- **WHEN** a dragged region crosses a container and the controls it holds
- **THEN** both the container and those controls are selected

### Requirement: Rendering preserves stored control geometry

The designer SHALL ignore binding updates that echo the current position or size (#7085).

#### Scenario: Render and save an untouched form
- **GIVEN** a form contains a nested control whose saved block omits Left and Top
- **WHEN** the designer renders the control and the form is saved without edits
- **THEN** Left and Top remain unset and rendering leaves the form's saved bytes and modified state unchanged

### Requirement: Dragging SHALL preserve the control's declared size
A move SHALL leave Width and Height unchanged, including when layout rounds the arranged bounds at display
scaling above 100%. A resize SHALL start from the declared dimensions where they are set, falling back to
arranged dimensions for automatically sized elements.

#### Scenario: Move a control at 150% display scaling
- **GIVEN** a control whose declared size is 81 by 33 DIP (1215 by 495 twips)
- **WHEN** the developer drags it to a new position at 150% display scaling
- **THEN** its declared size remains 81 by 33 DIP
- **AND** its saved Width and Height remain 1215 and 495 twips

### Requirement: Dragging one selected control SHALL move the whole selection
Dragging any control that is part of the selection SHALL move every selected control by the same
displacement, and where snapping applies it SHALL be resolved once so that the relative positions within the
selection are preserved. Where the selection holds both a container and something that container holds, the
displacement SHALL be applied to the container only, so that what it holds moves exactly once.

Snapping each control independently is the obvious implementation and it is wrong: controls that were
aligned before the drag come to rest on different grid points and the arrangement quietly deforms. Snapping
the drag once and applying the same displacement to everything keeps the group rigid, which is what the
developer is asking for by selecting it.

The container rule is the same principle one level up. A container already carries what it holds, so
displacing both moves the contents twice — and because a selection that holds a container and its contents
is one the region gesture produces routinely, this is the common case rather than the exotic one.

Snapping is resolved in the space the control lives in. A container's origin is not aligned to the grid, so
snapping a contained control against the form's grid puts it off its own container's — and because each drag
snaps from wherever the last one left it, the control never settles.

#### Scenario: Dragging a group
- **WHEN** the developer drags one control of a multiple selection
- **THEN** every selected control moves by the same displacement

#### Scenario: Dragging a group with snapping active
- **WHEN** a group is dragged and positions snap to the grid
- **THEN** the relative offsets within the group are unchanged after the drag

#### Scenario: Dragging a selection that holds a container and its contents
- **WHEN** the selection holds a container and a control that container holds, and the group is dragged
- **THEN** the contained control ends up displaced once, at the same position within its container as before

#### Scenario: Dragging a contained control on its own
- **WHEN** the developer drags a control inside a container
- **THEN** it moves within that container, snapping to the grid as drawn inside the container

#### Scenario: Resizing a control inside a container positioned off-screen
- **WHEN** the developer resizes such a control by its leading edge
- **THEN** the resize is bounded by the container's own edge, and the designer does not fail

### Requirement: Alignment and sizing commands SHALL act relative to the reference control
The designer SHALL provide commands aligning selected controls by left, right, top, bottom, horizontal
centre and vertical centre, and commands making them the same width, the same height, or both, each taking
its target value from the reference control. These commands SHALL be unavailable when fewer than two
controls are selected.

Taking the target from the reference is what makes the result predictable — the developer chooses the
control that is already correct and brings the others to it. Disabling below two selections is not merely
tidiness: a command that silently does nothing is indistinguishable from one that is broken.

#### Scenario: Aligning to the reference
- **WHEN** several controls are selected and an alignment command is invoked
- **THEN** each moves to match the reference control on that axis, and the reference does not move

#### Scenario: Fewer than two controls selected
- **WHEN** one control or none is selected
- **THEN** the alignment and sizing commands are unavailable

#### Scenario: Centring where the exact position is half a twip
- **WHEN** a control is aligned by its centre, or centred in the form, and the exact position is half a twip
- **THEN** it goes where VB6 puts it, in whole twips, each size halved on its own and truncated: a 1215-twip control
  centred across a 4680-twip form goes to 2340 - 607 = 1733

### Requirement: The designer SHALL provide spacing commands across a selection
The designer SHALL provide commands to equalise, increase, decrease and remove the spacing between selected
controls, on both the horizontal and vertical axes. Equalising SHALL preserve the overall span occupied by
the selection.

Even spacing is tedious to achieve by hand and trivially checkable by eye, so it is one of the first things
a developer notices the absence of. Preserving the span matters because the alternative — anchoring the
first control and pushing the rest outward — moves controls the developer had already positioned, often off
the form.

#### Scenario: Equalising spacing
- **WHEN** three or more controls are selected and spacing is equalised on an axis
- **THEN** the gaps between them become equal to the whole twip, as VB6 truncates them
- **AND** the outermost controls do not move, the last gap taking any twip left over

#### Scenario: Removing spacing
- **WHEN** spacing is removed on an axis
- **THEN** the controls are packed against each other from the first one

### Requirement: The designer SHALL align control geometry to the grid on request
The designer SHALL provide a command that rounds each selected control's position and size to the nearest
grid increment.

Controls acquire fractional positions — pasted, nudged, or arriving from a file another tool wrote — and
once off-grid they never quite line up with anything placed afterwards. A single command that re-seats a
selection on the grid is the cheap fix for a whole class of "almost right" layouts.

#### Scenario: A control at a fractional position
- **WHEN** a control not on a grid increment is aligned to the grid
- **THEN** its position and size round to the nearest increment

### Requirement: Controls SHALL be lockable against accidental movement, and the state SHALL persist
The designer SHALL provide a toggle that prevents controls being moved or resized on the canvas, and that
state SHALL be saved with the form and restored when it is reopened.

A finished layout is easy to disturb — one stray drag while reaching for a control's properties. Locking is
the VB6 answer, and it only works if it survives closing the form: a lock that resets on reload protects the
developer for exactly one session, which is not when the accident happens.

#### Scenario: Dragging while locked
- **WHEN** controls are locked and the developer drags one
- **THEN** it does not move or resize

#### Scenario: Reopening a form saved with controls locked
- **WHEN** a form saved with controls locked is reopened
- **THEN** the controls are still locked

### Requirement: Controls SHALL be copyable within the IDE and renamed on paste
The designer SHALL support copying, cutting and pasting the selected controls, retaining their properties.
A pasted control SHALL keep its name where the form has no control of that name, and take the next available
name in its series otherwise. An element of a control array SHALL keep its Index too. Where the form's array of
that name and class has that Index, the element SHALL join it with the lowest free Index. A new name SHALL
NOT be one that another pasted control keeps. The clipboard SHALL be private to the IDE.
Copying a container SHALL copy what it holds and retain the contents' container-relative positions.

A paste of cut or copied controls that includes a carried control SHALL add the source form's missing
`Object =` lines to the target form, as written, once per library GUID. An existing declaration with the same
GUID SHALL count regardless of its version or spelling. A modelled control of a control library SHALL bring its
own library's line only (#6394). A paste containing only VB6's own controls SHALL leave the header and project
`Object=` lines alone. A paste that brings a carried control, or a modelled one of a library, into another project
SHALL add the source form's missing library references to the destination `.vbp`, once per GUID, and name the added
components and destination project in one temporary status message. For a library listed in Components it SHALL
use the library's project line. For other libraries it SHALL write the source declaration's identity and file as
written, in `.vbp` spelling. A paste within a project SHALL leave its `Object=` lines alone. Undo and Redo SHALL
remove and restore the added lines together with the pasted controls in one step, except that Undo SHALL keep a
project line while another form of the project names its library, as Components keeps a library in use.

The designer SHALL paste into the form when the form or several controls are selected. With one control
selected, it SHALL paste into that control if it is a container and did not supply the copy. Otherwise it
SHALL paste into the container holding that control, or into the form if the control is on the form. A paste
into an SSTab SHALL join the page showing. A control restored by a paste after cutting is a fresh instance.
A paste of one top-level control SHALL select that control, including when it is a container with contents.

Each top-level control pasted from a copy or cut SHALL stack in the destination container according to its class.
An intrinsic control SHALL go on top of its plane. An ActiveX control, including a project UserControl, SHALL go to
the bottom of the windowed plane. VB6 SP6 measurements cover single controls pasted on a form. The designer applies
the same rule inside containers and to each top-level control in a mixed paste, both unmeasured
([#6515](https://github.com/hexide-io/HexIDE/issues/6515), oracle PRs #6519 and #6534).

The pasted group SHALL keep its spacing, with the smallest Left and Top at the target container's origin.
A Line SHALL contribute the smaller X and smaller Y of its endpoints in the source container's scale and
move both endpoints with the group.

After cutting or deleting controls, the designer SHALL select the remaining control with the lowest TabIndex
across the form and its containers, excluding the form and menus. If none has a TabIndex, it SHALL select the
last remaining control in save order. If no controls remain, it SHALL select the form.
[VB6 cut and Delete measurements](../../../docs/vb6-fidelity-oracle/what-vb6s-designer-selects-after-a-cut-or-a-delete.md).

Cut and Delete SHALL lower each remaining TabIndex by one for every removed TabIndex below it, including
TabIndexes of controls inside a removed container. A removed control with no TabIndex uses up no number.
The same rule applies to removing a child from a container that stays and to removing multiple selected
controls, extending the measured rule to those cases. Undo SHALL restore the original TabIndexes and
stacking positions, and Redo SHALL close the gaps again. VB6's Undo of a Delete assigns the restored
control a new TabIndex and stacks it as a paste would. [#6520](https://github.com/hexide-io/HexIDE/issues/6520),
[oracle PR #6537](https://github.com/hexide-io/HexIDE/pull/6537).

VB6 uses the target container's top-left as the paste origin, including on a repeated paste. The selection
determines the target, and the copied positions determine the spacing within the group. A kept name keeps the
control's event procedures running (#8013). VB6 asks about a control array where a control without an Index finds its
name taken, and settles names one control at a time: Command1 and Command2, copied to a form with a Command1, become
Command2 and Command3 if both answers are No. HexIDE doesn't ask, so Command2 keeps its name and only Command1 gets a
new one. The private clipboard holds designer controls for reuse within the IDE.
[VB6 measurements](../../../docs/vb6-fidelity-oracle/the-tabindex-a-new-or-pasted-control-takes.md#renaming-a-control-to-a-name-in-use-and-pasting-a-copied-control-2026-11-21-1397-1480-design-time-ide-sp6),
[#1480](https://github.com/hexide-io/HexIDE/issues/1480), [oracle PR #6058](https://github.com/hexide-io/HexIDE/pull/6058).

#### Scenario: Copying and pasting a control
- **WHEN** a control is copied and pasted with the form selected
- **THEN** a copy appears at the form's top-left, with its properties and a newly generated name
- **AND** the copy is selected

#### Scenario: Cutting a control with code into a Frame
- **WHEN** a button `cmdOK` with a `cmdOK_Click` procedure is cut and pasted into a Frame of the same form
- **THEN** it is still `cmdOK`, and clicking it runs the procedure
- **AND** a second paste makes another button with a newly generated name

#### Scenario: Cutting a Frame with two buttons
- **WHEN** a Frame holding Command2 and Command1 is cut and pasted
- **THEN** each button has the name it had

#### Scenario: Pasting an element of a control array
- **WHEN** `cmdA(1)` is cut from a form that keeps `cmdA(0)`, and pasted twice
- **THEN** the first paste is `cmdA(1)` and the second is `cmdA(2)`

#### Scenario: Pasting into a gap in a control array
- **WHEN** `cmdA(0)` is copied on a form that has `cmdA(0)` and `cmdA(4)`, and pasted
- **THEN** the paste is `cmdA(1)`

#### Scenario: Pasting a RichTextBox on a form with windowed and windowless controls
- **GIVEN** a form read with blocks `Command1`, `Label1`, `RichTextBox1`, `Command2` in that order
- **WHEN** `RichTextBox1` is copied, pasted and the form is saved
- **THEN** the form writes `Command1`, `RichTextBox1`, `Command2`, `RichTextBox2`, `Label1` in that order

#### Scenario: Pasting twice
- **WHEN** a button is pasted on the form and pasted again without changing the selection
- **THEN** both copies land at the form's top-left

#### Scenario: Pasting a container twice
- **WHEN** a container with contents is pasted on the form
- **THEN** the pasted container is selected
- **AND** pasting again without changing the selection puts the second copy inside the first, at its top-left

#### Scenario: Selecting a control after Cut or Delete
- **WHEN** one or more controls are cut or deleted
- **THEN** the remaining control with the lowest TabIndex is selected, even if it is inside a container
- **AND** if none has a TabIndex, the last remaining control in save order is selected
- **AND** if no controls remain, the form is selected

#### Scenario: Deleting a control in the middle of the tab order
- **WHEN** a form holds Command1 at TabIndex 0, RichTextBox1 at 1 and Command2 at 2, and RichTextBox1 is deleted
- **THEN** saving the form writes Command1 at TabIndex 0 and Command2 at TabIndex 1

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

#### Scenario: Pasting a carried control into another form
- **WHEN** a container holding a carried control is cut or copied and pasted into another form lacking a source library declaration
- **THEN** the pasted container holds that control with its companion records, and the target header gains the missing declaration
- **AND** one Undo removes the container and the added declaration, and one Redo restores both

#### Scenario: Pasting a carried control into a project that lacks its library
- **WHEN** a container holding a carried control is cut or copied and pasted into a form of another project whose `.vbp` lacks its library
- **THEN** the paste brings the carried control, adds the missing declarations to the destination form and project, and shows the added libraries and destination project in the status bar
- **AND** saving the destination project writes the added `Object=` lines
- **AND** one Undo removes the pasted container and the form and project lines the paste added
- **AND** a project line stays while another form of the project names its library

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

### Requirement: A control HexIDE does not model SHALL be shown where VB6 shows it, and SHALL NOT be editable
The designer SHALL draw a box for each control it does not model, at the position and size VB6's IDE gives the box it
puts in that control's place, labelled with the control's class. The box SHALL NOT be selectable or movable, and the
control SHALL be written back once, from the block it was read as.

Unseen, it is edited around blindly. VB6's box is an empty PictureBox; labelling it is HexIDE's one divergence.

#### Scenario: A control recording only its extents
- **WHEN** a form holds a control HexIDE does not model that records `Left`, `Top`, `_ExtentX` and `_ExtentY` and no `Width` or `Height`
- **THEN** its box is at `Left` and `Top`, 1200 by 480 twips, as VB6 draws it, whatever the extents say

#### Scenario: A control inside a Frame
- **WHEN** a Frame the designer models holds a control it does not, and the Frame is moved, deleted or restored by undo
- **THEN** the box is drawn on the Frame, moves with it, goes with it, and comes back with it

#### Scenario: Pressing on the box
- **WHEN** the developer presses on the box
- **THEN** nothing is selected and no region drag begins

### Requirement: Control preview captions use grayscale antialiasing
The designer SHALL render control text with grayscale antialiasing before composing its bitmap preview.
Running CheckBox and OptionButton captions SHALL also use grayscale antialiasing, independently of their
bullet's aliased edges (#917).

#### Scenario: An outline font supplies a control caption
- **WHEN** a CommandButton is previewed in the designer, or a CheckBox or OptionButton is rendered at run time
- **THEN** its caption contains intermediate shades at glyph edges rather than only foreground and background pixels

### Requirement: Control previews are drawn at the display's scale
The designer SHALL ask for each control's picture by the control's own size and, on a scaled display, by the number of the display's pixels that
the control covers. The in-process drawer SHALL lay the control out at the size it has when it runs and draw it with one pixel for each of those, so that a control in the designer is as sharp as the running one
on a scaled display. A picture of any size SHALL fill the control's place, so that a drawer which leaves the scale out still shows the whole
control. When the display's scale changes, or the designer comes into a window with another one, it SHALL ask for the pictures again (#8964).

#### Scenario: A form on a display at 150%
- **GIVEN** a display at 150%, and a control 100 by 40 units large
- **WHEN** the designer shows it
- **THEN** its picture is 150 by 60 pixels, and each covers one pixel of the screen

#### Scenario: The window moves to another display
- **WHEN** the window with the designer moves from a display at 100% to one at 150%
- **THEN** the pictures are drawn again at the new scale

#### Scenario: A drawer that doesn't know the scale
- **GIVEN** a display at 150%, and a drawer that draws a control 100 by 40 units large in 100 by 40 pixels
- **WHEN** the designer shows it
- **THEN** the picture fills the control's place, enlarged, with nothing cut off

### Requirement: Export a picture property's payload
The Properties window SHALL offer Export picture on modeled Picture, Icon, MouseIcon and DragIcon properties
holding a nonempty, length-consistent VB6-framed StdPicture record. Export SHALL write only the image payload
chosen by a save picker, without changing the property, designer history, form or companion file. It SHALL NOT
export opaque OCX property bags, unframed bytes or malformed records. Cancellation SHALL write nothing, and a
write failure SHALL be reported to the user. Before replacing an existing file, export SHALL ask
"{0} already exists. Do you want to replace it?", with the full destination path substituted for {0},
under the title "Export Picture" without an ellipsis. Both strings SHALL use dedicated localized keys.

#### Scenario: Export a form's icon
- **GIVEN** a form's Icon holds a VB6-framed StdPicture record
- **WHEN** Export picture is chosen from its property row's context menu and a destination is selected
- **THEN** the destination contains the original image bytes without either framing layer
- **AND** the property record remains unchanged

#### Scenario: A picture belongs to an OCX property bag
- **GIVEN** an opaque OCX block contains an image
- **THEN** the Properties window offers no export for that property bag

### Requirement: A tool drag preview SHALL match the control placed on release
The designer SHALL use the same rectangle and container calculation for a tool drag's preview and placement.
The calculation SHALL snap the corners to the nearest lines of the grid measured from the client origin of
the innermost container under the press, hold the rectangle to that container, and include the extra pixel
past the far corner. With the grid off, the extra pixel SHALL still be included. Placement with an explicit
size (`add_control`) SHALL keep its own container hold and SHALL NOT add that pixel.

#### Scenario: Drawing inside a bordered PictureBox
- **WHEN** a tool drag begins inside a PictureBox nested in a Frame and moves beyond the PictureBox
- **THEN** the preview uses the PictureBox's grid and container limits
- **AND** releasing at the same point places a control with that rectangle in the PictureBox

#### Scenario: Drawing with the grid off
- **WHEN** a tool drag spans 45 by 17 pixels with snapping disabled
- **THEN** the preview and the placed rectangle both measure 46 by 18 pixels

### Requirement: Saved TabIndexes normalize when a form loads
The form reader SHALL normalize saved TabIndexes in depth-first file order across the whole form,
including container children, as measured in [#4843](https://github.com/hexide-io/HexIDE/issues/4843)
(oracle PR #4873). For N saved indices, the first occurrence of each value within 0..N−1 SHALL retain
its value; duplicates and out-of-range values SHALL take the smallest free numbers in file order.
The designer, runtime and save SHALL use those same values, including a modelled control's raw
TabIndex property. Carried controls SHALL count in N and SHALL take their number by the same rule.
A missing TabIndex
line SHALL retain the class default pending measurement of mixed omitted and explicit values.

#### Scenario: A duplicate precedes a valid zero
- **GIVEN** three controls saved in file order with TabIndexes 1, 1 and 0
- **WHEN** the form loads
- **THEN** the designer, runtime and next save use 1, 2 and 0

#### Scenario: A carried control would change
- **GIVEN** those same saved indices with the second control carried as text
- **WHEN** the form loads
- **THEN** the designer, runtime and next save use 1, 2 and 0, the carried control's included

### Requirement: The designer SHALL offer a read-only tab-order overlay
The designer SHALL offer a toggle, initially off, that draws each modelled control's existing `TabIndex` over its
canvas position. Controls without that property SHALL have no badge. A badge SHALL be crossed out with a diagonal slash when the control
has `TabStop` set to false, so the mark remains distinct from every digit’s strokes. Badges SHALL follow property and position changes and SHALL NOT intercept pointer input
or change the form's properties. This is a HexIDE presentation feature, not a VB6 designer gesture.

#### Scenario: Inspecting tab order
- **WHEN** the developer enables the tab-order toggle
- **THEN** tab-index badges appear over the controls, with non-tab-stops crossed out
- **AND** disabling the toggle hides the badges

### Requirement: A form SHALL be previewable without running its code
The form designer SHALL offer a Preview Form command that opens a live window using the runtime loader's
layout, menus and tab settings, without starting the project or loading an interpreter. Control interaction,
resizing and closing SHALL execute no VB event code and SHALL leave the designer's properties, selection,
modified state and undo history unchanged. A UserControl or PropertyPage designer SHALL not offer this
command. A form the runtime loader cannot create SHALL report its existing unsupported-control error.

#### Scenario: Check a form's layout and interaction
- **WHEN** Preview Form is invoked in a form designer
- **THEN** a live form window opens with the current design, including unsaved edits
- **AND** its controls accept interaction without executing the form's code or starting the project

#### Scenario: Close after editing the preview
- **WHEN** the developer edits a text box, resizes the preview and closes it
- **THEN** those edits are discarded and the designer remains unchanged
- **AND** no Load, Resize, Click, QueryUnload or other VB event procedure runs

### Requirement: Designer instantiation failures are contained per control

The designer SHALL catch an exception from a control's designer instantiation, layout or drawing, log the exception, and show a disabled placeholder at that control's bounds with its name and the exception message. The view-only label SHALL be localized. The failed preview SHALL NOT prevent the form from remaining open. The designer SHALL exclude a failed preview from the Properties object selector and multi-selection. If a selected preview fails, the designer SHALL select the form instead and remove the failed preview from multi-selection.

#### Scenario: A registered component refuses its designer instance

- **WHEN** a form containing a registered component whose designer instantiation throws is opened
- **THEN** the designer shows the failed control's name and reason in a disabled placeholder at its bounds
- **AND** its canvas item is disabled and the form stays open
- **AND** opening the preview does not change the serialized form

#### Scenario: A control refuses while it is drawn

- **WHEN** a form is opened whose StatusBar has a spring panel beside a Contents panel with text, which the StatusBar refuses to lay out
- **THEN** the designer shows that StatusBar's name and reason in a disabled placeholder at its bounds, and the form stays open
- **AND** opening the preview does not change the serialized form

#### Scenario: A selected control preview fails

- **WHEN** a selected control fails to produce its designer preview
- **THEN** Properties shows the form and its object selector excludes the failed control
- **AND** multi-selection excludes the failed control, including subsequent attempts to select it

#### Scenario: Save edits elsewhere after a preview fails

- **GIVEN** a form read from writer-normalized text containing a control whose preview fails
- **WHEN** another control is moved and the form's caption is changed, and the full writer saves the form
- **THEN** the edits appear in the output and the untouched control's block is byte-identical to its input block
- **AND** that block is identical to the output with a working preview, including modelled children, companion citations and unmodelled properties

`DesignerInstantiationFailureTests` also opens VB6's own save of a TabStrip form (`corpus/inbox-controls/saved/tabstrip`), whose preview refuses. After the form's caption is edited, the TabStrip's block is saved as VB6's bytes, identical to a save that never built the preview (#2405). A failed preview therefore changes nothing in what is written. Whether every control's block matches VB6's bytes after an edit is the writer's round-trip fidelity, not a property of the preview.

### Requirement: ImageList designer icon
The designer SHALL show a modelled MSComctlLib.ImageList as a 38 × 38 box with a two-pixel raised edge.
The outer top/left SHALL use 3D light, inner top/left highlight, inner bottom/right shadow, and outer
bottom/right dark shadow, with the face brush inside. These roles SHALL follow the theme's system brushes.
HexIDE SHALL draw its own vector filmstrip glyph in a 32 × 32 area at (2, 2), rather than reproduce VB6's picture.
Runtime invisibility and the measured unsnapped placement SHALL remain unchanged.

#### Scenario: ImageList in the designer
- **WHEN** an ImageList is placed on a form
- **THEN** its raised box contains the original vector drawing rather than a text stand-in
- **AND** changing theme updates its brushes

### Requirement: Load a picture from the Properties window
The Properties window SHALL offer an ellipsis button on modeled Picture, Icon, DragIcon and MouseIcon rows.
It SHALL open the IDE file-dialog service's single-file picker and validate the selected file with the existing
companion picture decoder. An accepted picture SHALL replace the property's record as one undoable designer
change and save through the existing companion writer. Cancelling SHALL change nothing. A file the reader cannot
read SHALL be refused with a localized message naming the file, retaining the old picture.
The picker follows the scope in [#2653](https://github.com/hexide-io/HexIDE/issues/2653).
Record framing is measured in [the serialization oracle](../../../docs/vb6-fidelity-oracle/serialization--file-format-fidelity.md).

#### Scenario: Replace a picture and undo
- **WHEN** a picture file the decoder accepts is chosen from a picture row's ellipsis button
- **THEN** the row and control hold that picture and saving and reopening retains it
- **AND** one undo restores the previous picture

#### Scenario: Cancel or refuse a file
- **WHEN** the picker is cancelled or the chosen file cannot be read as a picture
- **THEN** the property and undo history remain unchanged
- **AND** a refused file produces a message naming it

### Requirement: Show and clear pictures in the Properties window
The read-only value cells for Picture, Icon, DragIcon and MouseIcon SHALL show the VB6 value labels
`(None)` for no picture, `(Bitmap)` for BMP, GIF and JPEG, `(Icon)` for ICO and `(Metafile)` for EMF.
These labels SHALL stay the same across IDE languages. Other payloads retain their existing display.
See the [VB6 SP6 measurement](../../../docs/vb6-fidelity-oracle/a-picture-in-the-properties-window-and-the-save-and-the-designers-caption-icon.md).

#### Scenario: Delete from the picture value cell
- **WHEN** Delete is pressed with keyboard focus in a picture row's value cell
- **THEN** the property clears as one undoable edit and the cell reads `(None)`
- **AND** saving the form omits the cleared picture property

#### Scenario: Delete from a selected row
- **WHEN** Delete is pressed with a picture row selected and its value cell out of focus
- **THEN** the picture stays in place

### Requirement: Confirm picture export replacement
The Properties window's picture export SHALL ask an explicit Yes/No question naming an existing destination
before replacing it, including when a scripted file-picker answer chose the path. Only Yes SHALL permit
replacement, staged and flushed through the atomic writer. A new destination SHALL be created exclusively.

#### Scenario: Decline replacement
- **WHEN** picture export chooses an existing file and the replacement question is declined or dismissed
- **THEN** the existing bytes remain unchanged

#### Scenario: Accept replacement
- **WHEN** the replacement question is answered Yes
- **THEN** the destination contains the exported picture payload

### Requirement: Missing symbol fonts use drawable Unicode equivalents
Label, CommandButton, CheckBox and OptionButton captions SHALL use the same symbol-font mapping in the designer
and at run time. Missing Charset 2 fonts SHALL use the equivalents chosen in
[#1133](https://github.com/hexide-io/HexIDE/issues/1133), keeping original text for unmapped or undrawable glyphs.
This rendering substitution SHALL NOT change Caption/Text readback or permit setting a missing font at run time.

#### Scenario: A form names a symbol font
- **WHEN** a Charset 2 font is installed
- **THEN** its caption retains its GDI private-use mapping
- **WHEN** Wingdings, Wingdings 2, Wingdings 3 or Webdings is missing (family names compared without regard to case)
- **THEN** its caption uses the byte-to-scalar facts in WG2 N4384 (UTC L2/12-368), section 7
- **WHEN** Marlett is missing
- **THEN** its caption uses the short table chosen in #1133

#### Scenario: A symbol precedes an access key
- **WHEN** a missing Wingdings caption is `M&J` and the host can draw both equivalents
- **THEN** the displayed text contains U+1F4A3 followed by U+263A
- **AND** the access-key underline follows the two-unit U+1F4A3 and marks U+263A
- **AND** Caption still reads `M&J`

### Requirement: Edit a control array's design-time Index

The Properties window and `set_control_property` SHALL share an editable Index for each modelled
control. Edits SHALL support undo and form save/load. Invalid edits SHALL be refused before mutation
or saving. Automation replies SHALL name the resulting element or plain control.

#### Scenario: Create and move a one-element array
- **WHEN** a plain control's initially empty Index is set to an integer from 0 through 32767
- **THEN** it becomes that element of the array bearing its name
- **AND WHEN** Index is changed to another free value in that range
- **THEN** the element moves and the saved form reloads with its new Index
- **AND** new and moved Index lines use the serializer’s normal property indentation and value columns;
  untouched VB6-written array lines are preserved verbatim

#### Scenario: Refuse an invalid array edit
- **WHEN** Index is set to -1, 32768, non-integer text, or an index a same-name sibling holds
- **THEN** the edit is refused without changing the model or saving
- **AND** the Properties window gives localized instructions without measurement notes, distinguishing
  a sibling holding the same Index from a same-name sibling with no Index
- **AND** automation refusals explain the VB6 file-load rule measured in
  [#2701 / measuring PR #4074](https://github.com/hexide-io/HexIDE/issues/2701), for the
  [control-array oracle](../../../docs/vb6-fidelity-oracle/control-arrays.md)

#### Scenario: Clear an element
- **WHEN** a lone element's Index is cleared
- **THEN** it becomes a plain control and undo restores its Index
- **BUT WHEN** same-name siblings remain
- **THEN** clearing is refused with a localized instruction naming the sibling
- **AND** this rule is reasoned from the indexed-first mixed form measurement (missing-Index log, plain
  control outside the array, Index raises 343), not measured VB6 IDE behaviour; reverse file order and
  IDE prompts remain unmeasured
- **AND** existing event signatures and new handler stubs remain unchanged, tracked by
  [#4205](https://github.com/hexide-io/HexIDE/issues/4205); renaming to join an array follows the requirement below

### Requirement: Renaming can create or join a control array

The Properties window SHALL ask before renaming an unindexed control to the name of exactly one other
unindexed modelled control of the same type, following the [VB6 SP6 measurement](../../../docs/vb6-fidelity-oracle/the-tabindex-a-new-or-pasted-control-takes.md)
(#1397, measuring PR #5234). The localized question SHALL name the holder and use a Warning icon,
the product display name as title, and Yes (default) then No. HexIDE offers no Help button.

#### Scenario: Accept or decline array creation

- **WHEN** Command2 is renamed to Command1 and neither control has an Index
- **THEN** the question precedes the rename
- **AND** Yes gives the original Index 0 and the renamed control Index 1, preserving Caption, position and TabIndex
- **AND** one Undo restores both controls; Redo reapplies the change
- **BUT** No changes nothing and shows no further message

#### Scenario: Join an existing array

- **WHEN** an unindexed control is renamed to the name of an indexed array of the same type
- **THEN** every rename route joins it without a question, at one more than the highest Index
- **AND** the Properties window records the Index and name together for undo
- **AND** this allocation rule is the explicit #1397 decision; VB6 was measured only for 0..1 becoming 0..2
- **BUT** unindexed cross-type renames, preserved holders, multiple unindexed holders and unavailable Index values remain refused

#### Scenario: Automation cannot confirm

- **WHEN** set_control_property would create an array from two unindexed controls
- **THEN** it refuses before mutation or save and explains in English that the caller can set the holder's
  Index to 0 first, then rename the other control to join it

### Requirement: Assign TabIndex when adding or pasting a control

For a control that models `TabIndex`, the designer SHALL assign the next index after the highest on the
form when adding or pasting it, starting at 0 for a form with no indexed controls. A paste assigns a
container's index before its children's. A Timer takes no index and uses none up, as measured in
[#925](../../../docs/vb6-fidelity-oracle/the-tabindex-a-new-or-pasted-control-takes.md) on a densely numbered form.
HexIDE normalizes saved tab indexes on load ([#4843](https://github.com/hexide-io/HexIDE/issues/4843)).

When a pasted control holds its `TabIndex` only as a raw property line, the designer SHALL assign
the next index by the same rule and update that line in place. A pasted control with neither a
modelled index nor a raw line SHALL remain without a `TabIndex` line, a choice rather than a measurement.

#### Scenario: A ListView holds an index as property text

- **GIVEN** a form with a TextBox whose `TabIndex` is 0 and, after it, a ListView whose saved `TabIndex` is 1
- **WHEN** a CommandButton is added or the TextBox is copied and pasted
- **THEN** the designer assigns the new control `TabIndex` 2, counting the ListView's preserved property
  ([#4825](https://github.com/hexide-io/HexIDE/issues/4825))

#### Scenario: Pasting a project UserControl with a raw TabIndex

- **GIVEN** Command1, UserControl11 and Command2 with indexes 0, 1 and 2
- **WHEN** UserControl11 is copied, pasted as UserControl12 and the form is saved
- **THEN** UserControl12 saves index 3 and UserControl11 keeps index 1
  ([#6535](https://github.com/hexide-io/HexIDE/issues/6535), q9 in [oracle PR #6534](https://github.com/hexide-io/HexIDE/pull/6534))

### Requirement: Designer keyboard selection follows measured tab order

Tab and Shift+Tab in the designer SHALL move the selection through every control with a TabIndex in
pure TabIndex order across the whole form, wrapping without including the form. TabStop, Visible, Enabled
and containment SHALL NOT exclude a control or group it with its container; Labels and containers are
stops too, as measured in [#4211](https://github.com/hexide-io/HexIDE/issues/4211). With several controls
selected, traversal SHALL start from the primary (last selected) control and produce a single selection.
Escape SHALL select the form, and focus SHALL stay
in the designer, except while a mouse button is held: then Escape SHALL leave the selection alone, so a drag
that is abandoned and let go where it began leaves its control where it was.

#### Scenario: Creation order differs from TabIndex

- **GIVEN** Command1, Text1 and Check1 created in that order with TabIndex 2, 0 and 1
- **WHEN** Tab is pressed from the form and then repeatedly
- **THEN** selection visits Text1, Check1, Command1 and Text1, with focus in the designer
- **AND** Shift+Tab reverses that cycle, and Shift+Tab from the form selects Command1

#### Scenario: Children precede their Frame by TabIndex

- **GIVEN** Command1 (0), Text2 inside Frame1 (1), Text1 (2), Frame1 (3), Command3 (4), Command2 inside Frame1 (5), Label1 (6), hidden Check1 (7) and disabled Option1 (8), with Text1's TabStop False
- **WHEN** Tab is pressed repeatedly from the form
- **THEN** each control is selected in that order and the cycle wraps to Command1
- **AND** Shift+Tab traverses the reverse order

#### Scenario: Tab replaces a multiple selection

- **GIVEN** Command3 (8) then Text1 (1) selected, with Text1 primary
- **WHEN** Tab is pressed
- **THEN** Check1 (2) alone is selected

#### Scenario: Escape on a form with TabStop False

- **GIVEN** a form where one control has TabStop False
- **WHEN** a control is selected and Escape is pressed
- **THEN** the form is selected

#### Scenario: Escape during a held move

- **WHEN** a control is being moved with the button held, and Escape is pressed
- **THEN** the selection does not change, and letting go where the move began leaves the control where it was

#### Scenario: The design-time caption buttons

- **WHEN** focus moves through the designer
- **THEN** the form's minimize, maximize and close buttons never take it

### Requirement: Move and resize selected controls from the keyboard

With focus in the designer and Lock Controls off, arrows with the platform command modifier SHALL move
selected controls, and Shift+arrows SHALL resize them. The step starts at the nearest whole designer
pixel on the affected axis. A Line or a half-pixel tie uses the current value. The step is one pixel
with Align Controls to Grid off, or the grid width or height for that axis with it on.

#### Scenario: Move with the grid off

- **GIVEN** Align Controls to Grid is off and a control is selected
- **WHEN** the platform command modifier and an arrow key are pressed
- **THEN** the control steps one pixel in that direction from its starting position in its container's coordinates, which can become negative
- **AND** both endpoints of a selected Line move by that step

#### Scenario: Move with the grid on

- **GIVEN** Align Controls to Grid is on with a 4 × 8 pixel grid
- **WHEN** the platform command modifier and Right, then Down, are pressed
- **THEN** each selected control steps four pixels right and eight pixels down from its starting position on each axis
- **AND** a control inside a Frame, PictureBox or SSTab moves in its container's coordinates
- **AND** a selected child of a selected container moves with the container, retaining its relative position

#### Scenario: Resize with the grid off

- **GIVEN** Align Controls to Grid is off
- **WHEN** Shift and an arrow key are pressed
- **THEN** Right and Down add one pixel to the starting width and height respectively, and Left and Up subtract one pixel
- **AND** a selected Line keeps its endpoints

#### Scenario: Resize with the grid on

- **GIVEN** Align Controls to Grid is on and selected controls have sizes between grid steps
- **WHEN** Shift and an arrow key are pressed
- **THEN** one grid width or height is added to or subtracted from the starting size on that axis after rounding
- **AND** if any resulting size would be under one pixel in either dimension, the whole press leaves the selection and geometry intact

#### Scenario: No control is available to edit

- **GIVEN** the form itself is selected or Lock Controls is on
- **WHEN** either shortcut is pressed
- **THEN** the geometry stays unchanged

#### Scenario: One undo step per effective press

- **WHEN** a shortcut changes geometry
- **THEN** one Undo reverses that press for all affected controls and one Redo restores it
- **AND** a press that changes no geometry leaves the undo history intact

VB6 records no keyboard move or resize for Undo. HexIDE deliberately records these edits as it does
drags, so undoing and redoing an earlier drag cannot silently discard the intervening keyboard edit.

[#6](https://github.com/hexide-io/HexIDE/issues/6), [#6080](https://github.com/hexide-io/HexIDE/issues/6080),
[oracle PR #6058](https://github.com/hexide-io/HexIDE/pull/6058), [oracle PR #6079](https://github.com/hexide-io/HexIDE/pull/6079)

### Requirement: Select the nearest control with a plain arrow key

With focus and a selection in the designer, an unmodified arrow key SHALL be handled by the designer.
It SHALL search selectable siblings of the last control added to the selection in the direction of the key.
To qualify, a sibling's near edge SHALL be at or beyond the starting control's far edge, and its gap
on the perpendicular axis SHALL be at most its gap in the arrow's direction. Overlap on the perpendicular
axis counts as a gap of zero. The smallest gap in the arrow's direction wins, with ties resolved by the
order the designer writes the controls to the file. Labels and Lines participate, and children on a
designer page that is not showing are excluded. The key SHALL leave geometry and undo history intact.
The measured rightward rule is mirrored for the other directions.
[VB6 SP6 measurements for #6057](../../../docs/vb6-fidelity-oracle/what-vb6s-properties-window-shows-a-position-in.md#which-control-a-plain-arrow-key-selects-2026-12-01-6057-design-time-ide-sp6)

#### Scenario: The nearer sibling is at a diagonal

- **GIVEN** a sibling 600 twips to the right and 600 twips below the selected control, by their facing edges
- **AND** an aligned sibling 1800 twips to the right
- **WHEN** Right is pressed without modifiers
- **THEN** the diagonal sibling alone is selected

#### Scenario: Equal gaps in the arrow's direction

- **GIVEN** two qualifying siblings equally far to the right of the selected control
- **WHEN** Right is pressed without modifiers
- **THEN** the sibling written first in the file is selected even if its TabIndex is higher

#### Scenario: The selection contains several controls

- **WHEN** a plain arrow reaches a sibling of the last control added to the selection
- **THEN** the reached sibling alone is selected

#### Scenario: No sibling qualifies or the form itself is selected

- **WHEN** a plain arrow is pressed with no qualifying sibling in the starting control's container, or with the form selected
- **THEN** the designer keeps the selection and consumes the key

#### Scenario: A control is being dragged

- **WHEN** a plain arrow is pressed during a move or resize drag
- **THEN** the designer consumes the key and keeps the selection until the drag ends

### Requirement: Next in the Menu Editor SHALL be ready for the next caption
Next SHALL move to the next item and put the caret at the start of its Caption, whether it was pressed by Enter, a click
or its access key, as VB6 SP6 does.

A menu is typed as a run of captions and names. If the caret stayed in Name, the next caption would become the next
item's name.

#### Scenario: Typing a menu without the mouse
- **WHEN** the developer types a caption, Tab, a name, Enter and another caption
- **THEN** the second item has that caption and no name yet

### Requirement: Menu Editor name validation

The Menu Editor SHALL validate applied rows when OK is pressed, keep the dialog open on a refusal,
show one localized error message and select the faulty row. Next, Insert and movement SHALL NOT validate names.
Name comparisons SHALL ignore case. The measured rules and messages are recorded in
[issue #853](https://github.com/hexide-io/HexIDE/issues/853) and
[the oracle](../../../docs/vb6-fidelity-oracle/the-vb6-ides-own-windows-designer-tab-dialog-keys-and-run-mode.md#the-menu-editors-checks-on-a-name-2026-11-21-853-design-time-ide-sp6).
Rows SHALL be checked top to bottom. Except for contiguity before ascending indexes (#5428),
precedence between different errors is reasoned, not measured.
A name repeated in a submenu with no Index on either row gets the same missing-index refusal, as measured in
[#5428](https://github.com/hexide-io/HexIDE/issues/5428). VB6 also refuses a menu array whose elements are not
consecutive siblings within one submenu; OK SHALL check this before ascending indexes (#5428).
An element’s own submenu SHALL NOT break contiguity.

#### Scenario: Invalid or missing name
- **WHEN** an applied row has a caption without a name, or its name fails `ProjectNaming.IsValidName`
- **THEN** OK refuses with "Menu control must have a name" or "Not a legal object name: '{name}'" respectively
- **AND** keyword-shaped identifiers such as `Print` and `If` are accepted

#### Scenario: Menu array names
- **WHEN** rows share a name and one has no Index
- **THEN** OK refuses with "Menu control array element must have an index" and selects the first row missing an Index
- **WHEN** a later indexed row and the nearest earlier indexed same-name row differ in indent, or any intervening row is not deeper
- **THEN** OK refuses with "Menu control array elements must be contiguous and within the same submenu" and selects the later row, even if its index is also out of order
- **WHEN** a contiguous later row's Index is no greater than an earlier same-name row's Index
- **THEN** OK refuses with "Menu control array indexes must be in ascending order" and selects the later row
- **WHEN** consecutive same-name siblings have ascending indexes, such as 0 then 1, including with an element’s own submenu between them
- **THEN** OK accepts the menu array

#### Scenario: Name already belongs to a control
- **WHEN** a menu row uses a non-menu component's name on the form
- **THEN** OK refuses with "'{name}' is a control name" and selects that row

### Requirement: The designer caption follows the form Icon

The form designer SHALL draw the form's own Icon at 16 × 16 in the caption. With no Icon line it SHALL
use the shared neutral `form.ico`; with `(None)` it SHALL use `Geo.Form` as the generic window stand-in.
It SHALL suppress the icon for Fixed ToolWindow, Sizable ToolWindow and ControlBox False. Icon-row
changes, undo and redo SHALL update the caption.

The designer measurements are in [the caption oracle](../../../docs/vb6-fidelity-oracle/a-picture-in-the-properties-window-and-the-save-and-the-designers-caption-icon.md).
The stand-ins and suppression for ControlBox False across styles are product decisions in #2716.
The designer SHALL use the title bar its root class supplies with the icon, defaulting to a window title bar.
BorderStyle None SHALL draw the client alone. Fixed ToolWindow and Sizable ToolWindow SHALL draw a title bar
with a 16 × 16 Close button only. Fixed Dialog SHALL draw only Close at its normal size beside the icon
and caption. The frame SHALL be 3 pixels per side for fixed styles and 8 for sizable styles. Framed roots
SHALL use one title row height of 23 pixels including the margin below the title bar. BorderStyle edits,
undo and redo SHALL update the frame and title bar with the icon. The frame and button measurements are
recorded in [#5304](https://github.com/hexide-io/HexIDE/issues/5304) and [oracle PR #6041](https://github.com/hexide-io/HexIDE/pull/6041).

#### Scenario: Loading and undoing a form icon

- **GIVEN** a sizable form with no Icon line
- **WHEN** an icon is loaded through the Icon row
- **THEN** the caption draws that icon instead of the neutral form icon
- **WHEN** the edit is undone
- **THEN** the caption draws the neutral form icon again

#### Scenario: A tool window has no caption icon

- **GIVEN** a form with an Icon of its own
- **WHEN** its saved BorderStyle is Fixed ToolWindow or Sizable ToolWindow, or ControlBox is False
- **THEN** its designer caption has no icon

#### Scenario: A borderless form is drawn as its client

- **GIVEN** a form with BorderStyle None
- **WHEN** its designer is opened
- **THEN** the client starts at the frame container's top-left, with no title bar, border or padding
- **AND** the form can still be previewed and resized in the designer

#### Scenario: A tool window has a Close button only

- **GIVEN** a form whose BorderStyle is Fixed ToolWindow or Sizable ToolWindow
- **WHEN** its designer is opened
- **THEN** the title bar shows the caption and a 16 × 16 Close button only

#### Scenario: The frame follows the form's BorderStyle

- **GIVEN** a form with a 320 × 240 pixel client
- **WHEN** the designer opens it as Fixed Single, Fixed Dialog or Fixed ToolWindow
- **THEN** the frame is 3 pixels on each side and the window is 326 × 269
- **WHEN** the designer opens it as Sizable or Sizable ToolWindow
- **THEN** the frame is 8 pixels on each side and the window is 336 × 279 ([#6042](https://github.com/hexide-io/HexIDE/issues/6042), [oracle PR #6070](https://github.com/hexide-io/HexIDE/pull/6070))

#### Scenario: Framed forms reserve the same height for the title row

- **GIVEN** a form with any of the five framed BorderStyles
- **WHEN** its designer is opened
- **THEN** the client starts 23 pixels below the frame's inner top, including the margin below the title bar ([#6042](https://github.com/hexide-io/HexIDE/issues/6042), [oracle PR #6070](https://github.com/hexide-io/HexIDE/pull/6070))

#### Scenario: A Fixed Dialog has a normal Close button only

- **GIVEN** a form with BorderStyle Fixed Dialog
- **WHEN** its designer is opened, regardless of MinButton and MaxButton
- **THEN** the title bar shows the icon, caption and a Close button the same size as Fixed Single's ([#6071](https://github.com/hexide-io/HexIDE/issues/6071), [oracle PR #6070](https://github.com/hexide-io/HexIDE/pull/6070))

### Requirement: CommandButton Style selects its face

A CommandButton SHALL expose Style in Properties, defaulting to Standard (0). Its preview SHALL paint
Standard with the button-face system colour regardless of stored BackColor, and Graphical (1) with
BackColor. Changing either property SHALL refresh the preview without changing the stored BackColor.
Saving SHALL omit Standard and write Graphical as `Style = 1  'Graphical`, after Picture and before
TabIndex.

#### Scenario: A red Standard button becomes Graphical

- **GIVEN** a Standard CommandButton with BackColor `&H000000FF&`
- **THEN** its designer face is the button-face colour
- **WHEN** Style changes to Graphical
- **THEN** its face is red and saving writes Style with the Graphical comment
- **WHEN** Style changes back to Standard
- **THEN** its face is the button-face colour and saving omits Style

Authority: [#913 measurements](../../../docs/vb6-fidelity-oracle/a-commandbuttons-style-assigned-from-code-and-painted-in-the-designer.md).
