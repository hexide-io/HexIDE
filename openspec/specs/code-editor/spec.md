# code-editor Specification

## Purpose
Define what the code window holds and which parts of it the developer may change.

A VB6 source file is more than its code. A class opens with a block that says what kind of class it is; a form
carries its entire layout above its first line of code; attribute lines bind members to descriptions, help
topics and dispatch ids. VB6 hid all of it. HexIDE shows it — so that the text the editor holds is the text of
the file, and a position means the same thing to the editor, the debugger and every language server — and
protects it, because every line of it is load-bearing and none of it is the developer's to type over.

That is a deliberate divergence from VB6, and it follows the project's fidelity principle rather than
departing from it: what VB6 intended was that the developer not edit these lines, and that is reproduced;
that the developer could not see them was a limitation of its code window, and that is not.

## Requirements

### Requirement: Procedure Attributes dialog

Tools → Procedure Attributes SHALL be enabled for an editable VB6 code window. It SHALL list public
procedures, properties once, events and variables in name order, initially selecting the caret's member or
the first entry. It SHALL edit description, Help Context ID, Procedure ID, property page, property category,
Hide and User Interface Default, preserving unsupported attribute data. Apply and a member
selection change SHALL write pending values through the code window's protection as one undo step.
Cancel SHALL discard pending values. The advanced fields SHALL be expandable, and User Interface Default
SHALL be disabled for a `Sub` or `Function` and enabled for a variable, property or event in any module kind
when its flags can be edited, as [measured in VB6](../../../docs/vb6-fidelity-oracle/member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md).
A `Declare` is disabled by the same rule, and a UserControl's variable and event are enabled by it, as VB6
does ([#6166](https://github.com/hexide-io/HexIDE/issues/6166)).

Procedure ID SHALL offer the 22 entries in [VB6's dialog order](https://github.com/hexide-io/HexIDE/pull/6274).
It SHALL accept those names ignoring case and plain decimal whole numbers from -2147483648 to 0. The
dialog SHALL display a loaded ID by its listed name when available and by its stored number otherwise.
Changing another field SHALL preserve the ID. When OK or Apply would assign an ID already held by
a different member in the module, a modal OK/Cancel question SHALL name the holder. Confirming SHALL
move the ID to the selected member and remove the holder's ID line from its run in one undo step.
Cancelling the question SHALL leave the buffer and the dialog's pending values intact. Changing members
SHALL wait for a pending move to be resolved by OK or Apply. An unchanged loaded ID SHALL require no
confirmation. HexIDE's question offers OK and Cancel. VB6 also offers Help, for which HexIDE has no topic.
See the measurements in [#6274](https://github.com/hexide-io/HexIDE/pull/6274) and
[#6344](https://github.com/hexide-io/HexIDE/pull/6344).

The advanced section SHALL enable the page and category fields for properties and public variables.
It SHALL disable both fields for Subs, Functions, Declares and Events. The page list SHALL offer
`(None)`, followed by the four measured standard pages and the project's pages in case-insensitive
name order. The category field SHALL offer the measured standard categories and accept typed categories.
The dialog SHALL refuse categories containing semicolons, quotation marks or control characters.

When the member's flags are readable, the advanced section SHALL enable Don't show in Property Browser
and Property is data bound for properties and public variables. Hide SHALL disable Don't show and keep its
tick. The four Data Binding options SHALL be enabled while Property is data bound is ticked. Clearing
Property is data bound SHALL clear those options. The dialog SHALL store the measured bits in
`VB_MemberFlags` or `VB_VarMemberFlags`, preserve other bits and remove an emptied flags line.
Ticking DataField when another member in the module holds it SHALL open a confirmation naming that
member, with OK and Cancel. Cancel SHALL clear the DataField tick and leave Property is data bound
ticked. After confirmation, Apply, OK or a member switch SHALL move DataField in one undo step and
preserve the holder's other bits. Unticking DataField before the write SHALL discard the move.
Apply or OK SHALL write concurrent DataField and confirmed Procedure ID moves in the same undo step.
See [#6345](https://github.com/hexide-io/HexIDE/issues/6345) and the measurements in
[#6274](https://github.com/hexide-io/HexIDE/pull/6274) and [#6346](https://github.com/hexide-io/HexIDE/pull/6346).
A loaded assignment SHALL be allowed to remain ticked when another member already holds it. Binding
options stored without Property is data bound SHALL be shown as stored and preserved. The dialog
SHALL refuse edits to those binding flags and allow the other flag fields to be edited. See the
saved-file measurements in
[#6274](https://github.com/hexide-io/HexIDE/pull/6274),
[#6305](https://github.com/hexide-io/HexIDE/issues/6305) and
[#6309](https://github.com/hexide-io/HexIDE/issues/6309).

A property SHALL store its page and category in `VB_ProcData.VB_Invoke_Property` as `"Page;Category"`,
`"Page"`, or `";Category"`. A public variable SHALL use the same forms in `VB_VarProcData`.
A public variable in a PropertyPage module SHALL take the same forms as in any other module kind
([#6356](https://github.com/hexide-io/HexIDE/issues/6356)). Loading SHALL split the stored value on the first semicolon.
An unknown page SHALL display as `(None)` and be omitted when the category is changed.
The dialog SHALL preserve stored metadata during unrelated edits and refuse page or category edits to a
stored category containing a semicolon.
See [the saved-file measurements](https://github.com/hexide-io/HexIDE/pull/6274) and
[the follow-up measurements](https://github.com/hexide-io/HexIDE/pull/6285). Public variable pages were
measured in [#6344](https://github.com/hexide-io/HexIDE/pull/6344) and
[#6346](https://github.com/hexide-io/HexIDE/pull/6346) for [#6282](https://github.com/hexide-io/HexIDE/issues/6282).

The English captions SHALL use the [measured VB6 access keys](../../../docs/vb6-fidelity-oracle/member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#what-the-ide-writes).
Access keys SHALL be unique among the dialog's captions in each shipped language and region.
The Description box SHALL retain line breaks pasted into it. The platform's command modifier with Enter
(Ctrl+Enter on Windows and Linux, Cmd+Enter on macOS) SHALL insert CR LF at the caret on every host,
replacing any selection. Enter alone SHALL activate OK when enabled. See
[VB6's measured Ctrl+Enter output](https://github.com/hexide-io/HexIDE/pull/6195).

Output SHALL follow [the measured VB6 dialog output](../../../docs/vb6-fidelity-oracle/member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#what-the-ide-writes):
declared casing, doubled string quotes, a 254-character description limit, decimal IDs, lowercase hex flags,
kind-specific order and declaration-order grouping. A description SHALL be cut before escaping. Backslash,
CR and LF SHALL be written as `\\`, `\r` and `\n` respectively, and tabs SHALL be written raw. The dialog
SHALL decode those escapes and doubled quotes on load. A changed Help Context ID SHALL be a whole number
from 0 to 4294967295 and SHALL be written in decimal as the signed 32-bit value with the same bits. The dialog
SHALL show a stored negative 32-bit Help Context ID as its unsigned value. The measurements cover
`VB_HelpID`. HexIDE applies the same representation to `VB_VarHelpID` for the type library's unsigned
help context. See [the measurements in #6195](https://github.com/hexide-io/HexIDE/pull/6195).

Clearing a field SHALL remove its line. Existing runs SHALL stay under their accessor. A new run SHALL
follow the declaration's last physical line, and a property with no run yet SHALL get its run under its
first accessor in the file.

This last rule diverges from VB6 on purpose. VB6's dialog puts Description and `(Default)` set together on a
fresh Let-then-Get property under the Get. That is the oracle's p14d shape, whose compiled type library
returned no help string by memid, though the dialog's own TarDD and Tariff were not compiled themselves. The
first accessor gives p14a's shape, which VB6's dialog also writes by another route (TarVD) and which kept the
description (the supervisor's ruling on #62, under the Fidelity Principle).

On a fresh Let- or Set-first property, VB6 also writes `(Default)`, Hide and User Interface Default set alone
under the Get. HexIDE uses the first accessor for these too. Either placement gives the same type library for
those fields, and the first accessor keeps a description added later visible in the type library.
([#6076](https://github.com/hexide-io/HexIDE/issues/6076), [#6195](https://github.com/hexide-io/HexIDE/pull/6195))

On code page 932 and on single-byte code pages the dialog SHALL cut a description at 254 bytes before
escaping. On 932, if the cut falls inside a two-byte character, the dialog SHALL replace that character with
`・` (U+30FB). On these code pages, a backslash outside a recognized escape SHALL be discarded when the
description is read, and U+0001 to U+001F except tab, CR and LF, and U+007F SHALL be written raw.
(VB6 measurements: [the cut and the escapes](../../../docs/vb6-fidelity-oracle/procedure-attributes-a-description-on-code-page-932-and-the-escapes-the-dialog-reads.md),
[every control and more split characters](../../../docs/vb6-fidelity-oracle/procedure-attributes-every-control-character-and-the-escapes-and-split-characters-on-code-page-932.md))

The dialog SHALL refuse, as not implemented, a changed description containing U+0000 or U+0080 to U+009F
on any code page. On other multibyte code pages it SHALL also refuse a changed description with a control
character other than tab, CR or LF, a changed description longer than 127 characters that contains any
character outside ASCII, or a change to a loaded description that contains an unmeasured escape.
([#6506](https://github.com/hexide-io/HexIDE/issues/6506))
It SHALL also refuse an unsupported qualifier and a change to flags it cannot read. A changed Help Context ID
outside the unsigned whole-number range SHALL be refused. Existing unmeasured data SHALL remain intact when
another field changes.

The dialog SHALL name the field and reason for a refused value in the IDE's language. With no refused
value, it SHALL explain why the flag fields are disabled if the member's flags cannot be read. Otherwise
the refusal line SHALL be empty.

#### Scenario: Describe a class member and undo
- **WHEN** the developer opens Tools → Procedure Attributes on a public class member, sets a description and confirms
- **THEN** the member's protected attribute run SHALL be updated in the open buffer
- **AND** Undo SHALL restore the complete previous buffer in one step

#### Scenario: Explain a refused description
- **WHEN** the developer enters a description of 128 characters including an `é` for a public class member
- **THEN** OK and Apply SHALL be disabled
- **AND** the refusal line SHALL name Description and explain the character restriction in the IDE's language

#### Scenario: Description layout at the dialog's minimum width
- **WHEN** Procedure Attributes opens at its minimum width
- **THEN** the Description box SHALL be as wide as the Name box, including when empty or holding short text
- **AND** a long description SHALL wrap without widening the dialog ([#6259](https://github.com/hexide-io/HexIDE/issues/6259))

#### Scenario: Preserve unsupported metadata
- **WHEN** Hide is cleared on a member with `VB_MemberFlags = "127c"` and a ProcData line
- **THEN** flags SHALL become `"123c"` and the ProcData line SHALL remain in its measured position

#### Scenario: Assign a typed Procedure ID and property metadata
- **WHEN** the developer types `caption` as a property's Procedure ID, selects `StandardColor` and sets the category to `Appearance`
- **THEN** the property SHALL receive `VB_ProcData.VB_Invoke_Property = "StandardColor;Appearance"` followed by `VB_UserMemId = -518`
- **AND** Undo SHALL restore the previous buffer in one step

#### Scenario: Confirm a Procedure ID move after cancelling the question
- **WHEN** the developer assigns Caption to a variable while a property holds that ID and presses Apply
- **THEN** a question over the dialog SHALL name the property
- **WHEN** the developer cancels the question
- **THEN** the dialog SHALL stay open with Caption selected and the buffer unchanged
- **WHEN** the developer presses OK in the dialog and confirms the question
- **THEN** the variable SHALL receive `VB_VarUserMemId = -518`, the property SHALL lose its ID line, and the dialog SHALL close
- **AND** undo SHALL restore both members in one step

#### Scenario: Set and clear Data Binding options on a public property
- **WHEN** the developer ticks Property is data bound and Show in DataBindings collection at design time and applies
- **THEN** the property SHALL receive `VB_MemberFlags = "14"`
- **WHEN** the developer clears Property is data bound and applies
- **THEN** its four options SHALL clear and be disabled, and the flags line SHALL be removed

#### Scenario: A fresh Let-then-Get property described and made the default
- **WHEN** Description and Procedure ID `(Default)` are set together on a property with no run whose Let comes before its Get
- **THEN** the run SHALL go under the Let, the first accessor, and not under the Get as VB6's dialog puts it

#### Scenario: Focus Help Context ID with its English access key
- **WHEN** the developer presses Alt+C in the English Procedure Attributes dialog
- **THEN** the Help Context ID input SHALL receive focus

#### Scenario: Expand Advanced with its English access key
- **WHEN** the developer presses Alt+V while the Advanced section of the English dialog is collapsed
- **THEN** the section SHALL expand

#### Scenario: User Interface Default for a standard module's Sub Main
- **WHEN** the developer opens Procedure Attributes for `Sub Main` in a standard module and expands Advanced
- **THEN** User Interface Default SHALL be disabled

### Requirement: Inline debug values beside visible code
The code window SHALL request server inline values for each pane's visible lines while the debugger is
paused in that document's module and Show inline values while debugging is enabled (#5014). The setting
SHALL default to true, persist as `showInlineValues`, be available beneath Show inlay hints in Editor →
General, and accept a Boolean profile default. The client SHALL declare static inline-value support and
workspace refresh support, gate requests on `inlineValueProvider`, and send the stopped statement's line
as `stoppedLocation`. The interpreter SHALL send frame id 0 because its debugger seam carries no DAP frame id;
an external session SHALL send the selected frame's own DAP id and line (#5049).

#### Scenario: Values beside a stopped statement
- **WHEN** the server returns literal text, variable lookups or evaluatable expressions
- **THEN** the editor displays text unchanged, resolves locals with the specified case sensitivity, and evaluates expressions through the read-only watch evaluator
- **AND** omitted names and expressions use the document text in the reported range
- **AND** failed evaluations and missing locals contribute no entry
- **AND** entries on one line are joined by `, ` after the line's text in the inlay-hint style
- **AND** the labels add no document text, saved or copied characters, or caret columns

#### Scenario: An external debug adapter is stopped
- **WHEN** an active external session has a current stop and its selected frame is in this document
- **THEN** the editor requests inline values using that frame's DAP id and line, including a selected caller
- **AND** variable lookups use its loaded non-expensive scopes with the requested case sensitivity
- **AND** expressions use DAP watch evaluation, never REPL evaluation; refusals and expired frames show no label
- **AND** changes to the stop, selected frame id or variables list instance request fresh values, while unrelated adapter changes do not
- **AND** an inactive session or a stop that is absent or expired clears the labels
- **AND** a frame whose file reaches this document through a linked folder counts as in it, as for the stopped-line marker (#5111)

#### Scenario: Display lifetime
- **WHEN** a new stop, a server inline-value refresh or a viewport scroll occurs while paused
- **THEN** the editor requests the visible range again and obsolete replies cannot replace newer values
- **AND** continuing or ending the session clears the labels
- **AND** disabling the setting clears labels and sends no further requests

### Requirement: Split code window
Window → Split SHALL toggle two vertically stacked, resizable editor views over the same document
and undo stack (#70). Each pane SHALL retain its own caret, selection and scroll position. Navigation
and editor commands SHALL use the active pane, and navigation or activating the window's tab SHALL give
keyboard focus to the active pane. Removing the split SHALL retain the document's edits.
The split and its pane sizes SHALL survive switching to the designer and back, including view recreation.

#### Scenario: Navigation does not transfer selections between panes
- **WHEN** one pane has selected text and navigation focuses the other pane
- **THEN** a caret-only navigation clears the destination pane's selection and leaves the other pane's selection alone
- **AND** Find selects its match only in the destination pane

#### Scenario: Navigation keeps focus in the pane it moves
- **WHEN** the lower pane last had focus and the developer goes to a line of that document from elsewhere in the IDE
- **THEN** the lower pane moves and has keyboard focus, and the top pane keeps its caret

#### Scenario: Dragging the splitter returns editor focus
- **WHEN** the developer finishes dragging the splitter
- **THEN** keyboard focus returns to the previously active pane and Window → Split remains available

#### Scenario: Edit two parts of one module
- **WHEN** the developer splits a code window and scrolls one pane
- **THEN** the other pane retains its scroll position
- **AND** edits and undo from either pane appear in both
- **AND** invoking Split again returns to one pane without losing edits

#### Scenario: Undo and redo preserve the other pane's caret
- **WHEN** either pane invokes undo or redo for an edit made in either pane
- **THEN** the invoking pane's caret SHALL move to the undone or redone edit
- **AND** the other pane's caret SHALL retain its position apart from shifts caused by the text change
- **AND** undo SHALL retain the filtering of designer and header edits

#### Scenario: Reopen after resizing
- **WHEN** the developer drags the splitter, removes the split and enables it again
- **THEN** removing the split resets all three rows to their unsplit sizes
- **AND** enabling it again gives each editor an equal share of the available height

#### Scenario: Commands in the lower pane
- **WHEN** the lower pane has focus and the developer invokes an editor command by key or menu
- **THEN** the command uses that pane's caret and selection
- **AND** commands using the document's shared navigation state observe the focused pane

#### Scenario: Return from the designer
- **WHEN** the developer resizes a split code window, switches to the designer and returns
- **THEN** the code window retains its split and both pane sizes even if its view was recreated

### Requirement: Selection scrolling does not re-enter itself
The code and Immediate editors SHALL allow pointer selection when the viewport cannot fit the caret
and its scrolling margin, without recursively scrolling the caret into view (#3273). Held pointer moves SHALL extend the selection,
and releasing the pointer SHALL preserve it.

#### Scenario: A held selection reaches outside a short editor
- **WHEN** text is present and a pressed pointer moves beyond the editor's short viewport
- **THEN** selection extends without a stack overflow
- **AND** releasing the pointer retains the selected text

### Requirement: Scrolling context menus preserve editor commands
The code window's context menu SHALL open with focus on its first enabled visible item when opened
by the keyboard, even when it scrolls. A pointer-opened menu SHALL start with no item selected; Enter
SHALL execute nothing until an item is selected, and the first Down or Up SHALL select the first or
last enabled visible item respectively (#3164). Routed commands SHALL retain the editor as their
target when focus moves within the menu, including to a scroll button or a submenu. Each command's existing predicate SHALL continue
to determine its availability.

#### Scenario: A short viewport makes the code menu scroll
- **WHEN** the focused code editor's context menu opens by keyboard with more items than fit in its viewport
- **THEN** focus starts on its first enabled visible item
- **AND** commands that can execute at the caret remain enabled and execute against the editor
- **AND** focusing a menu scroll button does not change their target

#### Scenario: A pointer opens the menu
- **WHEN** the developer opens the context menu with the mouse
- **THEN** no item is selected and Enter executes no command
- **AND** Down selects the first enabled visible item, or Up selects the last
- **AND** reopening the menu by keyboard selects its first enabled visible item

### Requirement: The right-click menu works on what was clicked
A right-click in the code window, or in a carried file's, SHALL move the caret to what was clicked before the menu opens, as the
menu's commands work at the caret (#8521).

#### Scenario: Right-clicking away from the caret
- **WHEN** the developer right-clicks text outside the selection
- **THEN** the caret moves to it and any selection is cleared
- **AND** a click past the end of a line gives its end, one below the text gives the end of the text, and one in a margin gives the
  start of its line

#### Scenario: Right-clicking the selection
- **WHEN** the developer right-clicks inside the selection
- **THEN** the selection and the caret stay as they are

#### Scenario: Opening the menu by keyboard
- **WHEN** the developer opens the menu with the menu key
- **THEN** the caret stays where it is

#### Scenario: Right-clicking while a program is stopped
- **WHEN** the menu opens while a program is stopped
- **THEN** it offers Quick Watch, Run To Cursor, Set Next Statement and Show Next Statement, which it hides otherwise
- **AND** it offers Add Watch whether or not a program is stopped (#8493)

### Requirement: Syntax keywords match regardless of case
The editor SHALL apply the VB6 syntax definition's keyword colours regardless of keyword casing. Standalone `End` and every `END_*` block terminator from the MIT lexer SHALL receive the `Keyword` colour in every theme.

#### Scenario: Keywords differ from the definition's casing
- **WHEN** the editor highlights `Begin`, `begin`, a standalone `End`, `end`, `private` or `SUB`
- **THEN** each word receives its named keyword colour from the syntax definition

#### Scenario: Block terminators use keyword blue
- **WHEN** the editor highlights `End Sub`, `End If`, `End Function`, `End With` or `End Select` in any theme
- **THEN** both words receive the theme's `Keyword` colour

### Requirement: Syntax definition provenance and palette
The VB6 syntax definition SHALL be authored under MIT from HexIDE's MIT lexer grammar, and SHALL use the named colours managed by `SyntaxHighlightingTheme`. Comments, strings, numbers, date literals, type suffixes and line continuations SHALL receive syntax colours.

#### Scenario: Literal and punctuation highlighting
- **WHEN** the editor highlights a string, number, `#1/2/2000#`, type suffix or line continuation outside a comment
- **THEN** it applies the definition's corresponding named syntax colour

### Requirement: The code window SHALL hold the whole file
The code window for a form, module, class, UserControl or PropertyPage SHALL hold the file's complete text.
It SHALL be the text of the file as it stands, with VB6 designer code line endings converted to CRLF at
load (#6858). After a save it SHALL be the text that save wrote.

Holding anything less means a server that reads the file counts lines differently from the text the editor
sent, and every position crossing between them has to be translated — in both directions, for every message,
forever. Holding the file means there is nothing to translate.

A save is named as well as a change to the document, because a form is written by rendering its model, and
that render need not reproduce the file it was read from byte for byte. After such a save the file has moved,
not the model, and the window follows the file.

A document with no file yet SHALL hold the header its first save will write.

#### Scenario: Opening a class module
- **WHEN** a class module is opened
- **THEN** the code window's text is the text of its file, header included

#### Scenario: Opening a form and saving it unchanged
- **WHEN** a form is opened and saved without any change
- **THEN** the code window's text afterwards is the text of the file that was written
- **AND** that update is not something the developer can undo, and does not mark the document as edited

#### Scenario: Saving a module with no name attribute
- **WHEN** a loaded module has no `Attribute VB_Name` and saving adds it (#3823)
- **THEN** the model and an open code window SHALL adopt the written header without reopening
- **AND** breakpoints and bookmarks SHALL move with the code below it
- **AND** opening the module alone SHALL leave it clean; a save may normalise an unedited file

### Requirement: Syntax colours SHALL meet the editor contrast bar
Every named VB6 syntax foreground SHALL be a solid colour with a WCAG AA contrast ratio of at least
4.5:1 against Classic's editor background in the light palette and against both Dark and Abyss editor
backgrounds in the dark palette. Metadata keywords SHALL retain their magenta hue in the light palette.

#### Scenario: Checking the light syntax palette
- **WHEN** the light VB6 syntax palette is applied
- **THEN** every named foreground, including MetadataKeyword, clears 4.5:1 against Classic's editor background

#### Scenario: Checking the dark syntax palette
- **WHEN** the dark VB6 syntax palette is applied
- **THEN** every named foreground, including MetadataKeyword, clears 4.5:1 against both dark editor backgrounds

### Requirement: The header SHALL be folded, greyed out and read-only
The header SHALL be shown folded when a code window opens, and SHALL be folded again whenever its fold is
re-created — unless the developer has expanded it in that window, or it is a single line. Its text SHALL be shown in a colour that
marks it as not the developer's to edit, meeting the same contrast requirement as other editor text in every
theme. It SHALL NOT be editable.

The header is the class `VERSION` and `BEGIN … END` block, or the `VERSION` line, object references and
designer block of a form, UserControl or PropertyPage, followed by their leading `Attribute` run.
For a module whose format reports `PrefixCarriesName`, the header SHALL end at the composed prefix:
leading `Attribute` lines typed into its code SHALL remain editable, even while incomplete (#3798).
Member attribute runs SHALL retain their existing read-only behaviour. Refused typing SHALL explain
in the status bar that the text belongs to the IDE and is read-only.

The fold is what keeps the window recognisable to somebody who never saw the header in VB6: a form's code
still starts at the top of what they see. A fold that reopened whenever the document was reformatted or
reloaded would put a designer block of hundreds of lines back in front of them at unpredictable moments.

The fold SHALL NOT depend on any language server, and SHALL be present when none is attached.

A header of a single line SHALL NOT be folded. A fold shows its first line in place of the lines it hides, so on
one line it would hide nothing. A standard module's header, which is its `Attribute VB_Name` line alone, is that
case: it is still shown greyed out, and is still read-only.

A code window opened with no place asked for SHALL put its caret on the first line below the header, where typing is
allowed. VB6's code window had no header, so its View Code put the caret in the code, and a caret left at the top of
the file would refuse the first keystroke and show nothing (#1518). A place asked for, by navigation, a breakpoint or
the procedure list, SHALL still win.

#### Scenario: Opening a form
- **WHEN** a form's code window opens
- **THEN** its designer block and attribute lines are folded into one line, shown greyed out

#### Scenario: Opening a form's code with nowhere asked for
- **WHEN** View Code opens a form's code window
- **THEN** the caret is on the first line below the header, and the first character typed appears there

#### Scenario: Opening a standard module
- **WHEN** the code window of a standard module whose header is its `Attribute VB_Name` line alone opens
- **THEN** that line is shown greyed out and cannot be edited, and is not folded

#### Scenario: Typing or pasting over a selection of the header alone
- **GIVEN** a module with no code yet, or a selection from inside the header to its end
- **WHEN** the developer selects everything and types or pastes
- **THEN** the header is unchanged and the text goes in after it, with the caret at its end

#### Scenario: Typing straight after redoing a deletion
- **WHEN** the developer cuts or deletes a selection, undoes that, redoes it, and then types, pastes, or presses Delete or Backspace
- **THEN** the edit is made where the caret is, as it would be with nothing selected

#### Scenario: Reformatting after expanding the header
- **GIVEN** a developer who has expanded a class's header
- **WHEN** the document is formatted
- **THEN** the header stays expanded

#### Scenario: Reformatting a document whose header is folded
- **WHEN** the document is formatted, or reloaded after an external change
- **THEN** the header is still folded afterwards

### Requirement: Toggle Fold acts on the innermost section at the caret
The code window SHALL offer Toggle Fold on the Edit menu, its context menu and the default Ctrl+M gesture
on Windows and Linux. Toggle Fold SHALL be unbound on macOS, leaving Cmd+M to the system's Minimize.
It SHALL toggle the section with the greatest start offset, then the smallest end offset,
among sections containing the caret or starting on the caret's document row. With no such section it SHALL
do nothing. Before collapsing a section with the caret strictly inside, it SHALL move the caret to the
section's start. A member run collapsed this way SHALL remain collapsed across a reload, as with the margin.
The context-menu command SHALL act at the caret.

#### Scenario: An expanded member run shares its declaration row with a procedure fold
- **WHEN** Toggle Fold is invoked with the caret on that declaration row
- **THEN** the run collapses and the procedure's fold state stays unchanged

#### Scenario: The caret is in the procedure body
- **WHEN** Toggle Fold collapses the procedure containing the caret
- **THEN** the caret moves to the procedure fold's start before its body is hidden

### Requirement: An attribute line that describes a member SHALL be read-only and folded into that member's line
An `Attribute` line describing a procedure, property, or module-level variable or constant SHALL be greyed out,
read-only, and folded — by default — into the end of the line it describes: the procedure's declaration, or the
variable or constant declaration it follows. Such a run SHALL follow the line it describes: deleting that line SHALL delete the
run with it, and a member's own attribute lines SHALL follow that member's rename, whether the IDE or a
language server makes it.

These lines give a member its description, help topic, dispatch id or default-member status. A developer who
edits one by hand breaks what it binds without being told, and VB6's only way to change them was a dialog. A
fold that starts at the end of the line it describes hides them the way VB6 did while keeping them in the
file. Making the run follow its line is what stops an ordinary edit leaving an attribute describing something
that is no longer there — which read-only text would otherwise do, because a deletion is carved around it.

A member attribute line receiving an accepted text entry, paste, Backspace or Delete in the code window
SHALL remain the developer's to finish or delete until the caret and any selection leave that line, or the
document is saved or reloaded (#3819). During that edit the region reader SHALL exclude the line from member
runs, including the runs used to place Enter and Shift+Enter. Leaving the line SHALL invalidate the cached
regions even when the text has not changed. An IDE write SHALL NOT start this tracking, and moving onto an
already read-only attribute line SHALL NOT make it editable. The file's leading run SHALL keep its existing rules.

A multi-line paste at a described declaration's end SHALL keep the final pasted line editable under the
same ownership rule. Breakpoint and bookmark admission SHALL inspect the unblanked member regions, so a
tracked attribute line SHALL refuse a new mark, including through `set_breakpoints` (#3871).

A paste over a selection reaching into read-only text SHALL replace only its editable portions, as typing
and Delete do. Undo and Redo SHALL restore text without starting typed-line ownership; restoring a
half-typed member attribute line after leaving it SHALL keep that line locked. These are HexIDE editing
decisions, not measured VB6 behaviour (#3871).

A Cut over a selection reaching into read-only text SHALL put only the deletable portions on the
clipboard, concatenated in selection order exactly as they stood, and SHALL remove those same portions
(#3892). With no deletable text, Cut SHALL refuse and leave the clipboard unchanged, including a whole-line
Cut on a protected line. Copy SHALL continue to copy the whole selection, including read-only text.
This is a HexIDE editing decision, not measured VB6 behaviour.

A refused Cut, Delete Line, Indent or Outdent over protected text SHALL give the read-only
sentence without Backspace or typing advice (#3899). Automation SHALL still quote the code window's
status-bar message when one was posted. Typing and Backspace SHALL retain their existing advice, with
Backspace's advice limited to Backspace rather than inferred from a selection ending at the caret.
The shared localized sentence SHALL describe the text's read-only status without naming an edit command:
“This text is read-only: only the IDE changes it.” in English (#3923).

An attribute line left describing nothing SHALL be preserved, not removed: it is inert text, and the IDE does
not know what the developer meant by it. A run of attribute lines describes a member when it sits directly
under that member's declaration, with any lines continued into it, and VB6 reads every line of it as that
member's: a run of procedure attributes under a procedure's declaration, whatever member its lines name, since
VB6 gives such a line to the procedure above it; or a run of `VB_Var…` lines under a module-level variable or
constant's declaration, each naming a name that line declares or, where the line declares one name, all naming
one name nothing in the module declares, which is what retyping that name leaves. A run that does not — under a
blank line, a comment or a statement, mixing the two kinds, or a variable attribute under a procedure or naming
a variable declared elsewhere — SHALL NOT be read-only, greyed or folded, because editing it by hand is the
only way to repair it.

When a paste or Insert File replaces a described declaration's whole text and ends at its anchor, the IDE
SHALL keep the run under the first logical line of the replacement that declares a member it can describe:
a procedure for a procedure run, or variables or constants naming every qualifier of a variable run.
Continuation lines SHALL be read together by the member-declaration reader. Text through that declaration
SHALL replace the selection; any remaining text SHALL follow the run. With no remaining text the caret SHALL
end at the pasted declaration's end. If no compatible declaration exists, or the selection starts inside the
declaration, the existing split at the first line break SHALL apply.

This placement rule (#1039) is a HexIDE decision; the exact VB6 paste has not been measured. It settles the
whole-declaration paste question in the archived #273 design record without changing that historical record.

For a file ending in a folded member attribute run without a final line break, Select All SHALL select the
whole buffer while leaving the caret at the declaration's end; Shift+Left SHALL then end the selection one
character before that point. Select-to-document-end from above the run SHALL select only to the declaration's
end. This edge case is retained by decision #1019; the measured VB6-saved files all have a final line break.

A box selection that covers code SHALL NOT write into a member's attribute lines on its way, folded or not, with any key (#8632). That
holds as well while the text just typed leaves no declaration there for them to describe. A paste of several lines SHALL put each of its
lines on a line of code. A box over nothing but attribute lines that describe nothing MAY write into them.

#### Scenario: Typing "Private" over a boxed column of "Public"
- **GIVEN** three variables under each other, two of them with an attribute line folded into their line
- **WHEN** the developer selects "Public" on all three with a box and types "Private"
- **THEN** all three read "Private", and the attribute lines are as they were

#### Scenario: Typing a member attribute one key at a time
- **WHEN** a developer types `Attribute Bar.VB_UserMemId = -4` under Bar's declaration and then types `5`
- **THEN** every key writes, leaving `-45`, and the line can still be finished or deleted
- **AND** once the caret and selection leave the line it becomes read-only if it belongs to the member's run

#### Scenario: Pasting a comment before a replacement declaration
- **WHEN** the developer selects a described declaration's text through its end and pastes a comment followed
  by a compatible declaration
- **THEN** the comment precedes the declaration, its attribute run remains directly below the declaration,
  and one Undo restores the original text

#### Scenario: A procedure with a description
- **WHEN** a module containing a procedure with an `Attribute <Name>.VB_Description` line is opened
- **THEN** the attribute is folded into the end of the procedure's declaration line, and cannot be edited

#### Scenario: Splitting a described declaration's trailing comment
- **WHEN** Enter, Shift+Enter, a paste, Insert File or automation's `type_text` puts a line break before or
  inside a trailing comment on a described declaration
- **THEN** the attribute run SHALL stay directly under the declaration, and the remaining comment text SHALL
  move after the run, with the caret before that moved text
- **AND** Enter SHALL use the declaration's physical line's indent without re-casing or adding a closer
- **AND** an add-in's range edit putting a line break there SHALL be refused as a whole

This settles #1037's option 2: the tail moves as if the folded run were absent. Spaces and tabs alone after
the caret keep the existing rule and stay on the declaration's row. Comment boundaries come from the same
lexer that reads declarations, so an apostrophe inside a string does not qualify. VB6's gesture and save
after it remain unmeasured; this is the editor's placement contract.

#### Scenario: Clearing a module and starting again
- **GIVEN** everything in a code window selected, its protected header included
- **WHEN** the developer deletes or cuts it, and types
- **THEN** the header stays, the caret is below it, and the typing goes in there ([#8291](https://github.com/hexide-io/HexIDE/issues/8291))

#### Scenario: Deleting a described procedure
- **WHEN** the developer selects a procedure including its declaration line and deletes it
- **THEN** its attribute lines go with it, and none is left behind

#### Scenario: An attribute line that describes nothing
- **WHEN** a run of `Attribute` lines sits where VB6 gives it to no member: under a blank line, a comment or a
  statement, or under a declaration its lines do not belong to
- **THEN** it is shown and edited as ordinary text, and the file keeps it

#### Scenario: Cut refused inside an attribute line
- **WHEN** the developer cuts a selection wholly inside a protected member attribute line
- **THEN** the document and clipboard SHALL remain unchanged
- **AND** the refusal SHALL NOT advise deleting text before the caret or the line above the read-only text

### Requirement: Only the IDE SHALL change a read-only region
A read-only region is the file's header, or a run of attribute lines describing a member. A document the IDE
holds read-only as a whole — a form it cannot save faithfully — SHALL NOT thereby make its code lines part of
a read-only region.

No edit the developer makes — by typing, pasting, deleting, replacing, completing, inserting a file, or
running an add-in or automation command — SHALL change a read-only region. The IDE SHALL change such a region
only from its own model: a designer change, a save, a rename, a reload after an external change.

Protecting the text against typing alone is not protection. Most writes into a code window are programmatic —
formatting, rename, replace-all, completion, event stubs, add-ins, automation — and none of them passes
through the typing path. A region that one of them can overwrite is only read-only until somebody formats the
document. And the two kinds of read-only have to stay apart, or a form the IDE cannot reproduce would take no
breakpoint anywhere and match nothing in a search.

Where a server's formatting answer would change a read-only region, the part that would SHALL be discarded and
the rest applied. Where a server's rename would change the header, the rename SHALL be refused as a whole and
the developer told why.

A replacement of a document's whole content SHALL be refused where it would change, add or remove a member's
attribute run other than by moving the run with its member, renaming it with its member, or removing it together
with the member's declaration, and the caller SHALL be told which member. If the header also differs, the
refusal SHALL report the header first and then every member finding, in one reply. A run carried with its member is still
that member's: VB6 gives a procedure's run to the procedure above it whatever its lines name, and the run's lines
follow the member's rename as the requirement above has them do. A run added is not exempt for having been inert
text before, because a replacement cannot tell an orphan it repairs from a run its caller wrote.

An add-in's range edits SHALL also be compared as a complete resulting document and refused together if
that result changes, adds or loses a described member run under the same comparison as a whole replacement.
The refusal SHALL name the members. This includes promoting an orphan, extending a run at its end, mixing a
run into an orphan and inserting a whole new described member. The existing region check SHALL run first;
an edit explicitly reaching into a run remains refused. An empty range edit deleting a declaration's whole
text SHALL widen over its run, as a key deletion does. A set whose widened spans overlap another edit
SHALL be refused without changing the document. Find's Replace and Replace All SHALL likewise widen
empty replacements over the runs of declarations they empty; non-empty replacements SHALL keep those runs.
Formatting SHALL first discard changes to protected lines, then match each remaining whole-line hunk to
its described logical declaration. An empty hunk deleting that entire declaration SHALL remove its attribute
run as well. A hunk deleting only part of a continued declaration SHALL NOT remove the run.

A mark SHALL NOT be set on a line in a read-only region: such a line never executes, and a folded header is
one visible line, so a mark set there would land on a line the developer cannot see.

#### Scenario: An add-in extends a member's run
- **WHEN** an add-in inserts an Attribute line at the start of the line following Total's described run
- **THEN** the entire edit set is refused, naming Total, and the buffer is unchanged

#### Scenario: Formatting a class
- **WHEN** a class is formatted by a server whose answer replaces the whole document
- **THEN** the code is formatted and the header is unchanged

#### Scenario: Formatting deletes a described declaration
- **WHEN** a kept formatting hunk deletes every physical line of a described declaration
- **THEN** its attribute run is removed with it, other kept formatting changes apply, and Undo restores both

#### Scenario: Replacing text that also appears in the header
- **GIVEN** a form with a control named `Command1` and code that refers to it
- **WHEN** the developer replaces every `Command1` with `cmdOK`
- **THEN** the code is changed and the designer block is not

#### Scenario: Renaming a procedure that has a description
- **WHEN** a procedure with an `Attribute` line is renamed
- **THEN** the attribute line names the procedure's new name once the document is saved

#### Scenario: An add-in replaces a document's content
- **WHEN** an add-in replaces a document's content with text whose header differs from the document's
- **THEN** the replacement is refused and the add-in is told why in English

#### Scenario: An add-in replaces a document's content, changing a member's attribute lines
- **WHEN** an add-in replaces a document's content with text that changes, adds or drops a member's attribute
  lines, other than by moving or renaming them with that member or deleting them with its declaration
- **THEN** the replacement is refused and the add-in is told which member in English

#### Scenario: A breakpoint in a form the IDE cannot save faithfully
- **WHEN** the developer sets a breakpoint on a line of code in such a form
- **THEN** it is set, because the document being read-only as a whole is not a read-only region

#### Scenario: A line command cannot write protected text
- **GIVEN** an edit in a procedure body has been undone, leaving Redo available
- **WHEN** Delete Line or whole-line Cut targets a protected attribute line, or Indent or Outdent targets only protected lines
- **THEN** the code window SHALL refuse with its shared read-only message before changing the selection or starting a document update
- **AND** the text, caret, selection, Undo and Redo SHALL remain as they were
- **AND** Redo SHALL still restore the undone body edit
- **AND** deleting a declaration with its attribute run SHALL retain its existing behaviour

### Requirement: Writes to an unsaveable form SHALL be refused
Replace, Replace All, formatting (including on save), Insert File, undo, redo, whole-content replacements and
add-in range edits SHALL refuse before changing text or undo history when a form cannot be saved faithfully.
Refusals SHALL use `Str.CodeEditor.FileNotSaved.Banner`. Automation SHALL refuse even with no code window open.
When the active document is the only document in scope, Replace All SHALL report refusal rather than zero
replacements (#701). With other documents in scope, it SHALL replace in the writable documents and leave
unsaveable forms, including the active form, and their undo histories untouched. Its closing message SHALL
report how many files were left out and why, separately from header or Attribute matches skipped.

#### Scenario: A writer changes only ordinary code in an unsaveable form
- **WHEN** a programmatic writer targets ordinary code outside the protected regions of such a form
- **THEN** the write is refused with the whole-file explanation and the text and undo history are unchanged

#### Scenario: Replace All spans writable and unsaveable files
- **WHEN** project-wide Replace All includes an opened or unopened unsaveable form and a writable module
- **THEN** the module is changed and the form and its undo history are untouched
- **AND** the message counts the omitted form without counting its matches as protected-region skips

#### Scenario: Undo or redo is requested while a form is read-only
- **WHEN** undo or redo is requested with history available on such a form
- **THEN** no history is replayed or removed
- **AND** the history remains available when the form stops being read-only

### Requirement: A designer change SHALL reach the header without becoming a code edit
A committed change in a form's designer — a property, a control added or removed, a move, the menu editor, the
colour palette, the same change made through automation — SHALL be reflected in the header of the form's open
code window. It SHALL NOT be undoable from the code window, SHALL NOT remove or block the code window's undo
of an earlier code edit, SHALL NOT make an earlier code edit undo the wrong text, and SHALL NOT raise the
prompt that editing code during a run raises.

The designer and the code window keep separate undo histories, and the developer expects each to undo what was
done in it, and to keep working afterwards.

The header SHALL be refreshed once per committed change, not per intermediate state of a drag, and the
refresh SHALL take the model as the commit left it rather than a state the designer has not yet written back.

Where a refresh changes how many lines the header occupies, every breakpoint and bookmark below it SHALL move
with the code it was set on, whether or not the document is open in a code window.

#### Scenario: Moving a control with the code window open
- **WHEN** the developer moves a control in the designer
- **THEN** the code window's header shows the new position, and its code is untouched
- **AND** undo in the code window does not undo the move, and still undoes the developer's last code edit

#### Scenario: Adding a control below a breakpoint
- **GIVEN** a breakpoint on a line of a form's code
- **WHEN** a control is added, so the designer block grows
- **THEN** the breakpoint is still on the same statement

#### Scenario: A programmatic header refresh while paused
- **GIVEN** in-box runs shut out the designer as specified in [form-designer](../form-designer/spec.md)
- **WHEN** a designer-header refresh is delivered programmatically while a run is paused
- **THEN** no prompt to reset the run is shown on its account

### Requirement: Lines SHALL be numbered from the top of the file
Every line number the IDE shows or reports for a code window — the line-number margin, the status bar,
breakpoints, bookmarks, the current statement, the Call Stack, the automation surface and the add-in surface —
SHALL count from the first line of the file, header included.

One numbering is the point of holding the whole file. A second, code-relative numbering shown anywhere would
reintroduce exactly the translation this capability exists to remove, and a developer comparing a line number
from one place with another would be wrong by the length of the header.

VB6's compiler is the one exception, and it is not ours to change: it reports a line counted against its own
code view, with every attribute line excluded. That number SHALL be converted where its output is read, and
nowhere else.

#### Scenario: A class with the standard header
- **WHEN** the caret is on the first line of code after a class's header
- **THEN** the status bar shows that line's number counted from the top of the file

#### Scenario: A compile error from VB6
- **WHEN** a build reports an error against one of the project's files
- **THEN** it is shown on the line of that file the developer sees, not on the line the compiler counted

#### Scenario: A compile error around a continued attribute
- **WHEN** VB6 reports a compile error in code containing continued lines
- **THEN** mapping SHALL exclude every physical line of a logical line starting with `Attribute`
- **AND** it SHALL count a physical line starting with `Attribute` when it continues code or a comment

### Requirement: Find SHALL NOT match inside a read-only region
Find, Find Next and Replace SHALL search only text outside read-only regions.
If matches exist only in those regions within the selected scope, Find SHALL explain that the matches are in
read-only text, which only the IDE changes, without naming any format's parts. Replace All SHALL report the
number of matches skipped in those regions beside the number of replacements made, including when none were made.

VB6's Find never searched the header, because the header was not in its code window. A search that now stopped
inside a folded designer block would land the developer on text they cannot change, in a region they cannot
see.

#### Scenario: Searching for a control's name
- **WHEN** the developer searches a form's code for the name of one of its controls
- **THEN** only matches in the code are found

#### Scenario: Search text exists only in protected regions
- **WHEN** Find Next finds no searchable match but the selected scope contains a match in a read-only region
- **THEN** the localized message explains that Find skips read-only text because only the IDE changes it, instead of saying not found

#### Scenario: Replace All leaves protected matches alone
- **WHEN** Replace All encounters matches in the header or procedure Attribute lines within the selected scope
- **THEN** its localized message reports both the replacements made and the matches skipped in read-only text, using the selected search options and naming no format's parts

### Requirement: Event-handler searches SHALL start after the header
Both designer double-click navigation and the Object/Procedure boxes SHALL search for an event handler starting
at the end of the file header. Text in designer properties SHALL NOT intercept navigation or prevent a missing
handler from being generated.

#### Scenario: A caption names an event handler
- **GIVEN** a control whose caption contains `Sub Command1_Click`
- **WHEN** its handler is requested by double-click or by selecting Click in the Procedure box
- **THEN** the caret goes to the existing handler below the header, or a new handler is generated if absent

### Requirement: Event-handler searches match the full declaration name

The Object box, Procedure box and designer double-click SHALL recognize an existing handler only when a `Sub`
declaration's full name matches `<object>_<event>` ignoring case. [VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md#what-the-code-window-counts-as-an-objects-event-procedure-2026-12-03-6297-6284-design-time-ide-sp6) (#6297).

#### Scenario: A longer name or comment resembles a handler
- **GIVEN** the form has `Private Sub Text1_ChangeColour()` or the comment `' Sub Text1_Change is gone`
- **AND** `Text1_Change` has no declaration
- **WHEN** the developer chooses `Text1` in the Object box or double-clicks it in the designer
- **THEN** the code window creates `Private Sub Text1_Change()` and puts the caret on its blank body line

### Requirement: A designer double-click opens the object's first event procedure

A double-click on a form's, UserControl's or PropertyPage's empty face, or on one of its VB-library controls, SHALL open the first
existing handler by event name, ignoring case, and SHALL write the default event's stub only when the object has no handler, as
choosing it in the Object box does. The caret SHALL go to the start of the procedure's first line. A double-click on the caption drawn
in the designer SHALL open nothing. [VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md#where-a-double-click-on-a-form-goes-when-it-has-code-already-2026-12-24-8356-design-time-ide-sp6) (#8356).

#### Scenario: A new form
- **WHEN** the developer double-clicks the face of a form that has no code
- **THEN** its code window opens with a new `Private Sub Form_Load()` and the caret on its blank line

#### Scenario: A form with another event procedure
- **GIVEN** a form whose code has `Form_Unload` and no other event procedure
- **WHEN** the developer double-clicks its face
- **THEN** the caret goes to the first line of `Form_Unload`, nothing is written, and the form isn't marked as changed

### Requirement: The Object box lists designer roots by kind

The Object box SHALL list VB6 designer roots as `Form`, `UserControl`, `PropertyPage` or `MDIForm`,
as [measured in VB6 SP6](https://github.com/hexide-io/HexIDE/issues/5887#issuecomment-7268948373) (#5895).
Stubs for events offered by the root SHALL use that Object box entry as their procedure prefix.

#### Scenario: Choosing a PropertyPage event
- **WHEN** the developer selects `PropertyPage` in the Object box and `SelectionChanged` in the Procedure box
- **THEN** the code window generates `Private Sub PropertyPage_SelectionChanged()` if the handler is absent

### Requirement: The Object box omits Lines and Shapes on forms, UserControls and PropertyPages

The Object box of a `VB.Form`, `VB.UserControl` or `VB.PropertyPage` code window SHALL omit `VB.Line` and `VB.Shape` components,
including array elements and controls inside containers.
Other designer code windows keep listing them until those cases are measured.
[VB6 SP6 form measurements](../../../docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md#what-choosing-an-object-in-the-code-windows-object-box-writes-2026-12-03-6261-design-time-ide-sp6) (#6283).

#### Scenario: A Line is the form's only control
- **WHEN** the developer opens the Object box in the form's code window
- **THEN** it lists `(General)` and `Form` in that order

#### Scenario: A UserControl holds a TextBox, a Line and a Shape
- **GIVEN** a UserControl holding `Text1`, `Line1` and `Shape1`
- **WHEN** the developer opens the Object box in the UserControl's code window
- **THEN** it lists `(General)`, `Text1` and `UserControl` in that order ([VB6 SP6 UserControl measurements](../../../docs/vb6-fidelity-oracle/code-window-boxes-wheel-and-other-roots.md#choosing-an-array-element-with-a-handler-an-activex-control-or-an-object-in-a-usercontrols-or-mdiforms-code-window-2026-12-07-6261-design-time-ide-sp6), #6261)

#### Scenario: A PropertyPage holds a TextBox, a Line and a Shape
- **GIVEN** a PropertyPage holding `Text1`, `Line1` and `Shape1`
- **WHEN** the developer opens the Object box in the PropertyPage's code window
- **THEN** it lists `(General)`, `PropertyPage` and `Text1` in that order ([VB6 SP6 PropertyPage measurements](../../../docs/vb6-fidelity-oracle/a-propertypages-code-window-object-box.md), #6261)

### Requirement: The Object box is sorted on forms and UserControls

The Object box of a `VB.Form` or `VB.UserControl` code window SHALL list `(General)` first and then every other entry,
including the root, sorted by `StringComparer.InvariantCultureIgnoreCase`. A control array SHALL appear once, under
its first element's spelling. Other designer code windows SHALL keep component order until VB6's are measured.
[VB6 SP6 form measurements](../../../docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md#the-object-boxs-order-a-new-stub-after-comments-and-a-designer-double-click-beside-a-longer-name-2026-12-04-6321-6320-6297-design-time-ide-sp6) (#6321).

The shared sort agrees with the single UserControl reading, which is also consistent with listing the root last.
[VB6 SP6 UserControl measurements](../../../docs/vb6-fidelity-oracle/code-window-boxes-wheel-and-other-roots.md#choosing-an-array-element-with-a-handler-an-activex-control-or-an-object-in-a-usercontrols-or-mdiforms-code-window-2026-12-07-6261-design-time-ide-sp6) (#6261).

#### Scenario: Names that ordinal order would put elsewhere
- **GIVEN** a form holding `Text9`, `B2`, `A_1`, `Text10`, `a1` and `AB`, in that order
- **WHEN** the developer opens the Object box in the form's code window
- **THEN** it lists `(General)`, `A_1`, `a1`, `AB`, `B2`, `Form`, `Text10`, `Text9`

### Requirement: An open code window's Object box follows the designer

The Object box SHALL apply its listing rules to the current designer controls while its code window is open.
[VB6 SP6 add and delete measurements](../../../docs/vb6-fidelity-oracle/the-object-box-after-a-control-is-added-or-deleted.md) (#6406).
The refresh SHALL keep the selected object if it is still listed and select `(General)` if it was removed.
It SHALL leave the code text and caret position unchanged.

#### Scenario: Adding a control while the code window is open
- **GIVEN** a form holding `Text1` and `Command1` with its code window open
- **WHEN** the developer adds `Text2` to the form
- **THEN** the same Object box lists `(General)`, `Command1`, `Form`, `Text1`, `Text2`

#### Scenario: Deleting the selected control
- **GIVEN** `Text1` is selected in the Object box
- **WHEN** the developer deletes `Text1` from the designer
- **THEN** `Text1` drops out of the Object box and `(General)` is selected

### Requirement: Choosing an object on a form, UserControl or PropertyPage opens an event procedure

In a `VB.Form`, `VB.UserControl` or `VB.PropertyPage` code window, choosing the root, a VB-library control or a
non-array `MSComctlLib.ListView` in the Object box SHALL open the first existing handler by event name, ignoring case, or
write the designer double-click event's stub if there is no handler. The Procedure box SHALL select that event.
[VB6 SP6 form measurements](../../../docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md#what-choosing-an-object-in-the-code-windows-object-box-writes-2026-12-03-6261-design-time-ide-sp6),
[array and UserControl measurements](../../../docs/vb6-fidelity-oracle/code-window-boxes-wheel-and-other-roots.md#choosing-an-array-element-with-a-handler-an-activex-control-or-an-object-in-a-usercontrols-or-mdiforms-code-window-2026-12-07-6261-design-time-ide-sp6)
and [PropertyPage measurements](../../../docs/vb6-fidelity-oracle/a-propertypages-code-window-object-box.md) (#6261).
A menu SHALL offer `Click` as its only event, so the Object box opens or writes its handler too ([VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md#what-the-code-window-counts-as-an-objects-event-procedure-2026-12-03-6297-6284-design-time-ide-sp6), #6284).
The ListView SHALL offer all 24 measured events in alphabetical order and write their measured parameters.
The stubs for `ItemClick`, `ItemCheck` and `ColumnClick` SHALL pass their argument `ByVal`, as VB6's do (#6457).
[VB6 SP6 ListView measurements](../../../docs/vb6-fidelity-oracle/a-listviews-procedure-box-and-the-procedures-it-writes.md) (#6261).

#### Scenario: A Frame has no handler
- **WHEN** the developer selects `Frame1` in the Object box
- **THEN** the code window writes `Private Sub Frame1_DragDrop(Source As Control, X As Single, Y As Single)` with an empty body
- **AND** the Procedure box shows `DragDrop` and the caret is on the blank body line

#### Scenario: A TextBox has multiple handlers
- **GIVEN** `Text1_KeyUp`, `Text1_Change` and `Text1_KeyDown` in that order in the file
- **WHEN** the developer selects `Text1` in the Object box
- **THEN** the Procedure box shows `Change`, the caret is at the end of the `Text1_Change` declaration line, and the text is unchanged

#### Scenario: A control array has an existing handler
- **GIVEN** `Command1(0)` and `Command1(1)` with an existing `Command1_Click(Index As Integer)` handler
- **WHEN** the developer chooses `Command1` in the Object box
- **THEN** the Procedure box shows `Click`, the caret is at the end of the handler's declaration line, and the text is unchanged

#### Scenario: A UserControl root has no handler
- **WHEN** the developer chooses `UserControl` in the Object box of its code window
- **THEN** the code window writes `Private Sub UserControl_Initialize()` with an empty body
- **AND** the Procedure box shows `Initialize` and the caret is on the blank body line

#### Scenario: A PropertyPage root has no handler
- **WHEN** the developer chooses `PropertyPage` in the Object box of its code window
- **THEN** the code window writes `Private Sub PropertyPage_SelectionChanged()` with an empty body
- **AND** the Procedure box shows `SelectionChanged` and the caret is on the blank body line

#### Scenario: A ListView has no handler
- **WHEN** the developer selects `ListView1` in the Object box or double-clicks it in the designer
- **THEN** the Procedure box shows `BeforeLabelEdit` and the code window writes `Private Sub ListView1_BeforeLabelEdit(Cancel As Integer)` with an empty body

#### Scenario: A ListView event passes its argument ByVal
- **WHEN** the developer chooses `ItemClick` in the Procedure box with `ListView1` selected
- **THEN** the code window writes `Private Sub ListView1_ItemClick(ByVal Item As MSComctlLib.ListItem)` with an empty body

#### Scenario: A menu has no handler
- **WHEN** the developer selects `mnuFile` in the Object box
- **THEN** the Procedure box shows `Click` and the code window writes `Private Sub mnuFile_Click()` with an empty body

#### Scenario: A menu array element needs a Click handler
- **WHEN** the developer chooses `Click` for `mnuItem` with `Index = 0`
- **THEN** the code window writes `Private Sub mnuItem_Click(Index As Integer)` as measured in [#6284](https://github.com/hexide-io/HexIDE/issues/6284)

#### Scenario: A choice outside automatic event navigation (#6261)
- **WHEN** the developer selects an object with no declared events, an ActiveX control other than a non-array ListView,
  or a control in an MDIForm code window
- **THEN** the code window leaves the text and caret alone

### Requirement: Down opens a closed Object or Procedure box

When the code window's Object or Procedure box has focus and its list is closed, unmodified Down SHALL open
the list without changing the choice. Unmodified Up SHALL leave the list closed and preserve the choice.
[VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md#down-and-up-in-the-code-windows-closed-object-and-procedure-boxes-2026-12-03-6298-design-time-ide-sp6) (#6298).

#### Scenario: Moving through the open list
- **WHEN** the developer uses the arrow keys in the open list
- **THEN** the highlight moves and the code stays as it was
- **AND** Enter or clicking an item commits a choice, while Escape closes the list and preserves the original choice

#### Scenario: Turning the mouse wheel over a closed box
- **WHEN** the developer turns the mouse wheel up or down over the closed Object or Procedure box
- **THEN** both choices and the code stay as they were, whether the box has focus or not. [VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/code-window-boxes-wheel-and-other-roots.md#the-mouse-wheel-over-the-code-windows-object-and-procedure-boxes-2026-12-07-6298-design-time-ide-sp6) (#6298).

### Requirement: A form's Procedure box lists its events as VB6 does

With `Form` chosen in a `VB.Form` code window's Object box, the Procedure box SHALL list the form's 31 events in
alphabetical order, from `Activate` to `Unload`, and choosing one SHALL write the procedure with the parameters
VB6 writes. [VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/a-forms-procedure-box.md#a-forms-procedure-box-its-events-in-order-and-the-procedure-each-writes-2026-12-04-6341-design-time-ide-sp6) (#6341). Other designer roots
SHALL keep their lists until VB6's are measured.

#### Scenario: Choosing QueryUnload
- **WHEN** the developer chooses `QueryUnload` for `Form` in the Procedure box
- **THEN** the code window writes `Private Sub Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)` with an empty body

#### Scenario: The caret in Form_Unload
- **WHEN** the caret is in the body of `Form_Unload`
- **THEN** the boxes show `Form` and `Unload`

### Requirement: A new event procedure goes where VB6 puts it

When the Object box, the Procedure box or a designer double-click writes an event procedure, the code window SHALL
insert it above the first event procedure, in file order, whose whole name sorts after the new one's, starting
at any comment lines directly above that procedure, followed by one empty line. An event procedure is a `Sub`
declaration named `<object>_<event>` for an Object box entry and one of its events; other procedures SHALL NOT
count. With none, the code window SHALL append the procedure, with no empty line after a trailing comment line.
[VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md#where-a-new-event-procedure-goes-2026-12-04-6320-design-time-ide-sp6) (#6320). Add Procedure SHALL keep appending,
being unmeasured.

#### Scenario: A comment over the procedure that sorts after
- **GIVEN** `Text1_Click`, then the comment line `' about KeyUp` directly above `Text1_KeyUp`
- **WHEN** the developer chooses `KeyDown` for `Text1` in the Procedure box
- **THEN** `Private Sub Text1_KeyDown(KeyCode As Integer, Shift As Integer)` is written between `Text1_Click` and the comment

#### Scenario: A procedure of no object is passed over
- **GIVEN** `Zed()`, then `Text1_KeyUp`
- **WHEN** the developer chooses `Change` for `Text1` in the Procedure box
- **THEN** `Text1_Change` is written between `Zed` and `Text1_KeyUp`

### Requirement: New event handlers SHALL keep the caret in their body
Selecting an event without a handler in the Procedure box SHALL generate its stub and place the caret on the
blank line inside it. A diagnostics or document-symbol refresh SHALL NOT navigate the caret out of that body.

#### Scenario: Typing after a new handler's diagnostics arrive
- **WHEN** the developer selects an event with no handler and the language server publishes diagnostics
- **THEN** typing lands on the blank body line between the declaration and `End Sub`

### Requirement: Rebuilding the Procedure box SHALL preserve the caret
A document-symbol refresh SHALL reconcile the Object and Procedure selections to the caret and
SHALL NOT navigate the caret while updating those selections. Choosing a procedure in the box SHALL still navigate.

#### Scenario: Symbols arrive while the developer is typing
- **GIVEN** `(Declarations)` or a named procedure is selected under `(General)` and the caret is in a procedure body
- **WHEN** diagnostics cause the document symbols and Procedure list to refresh
- **THEN** the procedure containing the caret is selected and the caret and document text are unchanged

### Requirement: Object and Procedure boxes follow the caret

With document symbols available, both boxes SHALL follow the caret's innermost procedure range, without
navigating, requesting focus or generating stubs. Selections and blank/comment ownership SHALL match the
[VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/the-object-and-procedure-boxes-follow-the-caret.md) (#936).

#### Scenario: The caret in the declarations
- **WHEN** the caret is on a declarations-section line that is not blank or a comment
- **THEN** the boxes show `(General)` / `(Declarations)`

#### Scenario: Blank lines and comments before a procedure
- **WHEN** the caret is on a blank line or comment, with only blank lines and comments between it and the next procedure
- **THEN** that following procedure is selected

#### Scenario: Mapping a procedure to its listed entries
- **GIVEN** a procedure whose name matches an object and one of its declared events
- **WHEN** the caret enters that procedure
- **THEN** its object and event are selected, matching the longest object name
- **AND** other procedures select `(General)` and their listed entry, including accessor labels

#### Scenario: Unmeasured trailing lines
- **WHEN** the caret moves after the last procedure
- **THEN** existing selection behaviour is retained pending measurement

#### Scenario: Moving away and choosing an earlier handler
- **GIVEN** the caret is in `Command1_Click` and the boxes show `Command1` / `Click`
- **WHEN** the caret moves into general procedure `Foo`
- **THEN** the boxes show `(General)` / `Foo` without moving the caret or changing the text
- **AND** choosing `Command1` / `Click` navigates back to the existing handler

#### Scenario: A stub the server hasn't reported yet
- **GIVEN** `Text1_KeyUp` in the code, and the server's symbols from before the next edit
- **WHEN** choosing `Text1` / `Change`, or a designer double-click on `Text1`, writes `Text1_Change` above `Text1_KeyUp`
- **THEN** the boxes show `Text1` / `Change`, not the handler the server's previous symbols place at the caret ([#6468](https://github.com/hexide-io/HexIDE/issues/6468))
- **AND** they follow the caret again once the server's symbols include the stub
- **AND** choosing an event whose stub lands on lines those symbols give another object's handler neither throws nor
  shows that object

### Requirement: Procedure entries distinguish property accessors

Under General, the Procedure box SHALL display Property symbols with case-insensitive `Property Get`,
`Property Let` or `Property Set` detail as `Name [PropertyGet]`, `Name [PropertyLet]` or
`Name [PropertySet]`. When no such detail exists, the bundled server's ` (Get)`, ` (Let)` and
` (Set)` suffixes SHALL yield the same text. Other symbols and unrecognised details SHALL retain the
symbol name. The list SHALL begin with Declarations, then sort by base name ignoring case and by
Get, Let, Set. Object event lists SHALL retain their existing order. Each displayed entry SHALL map
to its symbol, retaining the first symbol for duplicate display text.

#### Scenario: RDCore reports three identically named accessors
- **GIVEN** three Property symbols named Value with distinct accessor details and selection ranges
- **WHEN** the developer chooses `Value [PropertyLet]`
- **THEN** the caret navigates to the Let's selection line
- **AND** a symbol refresh preserves that accessor's selection without navigating

### Requirement: Delete SHALL work without a selection
The code window's Delete command SHALL delete the selection when one exists, and otherwise use the text area's
forward deletion. Both the Delete key and the menu command SHALL arm the existing reset prompt when a run is active.

#### Scenario: Deleting inside code with nothing selected
- **WHEN** the developer presses Delete with the caret inside editable code and no selection
- **THEN** the next character is removed
- **AND** if a run is active, the reset prompt is shown and answering No restores the edit

### Requirement: Find SHALL wrap after searching other open documents
Under All Open Documents, Find SHALL search the active document in the chosen direction without wrapping,
then the other open documents, and only then take the active document's matches on the far side of the
search start, as the requirement on Selected Text and multi-document searches says.

#### Scenario: Find Up from the start of the active document
- **WHEN** the caret is at offset 0 and both the active document and another open document contain the search text
- **AND** the developer uses plain-text Find Up under All Open Documents
- **THEN** the last match in the other document is selected before any match in the active document

### Requirement: Code writers SHALL follow the document's line ending

Enter (including indentation and auto-close), Insert File, automation's document-mode `type_text`,
procedure and event-stub insertion, and whole-content replacement SHALL write new line breaks in the
current document's line ending. Whole replacements SHALL follow the same rule with or without a code
window open. A document containing CRLF SHALL supply CRLF; otherwise an existing LF or lone CR SHALL
supply its terminator. A document without a line break SHALL fall back to CRLF. Saving SHALL preserve the
buffer's existing code line endings (#530). The VB6 designer reader normalizes code to CRLF at load, as specified in
[serialization-round-trip](../serialization-round-trip/spec.md) ([#6858](https://github.com/hexide-io/HexIDE/issues/6858)).

#### Scenario: A client sends LF text for a CRLF file
- **WHEN** an add-in, automation or AI Chat replaces a CRLF document's content with LF text
- **THEN** the accepted replacement's line breaks are CRLF, and the document's own header is retained

#### Scenario: An LF file is edited
- **WHEN** Enter, Insert File or automation inserts a line break in an all-LF document
- **THEN** the new line breaks are LF

#### Scenario: No line ending exists yet
- **WHEN** a writer introduces line breaks into an empty or single-line buffer
- **THEN** it writes CRLF on every host

### Requirement: Insert toggles overtype with immediate status feedback
The code window SHALL toggle between insert and overtype mode when Insert is pressed.
The status bar SHALL reflect the new mode immediately, without requiring the caret to move.

#### Scenario: Toggle overtype and return to insert
- **WHEN** the developer presses Insert in a focused code window
- **THEN** overtype mode is enabled and the status bar displays the localized overtype label
- **WHEN** the developer presses Insert again
- **THEN** insert mode is restored and the status bar displays the localized insert label

### Requirement: Language-server document outline

The IDE SHALL offer a docked Outline window from the View menu for the active code or carried-file
editor. It SHALL render the document symbols supplied by that document's language server with their
hierarchy intact, accepting flat replies as top-level nodes. It SHALL request updated symbols after
edits without requiring a diagnostics notification. It SHALL discard replies superseded by a newer
request or buffer contents. Symbol detail SHALL appear after the name in an existing secondary
foreground when present, without changing the node name or document order. Its automation name
SHALL be the name followed by a comma, a space and the detail, or just the name without detail.

#### Scenario: Accessor detail in the outline
- **WHEN** a Property symbol named Value has detail `Property Let`
- **THEN** its node retains the name Value and shows Property Let beside it
- **AND** its automation name is `Value, Property Let`

#### Scenario: Refresh without a notification loop

- **WHEN** opening diagnostics trigger a symbol refresh for an unchanged buffer
- **THEN** the refresh SHALL send no `didChange` and SHALL populate the procedure list and Outline tree
- **AND** the symbol update SHALL cancel the Outline's pending refresh
- **WHEN** a refresh follows an unsent edit
- **THEN** the edit SHALL be sent once before the symbol request
- **AND** subsequent refreshes without further edits SHALL send no `didChange`

#### Scenario: Browse and filter the active document

- **WHEN** the user opens View → Outline
- **THEN** the active document's symbols appear as a tree
- **AND** selecting a kind retains matching symbols and the ancestors needed to reach them
- **AND** selecting All kinds restores the whole tree

#### Scenario: Follow and navigate

- **WHEN** the caret moves inside a symbol's range
- **THEN** the outline selects the innermost containing symbol without moving the caret
- **WHEN** the user clicks a node or presses Enter on it
- **THEN** a Property symbol resolving to a form's control SHALL open or activate that form's designer with the control selected, without moving the code caret
- **AND** control names SHALL match without regard to case; a control array SHALL select the element with the lowest Index
- **AND** any other symbol with an empty range SHALL do nothing
- **AND** every other symbol SHALL navigate to the start of its selection range

#### Scenario: Change the active document

- **WHEN** the active editor changes
- **THEN** the outline shows the new editor's symbols and stops following the previous editor
- **AND** a document without outline support clears the tree

### Requirement: The completion list never changes a word the person didn't choose to change

With the completion list open, Home and End SHALL close it and move the caret as they do without it, with Shift and Ctrl too, as VB6's
code window does ([measured](../../../docs/vb6-fidelity-oracle/list-members-and-complete-word-enter-tab-and-space.md#home-end-and-the-page-keys-in-vb6s-list-2026-12-24-8290-design-time-ide-sp6)).
Enter and Space SHALL put in an item only where one is selected. In a list that typing a letter opened, Tab SHALL put in the outlined item, and
SHALL leave the word alone where it matches nothing in the list (#8290).

A list that typing a letter opened SHALL close as soon as the word at the caret is an item that would change nothing, and SHALL NOT open beside such a word, so that
the arrows and Enter are the caret's again, as they are in VB6, which opens no list beside a bare word
([measured](../../../docs/vb6-fidelity-oracle/the-completion-list-when-it-opens-and-what-each-key-does.md), #8317). An item that writes more than its name, such as a
snippet with fields or an import, does change something. A list opened by a dot, by another of the server's trigger characters or by Complete Word SHALL stay, as VB6's does after
a dot, and there Down followed by Enter takes the next item. Enter alone SHALL leave a finished word as it is and start a new line. Shift+Enter SHALL do what Enter does.
Whether a word is finished goes by the items: beside a name that the language server doesn't know, a list with a longer one stays open, and Down goes into it.

A list SHALL go on only with what's typed. A paste, a drop or an undo SHALL close it. An open list SHALL take Esc for itself, so a snippet being filled in and the
parameter info stay. A click or a tap on an item SHALL take that item, and a press on the list's scroll bar SHALL take none.

While no item is selected, the list SHALL draw a dotted outline around the item that Tab and the first arrow take, as VB6's does (#9086).

Esc, and any move of the caret out of the word, SHALL also stop a list that's still on its way.

A list that typing a letter opened SHALL stay shut, and SHALL close, where no item in it fits the word at the caret. In the code window an item fits when it begins
with the word, whatever the case, and in a carried file when it has the word's letters in that order, and there Tab SHALL take the first that fits. Where the item's own
range begins before the word, as at a CSS name with a hyphen, all that it covers up to the word's end counts as the word. A letter SHALL open no list where the language's
`LanguageEditing.NewNames` helper says that the word is a name being made up. For the VB family that's after `Dim`, `Static`, `Const`, `Global`, `Private`, `Public`,
`Friend`, `WithEvents`, `Sub`, `Function`, `Property Get`, `Let` and `Set`, `Type`, `Enum` and `Event`, after a comma among variables, for a parameter, and at the start
of a line between `Type` or `Enum` and its `End`, except where the item that Tab would take is a keyword that may stand there, such as `Sub` for `Su` after `Private` (#8707). Complete Word SHALL open the list or complete the word in all of these places, as VB6's
does.

#### Scenario: Going on after a finished word
- **GIVEN** `Exit Sub` typed, in a list that has `Sub` and `Then`
- **WHEN** Down and then Enter are pressed
- **THEN** the line still reads `Exit Sub`, and the new line starts at the line below

#### Scenario: A paste beside an open list
- **GIVEN** `Me.` typed, with its list open
- **WHEN** `Label1.Caption` is pasted and Enter is pressed
- **THEN** the line reads `Me.Label1.Caption`, and a new line starts

#### Scenario: Esc before the list has opened
- **GIVEN** a letter typed, and a language server that hasn't answered yet
- **WHEN** Esc is pressed and the answer comes
- **THEN** no list opens

#### Scenario: Making up a name
- **WHEN** `Private Sub Neues` or `Dim ab` is typed in a form's code window
- **THEN** no list opens beside the name
- **AND** Ctrl+Space there completes it to the one item that begins with it, or opens the list

#### Scenario: Finishing a line with End and Enter
- **GIVEN** `n` typed inside the brackets of `x = Abs()`, with the list open
- **WHEN** End and then Enter are pressed
- **THEN** the line reads `x = Abs(n)` and a new line starts below it

#### Scenario: A name the list doesn't know
- **WHEN** a word that matches nothing in the list is typed, and Tab, Space, Enter, `(`, `.` or `,` follows
- **THEN** the word stays as typed

### Requirement: Formatting and auto-close use the configured indentation

Document formatting, including format-on-save, SHALL send the editor's configured Tab Width as
`FormattingOptions.tabSize` and SHALL set `insertSpaces` to true, matching the editor's conversion of
tabs to spaces. Auto-close SHALL indent the inserted body by that Tab Width in spaces and leave the
closer at the opener's indentation (#2669).

#### Scenario: Formatting with a two-space tab width
- **WHEN** the editor requests formatting with Tab Width set to 2
- **THEN** the request carries `tabSize: 2` and `insertSpaces: true`

#### Scenario: Save in a new profile
- **WHEN** a form or module is saved and no settings file or profile has turned Format on Save on
- **THEN** the editor requests no formatting, and the save changes only the lines that were edited, as VB6's does (#8260)

#### Scenario: Save with Format on Save turned on
- **WHEN** the settings file or the active profile has `formatOnSave` true, and the settings file doesn't have it false
- **THEN** the save waits for formatting and applies it first

#### Scenario: Auto-close with a configured tab width
- **WHEN** Enter inserts a block closer with Tab Width set to 2 or 8
- **THEN** the body is respectively 2 or 8 spaces deeper than the opener
- **AND** the closer retains the opener's indentation

### Requirement: Auto-close preserves existing block closers

Enter at the end of a block opener SHALL insert a closer only when the block has no matching
closer ahead (#471). The syntactic scan SHALL count nested openers of the same kind, accept
closer keyword prefixes such as `Next i`, `Loop While x` and `End If ' comment`, and stop at
an enclosing procedure boundary. A module-level `#If` SHALL be allowed to enclose procedures.
Body statements and comments SHALL NOT hide an existing closer.

A closer ahead that is indented less than the opener, and that a block around it needs, SHALL count as that block's (#8408).

#### Scenario: Add a line to an existing procedure
- **WHEN** Enter is pressed at the end of `Sub Foo()` above a body and `End Sub`
- **THEN** a line break is inserted without a second `End Sub`
- **AND** one undo restores the original text

#### Scenario: A nested block is closed but its parent is not
- **WHEN** Enter is pressed at an opener whose only following closer belongs to a nested block
- **THEN** auto-close inserts the parent's missing closer

#### Scenario: A block typed inside one of its kind
- **WHEN** `If b Then` is typed inside an `If a Then` that has its `End If`
- **THEN** it gets an `End If` of its own, and its body is indented under it

### Requirement: A closing line typed by hand SHALL take the place of the one that was added

VB6 closes only a procedure, so somebody who knows it types `End If` and `Next` themselves (#8408). On Enter after a closing
line, where the next line is the one auto-close added for the same block, the typed one SHALL stay and the added one SHALL go.
The typed line SHALL take its indentation, and the caret SHALL go to a new line below at that indentation. It SHALL be one undo
step. A closing line that was there before, that belongs to another block or that has been changed since SHALL stay.

#### Scenario: Typing End If and Next i
- **WHEN** a `For` with an `If` in it is typed with its own `End If` and `Next i`
- **THEN** each is there once, at its opener's indentation, and `Next i` keeps its variable

#### Scenario: Next closes two loops
- **WHEN** `Next j, i` is typed in the inner of two loops
- **THEN** both added `Next` lines go

### Requirement: Indentation guides

The code window SHALL draw vertical guides at each complete indentation level, using the configured tab width and tab stops. The innermost indentation block containing the caret SHALL use the active-guide theme colour; other guides SHALL use the normal-guide theme colour. Blank lines SHALL continue indentation shared by the surrounding nonblank lines. Options → Editor → General SHALL offer a persisted Show indent guides toggle, enabled by default.

#### Scenario: Nested indentation
- **WHEN** the caret enters a nested indented block
- **THEN** that block's guide is emphasised throughout its contiguous indentation run
- **AND** equally indented blocks elsewhere retain the normal guide colour

#### Scenario: Guides disabled
- **WHEN** Show indent guides is turned off and options are applied
- **THEN** open code windows stop drawing guides
- **AND** the preference survives restarting the IDE

### Requirement: Parentheses coloured by nesting depth
The VB6 code editor SHALL colour matching parentheses with the same theme-defined foreground, cycling
through the `BracketDepth1`, `BracketDepth2` and `BracketDepth3` theme palette entries by nesting depth. It SHALL mark unmatched parentheses with a separate theme
foreground (`BracketUnmatched`), ignore parentheses inside lexer string and comment tokens, and offer a persisted Editor → General
option to disable this colouring. Existing editors SHALL repaint when the text, palette or option changes.

#### Scenario: Nested pairs and an unmatched parenthesis
- **WHEN** the editor displays `(()) )`
- **THEN** the outer pair uses the first palette entry and the inner pair uses the second
- **AND** the final closing parenthesis uses the unmatched foreground

#### Scenario: Colouring disabled
- **WHEN** the user disables the nesting-depth option
- **THEN** parentheses retain ordinary syntax colouring, including unmatched parentheses

### Requirement: Recent edit locations
The IDE SHALL provide a Recent Edits panel from the View menu, listing edited code locations newest first
with the module, 1-based line and a text preview. Selecting a row SHALL navigate to that document and line
without recording another edit. The list SHALL be session-only and contain at most 50 entries.

An edit in the same document within 10 lines of the newest entry SHALL replace that entry; an edit further
away or in another document SHALL add an entry. Locations SHALL follow inserted or removed text above
them. Removing a whole tracked line SHALL drop its entry. Closing and reopening a code tab SHALL retain
its entries; removing its document from the project or unloading the project SHALL drop them.

#### Scenario: Nearby and distant edits
- **WHEN** a developer edits a line 9 or 10 lines from the newest entry in the same document
- **THEN** that entry is replaced by the new location
- **WHEN** the distance is 11 lines, or the edit is in another document
- **THEN** a new entry is added, evicting the oldest if the list exceeds 50

#### Scenario: Returning to moved text after closing a tab
- **WHEN** lines are inserted above a recorded location and its code tab is closed and reopened
- **THEN** the row retains the moved line number and preview
- **AND** selecting it opens that document at the moved line without adding an entry

### Requirement: Paste as Comment
The code window SHALL offer Paste as Comment in the Edit menu and expose `PasteAsCommentCommand`
for keymap bindings. It SHALL replace the selection with the clipboard's lines, each prefixed with an
apostrophe, continuing subsequent lines at the insertion line's leading indentation. The paste SHALL
be one undo step and use the document's newline convention. Empty or unavailable clipboard text SHALL
leave the document unchanged.

When text remains on the line after a non-rectangular selection or caret, the paste SHALL end with a
line break and the insertion line's leading indentation, keeping that text uncommented on its own line.

#### Scenario: Keeping a snippet without compiling it
- **WHEN** the developer pastes two clipboard lines as comments at an indented caret
- **THEN** each inserted line begins with an apostrophe at that indentation
- **AND** Undo restores the previous text in one step

#### Scenario: Pasting before existing code
- **WHEN** the developer pastes as comments with the caret before existing code on the same line
- **THEN** a line break separates the last pasted comment from the existing code
- **AND** the existing code remains uncommented at the insertion line's indentation
- **AND** Undo restores the previous text in one step
### Requirement: Find scopes SHALL include project members and live buffers
Find SHALL default to Current Project and offer Current Procedure, Current Module, Selected Text and
All Open Documents. It SHALL additionally offer All Projects when a project group is loaded.
Current Project SHALL target the active document's owning project (code, designer or carried file),
then the Project Explorer selection, then the startup project, and SHALL display that project's name.
Project scopes SHALL prefer open editors' live buffers over stored code, without flushing editors.
Closed members SHALL be searched without opening non-matching files; selecting a hit SHALL open its
editor and select the matching text. Forms, modules and carried files SHALL participate.

#### Scenario: Unsaved edits are searchable
- **WHEN** a term is added to or removed from an open module without saving
- **AND** Find searches that project
- **THEN** the results reflect the live buffer, and the module's stored code is unchanged

#### Scenario: A group contains several projects
- **WHEN** a code window or designer in a non-startup project is active
- **THEN** Current Project names and searches that document's project
- **AND** All Projects searches every loaded project

### Requirement: Code-window selections SHALL stay in step with the view-model
Keyboard and mouse selections SHALL update the code-window view-model's selection start and length,
including when cleared, for Selected Text searches and the add-in selection API. View-model selections
SHALL still select text in the editor. Neither direction SHALL re-enter the other.

#### Scenario: A developer selects code
- **WHEN** the developer selects text in the code window
- **THEN** the view-model and add-in API report that span
- **AND** Selected Text Find searches within that span

### Requirement: Structural and selection scopes SHALL restrict every search and replacement
Current Procedure and Current Module SHALL use containing procedure or module ranges reported by the
active document's language server, including nested symbols, and SHALL fall back to Current Document
when no containing range is reported. Selected Text SHALL preserve the original selected span across
Find selections and track edits to its boundaries. These limits SHALL apply to Find, Replace and
Replace All, including plain text, patterns, either direction and wrapping.

#### Scenario: A foreign language server reports a procedure
- **WHEN** the active carried file's server reports a procedure containing the caret
- **AND** Current Procedure is selected
- **THEN** Find and replacement are confined to that procedure

#### Scenario: Find selects a match inside Selected Text
- **WHEN** Find selects one match inside the original selected text
- **THEN** the next search still covers the original span rather than only that match

### Requirement: A new selection SHALL become the Selected Text span
Under Selected Text, a non-empty selection that is not the match the search last selected SHALL become
the span that the next Find, Replace or Replace All searches, whether the dialog stayed open or was
reopened. An empty selection SHALL keep the current span.

#### Scenario: The developer selects a new span inside the editor
- **GIVEN** Selected Text has searched an earlier selection
- **WHEN** the developer selects a different non-empty span and uses Find or Replace in the open or reopened dialog
- **THEN** the operation searches within the new span ([#6199](https://github.com/hexide-io/HexIDE/issues/6199))

### Requirement: Module and procedure searches SHALL ask before wrapping
In Current Module and Current Procedure, Find Next and Replace SHALL remember the caret at the first
press as the search start. Before wrapping, a press with no further match SHALL ask whether to continue
from the beginning (Down) or end (Up), using Yes/No and the Question icon with the IDE's display name.
No SHALL preserve the selection and search start. Yes SHALL wrap, accepting matches starting before
that point Down or ending after it Up. Once those matches are exhausted, Find SHALL report
"The specified region has been searched." with OK and the Warning icon, then end the search. If there
are no searchable matches anywhere in scope, Find SHALL report "Search text is not found" with OK,
the Warning icon and the IDE's display name, or give the read-only-text message when only read-only
text matches. Plain and pattern searches SHALL obey the same wrap rules.

F3, the dialog's Find Next, Replace and caret movement SHALL retain the search start. Opening Find or
Replace, changing Find What, direction, scope or any search check box, or pressing in another document
SHALL start a new search. Completion SHALL also end the search so the next press starts anew.
These rules are measured in [#5307](https://github.com/hexide-io/HexIDE/issues/5307). The
[Find Next oracle](../../../docs/vb6-fidelity-oracle/find-next-where-the-next-search-starts.md) also
records the Selected Text and Current Project sequences covered by the requirement below.

#### Scenario: Continuing from the beginning
- **GIVEN** a Down module search started at the second `ab` in `abab`
- **WHEN** the next press reaches the end and the developer answers Yes
- **THEN** the first `ab` is selected
- **AND** the following press reports that the specified region has been searched

#### Scenario: Declining to wrap
- **WHEN** the developer answers No to the wrap prompt
- **THEN** the selection and original search start remain unchanged
- **AND** another press at the same place asks again

### Requirement: Replace All in a module or procedure SHALL ask before wrapping
In Current Module and Current Procedure, Replace All SHALL replace from the caret, or from past a
selection, to the scope edge, then ask Find Next's Yes/No prompt, even when nothing matches. Yes SHALL
replace matches starting before (Down) or ending after (Up) the original start. No SHALL keep the first
pass, and with nothing replaced SHALL give no message. Both passes SHALL form one undo step, and
Replace All SHALL end the search.

#### Scenario: Replace All continues from the beginning
- **GIVEN** a Down Replace All for `ab` with `X` begins at the second `ab` in `abab`
- **WHEN** the developer answers Yes to the wrap prompt
- **THEN** the text becomes `XX`
- **AND** Replace reports "The specified region has been searched. 2 replacements were made."

#### Scenario: Replace All declines to continue from the beginning
- **GIVEN** a Down Replace All for `ab` with `X` begins at the second `ab` in `abab`
- **WHEN** the developer answers No to the wrap prompt
- **THEN** the text becomes `abX`
- **AND** Replace reports "The specified region has been searched. 1 replacement was made."

#### Scenario: Replace All asks after replacing from the start of the module
- **GIVEN** a Down Replace All for `ab` with `X` begins at the module's start and finds `abab`
- **WHEN** the developer answers No to the wrap prompt
- **THEN** the text becomes `XX`
- **AND** Replace reports "The specified region has been searched. 2 replacements were made."

#### Scenario: Replace All leaves a selected match for the wrap
- **GIVEN** the second `ab` in `abab` is selected, with the caret at either end
- **WHEN** a Down Replace All asks to continue and the developer answers No
- **THEN** the text stays `abab` and no message follows

#### Scenario: Replace All finds nothing in scope
- **WHEN** the scope contains no writable match
- **THEN** Replace All still asks to continue
- **AND** Yes gives "Search text is not found" with OK, the Warning icon and the IDE's display name,
  or the read-only-text message when only read-only text matches
- **AND** No gives no message

#### Scenario: Replace All reports the result
- **WHEN** Replace All makes one or more replacements
- **THEN** it reports the total with singular wording for one and plural wording for multiple
- **AND** it uses the IDE's display name as the title, with OK and the Information icon
- **AND** it retains the existing skipped-count message when matches were left in read-only text

The measured module results are recorded in the
[Find Next oracle](../../../docs/vb6-fidelity-oracle/find-next-where-the-next-search-starts.md#replace),
rows R1 to R8 and B1 to B7.

### Requirement: Selected Text and multi-document searches SHALL stop where they began without asking
Selected Text SHALL search once from the selection's start (Down) or end (Up), regardless of the
caret. In Current Project, All Open Documents and All Projects, Find SHALL search from the caret,
then visit each other document once in scope order (Down) or reverse order (Up), wrapping as needed.
It SHALL finish with matches in the starting document that start before (Down) or end after (Up) the
initial caret. These scopes SHALL complete without a wrap prompt.

#### Scenario: A project search ends where it began
- **GIVEN** Module1, Module2 and Module3, where Module1 and Module2 each hold one `ab`, and a Down search starts in Module3 at the second `ab` of `abab`
- **WHEN** Find Next is pressed four times
- **THEN** it selects Module3's second `ab`, Module1's, Module2's, then Module3's first, with no prompt
- **AND** the fifth press reports that the specified region has been searched

#### Scenario: Selected Text searching Up starts at the selection's end
- **GIVEN** two selected lines, `s = "abab"` and `s = "ab"`, with the caret at the selection's start
- **WHEN** Find Next searches Up
- **THEN** the second line's `ab` is selected

#### Scenario: The search has no remaining matches
- **WHEN** Find exhausts a scope that held searchable matches
- **THEN** it reports "The specified region has been searched." with OK and the Warning icon
- **AND** the following press starts a new search

#### Scenario: No searchable text matches anywhere in scope
- **WHEN** Find exhausts a scope without a searchable match
- **THEN** it gives "Search text is not found" with OK, the Warning icon and the IDE's display name,
  or the read-only-text message when only read-only text matches

#### Scenario: A search continues across documents it activates
- **WHEN** Find activates another document to select a match
- **THEN** the following press continues the same search
- **AND** a press in a different document or another reset condition from a module search starts a new search

### Requirement: Replace All SHALL confirm changes across files
Replace All SHALL confirm before editing multiple documents. Refusal SHALL leave buffers unchanged
and SHALL NOT open closed editors. Replacements SHALL edit live buffers for the developer to save,
with one undo step per window and independent undo histories. Outside Current Module and Current
Procedure, when all matches are replaced, Replace All SHALL report "The specified region has been
searched." and the count, singular for one, in a box titled with the IDE's display name.

#### Scenario: Undo after replacement across files
- **WHEN** Replace All changes several matches in each of two windows
- **THEN** one Undo in either window restores all its replacements, leaving the other window unchanged

#### Scenario: Cross-file replacement is cancelled
- **WHEN** matches exist in multiple files and the developer refuses confirmation
- **THEN** no file is opened or changed by replacement

#### Scenario: Replace All reports the count in Selected Text
- **GIVEN** the lines `s = "abab"` and `s = "ab"` are selected, with the caret at the selection's end
- **WHEN** Replace All replaces `ab` with `X` in Selected Text, searching Down
- **THEN** the lines become `s = "XX"` and `s = "X"`, with no wrap prompt
- **AND** the box titled with the IDE's display name says "The specified region has been searched. 3 replacements were made." ([oracle row A1](../../../docs/vb6-fidelity-oracle/find-next-where-the-next-search-starts.md#selected-text-and-current-project))

### Requirement: Sticky scroll shows enclosing block headers
The code window SHALL pin the headers of language-server folding ranges enclosing its top visible code
line, when their header lines have scrolled out of view. It SHALL list distinct headers from outermost
inward, up to the configured depth. The editor's serialized header and member-attribute folds SHALL NOT
supply sticky headers. Without server ranges there SHALL be no pinned headers.

#### Scenario: Scrolling inside nested blocks
- **WHEN** the top visible code line is inside nested server folding ranges whose headers are above it
- **THEN** their source header lines appear above the code, in nesting order
- **AND** scrolling out of a range removes its header
- **AND** a replacement folding response updates the pinned headers

#### Scenario: Navigating from a pinned header
- **WHEN** the developer clicks a pinned header
- **THEN** the editor places the caret at column one of that header's line and scrolls to it
- **AND** keyboard focus returns to the code

### Requirement: Sticky scroll is configurable
Editor → General SHALL offer a sticky-scroll switch and a maximum header depth of one through ten.
Sticky scroll SHALL default to enabled with a depth of three. Applying either option SHALL update open
code windows, and both settings SHALL persist between sessions and participate in Restore Defaults.

#### Scenario: Limiting or disabling pinned headers
- **WHEN** the developer applies a depth of one
- **THEN** only the outermost enclosing header is pinned
- **WHEN** the developer disables sticky scroll
- **THEN** open code windows show no pinned headers

### Requirement: Inactive conditional branches SHALL be greyed for the selected view target
The code window SHALL grey only the interpreter preprocessor's determined inactive lines in the theme's
`InactiveCodeTextBrush`. It SHALL recompute after text edits with a debounce, and SHALL grey nothing when
conditional compilation fails. Undetermined lines SHALL remain ungreyed. An edit that leaves every line where it
was SHALL keep the greying until the next evaluation, and an edit that adds or removes lines SHALL clear it.

#### Scenario: Editing an incomplete directive
- **WHEN** an edit leaves an unterminated `#If` block
- **THEN** the code window removes its inactive greying until preprocessing succeeds again

#### Scenario: Typing on a line
- **WHEN** the developer types within a line of a module whose inactive branches are greyed
- **THEN** the greying stays as it is until the next evaluation, rather than flashing off with each keystroke

### Requirement: The view-as selector SHALL appear only with conditional compilation, and SHALL belong to its window
A ComboBox after the Procedure box SHALL appear only while the module has an `#If` line and its project's language
server is not responsible for reporting inactive lines. It SHALL be hidden for modules of contributed `.rdproj`
projects when their server owns greying (#5813, #6263). If the conditional-code reader throws when asked whether
the server is responsible, the window SHALL treat the answer as false. The selector SHALL offer
VB6, VBA 32-bit, VBA 64-bit, twinBASIC 32-bit, twinBASIC 64-bit and the external backend target selected
by `[HexIDE] Targets=RDCore` (#4821). The selection SHALL belong to the window and SHALL NOT be persisted,
affect execution or LSP diagnostics, or send language-server requests or notifications.

#### Scenario: The project's language server provides greying
- **WHEN** a module of a contributed `.rdproj` project has an `#If` line
- **THEN** the selector is hidden
- **AND WHEN** a module of a `.vbp` with `[HexIDE] Targets=RDCore` has an `#If` line
- **THEN** the selector is shown

#### Scenario: Defaulting to the project's constants
- **WHEN** a code window opens with the selector visible
- **THEN** its default follows the project's constants target, then its VBA7 bitness, otherwise VB6
- **AND** a `.vbp` with `[HexIDE] Targets=RDCore` defaults to the external backend target (#4821)
- **AND** saving a VB6 project under a `.rdproj` name preserves its default target
- **AND** the external backend preview follows the IDE-wide `RDCoreWin64OnlySetOnWindows` setting, including when selected in the window; changing the setting SHALL re-grey open code windows ([#5036](https://github.com/hexide-io/HexIDE/issues/5036))
- **AND** that target and the VBA previews share the host tables used by interpreter runs, as specified in interpreter-core, including its fallback for unmeasured host/bitness combinations

#### Scenario: Previewing a VBA branch
- **WHEN** a module contains `#If VBA7 Then` with an `#Else` branch
- **THEN** the default VB6 view greys the VBA7 branch
- **AND WHEN** the developer chooses VBA 32-bit or VBA 64-bit
- **THEN** the view greys the Else branch instead, without changing what F5 runs


#### Scenario: Previewing a twinBASIC branch
- **WHEN** the developer chooses twinBASIC 32-bit or twinBASIC 64-bit
- **THEN** greying uses the measured twinBASIC built-ins for that bitness and function calls read zero
- **AND** the build number is unknown, so conditions depending on it remain ungreyed
- **AND** the build type is "Standard EXE", "ActiveX DLL" or "ActiveX Control" for the corresponding VB6 project type; otherwise it is unknown and conditions depending on it remain ungreyed
- **AND** execution and language-server diagnostics retain their own constants

### Requirement: Re-docking retains document analysis
The code document SHALL retain its semantic tokens, folding ranges, inlay hints and code lenses across
visual detach and reattachment, including replacement of the view by Dock. Re-docking alone SHALL NOT
send new requests for these answers. Detached view handlers SHALL NOT touch the editor or start requests.
Edits and server state changes SHALL invalidate analysis; scrolling SHALL continue to resolve newly
visible lenses, and advertised code-lens refresh requests SHALL invalidate lenses even while suspended.

#### Scenario: Opening the first bottom tool pane
- **WHEN** a tool pane opens and Dock detaches and reattaches an unchanged code document
- **THEN** the view reuses the document's answers without requesting tokens, folds, hints or lenses again
- **AND WHEN** the developer edits the code after the re-dock
- **THEN** the document sends didChange and requests fresh analysis after debounce

### Requirement: Completion indentation retains relative nesting
For a completion requesting `adjustIndentation`, the editor SHALL prefix every later inserted line
with the caret line's leading whitespace up to the caret, retaining the inserted line's own indentation.
It SHALL preserve tabs and spaces exactly without conversion, and keep snippet stops on their text.
For snippets, adjustment SHALL precede variable resolution so multiline variable values retain their original whitespace.

#### Scenario: A completion inserts a nested block
- **WHEN** a multiline completion with two nested indentation levels is accepted at an indented caret
- **THEN** each later line retains its indentation after the caret line's prefix
- **AND** the innermost placeholder remains selected and editable

### Requirement: Server-provided linked editing is opt-in

The code window SHALL offer Linked editing beside the completion settings, defaulting to off and
configurable through profiles as `linkedEditing`. It SHALL flush pending document changes before each
request. When enabled and served, it SHALL debounce
`textDocument/linkedEditingRange` requests after caret moves and edits in words. Disabled linked editing
SHALL send no requests or mirror edits.

#### Scenario: A profile enables linked editing
- **GIVEN** a profile sets `linkedEditing` to true and the user has not overridden it
- **WHEN** the caret rests in a word served by a linked-editing provider
- **THEN** the code window requests linked ranges

#### Scenario: An edit is still reaching the server
- **GIVEN** a document change is still being sent
- **WHEN** the caret rests in a word after typing
- **THEN** the linked-range request waits for that send to complete

### Requirement: Linked edits SHALL stay bounded and undo together

The editor SHALL accept only sets of at least two non-overlapping, writable ranges containing identical
text and including the caret's range. It SHALL mark them lightly and mirror an edit wholly inside the current
range to all the others as one undo step. It SHALL end linking on Escape, leaving the ranges, an outside
document change, or text failing a supplied `wordPattern`, retaining edits already made.

#### Scenario: Rename while typing
- **GIVEN** linked editing is enabled and the server returns three occurrences of a variable
- **WHEN** the developer types within one occurrence
- **THEN** all three change and one Undo restores all three

#### Scenario: Stop linking
- **WHEN** the developer presses Escape or moves outside the linked ranges
- **THEN** later typing changes only the edited occurrence

### Requirement: The MDIForm root opens and writes event procedures

With `MDIForm` chosen in a `VB.MDIForm` code window's Object box, the Procedure box SHALL list the 25 events
in the measured order from `Activate` to `Unload`. Each Procedure box choice SHALL open its handler or use the
shared stub writer with the measured parameters. [VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/an-mdiforms-events-and-the-procedures-they-write.md) (#6261).

#### Scenario: The MDIForm root has no handler
- **WHEN** the developer chooses `MDIForm` in the Object box
- **THEN** the code window writes `Private Sub MDIForm_Load()` with an empty body
- **AND** the Procedure box shows `Load` and the caret is on the blank body line

#### Scenario: The MDIForm root has existing handlers
- **WHEN** the developer chooses `MDIForm` in the Object box
- **THEN** the code window selects the first existing handler by event name, ignoring case, without changing the text
- **AND** the Procedure box shows that event and the caret is at the end of its declaration line

#### Scenario: Choosing OLEDragOver
- **WHEN** the developer chooses `OLEDragOver` for `MDIForm` in the Procedure box and its handler is absent
- **THEN** the code window writes `Private Sub MDIForm_OLEDragOver(Data As DataObject, Effect As Long, Button As Integer, Shift As Integer, X As Single, Y As Single, State As Integer)` with an empty body
