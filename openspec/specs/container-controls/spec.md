# container-controls Specification

## Purpose
Define what it means for one control to be held inside another: how a contained control is positioned, what
operations on a container do to what it holds, what remains true of the contained control in its own right,
and which classes can hold controls at all.

Containment is not a feature of any one layer, which is why it is a capability rather than a note in three
others. The file expresses it, the designer draws it, the running form hosts it and the automation surface
reports it — and a layer that quietly disagrees with the others produces a defect nobody sees. The position
of a contained control is the sharpest case: read as a distance from the form it draws in the wrong place,
written back as one it corrupts the file, and because a container may sit anywhere — including off-screen,
which is how the original product's own templates switch between pages — the two numbers are unrelated
rather than merely different.

The consequences of getting it wrong are not symmetrical with the consequences of getting it slightly wrong.
The original product accepts a file that nests a control under a class which cannot hold one, and silently
relocates the control rather than complaining. So a file with the structure flattened out of it opens
cleanly, and is quietly a different form — a failure the developer discovers weeks later, in the other
product, with no way back. That asymmetry is why the last requirement here refuses rather than repairs: a
refused save is recoverable, and a plausible-looking wrong file is not.

## Requirements
### Requirement: A control's position SHALL be measured from its container
Where a control is held by a container, the IDE SHALL treat its position as measured from that container's
own client origin, and SHALL do so identically at rest, at run time, on the design surface and through the
automation surface.

#### Scenario: A contained control is drawn where its container puts it
- **WHEN** a form holding a control inside a container is shown
- **THEN** the control appears at its stored offset from that container, not from the form

#### Scenario: A carried control on an ordinary form or MDI child uses its saved host
- **WHEN** an ordinary form or MDI child loads a carried block for a control the runtime can create ([#7504](https://github.com/hexide-io/HexIDE/issues/7504), [#7528](https://github.com/hexide-io/HexIDE/issues/7528))
- **THEN** it uses the saved owner's child host, or the form's canvas for a block saved directly on the form
- **AND** a carried control inside a container exposes its saved owner through `Container`

#### Scenario: A saved control raises an event on an ordinary form
- **WHEN** a control declared in the form raises an event, including during `Form_Load`, inside a Toolbar's
  container, or after `Set Container` moves it into a project UserControl
- **THEN** the named handler runs in the declaring form's module

[UpDown Change in Form_Load](../../../docs/vb6-fidelity-oracle/in-box-controls-the-updown.md#the-buddys-change-comes-first-wherever-value-is-assigned-2026-11-21-2458-sp6),
[UserControl containment](../../../docs/vb6-fidelity-oracle/usercontrol-containers-drawing-and-events.md),
[#7504](https://github.com/hexide-io/HexIDE/issues/7504).

#### Scenario: A saved control raises an event on an MDI form or child
- **WHEN** a control declared by an MDI form or child raises an event during that form's Load
- **THEN** the runtime SHALL dispatch the event to the declaring form, including for a control inside a PictureBox
- **AND** when assigning an UpDown's Value changes its bound TextBox buddy, the buddy's Change SHALL run before the UpDown's Change

[#7528](https://github.com/hexide-io/HexIDE/issues/7528) applies the
[VB6 SP6 buddy event order](../../../docs/vb6-fidelity-oracle/in-box-controls-the-updown.md#the-buddys-change-comes-first-wherever-value-is-assigned-2026-11-21-2458-sp6)
to MDI forms and children.

#### Scenario: Carried controls cannot be placed on a form or MDI child
- **WHEN** the saved owner of a carried control on an ordinary form or MDI child is unavailable or has no child host
- **THEN** form load refuses before placing any controls and names every uncreatable control and its saved container where applicable

#### Scenario: An unsupported carried control has a saved container
- **WHEN** preflight refuses a carried control saved inside another control on an ordinary form or MDI child, or within an aligned PictureBox on an MDI form
- **THEN** the refusal names its immediate saved container, including within a carried subtree

#### Scenario: A container moves
- **WHEN** a container's position changes
- **THEN** everything it holds moves with it, and each stored position is unchanged

#### Scenario: A container off the visible area
- **WHEN** a container is positioned outside the form's visible bounds
- **THEN** its contents are not drawn on the form, at the offset they would have had against the form's own
  origin or anywhere else

#### Scenario: A Timer's designer position is read by a running program
- **WHEN** a running program reads a Timer's Left or Top through an Object reference
- **THEN** it raises run-time error 393 rather than returning the designer position (#2069)

Position is the property most likely to be read by a layer that does not know containment exists, and the
failure is silent in both directions: a layer that reads a child's stored position as a distance from the
form draws it in the wrong place, and a layer that writes one back as such corrupts the file. Because a
container may sit anywhere — including off-screen, which is the tab-switching idiom in the original
product's own templates — the two numbers are unrelated, and no layer may hold the assumption privately.

### Requirement: A container SHALL carry what it holds
Every operation that acts on a container SHALL act on its contents with it — moving, hiding, disabling,
deleting, copying and saving alike — as one thing rather than as a container and a set of unrelated
controls that happen to overlap it.

#### Scenario: Deleting a container
- **WHEN** a container is deleted
- **THEN** its contents are deleted with it, and one undo restores the container and its contents together

#### Scenario: Copying a container
- **WHEN** a container is copied and pasted
- **THEN** the copy holds its own copies of the contents, and the original keeps its own

#### Scenario: Hiding a container
- **WHEN** a container is hidden
- **THEN** nothing it holds is drawn, and code attached to what it holds keeps running

#### Scenario: Disabling a container
- **WHEN** a container is disabled
- **THEN** nothing it holds responds to the user
- **AND** a contained intrinsic control's Enabled reads False, including through nested containers and Me.Controls

#### Scenario: Drawing a control inside a disabled container
- **WHEN** a running form has a CommandButton, HScrollBar, VScrollBar, Slider, TextBox, ComboBox, ListBox, DriveListBox, DirListBox, FileListBox, UpDown or FlatScrollBar inside a disabled container
- **THEN** the control and its parts SHALL draw according to the control's own Enabled setting, including inside nested containers
- **AND** assigning that control's Enabled or loading a supported control-array element SHALL use the same drawing rule

[VB6 SP6 drawing measurements, #7788](https://github.com/hexide-io/HexIDE/issues/7788).

#### Scenario: What has no window keeps its own Enabled
- **WHEN** a program disables a form, a container or a menu
- **THEN** a Timer and a menu item read the Enabled they were given (#7970)
- **AND** every other control on a disabled form reads False

#### Scenario: An ordinary form loads with a disabled Frame or PictureBox
- **WHEN** a program reads Enabled on an UpDown in a Frame or PictureBox saved disabled, or on a FlatScrollBar in a Frame saved disabled
- **THEN** it reads False in Form_Load and after Show
- **AND** enabling every container above it exposes the control's own Enabled value
- **AND** the same reads apply to a loaded Animation, Toolbar or MonthView wherever the runtime supports its placement

[VB6 SP6 measurements for the UpDown and FlatScrollBar](https://github.com/hexide-io/HexIDE/pull/7662),
[and for the Animation, Toolbar and MonthView](https://github.com/hexide-io/HexIDE/pull/7716).

#### Scenario: Assigning Enabled inside a disabled container
- **WHEN** a program assigns a contained intrinsic control's Enabled while a container above it is disabled
- **THEN** its Enabled still reads False
- **AND** once its containers are enabled it reads its own assigned value

This is what "container" means to the developer, and it is the expectation they bring from the original
product. Any operation that quietly treats the two separately produces a result the developer did not ask
for and did not see: contents left behind at the old position, a deleted container's contents surviving
with nothing to hold them, a copy that arrives empty.

### Requirement: A contained control SHALL remain editable in its own right
A control inside a container SHALL be selectable, movable, resizable, renameable and deletable on its own,
without being taken to be part of its container.

A container that swallowed its contents would be worse than no container at all: the developer would have to
empty it to change anything inside it. The distinction the developer expects is between acting on the
container — which carries its contents — and acting on something it holds, which does not disturb the
container.

#### Scenario: Selecting something inside a container
- **WHEN** the developer selects a control inside a container
- **THEN** the container is not selected, and the reported position is the one measured from the container

#### Scenario: Moving something inside a container
- **WHEN** the developer moves a control inside a container
- **THEN** only that control moves, and its position remains measured from the same container

### Requirement: Ordering SHALL be resolved within the container
Where controls overlap, the IDE SHALL resolve which is drawn in front among the controls sharing a
container, and SHALL NOT move a control out of its container to change its order.

Ordering is a statement about siblings. Applying it across the whole form would let "bring to front" move a
control out of the container holding it — a change to the structure of the form, made by a command the
developer expects to change only what is painted over what.

#### Scenario: Bringing a contained control to the front
- **WHEN** the developer brings a control inside a container to the front
- **THEN** it is drawn in front of the others in that container, and it is still held by that container

#### Scenario: Ordering across containers
- **WHEN** two controls are in different containers
- **THEN** neither command changes which is drawn in front of the other

### Requirement: There SHALL be no fixed limit on how deeply containers nest
The IDE SHALL support a container inside a container to any depth a file expresses, and SHALL NOT impose a
cap of its own.

The original product's own templates nest a container two levels deep, and nothing in the file format
suggests a limit. A cap would be an artificial constraint of the kind this project does not reintroduce: a
real limit is one the machine imposes, not one an implementation found convenient.

#### Scenario: A container within a container
- **WHEN** a file expresses a container holding a container holding a control
- **THEN** every level is loaded, drawn, run and saved at its own depth

### Requirement: Tab order SHALL remain a single form-wide sequence
Keyboard traversal SHALL follow the form's own tab-order sequence across every control it holds, regardless
of which container each is in.

The original product's tab order is one flat sequence per form, not one per container, and its own templates
depend on that: a form whose fields are inside a container but whose buttons are not is traversed in the
order the developer assigned, not container by container. Traversing containers as units would reorder every
such form.

#### Scenario: Tabbing across a container boundary
- **WHEN** the developer tabs through a form whose tab order interleaves contained and uncontained controls
- **THEN** focus follows the assigned sequence, crossing into and out of containers as that sequence requires

### Requirement: The automation surface SHALL speak the same coordinates and identify the container
Every automation operation that reports or accepts a control's position SHALL use the position measured from
its container, and every report of a control SHALL identify the container holding it.

#### Scenario: Reading a contained control
- **WHEN** a caller lists a form's controls
- **THEN** each contained control's reported position is measured from its container, and the container is
  named alongside it

#### Scenario: Moving a contained control
- **WHEN** a caller moves a contained control to a given position
- **THEN** the position is interpreted as measured from its container, matching what listing the control
  reported

An automation surface with a private coordinate convention is a trap: the caller reads a number from one
operation and passes it to another that means something else by it, and the control lands somewhere
unintended. Naming the container makes the convention self-describing rather than something the caller has
to know.

### Requirement: Only a class that can hold controls SHALL be treated as a container
The IDE SHALL treat as containers only those classes it can genuinely draw and host controls inside, and
SHALL refuse to save a file that nests a control under any other class rather than relocating it.

#### Scenario: A control nested under a class that cannot hold one
- **WHEN** a file nests a control under a class that is not a container
- **THEN** the form opens read-only and the save is refused, with the reason given

#### Scenario: A class contributed by an extension
- **WHEN** a component class contributed by an extension has a control nested under it
- **THEN** it is treated the same way, because the IDE cannot host controls inside a class it did not build

The file format permits nesting a control under a class that cannot hold one, and the original product
accepts such a file without complaint while quietly relocating the control. That makes it corrupt input
rather than an exotic container, and it is exactly the shape a save must not propagate: relocating the
control produces a file that opens cleanly and is quietly a different form. Refusing is recoverable.

### Requirement: A running control SHALL expose its container and parent as objects
For a visual control on a running form, reading Container SHALL return the Frame or PictureBox holding
it, or the form when it is on the form. Reading Parent SHALL return the form, including when the control
is nested inside containers. Both results SHALL support subsequent member reads and Set into an object
variable ([#2064](https://github.com/hexide-io/HexIDE/issues/2064), measured native and p-code;
[oracle](../../../docs/vb6-fidelity-oracle/controls-add-and-controls-remove.md)).

#### Scenario: A control inside a PictureBox inside a Frame
- **WHEN** a program reads Text1.Container.Name and Text1.Parent.Name with Text1 inside Picture1 inside Frame1
- **THEN** the results are Picture1 and the form's name respectively

#### Scenario: A control on the form
- **WHEN** a program assigns Command1.Container or Command1.Parent to an Object variable
- **THEN** reading that object's Name gives the form's name

This requirement does not specify Container assignment or the unexplained Timer and Data Container
errors recorded in the oracle. Controls.Add is implemented separately (#1556); this requirement covers
design-time controls.

### Requirement: TabStrip top-row drawing

An MSComctlLib.TabStrip SHALL paint its single top row with raised selected tabs (Style 0),
pressed selected buttons (Style 1), or flat buttons with optional separators (Style 2).
Caption mnemonic letters SHALL be underlined. Disabled painting SHALL match enabled painting.
The strip SHALL remain excluded from the designer's container classes.

#### Scenario: Selection changes from code or input

- **WHEN** a supported top-row strip changes its selection, tabs or captions
- **THEN** it repaints the row with the current selection and captions

#### Scenario: Drawing outside the supported slice

- **WHEN** drawing encounters TabStyle 1, nondefault Placement, MultiRow, TabWidthStyle, fixed sizes or row overflow
- **THEN** a running form reports the not-implemented error through its event queue
- **AND** it does not substitute a guessed layout

#### Scenario: Designer drawing outside the supported slice

- **WHEN** the designer previews a strip with an unsupported drawing layout
- **THEN** it SHALL show the view-only placeholder with the control name and refusal reason
- **AND** the saved block remains unchanged

### Requirement: TabStrip saved property bags

An MSComctlLib.TabStrip SHALL write its measured own-property order, with `_Version` after the
scalar properties, then a Tabs block, MousePointer, Font and OLEDropMode. Every tab SHALL write
ImageVarType, using ImageIndex for type 2 and ImageKey for type 8. Saved selection SHALL be ignored.
TabFixedWidth, TabFixedHeight and TabMinWidth SHALL load from HIMETRIC. Unsupported property bags
and loaded blocks lacking measured extents SHALL keep the designer read-only.

#### Scenario: VB6's measured save

- **WHEN** the measured TabStrip form and its ImageList companion are loaded and serialized
- **THEN** the output matches VB6's save byte for byte, with line endings normalized for the checkout
- **AND** a minimal strip writes one empty tab with ImageVarType 2

#### Scenario: A missing image key

- **WHEN** a tab declares ImageVarType 8 without ImageKey
- **THEN** loading refuses the entire form with Type mismatch

#### Scenario: Runtime loading outside the file slice

- **WHEN** a saved TabStrip requires ImageList, Font or tab-image runtime loading
- **THEN** it reports the not-implemented error rather than silently dropping those properties

#### Scenario: Designer preview of runtime-only properties

- **WHEN** a saved TabStrip with ImageList, Font or tab images is opened in the designer
- **THEN** preview creation does not raise a runtime not-implemented error
- **AND** those properties remain carried and view-only, with runtime refusal unchanged

### Requirement: TabStrip focus events

An MSComctlLib.TabStrip SHALL declare and raise GotFocus and LostFocus when it gains and loses focus.
Mnemonic focus acquisition SHALL raise GotFocus before BeforeClick and Click.

#### Scenario: Mnemonic from another control

- **WHEN** focus is in a TextBox and an Alt caption mnemonic selects a TabStrip tab
- **THEN** the TabStrip raises GotFocus, BeforeClick and Click in that order
- **AND** moving focus back to the TextBox raises LostFocus

### Requirement: SSTab page bookkeeping preserves observable positions
The SSTab runtime container SHALL move children by 75000 twips rather than changing their Visible or
Enabled values. Interpreter Tab assignments SHALL use this page engine (#1090).
Initial page membership SHALL be supplied explicitly, rather than inferred from hidden coordinates.

#### Scenario: Leaving and showing a page
- **WHEN** a page is left
- **THEN** every current child whose right and bottom edges are at or past zero is recorded for that page,
  moved left by 75000 twips, and given TabStop False
- **AND** showing a page moves its recorded children right by exactly 75000 twips at their current positions
  and restores their recorded TabStop values before notifying the caller with the previous page

#### Scenario: Removing a page with recorded children
- **WHEN** the requested tab count removes the showing page
- **THEN** the engine selects page zero first
- **AND** if a removed page still holds recorded children it raises 380 and keeps the old count, even if a
  recorded child has since been reparented

#### Scenario: An unmeasured empty tab count
- **WHEN** zero or a negative tab count is requested with no recorded children on page zero
- **THEN** the engine explicitly refuses it as not implemented pending a measurement separating that range
  from refusal for recorded children

### Requirement: SSTab exposes its runtime pages
A minimal SSTab block SHALL run as a container with three tabs, tab zero showing, three tabs per row,
and captions Tab 0 through Tab 2.
Saved own properties and page lists SHALL initialize the runtime pages as described below.
Unimplemented members and unmeasured property coercions SHALL refuse explicitly.

#### Scenario: Loading a minimal SSTab block
- **WHEN** a minimal SSTab block runs
- **THEN** it runs as a container with three tabs, tab zero showing, three tabs per row, and captions Tab 0 through Tab 2

#### Scenario: Disabled container reads
- **WHEN** a program disables an SSTab or Frame
- **THEN** a child's Enabled reads False while retaining its own enabled setting for when the container is enabled again

Drawing and input are separate slices; this requirement does not define tab-strip rendering.

### Requirement: SSTab exposes indexed page properties
TabCaption, TabEnabled and TabVisible SHALL accept indexes, with 381 for an invalid index.

#### Scenario: An invalid index for a page property
- **WHEN** a program uses an invalid index for TabCaption, TabEnabled or TabVisible
- **THEN** the property raises 381

### Requirement: SSTab selects pages through Tab
Tab SHALL reject out-of-range or hidden pages with 380, accept disabled pages, and raise Click with the
previous tab after movement.

#### Scenario: Programmatic page selection
- **WHEN** a program changes SSTab.Tab
- **THEN** its children move through the position-based page engine and Click receives PreviousTab
- **AND** assigning the tab already showing raises no Click

### Requirement: SSTab Rows counts visible tabs
Rows SHALL count visible tabs and refuse writes with 383.

#### Scenario: Reading and writing Rows
- **WHEN** a program reads Rows and attempts a write
- **THEN** Rows counts visible tabs
- **AND** Rows refuses writes with 383

### Requirement: The SSTab default member reads Integer zero
Its default member SHALL read Integer zero and ignore assignments, including when named explicitly as
`.[_Tab]`.

#### Scenario: Reading and writing the default member
- **WHEN** a program reads and assigns the default member, including when it is named explicitly as `.[_Tab]`
- **THEN** the default member reads Integer zero
- **AND** the default member ignores assignments

[SSTab measurement](../../../docs/vb6-fidelity-oracle/in-box-controls-the-sstab.md#the-object-model).

### Requirement: SSTab loads saved page metadata
The runtime SHALL load SSTab page lists independently of child positions, suppress listed TabStops
according to ControlEnabled, and interpret recorded HIMETRIC dimensions. Saved runtime-only flags SHALL
be ignored. Unmeasured conversions and plain names for control arrays SHALL refuse explicitly. Designer edits SHALL
maintain saved page membership. SSTabs with plain names for arrays or carried child blocks SHALL remain read-only in
the designer.

A tab count that no SSTab can have, below 1 or above 99, SHALL be handled as 0 or 100 is, however large it is, and SHALL be written back as it was. So
SHALL a page's control count that is larger than its list. Neither SHALL hold up opening, designing or running the form.

#### Scenario: A saved tab count is out of range
- **WHEN** a form with `Tabs = 2147483647` is opened
- **THEN** it opens at once, and its SSTab is what it would be with `Tabs = 100`

#### Scenario: A saved page lists an array element
- **GIVEN** a saved SSTab page that names an array element with `Name(Index)`
- **WHEN** the runtime or designer loads the page lists
- **THEN** the reference includes only the child with that name and index
- **AND** a reference to a missing element or unknown control adds no member ([VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/pull/6445))

#### Scenario: Saved pages switch without position repair
- **GIVEN** a saved SSTab with tab one showing and tab zero's ControlEnabled False
- **WHEN** the form loads
- **THEN** children keep their written positions, and listed children with ControlEnabled False lose TabStop
- **AND** saved TabEnabled, TabVisible and per-control Enabled suffixes are ignored
- **AND** selecting tab zero brings back its listed controls by exactly 75000 twips

#### Scenario: Missing or true tab-zero flag leaves tab zero on load
- **GIVEN** a saved SSTab showing a nonzero tab with tab zero's ControlEnabled missing or True
- **WHEN** the form loads
- **THEN** on-page children move left by 75000 twips and are recorded for tab zero
- **AND** the showing tab brings no controls back, so those children show on tab zero instead

### Requirement: SSTab writes saved page metadata
The writer SHALL emit extenders, extents and version, then SSTab own properties and page metadata in
measured order. It SHALL retain saved HIMETRIC lengths, the loaded page lists, ControlEnabled flags and
optional companion pictures. It SHALL always write TabHeight (520 when absent) and SHALL omit runtime-only
TabEnabled and TabVisible. Own properties and page metadata SHALL use the current block’s property
indentation, including for newly drawn SSTabs nested inside containers.

#### Scenario: VB6-designed forms round-trip
- **WHEN** either measured SSTab corpus form is loaded and serialized without edits
- **THEN** its form text and companion records match the saved source exactly

#### Scenario: Save an SSTab whose page wasn't changed
- **WHEN** a form is opened in the designer and saved without showing another page of its SSTab, whether or not the SSTab was selected
- **THEN** the save SHALL preserve the loaded `TabPicture` lines and companion records, including a missing record for the showing tab ([VB6 SP6, #7566](../../../docs/vb6-fidelity-oracle/in-box-controls-the-sstab.md#a-tabs-picture-saved-in-the-forms-frx-2026-12-22-7566-ide-and-make-native-and-p-code-sp6))

#### Scenario: Draw an SSTab or show another of its pages
- **GIVEN** the form is editable in the designer
- **WHEN** an SSTab is added, or another of its pages is shown
- **THEN** the designer SHALL add an empty picture record for each page that was shown and has none ([VB6 SP6 saved files](../../../docs/vb6-fidelity-oracle/in-box-controls-the-sstab.md#the-saved-files))
- **AND** it SHALL retain any picture already saved for that page

#### Scenario: Extender edit preserves the saved pages
- **WHEN** an SSTab extender property changes in the model
- **THEN** the writer emits the changed extender before its own-property run
- **AND** it preserves page lists, flags and HIMETRIC lengths without inferring membership from positions
- **AND** each page writes caption, optional picture, ControlEnabled, control references with Enabled suffixes, then ControlCount
- **AND** even flags triggering the tab-zero load quirk remain as read
- **AND** designer membership edits regenerate control lists and counts

#### Scenario: Rewrite the control lists
- **WHEN** the designer rewrites the SSTab page lists
- **THEN** it writes array elements as `Name(Index)` and omits unresolved references from the lists and counts

#### Scenario: A saved tab list names a missing control or array element
- **GIVEN** every control on the form is modelled, the SSTab's references can be loaded, and the tab has no per-control Enabled line
- **WHEN** the form loads and a listed name resolves to no control anywhere on that form
- **THEN** the loaded list omits that entry, compacts the remaining indexes in the order read, and lowers ControlCount for the next save ([VB6 SP6 saves](https://github.com/hexide-io/HexIDE/pull/6445), [later saves](https://github.com/hexide-io/HexIDE/pull/6467), [HexIDE order decision](https://github.com/hexide-io/HexIDE/issues/6456))
- **AND** references to existing controls elsewhere on the form keep their membership text
- **AND** forms carrying unmodelled controls, SSTabs with refused lists, and tabs with per-control Enabled lines keep the affected lists as read

### Requirement: SSTab draws its runtime tab strip
The runtime SSTab SHALL draw a page and tab captions without insetting its child host.
Visible captions SHALL pack from the start, retaining their share when another tab is hidden. The active
row SHALL be nearest the page, with other rows behind and offset. Side captions SHALL remain horizontal
and clipped to the strip thickness.

#### Scenario: Selecting a tab in a back row
- **GIVEN** five tabs with three tabs per row
- **WHEN** a program selects tab four
- **THEN** tabs three and four are in the row nearest the page
- **AND** Style 0 bolds tab four's caption while Style 1 does not

#### Scenario: Drawing does not change page coordinates
- **WHEN** TabHeight, TabsPerRow, Style, TabMaxWidth or a tab's visibility changes
- **THEN** the strip is redrawn without moving children or insetting the child host
- **AND** side orientations draw horizontal captions clipped to each tab

#### Scenario: Caption height and focus indication
- **GIVEN** WordWrap is True and a caption exceeds its tab's width
- **THEN** its text wraps and is clipped to the tab's height
- **AND** the active caption has a dotted focus rectangle only while the SSTab has focus and ShowFocusRect is True

These requirements prescribe relationships, not exact pixel metrics. Appearance/picture member binding
remains outstanding.

### Requirement: SSTab sizes and emphasises captions according to style
Style 0 SHALL share the strip length by TabsPerRow and bold the active caption; Style 1 SHALL size captions
individually without active bolding. TabMaxWidth SHALL cap tab lengths.

#### Scenario: Caption sizing by style
- **WHEN** the runtime SSTab draws captions in Style 0 or Style 1
- **THEN** Style 0 shares the strip length by TabsPerRow and bolds the active caption
- **AND** Style 1 sizes captions individually without active bolding
- **AND** TabMaxWidth caps tab lengths

### Requirement: SSTab switches pages through runtime input
The SSTab SHALL switch tabs on a left caption press after MouseDown and before MouseUp, raising
Click(PreviousTab) only when the tab changes. Caption presses SHALL focus the SSTab even for disabled
captions. A double-click SHALL raise DblClick in place of its second MouseDown. Page clicks SHALL
not raise Click. Mouse coordinates SHALL be in twips.

#### Scenario: Caption press changes the page
- **WHEN** a user clicks an enabled caption for another tab
- **THEN** MouseDown runs to completion while Tab still identifies the old page
- **AND** the tab changes through the same event dispatch before Click(PreviousTab), followed by MouseUp
- **AND** the SSTab has focus and its page engine has switched the controls

#### Scenario: Disabled caption or page press
- **WHEN** a user clicks a disabled caption or the page
- **THEN** MouseDown and MouseUp occur without Click or a tab change
- **AND** a disabled caption press gives the SSTab focus

### Requirement: SSTab keyboard navigation respects focus
While the SSTab itself has focus, Left/Right and Ctrl+Tab/Ctrl+Shift+Tab SHALL select the adjacent tab,
wrapping at the ends, and SHALL stop at a disabled tab without skipping it. Home, End, Up, Down and
plain letters SHALL not select tabs. Ctrl+Tab SHALL not switch pages from a child control. An Alt
caption mnemonic from a child SHALL switch to its enabled visible tab and then focus the SSTab.

#### Scenario: Keyboard selects an adjacent tab
- **GIVEN** the SSTab itself has focus
- **WHEN** Right or Ctrl+Tab is pressed on the last tab
- **THEN** tab zero is selected if enabled and visible

#### Scenario: Mnemonic from a child
- **GIVEN** a child control has focus and tab two has caption &Third
- **WHEN** Alt+T is pressed
- **THEN** tab two is selected and the SSTab receives focus


### Requirement: SSTab runtime pictures belong to each tab
As measured in [#3426](https://github.com/hexide-io/HexIDE/issues/3426) (including the corrected control rows,
#4297), `TabPicture(i)` SHALL return the stored Picture object, initially empty (Type 0), never Nothing.
Indexes SHALL convert as CInt and raise 381 outside the tab range. `Picture` SHALL read and write the
current tab's picture. Shrinking Tabs SHALL discard pictures beyond the new count.

#### Scenario: Stored identity and current tab alias
- **GIVEN** a Picture assigned to TabPicture(2)
- **WHEN** Tab is set to 2
- **THEN** Picture and TabPicture(2) return that same object
- **AND** reducing Tabs to 2 and increasing it to 3 leaves TabPicture(2) empty

Native handles (#2626) and live PictureBox.Image references remain outside this requirement.
Saved `.frx` pictures follow the saved bitmap requirement ([#7566](https://github.com/hexide-io/HexIDE/issues/7566)).

### Requirement: SSTab accepts measured assignments to tab pictures
Set and Let SHALL accept a Picture by reference; Nothing SHALL clear to an empty Picture.
A PictureBox or Image SHALL supply a separate Picture object containing its Picture's image.
String, number, Form, TextBox and Label assignments SHALL raise 13 and preserve the stored picture.

#### Scenario: Assigning a Picture by reference
- **WHEN** a program assigns a Picture with Set or Let
- **THEN** Set and Let accept the Picture by reference

#### Scenario: Assigning a tab picture from a control
- **WHEN** a program assigns a PictureBox or Image
- **THEN** the control supplies a separate Picture object containing its Picture's image

### Requirement: SSTab draws a tab picture at its own pixel size
A picture SHALL draw at its own pixel size left of its caption, with both centred together;
a tab without a picture SHALL retain its existing rendering.

#### Scenario: A tab has a picture
- **WHEN** the runtime SSTab draws a tab with a picture
- **THEN** the picture draws at its own pixel size left of its caption, with both centred together

### Requirement: SSTab loads saved tab bitmaps
As measured in [#7566](https://github.com/hexide-io/HexIDE/issues/7566), a Style 0 SSTab SHALL bind each
saved `TabPicture(n)` bitmap from its StdPicture companion record. The strip SHALL use the picture
limit inherited from its host when it decodes a saved bitmap for drawing. A missing or empty record
SHALL leave an empty picture, and a cut-short record SHALL be treated as missing for drawing. An
undecodable bitmap in a complete record or a saved cursor SHALL carry its existing refusal on the
picture object and report it only when drawn.

#### Scenario: A saved picture appears beside its tab caption
- **GIVEN** an SSTab with 16 × 16 and 24 × 24 saved tab bitmaps
- **WHEN** the form runs or the designer draws its preview
- **THEN** the bitmaps draw as assigned ones do, and the runtime reads them as Type 1, with Long
  HIMETRIC dimensions of 423 and 635 respectively
- **AND** a tab with no saved picture reads as Type 0, with Handle, Width and Height of zero
- **AND** clearing one picture with Nothing leaves the other tab's picture
- **AND** saving without edits preserves the tab picture lines and companion bytes

#### Scenario: Preview a saved tab picture
- **WHEN** the designer, a hosted UserControl in the designer, or Preview Form draws the tab picture
- **THEN** the decoder uses the preview limit
- **AND** Preview Form reports a drawing refusal in its error dialog once per picture

#### Scenario: Reassign a saved picture that cannot be drawn
- **WHEN** a running program assigns the picture back to its own tab or copies it to another tab
- **THEN** drawing the assigned picture reports the refusal
- **AND** replacing it with a drawable picture or Nothing clears the refusal from that tab

### Requirement: SSTab previews its saved strip in the designer
The designer SHALL apply the implemented saved strip properties and select the saved Tab, without
running the runtime-only ControlEnabled tab-zero load quirk. The initial preview SHALL leave saved child
positions and page metadata unchanged. It SHALL draw saved tab bitmaps as specified in
[#7566](https://github.com/hexide-io/HexIDE/issues/7566).

#### Scenario: Preview a saved nonzero page
- **GIVEN** an SSTab saved with tab one showing and custom captions
- **WHEN** the designer renders its preview
- **THEN** tab one is selected and the saved captions are used
- **AND** counts, style, orientation, HIMETRIC dimensions, WordWrap and ShowFocusRect use the same
  measured saved conversions as the runtime
- **AND** ControlEnabled flags do not change the designer's showing page

### Requirement: SSTab designer pages maintain saved membership
The designer SHALL switch pages when a caption is clicked, moving departing children left by 75000 twips
and restoring arriving children by the same amount. Drawn children and controls cut and pasted within the
SSTab SHALL join the current page. Saving SHALL write child names with indexes for array elements,
Enabled suffixes of zero and counts in the measured page order. A page switch SHALL add no undo entry
until VB6 designer undo is measured.

#### Scenario: Draw on a page and save another page showing
- **GIVEN** tab one is showing in the designer
- **WHEN** a control is drawn onto it and tab zero is clicked
- **THEN** the control moves left by 75000 twips
- **AND** its saved reference belongs to tab one, with the updated ControlCount

#### Scenario: Move a child between pages by cut and paste
- **WHEN** a child is cut from tab one and pasted with tab zero showing
- **THEN** it belongs to tab zero and follows tab zero on subsequent switches
- **AND** saving removes its old reference and writes its new reference

### Requirement: PictureBox AutoSize at runtime and load
A running AutoSize PictureBox SHALL fit an assigned bitmap, GIF or JPEG plus two pixels per side for a 3-D
Fixed Single border, one per side for a flat Fixed Single border, or zero for BorderStyle None. The same fit
SHALL apply when code turns AutoSize on with a supported picture already present.

#### Scenario: An unmeasured sizing case
- **WHEN** AutoSize would fit an unsupported kind such as an icon or cursor
- **THEN** the runtime refuses as not implemented before replacing the picture or enabling AutoSize
- **AND** other unmeasured Picture assignment conversions refuse as not implemented

#### Scenario: Turning AutoSize on with a picture already present
- **GIVEN** a 32 by 16 pixel bitmap in a flat Fixed Single PictureBox with AutoSize False
- **WHEN** code enables AutoSize
- **THEN** Width reads 510 twips and Height reads 270 twips

[Original measurements](../../../docs/vb6-fidelity-oracle/autosize-on-a-label-and-a-picturebox.md), [oracle PR #6663](https://github.com/hexide-io/HexIDE/pull/6663).

### Requirement: Runtime PictureBox dimensions SHALL persist until the next AutoSize fit
Clearing with LoadPicture(), enabling AutoSize without a picture and assigning True again SHALL keep the
dimensions. So SHALL Set Picture = Nothing, on an unaligned box or a top-aligned one in its form's layout, outside an MDI
form or child. Elsewhere it SHALL refuse as not implemented.
Explicit Width, Height and Move assignments SHALL hold until the next fit.

#### Scenario: Assigning and clearing a bitmap
- **GIVEN** an AutoSize PictureBox with the default border
- **WHEN** code assigns a 40 by 30 pixel bitmap with LoadPicture
- **THEN** Width reads 660 twips and Height reads 510 twips
- **AND** with no border they read 600 and 450 twips
- **WHEN** code assigns Width 3000 and clears the picture with LoadPicture()
- **THEN** Width remains 3000 and Height stays unchanged

#### Scenario: Setting a fitted PictureBox's picture to Nothing
- **GIVEN** a fitted PictureBox outside an MDI form or child
- **WHEN** code sets Picture to Nothing
- **THEN** the picture clears without an error and the outer and client dimensions stay unchanged
- **AND** reading Picture, or the box as its picture, refuses with #922 until a picture is assigned
- **AND** assigning a supported picture fits the box again

### Requirement: A saved AutoSize PictureBox SHALL fit at load in the measured cases
At load, a PictureBox directly on a VB.Form SHALL fit its saved picture in the model when AutoSize is True,
Align is zero or omitted and its picture and border support fitting. Other cases SHALL retain their saved
dimensions.

#### Scenario: Loading from a form file
- **GIVEN** an undocked AutoSize PictureBox directly on a VB.Form with a 32 by 16 pixel bitmap and the default border
- **WHEN** the form loads with a saved size of 1575 by 1215 twips
- **THEN** the designer and runtime receive the fitted size and the next save writes 540 by 300 twips

### Requirement: A running top-aligned PictureBox SHALL fit within its form's layout
An AutoSize PictureBox with Align 1 directly on an ordinary form SHALL fit its height when loading a
supported saved picture, receiving a supported picture or enabling AutoSize with a supported picture.
The width comes from the ordinary form's aligned layout, which also places the controls below it.
This holds on a form whose only aligned controls are PictureBoxes: what VB6 does beside a StatusBar or
another aligned control isn't measured.

#### Scenario: Fitting a top-aligned PictureBox
- **GIVEN** an ordinary form with a client width of 12000 twips and a top-aligned PictureBox saved at 12015 by 1215 twips
- **WHEN** the running PictureBox fits a 32 by 16 pixel bitmap with its 3-D Fixed Single border
- **THEN** Width and Height read 12000 and 300 twips and ScaleWidth and ScaleHeight read 11940 and 240 twips

#### Scenario: Fitting a hidden top-aligned PictureBox
- **GIVEN** a hidden top-aligned PictureBox saved 1215 twips high, holding a 32 by 16 pixel bitmap
- **WHEN** code turns AutoSize on and then makes it visible
- **THEN** its Height reads 300 twips before and after it shows, and the controls below it move up to it

### Requirement: Runtime Picture and DragIcon retain assigned Picture objects
A PictureBox and an Image SHALL return the retained Picture object on each read for the cases below.
The accepted kinds and DragIcon defaults are measured in [oracle PR #6578](https://github.com/hexide-io/HexIDE/pull/6578).
An assignment of a loaded cursor with inverting pixels SHALL refuse before replacing either property.
[Issue #6662](https://github.com/hexide-io/HexIDE/issues/6662) tracks drawing those pixels.

#### Scenario: Setting Picture
- **GIVEN** an Image or a PictureBox with AutoSize off
- **WHEN** code sets Picture to a BMP, ICO, 1-bit cursor without inverting pixels, JPEG or empty Picture from LoadPicture
- **OR** code sets Picture to a single-frame GIF without transparent pixels from LoadPicture ([oracle PR #7009](https://github.com/hexide-io/HexIDE/pull/7009))
- **THEN** Picture returns the assigned object on consecutive reads
- **AND** SavePicture observes the assigned object's existing save restrictions

#### Scenario: Reading an untouched DragIcon
- **GIVEN** the form file specifies no DragIcon for the control
- **THEN** consecutive reads return the same empty Picture with Type, Width, Height and Handle all zero

#### Scenario: Setting DragIcon
- **WHEN** code sets DragIcon to an ICO, 1-bit cursor without inverting pixels or empty Picture from LoadPicture
- **THEN** consecutive reads return the assigned object
- **AND** a BMP or JPEG assignment raises error 380 and keeps the previous object
- **AND** assigning a single-frame GIF without transparent pixels from LoadPicture also raises error 380 and keeps the previous object

#### Scenario: Unmeasured DragIcon cases
- **WHEN** code reads a DragIcon specified in the form file before a runtime assignment
- **OR** code sets DragIcon to Nothing, a control, a class instance or a Variant
- **THEN** the runtime refuses as not implemented and names #6531
